using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AngleSharp.Html.Parser;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources.Sources;

public sealed class MotionBgsSource(WallpaperHttpClient http) : IWallpaperSource
{
    public string Id => "motionbgs";
    public string Name => "MotionBGS";
    public Uri HomeUri { get; } = new("https://motionbgs.com/");
    public IReadOnlyList<string> AllowedDomains { get; } = new[] { "motionbgs.com" };
    public bool EnabledByDefault => true;
    public IReadOnlyList<SourcePolicyLink> PolicyLinks { get; } = new SourcePolicyLink[]
    {
        new("Adatvédelem (külön ÁSZF nem található)", new Uri("https://motionbgs.com/page/privacy")),
        new("DMCA", new Uri("https://motionbgs.com/page/dmca")),
    };
    public Uri BuildSearchUri(string query) => new(HomeUri,
        string.IsNullOrWhiteSpace(query) ? "4k/" : "search?q=" + Uri.EscapeDataString(query.Trim()));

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
        foreach (var link in doc.QuerySelectorAll("a[href]"))
        {
            var title = link.QuerySelector("span.ttl")?.TextContent.Trim();
            var uri = WallpaperHttpClient.Resolve(page, link.GetAttribute("href"), AllowedDomains);
            if (string.IsNullOrWhiteSpace(title) || uri == null ||
                !Regex.IsMatch(uri.AbsolutePath, @"^/[^/:]+/?$")) continue;
            var img = link.QuerySelector("img");
            var thumbnail = WallpaperHttpClient.Resolve(page,
                img?.GetAttribute("data-src") ?? img?.GetAttribute("src"), AllowedDomains);
            items.Add(new WallpaperItem(uri.AbsolutePath.Trim('/'), Id, Name, title, uri,
                thumbnail, link.QuerySelector("span.frm")?.TextContent.Trim()));
        }
        var unique = items.DistinctBy(x => x.Id).ToArray();
        if (unique.Length == 0 && !Regex.IsMatch(doc.Body?.TextContent ?? "",
            @"no (live )?(wallpapers?|results?|matches)|not found|nothing found|nothing matched", RegexOptions.IgnoreCase))
            throw new InvalidOperationException("A MotionBGS találati szerkezete nem felismerhető.");
        var next = doc.QuerySelectorAll("a[href]").FirstOrDefault(a =>
            a.GetAttribute("rel") == "next" || a.TextContent.Trim().Equals("Next", StringComparison.OrdinalIgnoreCase));
        return new WallpaperPage(unique, WallpaperHttpClient.Resolve(page, next?.GetAttribute("href"), AllowedDomains));
    }

    public async Task<IReadOnlyList<WallpaperDownloadOption>> GetDownloadOptionsAsync(
        WallpaperItem item, CancellationToken cancellationToken)
    {
        if (item.SourceId != Id) throw new ArgumentException("Hibás forrás.");
        var (html, page) = await http.GetHtmlAsync(item.PageUri, AllowedDomains, cancellationToken)
            .ConfigureAwait(false);
        return ParseDownloads(html, page);
    }

    public IReadOnlyList<WallpaperDownloadOption> ParseDownloads(string html, Uri page)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var result = new List<WallpaperDownloadOption>();
        foreach (var link in doc.QuerySelectorAll("a[href]"))
        {
            var uri = WallpaperHttpClient.Resolve(page, link.GetAttribute("href"), AllowedDomains);
            if (uri == null) continue;
            var match = Regex.Match(uri.AbsolutePath, @"^/dl/(4k|hd)/[0-9]+/?$", RegexOptions.IgnoreCase);
            if (!match.Success) continue;
            result.Add(new WallpaperDownloadOption(match.Groups[1].Value.ToUpperInvariant(), uri, ".mp4"));
        }
        return result.DistinctBy(x => x.Label).OrderByDescending(x => x.Label == "4K").ToArray();
    }
}
