using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;

// Application-wide shared thumbnail scheduler (Phase 4 of the high-performance thumbnail
// directive). One scheduler serves every model viewer in the process for one prepared
// workspace. Work is coalesced by the canonical master key from DqixThumbnailIdentity, so
// several viewers (or several display sizes of one model) share one generation job.
//
// Priority order (highest first):
//   Selected   - the selected asset and explicit user retry
//   Visible    - visible viewport thumbnails
//   Prefetch   - bounded prefetch of nearby assets
//   Background - the rest of the current filter
//   Idle       - unvisited assets during idle time (smallest extension to the 2026-12-27
//                contract enum; keeps the four contract values and gives the five levels
//                named by the directive their own level)
//
// FIFO inside one level. Queues are bounded (MaxQueued); lowest-priority oldest work is
// dropped first and never Selected or in-flight work. Callbacks run on worker threads and
// never under a scheduler lock; UI owners marshal to their own thread.

public enum DqixThumbnailPriority
{
    Idle = -1,
    Background = 0,
    Prefetch = 1,
    Visible = 2,
    Selected = 3
}

public enum DqixThumbnailStatus { Ready, Unavailable, Cancelled, Miss, Failed }

public sealed class DqixThumbnailRequest
{
    public string RequestId = "";
    public DqixModelContext Context;
    public DqixThumbnailIdentity Identity;
    public DqixThumbnailPriority Priority = DqixThumbnailPriority.Visible;
    public bool CacheOnly;
    public Action<DqixThumbnailResult> Completed;
}

public sealed class DqixThumbnailResult
{
    public string RequestId;
    public DqixThumbnailIdentity Identity;
    public string MasterKey;
    public DqixThumbnailStatus Status;
    public Bitmap Image;
    public DqixThumbnailMasterEntry Master;
    public DqixThumbnailCacheHit CacheHit;
    public bool FromMasterCache;
    public bool ResizedFromMaster;
    public DqixThumbnailGeneratorKind Generator;
    public DqixThumbnailFallbackReason FallbackReason;
    public string UnavailableReason;
    public double ElapsedMs;
}

public sealed class DqixThumbnailSubscription : IDisposable
{
    readonly DqixThumbnailScheduler scheduler;
    internal readonly string JobKey;
    internal int PriorityValue;
    internal int Delivered;
    internal bool OneShot;
    internal Action<DqixThumbnailResult> CompletedOnce;
    internal volatile DqixThumbnailResult ResultValue;

    internal DqixThumbnailSubscription(DqixThumbnailScheduler scheduler, string jobKey, string id,
        DqixThumbnailIdentity identity, DqixThumbnailPriority priority)
    {
        this.scheduler = scheduler;
        JobKey = jobKey;
        Id = id;
        Identity = identity;
        PriorityValue = (int)priority;
    }

    public string Id { get; private set; }
    public DqixThumbnailIdentity Identity { get; private set; }
    public DqixThumbnailPriority Priority { get { return (DqixThumbnailPriority)Volatile.Read(ref PriorityValue); } }
    public DqixThumbnailResult Result { get { return ResultValue; } }
    public event Action<DqixThumbnailResult> Changed;

    internal void RaiseChanged(DqixThumbnailResult result)
    {
        Action<DqixThumbnailResult> handler = Changed;
        if (handler == null) return;
        try { handler(result); }
        catch (Exception error) { Trace.TraceError("Thumbnail subscriber callback: " + error.Message); }
    }

    public void Cancel() { scheduler.Cancel(this); }
    public void Dispose() { scheduler.Cancel(this); }
}

public sealed class DqixThumbnailScheduler : IDisposable
{
    public const int DefaultMaxWorkers = 4;   // Phase 1: scaling stops at 4 workers
    public const int MaxQueued = 512;         // bounded per scheduler; lowest-priority oldest dropped first

    sealed class Job
    {
        public string MasterKey;
        public DqixThumbnailIdentity MasterIdentity;
        public DqixModelContext Context;
        public int Priority;
        public DqixThumbnailPriority RequestPriority;
        public long Sequence;
        public readonly List<DqixThumbnailSubscription> Subscribers = new List<DqixThumbnailSubscription>();
        public CancellationTokenSource Cancellation;
        public bool Running;
        public bool Done;
    }

    readonly IDqixThumbnailGenerator generator;
    readonly DqixThumbnailCache cache;
    readonly int maxWorkers;
    readonly object gate = new object();
    readonly List<Job> queued = new List<Job>();
    readonly Dictionary<string, Job> jobs = new Dictionary<string, Job>(StringComparer.Ordinal);
    readonly List<DqixThumbnailSubscription> activeSubscriptions = new List<DqixThumbnailSubscription>();
    readonly CancellationTokenSource shutdown = new CancellationTokenSource();
    readonly Thread[] workers;
    bool paused, stopping, disposed;
    int activeWorkers, pendingCallbacks, pendingCancels, workersExited, shutdownCancelPending;
    long sequenceCounter, subscriptionCounter;

    public DqixThumbnailScheduler(IDqixThumbnailGenerator generator, DqixThumbnailCache cache, int maxWorkers = DefaultMaxWorkers)
    {
        if (generator == null) throw new ArgumentNullException("generator");
        if (cache == null) throw new ArgumentNullException("cache");
        this.generator = generator;
        this.cache = cache;
        int requested = maxWorkers <= 0 ? DefaultMaxWorkers : maxWorkers;
        if (requested == DefaultMaxWorkers && Environment.ProcessorCount < DefaultMaxWorkers) requested = Environment.ProcessorCount;
        this.maxWorkers = Math.Max(1, Math.Min(8, requested));
        workers = new Thread[this.maxWorkers];
        for (int i = 0; i < workers.Length; i++)
        {
            Thread worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.BelowNormal;
            worker.Name = "DqixThumbnailWorker-" + (i + 1).ToString();
            workers[i] = worker;
            worker.Start();
        }
    }

    public int MaxWorkers { get { return maxWorkers; } }

    public int ActiveWorkers { get { lock (gate) return activeWorkers; } }

    public int QueuedCount { get { lock (gate) return queued.Count; } }

    public bool IsPaused { get { lock (gate) return paused; } }

    public bool IsQuiescent
    {
        get
        {
            lock (gate) return queued.Count == 0 && activeWorkers == 0 && pendingCallbacks == 0 && pendingCancels == 0;
        }
    }

    // Configured product worker count: DQIX_THUMBNAIL_WORKERS (1..8) when valid, else the
    // measured default. Kept as one resolver so the browser and benchmarks agree.
    public static int ConfiguredMaxWorkers()
    {
        string text = Environment.GetEnvironmentVariable("DQIX_THUMBNAIL_WORKERS");
        int value;
        if (!String.IsNullOrEmpty(text) && Int32.TryParse(text.Trim(), out value) && value >= 1 && value <= 8) return value;
        return DefaultMaxWorkers;
    }

    public DqixThumbnailSubscription Subscribe(DqixThumbnailRequest request)
    {
        if (request == null) throw new ArgumentNullException("request");
        if (request.Identity == null) throw new ArgumentNullException("Identity");
        string id = String.IsNullOrEmpty(request.RequestId) ? "thumb-" + Interlocked.Increment(ref subscriptionCounter).ToString() : request.RequestId;
        return Submit(request, id, false, null);
    }

    public void Request(DqixThumbnailRequest request)
    {
        if (request == null) throw new ArgumentNullException("request");
        if (request.Identity == null) throw new ArgumentNullException("Identity");
        string id = String.IsNullOrEmpty(request.RequestId) ? "thumb-" + Interlocked.Increment(ref subscriptionCounter).ToString() : request.RequestId;
        Submit(request, id, true, request.Completed);
    }

    DqixThumbnailSubscription Submit(DqixThumbnailRequest request, string id, bool oneShot, Action<DqixThumbnailResult> completed)
    {
        DqixThumbnailIdentity displayIdentity = request.Identity;
        DqixThumbnailIdentity masterIdentity = displayIdentity.ToMaster();
        string masterKey = masterIdentity.MasterKey;
        DqixThumbnailSubscription subscription = new DqixThumbnailSubscription(this, masterKey, id, displayIdentity, request.Priority);
        subscription.OneShot = oneShot;
        subscription.CompletedOnce = completed;

        // Cache-first: a hit never starts a worker. Lookup validates the live identity hashes
        // and the exact fingerprint before pixels or an unavailable record are returned.
        Stopwatch lookupClock = Stopwatch.StartNew();
        DqixThumbnailLookup hit = null;
        try { hit = cache.Lookup(displayIdentity, CancellationToken.None); }
        catch (Exception error) { Trace.TraceError("Thumbnail cache lookup: " + error.Message); hit = null; }
        if (hit != null && (hit.Found || hit.Hit == DqixThumbnailCacheHit.Unavailable))
        {
            DqixThumbnailResult cached = new DqixThumbnailResult();
            cached.RequestId = id;
            cached.Identity = displayIdentity;
            cached.MasterKey = masterKey;
            cached.Master = hit.Master;
            cached.CacheHit = hit.Hit;
            cached.FromMasterCache = true;
            cached.ResizedFromMaster = hit.Found && !(displayIdentity.Width == DqixThumbnailContract.MasterWidth && displayIdentity.Height == DqixThumbnailContract.MasterHeight);
            cached.ElapsedMs = lookupClock.Elapsed.TotalMilliseconds;
            if (hit.Found)
            {
                cached.Status = DqixThumbnailStatus.Ready;
                cached.Image = hit.Image;
                cached.Generator = GeneratorOf(cached.Master);
                cached.FallbackReason = FallbackReasonOf(cached.Master);
            }
            else
            {
                cached.Status = DqixThumbnailStatus.Unavailable;
                cached.UnavailableReason = hit.UnavailableReason ?? "Unavailable";
            }
            subscription.ResultValue = cached;
            if (oneShot) QueueCallback(delegate { Deliver(subscription, cached); });
            return subscription;
        }
        if (request.CacheOnly)
        {
            DqixThumbnailResult miss = new DqixThumbnailResult();
            miss.RequestId = id;
            miss.Identity = displayIdentity;
            miss.MasterKey = masterKey;
            miss.Status = DqixThumbnailStatus.Miss;
            miss.CacheHit = DqixThumbnailCacheHit.Miss;
            miss.FromMasterCache = true;
            miss.ElapsedMs = lookupClock.Elapsed.TotalMilliseconds;
            subscription.ResultValue = miss;
            if (oneShot) QueueCallback(delegate { Deliver(subscription, miss); });
            return subscription;
        }

        List<Job> dropped = null;
        List<DqixThumbnailSubscription> immediateCancelled = null;
        List<DqixThumbnailResult> immediateResults = null;
        List<CancellationTokenSource> cancelDisposals = null;
        bool queuedNew = false;
        lock (gate)
        {
            if (stopping || disposed)
            {
                DqixThumbnailResult cancelled = CancelledResult(subscription);
                subscription.ResultValue = cancelled;
                immediateCancelled = new List<DqixThumbnailSubscription>();
                immediateCancelled.Add(subscription);
                immediateResults = new List<DqixThumbnailResult>();
                immediateResults.Add(cancelled);
            }
            else
            {
                Job job;
                if (jobs.TryGetValue(masterKey, out job) && !job.Done)
                {
                    job.Subscribers.Add(subscription);
                    activeSubscriptions.Add(subscription);
                    int priority = (int)request.Priority;
                    if (!job.Running && priority > job.Priority)
                    {
                        job.Priority = priority;
                        job.Sequence = ++sequenceCounter;
                        Monitor.PulseAll(gate);
                    }
                }
                else
                {
                    int priority = (int)request.Priority;
                    if (queued.Count >= MaxQueued)
                    {
                        Job victim = OldestDroppableLocked();
                        if (victim != null)
                        {
                            queued.Remove(victim);
                            victim.Done = true;
                            jobs.Remove(victim.MasterKey);
                            dropped = new List<Job>();
                            dropped.Add(victim);
                        }
                        else if (priority < (int)DqixThumbnailPriority.Selected)
                        {
                            DqixThumbnailResult cancelled = CancelledResult(subscription);
                            subscription.ResultValue = cancelled;
                            immediateCancelled = new List<DqixThumbnailSubscription>();
                            immediateCancelled.Add(subscription);
                            immediateResults = new List<DqixThumbnailResult>();
                            immediateResults.Add(cancelled);
                        }
                    }
                    if (immediateCancelled == null)
                    {
                        job = new Job();
                        job.MasterKey = masterKey;
                        job.MasterIdentity = masterIdentity;
                        job.Context = request.Context;
                        job.Priority = priority;
                        job.RequestPriority = request.Priority;
                        job.Sequence = ++sequenceCounter;
                        job.Subscribers.Add(subscription);
                        jobs[masterKey] = job;
                        queued.Add(job);
                        activeSubscriptions.Add(subscription);
                        queuedNew = true;
                        Monitor.PulseAll(gate);
                    }
                }
            }
        }
        if (dropped != null)
        {
            DispatchDropped(dropped);
            cancelDisposals = new List<CancellationTokenSource>();
            foreach (Job job in dropped) if (job.Cancellation != null) cancelDisposals.Add(job.Cancellation);
        }
        if (immediateCancelled != null)
        {
            for (int i = 0; i < immediateCancelled.Count; i++)
            {
                DqixThumbnailSubscription sub = immediateCancelled[i];
                DqixThumbnailResult result = immediateResults[i];
                sub.Delivered = 1;
                if (sub.OneShot)
                {
                    DqixThumbnailSubscription capturedSub = sub;
                    DqixThumbnailResult capturedResult = result;
                    QueueCallback(delegate { Deliver(capturedSub, capturedResult); });
                }
            }
        }
        if (cancelDisposals != null)
        {
            foreach (CancellationTokenSource cts in cancelDisposals) { try { cts.Dispose(); } catch (Exception) { } }
        }
        return subscription;
    }

    static DqixThumbnailResult CancelledResult(DqixThumbnailSubscription subscription)
    {
        DqixThumbnailResult result = new DqixThumbnailResult();
        result.RequestId = subscription.Id;
        result.Identity = subscription.Identity;
        result.MasterKey = subscription.JobKey;
        result.Status = DqixThumbnailStatus.Cancelled;
        result.CacheHit = DqixThumbnailCacheHit.Miss;
        return result;
    }

    static DqixThumbnailGeneratorKind GeneratorOf(DqixThumbnailMasterEntry entry)
    {
        if (entry == null || String.IsNullOrEmpty(entry.Generator)) return DqixThumbnailGeneratorKind.None;
        if (String.Equals(entry.Generator, "Native", StringComparison.OrdinalIgnoreCase)) return DqixThumbnailGeneratorKind.Native;
        if (String.Equals(entry.Generator, "Converter", StringComparison.OrdinalIgnoreCase)) return DqixThumbnailGeneratorKind.Converter;
        return DqixThumbnailGeneratorKind.None;
    }

    static DqixThumbnailFallbackReason FallbackReasonOf(DqixThumbnailMasterEntry entry)
    {
        if (entry == null || String.IsNullOrEmpty(entry.FallbackReason)) return DqixThumbnailFallbackReason.None;
        try { return (DqixThumbnailFallbackReason)Enum.Parse(typeof(DqixThumbnailFallbackReason), entry.FallbackReason, true); }
        catch (Exception) { return DqixThumbnailFallbackReason.None; }
    }

    Job OldestDroppableLocked()
    {
        // Oldest Idle first, then Background, Prefetch and Visible. Selected is never dropped.
        for (int level = (int)DqixThumbnailPriority.Idle; level <= (int)DqixThumbnailPriority.Visible; level++)
        {
            Job oldest = null;
            foreach (Job job in queued)
            {
                if (job.Running || job.Priority != level) continue;
                if (oldest == null || job.Sequence < oldest.Sequence) oldest = job;
            }
            if (oldest != null) return oldest;
        }
        return null;
    }

    void DispatchDropped(List<Job> dropped)
    {
        List<KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>> deliveries = new List<KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>>();
        lock (gate)
        {
            foreach (Job job in dropped)
            {
                foreach (DqixThumbnailSubscription sub in job.Subscribers)
                {
                    if (sub.OneShot == false && sub.Delivered == 0)
                    {
                        DqixThumbnailResult result = new DqixThumbnailResult();
                        result.RequestId = sub.Id;
                        result.Identity = sub.Identity;
                        result.MasterKey = job.MasterKey;
                        result.Status = DqixThumbnailStatus.Cancelled;
                        result.CacheHit = DqixThumbnailCacheHit.Miss;
                        sub.ResultValue = result;
                        sub.Delivered = 1;
                        activeSubscriptions.Remove(sub);
                        deliveries.Add(new KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>(sub, result));
                    }
                    else if (sub.OneShot)
                    {
                        DqixThumbnailResult result = new DqixThumbnailResult();
                        result.RequestId = sub.Id;
                        result.Identity = sub.Identity;
                        result.MasterKey = job.MasterKey;
                        result.Status = DqixThumbnailStatus.Cancelled;
                        result.CacheHit = DqixThumbnailCacheHit.Miss;
                        sub.ResultValue = result;
                        sub.Delivered = 1;
                        activeSubscriptions.Remove(sub);
                        deliveries.Add(new KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>(sub, result));
                    }
                }
                job.Subscribers.Clear();
            }
        }
        foreach (KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult> item in deliveries)
        {
            DqixThumbnailSubscription sub = item.Key;
            DqixThumbnailResult result = item.Value;
            if (sub.OneShot) QueueCallback(delegate { Deliver(sub, result); });
            else
            {
                sub.ResultValue = result;
                QueueCallback(delegate { sub.RaiseChanged(result); });
            }
        }
    }

    public void Reprioritize(DqixThumbnailSubscription subscription, DqixThumbnailPriority priority)
    {
        if (subscription == null) return;
        lock (gate)
        {
            if (subscription.Delivered != 0 || !activeSubscriptions.Contains(subscription)) return;
            int old = subscription.PriorityValue;
            Volatile.Write(ref subscription.PriorityValue, (int)priority);
            Job job;
            if (!jobs.TryGetValue(subscription.JobKey, out job) || job.Done) return;
            if (job.Running) return; // in-flight work cannot be demoted; it completes or is cancelled
            if (old == (int)priority) return;
            int best = Int32.MinValue;
            foreach (DqixThumbnailSubscription sub in job.Subscribers)
            {
                int p = Volatile.Read(ref sub.PriorityValue);
                if (p > best) best = p;
            }
            if (best != job.Priority)
            {
                job.Priority = best;
                job.RequestPriority = (DqixThumbnailPriority)best;
                job.Sequence = ++sequenceCounter;
                Monitor.PulseAll(gate);
            }
        }
    }

    public void Reprioritize(string requestId, DqixThumbnailPriority priority)
    {
        if (String.IsNullOrEmpty(requestId)) return;
        List<DqixThumbnailSubscription> matches = new List<DqixThumbnailSubscription>();
        lock (gate)
        {
            foreach (DqixThumbnailSubscription sub in activeSubscriptions)
                if (String.Equals(sub.Id, requestId, StringComparison.Ordinal)) matches.Add(sub);
        }
        foreach (DqixThumbnailSubscription sub in matches) Reprioritize(sub, priority);
    }

    public void Cancel(DqixThumbnailSubscription subscription)
    {
        if (subscription == null) return;
        CancellationTokenSource toCancel = null;
        lock (gate)
        {
            if (subscription.Delivered != 0) return;
            subscription.Delivered = 1; // cancellation is delivered as "no result"; never fire callbacks
            activeSubscriptions.Remove(subscription);
            Job job;
            if (!jobs.TryGetValue(subscription.JobKey, out job) || job.Done) return;
            job.Subscribers.Remove(subscription);
            if (job.Running)
            {
                if (job.Subscribers.Count == 0 && job.Cancellation != null) toCancel = job.Cancellation;
            }
            else
            {
                if (job.Subscribers.Count == 0)
                {
                    queued.Remove(job);
                    job.Done = true;
                    jobs.Remove(job.MasterKey);
                    if (job.Cancellation != null) toCancel = job.Cancellation;
                }
                else
                {
                    int best = Int32.MinValue;
                    foreach (DqixThumbnailSubscription sub in job.Subscribers)
                    {
                        int p = Volatile.Read(ref sub.PriorityValue);
                        if (p > best) best = p;
                    }
                    if (best != job.Priority)
                    {
                        job.Priority = best;
                        job.RequestPriority = (DqixThumbnailPriority)best;
                        job.Sequence = ++sequenceCounter;
                        Monitor.PulseAll(gate);
                    }
                }
            }
        }
        if (toCancel != null) QueueCancel(toCancel);
    }

    public void Cancel(string requestId)
    {
        if (String.IsNullOrEmpty(requestId)) return;
        while (true)
        {
            DqixThumbnailSubscription match = null;
            lock (gate)
            {
                foreach (DqixThumbnailSubscription sub in activeSubscriptions)
                    if (String.Equals(sub.Id, requestId, StringComparison.Ordinal)) { match = sub; break; }
            }
            if (match == null) return;
            Cancel(match);
        }
    }

    public void CancelAll()
    {
        List<DqixThumbnailSubscription> snapshot;
        lock (gate) snapshot = new List<DqixThumbnailSubscription>(activeSubscriptions);
        foreach (DqixThumbnailSubscription sub in snapshot) Cancel(sub);
    }

    public void Pause() { lock (gate) paused = true; }

    public void Resume()
    {
        lock (gate)
        {
            if (stopping || disposed) return;
            paused = false;
            Monitor.PulseAll(gate);
        }
    }

    public void ClearQueued()
    {
        List<Job> dropped;
        lock (gate)
        {
            dropped = new List<Job>(queued);
            queued.Clear();
            foreach (Job job in dropped)
            {
                job.Done = true;
                jobs.Remove(job.MasterKey);
            }
            Monitor.PulseAll(gate);
        }
        if (dropped.Count == 0) return;
        DispatchDropped(dropped);
        foreach (Job job in dropped) if (job.Cancellation != null) { try { job.Cancellation.Dispose(); } catch (Exception) { } }
    }

    public bool WaitForIdle(int millisecondsTimeout)
    {
        if (millisecondsTimeout < 0) throw new ArgumentOutOfRangeException("millisecondsTimeout");
        Stopwatch clock = Stopwatch.StartNew();
        lock (gate)
        {
            while (queued.Count > 0 || activeWorkers > 0 || pendingCallbacks > 0 || pendingCancels > 0)
            {
                int remaining = millisecondsTimeout - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0) return false;
                Monitor.Wait(gate, remaining);
            }
            return true;
        }
    }

    public void BeginShutdown()
    {
        List<Job> dropped;
        lock (gate)
        {
            if (stopping) return;
            stopping = true;
            paused = false;
            dropped = new List<Job>(queued);
            queued.Clear();
            foreach (Job job in dropped)
            {
                job.Done = true;
                jobs.Remove(job.MasterKey);
                foreach (DqixThumbnailSubscription sub in job.Subscribers)
                {
                    DqixThumbnailResult result = new DqixThumbnailResult();
                    result.RequestId = sub.Id;
                    result.Identity = sub.Identity;
                    result.MasterKey = job.MasterKey;
                    result.Status = DqixThumbnailStatus.Cancelled;
                    result.CacheHit = DqixThumbnailCacheHit.Miss;
                    sub.ResultValue = result;
                    activeSubscriptions.Remove(sub);
                }
                job.Subscribers.Clear();
            }
            shutdownCancelPending = 1;
            Monitor.PulseAll(gate);
        }
        foreach (Job job in dropped) if (job.Cancellation != null) { try { job.Cancellation.Dispose(); } catch (Exception) { } }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { shutdown.Cancel(); }
            catch (Exception error) { Trace.TraceError("Thumbnail shutdown cancel: " + error.Message); }
            finally
            {
                lock (gate)
                {
                    shutdownCancelPending = 0;
                    Monitor.PulseAll(gate);
                }
            }
        });
    }

    public bool WaitForShutdown(int millisecondsTimeout)
    {
        if (millisecondsTimeout < 0) throw new ArgumentOutOfRangeException("millisecondsTimeout");
        BeginShutdown();
        Stopwatch clock = Stopwatch.StartNew();
        lock (gate)
        {
            while (workersExited < workers.Length || activeWorkers > 0 || pendingCallbacks > 0 || pendingCancels > 0 || shutdownCancelPending != 0)
            {
                int remaining = millisecondsTimeout - (int)clock.ElapsedMilliseconds;
                if (remaining <= 0) return false;
                Monitor.Wait(gate, remaining);
            }
            return true;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
        }
        BeginShutdown();
    }

    void WorkerLoop()
    {
        try
        {
            while (true)
            {
                Job job = null;
                lock (gate)
                {
                    while (true)
                    {
                        if (stopping) return;
                        if (!paused && queued.Count > 0)
                        {
                            job = TakeNextLocked();
                            if (job != null)
                            {
                                job.Running = true;
                                activeWorkers++;
                                job.Cancellation = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
                                break;
                            }
                        }
                        Monitor.Wait(gate);
                        if (stopping) return;
                    }
                }
                RunJob(job);
            }
        }
        catch (Exception error)
        {
            Trace.TraceError("Thumbnail scheduler worker: " + error.Message);
        }
        finally
        {
            lock (gate)
            {
                workersExited++;
                Monitor.PulseAll(gate);
            }
        }
    }

    Job TakeNextLocked()
    {
        Job best = null;
        for (int i = 0; i < queued.Count; i++)
        {
            Job candidate = queued[i];
            if (candidate.Done || candidate.Running) continue;
            if (best == null || candidate.Priority > best.Priority ||
                (candidate.Priority == best.Priority && candidate.Sequence < best.Sequence)) best = candidate;
        }
        if (best != null) queued.Remove(best);
        return best;
    }

    void RunJob(Job job)
    {
        DqixThumbnailGenerateResult generated = null;
        DqixThumbnailStatus status = DqixThumbnailStatus.Failed;
        string unavailableReason = "";
        string failureDetail = "";
        Stopwatch clock = Stopwatch.StartNew();
        CancellationToken token = job.Cancellation.Token;
        try
        {
            DqixThumbnailRequest request = new DqixThumbnailRequest();
            request.RequestId = job.MasterKey;
            request.Context = job.Context;
            request.Identity = job.MasterIdentity;
            request.Priority = job.RequestPriority;
            generated = generator.GenerateMaster(request, token);
            if (generated != null && generated.Success && generated.Image != null)
            {
                try
                {
                    cache.PutMaster(job.MasterIdentity, generated, CancellationToken.None);
                    status = DqixThumbnailStatus.Ready;
                }
                catch (Exception error)
                {
                    status = DqixThumbnailStatus.Failed;
                    unavailableReason = "MasterWriteFailed";
                    failureDetail = Shorten(error.Message);
                }
            }
            else if (generated != null && generated.Success)
            {
                status = DqixThumbnailStatus.Failed;
                unavailableReason = "EmptyMaster";
                failureDetail = "Generator returned success without a master image.";
            }
            else
            {
                status = DqixThumbnailStatus.Unavailable;
                unavailableReason = generated != null && !String.IsNullOrEmpty(generated.FailureReason) ? generated.FailureReason : "Unavailable";
                failureDetail = generated == null ? "Generator returned no result." : (generated.FailureDetail ?? "");
                try { cache.MarkUnavailable(job.MasterIdentity, job.MasterIdentity.Fingerprint, unavailableReason, failureDetail); }
                catch (Exception error) { Trace.TraceError("Thumbnail unavailable record: " + error.Message); }
            }
        }
        catch (OperationCanceledException)
        {
            status = DqixThumbnailStatus.Cancelled;
        }
        catch (Exception error)
        {
            status = DqixThumbnailStatus.Unavailable;
            unavailableReason = "GeneratorException";
            failureDetail = Shorten(error.Message);
            try { cache.MarkUnavailable(job.MasterIdentity, job.MasterIdentity.Fingerprint, unavailableReason, failureDetail); }
            catch (Exception markError) { Trace.TraceError("Thumbnail unavailable record: " + markError.Message); }
        }

        List<DqixThumbnailSubscription> subscribers;
        lock (gate)
        {
            subscribers = new List<DqixThumbnailSubscription>(job.Subscribers);
            job.Subscribers.Clear();
            job.Running = false;
            job.Done = true;
            jobs.Remove(job.MasterKey);
            activeWorkers--;
            foreach (DqixThumbnailSubscription sub in subscribers) activeSubscriptions.Remove(sub);
        }

        List<KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>> results = new List<KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>>();
        foreach (DqixThumbnailSubscription sub in subscribers)
        {
            if (Interlocked.CompareExchange(ref sub.Delivered, 1, 0) != 0) continue; // explicitly cancelled earlier
            DqixThumbnailResult result = new DqixThumbnailResult();
            result.RequestId = sub.Id;
            result.Identity = sub.Identity;
            result.MasterKey = job.MasterKey;
            result.Status = status;
            result.UnavailableReason = unavailableReason;
            result.ElapsedMs = generated != null && generated.ElapsedMs > 0 ? generated.ElapsedMs : clock.Elapsed.TotalMilliseconds;
            if (status == DqixThumbnailStatus.Ready)
            {
                try
                {
                    DqixThumbnailLookup lookup = cache.Lookup(sub.Identity, CancellationToken.None);
                    if (lookup != null && lookup.Found && lookup.Image != null)
                    {
                        result.Image = lookup.Image;
                        result.Master = lookup.Master;
                        result.CacheHit = lookup.Hit;
                        result.ResizedFromMaster = !(sub.Identity.Width == DqixThumbnailContract.MasterWidth && sub.Identity.Height == DqixThumbnailContract.MasterHeight);
                        result.Generator = generated.Generator;
                        result.FallbackReason = generated.FallbackReason;
                        if (result.Master == null && cache.Store != null)
                        {
                            DqixThumbnailMasterEntry entry;
                            if (cache.Store.TryGetEntry(job.MasterKey, out entry)) result.Master = entry;
                        }
                    }
                    else
                    {
                        result.Status = DqixThumbnailStatus.Failed;
                        result.UnavailableReason = "MasterReadFailed";
                    }
                }
                catch (Exception error)
                {
                    result.Status = DqixThumbnailStatus.Failed;
                    result.UnavailableReason = "MasterReadFailed";
                    Trace.TraceError("Thumbnail master read: " + error.Message);
                }
            }
            else if (status == DqixThumbnailStatus.Unavailable && generated != null)
            {
                result.Generator = generated.Generator;
                result.FallbackReason = generated.FallbackReason;
            }
            result.FromMasterCache = false;
            sub.ResultValue = result;
            results.Add(new KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult>(sub, result));
        }

        try { job.Cancellation.Dispose(); } catch (Exception) { }
        if (generated != null && generated.Image != null) { try { generated.Image.Dispose(); } catch (Exception) { } }

        foreach (KeyValuePair<DqixThumbnailSubscription, DqixThumbnailResult> item in results)
        {
            DqixThumbnailSubscription sub = item.Key;
            DqixThumbnailResult result = item.Value;
            QueueCallback(delegate { Deliver(sub, result); });
        }
        lock (gate) Monitor.PulseAll(gate);
    }

    void Deliver(DqixThumbnailSubscription sub, DqixThumbnailResult result)
    {
        if (sub == null) return;
        if (sub.OneShot)
        {
            Action<DqixThumbnailResult> callback = sub.CompletedOnce;
            if (callback != null)
            {
                try { callback(result); }
                catch (Exception error) { Trace.TraceError("Thumbnail completion callback: " + error.Message); }
            }
        }
        else sub.RaiseChanged(result);
    }

    void QueueCallback(Action action)
    {
        lock (gate) pendingCallbacks++;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { action(); }
            catch (Exception error) { Trace.TraceError("Thumbnail scheduler callback: " + error.Message); }
            finally
            {
                lock (gate)
                {
                    pendingCallbacks--;
                    Monitor.PulseAll(gate);
                }
            }
        });
    }

    void QueueCancel(CancellationTokenSource source)
    {
        if (source == null) return;
        lock (gate) pendingCancels++;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { source.Cancel(); }
            catch (ObjectDisposedException) { }
            catch (Exception error) { Trace.TraceError("Thumbnail request cancel: " + error.Message); }
            finally
            {
                lock (gate)
                {
                    pendingCancels--;
                    Monitor.PulseAll(gate);
                }
            }
        });
    }

    static string Shorten(string text)
    {
        if (String.IsNullOrEmpty(text)) return "";
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length <= 1024 ? text : text.Substring(0, 1024);
    }
}

// One shared scheduler + cache + generator per prepared workspace, so every viewer in the
// process (Models list, Models grid, Equipment & Items model thumbnails) subscribes to the
// same generation jobs. This is the application-wide service the directive asks for; the
// scheduler type itself stays single-instance testable as the contract specifies.
public sealed class DqixThumbnailSchedulerLease : IDisposable
{
    readonly Action release;
    int released;
    internal DqixThumbnailSchedulerLease(DqixThumbnailScheduler scheduler, DqixThumbnailCache cache, Action release)
    {
        Scheduler = scheduler;
        Cache = cache;
        this.release = release;
    }
    public DqixThumbnailScheduler Scheduler { get; private set; }
    public DqixThumbnailCache Cache { get; private set; }
    public void Release()
    {
        if (Interlocked.Exchange(ref released, 1) == 0 && release != null) release();
    }
    public void Dispose() { Release(); }
}

public static class DqixThumbnailSchedulerHost
{
    sealed class Entry
    {
        public DqixThumbnailScheduler Scheduler;
        public DqixThumbnailCache Cache;
        public IDqixThumbnailGenerator Generator;
        public int Leases;
    }

    static readonly object Gate = new object();
    static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

    public static DqixThumbnailSchedulerLease Acquire(string workspace, IDqixThumbnailGenerator generator, int maxWorkers)
    {
        if (generator == null) throw new ArgumentNullException("generator");
        string root = Path.GetFullPath(workspace ?? Environment.CurrentDirectory);
        string key = Path.Combine(root, "VIEWER_USER_DATA", "thumbnail-master-v1");
        Entry entry;
        bool created = false;
        lock (Gate)
        {
            if (!Entries.TryGetValue(key, out entry))
            {
                DqixThumbnailMasterStore store = new DqixThumbnailMasterStore(root);
                DqixThumbnailCache cache = new DqixThumbnailCache(store);
                DqixThumbnailScheduler scheduler = new DqixThumbnailScheduler(generator, cache, maxWorkers);
                entry = new Entry { Scheduler = scheduler, Cache = cache, Generator = generator, Leases = 0 };
                Entries[key] = entry;
                created = true;
            }
            entry.Leases++;
        }
        if (created) Trace.TraceInformation("Thumbnail scheduler created for " + root + " with " + entry.Scheduler.MaxWorkers + " worker(s).");
        DqixThumbnailSchedulerLease lease = new DqixThumbnailSchedulerLease(entry.Scheduler, entry.Cache,
            delegate { Release(key, entry); });
        return lease;
    }

    static void Release(string key, Entry entry)
    {
        bool dispose = false;
        lock (Gate)
        {
            entry.Leases--;
            if (entry.Leases <= 0)
            {
                Entries.Remove(key);
                dispose = true;
            }
        }
        if (!dispose) return;
        try
        {
            entry.Scheduler.BeginShutdown();
            entry.Scheduler.WaitForShutdown(2000);
            entry.Scheduler.Dispose();
        }
        catch (Exception error) { Trace.TraceError("Thumbnail scheduler release: " + error.Message); }
        try { entry.Cache.Dispose(); }
        catch (Exception error) { Trace.TraceError("Thumbnail cache dispose: " + error.Message); }
        IDisposable disposable = entry.Generator as IDisposable;
        if (disposable != null) { try { disposable.Dispose(); } catch (Exception) { } }
    }

    public static int ActiveSchedulerCount { get { lock (Gate) return Entries.Count; } }
}
