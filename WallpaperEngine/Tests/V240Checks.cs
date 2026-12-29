using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using WallpaperEngine.Models.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources.Sources;

internal static class V240Checks
{
    internal static async Task RunAsync()
    {
        static void Check(bool success, string name)
        {
            if (!success) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }
        static async Task Reject(Func<Task> work, string code)
        {
            try { await work(); }
            catch (HttpRequestException ex) when (ex.Message.Contains("HTTP " + code)) { return; }
            throw new Exception("FAIL: expected HTTP " + code);
        }
        var clock = new TestClock();
        var policy = new SourceRequestPolicy(TimeSpan.Zero, clock);
        var calls = 0;
        var domains = new[] { "desktophut.com" };
        using var http = new WallpaperHttpClient(new Handler(request =>
        {
            calls++;
            return request.RequestUri!.AbsolutePath switch
            {
                "/redirect" => new HttpResponseMessage(HttpStatusCode.Redirect)
                    { Headers = { Location = new Uri("https://media.desktophut.com/denied") } },
                "/denied" => new HttpResponseMessage(HttpStatusCode.Forbidden),
                _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
            };
        }), policy);
        async Task Get(WallpaperHttpClient client, string path, string[] allowed)
        { using var response = await client.GetAsync(new Uri(path), allowed, "*/*", null, default); }
        await Reject(() => Get(http, "https://www.desktophut.com/redirect", domains), "403");
        await Reject(() => Get(http, "https://www.desktophut.com/again", domains), "403");
        // New HTTP instance, same policy: a new browser window does not reset a denial.
        using var reopened = new WallpaperHttpClient(new Handler(_ =>
        { calls++; return new HttpResponseMessage(HttpStatusCode.OK); }), policy);
        await Reject(() => Get(reopened, "https://media.desktophut.com/again", domains), "403");
        Check(calls == 2, "403 blocks original + CDN after redirect across clients");
        await Get(reopened, "https://motionbgs.com/ok", new[] { "motionbgs.com" });
        Check(calls == 3, "403 does not block the other provider");

        var limitedCalls = 0;
        using var limited = new WallpaperHttpClient(new Handler(_ =>
        {
            limitedCalls++;
            if (limitedCalls == 1) return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(90)) } };
            return new HttpResponseMessage(HttpStatusCode.OK);
        }), policy);
        var moeDomains = new[] { "moewalls.com" };
        await Reject(() => Get(limited, "https://moewalls.com/", moeDomains), "429");
        clock.Advance(TimeSpan.FromSeconds(89));
        await Reject(() => Get(limited, "https://go.moewalls.com/again", moeDomains), "429");
        Check(limitedCalls == 1, "429 prevents every request before Retry-After");
        clock.Advance(TimeSpan.FromSeconds(2));
        await Get(limited, "https://moewalls.com/", moeDomains);
        Check(limitedCalls == 2, "429 allows explicit request after cooldown, no auto retry");

        var fallbackPolicy = new SourceRequestPolicy(TimeSpan.Zero, clock);
        using var fallback = new WallpaperHttpClient(new Handler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests)), fallbackPolicy);
        await Reject(() => Get(fallback, "https://moewalls.com/", moeDomains), "429");
        clock.Advance(TimeSpan.FromSeconds(59));
        Check(fallback.GetBlockMessage(moeDomains) != null, "429 without Retry-After waits 60 seconds");
        clock.Advance(TimeSpan.FromSeconds(2));
        Check(fallback.GetBlockMessage(moeDomains) == null, "fallback cooldown expires");

        var datePolicy = new SourceRequestPolicy(TimeSpan.Zero, clock);
        using var dateClient = new WallpaperHttpClient(new Handler(_ =>
            new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            { Headers = { RetryAfter = new RetryConditionHeaderValue(clock.GetUtcNow().AddSeconds(120)) } }), datePolicy);
        await Reject(() => Get(dateClient, "https://moewalls.com/", moeDomains), "429");
        clock.Advance(TimeSpan.FromSeconds(119));
        Check(dateClient.GetBlockMessage(moeDomains) != null, "Retry-After HTTP date supported");
        clock.Advance(TimeSpan.FromSeconds(2));
        Check(dateClient.GetBlockMessage(moeDomains) == null, "HTTP-date cooldown expires");

        var interval = new SourceRequestPolicy(TimeSpan.FromMilliseconds(60));
        var starts = new List<long>();
        using var throttled = new WallpaperHttpClient(new Handler(_ =>
        { starts.Add(Stopwatch.GetTimestamp()); return new HttpResponseMessage(HttpStatusCode.OK); }), interval);
        await Task.WhenAll(Get(throttled, "https://www.desktophut.com/first", domains),
            Get(throttled, "https://media.desktophut.com/second", domains));
        Check(starts.Count == 2 && Stopwatch.GetElapsedTime(starts[0], starts[1]) >= TimeSpan.FromMilliseconds(55),
            "request spacing applies to CDN as well");

        const string cards = """
            <a class="wallpaper-card" href="/sample"><h3 class="card-title">Sample</h3>
            <span class="badge-res">3840x2160</span><img src="/images/example.webp"></a>
            <a class="wallpaper-card" href="/scene"><h3 class="card-title">Scene</h3>
            <span class="badge-res">WEB</span></a>
            <a class="wallpaper-card" href="/sample"><h3 class="card-title">Duplicate</h3>
            <span class="badge-res">3840x2160</span></a>
            <a href="/search/forest?page=2">Next →</a>
            """;
        var searchCalls = 0;
        using var searchHttp = new WallpaperHttpClient(new Handler(_ =>
        { searchCalls++; return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cards) }; }),
            new SourceRequestPolicy(TimeSpan.Zero));
        var desktop = new DesktopHutSource(searchHttp);
        var source = (IWallpaperSource)desktop;
        var cache = new TimedCache<(string, string), WallpaperPage>(TimeSpan.FromMinutes(10), 8, clock: clock);
        var manager = new WallpaperSourceManager(new[] { source }, cache: cache);
        var query = desktop.BuildSearchUri("forest");
        var requests = new[] { (source, query) };
        Check(!manager.IsEnabled(source.Id), "new DesktopHut defaults off");
        Check((await manager.SearchAsync(requests, default))[0].Error != null && searchCalls == 0,
            "disabled source cannot send search request");
        manager.SetEnabled(source.Id, true);
        var first = (await manager.SearchAsync(requests, default))[0].Page!;
        Check(first.Items.Count == 1 && first.NextPage?.Query == "?page=2", "DesktopHut cards, WEB filter, next");
        await manager.SearchAsync(requests, default);
        Check(searchCalls == 1, "identical search served from memory cache");
        clock.Advance(TimeSpan.FromMinutes(10));
        await manager.SearchAsync(requests, default);
        Check(searchCalls == 2, "search cache expires at ten minutes");
        manager.SetEnabled(source.Id, false);
        Check((await manager.SearchAsync(requests, default))[0].Error != null && searchCalls == 2,
            "disabled source cannot serve stale cached results");
        Check(desktop.ParseSearch("<h2>No wallpapers found</h2>" + cards, query).Items.Count == 0,
            "DesktopHut no-match recommendations ignored");
        Check(desktop.ParseDownloads("""
            <video src="https://media.desktophut.com/previews/sample.mp4"></video>
            <a id="primaryDownloadBtn" href="https://media.desktophut.com/files/sample.mp4">Original 3840x2160</a>
            """, desktop.HomeUri, null).Single().DownloadUri.AbsolutePath == "/files/sample.mp4",
            "DesktopHut original not preview");
        Check(desktop.ParseDownloads("<a id='primaryDownloadBtn' href='/file.zip'>ZIP</a>", desktop.HomeUri, null).Count == 0,
            "DesktopHut ZIP not accepted");

        var imageCalls = 0;
        using var imageHttp = new WallpaperHttpClient(new Handler(_ =>
        {
            imageCalls++;
            var content = new ByteArrayContent(new byte[] { 1, 2, 3 });
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }), new SourceRequestPolicy(TimeSpan.Zero));
        var thumb = new Uri("https://media.desktophut.com/images/example.png");
        await imageHttp.GetThumbnailAsync(thumb, domains, desktop.HomeUri, default);
        await imageHttp.GetThumbnailAsync(thumb, domains, desktop.HomeUri, default);
        Check(imageCalls == 1, "thumbnail cache avoids repeated request");

        var path = Path.Combine(Path.GetTempPath(), "wt-source-test-" + Guid.NewGuid().ToString("N"), "prefs.json");
        try
        {
            var prefs = new SourcePreferences(path);
            Check(!prefs.IsEnabled(source), "preferences default DesktopHut off");
            prefs.SetEnabled(source, true);
            Check(new SourcePreferences(path).IsEnabled(source), "source toggle survives reopening");
            prefs.SetEnabled(source, false);
            Check(!new SourcePreferences(path).IsEnabled(source), "off state saved");
            Check(WallpaperSourceRegistry.Create(http).Select(s => s.Id).SequenceEqual(
                new[] { "moewalls", "motionbgs", "desktophut" }), "registry has only three sources");
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }
}
