using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Html.Parser;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources.Sources;

public sealed class DesktopHutSource(WallpaperHttpClient http) : IWallpaperSource
{
    public string Id => "desktophut";
    public string Name => "DesktopHut";
    public Uri HomeUri { get; } = new("https://www.desktophut.com/");
    public IReadOnlyList<string> AllowedDomains { get; } = new[] { "desktophut.com" };

    public bool EnabledByDefault => false;
    public IReadOnlyList<SourcePolicyLink> PolicyLinks { get; } = new SourcePolicyLink[]
    {
        new("ÁSZF", new Uri("https://www.desktophut.com/page/terms-of-service")),
        new("Szerzői jog", new Uri("https://www.desktophut.com/page/copyright-policy")),
        new("Adatvédelem", new Uri("https://www.desktophut.com/page/privacy-policy")),
    };
    public Uri BuildSearchUri(string query) => new(HomeUri,
        string.IsNullOrWhiteSpace(query) ? "search" : "search/" + Uri.EscapeDataString(query.Trim()));

    public async Task<WallpaperPage> SearchAsync(Uri page, CancellationToken cancellationToken)
    {
        var (html, finalUri) = await http.GetHtmlAsync(page, AllowedDomains, cancellationToken)
            .ConfigureAwait(false);
        return ParseSearch(html, finalUri);
    }

    public WallpaperPage ParseSearch(string html, Uri page)
    {
        var doc = new HtmlParser().ParseDocument(html);
        // DesktopHut may show popular suggestions for a search that returned nothing.
        if (Regex.IsMatch(doc.Body?.TextContent ?? "",
            @"no (matching )?(live )?(wallpapers?|results?|matches)( found)?|nothing (found|matched)|couldn.t find any",
            RegexOptions.IgnoreCase))
            return new WallpaperPage(Array.Empty<WallpaperItem>(), null);

        var cards = doc.QuerySelectorAll("a.wallpaper-card[href]");
        if (cards.Length == 0)
            throw new InvalidOperationException("A DesktopHut találati szerkezete nem felismerhető.");

        var items = new List<WallpaperItem>();
        foreach (var card in cards)
        {
            var title = card.QuerySelector(".card-title")?.TextContent.Trim();
            var res = card.QuerySelector(".badge-res")?.TextContent.Trim();
            // The current renderer supports videos, not WEB/Scene packages.
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(res) ||
                !Regex.IsMatch(res, @"^\d{2,5}\s*[x×]\s*\d{2,5}$", RegexOptions.IgnoreCase))
                continue;
            var uri = WallpaperHttpClient.Resolve(page, card.GetAttribute("href"), AllowedDomains);
            if (uri == null || !Regex.IsMatch(uri.AbsolutePath, @"^/[^/:]+/?$")) continue;
            var img = card.QuerySelector("img");
            var thumb = WallpaperHttpClient.Resolve(page,
                img?.GetAttribute("data-src") ?? img?.GetAttribute("src"), AllowedDomains);
            items.Add(new WallpaperItem(uri.AbsolutePath.Trim('/'), Id, Name, title, uri, thumb, res));
        }

        var next = doc.QuerySelectorAll("a[href]").FirstOrDefault(a =>
            a.GetAttribute("rel") == "next" ||
            a.TextContent.Trim().StartsWith("Next", StringComparison.OrdinalIgnoreCase));
        var nextUri = WallpaperHttpClient.Resolve(page, next?.GetAttribute("href"), AllowedDomains);
        // Only follow pagination for the same search, never arbitrary related links.
        if (nextUri == page || nextUri?.AbsolutePath.TrimEnd('/') != page.AbsolutePath.TrimEnd('/'))
            nextUri = null;
        return new WallpaperPage(items.DistinctBy(x => x.Id).ToArray(), nextUri);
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
        // Only use the explicitly published original-download anchor. Never a preview,
        // crop generator, executable or a scene package.
        var button = doc.QuerySelector("a#primaryDownloadBtn[href]");
        var uri = WallpaperHttpClient.Resolve(page, button?.GetAttribute("href"), AllowedDomains);
        if (uri == null || uri.AbsolutePath.Contains("/previews/", StringComparison.OrdinalIgnoreCase))
            return Array.Empty<WallpaperDownloadOption>();
        var extension = System.IO.Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        if (extension is not (".mp4" or ".webm"))
            return Array.Empty<WallpaperDownloadOption>();
        var match = Regex.Match(button?.TextContent ?? "", @"\d{2,5}\s*[x×]\s*\d{2,5}");
        var label = match.Success ? match.Value : resolution;
        return new[] { new WallpaperDownloadOption(
            string.IsNullOrWhiteSpace(label) ? "Eredeti" : "Eredeti – " + label, uri, extension) };
    }
}
