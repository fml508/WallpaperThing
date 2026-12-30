using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace WallpaperEngine.Services.WallpaperSources;

public sealed class WallpaperHttpClient : IDisposable
{
    private readonly HttpClient _client;
    private readonly SourceRequestPolicy _policy;
    private static readonly TimedCache<(string, string), byte[]> SharedThumbnails = new(TimeSpan.FromMinutes(10), 128, 16 * 1024 * 1024);
    private readonly TimedCache<(string, string), byte[]> _thumbnails;
    private readonly ThumbnailDiskCache? _disk;
    public WallpaperHttpClient(HttpMessageHandler? handler = null, SourceRequestPolicy? policy = null, ThumbnailDiskCache? disk = null)
    {
        _policy = policy ?? (handler == null ? SourceRequestPolicy.Shared : new SourceRequestPolicy());
        _thumbnails = handler == null ? SharedThumbnails : new(TimeSpan.FromMinutes(10), 128, 16 * 1024 * 1024);
        _disk = disk ?? (handler == null ? ThumbnailDiskCache.Shared : null);
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            MaxConnectionsPerServer = 4,
            ConnectTimeout = TimeSpan.FromSeconds(15)
        }) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "WallpaperThing/2.6.1 (+https://github.com/fml508/WallpaperThing)");
    }

    public static bool IsAllowed(Uri? uri, IReadOnlyList<string> domains) =>
        uri is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true } &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        domains.Any(domain => uri.IdnHost.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
            uri.IdnHost.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));

    public static Uri? Resolve(Uri baseUri, string? value, IReadOnlyList<string> domains) =>
        !string.IsNullOrWhiteSpace(value) && Uri.TryCreate(baseUri, value, out var uri)
            && IsAllowed(uri, domains) ? uri : null;

    // All adapters supply their primary domain first; CDN redirects share its budget.
    private static string Provider(IReadOnlyList<string> domains) => domains.Count > 0
        ? domains[0].Trim().ToLowerInvariant() : throw new ArgumentException("Hiányzó forrásdomain.");

    public string? GetBlockMessage(IReadOnlyList<string> domains) => _policy.GetBlockMessage(Provider(domains));

    public async Task<HttpResponseMessage> GetAsync(Uri uri, IReadOnlyList<string> domains,
        string accept, Uri? referer, CancellationToken ct, bool thumbnail = false)
    {
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            if (!IsAllowed(uri, domains))
                throw new InvalidOperationException("Nem engedélyezett forrás vagy átirányítás.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd(accept);
            if (IsAllowed(referer, domains)) request.Headers.Referrer = referer;
            var response = await _policy.SendAsync(Provider(domains), token =>
                _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token), ct, thumbnail)
                .ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location == null) throw new IOException("Hiányzó átirányítási cím.");
                uri = new Uri(uri, location);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                response.Dispose();
                throw new HttpRequestException($"HTTP {code} – a forrás nem adott hozzáférhető választ.", null, (HttpStatusCode)code);
            }
            response.RequestMessage ??= request;
            return response;
        }
        throw new IOException("Túl sok átirányítás.");
    }

    public async Task<(string Html, Uri FinalUri)> GetHtmlAsync(Uri uri,
        IReadOnlyList<string> domains, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await GetAsync(uri, domains, "text/html", null, timeout.Token)
            .ConfigureAwait(false);
        var bytes = await ReadLimitedAsync(response, 5 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
        return (Encoding.UTF8.GetString(bytes), response.RequestMessage?.RequestUri ?? uri);
    }

    public async Task<byte[]> GetThumbnailAsync(Uri uri, IReadOnlyList<string> domains,
        Uri page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsAllowed(uri, domains)) throw new InvalidOperationException("Nem engedélyezett előnézeti cím.");
        var key = (Provider(domains), uri.AbsoluteUri);
        if (_thumbnails.TryGet(key, out var cached)) return cached;
        if (_disk != null)
        {
            var diskBytes = await _disk.ReadAsync(key.Item1, key.Item2, ct).ConfigureAwait(false);
            if (diskBytes != null)
            {
                _thumbnails.Set(key, diskBytes, diskBytes.LongLength);
                return diskBytes;
            }
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await GetAsync(uri, domains, "image/*", page, timeout.Token, thumbnail: true)
            .ConfigureAwait(false);
        if (response.Content.Headers.ContentType?.MediaType is not ("image/jpeg" or "image/png" or "image/webp"))
            throw new IOException("Nem támogatott előnézeti formátum.");
        var bytes = await ReadLimitedAsync(response, 4 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
        if (bytes.Length > 0)
        {
            _thumbnails.Set(key, bytes, bytes.LongLength);
            if (_disk != null)
                await _disk.WriteAsync(key.Item1, key.Item2, bytes, ct).ConfigureAwait(false);
        }
        return bytes;
    }

    public async Task ForgetThumbnailAsync(Uri uri, IReadOnlyList<string> domains, CancellationToken ct)
    {
        var key = (Provider(domains), uri.AbsoluteUri);
        _thumbnails.Remove(key);
        if (_disk != null) await _disk.RemoveAsync(key.Item1, key.Item2, ct).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit,
        CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength > limit) throw new IOException("Túl nagy válasz.");
        int capacity = response.Content.Headers.ContentLength is long length && length > 0 ? (int)length : 0;
        using var output = new MemoryStream(capacity);
        await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buffer = new byte[16384];
        int n;
        while ((n = await input.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            if (output.Length + n > limit) throw new IOException("Túl nagy válasz.");
            output.Write(buffer, 0, n);
        }
        // Avoid a second large allocation for responses with an exact content length.
        return output.Length == output.Capacity ? output.GetBuffer() : output.ToArray();
    }
    public void Dispose() => _client.Dispose();
}
