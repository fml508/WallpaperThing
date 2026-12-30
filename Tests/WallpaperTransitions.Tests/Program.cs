using WallpaperEngine.Services;

var root = Path.Combine(Path.GetTempPath(), "WallpaperThing-TransitionTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var store = new TransitionSnapshotStore(root);
var timeout = TimeSpan.FromMilliseconds(500);
int passed = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception("FAIL: " + description);
    Console.WriteLine("PASS: " + description);
    passed++;
}
try
{
    string? path = null;
    var result = await store.CaptureAsync(p =>
    {
        path = p;
        File.WriteAllText(p, "frame");
        store.NotifySnapshot(p + ".wrong");
        store.NotifySnapshot(p);
        return true;
    }, File.ReadAllText, timeout, CancellationToken.None);
    Check(result == "frame" && path != null && !File.Exists(path),
        "matching snapshot decoded and temporary file deleted");

    bool decodeCalled = false;
    result = await store.CaptureAsync(p => false, p => { decodeCalled = true; return ""; },
        timeout, CancellationToken.None);
    Check(result == null && !decodeCalled, "rejected snapshot does not decode");

    using (var cts = new CancellationTokenSource())
    {
        cts.Cancel();
        bool sent = false;
        try
        {
            await store.CaptureAsync(p => { sent = true; return true; }, File.ReadAllText,
                timeout, cts.Token);
            throw new Exception("Expected cancellation");
        }
        catch (OperationCanceledException) { }
        Check(!sent, "pre-cancelled capture sends no request");
    }

    using (var cts = new CancellationTokenSource())
    {
        try
        {
            await store.CaptureAsync(p => { cts.Cancel(); return true; }, File.ReadAllText,
                timeout, cts.Token);
            throw new Exception("Expected cancellation");
        }
        catch (OperationCanceledException) { }
        Check(true, "pending capture cancellation");
    }

    string? expired = null;
    result = await store.CaptureAsync(p => { expired = p; return true; }, File.ReadAllText,
        TimeSpan.FromMilliseconds(20), CancellationToken.None);
    Check(result == null && expired != null, "missing event times out");

    result = await store.CaptureAsync(p =>
    {
        store.NotifySnapshot(expired!); // a delayed callback must not complete the new request
        return true;
    }, File.ReadAllText, TimeSpan.FromMilliseconds(20), CancellationToken.None);
    Check(result == null, "late event cannot complete a different capture");

    string? failed = null;
    try
    {
        await store.CaptureAsync<string>(p =>
        {
            failed = p;
            File.WriteAllText(p, "invalid image");
            store.NotifySnapshot(p);
            return true;
        }, _ => throw new InvalidDataException("decode error"), timeout, CancellationToken.None);
        throw new Exception("Expected decode error");
    }
    catch (InvalidDataException) { }
    Check(failed != null && !File.Exists(failed), "decode failure cleans temporary file");

    // Model a late file written after timeout, before VLC Stop has joined its workers.
    File.WriteAllText(expired!, "late frame");
    store.CleanupAfterStop();
    Check(!Directory.EnumerateFileSystemEntries(root).Any(), "late file cleaned after player stop");

    // Stop removes the folder; the next capture must recreate it.
    result = await store.CaptureAsync(p =>
    {
        File.WriteAllText(p, "next");
        store.NotifySnapshot(p);
        return true;
    }, File.ReadAllText, timeout, CancellationToken.None);
    Check(result == "next", "snapshot store reused after stop");
    store.CleanupAfterStop();
    Console.WriteLine($"{passed} checks passed.");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
