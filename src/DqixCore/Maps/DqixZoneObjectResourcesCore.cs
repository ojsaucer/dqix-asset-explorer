using System;

/// <summary>Verified zone-object animation slot and filename rules needed by area association analysis.</summary>
public static class DqixZoneObjectResourcesCore
{
    public struct Entry { public int Mask, Slot; public string Extension; }

    public static Entry[] Entries()
    {
        return new Entry[]
        {
            new Entry { Mask = 0x1, Slot = 0, Extension = "nsbca" },
            new Entry { Mask = 0x2, Slot = 1, Extension = "nsbma" },
            new Entry { Mask = 0x4, Slot = 3, Extension = "nsbta" },
            new Entry { Mask = 0x8, Slot = 2, Extension = "nsbtp" },
            new Entry { Mask = 0x10, Slot = -1, Extension = "bcfg" },
            new Entry { Mask = 0, Slot = 0, Extension = "" }
        };
    }
}


