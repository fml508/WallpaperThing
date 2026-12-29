using System;
using System.Collections.Generic;

namespace WallpaperEngine.Models.WallpaperSources;

public sealed record WallpaperItem(string Id, string SourceId, string SourceName,
    string Title, Uri PageUri, Uri? ThumbnailUri, string? Resolution = null);

public sealed record WallpaperPage(IReadOnlyList<WallpaperItem> Items, Uri? NextPage);

public sealed record WallpaperDownloadOption(string Label, Uri DownloadUri, string Extension)
{
    public override string ToString() => Label;
}

public sealed record SourceSearchResult(string SourceId, string SourceName,
    WallpaperPage? Page, string? Error);

public sealed record DownloadProgress(long BytesReceived, long? TotalBytes)
{
    public double? Percent => TotalBytes is > 0
        ? Math.Min(100, 100d * BytesReceived / TotalBytes.Value) : null;
}
