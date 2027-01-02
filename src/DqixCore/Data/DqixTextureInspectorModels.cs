using System;
using System.Collections.Generic;

/// <summary>A verified model member location supplied by the prepared resource index.</summary>
public sealed class DqixTextureInspectorModelRef
{
    public string ModelId = "";
    public string ArchiveRelativePath = "";
    public readonly List<string> MemberChain = new List<string>();

    public string MemberPath { get { return String.Join("!", MemberChain); } }

    public static DqixTextureInspectorModelRef FromMemberPath(string modelId, string path)
    {
        if (String.IsNullOrWhiteSpace(modelId) || String.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Model id and verified member path are required.");
        string normalized = path.Replace('\\', '/');
        int separator = normalized.IndexOf('!');
        if (separator < 0) throw new ArgumentException("Model source must include a package member path.");
        string archive = normalized.Substring(0, separator);
        if (!archive.StartsWith("UNPACKED/", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Model source must name an UNPACKED archive path.");
        var result = new DqixTextureInspectorModelRef { ModelId = modelId, ArchiveRelativePath = archive.Substring("UNPACKED/".Length) };
        string[] members = normalized.Substring(separator + 1).Split('!');
        foreach (string member in members)
        {
            if (String.IsNullOrWhiteSpace(member) || member == "." || member == ".." || member.IndexOf(':') >= 0 || member.StartsWith("/", StringComparison.Ordinal))
                throw new ArgumentException("Unsafe or empty model member path segment.");
            result.MemberChain.Add(member);
        }
        return result;
    }
}

/// <summary>Byte location inside a verified package/member chain, with the offset domain explicit.</summary>
public sealed class DqixTextureInspectorSourceLocation
{
    public string ArchivePath = "";
    public string MemberPath = "";
    public string MemberIdentity = "";
    public string OffsetDomain = "";
    public long ByteOffset = -1;
    public int ByteLength;
    public long ExtraByteOffset = -1;
    public int ExtraByteLength;
    public long ContainerMemberOffset = -1;
    public int ContainerMemberIndex = -1;
    public string ContainerChain = "";
}

public sealed class DqixTextureInspectorPalette
{
    public string Identity = "";
    public string Name = "";
    public int EntryCount;
    public DqixTextureInspectorSourceLocation Source;
    public string NativeName = "";
    public byte[] NativeNameBytes = Array.Empty<byte>();
    public byte[] NativeData = Array.Empty<byte>();
    public int NativeOffset;
    // Packed display colours used by the Avalonia inspector. Kept on the verified palette facts
    // so the view does not need to decode stored palette bytes independently.
    public uint[] RgbaEntries = Array.Empty<uint>();
}

public sealed class DqixTextureInspectorTexture
{
    public string Identity = "";
    public string Name = "";
    public int Width, Height, FormatCode, BitDepth;
    public string FormatName = "";
    public string StoredTiling = "";
    public DqixTextureInspectorSourceLocation Source;
    public readonly List<DqixTextureInspectorPalette> Palettes = new List<DqixTextureInspectorPalette>();
    public readonly List<string> UsedByModelIds = new List<string>();
    public string NativeName = "";
    public byte[] NativeNameBytes = Array.Empty<byte>();
    public byte[] NativeData = Array.Empty<byte>();
    public byte[] NativeExtra = Array.Empty<byte>();
    public int NativeOriginalWidth, NativeOriginalHeight;
    public uint NativeParameters;
}

public sealed class DqixTextureInspectorBinding
{
    public string ModelId = "";
    public int MaterialIndex;
    public string MaterialName = "";
    public string MaterialNameBytesHex = "";
    public string TextureName = "";
    public string PaletteName = "";
    public string State = "";
    public string Provenance = "";
    public string Reason = "";
    public DqixTextureInspectorSourceLocation MaterialNameSource;
    public int CandidateCount;
    public string ChosenBankIdentity = "";
    public string TextureIdentity = "";
    public string PaletteIdentity = "";
    public DqixTextureInspectorSourceLocation TextureSource;
    public DqixTextureInspectorSourceLocation PaletteSource;
}

public sealed class DqixTextureInspectorUvTriangle
{
    public string ModelId = "";
    public string TextureIdentity = "";
    public int PartIndex, DrawOrdinal, TriangleIndex;
    public double MinU, MaxU, MinV, MaxV;
    public string CoordinateSpace = "decoded NSBMD texture-pixel coordinates";
}

public sealed class DqixTextureInspectorRelationship
{
    public string From = "";
    public string Type = "";
    public string To = "";
    public string Evidence = "";
}

public sealed class DqixTextureInspectorResult
{
    public string ModelId = "";
    public int PartCount, TriangleCount, MaterialBindingCount;
    public int UniqueTextureMemberCount;
    public int UniquePaletteCount;
    public readonly List<DqixTextureInspectorBinding> Bindings = new List<DqixTextureInspectorBinding>();
    public readonly List<DqixTextureInspectorTexture> Textures = new List<DqixTextureInspectorTexture>();
    public readonly List<DqixTextureInspectorPalette> Palettes = new List<DqixTextureInspectorPalette>();
    public readonly List<DqixTextureInspectorUvTriangle> UvTriangles = new List<DqixTextureInspectorUvTriangle>();
    public readonly List<DqixTextureInspectorRelationship> Relationships = new List<DqixTextureInspectorRelationship>();
}

public sealed class DqixTextureInspectorStoredExport
{
    public string TexelDataPath = "";
    public string ExtraDataPath = "";
    public string TexelDataSHA256 = "";
    public string ExtraDataSHA256 = "";
}
