using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// Native .NET file walking avoids a PowerShell provider invocation for every
// ancestor of every generated file. All paths, links and bytes remain checked.
public static class DqixPreparationFiles
{
    public const string Version = "dqix-preparation-files-1";
    public sealed class ReceiptFile
    {
        public string Path, SHA256;
        public long Bytes;
    }
    public static string LocalPath(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A local path is required.");
        string full = System.IO.Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || full.IndexOf(':', 2) >= 0)
            throw new IOException("A normal local drive path is required.");
        for (string p = full; !String.IsNullOrEmpty(p); p = System.IO.Path.GetDirectoryName(p))
        {
            try
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse-point path rejected: \"" + p + "\" is reached through a link (a junction or a symbolic link), which is not allowed here.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }
    static string Root(string path) { return LocalPath(path).TrimEnd('\\') + "\\"; }
    static bool Inside(string path, string root) { return path.StartsWith(root, StringComparison.OrdinalIgnoreCase); }
    [ThreadStatic] static byte[] hashBuffer;
    // A stage receipt records how long the stage took, which preparation version wrote it and the
    // global build fingerprints of the source tree that wrote it, so its whole-file hash changes
    // between identical runs or builds. A checkpoint pin hashes the receipt with those fields masked
    // out: the stage identity, dependencies and output file hashes stay covered. PreparationVersion,
    // Fingerprint and ApplicationFingerprint stay in the receipt for diagnosis, but they are labels
    // about the build that made the receipt, not stage outputs; a version, timestamp or global build
    // label change alone must not change a checkpoint or make a reused unchanged stage fail.
    static readonly Regex ReceiptTiming = new Regex(
        "\"(ActionMilliseconds|TotalMilliseconds|InventoryGenerationMilliseconds)\"\\s*:\\s*[^,\\r\\n}]*", RegexOptions.CultureInvariant);
    static readonly Regex ReceiptCreationVersion = new Regex(
        "\"PreparationVersion\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.CultureInvariant);
    static readonly Regex ReceiptBuildLabels = new Regex(
        "\"(ApplicationFingerprint|Fingerprint)\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.CultureInvariant);

    static string ReceiptHashText(string text)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(new UTF8Encoding(false).GetBytes(text))).Replace("-", "");
    }

    public static string ReceiptPin(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string text = File.ReadAllText(LocalPath(path));
        text = ReceiptTiming.Replace(text, "\"$1\":0");
        text = ReceiptCreationVersion.Replace(text, "\"PreparationVersion\":\"\"");
        text = ReceiptBuildLabels.Replace(text, "\"$1\":\"\"");
        return ReceiptHashText(text);
    }

    // Pins written before the global build labels were excluded masked only the timing fields and
    // PreparationVersion. Keep accepting those pins and the timing-only pins of even older
    // checkpoints so existing workspaces stay readable without a rewrite.
    static string ReceiptPinBeforeBuildLabels(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string text = File.ReadAllText(LocalPath(path));
        text = ReceiptTiming.Replace(text, "\"$1\":0");
        text = ReceiptCreationVersion.Replace(text, "\"PreparationVersion\":\"\"");
        return ReceiptHashText(text);
    }

    static string ReceiptPinTimingOnly(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string text = File.ReadAllText(LocalPath(path));
        text = ReceiptTiming.Replace(text, "\"$1\":0");
        return ReceiptHashText(text);
    }

    /// <summary>Accepts the current pin, the earlier version-only pin, the timing-only pin, and the whole-file receipt hash.</summary>
    public static bool ReceiptPinMatches(string path, string pin, CancellationToken token)
    {
        if (String.IsNullOrEmpty(pin)) return false;
        if (String.Equals(ReceiptPin(path, token), pin, StringComparison.OrdinalIgnoreCase)) return true;
        if (String.Equals(ReceiptPinBeforeBuildLabels(path, token), pin, StringComparison.OrdinalIgnoreCase)) return true;
        if (String.Equals(ReceiptPinTimingOnly(path, token), pin, StringComparison.OrdinalIgnoreCase)) return true;
        return String.Equals(Hash(path, token), pin, StringComparison.OrdinalIgnoreCase);
    }

    public static string Hash(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        path = LocalPath(path);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = SHA256.Create())
        {
            byte[] buffer = hashBuffer;
            if (buffer == null) { buffer = new byte[65536]; hashBuffer = buffer; }
            int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
            { token.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, count, buffer, 0); }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }
    }
    static void Unwrap(AggregateException error)
    {
        OperationCanceledException cancelled = error.InnerException as OperationCanceledException;
        if (cancelled != null) throw cancelled;
        if (error.InnerException != null) throw error.InnerException;
        throw error;
    }
    static IEnumerable<string> Walk(string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); LocalPath(directory);
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            token.ThrowIfCancellationRequested();
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse-point path rejected: \"" + entry + "\" is reached through a link (a junction or a symbolic link), which is not allowed here.");
            if ((attributes & FileAttributes.Directory) != 0)
            { foreach (string file in Walk(entry, token)) yield return file; }
            else yield return entry;
        }
    }
    public static ReceiptFile[] Capture(string directory, string dataRoot, CancellationToken token)
    {
        string data = Root(dataRoot), target = Root(directory);
        if (!Inside(target, data)) throw new IOException("Stage output escapes data workspace.");
        var paths = new List<string>();
        foreach (string path in Walk(target, token))
        {
            string full = System.IO.Path.GetFullPath(path);
            if (!Inside(full, target)) throw new IOException("Stage output escapes target.");
            paths.Add(full);
        }
        // Every file still gets the full Hash() link check and SHA256; only the work
        // now overlaps across files (a stage such as textures writes tens of thousands).
        ReceiptFile[] computed = new ReceiptFile[paths.Count];
        Action<int> hashOne = delegate(int i)
        {
            string full = paths[i];
            computed[i] = new ReceiptFile { Path = full.Substring(data.Length), SHA256 = Hash(full, token), Bytes = new FileInfo(full).Length };
        };
        if (paths.Count >= 2)
        {
            var options = new System.Threading.Tasks.ParallelOptions();
            options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            try { System.Threading.Tasks.Parallel.For(0, paths.Count, options, hashOne); }
            catch (AggregateException error) { Unwrap(error); }
        }
        else if (paths.Count == 1) hashOne(0);
        var files = new List<ReceiptFile>(computed);
        files.Sort(delegate(ReceiptFile a, ReceiptFile b) { return StringComparer.Ordinal.Compare(a.Path, b.Path); });
        return files.ToArray();
    }
    public static void Verify(string directory, string dataRoot, string[] paths, string[] hashes, CancellationToken token)
    {
        string data = Root(dataRoot), target = Root(directory);
        if (!Inside(target, data) || paths == null || hashes == null || paths.Length == 0 || paths.Length != hashes.Length)
            throw new IOException("Invalid stage output receipt.");
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] fullPaths = new string[paths.Length];
        string[] preErrors = new string[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(paths[i]) || System.IO.Path.IsPathRooted(paths[i])) { preErrors[i] = "Stage receipt must use relative paths."; continue; }
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(data, paths[i]));
            if (!expected.Add(full)) { preErrors[i] = "Duplicate stage output."; continue; }
            fullPaths[i] = full;
        }
        string[] errors = new string[paths.Length];
        Action<int> checkOne = delegate(int i)
        {
            if (preErrors[i] != null) { errors[i] = preErrors[i]; return; }
            token.ThrowIfCancellationRequested();
            if (!Inside(fullPaths[i], target) || !String.Equals(Hash(fullPaths[i], token), hashes[i], StringComparison.OrdinalIgnoreCase))
                errors[i] = "Stage output changed; use -Force for a fresh build. Existing data is retained.";
        };
        if (paths.Length >= 2)
        {
            var options = new System.Threading.Tasks.ParallelOptions();
            options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
            try { System.Threading.Tasks.Parallel.For(0, paths.Length, options, checkOne); }
            catch (AggregateException error) { Unwrap(error); }
        }
        else if (paths.Length == 1) checkOne(0);
        for (int i = 0; i < errors.Length; i++) if (errors[i] != null) throw new IOException(errors[i]);
        int actual = 0;
        foreach (string path in Walk(target, token))
        {
            if (!expected.Contains(System.IO.Path.GetFullPath(path))) throw new IOException("Stage output file set changed.");
            actual++;
        }
        if (actual != expected.Count) throw new IOException("Stage output file set changed.");
    }
}
