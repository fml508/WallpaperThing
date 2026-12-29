using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Html.Parser;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources.Sources;

public sealed class MoeWallsSource(WallpaperHttpClient http) : IWallpaperSource
{
    public string Id => "moewalls";
    public string Name => "MoeWalls";
    public Uri HomeUri { get; } = new("https://moewalls.com/");
    public IReadOnlyList<string> AllowedDomains { get; } = new[] { "moewalls.com" };
    public bool EnabledByDefault => true;
    public IReadOnlyList<SourcePolicyLink> PolicyLinks { get; } = new SourcePolicyLink[]
    {
        new("ÁSZF", new Uri("https://moewalls.com/terms-of-service/")),
        new("Szerzői jog", new Uri("https://moewalls.com/disclaimer/")),
        new("Adatvédelem", new Uri("https://moewalls.com/privacy-policy/")),
    };
    public Uri BuildSearchUri(string query) => new(HomeUri,
        string.IsNullOrWhiteSpace(query) ? "" : "?s=" + Uri.EscapeDataString(query.Trim()));

    public async Task<WallpaperPage> SearchAsync(Uri page, CancellationToken cancellationToken)
    {
        var (html, finalUri) = await http.GetHtmlAsync(page, AllowedDomains, cancellationToken)
            .ConfigureAwait(false);
        return ParseSearch(html, finalUri);
    }

    public WallpaperPage ParseSearch(string html, Uri page)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var items = new List<WallpaperItem>();
        foreach (var article in doc.QuerySelectorAll("#primary article, article.g1-card"))
        {
            var link = article.QuerySelector(".entry-title a[href]");
            var title = link?.TextContent.Trim();
            var uri = WallpaperHttpClient.Resolve(page, link?.GetAttribute("href"), AllowedDomains);
            if (uri == null || string.IsNullOrWhiteSpace(title) ||
                !uri.AbsolutePath.TrimEnd('/').EndsWith("live-wallpaper", StringComparison.OrdinalIgnoreCase))
                continue;
            var img = article.QuerySelector(".entry-featured-media img");
            var thumbnail = WallpaperHttpClient.Resolve(page,
                img?.GetAttribute("data-src") ?? img?.GetAttribute("src"), AllowedDomains);
            items.Add(new WallpaperItem(uri.AbsolutePath.Trim('/'), Id, Name, title, uri,
                thumbnail, article.QuerySelector(".entry-resolutions a")?.TextContent.Trim()));
        }
        var unique = items.DistinctBy(x => x.Id).ToArray();
        if (unique.Length == 0 && !Regex.IsMatch(doc.Body?.TextContent ?? "",
            @"no (live )?(wallpapers?|results?|matches|posts?)|nothing found|nothing matched|not found|no items", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("A MoeWalls találati szerkezete nem felismerhető.");
        var next = doc.QuerySelector("a.next.page-numbers, a[rel=next]");
        return new WallpaperPage(unique, WallpaperHttpClient.Resolve(page, next?.GetAttribute("href"), AllowedDomains));
    }

    public async Task<IReadOnlyList<WallpaperDownloadOption>> GetDownloadOptionsAsync(
        WallpaperItem item, CancellationToken cancellationToken)
    {
        if (item.SourceId != Id) throw new ArgumentException("Hibás forrás.");
        var (html, page) = await http.GetHtmlAsync(item.PageUri, AllowedDomains, cancellationToken)
            .ConfigureAwait(false);
        return ParseDownloads(html, page, item.Resolution);
    }

    public IReadOnlyList<WallpaperDownloadOption> ParseDownloads(string html, Uri page, string? resolution)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var button = doc.QuerySelector("#moe-download");
        if (button == null) return Array.Empty<WallpaperDownloadOption>();
        // Prefer a real href if the site exposes one; otherwise pass the opaque,
        // already URL-encoded token to the public download endpoint. Never decode it into a file path.
        var href = button.GetAttribute("href");
        var direct = !string.IsNullOrWhiteSpace(href) && !href.StartsWith("#")
            ? WallpaperHttpClient.Resolve(page, href, AllowedDomains) : null;
        if (direct == null)
        {
            var token = button.GetAttribute("data-url");
            if (string.IsNullOrWhiteSpace(token) || token.Length > 2048 ||
                !Regex.IsMatch(token, @"^[A-Za-z0-9%+/=_-]+$"))
                return Array.Empty<WallpaperDownloadOption>();
            direct = new Uri("https://go.moewalls.com/download.php?video=" +
                Uri.EscapeDataString(Uri.UnescapeDataString(token)));
        }
        return new[] { new WallpaperDownloadOption(resolution ?? "Eredeti", direct, ".mp4") };
    }
}
