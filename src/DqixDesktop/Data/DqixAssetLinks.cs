using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

public sealed class DqixAssetLinkString
{
    public string Address, Value, Role, Evidence;
}

public sealed class DqixAssetLinkTableEntry
{
    public string Mask, Extension;
    public int Slot;
}

public sealed class DqixAssetLinkTable
{
    public string Name, Address, Role;
    public DqixAssetLinkTableEntry[] Entries;
}

public sealed class DqixAssetLinkChain
{
    public string Id, Topic, Source, Unresolved;
    public string[] Steps;
}

public sealed class DqixAssetLinkStructure
{
    public string Name, Source, Fields;
}

public sealed class DqixAssetLinkManifest
{
    public int SchemaVersion;
    public string DecompBranch, DecompCommit, Purpose;
    public DqixAssetLinkString[] ResolvedStrings;
    public DqixAssetLinkTable[] ResolvedTables;
    public DqixAssetLinkChain[] LinkageChains;
    public DqixAssetLinkStructure[] SupportingStructures;
    public string[] Limitations;
}

public static class DqixAssetLinks
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
    private static DqixAssetLinkManifest assetLinks;

    public static DqixAssetLinkManifest Load(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path))
            throw new FileNotFoundException("Asset-link manifest not found.", path);
        DqixAssetLinkManifest manifest = Json.Deserialize<DqixAssetLinkManifest>(File.ReadAllText(path));
        if (manifest == null || manifest.SchemaVersion != 1)
            throw new InvalidDataException("Invalid asset-link manifest: " + path);
        assetLinks = manifest;
        return manifest;
    }

    // Loads the asset-link manifest and stores it for chain resolution.
    public static DqixAssetLinkManifest LoadAssetLinks(string path)
    {
        return Load(path);
    }

    // Resolves a model name to its asset-link chain id (e.g. "monster-to-model", "texture-to-model").
    // Returns null if no chain matches. Requires LoadAssetLinks() to have been called first.
    public static string ResolveChainId(string modelName)
    {
        if (assetLinks == null || String.IsNullOrEmpty(modelName)) return null;
        foreach (DqixAssetLinkChain chain in assetLinks.LinkageChains)
        {
            if (chain.Topic != null && chain.Topic.IndexOf(modelName, StringComparison.OrdinalIgnoreCase) >= 0)
                return chain.Id;
            if (chain.Source != null && chain.Source.IndexOf(modelName, StringComparison.OrdinalIgnoreCase) >= 0)
                return chain.Id;
        }
        return null;
    }

    // Populates ChainId on each binding by matching its trimmed model name against the
    // asset-link manifest. Call LoadAssetLinks() first; no-op if the manifest is not loaded.
    public static void ResolveChainIds(List<DqixTextureEvidence.StaticMaterialBinding> bindings)
    {
        if (assetLinks == null || bindings == null) return;
        foreach (DqixTextureEvidence.StaticMaterialBinding binding in bindings)
        {
            string name = DqixTextureEvidence.ReadTrimmedName(binding.ModelNameBytes);
            binding.ChainId = ResolveChainId(name);
        }
    }

    public static Dictionary<string, string> ResolvedStringsByAddress(DqixAssetLinkManifest manifest)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (manifest.ResolvedStrings != null)
            foreach (DqixAssetLinkString s in manifest.ResolvedStrings)
                if (!String.IsNullOrEmpty(s.Address)) result[s.Address] = s.Value;
        return result;
    }

    public static Dictionary<string, DqixAssetLinkChain> ChainsById(DqixAssetLinkManifest manifest)
    {
        Dictionary<string, DqixAssetLinkChain> result = new Dictionary<string, DqixAssetLinkChain>(StringComparer.Ordinal);
        if (manifest.LinkageChains != null)
            foreach (DqixAssetLinkChain c in manifest.LinkageChains)
                if (!String.IsNullOrEmpty(c.Id)) result[c.Id] = c;
        return result;
    }
}