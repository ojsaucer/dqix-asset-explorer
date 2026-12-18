using System;
using System.IO;

namespace Dqix.Preparation
{
    /// <summary>
    /// One rule for paths written by preparation stages. New outputs store paths relative to the
    /// build folder so a stage can be reused under another workspace location. Readers accept
    /// both those relative paths and the older absolute paths, including paths recorded under a
    /// different build folder of the same workspace; nothing is rewritten in place.
    /// </summary>
    public static class PreparationPaths
    {
        static readonly string[] Anchors = new string[]
        {
            "UNPACKED", "FONT_MASK_LIBRARY", "SYMBOL_LIBRARY_ROM", "TEXTURE_EXPORT", "TEXTURE_2D",
            "TEXTURE_MAPS", "TEXTURE_WRAPPED", "TEXTURE_CANDIDATES", "TEXTURE_CONTEXT",
            "TEXTURE_METADATA", "TEXTURE_LIBRARY", "TEXTURE_EFFECTS", "checkpoint", "UNIVERSAL_INVENTORY"
        };

        static string Trim(string path)
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/');
        }

        static bool TryAnchorRelative(string path, out string relative)
        {
            relative = null;
            if (String.IsNullOrEmpty(path)) return false;
            string[] parts = path.Replace('\\', '/').Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int start = 0; start < parts.Length; start++)
            {
                foreach (string anchor in Anchors)
                {
                    if (!String.Equals(parts[start], anchor, StringComparison.OrdinalIgnoreCase)) continue;
                    relative = String.Join("\\", parts, start, parts.Length - start);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Returns a path relative to the build folder, or the input when it is already relative or outside.</summary>
        public static string Relative(string root, string path)
        {
            if (String.IsNullOrEmpty(path)) return path ?? "";
            if (!Path.IsPathRooted(path)) return path;
            string full = Path.GetFullPath(path);
            string tree = Trim(root);
            if (String.Equals(full, tree, StringComparison.OrdinalIgnoreCase)) return ".";
            if (full.StartsWith(tree + "\\", StringComparison.OrdinalIgnoreCase))
                return full.Substring(tree.Length + 1);
            string anchored;
            if (TryAnchorRelative(full, out anchored)) return anchored;
            return path;
        }

        /// <summary>Resolves a stored path against the active build folder, with a read fallback for old absolute paths.</summary>
        public static string Resolve(string root, string path)
        {
            if (String.IsNullOrEmpty(path)) return path ?? "";
            string tree = Trim(root);
            if (!Path.IsPathRooted(path))
                return Path.GetFullPath(Path.Combine(tree, path.Replace('/', '\\')));
            string full = Path.GetFullPath(path);
            if (String.Equals(full, tree, StringComparison.OrdinalIgnoreCase)) return full;
            if (full.StartsWith(tree + "\\", StringComparison.OrdinalIgnoreCase)) return full;
            string anchored;
            if (TryAnchorRelative(full, out anchored)) return Path.GetFullPath(Path.Combine(tree, anchored));
            return full;
        }

        /// <summary>Removes the active build folder prefix from free text such as a tool log.</summary>
        public static string SanitizeText(string root, string text)
        {
            if (String.IsNullOrEmpty(text)) return text ?? "";
            string tree = Trim(root);
            string forward = tree.Replace('\\', '/');
            string result = text.Replace(tree + "\\", "").Replace(tree + "/", "").Replace(forward + "/", "").Replace(tree, ".");
            return result;
        }
    }
}
