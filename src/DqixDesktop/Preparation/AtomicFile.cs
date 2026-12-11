using System;
using System.IO;

namespace Dqix.Preparation
{
    /// <summary>
    /// One rule for every file a preparation writes: the reader sees either the whole old file or the
    /// whole new one, never half of either. Each write goes to a temporary name beside its target, is
    /// flushed to the disk, and is then renamed over the target in one step.
    ///
    /// The same class resolves the paths, and refuses a path that leads through a junction, a symbolic
    /// link or a redirected parent folder, or that uses a device name or an alternate data stream. A
    /// write therefore cannot land somewhere other than the folder the caller named.
    /// </summary>
    public static class AtomicFile
    {
        /// <summary>The full path, after every component and ancestor has been checked.</summary>
        public static string Resolve(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A local path is required.");
            foreach (string part in path.Replace('/', '\\').Split(new char[] { '\\' }))
            {
                if (part.Length == 0 || part == "." || part == "..") continue;
                if (part.EndsWith(".", StringComparison.Ordinal) || part.EndsWith(" ", StringComparison.Ordinal))
                    throw new IOException("Trailing-dot or trailing-space path component rejected: " + part);
                string device = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
                if (device == "CON" || device == "PRN" || device == "AUX" || device == "NUL") throw new IOException("Device path component rejected: " + part);
                if (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal))
                    && device[3] >= '0' && device[3] <= '9') throw new IOException("Device path component rejected: " + part);
            }
            string full = Path.GetFullPath(path);
            // A network path and a stream name both let a write leave the local folder invisibly.
            if (full.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("A normal local drive path is required: " + full);
            if (full.IndexOf(':', 2) >= 0) throw new IOException("Alternative data streams are not part of a preparation path: " + full);
            for (string current = full; !String.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Reparse-point path rejected (junction, symbolic link or mount point): " + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            return full;
        }

        public static bool Inside(string path, string root)
        {
            string inner = Resolve(path).TrimEnd('\\') + "\\";
            string outer = Resolve(root).TrimEnd('\\') + "\\";
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Replaces the target with the given text in one step. A missing target is created; an
        /// existing target keeps its old bytes until the new file is complete on the disk.
        /// </summary>
        public static void Write(string path, string text)
        {
            string full = Resolve(path);
            string folder = Path.GetDirectoryName(full);
            if (!String.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temporary = full + ".tmp-" + Guid.NewGuid().ToString("N");
            byte[] bytes = new System.Text.UTF8Encoding(false).GetBytes(text ?? String.Empty);
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            try
            {
                if (File.Exists(full)) File.Replace(temporary, full, null, true);
                else File.Move(temporary, full);
            }
            catch
            {
                // The old target is untouched, so the temporary file is the only thing to drop.
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>Writes a file that must not exist yet, in one step.</summary>
        public static void WriteNew(string path, string text)
        {
            string full = Resolve(path);
            if (File.Exists(full)) throw new IOException("File already exists: " + full);
            Write(full, text);
        }
    }
}
