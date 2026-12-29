using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WallpaperEngine.Services.WallpaperSources;

// Optional, bounded local image cache. No original videos or search terms are stored.
public sealed class ThumbnailDiskCache
{
    private readonly string _directory;
    private readonly TimeSpan _ttl;
    private readonly long _limit;
    private readonly int _maxEntries;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private const int MaxImageBytes = 4 * 1024 * 1024;
    public static ThumbnailDiskCache Shared { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WallpaperThing", "Cache", "Thumbnails"));

    public ThumbnailDiskCache(string directory, TimeSpan? ttl = null,
        long maxBytes = 64 * 1024 * 1024, int maxEntries = 512, TimeProvider? clock = null)
    {
        _directory = directory;
        _ttl = ttl ?? TimeSpan.FromHours(24);
        _limit = maxBytes;
        _maxEntries = maxEntries;
        _clock = clock ?? TimeProvider.System;
        if (_ttl <= TimeSpan.Zero || _limit <= 0 || _maxEntries <= 0) throw new ArgumentOutOfRangeException();
    }

    private string PathFor(string provider, string url) => Path.Combine(_directory,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(provider + "\n" + url))) + ".thumb");

    // Basic file signature check (not complete validation; UI still decodes it).
    public static bool IsImage(byte[] b) =>
        (b.Length >= 3 && b[0] == 0xff && b[1] == 0xd8 && b[2] == 0xff) ||
        (b.Length >= 8 && b.AsSpan(0, 8).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10 })) ||
        (b.Length >= 12 && b.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
         b.AsSpan(8, 4).SequenceEqual("WEBP"u8));

    public async Task<byte[]?> ReadAsync(string provider, string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var path = PathFor(provider, url);
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            if (file.Length <= 0 || file.Length > MaxImageBytes || file.Length > _limit ||
                _clock.GetUtcNow() - file.LastWriteTimeUtc >= _ttl)
            { File.Delete(path); return null; }
            var bytes = await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
            if (bytes.Length > MaxImageBytes || !IsImage(bytes))
            { File.Delete(path); return null; }
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        finally { _gate.Release(); }
    }

    public async Task WriteAsync(string provider, string url, byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length > MaxImageBytes || bytes.Length > _limit || !IsImage(bytes)) return;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_directory);
            var path = PathFor(provider, url);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temp, bytes, ct).ConfigureAwait(false);
                File.SetLastWriteTimeUtc(temp, _clock.GetUtcNow().UtcDateTime);
                File.Move(temp, path, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }

            // Clean oldest entries first. No media or arbitrary files are touched.
            var files = new DirectoryInfo(_directory).EnumerateFiles("*.thumb")
                .Where(f => f.Name.Length == 70 && f.Name[..64].All(Uri.IsHexDigit))
                .OrderBy(f => f.LastWriteTimeUtc).ToArray();
            long total = files.Sum(f => f.Length);
            var count = files.Length;
            foreach (var file in files)
            {
                if (_clock.GetUtcNow() - file.LastWriteTimeUtc < _ttl &&
                    total <= _limit && count <= _maxEntries) break;
                var length = file.Length;
                file.Delete();
                total -= length;
                count--;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* optional cache */ }
        finally { _gate.Release(); }
    }

    public async Task RemoveAsync(string provider, string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try { File.Delete(PathFor(provider, url)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally { _gate.Release(); }
    }
}
