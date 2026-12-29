using System.Net;
using System.Net.Http.Headers;
using WallpaperEngine.Models.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources;
using WallpaperEngine.Services.WallpaperSources.Sources;

// Offline regression checks: invented markup mirrors the inspected structure;
// no actual wallpaper media or website text is bundled.
int passed = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("FAIL: " + description);
    Console.WriteLine("PASS: " + description);
    passed++;
}
async Task Reject(Func<Task> work, string description)
{
    try { await work(); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or HttpRequestException)
    { Check(true, description); return; }
    throw new Exception("FAIL: " + description);
}

const string motionHtml = """
    <a href="/sample-forest"><figure><img src="/i/forest.jpg"></figure>
      <span class="ttl">Sample forest</span><span class="frm">4K</span></a>
    <a href="/sample-forest"><span class="ttl">Duplicate</span></a>
    <a href="https://unrelated.invalid/ad"><span class="ttl">Ad</span></a>
    <a href="/tag:forest/2/">Next</a>
    """;
const string moeHtml = """
    <div id="primary"><article class="g1-card">
    <div class="entry-featured-media"><img src="/wp-content/uploads/sample.jpg"></div>
    <div class="entry-resolutions"><a href="/resolution/1920x1080/">1920x1080</a></div>
    <h3 class="entry-title"><a href="/landscape/example-live-wallpaper/">Sample scene</a></h3>
    </article></div>
    <a class="next page-numbers" href="/page/2/?s=forest">Next</a>
    """;
using var http = new WallpaperHttpClient(new Handler(request =>
{
    var uri = request.RequestUri!;
    if (uri.Host == "motionbgs.com" && uri.AbsolutePath == "/search")
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(motionHtml) };
    if (uri.Host == "moewalls.com" && uri.AbsolutePath == "/")
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    if (uri.AbsolutePath == "/dl/4k/42")
    {
        // Container signature only, not a playable or copyrighted media file.
        var content = new ByteArrayContent(new byte[] { 0,0,0,12,102,116,121,112,105,115,111,109,0,0,0,0 });
        content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }
    if (uri.AbsolutePath == "/dl/hd/42")
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>error</html>") };
    if (uri.AbsolutePath == "/redirect")
        return new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://unrelated.invalid/") } };
    return new HttpResponseMessage(HttpStatusCode.NotFound);
}));
var motion = new MotionBgsSource(http);
var moe = new MoeWallsSource(http);
Check(motion.BuildSearchUri("rain & snow").Query == "?q=rain%20%26%20snow", "MotionBGS encodes search query");
Check(moe.BuildSearchUri("rain & snow").Query == "?s=rain%20%26%20snow", "MoeWalls encodes search query");
var mp = motion.ParseSearch(motionHtml, motion.HomeUri);
var wp = moe.ParseSearch(moeHtml, moe.HomeUri);
Check(mp.Items.Count == 1 && mp.Items[0].Resolution == "4K" && mp.NextPage?.AbsolutePath == "/tag:forest/2/", "Motion cards + dedup + next");
Check(wp.Items.Count == 1 && wp.Items[0].ThumbnailUri?.Host == "moewalls.com" && wp.NextPage?.Query == "?s=forest", "Moe cards + next");
var motionOptions = motion.ParseDownloads("<a href='/dl/hd/42'>HD</a><a href='/dl/4k/42'>4K</a><a href='https://unrelated.invalid/dl/4k/42'>bad</a>", motion.HomeUri);
Check(motionOptions.Count == 2 && motionOptions[0].Label == "4K", "Motion quality links");
var moeOptions = moe.ParseDownloads("<a id='moe-download' href='#' data-url='abc%2Fdef%3D'>Download</a>", moe.HomeUri, "FHD");
Check(moeOptions.Count == 1 && moeOptions[0].DownloadUri.Query == "?video=abc%2Fdef%3D", "Moe encoded download token");
await Reject(() => Task.FromResult(motion.ParseSearch("<html>Unknown layout</html>", motion.HomeUri)), "Unknown markup reported as error");
var manager = new WallpaperSourceManager(new IWallpaperSource[] { motion, moe });
var combined = await manager.SearchAsync(new (IWallpaperSource, Uri)[]
    { (motion, motion.BuildSearchUri("forest")), (moe, moe.BuildSearchUri("forest")) }, default);
Check(combined[0].Page?.Items.Count == 1 && combined[1].Error != null, "Source failure isolated");
Check(!WallpaperHttpClient.IsAllowed(new Uri("https://motionbgs.com.attacker.invalid/"), motion.AllowedDomains), "Reject lookalike domains");
await Reject(async () => { using var bad = await http.GetAsync(new Uri(motion.HomeUri, "redirect"), motion.AllowedDomains, "*/*", null, default); }, "Reject off-site redirects");

var directory = Path.Combine(Path.GetTempPath(), "WallpaperThing-test-" + Guid.NewGuid().ToString("N"));
try
{
    var downloader = new WallpaperDownloader(http);
    var file = await downloader.DownloadAsync(motion, mp.Items[0], motionOptions[0], directory, null, default);
    Check(File.Exists(file) && File.Exists(file + ".source.json"), "Valid signature + local provenance");
    var file2 = await downloader.DownloadAsync(motion, mp.Items[0], motionOptions[0], directory, null, default);
    Check(file != file2 && File.Exists(file), "Collision protection");
    await Reject(() => downloader.DownloadAsync(motion, mp.Items[0], motionOptions[1], directory, null, default), "Reject HTML download");
    Check(!Directory.EnumerateFiles(directory, "*.part").Any(), "Partial files cleaned");
}
finally { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
Console.WriteLine($"{passed} checks passed.");
await V240Checks.RunAsync();
await PreviewOptimizationChecks.RunAsync();

sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = respond(request);
        response.RequestMessage = request;
        return Task.FromResult(response);
    }
}
