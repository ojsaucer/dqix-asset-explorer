using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Dqix.Data;

namespace Dqix.Preparation
{
    /// <summary>
    /// The fonts stage body, ported from Export-DqixFontMasks.ps1. Same inputs, same
    /// package layout, same verification; the package still says what it is: occupancy
    /// masks, not game colours.
    /// </summary>
    public static class FontsStage
    {
        // Numbers the script asserts before it accepts a font package.
        public const int FontEntryCount = 539;
        public const int FontPngCount = 537;
        public const int FontMaskFiles = 537;

        /// <summary>The fonts stage: FONT_MASK_LIBRARY from the unpacked ROM.</summary>
        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            token.ThrowIfCancellationRequested();
            string data = Path.GetFullPath(dataDirectory);
            string unpacked = Path.Combine(data, "UNPACKED");
            if (!Directory.Exists(unpacked)) throw new InvalidDataException("ROM root directory not found: " + unpacked);
            string pack = Path.Combine(unpacked, "data", "data", "pack_lv5");
            if (!Directory.Exists(pack)) throw new InvalidDataException("pack_lv5 directory not found: " + pack);

            string output = Path.Combine(data, "FONT_MASK_LIBRARY");
            if (!String.Equals(Path.GetFileName(unpacked), "UNPACKED", StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetFileName(output), "FONT_MASK_LIBRARY", StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetDirectoryName(output), Path.GetDirectoryName(unpacked), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Use sibling UNPACKED and FONT_MASK_LIBRARY directories under one data workspace.");
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Font mask output must be a fresh directory.");

            List<string> missing = new List<string>();
            foreach (string name in DqixFontMaskExtractor.FontBankFiles)
                if (!File.Exists(Path.Combine(pack, name))) missing.Add(name);
            if (missing.Count > 0) throw new InvalidDataException("Missing font source files: " + String.Join(", ", missing));

            token.ThrowIfCancellationRequested();
            log("Extracting font masks from ROM");
            try
            {
                DqixFontMaskExtractor.FontMaskLibrary library = DqixFontMaskExtractor.Extract(unpacked, output);
                token.ThrowIfCancellationRequested();
                log("Writing FONT_MASK_LIBRARY: " + library.Glyphs.Count.ToString(CultureInfo.InvariantCulture) + " entries");
                DqixFontMaskExtractor.WritePackage(library, output);

                string manifestPath = Path.Combine(output, "manifest.json");
                string sealPath = Path.Combine(output, "seal.json");
                if (!File.Exists(manifestPath)) throw new InvalidDataException("manifest.json was not created.");
                if (!File.Exists(sealPath)) throw new InvalidDataException("seal.json was not created.");

                DqixJsonSerializer json = new DqixJsonSerializer();
                Dictionary<string, object> manifest = json.DeserializeObject(File.ReadAllText(manifestPath)) as Dictionary<string, object>;
                Dictionary<string, object> seal = json.DeserializeObject(File.ReadAllText(sealPath)) as Dictionary<string, object>;
                if (manifest == null || seal == null) throw new InvalidDataException("Font package manifest or seal is not a JSON object.");
                string manifestHash = HashFile(manifestPath);
                if (!String.Equals(Text(seal, "ManifestSHA256"), manifestHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("seal.json manifest hash does not match manifest.json.");

                string masks = Path.Combine(output, "masks");
                int maskCount = Directory.Exists(masks) ? Directory.GetFiles(masks, "*.png").Length : 0;
                int entryCount = (int)Number(manifest, "EntryCount");
                int pngCount = (int)Number(manifest, "PngCount");
                if (entryCount != FontEntryCount) throw new InvalidDataException("Manifest entry count mismatch: " + entryCount.ToString(CultureInfo.InvariantCulture) + " vs " + FontEntryCount.ToString(CultureInfo.InvariantCulture));
                if (pngCount != FontPngCount) throw new InvalidDataException("Manifest PNG count mismatch: " + pngCount.ToString(CultureInfo.InvariantCulture) + " vs " + FontPngCount.ToString(CultureInfo.InvariantCulture));
                if (maskCount != FontMaskFiles) throw new InvalidDataException("PNG file count mismatch: " + maskCount.ToString(CultureInfo.InvariantCulture) + " vs " + FontMaskFiles.ToString(CultureInfo.InvariantCulture));

                log("Verifying every font mask against its package entry");
                DqixFontLibrary verified = new DqixFontLibrary(data, null, manifestHash);
                foreach (DqixFontEntry entry in verified.Manifest.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    using (Bitmap image = verified.ReadNative(entry.Id)) { }
                }
                log("FONT_MASK_LIBRARY: entries " + entryCount.ToString(CultureInfo.InvariantCulture) +
                    " (PNG " + pngCount.ToString(CultureInfo.InvariantCulture) + ", metadata " + (entryCount - pngCount).ToString(CultureInfo.InvariantCulture) +
                    "), spacing " + ((int)Number(manifest, "SpacingCount")).ToString(CultureInfo.InvariantCulture) +
                    ", manifest " + manifestHash);
                return entryCount.ToString(CultureInfo.InvariantCulture) + " entries, " + pngCount.ToString(CultureInfo.InvariantCulture) + " PNG masks";
            }
            catch (Exception)
            {
                if (Directory.Exists(output)) File.WriteAllText(Path.Combine(output, "INCOMPLETE.txt"), "Font package validation failed; do not use.");
                throw;
            }
        }

        static string Text(Dictionary<string, object> row, string name)
        {
            object value;
            return row.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
        }

        static double Number(Dictionary<string, object> row, string name)
        {
            object value;
            if (!row.TryGetValue(name, out value) || value == null) return 0;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch (Exception) { return 0; }
        }

        static string HashFile(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
