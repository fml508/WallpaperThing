using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace WallpaperEngine.Services;

// One capture at a time per player. LibVLC's snapshot request is asynchronous;
// only the event for this exact filename permits decoding.
public sealed class TransitionSnapshotStore
{
    private readonly string _directory;
    private readonly object _gate = new();
    private Pending? _pending;
    private bool _hasDirectory;

    private sealed record Pending(string Path, TaskCompletionSource<bool> Completion);

    public TransitionSnapshotStore(string? tempRoot = null)
    {
        _directory = Path.Combine(tempRoot ?? Path.GetTempPath(),
            "WallpaperThing-Transitions-" + Guid.NewGuid().ToString("N"));
    }

    public void NotifySnapshot(string filename)
    {
        lock (_gate)
        {
            if (_pending is { } pending &&
                string.Equals(pending.Path, filename, StringComparison.OrdinalIgnoreCase))
                pending.Completion.TrySetResult(true);
        }
    }

    // request and decode are called by the player's serialized background queue.
    public async Task<T?> CaptureAsync<T>(Func<string, bool> request, Func<string, T> decode,
        TimeSpan timeout, CancellationToken ct) where T : class
    {
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_directory);
        _hasDirectory = true;
        var pending = new Pending(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".png"),
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (_gate)
        {
            if (_pending != null) throw new InvalidOperationException("Snapshot already pending.");
            _pending = pending;
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!request(pending.Path)) return null;
            try
            {
                await pending.Completion.Task.WaitAsync(timeout, ct).ConfigureAwait(false);
            }
            catch (TimeoutException) { return null; }

            ct.ThrowIfCancellationRequested();
            return decode(pending.Path);
        }
        finally
        {
            lock (_gate)
                if (ReferenceEquals(_pending, pending)) _pending = null;
            try { File.Delete(pending.Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Stop() joins VLC's workers; only then can a late snapshot writer no
    // longer recreate files. Never delete outside this instance's private folder.
    public void CleanupAfterStop()
    {
        lock (_gate)
        {
            if (_pending != null) throw new InvalidOperationException("Capture still pending.");
            if (!_hasDirectory) return;
            if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
            _hasDirectory = false;
        }
    }
}
