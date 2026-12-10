using System;
using System.IO;

// One rule for every export destination. The caller names the place, the exported name must be a
// plain file name, and an existing file or a folder that already holds files is refused with one
// message. Every exporter calls this instead of writing its own check.
public static class DqixExportRules
{
    static readonly char[] Reserved = new char[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };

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
        if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
        if (Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length > 0)
            throw new IOException("Export refused: \"" + full + "\" already holds files; choose an empty folder.");
    }

    // A destination file that does not exist yet.
    public static string RequireNewFile(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination file is required.");
        string full = Path.GetFullPath(path);
        string name = Path.GetFileName(full);
        Name(name, what);
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("Export refused: \"" + full + "\" already holds " + name + "; choose a new name.");
        return full;
    }
}
