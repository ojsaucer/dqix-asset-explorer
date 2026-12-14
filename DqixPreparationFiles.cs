using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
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
    public static string Hash(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        path = LocalPath(path);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var sha = SHA256.Create())
        {
            byte[] buffer = new byte[65536]; int count;
            while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
            { token.ThrowIfCancellationRequested(); sha.TransformBlock(buffer, 0, count, buffer, 0); }
            sha.TransformFinalBlock(buffer, 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", "");
        }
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
        var files = new List<ReceiptFile>();
        foreach (string path in Walk(target, token))
        {
            // Hash() checks the entire ancestor chain immediately before opening
            // the file; avoid repeating that same walk here.
            string full = System.IO.Path.GetFullPath(path);
            if (!Inside(full, target)) throw new IOException("Stage output escapes target.");
            files.Add(new ReceiptFile { Path = full.Substring(data.Length), SHA256 = Hash(full, token), Bytes = new FileInfo(full).Length });
        }
        files.Sort(delegate(ReceiptFile a, ReceiptFile b) { return StringComparer.Ordinal.Compare(a.Path, b.Path); });
        return files.ToArray();
    }
    public static void Verify(string directory, string dataRoot, string[] paths, string[] hashes, CancellationToken token)
    {
        string data = Root(dataRoot), target = Root(directory);
        if (!Inside(target, data) || paths == null || hashes == null || paths.Length == 0 || paths.Length != hashes.Length)
            throw new IOException("Invalid stage output receipt.");
        var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < paths.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(paths[i]) || System.IO.Path.IsPathRooted(paths[i])) throw new IOException("Stage receipt must use relative paths.");
            string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(data, paths[i]));
            if (!expected.Add(full)) throw new IOException("Duplicate stage output.");
            if (!Inside(full, target) || !String.Equals(Hash(full, token), hashes[i], StringComparison.OrdinalIgnoreCase))
                throw new IOException("Stage output changed; use -Force for a fresh build. Existing data is retained.");
        }
        int actual = 0;
        foreach (string path in Walk(target, token))
        {
            if (!expected.Contains(System.IO.Path.GetFullPath(path))) throw new IOException("Stage output file set changed.");
            actual++;
        }
        if (actual != expected.Count) throw new IOException("Stage output file set changed.");
    }
}
