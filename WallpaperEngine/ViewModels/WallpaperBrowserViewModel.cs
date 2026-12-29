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
    public WallpaperCard(WallpaperItem item) => Item = item;
    public void Dispose()
    {
        var bitmap = Thumbnail;
        Thumbnail = null;
        bitmap?.Dispose();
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
    public bool CanLoadMore => _pending.Count > 0;
    private bool _disposed;

    public WallpaperBrowserViewModel(WallpaperHttpClient http, WallpaperSourceManager manager)
    {
        _http = http;
        _manager = manager;
        _downloader = new WallpaperDownloader(http);
    }

    // Called on the Avalonia UI thread. One search/download operation at a time.
    public void Reset(string query, string? sourceId)
    {
        ClearCards();
        _pending.Clear();
        _seen.Clear();
        _visited.Clear();
        foreach (var source in Sources.Where(x => sourceId == null || x.Id == sourceId))
            _pending.Add(source.Id, source.BuildSearchUri(query));
    }

    public async Task<string> LoadMoreAsync(CancellationToken ct)
    {
        var results = await _manager.SearchAsync(_pending.Select(x => (_manager.GetSource(x.Key), x.Value)).ToArray(), ct);
        ct.ThrowIfCancellationRequested();
        var newCards = new List<WallpaperCard>();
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
        for (int i = 0; i < lists.Select(x => x.Count).DefaultIfEmpty().Max(); i++)
        {
            foreach (var list in lists)
            {
                if (i >= list.Count) continue;
                var item = list[i];
                if (!_seen.Add((item.SourceId, item.Id))) continue;
                var card = new WallpaperCard(item);
                Cards.Add(card);
                newCards.Add(card);
            }
        }
        // Three image requests at a time. No videos downloaded while browsing.
        using var gate = new SemaphoreSlim(3);
        using var posterBudget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        posterBudget.CancelAfter(TimeSpan.FromSeconds(25));
        var posterToken = posterBudget.Token;
        await Task.WhenAll(newCards.Select(async card =>
        {
            if (card.Item.ThumbnailUri is not { } uri) return;
            bool entered = false;
            try
            {
                await gate.WaitAsync(posterToken);
                entered = true;
                var source = _manager.GetSource(card.Item.SourceId);
                var bytes = await _http.GetThumbnailAsync(uri, source.AllowedDomains, card.Item.PageUri, posterToken);
                posterToken.ThrowIfCancellationRequested();
                if (_disposed) return;
                using var stream = new MemoryStream(bytes, writable: false);
                card.Thumbnail = Bitmap.DecodeToWidth(stream, 360);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { /* A missing poster does not prevent the wallpaper being downloaded. */ }
            finally { if (entered) gate.Release(); }
        }));
        return $"{Cards.Count} találat" + (errors.Count == 0 ? "." : " • " + string.Join(" | ", errors));
    }

    public Task<IReadOnlyList<WallpaperDownloadOption>> GetOptionsAsync(WallpaperItem item, CancellationToken ct) =>
        _manager.GetSource(item.SourceId).GetDownloadOptionsAsync(item, ct);

    public Task<string> DownloadAsync(WallpaperItem item, WallpaperDownloadOption option, string folder,
        IProgress<DownloadProgress> progress, CancellationToken ct) =>
        _downloader.DownloadAsync(_manager.GetSource(item.SourceId), item, option, folder, progress, ct);

    private void ClearCards()
    {
        foreach (var card in Cards.ToArray()) card.Dispose();
        Cards.Clear();
    }

    public void Dispose()
    {
        _disposed = true;
        ClearCards();
        _http.Dispose();
    }
}
