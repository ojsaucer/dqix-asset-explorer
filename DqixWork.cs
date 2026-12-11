using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

// One expensive operation on its own thread, with a cancel that the operation checks. The window keeps
// painting because the work is not on the window's thread; the work reports its own progress, and a
// cancel either stops before it touches shared state or removes what it wrote, so a cancelled run
// leaves the previous state and an empty output folder.
public sealed class DqixWorker
{
    public string Name;
    public string Status;
    public Exception Failure;
    public bool IsBusy;
    public bool CancelRequested;

    CancellationTokenSource source;
    Thread thread;

    // Called on the worker thread after every status change, so a caller can marshal it to the window.
    public Action<string> Report;

    public void Start(string name, Action<CancellationToken> work)
    {
        if (work == null) throw new ArgumentNullException("work");
        if (IsBusy) throw new InvalidOperationException("The worker \"" + Name + "\" is still busy.");
        Name = name;
        Status = name + " started.";
        Failure = null;
        IsBusy = true;
        CancelRequested = false;
        source = new CancellationTokenSource();
        CancellationToken token = source.Token;
        thread = new Thread(delegate()
        {
            try
            {
                work(token);
                Status = CancelRequested ? name + " cancelled." : name + " finished.";
            }
            catch (OperationCanceledException)
            {
                CancelRequested = true;
                Status = name + " cancelled.";
            }
            catch (Exception e)
            {
                CancelRequested = false;
                Failure = e;
                Status = name + " failed: " + e.Message;
            }
            finally
            {
                IsBusy = false;
                if (Report != null) { try { Report(Status); } catch (Exception) { } }
            }
        });
        thread.IsBackground = true;
        thread.Name = name;
        if (Report != null) { try { Report(Status); } catch (Exception) { } }
        thread.Start();
    }

    public void Cancel()
    {
        if (!IsBusy || source == null) return;
        CancelRequested = true;
        Status = Name + " cancelling...";
        if (Report != null) { try { Report(Status); } catch (Exception) { } }
        source.Cancel();
    }

    // Waits for the thread, without blocking the window for longer than asked. Returns true when the
    // worker has stopped.
    public bool Wait(int milliseconds)
    {
        if (thread == null) return true;
        return thread.Join(milliseconds);
    }

    // A checkpoint the work calls often. It throws the one exception a worker turns into "cancelled".
    public static void ThrowIfCancelled(CancellationToken token)
    {
        if (token.IsCancellationRequested) throw new OperationCanceledException(token);
    }
}

// The catalog walk, with a checkpoint every few hundred files. A cancelled walk throws before it
// returns anything, so the browser keeps the list it already showed.
public static class DqixCatalogLoad
{
    // The stage table of the last build, in ms. Every number is a wall-clock measure of one named
    // step, so a slow catalog can be blamed on a step instead of a guess.
    public static string LastStageTable = "not run";

    public static List<DqixAllFileEntry> Build(string root, Func<bool> cancelled)
    {
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return new List<DqixAllFileEntry>();
        // Two clean phases, each with its own clock and no clock inside the other: one pass reads the
        // directory, one pass decides families. The old table measured every entry and put its own
        // stopwatch inside the span it measured, which made the classify line untrustworthy.
        DqixResourceCatalog.ResetHeadCounters();
        // CPU time beside wall time: under a heavy load wall time mostly measures the queue this process
        // waits in, while CPU time says how much work the pass really did.
        System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        TimeSpan cpuAtStart = self.TotalProcessorTime;
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        int seen = 0;
        foreach (DqixAllFileEntry entry in DqixAllFiles.EnumerateLazy(root))
        {
            if (++seen % 256 == 0 && cancelled != null && cancelled()) throw new OperationCanceledException();
            entries.Add(entry);
        }
        long walkMs = watch.ElapsedMilliseconds;
        TimeSpan cpuAfterWalk = self.TotalProcessorTime;
        int gen0Before = GC.CollectionCount(0), gen1Before = GC.CollectionCount(1), gen2Before = GC.CollectionCount(2);
        long bytesBefore = DqixStructureCheck.HeadBytesRead;
        watch.Restart();
        foreach (DqixAllFileEntry entry in entries)
        {
            // A .bin dialogue or label table has no name rule to find it, so its own header is read
            // here, on the worker, once. Every other family is name-only and costs nothing.
            DqixResourceCatalog.Classify(entry);
        }
        long classifyMs = watch.ElapsedMilliseconds;
        // The same pass again, in the same process, over entries that are already file-system warm. If
        // the first pass paid for first touch (virus scan, cold cache), this one is much cheaper.
        watch.Restart();
        foreach (DqixAllFileEntry entry in entries) DqixResourceCatalog.Classify(entry);
        long secondPassMs = watch.ElapsedMilliseconds;
        watch.Restart();
        TimeSpan cpuAfterClassify = self.TotalProcessorTime;
        long classifyCount = entries.Count;
        long headBytes = DqixStructureCheck.HeadBytesRead - bytesBefore;
        int gen0 = GC.CollectionCount(0) - gen0Before, gen1 = GC.CollectionCount(1) - gen1Before, gen2 = GC.CollectionCount(2) - gen2Before;
        watch.Restart();
        entries.Sort(delegate(DqixAllFileEntry left, DqixAllFileEntry right) { return StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath); });
        long sortMs = watch.ElapsedMilliseconds;
        LastStageTable = "walk " + walkMs + " ms / CPU " + (long)(cpuAfterWalk - cpuAtStart).TotalMilliseconds + " ms for " + seen + " file(s); classify " + classifyCount + " entr(ies) " +
            classifyMs + " ms / CPU " + (long)(cpuAfterClassify - cpuAfterWalk).TotalMilliseconds + " ms, same pass again " + secondPassMs + " ms (GC gen0/gen1/gen2 " + gen0 + "/" + gen1 + "/" + gen2 + "); sort " + sortMs + " ms; build total " +
            (walkMs + classifyMs + sortMs) + " ms; " + DqixResourceCatalog.HeadReadTable() +
            "; head bytes read " + headBytes + " over " + DqixResourceCatalog.HeadReads + " file(s); " +
            DqixResourceCatalog.ClassifyWorkTable();
        return entries;
    }
}
