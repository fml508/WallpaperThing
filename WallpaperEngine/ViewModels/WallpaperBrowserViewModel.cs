using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using WallpaperEngine.Models.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources;

namespace WallpaperEngine.ViewModels;

public sealed class WallpaperCard : ObservableObject, IDisposable
{
    public WallpaperItem Item { get; }
    public string Title => Item.Title;
    public string Subtitle => $"{Item.SourceName}  •  {Item.Resolution ?? "Videó"}";
    private Bitmap? _thumbnail;
    public Bitmap? Thumbnail { get => _thumbnail; set => SetProperty(ref _thumbnail, value); }
    private string _previewStatus;
    public string PreviewStatus { get => _previewStatus; set => SetProperty(ref _previewStatus, value); }
    internal bool PreviewFailed { get; set; }
    public WallpaperCard(WallpaperItem item)
    {
        Item = item;
        _previewStatus = item.ThumbnailUri == null ? "Nincs előnézeti link" : "Előnézet görgetéskor";
    }
    public void Dispose()
    {
        var bitmap = Thumbnail;
        Thumbnail = null;
        bitmap?.Dispose();
    }
    internal void ReleasePreview()
    {
        Dispose();
        if (!PreviewFailed && Item.ThumbnailUri != null) PreviewStatus = "Előnézet görgetéskor";
    }
}

public sealed class WallpaperBrowserViewModel : IDisposable
{
    private readonly WallpaperSourceManager _manager;
    private readonly WallpaperHttpClient _http;
    private readonly WallpaperDownloader _downloader;
    private readonly Dictionary<string, Uri> _pending = new();
    private readonly HashSet<(string, string)> _seen = new();
    private readonly HashSet<(string, Uri)> _visited = new();
    public ObservableCollection<WallpaperCard> Cards { get; } = new();
    public IReadOnlyList<IWallpaperSource> Sources => _manager.Sources;
    public IReadOnlyList<IWallpaperSource> EnabledSources => _manager.EnabledSources;
    public bool CanLoadMore => _pending.Count > 0;
    public bool IsSourceEnabled(string id) => _manager.IsEnabled(id);
    public void SetSourceEnabled(string id, bool enabled)
    {
        _manager.SetEnabled(id, enabled);
        ClearSearch();
    }
    private bool _disposed;
    private bool _foregroundBusy;
    private bool _previewsStopped;
    private readonly Dictionary<WallpaperCard, CancellationTokenSource> _activePreviews = new();
    private readonly HashSet<string> _pausedProviders = new(StringComparer.OrdinalIgnoreCase);
    private WallpaperCard[] _visible = Array.Empty<WallpaperCard>();
    private readonly LinkedList<WallpaperCard> _decoded = new();
    private const int MaxDecodedPreviews = 80;
    private const int MaxConcurrentPreviews = 3;

    public bool CanCancelPreviews => !_previewsStopped && (_activePreviews.Count > 0 ||
        _visible.Any(c => c.Thumbnail == null && c.Item.ThumbnailUri != null && !c.PreviewFailed &&
            !_pausedProviders.Contains(c.Item.SourceId)));
    public string PreviewSummary
    {
        get
        {
            if (_previewsStopped) return "Előnézetek megállítva. Kézi újrapróbálás lehetséges.";
            if (_pausedProviders.Count == 0) return "";
            var warnings = EnabledSources.Where(s => _pausedProviders.Contains(s.Id))
                .Select(s => s.Name + ": " + (_http.GetBlockMessage(s.AllowedDomains) ??
                    "Előnézetek szünetelnek; kézi újrapróbálás szükséges."));
            return string.Join(" | ", warnings);
        }
    }

    public void SetForegroundBusy(bool busy)
    {
        _foregroundBusy = busy;
        if (busy) CancelActivePreviews();
    }

    public void StopPreviews()
    {
        _previewsStopped = true;
        CancelActivePreviews();
    }

    public void RetryPreviews()
    {
        if (_disposed) return;
        _previewsStopped = false;
        // A 403/429 policy cannot be reset here. Only the user's explicit
        // action after cooldown permits another preview attempt.
        foreach (var source in EnabledSources)
            if (_http.GetBlockMessage(source.AllowedDomains) == null)
                _pausedProviders.Remove(source.Id);
        foreach (var card in _visible.Where(c => c.PreviewFailed))
        {
            if (_pausedProviders.Contains(card.Item.SourceId)) continue;
            card.PreviewFailed = false;
            card.PreviewStatus = "Előnézet görgetéskor";
        }
    }

    private void CancelActivePreviews()
    {
        foreach (var job in _activePreviews.Values.ToArray()) job.Cancel();
    }

    // Called on the UI thread after layout/scroll. Only visible and adjacent
    // cards are eligible; no tasks are enqueued for the rest of the catalog.
    public void UpdateViewport(IEnumerable<WallpaperCard> cards)
    {
        if (_disposed) return;
        var visible = cards.Distinct().Where(Cards.Contains).ToArray();
        if (!_visible.SequenceEqual(visible))
        {
            _visible = visible;
            UpdateWorkingSet();
        }
        SchedulePreviews();
    }

    private void UpdateWorkingSet()
    {
        var desired = _visible.ToHashSet();
        foreach (var pair in _activePreviews.ToArray())
            if (!desired.Contains(pair.Key)) pair.Value.Cancel();

        foreach (var card in _visible)
            if (card.Thumbnail != null)
            {
                _decoded.Remove(card);
                _decoded.AddLast(card);
            }
        TrimDecoded(desired);
    }

    private void SchedulePreviews()
    {
        if (_foregroundBusy || _previewsStopped) return;

        // At most one preview per provider may be outstanding. This prevents
        // a long rate-limiter queue from occupying all global worker slots.
        var activeProviders = _activePreviews.Keys.Select(c => c.Item.SourceId).ToHashSet();
        foreach (var card in _visible)
        {
            if (_activePreviews.Count >= MaxConcurrentPreviews) break;
            if (card.Thumbnail != null || card.Item.ThumbnailUri == null || card.PreviewFailed ||
                _activePreviews.ContainsKey(card) || activeProviders.Contains(card.Item.SourceId) ||
                !_manager.IsEnabled(card.Item.SourceId)) continue;
            var source = _manager.GetEnabledSource(card.Item.SourceId);
            var block = _http.GetBlockMessage(source.AllowedDomains);
            if (block != null) _pausedProviders.Add(source.Id);
            if (_pausedProviders.Contains(source.Id))
            {
                card.PreviewStatus = "Forrás szünetel – kézi újrapróbálás";
                continue;
            }
            var job = new CancellationTokenSource();
            _activePreviews.Add(card, job);
            activeProviders.Add(source.Id);
            card.PreviewStatus = "Előnézet betöltése…";
            _ = LoadPreviewAsync(card, source, job);
        }
    }

    private async Task LoadPreviewAsync(WallpaperCard card, IWallpaperSource source, CancellationTokenSource job)
    {
        var ct = job.Token;
        try
        {
            var uri = card.Item.ThumbnailUri!;
            var bytes = await _http.GetThumbnailAsync(uri, source.AllowedDomains, card.Item.PageUri, ct);
            ct.ThrowIfCancellationRequested();
            if (_disposed || !Cards.Contains(card)) return;
            Bitmap bitmap;
            try
            {
                bitmap = await Task.Run(() =>
                {
                    using var stream = new MemoryStream(bytes, writable: false);
                    return Bitmap.DecodeToWidth(stream, 360);
                }, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch
            {
                // Invalid image data must not poison the cache forever.
                await _http.ForgetThumbnailAsync(uri, source.AllowedDomains, ct);
                throw;
            }
            if (_disposed || ct.IsCancellationRequested || !Cards.Contains(card))
            {
                bitmap.Dispose();
                return;
            }
            card.Thumbnail = bitmap;
            card.PreviewStatus = "";
            _decoded.Remove(card);
            _decoded.AddLast(card);
            if (_decoded.Count > MaxDecodedPreviews) TrimDecoded(_visible.ToHashSet());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (!_disposed && Cards.Contains(card)) card.PreviewStatus = "Előnézet görgetéskor";
        }
        catch (Exception ex)
        {
            if (_disposed || ct.IsCancellationRequested || !Cards.Contains(card)) return;
            var block = _http.GetBlockMessage(source.AllowedDomains);
            if (block != null)
            {
                _pausedProviders.Add(source.Id);
                card.PreviewStatus = "Forrás szünetel – kézi újrapróbálás";
            }
            else
                card.PreviewStatus = ex is OperationCanceledException
                    ? "Időtúllépés – próbáld újra" : "Előnézet sikertelen – próbáld újra";
            card.PreviewFailed = true;
        }
        finally
        {
            _activePreviews.Remove(card);
            job.Dispose();
        }
    }

    private void TrimDecoded(HashSet<WallpaperCard> desired)
    {
        var node = _decoded.First;
        while (_decoded.Count > MaxDecodedPreviews && node != null)
        {
            var next = node.Next;
            if (!desired.Contains(node.Value))
            {
                node.Value.ReleasePreview();
                _decoded.Remove(node);
            }
            node = next;
        }
    }

    public WallpaperBrowserViewModel(WallpaperHttpClient http, WallpaperSourceManager manager)
    {
        _http = http;
        _manager = manager;
        _downloader = new WallpaperDownloader(http);
    }

    // Called on the Avalonia UI thread. One search/download operation at a time.
    public void Reset(string query, string? sourceId)
    {
        ClearSearch();
        _previewsStopped = false;
        foreach (var source in EnabledSources.Where(x => sourceId == null || x.Id == sourceId))
            _pending.Add(source.Id, source.BuildSearchUri(query));
    }

    public void ClearSearch()
    {
        CancelActivePreviews();
        _visible = Array.Empty<WallpaperCard>();
        _decoded.Clear();
        ClearCards();
        _pending.Clear();
        _seen.Clear();
        _visited.Clear();
    }

    public async Task<string> LoadMoreAsync(CancellationToken ct)
    {
        if (_pending.Count == 0) return "Nincs aktív keresés vagy engedélyezett forrás.";
        var results = await _manager.SearchAsync(_pending.Select(x => (_manager.GetSource(x.Key), x.Value)).ToArray(), ct);
        ct.ThrowIfCancellationRequested();
        var errors = new List<string>();
        // Interleave this batch by source rather than putting the first site above all others.
        var lists = new List<IReadOnlyList<WallpaperItem>>();
        foreach (var result in results)
        {
            if (result.Page == null)
            {
                errors.Add($"{result.SourceName}: {result.Error}");
                continue; // failed cursor remains available for retry
            }
            var previous = _pending[result.SourceId];
            _visited.Add((result.SourceId, previous));
            _pending.Remove(result.SourceId);
            if (result.Page.NextPage is { } next && !_visited.Contains((result.SourceId, next)))
                _pending[result.SourceId] = next;
            lists.Add(result.Page.Items);
        }
        int rows = lists.Select(x => x.Count).DefaultIfEmpty().Max();
        for (int i = 0; i < rows; i++)
        {
            foreach (var list in lists)
            {
                if (i >= list.Count) continue;
                var item = list[i];
                if (!_seen.Add((item.SourceId, item.Id))) continue;
                var card = new WallpaperCard(item);
                Cards.Add(card);
            }
        }
        // Catalogue operation ends here. Preview loading is independent,
        // triggered only by the viewport, and never holds the search UI busy.
        return $"{Cards.Count} találat" + (errors.Count == 0 ? "." : " • " + string.Join(" | ", errors));
    }

    public Task<IReadOnlyList<WallpaperDownloadOption>> GetOptionsAsync(WallpaperItem item, CancellationToken ct) =>
        _manager.GetEnabledSource(item.SourceId).GetDownloadOptionsAsync(item, ct);

    public Task<string> DownloadAsync(WallpaperItem item, WallpaperDownloadOption option, string folder,
        IProgress<DownloadProgress> progress, CancellationToken ct) =>
        _downloader.DownloadAsync(_manager.GetEnabledSource(item.SourceId), item, option, folder, progress, ct);

    private void ClearCards()
    {
        foreach (var card in Cards.ToArray()) card.Dispose();
        Cards.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        CancelActivePreviews();
        _visible = Array.Empty<WallpaperCard>();
        _decoded.Clear();
        ClearCards();
        _http.Dispose();
    }
}
