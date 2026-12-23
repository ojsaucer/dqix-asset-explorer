using System;
using System.IO;
using System.Text;

// Targeted single-member GP2/GPC extractor mirroring the matched native helper.
//
// Decomp: src/Combat/Main/ExtractFileFromGP2.cpp lines 27-49
//   (commit 887e99fb; lead NewDevelopmentLeads[3]):
//   ExtractFileFromGP2(gp2Path, innerFilePath, outSize) clears *outSize, frees
//   background-loader allocations, substitutes the language tag via
//   StringReplaceLanguageTag into a 0x80-byte buffer, then loads/decompresses
//   the GPC header + FileEntry table into scratch at 0x0211e33c (capacity
//   0x30000, reduced by 0x8000 when flag 0x02000000 is set) and decompresses
//   the single named inner file there by name, returning buffer + headerLength
//   (NULL when the archive/member load fails).
// Declaration: include/Filesystem/FileIO.h lines 43-49 ("extracted to the
//   file scratch space at 0x0211e33c (USA)"; StringReplaceLanguageTag
//   declaration). Member identity (word-based offsets, stored byte sizes,
//   CRC-ordered table): include/Filesystem/GPC.h lines 8-30; that contract is
//   enforced by DqixGpcVerifier.Read, which this helper delegates to.
//
// Local adaptation: the native helper takes filesystem paths and returns a
// pointer into volatile scratch (invalidated by the next extraction). This
// helper takes already-read bytes (read-only; no ROM is modified) and returns
// an owned copy plus the decoded size via outSize, so it stays testable and
// cannot alias mutable scratch. Scratch capacity is still enforced.
public static class DqixGp2Extractor
{
    // Native scratch at 0x0211e33c is 0x30000 bytes (FileIO.h:43-49).
    public const int ScratchCapacityBytes = 0x30000;
    // Capacity minus 0x8000 when TestFlags(... & 0x02000000) holds (ExtractFileFromGP2.cpp:27-49).
    public const int ScratchReducedCapacityBytes = 0x30000 - 0x8000;
    // Native localized[0x80] name buffer (ExtractFileFromGP2.cpp:27-49).
    public const int LocalizedCapacityBytes = 0x80;
    // Placeholder substituted by StringReplaceLanguageTag (cf. gl_<LG>.pac,
    // dqa_%02d_<LG>.spr, sg%02d_<LG>.spr in dqix-runtime-resource-evidence.json
    // and dqix-context-refinement-20261012.json).
    public const string LanguagePlaceholder = "<LG>";

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    // Mirrors StringReplaceLanguageTag(input, output, language)
    // (FileIO.h:43-49): substitutes the <LG> tag with the caller's language
    // code (native: int from NormalizeField5/GameState, e.g. "en"). A template
    // without the tag passes through unchanged.
    public static string ReplaceLanguageTag(string template, string languageCode)
    {
        Require(template != null && template.Length > 0 && template.Length < LocalizedCapacityBytes,
            "Inner-file template exceeds the native 0x80 name buffer.");
        if (template.IndexOf(LanguagePlaceholder, StringComparison.Ordinal) < 0) return template;
        Require(!String.IsNullOrEmpty(languageCode) && languageCode.Length <= 16,
            "Inner path carries <LG> but no language code was supplied.");
        foreach (char c in languageCode)
            Require((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'),
                "Language code is not an alphanumeric tag.");
        string localized = template.Replace(LanguagePlaceholder, languageCode);
        Require(localized.Length > 0 && localized.Length < LocalizedCapacityBytes,
            "Localized inner path exceeds the native 0x80 name buffer.");
        Require(!Path.IsPathRooted(localized) && localized.IndexOf(':') < 0,
            "Unsafe localized inner-file path.");
        return localized;
    }

    // Mirrors ExtractFileFromGP2(gp2Path, innerFilePath, outSize) over pinned
    // bytes: resolves <LG>, selects the single exactly-named member (native:
    // DecompressFileFromGPCByName; GPC.h:8-30 identity), reports its decoded
    // length via outSize (*length = 0 on entry natively; 0 plus throw here
    // when the member is absent, since C# has no NULL-byte-array convention).
    public static byte[] ExtractFileFromGp2(byte[] gp2Bytes, string innerFilePath, string languageCode, out int outSize)
    {
        outSize = 0;
        Require(gp2Bytes != null && gp2Bytes.Length <= 128 * 1024 * 1024,
            "GPC input is absent or exceeds the bounded limit.");
        Require(!String.IsNullOrEmpty(innerFilePath), "Missing GP2 inner-file path.");
        string localized = innerFilePath.IndexOf(LanguagePlaceholder, StringComparison.Ordinal) >= 0
            ? ReplaceLanguageTag(innerFilePath, languageCode)
            : innerFilePath;
        // Member identity, word-based offsets, stored sizes, CRC ordering and
        // CP932 round-trip are all enforced inside DqixGpcVerifier.Read.
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(gp2Bytes);
        DqixGpcVerifier.Member selected = null;
        foreach (DqixGpcVerifier.Member member in archive.Members)
            if (member.Name == localized)
            {
                Require(selected == null, "Ambiguous named GPC member.");
                selected = member;
            }
        Require(selected != null, "Inner file is absent from the GP2 archive.");
        Require(selected.Data.Length <= ScratchCapacityBytes,
            "Inner file exceeds native GP2 scratch capacity (0x30000).");
        outSize = selected.Data.Length;
        // Owned copy: the native result points into 0x0211e33c scratch and is
        // overwritten by the next extraction/allocation.
        byte[] copy = new byte[selected.Data.Length];
        Buffer.BlockCopy(selected.Data, 0, copy, 0, copy.Length);
        return copy;
    }

    public static byte[] ExtractFileFromGp2(byte[] gp2Bytes, string innerFilePath, out int outSize)
    {
        return ExtractFileFromGp2(gp2Bytes, innerFilePath, null, out outSize);
    }

    // Path-taking overload matching the native (gp2Path, innerFile, outSize)
    // shape. Read-only: loads a copy of the pinned bytes and delegates above.
    public static byte[] ExtractFileFromGp2(string gp2Path, string innerFilePath, string languageCode, out int outSize)
    {
        outSize = 0;
        Require(!String.IsNullOrEmpty(gp2Path), "Missing GP2 archive path.");
        byte[] gp2Bytes = File.ReadAllBytes(gp2Path);
        return ExtractFileFromGp2(gp2Bytes, innerFilePath, languageCode, out outSize);
    }
}
