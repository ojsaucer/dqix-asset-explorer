using System;
using System.Threading;
using Dqix.Working;

// Test-only loader hook so a headless test can hold a slow load, cancel it, and let an older load finish late.
public static class AllFilesLoadTestHooks
{
    public static readonly ManualResetEventSlim Gate = new ManualResetEventSlim(false);
    public static readonly ManualResetEventSlim Started = new ManualResetEventSlim(false);
    public static bool Slow;
    public static readonly Func<string, CancellationToken, Action<int>, DqixInventoryLoadOutcome> Loader = Load;

    public static DqixInventoryLoadOutcome Load(string path, CancellationToken token, Action<int> progress)
    {
        if (progress != null) progress(10);
        if (Slow)
        {
            Started.Set();
            while (!Gate.Wait(20)) token.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
        }
        if (progress != null) progress(25);
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        try { return new DqixInventoryLoadOutcome { Path = path, Inventory = DqixUniversalInventoryJson.Load(path), Milliseconds = watch.ElapsedMilliseconds }; }
        catch (Exception error) { return new DqixInventoryLoadOutcome { Path = path, Error = error, Milliseconds = watch.ElapsedMilliseconds }; }
    }

    public static void Reset() { Slow = false; Gate.Reset(); Started.Reset(); }
}
