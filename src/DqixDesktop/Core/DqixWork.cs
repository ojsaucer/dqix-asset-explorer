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
// Proved head labels, kept in the workspace cache folder. A record is used only when the relative
// path, the size and the write time all match, so an edited file falls back to a fresh read.
public sealed class DqixHeadCache
{
    public static DqixHeadCache Shared;
    public const string FolderName = "cache";
    public const string FileName = "catalog-heads.tsv";
    private readonly string path;
    private readonly Dictionary<string, string[]> records = new Dictionary<string, string[]>(StringComparer.Ordinal);
    private int pending;

    public static DqixHeadCache Open(string root)
    {
        DqixHeadCache cache = new DqixHeadCache(root);
        Shared = cache;
        return cache;
    }

    public string CachePath { get { return path; } }
    public int RecordCount { get { return records.Count; } }

    private DqixHeadCache(string root)
    {
        path = Path.Combine(Path.Combine(root, FolderName), FileName);
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadAllLines(path))
        {
            string[] parts = line.Split('\t');
            if (parts.Length < 5) continue;
            records[parts[0]] = new string[] { parts[1], parts[2], parts[3], parts[4] };
        }
    }

    public bool TryGet(string relativePath, long size, long writeTicks, out string family, out string evidence)
    {
        family = null; evidence = null;
        string[] record;
        if (!records.TryGetValue(relativePath, out record)) return false;
        if (record[0] != size.ToString() || record[1] != writeTicks.ToString()) return false;
        family = record[2]; evidence = record[3];
        return true;
    }

    public void Put(string relativePath, long size, long writeTicks, string family, string evidence)
    {
        string[] record = new string[] { size.ToString(), writeTicks.ToString(), family ?? "unknown", (evidence ?? "none").Replace('\t', ' ') };
        records[relativePath] = record;
        if (++pending >= 64) Flush();
    }

    public void Flush()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            List<string> lines = new List<string>(records.Count);
            foreach (KeyValuePair<string, string[]> pair in records)
                lines.Add(pair.Key + "\t" + pair.Value[0] + "\t" + pair.Value[1] + "\t" + pair.Value[2] + "\t" + pair.Value[3]);
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(path, lines);
            pending = 0;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public static class DqixCatalogLoad
{
    // The stage table of the last build, in ms. Every number is a wall-clock measure of one named
    // step, so a slow catalog can be blamed on a step instead of a guess.
    public static string LastStageTable = "not run";
    // How many source-control leftovers this load left out of the list, for the All Files footer.
    public static int LastLeftoverCount;

    // Test seam: called at the start of a catalog walk so a test can hold the scan open.
    public static Action<string> BuildHook;
    public static List<DqixAllFileEntry> Build(string root, Func<bool> cancelled)
    {
        Action<string> hook = BuildHook;
        if (hook != null) hook(root);
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return new List<DqixAllFileEntry>();
        // Two clean phases, each with its own clock and no clock inside the other: one pass reads the
        // directory, one pass decides families. The old table measured every entry and put its own
        // stopwatch inside the span it measured, which made the classify line untrustworthy.
        DqixResourceCatalog.ResetHeadCounters();
        DqixHeadCache.Open(root);
        // CPU time beside wall time: under a heavy load wall time mostly measures the queue this process
        // waits in, while CPU time says how much work the pass really did.
        System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        TimeSpan cpuAtStart = self.TotalProcessorTime;
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        List<DqixAllFileEntry> entries = new List<DqixAllFileEntry>();
        int seen = 0;
        int leftovers = 0;
        foreach (DqixAllFileEntry entry in DqixAllFiles.EnumerateLazy(root))
        {
            if (++seen % 256 == 0 && cancelled != null && cancelled()) throw new OperationCanceledException();
            // A copy the source-control tool left behind is not part of the game. It stays out of the
            // list and is counted in the footer instead, so a user is never invited to open one.
            if (DqixCatalogPopulation.LeftoverOf(entry.RelativePath) != null) { leftovers++; continue; }
            entries.Add(entry);
        }
        LastLeftoverCount = leftovers;
        long walkMs = watch.ElapsedMilliseconds;
        TimeSpan cpuAfterWalk = self.TotalProcessorTime;
        int gen0Before = GC.CollectionCount(0), gen1Before = GC.CollectionCount(1), gen2Before = GC.CollectionCount(2);
        long bytesBefore = DqixStructureCheck.HeadBytesRead;
        watch.Restart();
        foreach (DqixAllFileEntry entry in entries)
        {
            // Names only. The load opens no asset file: a head-based label resolves when a file is
            // selected, previewed, or when a whole family is asked for in the background.
            DqixResourceCatalog.ClassifyName(entry);
        }
        long classifyMs = watch.ElapsedMilliseconds;
        // A load with no asset opens is the point of the split, so the second pass that used to prove
        // first-touch scanning is gone: there is no head pass on this path at all.
        long secondPassMs = 0;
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
