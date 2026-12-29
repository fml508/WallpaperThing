using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WallpaperEngine.Models.WallpaperSources;

namespace WallpaperEngine.Services.WallpaperSources;

// Each provider owns its URL rules and HTML/JSON selectors. No UI or file I/O here.
public sealed record SourcePolicyLink(string Label, Uri Uri);

public interface IWallpaperSource
{
    string Id { get; }
    string Name { get; }
    Uri HomeUri { get; }
    bool EnabledByDefault => false;
    IReadOnlyList<SourcePolicyLink> PolicyLinks => Array.Empty<SourcePolicyLink>();
    IReadOnlyList<string> AllowedDomains { get; }
    Uri BuildSearchUri(string query);
    Task<WallpaperPage> SearchAsync(Uri page, CancellationToken cancellationToken);
    Task<IReadOnlyList<WallpaperDownloadOption>> GetDownloadOptionsAsync(
        WallpaperItem item, CancellationToken cancellationToken);
}
