using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
using System.Runtime.InteropServices;

// Windows PowerShell 5.1 / .NET Framework. Journals and previous saves are never
// deleted on failure. Flush(true) is requested; removable-media power-loss
// guarantees and directory-entry durability are deliberately not promised.
public static class DqixDurableJson
{
    public const string ImplementationVersion = "dqix-durable-json-1";
    public const int MaxJsonBytes = 16 * 1024 * 1024;
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint capacity);
    public sealed class RecoveryInfo
    {
        public string Target, Journal, Temporary, Previous, State, TransactionId;
    }
    public static string SafePath(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A local path is required.");
        foreach(string component in path.Replace('/','\\').Split('\\'))
            if(component!="." && component!=".." && (component.EndsWith(".",StringComparison.Ordinal) || component.EndsWith(" ",StringComparison.Ordinal)))
                throw new IOException("Trailing-dot/space path alias rejected.");
        string full = Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal) || full.IndexOf(':', 2) >= 0)
            throw new IOException("A local drive path without alternate streams is required.");
        foreach(string part in full.Substring(3).Split('\\'))
        {
            if(part.Length==0)continue;
            string device=part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if(part.EndsWith(".",StringComparison.Ordinal) || part.EndsWith(" ",StringComparison.Ordinal) || device=="CON" || device=="PRN" || device=="AUX" || device=="NUL" || (device.Length==4 && (device.StartsWith("COM",StringComparison.Ordinal)||device.StartsWith("LPT",StringComparison.Ordinal)) && device[3]>='0' && device[3]<='9'))
                throw new IOException("Ambiguous/device path component rejected: "+part);
        }
        for (string p = full; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            try { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse path rejected: " + p); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        // Expand existing 8.3 ancestors before deriving gate/journal names. Two
        // aliases of one project must never create separate ownership gates.
        string existing=full; var suffix=new Stack<string>();
        while(!File.Exists(existing) && !Directory.Exists(existing))
        { suffix.Push(Path.GetFileName(existing)); existing=Path.GetDirectoryName(existing); if(String.IsNullOrEmpty(existing))throw new IOException("No accessible local path ancestor."); }
        var longName=new StringBuilder(32768); uint count=GetLongPathName(existing,longName,(uint)longName.Capacity);
        if(count==0 || count>=longName.Capacity)throw new IOException("Cannot canonicalize storage path.",new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
        string canonical=longName.ToString();
        while(suffix.Count!=0)canonical=Path.Combine(canonical,suffix.Pop());
        return canonical;
    }
    public static string Relative(string root, string relative)
    {
        if (String.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new ArgumentException("A relative path is required.");
        foreach (string part in relative.Split(new char[] { '\\', '/' }))
            if (part == ".." || part == "." || part.Length == 0) throw new ArgumentException("Non-canonical relative path rejected.");
        string r = SafePath(root).TrimEnd('\\') + "\\", full = SafePath(Path.Combine(r, relative));
        if (!full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) throw new IOException("Path escapes root.");
        return full;
    }
    public static bool Inside(string path, string root)
    {
        string p = SafePath(path).TrimEnd('\\'), r = SafePath(root).TrimEnd('\\');
        return p.Equals(r, StringComparison.OrdinalIgnoreCase) || p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase);
    }
    public static Dictionary<string, object> Parse(string json)
    {
        if (json == null || Encoding.UTF8.GetByteCount(json) > MaxJsonBytes) throw new InvalidDataException("JSON exceeds storage bound.");
        // JavaScriptSerializer materializes existing dictionary schemas, but is
        // permissive about JavaScript syntax. The framework JSON reader first
        // enforces actual JSON and rejects duplicate object members.
        var members = new Dictionary<int, HashSet<string>>();
        using (var reader = JsonReaderWriterFactory.CreateJsonReader(new UTF8Encoding(false,true).GetBytes(json), new XmlDictionaryReaderQuotas { MaxDepth=64, MaxStringContentLength=MaxJsonBytes, MaxArrayLength=MaxJsonBytes, MaxBytesPerRead=4096, MaxNameTableCharCount=MaxJsonBytes }))
        {
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    HashSet<string> parent;
                    if (members.TryGetValue(reader.Depth-1,out parent) && !parent.Add(reader.LocalName)) throw new InvalidDataException("Duplicate JSON member: " + reader.LocalName);
                    if (reader.GetAttribute("type") == "object" && !reader.IsEmptyElement) members[reader.Depth] = new HashSet<string>(StringComparer.Ordinal);
                }
                else if (reader.NodeType == XmlNodeType.EndElement) members.Remove(reader.Depth);
            }
        }
        var serializer = new JavaScriptSerializer { MaxJsonLength = MaxJsonBytes, RecursionLimit = 64 };
        var obj = serializer.DeserializeObject(json) as Dictionary<string, object>;
        if (obj == null) throw new InvalidDataException("JSON object required.");
        return obj;
    }
    public static string Serialize(object value)
    {
        return new JavaScriptSerializer { MaxJsonLength = MaxJsonBytes, RecursionLimit = 64 }.Serialize(value);
    }
    public static string ReadText(string path)
    {
        path = SafePath(path);
        if (new FileInfo(path).Length > MaxJsonBytes) throw new InvalidDataException("JSON file exceeds storage bound.");
        return File.ReadAllText(path, new UTF8Encoding(false, true));
    }
    public static string Hash(string path)
    {
        using (var sha = SHA256.Create()) using (var s = File.OpenRead(SafePath(path)))
            return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
    }
    public static string HashText(string text)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
    }
    public static void WriteNew(string path, string text)
    {
        using (var s = new FileStream(SafePath(path), FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(text);
            s.Write(bytes, 0, bytes.Length); s.Flush(true);
        }
    }
    public static void CopyNew(string source, string target)
    {
        using (var input = File.OpenRead(SafePath(source)))
        using (var output = new FileStream(SafePath(target), FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { input.CopyTo(output); output.Flush(true); }
    }
    public static void Fault(Action<string> fault, string stage) { if (fault != null) fault(stage); }
    public static int Version(Dictionary<string, object> obj, string kind)
    {
        object value;
        if (!obj.TryGetValue("schemaVersion", out value) || !(value is int) || (int)value != 1)
            throw new InvalidDataException("Unsupported " + kind + " schemaVersion; no writes performed.");
        return 1;
    }
    public static string Text(Dictionary<string, object> obj, string key)
    {
        object value;
        if (!obj.TryGetValue(key, out value) || !(value is string) || String.IsNullOrWhiteSpace((string)value))
            throw new InvalidDataException("Missing/invalid " + key);
        return (string)value;
    }
    public static bool IsHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
        return true;
    }
    static string JournalPath(string target) { return target + ".dqix-journal.json"; }
    // Characters the writer needs beside a target for its longest retained artifact.
    public const int JournalSuffixReserve = 64;
    static FileStream Gate(string target)
    {
        // A stable kernel-exclusive gate; its existence is not evidence of a live
        // writer. Do not delete/recreate it, which would split the locking domain.
        return new FileStream(SafePath(target + ".dqix-write-lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }
    public static string Write(string path, string json, Action<string> validate)
    { return Write(path, json, validate, null, false); }
    public static string Write(string path, string json, Action<string> validate, Action<string> fault, bool journaledRename)
    {
        if (validate == null) throw new ArgumentNullException("validate");
        path = SafePath(path);
        // The longest artifact written beside a target is the resolved journal:
        // target + ".dqix-journal.json" (19) + ".resolved-" (10) + a 32-hex
        // transaction id (32) = 61 characters. Refuse before any file is created
        // when that suffix cannot fit, so a too-long path reports one actionable
        // reason instead of an opaque missing-path error during the final move.
        if (path.Length + JournalSuffixReserve >= 260)
            throw new IOException("Path is too long for retained transaction journals on this host (" + path.Length +
                " characters). Use a shorter directory; no transaction was started.");
        Parse(json); validate(json);
        // Reject unsupported existing versions before even creating a gate file.
        if (File.Exists(path)) { string old = ReadText(path); Parse(old); validate(old); }
        if (File.Exists(JournalPath(path))) throw new IOException("Pending JSON transaction; inspect/recover before saving: " + JournalPath(path));
        using (Gate(path))
        {
            if (File.Exists(JournalPath(path))) throw new IOException("Pending JSON transaction; recovery required.");
            string oldHash = null;
            if (File.Exists(path)) { string old = ReadText(path); Parse(old); validate(old); oldHash = Hash(path); }
            string id = Guid.NewGuid().ToString("N"), stage = path + ".pending-" + id, previous = path + ".previous-" + id;
            var journal = new Dictionary<string, object> {
                {"schemaVersion",1},{"kind","dqix-json-transaction"},{"transactionId",id},
                {"targetName",Path.GetFileName(path)},{"oldHash",oldHash},{"newHash",HashText(json)} };
            string journalPath = JournalPath(path);
            Fault(fault, "before-journal"); WriteNew(journalPath, Serialize(journal)); Fault(fault, "after-journal");
            try
            {
                Fault(fault, "before-stage"); WriteNew(stage, json); validate(ReadText(stage)); Fault(fault, "after-stage");
                if (oldHash != null && Hash(path) != oldHash) throw new IOException("Target changed during save.");
                if (oldHash == null && File.Exists(path)) throw new IOException("Target appeared during save.");
                if (Hash(stage) != (string)journal["newHash"]) throw new IOException("Staged JSON changed before commit.");
                if (oldHash != null && !journaledRename)
                {
                    Fault(fault, "before-replace");
                    // Never silently fall back on access-denied/disk-full/IO errors.
                    File.Replace(SafePath(stage), SafePath(path), SafePath(previous), false);
                    Fault(fault, "after-replace");
                }
                else
                {
                    if (oldHash != null) { Fault(fault, "before-old-move"); File.Move(SafePath(path), SafePath(previous)); Fault(fault, "after-old-move"); }
                    Fault(fault, "before-new-move"); File.Move(SafePath(stage), SafePath(path)); Fault(fault, "after-new-move");
                }
                if (Hash(path) != (string)journal["newHash"]) throw new IOException("Committed JSON hash differs.");
                validate(ReadText(path));
                Fault(fault, "before-complete");
                File.Move(SafePath(journalPath), SafePath(journalPath + ".resolved-" + id));
                Fault(fault, "after-complete");
                return oldHash == null ? null : previous;
            }
            catch (Exception error) { error.Data["RecoveryJournal"] = journalPath; throw; }
        }
    }
    public static RecoveryInfo Inspect(string path)
    {
        path = SafePath(path); string journalPath = SafePath(JournalPath(path));
        if (!File.Exists(journalPath)) return null;
        var j = Parse(ReadText(journalPath)); Version(j, "JSON transaction");
        if (Text(j, "kind") != "dqix-json-transaction" || Text(j, "targetName") != Path.GetFileName(path)) throw new InvalidDataException("Wrong JSON transaction identity.");
        string id = Text(j, "transactionId"); Guid guid;
        if (!Guid.TryParseExact(id, "N", out guid) || guid.ToString("N") != id) throw new InvalidDataException("Invalid transaction ID.");
        string newHash = Text(j, "newHash"), oldHash = j.ContainsKey("oldHash") ? j["oldHash"] as string : null;
        if (!j.ContainsKey("oldHash") || (j["oldHash"] != null && oldHash == null) || !IsHash(newHash) || (oldHash != null && !IsHash(oldHash))) throw new InvalidDataException("Invalid journal hashes.");
        var info = new RecoveryInfo { Target=path, Journal=journalPath, Temporary=SafePath(path+".pending-"+id), Previous=SafePath(path+".previous-"+id), TransactionId=id, State="Ambiguous" };
        if (File.Exists(path))
        {
            string actual = Hash(path);
            if (oldHash != null && actual == oldHash) info.State = "OriginalIntact";
            else if (actual == newHash) info.State = "CommittedNew";
        }
        else if (oldHash != null && File.Exists(info.Previous) && Hash(info.Previous) == oldHash) info.State = "OriginalRetained";
        else if (oldHash == null) info.State = "UncommittedCreate";
        if (info.State == "CommittedNew" && oldHash != null && (!File.Exists(info.Previous) || Hash(info.Previous) != oldHash)) info.State = "Ambiguous";
        return info;
    }
    public static RecoveryInfo Recover(string path, Action<string> validate)
    { return Recover(path, validate, null); }
    public static RecoveryInfo Recover(string path, Action<string> validate, Action<string> fault)
    {
        if (validate == null) throw new ArgumentNullException("validate");
        path = SafePath(path);
        if (Inspect(path) == null) return null; // Unknown journal versions fail before gate creation.
        using (Gate(path))
        {
            RecoveryInfo info = Inspect(path);
            if (info == null) return null;
            if (info.State == "Ambiguous") throw new IOException("Recovery is ambiguous; no files changed. Retain target, previous, temporary and journal.");
            if (info.State == "OriginalRetained")
            {
                validate(ReadText(info.Previous)); Fault(fault, "before-recovery-copy");
                string recovery = SafePath(info.Target + ".recovering-" + Guid.NewGuid().ToString("N"));
                CopyNew(info.Previous, recovery); Fault(fault, "after-recovery-copy");
                if (Hash(recovery) != Hash(info.Previous)) throw new IOException("Recovered original hash differs; retained previous copy is unchanged.");
                Fault(fault, "before-recovery-install"); File.Move(recovery, SafePath(info.Target)); Fault(fault, "after-recovery-install");
            }
            if (File.Exists(info.Target)) validate(ReadText(info.Target));
            // Resolve by retaining the exact original/new target selected by the
            // hashes, never by overwriting an unknown target. Candidates/backups
            // and the immutable resolved journal remain available for inspection.
            Fault(fault, "before-recovery-complete");
            File.Move(SafePath(info.Journal), SafePath(info.Journal + ".resolved-" + info.TransactionId));
            Fault(fault, "after-recovery-complete");
            return info;
        }
    }
}
