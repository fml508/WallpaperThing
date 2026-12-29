using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources;

public sealed class WallpaperSourceManager
{
    public IReadOnlyList<IWallpaperSource> Sources { get; }
    public WallpaperSourceManager(IEnumerable<IWallpaperSource> sources)
    {
        Sources = sources.ToArray();
        if (Sources.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Sources.Count)
            throw new ArgumentException("Duplikált forrásazonosító.");
    }

    public IWallpaperSource GetSource(string id) =>
        Sources.First(x => x.Id == id);

    public async Task<SourceSearchResult[]> SearchAsync(
        IEnumerable<(IWallpaperSource Source, Uri Page)> requests, CancellationToken ct)
    {
        var tasks = requests.Select(async request =>
        {
            try
            {
                var result = await request.Source.SearchAsync(request.Page, ct).ConfigureAwait(false);
                return new SourceSearchResult(request.Source.Id, request.Source.Name, result, null);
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
