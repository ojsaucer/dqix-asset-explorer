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
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        DqixResourceCatalog.ResetHeadCounters();
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        int seen = 0;
        long classifyMs = 0, walkMs = 0, classifyCount = 0;
        foreach (DqixAllFileEntry entry in DqixAllFiles.EnumerateLazy(root))
        {
            if (++seen % 256 == 0 && cancelled != null && cancelled()) throw new OperationCanceledException();
            // A .bin dialogue or label table has no name rule to find it, so its own header is read
            // here, on the worker, once. Every other family is name-only and costs nothing.
            long before = watch.ElapsedMilliseconds;
            DqixResourceCatalog.Classify(entry);
            long spent = watch.ElapsedMilliseconds - before;
            classifyMs += spent; classifyCount++;
            entries.Add(entry);
        }
        walkMs = watch.ElapsedMilliseconds - classifyMs;
        long sortStart = watch.ElapsedMilliseconds;
        entries.Sort(delegate(DqixAllFileEntry left, DqixAllFileEntry right) { return StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath); });
        long sortMs = watch.ElapsedMilliseconds - sortStart;
        LastStageTable = "walk " + walkMs + " ms for " + seen + " file(s); classify " + classifyCount + " entr(ies) " +
            classifyMs + " ms; sort " + sortMs + " ms; build total " + watch.ElapsedMilliseconds + " ms; " +
            DqixResourceCatalog.HeadReadTable();
        return entries;
    }
}
