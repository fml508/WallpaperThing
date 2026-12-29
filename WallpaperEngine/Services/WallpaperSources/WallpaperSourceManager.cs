using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources;

public sealed class WallpaperSourceManager
{
    private static readonly TimedCache<(string, string), WallpaperPage> SharedCache =
        new(TimeSpan.FromMinutes(10), 128, 10000);
    private readonly TimedCache<(string, string), WallpaperPage> _cache;
    private readonly HashSet<string> _enabled;
    private readonly object _sync = new();
    public IReadOnlyList<IWallpaperSource> Sources { get; }
    public IReadOnlyList<IWallpaperSource> EnabledSources
    { get { lock (_sync) return Sources.Where(x => _enabled.Contains(x.Id)).ToArray(); } }

    public WallpaperSourceManager(IEnumerable<IWallpaperSource> sources,
        IEnumerable<string>? enabledIds = null, TimedCache<(string, string), WallpaperPage>? cache = null)
    {
        Sources = sources.ToArray();
        if (Sources.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Sources.Count)
            throw new ArgumentException("Duplikált forrásazonosító.");
        _enabled = new HashSet<string>(enabledIds ?? Sources.Where(x => x.EnabledByDefault).Select(x => x.Id),
            StringComparer.OrdinalIgnoreCase);
        _cache = cache ?? SharedCache;
    }

    public IWallpaperSource GetSource(string id) =>
        Sources.First(x => x.Id == id);
    public bool IsEnabled(string id)
    { lock (_sync) return _enabled.Contains(id); }
    public void SetEnabled(string id, bool enabled)
    {
        _ = GetSource(id);
        lock (_sync) { if (enabled) _enabled.Add(id); else _enabled.Remove(id); }
    }
    public IWallpaperSource GetEnabledSource(string id)
    {
        var source = GetSource(id);
        if (!IsEnabled(id)) throw new InvalidOperationException("Ez a forrás ki van kapcsolva.");
        return source;
    }

    public async Task<SourceSearchResult[]> SearchAsync(
        IEnumerable<(IWallpaperSource Source, Uri Page)> requests, CancellationToken ct)
    {
        var tasks = requests.Select(async request =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var source = GetEnabledSource(request.Source.Id);
                if (!WallpaperHttpClient.IsAllowed(request.Page, source.AllowedDomains))
                    throw new InvalidOperationException("Nem engedélyezett keresési cím.");
                var key = (source.Id, request.Page.AbsoluteUri);
                if (!_cache.TryGet(key, out var result))
                {
                    var fetched = await source.SearchAsync(request.Page, ct).ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    result = new WallpaperPage(fetched.Items.ToArray(), fetched.NextPage);
                    _cache.Set(key, result, Math.Max(1, result.Items.Count));
                }
                return new SourceSearchResult(source.Id, source.Name, result, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return new SourceSearchResult(request.Source.Id, request.Source.Name, null,
                    ex is OperationCanceledException ? "Időtúllépés." : ex.Message);
            }
        });
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }
}
