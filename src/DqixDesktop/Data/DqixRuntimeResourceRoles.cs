using System;
using System.Collections.Generic;
using System.IO;

// Policy-compliant mappings for dqix-decomp-leads.json NewDevelopmentLeads[5..8]
// (decomp-matching branch). Each helper cites its decomp source and the locally
// verified USA hashes; none of them admits a texture, a palette association,
// a pixel order, or a language on its own.
//
// Language policy: runtime context alone is not language proof. Any consumer
// that renders text must resolve Neutral/English through an exact
// source-SHA256 entry in dqix-language-evidence.json. The field_satori.spr
// no-text approval below is bound to its exact source hash; do not generalize
// it to other members, palette permutations, or composed images.
public static class DqixBgArchiveRoles
{
    // NewDevelopmentLeads[5]: func_ov003_0216e714.
    public const string DecompCommit = "49df3fcb4c79e4499d0ba26e86f9e1830b632505";
    public const string DecompSource = "src/Combat/Overlay_3/func_ov003_0216e714.cpp:108-146,217-235";
    public const string OuterArchivePath = "data/ani/gl.gp2";
    public const string LocalizedMemberPattern = "gl_<LG>.pac";
    // Explicit exclusion: the withheld CP932 PACs are separate contexts.
    // See dqix-language-evidence.json (bg_qm Neutral parchment, bg_lv5 English
    // LEVEL-5 sheet) and dqix-runtime-resource-evidence.json Limitations.
    public const string NotThisArchiveA = "data/ani/bg_qm.pac";
    public const string NotThisArchiveB = "data/menu/bg_lv5.pac";
    public const int TextCanvasMember = 0;
    public const int Bg3ScreenMember = 2;
    public const string RuntimeEvidence = "dqix-runtime-resource-evidence.json";
    public const string RuntimeTableSHA256 = "01CFC6E095B2E471C9E4E28F1EDC73F3679E8DF87B5F3CC2155A5C17EB8D8007";
    public const string Overlay3SourceSHA256 = "8125A0E6F29FAE932828189CD0B8BD71B5933DA6DBEAB7A7412BDD6B4F6AFEA5";
    public const string Overlay3DecodedSHA256 = "6bfbf97d0bd06a6cf5217ab1a097c7f26258321e61841ca00d02be3e363d142";

    public static string GetMemberRole(int member)
    {
        if (member == TextCanvasMember)
            return "writable text canvas; not a counted texture";
        if (member == Bg3ScreenMember)
            return "uploaded to main BG3 screen data";
        throw new InvalidDataException("BG member role is verified only for member 0 (text canvas) and member 2 (BG3 screen data).");
    }
}

public static class DqixPaletteBankRule
{
    // NewDevelopmentLeads[6]: func_0204b620 (lines 3-12,42-60), commit
    // 7ed92e000e0ef049b1666b7418557304eedc1c9f. Copies into a 32-column
    // tilemap; palette 0xffff preserves entries, otherwise replaces the upper
    // four bank bits. The ov000 caller passing actorId+2 is caller-specific;
    // this helper takes an explicit bank and never derives one from an actor id.
    // There is no identified association with either withheld CP932 PAC.
    public const int Columns = 32;
    public const int PreserveSelector = 0xffff;

    public static ushort ApplyBank(ushort entry, int paletteSelector)
    {
        if (paletteSelector == PreserveSelector) return entry;
        if (paletteSelector < 0 || paletteSelector > 15)
            throw new InvalidDataException("Palette-bank override must be 0-15 or 0xffff (preserve).");
        return (ushort)((entry & 0x0fff) | (paletteSelector << 12));
    }

    public static void CopyTilemap(ushort[] destination, ushort[] source, int paletteSelector)
    {
        if (destination == null || source == null)
            throw new InvalidDataException("Tilemap copy needs explicit destination and source ranges.");
        if (destination.Length != source.Length || destination.Length == 0 ||
            destination.Length % Columns != 0)
            throw new InvalidDataException("Tilemap copy requires equal non-empty 32-column entry ranges.");
        if (paletteSelector != PreserveSelector && (paletteSelector < 0 || paletteSelector > 15))
            throw new InvalidDataException("Palette-bank override must be 0-15 or 0xffff (preserve).");
        if (paletteSelector == PreserveSelector)
        {
            Buffer.BlockCopy(source, 0, destination, 0, source.Length * 2);
            return;
        }
        for (int i = 0; i < source.Length; i++)
            destination[i] = (ushort)((source[i] & 0x0fff) | (paletteSelector << 12));
    }
}

public static class DqixFieldSpriteSlots
{
    // NewDevelopmentLeads[7]: func_ov017_0219b624 (lines 64-120), commit
    // a4599fbc5d238b90e983261c62d68d57e4ac0169. Named NARC members are loaded
    // into explicit sprite slots through func_02047b40. Names, slots and
    // hashes below are the locally verified USA overlay-17 bytes recorded in
    // dqix-runtime-resource-evidence.json (15 indexed slots); they identify
    // runtime context, not semantic identity, pixel order, or text language.
    public const string DecompCommit = "a4599fbc5d238b90e983261c62d68d57e4ac0169";
    public const string DecompSource = "src/Combat/Overlay_17/func_ov017_0219b624.cpp:64-120";
    public const string LoaderFunction = "func_02047b40";
    public const string ArchivePath = "data/bin/icon.nsarc";
    public const string ArchivePathFormat = "data/bin/%s";
    public const string SpriteMemberFormat = "ARC:%s";
    public const string Slot0Default = "wing1.spr";
    public const string Slot0AlternativeCase3 = "wing2.spr";
    public const string Slot0AlternativeCase5 = "wing3.spr";
    public const string DirectSlot18 = "ARC:ev_icon0.spr";
    public const string DirectSlot19 = "ARC:field_bat.spr";
    public const string CharacterMember = "ev999990300.chr";
    public const string RuntimeEvidence = "dqix-runtime-resource-evidence.json";
    public const string RuntimeTableSHA256 = "01CFC6E095B2E471C9E4E28F1EDC73F3679E8DF87B5F3CC2155A5C17EB8D8007";
    public const string Overlay17SourceSHA256 = "9291A7929484890AE3579F3944EF7DB46605ACAAE42D191F460092471193D163";
    public const string Overlay17DecodedSHA256 = "071a8aeb62328d54ea478676edb0450ef46233dd92fa52b6a4859e213947193d4a";
    // Hash-bound visual-neutrality approval (owner review 2026-10-12: pictorial
    // book, no text). Applies only to this exact source hash and its original
    // native parts; it does not approve other members or composed images.
    public const string FieldSatoriSource = "data\\bin\\icon.nsarc > field_satori.spr";
    public const string FieldSatoriSourceSHA256 = "19C10367DB68E3ACD947AC6AE12BCEE6207F597F48F1E827719C437F5E805231";
    public const int FieldSatoriSpriteSlot = 17;

    public sealed class SlotEntry
    {
        public int TableEntry, SpriteSlot;
        public string Name;
    }

    public static readonly SlotEntry[] Slots = new SlotEntry[]
    {
        new SlotEntry { TableEntry = 0, SpriteSlot = 5, Name = "tsubo_01.spr" },
        new SlotEntry { TableEntry = 1, SpriteSlot = 6, Name = "tsubo_02.spr" },
        new SlotEntry { TableEntry = 2, SpriteSlot = 7, Name = "tsubo_03.spr" },
        new SlotEntry { TableEntry = 3, SpriteSlot = 8, Name = "taru_01.spr" },
        new SlotEntry { TableEntry = 4, SpriteSlot = 9, Name = "taru_02.spr" },
        new SlotEntry { TableEntry = 5, SpriteSlot = 10, Name = "taru_03.spr" },
        new SlotEntry { TableEntry = 6, SpriteSlot = 4, Name = "fuki_hkn.spr" },
        new SlotEntry { TableEntry = 7, SpriteSlot = 2, Name = "fuki_com.spr" },
        new SlotEntry { TableEntry = 8, SpriteSlot = 3, Name = "fuki_in.spr" },
        new SlotEntry { TableEntry = 9, SpriteSlot = 12, Name = "field_mon01.spr" },
        new SlotEntry { TableEntry = 10, SpriteSlot = 13, Name = "ev_mark.spr" },
        new SlotEntry { TableEntry = 11, SpriteSlot = 14, Name = "field_qu.spr" },
        new SlotEntry { TableEntry = 12, SpriteSlot = 15, Name = "fuki_com_q.spr" },
        new SlotEntry { TableEntry = 13, SpriteSlot = 16, Name = "fuki_com_apc.spr" },
        new SlotEntry { TableEntry = 14, SpriteSlot = 17, Name = "field_satori.spr" },
    };

    public static bool TryGetName(int spriteSlot, out string name)
    {
        foreach (SlotEntry entry in Slots)
            if (entry.SpriteSlot == spriteSlot) { name = entry.Name; return true; }
        name = null; return false;
    }

    public static bool TryGetSlot(string name, out int spriteSlot)
    {
        foreach (SlotEntry entry in Slots)
            if (String.Equals(entry.Name, name, StringComparison.Ordinal))
            { spriteSlot = entry.SpriteSlot; return true; }
        spriteSlot = -1; return false;
    }
}

public static class DqixItemSpritePaths
{
    // NewDevelopmentLeads[8]: func_ov017_021ae85c (lines 109-136,163-188).
    // Resolved filename format is /data/ani/d_%c%03d.spr. The SPR parser is
    // still not public C++ at this snapshot, so this class constructs the
    // filename only. Verified payload handling for the related localized dqa
    // route is: ov004 localized dqa GP2 caller -> Forward02047b30 ->
    // func_02047b40 -> unchanged StageMemoryToVRAM(TextureImage), with
    // func_02047718 selecting PLTT256 from SPR version 4 (full-width row-major
    // 3D texture storage, not OBJ tile upload; hashes pinned in
    // dqix-sprite-layout-evidence.json). This approves no unrelated wide route.
    public const string DecompSource = "src/Combat/Overlay_17/func_ov017_021ae85c.cpp:109-136,163-188";
    public const string Format = "/data/ani/d_{0}{1:D3}.spr";

    public static string Build(char kind, int id)
    {
        if (!((kind >= 'a' && kind <= 'z') || (kind >= 'A' && kind <= 'Z')))
            throw new InvalidDataException("Item sprite kind must be a single ASCII letter for d_%c%03d.");
        if (id < 0 || id > 999)
            throw new InvalidDataException("Item sprite id must be 0-999 for d_%c%03d.");
        return "/data/ani/d_" + kind + id.ToString("D3") + ".spr";
    }
}
