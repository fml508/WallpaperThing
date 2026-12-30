using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using WallpaperEngine.Services.WallpaperSources;

internal static class PreviewOptimizationChecks
{
    internal static async Task RunAsync()
    {
        static void Check(bool success, string name)
        {
            if (!success) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }
        var domains = new[] { "desktophut.com" };
        var page = new Uri("https://www.desktophut.com/sample");
        var img = new Uri("https://media.desktophut.com/sample.png");
        // Header only, intentionally not a playable or renderable image.
        var pngHeader = new byte[] { 137,80,78,71,13,10,26,10,1,2,3 };
        var clock = new TestClock();
        var directory = Path.Combine(Path.GetTempPath(), "wt-thumbnail-" + Guid.NewGuid().ToString("N"));
        try
        {
            var disk = new ThumbnailDiskCache(directory, TimeSpan.FromHours(24), maxBytes: 32, maxEntries: 2, clock: clock);
            var calls = 0;
            HttpResponseMessage Reply()
            {
                calls++;
                var content = new ByteArrayContent(pngHeader);
                content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }
            using (var http = new WallpaperHttpClient(new Handler(_ => Reply()), new SourceRequestPolicy(TimeSpan.Zero), disk))
                Check((await http.GetThumbnailAsync(img, domains, page, default)).SequenceEqual(pngHeader), "preview fetch writes disk cache");
            using (var http = new WallpaperHttpClient(new Handler(_ => Reply()), new SourceRequestPolicy(TimeSpan.Zero), disk))
            {
                await http.GetThumbnailAsync(img, domains, page, default);
                Check(calls == 1, "new client reuses disk cache without network");
                await http.ForgetThumbnailAsync(img, domains, default);
                await http.GetThumbnailAsync(img, domains, page, default);
                Check(calls == 2, "decode failure invalidates both caches");
            }

            clock.Advance(TimeSpan.FromHours(24));
            Check(await disk.ReadAsync(domains[0], img.AbsoluteUri, default) == null, "disk thumbnail expires after 24 hours");
            await disk.WriteAsync(domains[0], "invalid", new byte[] { 1,2,3 }, default);
            Check(await disk.ReadAsync(domains[0], "invalid", default) == null, "invalid image signature never cached on disk");
            for (var i = 1; i <= 3; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                await disk.WriteAsync(domains[0], "image-" + i, pngHeader, default);
            }
            Check(Directory.GetFiles(directory, "*.thumb").Length <= 2 &&
                Directory.GetFiles(directory, "*.thumb").Sum(f => new FileInfo(f).Length) <= 32,
                "cache entry and byte caps enforced");
            Check(await disk.ReadAsync(domains[0], "image-1", default) == null, "oldest cached preview evicted");

            var starts = new List<long>();
            var policy = new SourceRequestPolicy(TimeSpan.FromMilliseconds(70), thumbnailInterval: TimeSpan.FromMilliseconds(25));
            using var timing = new WallpaperHttpClient(new Handler(_ =>
            {
                starts.Add(Stopwatch.GetTimestamp());
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
            }), policy);
            async Task Request(bool thumbnail)
            {
                using var response = await timing.GetAsync(page, domains, "*/*", null, default, thumbnail);
            }
            await Request(true);
            await Request(true);
            await Request(false);
            await Request(true);
            Check(starts.Count == 4 && Stopwatch.GetElapsedTime(starts[0], starts[1]).TotalMilliseconds >= 20,
                "thumbnail has its own minimum spacing");
            Check(Stopwatch.GetElapsedTime(starts[1], starts[2]).TotalMilliseconds >= 65 &&
                Stopwatch.GetElapsedTime(starts[2], starts[3]).TotalMilliseconds >= 65,
                "catalog and thumbnails share the stricter mixed spacing");

            var limited = 0;
            using var blocked = new WallpaperHttpClient(new Handler(_ =>
            {
                limited++;
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                    { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60)) } };
            }), new SourceRequestPolicy(TimeSpan.Zero, clock));
            try { await blocked.GetThumbnailAsync(img, domains, page, default); }
            catch (HttpRequestException ex) when (ex.Message.Contains("HTTP 429")) { }
            try { using var response = await blocked.GetAsync(page, domains, "text/html", null, default); }
            catch (HttpRequestException ex) when (ex.Message.Contains("HTTP 429")) { }
            Check(limited == 1, "thumbnail 429 also blocks catalog; no bypass");

            var penalizedStarts = new List<long>();
            var adaptive = new SourceRequestPolicy(TimeSpan.FromMilliseconds(20), clock, TimeSpan.FromMilliseconds(10));
            using var adaptiveHttp = new WallpaperHttpClient(new Handler(_ =>
            {
                penalizedStarts.Add(Stopwatch.GetTimestamp());
                return penalizedStarts.Count == 1
                    ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                        { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(2)) } }
                    : new HttpResponseMessage(HttpStatusCode.OK);
            }), adaptive);
            try { using var response = await adaptiveHttp.GetAsync(page, domains, "*/*", null, default, true); }
            catch (HttpRequestException ex) when (ex.Message.Contains("HTTP 429")) { }
            clock.Advance(TimeSpan.FromSeconds(3));
            using (var response = await adaptiveHttp.GetAsync(page, domains, "*/*", null, default, true)) { }
            Check(penalizedStarts.Count == 2 && Stopwatch.GetElapsedTime(penalizedStarts[0], penalizedStarts[1]).TotalMilliseconds >= 900,
                "after 429 explicit request uses adaptive slower spacing");

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var sent = 0;
            using var cancelHttp = new WallpaperHttpClient(new Handler(_ =>
            { sent++; return new HttpResponseMessage(HttpStatusCode.OK); }), new SourceRequestPolicy(TimeSpan.Zero));
            try { await cancelHttp.GetThumbnailAsync(img, domains, page, cancelled.Token); }
            catch (OperationCanceledException) { }
            Check(sent == 0, "cancelled preview sends no request");
            var weighted = new TimedCache<string,string>(TimeSpan.FromSeconds(10), 3, 5, clock);
            weighted.Set("a", "1", 3);
            weighted.Set("b", "2", 2);
            weighted.Set("a", "3", 1);
            weighted.Set("c", "4", 2);
            Check(weighted.TryGet("b", out _) && weighted.TryGet("a", out var value) && value=="3",
                "cache replacement updates total weight and insertion order");
            weighted.Set("d", "5", 2);
            Check(!weighted.TryGet("b", out _) && weighted.TryGet("c", out _), "oldest eligible item evicted");
            weighted.Remove("c");
            weighted.Set("e", "6", 2);
            Check(weighted.TryGet("a",out _) && weighted.TryGet("e",out _), "removed weights are reusable");
            clock.Advance(TimeSpan.FromSeconds(10));
            Check(!weighted.TryGet("a",out _) && !weighted.TryGet("e",out _), "expiration at TTL boundary");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan span) => _now += span;
    }
}
