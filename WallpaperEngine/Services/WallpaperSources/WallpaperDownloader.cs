using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources;

public sealed class WallpaperDownloader(WallpaperHttpClient http)
{
    private static readonly JsonSerializerOptions MetadataJson = new() { WriteIndented = true };
    private const long MaxBytes = 1024L * 1024 * 1024;

    public async Task<string> DownloadAsync(IWallpaperSource source, WallpaperItem item,
        WallpaperDownloadOption option, string folder, IProgress<DownloadProgress>? progress,
        CancellationToken ct)
    {
        if (source.Id != item.SourceId) throw new ArgumentException("Hibás forrás.");
        if (option.Extension is not (".mp4" or ".webm"))
            throw new InvalidOperationException("Csak támogatott videóformátum tölthető le.");
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $".wallpaperthing-{Guid.NewGuid():N}.part");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        var token = timeout.Token;
        try
        {
            using var response = await http.GetAsync(option.DownloadUri, source.AllowedDomains,
                "video/*, application/octet-stream", item.PageUri, token).ConfigureAwait(false);
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is not (null or "video/mp4" or "video/webm" or "application/octet-stream" or "application/force-download" or "application/download" or "application/x-download" or "binary/octet-stream" or "application/mp4"))
                throw new IOException("A forrás nem videót küldött. Próbáld az eredeti oldalon.");
            long? total = response.Content.Headers.ContentLength;
            if (total is > MaxBytes or 0) throw new IOException("Üres vagy 1 GB-nál nagyobb fájl.");

            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 81920, FileOptions.Asynchronous))
            {
                // Verify container signature before it can ever enter the slideshow.
                var head = new byte[12];
                int headRead = await input.ReadAtLeastAsync(head.AsMemory(), head.Length, false, token).ConfigureAwait(false);
                if (!ValidHeader(head, headRead, option.Extension))
                    throw new IOException("A válasz nem érvényes MP4/WebM videó.");
                await output.WriteAsync(head.AsMemory(0, headRead), token).ConfigureAwait(false);
                long received = headRead;
                var buffer = new byte[81920];
                int n;
                var nextReport = DateTime.UtcNow;
                while ((n = await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false)) > 0)
                {
                    received += n;
                    if (received > MaxBytes) throw new IOException("A fájl meghaladja az 1 GB-os korlátot.");
                    await output.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
                    if (DateTime.UtcNow >= nextReport)
                    {
                        progress?.Report(new DownloadProgress(received, total));
                        nextReport = DateTime.UtcNow.AddMilliseconds(120);
                    }
                }
                if (total.HasValue && received != total.Value) throw new IOException("Hiányos letöltés.");
                await output.FlushAsync(token).ConfigureAwait(false);
                progress?.Report(new DownloadProgress(received, received));
            }
            token.ThrowIfCancellationRequested();
            string stem = SafeStem($"{source.Id} - {item.Title} - {option.Label}");
            string destination;
            for (int i = 0; ; i++)
            {
                destination = Path.Combine(folder, stem + (i == 0 ? "" : $" ({i})") + option.Extension);
                try { File.Move(temporary, destination, overwrite: false); break; }
                catch (IOException) when (File.Exists(destination)) { }
            }
            // Local sidecar preserves provenance; failure must not invalidate a completed video.
            try
            {
                File.WriteAllText(destination + ".source.json", JsonSerializer.Serialize(new
                {
                    item.SourceId, item.SourceName, item.Title, PageUri = item.PageUri.AbsoluteUri,
                    Quality = option.Label, DownloadedUtc = DateTime.UtcNow
                }, MetadataJson));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return destination;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool ValidHeader(byte[] b, int n, string extension) =>
        extension == ".mp4" ? n >= 12 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p'
            : n >= 4 && b[0] == 0x1a && b[1] == 0x45 && b[2] == 0xdf && b[3] == 0xa3;

    private static string SafeStem(string text)
    {
        var invalid = "<>:\"/\\|?*";
        string safe = new(text.Select(c => char.IsControl(c) || invalid.Contains(c) ? '_' : c).ToArray());
        if (safe.Length > 120) safe = safe[..120];
        return safe.TrimEnd(' ', '.');
    }
}
