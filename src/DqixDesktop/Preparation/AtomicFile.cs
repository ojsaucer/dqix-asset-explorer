using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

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
            string inner = Canonical(path).TrimEnd('\\') + "\\";
            string outer = Canonical(root).TrimEnd('\\') + "\\";
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The path the operating system will really use: every junction, symbolic link and mount point
        /// in it is followed, and the drive letter and the case are the ones the volume reports. A
        /// containment check on this string cannot be fooled by a link. A part of the path that does not
        /// exist yet is kept as written, because it has no handle to ask.
        /// </summary>
        public static string Canonical(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A local path is required.");
            string full = Path.GetFullPath(path);
            string existing = full;
            string rest = String.Empty;
            while (!String.IsNullOrEmpty(existing) && !Directory.Exists(existing) && !File.Exists(existing))
            {
                rest = String.IsNullOrEmpty(rest) ? Path.GetFileName(existing) : Path.Combine(Path.GetFileName(existing), rest);
                existing = Path.GetDirectoryName(existing);
            }
            if (String.IsNullOrEmpty(existing)) return full;
            string real = FinalPath(existing);
            if (String.IsNullOrEmpty(real)) return full;
            return String.IsNullOrEmpty(rest) ? real : Path.Combine(real, rest);
        }

        const uint FileFlagBackupSemantics = 0x02000000;
        const uint OpenExisting = 3;
        const uint ShareAll = 7;
        static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(IntPtr handle, StringBuilder buffer, uint length, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr handle);

        /// <summary>The final path of an existing file or folder, or null when the system will not say.</summary>
        static string FinalPath(string existing)
        {
            IntPtr handle = CreateFileW(existing, 0, ShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
            if (handle == InvalidHandle) return null;
            try
            {
                StringBuilder buffer = new StringBuilder(1024);
                uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0) return null;
                if (length >= buffer.Capacity)
                {
                    buffer = new StringBuilder((int)length + 1);
                    length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                    if (length == 0) return null;
                }
                string text = buffer.ToString();
                // The volume form is \\?\C:\folder or \\?\UNC\server\share; both name the same place.
                if (text.StartsWith("\\\\?\\UNC\\", StringComparison.Ordinal)) return "\\\\" + text.Substring(8);
                if (text.StartsWith("\\\\?\\", StringComparison.Ordinal)) return text.Substring(4);
                return text;
            }
            finally { CloseHandle(handle); }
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
