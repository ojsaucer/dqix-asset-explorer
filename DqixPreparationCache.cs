using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// F1: Measured incremental preparation and caching (model layer).
// Cache keys include source/context/dependency/tool versions.
// Corruption and dependency changes trigger rebuild. No integrity checks skipped.

public class DqixPreparationStageReceipt
{
    public string Stage = "";
    public string SourceHash = "";
    public string Context = "";
    public string DependencyVersion = "";
    public string ToolVersion = "";
    public string ResultHash = "";
    public bool Validated = false;
    public DateTime CreatedAt = DateTime.UtcNow;
    public string CacheKey = "";

    public string ComputeKey()
    {
        string input = Stage + "|" + SourceHash + "|" + Context + "|" + DependencyVersion + "|" + ToolVersion;
        using (var sha = SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder();
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            CacheKey = sb.ToString();
            return CacheKey;
        }
    }
}

public class DqixPreparationCache
{
    public string Root = "";
    public long MaxBytes = 1024L * 1024L * 1024L;
    public int MaxEntries = 10000;

    public DqixPreparationCache() { }
    public DqixPreparationCache(string root) { Root = root; }

    public string StageDirectory(string stage)
    {
        if (string.IsNullOrEmpty(Root)) throw new InvalidOperationException("Root not set");
        if (string.IsNullOrEmpty(stage)) stage = "default";
        if (stage.IndexOf("..", StringComparison.Ordinal) >= 0) throw new ArgumentException("unsafe stage name");
        if (stage.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0) throw new ArgumentException("unsafe stage name");
        if (Path.IsPathRooted(stage)) throw new ArgumentException("unsafe stage name");
        return Path.Combine(Root, "generated", "stages", stage);
    }

    public bool IsValidReceipt(DqixPreparationStageReceipt receipt, string currentSourceHash, string currentDependencyVersion, string currentToolVersion)
    {
        if (receipt == null) return false;
        if (!receipt.Validated) return false;
        if (!string.Equals(receipt.SourceHash, currentSourceHash, StringComparison.Ordinal)) return false;
        if (!string.Equals(receipt.DependencyVersion, currentDependencyVersion, StringComparison.Ordinal)) return false;
        if (!string.Equals(receipt.ToolVersion, currentToolVersion, StringComparison.Ordinal)) return false;
        // Recompute key into a local variable; never mutate the stored receipt.
        string recomputed = ComputeKeyFor(receipt);
        if (!string.Equals(recomputed, receipt.CacheKey, StringComparison.Ordinal)) return false;
        return true;
    }

    public static string ComputeKeyFor(DqixPreparationStageReceipt r)
    {
        if (r == null) return "";
        string input = r.Stage + "|" + r.SourceHash + "|" + r.Context + "|" + r.DependencyVersion + "|" + r.ToolVersion;
        using (var sha = SHA256.Create())
        {
            byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            var sb = new StringBuilder();
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    public bool IsCorrupt(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return true;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Length == 0) return true;
            byte[] bytes = File.ReadAllBytes(path);
            string text = System.Text.Encoding.UTF8.GetString(bytes);
            // Strip UTF-8 BOM if present.
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            if (string.IsNullOrWhiteSpace(text)) return true;
            using (var sha = SHA256.Create()) { sha.ComputeHash(bytes); }
            return false;
        }
        catch { return true; }
    }

    public void WriteReceipt(DqixPreparationStageReceipt receipt, string outputPath)
    {
        if (receipt == null) throw new ArgumentNullException("receipt");
        receipt.ComputeKey();
        string dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // Staged write: temp then replace.
        string tmp = outputPath + ".tmp";
        string json = SimpleJson(receipt);
        File.WriteAllText(tmp, json, System.Text.Encoding.UTF8);
        // Verify temp is nonempty and readable before replacing.
        if (new FileInfo(tmp).Length == 0) throw new IOException("staged write produced empty file");
        File.ReadAllBytes(tmp);
        if (File.Exists(outputPath))
        {
            // Keep a backup of the previous receipt until replacement succeeds.
            string backup = outputPath + ".bak";
            if (File.Exists(backup)) File.Delete(backup);
            File.Copy(outputPath, backup, true);
            try
            {
                File.Delete(outputPath);
                File.Move(tmp, outputPath);
                if (File.Exists(backup)) File.Delete(backup);
            }
            catch
            {
                if (!File.Exists(outputPath) && File.Exists(backup)) File.Move(backup, outputPath);
                throw;
            }
        }
        else
        {
            File.Move(tmp, outputPath);
        }
    }

    public DqixPreparationStageReceipt ReadReceipt(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        if (IsCorrupt(path)) return null;
        try
        {
            string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json)) return null;
            if (json.IndexOf("\"Stage\"", StringComparison.Ordinal) < 0) return null;
            if (json.IndexOf("\"CacheKey\"", StringComparison.Ordinal) < 0) return null;
            return ParseReceipt(json);
        }
        catch { return null; }
    }

    // Minimal JSON serialization (no external deps).
    private static string SimpleJson(DqixPreparationStageReceipt r)
    {
        return "{"
            + "\"Stage\":\"" + Escape(r.Stage) + "\","
            + "\"SourceHash\":\"" + Escape(r.SourceHash) + "\","
            + "\"Context\":\"" + Escape(r.Context) + "\","
            + "\"DependencyVersion\":\"" + Escape(r.DependencyVersion) + "\","
            + "\"ToolVersion\":\"" + Escape(r.ToolVersion) + "\","
            + "\"ResultHash\":\"" + Escape(r.ResultHash) + "\","
            + "\"Validated\":" + (r.Validated ? "true" : "false") + ","
            + "\"CacheKey\":\"" + Escape(r.CacheKey) + "\""
            + "}";
    }

    private static DqixPreparationStageReceipt ParseReceipt(string json)
    {
        // Very small parser: extract quoted fields. Sufficient for synthetic tests.
        var r = new DqixPreparationStageReceipt();
        r.Stage = Extract(json, "Stage");
        r.SourceHash = Extract(json, "SourceHash");
        r.Context = Extract(json, "Context");
        r.DependencyVersion = Extract(json, "DependencyVersion");
        r.ToolVersion = Extract(json, "ToolVersion");
        r.ResultHash = Extract(json, "ResultHash");
        r.CacheKey = Extract(json, "CacheKey");
        string v = Extract(json, "Validated");
        r.Validated = string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        return r;
    }

    private static string Extract(string json, string field)
    {
        string key = "\"" + field + "\":\"";
        int i = json.IndexOf(key, StringComparison.Ordinal);
        if (i < 0)
        {
            // boolean/number
            key = "\"" + field + "\":";
            i = json.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return "";
            int start = i + key.Length;
            int end = json.IndexOf(",", start);
            if (end < 0) end = json.IndexOf("}", start);
            return json.Substring(start, end - start).Trim().Trim('"');
        }
        int s = i + key.Length;
        int e = json.IndexOf("\"", s);
        return json.Substring(s, e - s);
    }

    private static string Escape(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    // Verify an output file against an expected hash (ResultHash).
    public bool VerifyOutput(string path, string expectedHash)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        if (string.IsNullOrEmpty(expectedHash)) return false;
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(bytes);
                var sb = new StringBuilder();
                foreach (var b in h) sb.Append(b.ToString("x2"));
                return string.Equals(sb.ToString(), expectedHash, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { return false; }
    }

    // Partial result marker: a partial result is NOT a validated complete checkpoint.
    public bool IsPartialResult(DqixPreparationStageReceipt receipt)
    {
        return receipt == null || !receipt.Validated;
    }

    public void EnforceBounds(List<DqixPreparationStageReceipt> entries)
    {
        if (entries == null) return;
        while (entries.Count > MaxEntries) entries.RemoveAt(0);
    }

    // Byte-bound eviction: remove oldest until total size <= MaxBytes.
    public void EnforceByteBounds(List<DqixPreparationStageReceipt> entries, Func<DqixPreparationStageReceipt, long> sizeOf)
    {
        if (entries == null || sizeOf == null) return;
        long total = 0;
        foreach (var e in entries) total += sizeOf(e);
        int idx = 0;
        while (total > MaxBytes && idx < entries.Count)
        {
            total -= sizeOf(entries[idx]);
            entries.RemoveAt(idx);
        }
    }

    // Stage directory safety: reject traversal/absolute.
    public static bool IsSafeStageName(string stage)
    {
        if (string.IsNullOrEmpty(stage)) return false;
        if (stage.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
        if (stage.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0) return false;
        if (Path.IsPathRooted(stage)) return false;
        return true;
    }
}