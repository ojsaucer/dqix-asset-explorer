using System;
using System.Collections.Generic;
using System.IO;

// One rule for every export destination. The caller names the place, the exported name must be a
// plain file name, an existing file or a folder that already holds files is refused, and a destination
// inside a protected location (a ROM, the data workspace, the application folder, a prepared build) is
// refused. Every exporter calls this instead of writing its own check.
public static class DqixExportRules
{
    static readonly char[] Reserved = new char[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
    // Places no export may write into. Registered once at startup from the paths the app already knows,
    // so every exporter shares one containment rule.
    static readonly List<string> Protected = new List<string>();
    // Off unless a caller turns it on. No window offers it yet, so in the shipped application an
    // existing file is always refused.
    static bool overwriteAllowed;

    public static void ProtectFolder(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (!Protected.Contains(full)) Protected.Add(full);
    }

    // A single file that no export may replace, such as the ROM.
    public static void ProtectFile(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path);
        if (!Protected.Contains(full)) Protected.Add(full);
    }

    public static void AllowOverwrite(bool value) { overwriteAllowed = value; }

    public static IList<string> ProtectedRoots() { return Protected.AsReadOnly(); }

    public static void Reset() { Protected.Clear(); overwriteAllowed = false; }

    static void EnsureAllowed(string full, string what)
    {
        foreach (string guard in Protected)
        {
            bool inside = String.Equals(full, guard, StringComparison.OrdinalIgnoreCase) ||
                (full.Length > guard.Length && full.StartsWith(guard + "\\", StringComparison.OrdinalIgnoreCase)) ||
                (full.Length > guard.Length && full.StartsWith(guard + "/", StringComparison.OrdinalIgnoreCase));
            if (!inside) continue;
            throw new IOException("Export refused: the " + what + " \"" + full + "\" is inside a protected location \"" + guard +
                "\". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.");
        }
    }

    // A validated export name: non-empty, bounded, no separator and no reserved character.
    public static string Name(string value, string what)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 128)
            throw new ArgumentException("A " + what + " is required and may not exceed 128 characters.");
        if (value == "." || value == ".." || value.IndexOfAny(Reserved) >= 0 || value.Trim() != value)
            throw new ArgumentException("The " + what + " is not a plain file name: \"" + value + "\".");
        return value;
    }

    // A destination that holds nothing yet: no file of that name and no non-empty folder.
    public static void RequireNewFolder(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination folder is required.");
        string full = Path.GetFullPath(path);
        EnsureAllowed(full, "destination folder");
        if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
        if (!overwriteAllowed && Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length > 0)
            throw new IOException("Export refused: \"" + full + "\" already holds files; choose an empty folder.");
    }

    // A destination file that does not exist yet.
    public static string RequireNewFile(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination file is required.");
        string full = Path.GetFullPath(path);
        string name = Path.GetFileName(full);
        Name(name, what);
        EnsureAllowed(full, what);
        if (overwriteAllowed && File.Exists(full)) return full;
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("Export refused: \"" + full + "\" already holds " + name + "; choose a new name.");
        return full;
    }
}
