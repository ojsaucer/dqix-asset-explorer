using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// L1: Verified monster/bestiary relationship provider (model layer).
// Emits evidence-backed edges only; no generic loader-to-every-asset assertions.
// No game bytes; synthetic inputs.

public enum DqixMonsterEdgeKind
{
    Containment = 0,
    Reference = 1,
    Loading = 2,
    TextureProvision = 3,
    Observation = 4
}

public enum DqixMonsterEdgeUncertainty
{
    Verified = 0,
    Supported = 1,
    Hypothesis = 2
}

public class DqixMonsterRecord
{
    public string MonsterId = "";
    public string ModelStem = "";
    public string ArchivePath = "";
    public List<string> TextureIds = new List<string>();
    public string CodeSymbol = "";
    public string CodeAddress = "";
    public string Repository = "";
    public string Commit = "";
    public string Region = "USA";
    public string Module = "arm9";
    public List<string> SharedTextureGroups = new List<string>();
    public bool MissingEvidence = false;
    public bool SourceVerified = false;
}

public class DqixMonsterEdge
{
    public string Id = "";
    public string From = "";
    public string To = "";
    public DqixMonsterEdgeKind Kind;
    public string Provenance = "";
    public DqixMonsterEdgeUncertainty Uncertainty = DqixMonsterEdgeUncertainty.Hypothesis;
    public string Repository = "";
    public string Commit = "";
    public string Region = "";
    public string Module = "";
    public string Address = "";
    public bool Stale = false;
    public bool Unresolved = false;
}

public class DqixMonsterProviderResult
{
    public List<DqixMonsterRecord> Records = new List<DqixMonsterRecord>();
    public List<DqixMonsterEdge> Edges = new List<DqixMonsterEdge>();
    public List<string> Unresolved = new List<string>();
    public List<string> SharedTextures = new List<string>();
}

// Compatibility aliases.
public class MonsterRecord : DqixMonsterRecord { }
public class RelationshipEdge : DqixMonsterEdge { }
public class ProviderResult : DqixMonsterProviderResult { }
public class MonsterRelationshipProvider { }

public static class DqixMonsterRelationshipProvider
{
    public static DqixMonsterProviderResult Build(IEnumerable<DqixMonsterRecord> records)
    {
        var result = new DqixMonsterProviderResult();
        if (records == null) return result;

        var textureUsers = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var rec in records)
        {
            if (rec == null) continue;
            result.Records.Add(rec);

            if (rec.MissingEvidence)
            {
                result.Unresolved.Add("missing-evidence:" + (rec.MonsterId ?? ""));
                var obs = new DqixMonsterEdge();
                obs.From = "monster:" + rec.MonsterId;
                obs.To = "model:" + rec.ModelStem;
                obs.Kind = DqixMonsterEdgeKind.Observation;
                obs.Provenance = "missing-evidence";
                obs.Uncertainty = DqixMonsterEdgeUncertainty.Hypothesis;
                obs.Unresolved = true;
                result.Edges.Add(obs);
                continue;
            }

            if (!string.IsNullOrEmpty(rec.ArchivePath) && !string.IsNullOrEmpty(rec.ModelStem))
            {
                var e = new DqixMonsterEdge();
                e.From = "archive:" + rec.ArchivePath;
                e.To = "model:" + rec.ModelStem;
                e.Kind = DqixMonsterEdgeKind.Containment;
                e.Provenance = "archive-member";
                e.Uncertainty = (rec.SourceVerified && !String.IsNullOrEmpty(rec.Commit) && !String.IsNullOrEmpty(rec.Repository))
                    ? DqixMonsterEdgeUncertainty.Verified : DqixMonsterEdgeUncertainty.Hypothesis;
                e.Repository = rec.Repository; e.Commit = rec.Commit;
                e.Region = rec.Region; e.Module = rec.Module;
                result.Edges.Add(e);
            }

            foreach (var tex in rec.TextureIds ?? new List<string>())
            {
                if (string.IsNullOrEmpty(tex)) continue;
                var e = new DqixMonsterEdge();
                e.From = "model:" + rec.ModelStem;
                e.To = "texture:" + tex;
                e.Kind = DqixMonsterEdgeKind.TextureProvision;
                e.Provenance = "model-texture-ref";
                e.Uncertainty = DqixMonsterEdgeUncertainty.Supported;
                e.Repository = rec.Repository; e.Commit = rec.Commit;
                e.Region = rec.Region; e.Module = rec.Module;
                result.Edges.Add(e);

                if (!textureUsers.ContainsKey(tex))
                    textureUsers[tex] = new List<string>();
                textureUsers[tex].Add(rec.MonsterId);
            }

            if (!string.IsNullOrEmpty(rec.CodeSymbol))
            {
                var e = new DqixMonsterEdge();
                e.From = "code:" + (string.IsNullOrEmpty(rec.Module) ? "unknown" : rec.Module) + ":" + rec.CodeSymbol;
                e.To = "model:" + rec.ModelStem;
                e.Kind = DqixMonsterEdgeKind.Reference;
                e.Provenance = "symbol-binding";
                e.Uncertainty = DqixMonsterEdgeUncertainty.Supported;
                e.Repository = rec.Repository; e.Commit = rec.Commit;
                e.Region = rec.Region; e.Module = rec.Module;
                e.Address = rec.CodeAddress;
                result.Edges.Add(e);
            }

            if (!string.IsNullOrEmpty(rec.CodeSymbol) && !string.IsNullOrEmpty(rec.ArchivePath))
            {
                var e = new DqixMonsterEdge();
                e.From = "code:" + (string.IsNullOrEmpty(rec.Module) ? "unknown" : rec.Module) + ":" + rec.CodeSymbol;
                e.To = "archive:" + rec.ArchivePath;
                e.Kind = DqixMonsterEdgeKind.Loading;
                e.Provenance = "loading-reference";
                e.Uncertainty = DqixMonsterEdgeUncertainty.Hypothesis;
                e.Repository = rec.Repository; e.Commit = rec.Commit;
                e.Region = rec.Region; e.Module = rec.Module;
                result.Edges.Add(e);
            }
        }

        foreach (var kv in textureUsers)
        {
            if (kv.Value.Count > 1)
            {
                result.SharedTextures.Add(kv.Key);
                foreach (var monster in kv.Value)
                {
                    var e = new DqixMonsterEdge();
                    e.From = "texture:" + kv.Key;
                    e.To = "monster:" + monster;
                    e.Kind = DqixMonsterEdgeKind.Observation;
                    e.Provenance = "shared-texture";
                    e.Uncertainty = DqixMonsterEdgeUncertainty.Supported;
                    result.Edges.Add(e);
                }
            }
        }

        foreach (var rec in records)
        {
            if (rec != null && !rec.MissingEvidence && string.IsNullOrEmpty(rec.ArchivePath))
                result.Unresolved.Add("no-archive:" + (rec.ModelStem ?? ""));
        }

        // Assign deterministic scoped IDs (no order-dependent counter).
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in result.Edges)
        {
            string key = (e.From ?? "") + "|" + (e.To ?? "") + "|" + e.Kind + "|" + (e.Provenance ?? "") + "|" + (e.Repository ?? "") + "|" + (e.Commit ?? "") + "|" + (e.Module ?? "") + "|" + (e.Address ?? "");
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] b = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));
                var sb = new System.Text.StringBuilder();
                foreach (var x in b) sb.Append(x.ToString("x2"));
                string id = "edge:" + sb.ToString();
                int suffix = 1;
                while (usedIds.Contains(id)) { id = "edge:" + sb.ToString() + ":" + suffix++; }
                usedIds.Add(id);
                e.Id = id;
            }
        }

        return result;
    }

    public static List<DqixMonsterEdge> BuildEdges(IEnumerable<DqixMonsterRecord> records)
    {
        return Build(records).Edges;
    }

    public static List<string> DetectSharedTextures(IEnumerable<DqixMonsterRecord> records)
    {
        return Build(records).SharedTextures;
    }

    public static List<DqixMonsterEdge> ResolveContainerChain(DqixMonsterRecord record)
    {
        if (record == null) return new List<DqixMonsterEdge>();
        return ResolveContainerChain(record.ArchivePath, record.ModelStem, record.TextureIds);
    }

    public static List<DqixMonsterEdge> ResolveContainerChain(string archivePath, string modelStem)
    {
        return ResolveContainerChain(archivePath, modelStem, new List<string>());
    }

    public static List<DqixMonsterEdge> ResolveContainerChain(string archivePath, string modelStem, IEnumerable<string> textureIds)
    {
        var edges = new List<DqixMonsterEdge>();
        if (!string.IsNullOrEmpty(archivePath) && !string.IsNullOrEmpty(modelStem))
        {
            var e = new DqixMonsterEdge();
            e.From = "archive:" + archivePath;
            e.To = "model:" + modelStem;
            e.Kind = DqixMonsterEdgeKind.Containment;
            e.Provenance = "container-chain";
            e.Uncertainty = DqixMonsterEdgeUncertainty.Hypothesis;
            edges.Add(e);
        }
        foreach (var tex in textureIds ?? new List<string>())
        {
            if (string.IsNullOrEmpty(tex)) continue;
            var e = new DqixMonsterEdge();
            e.From = "model:" + modelStem;
            e.To = "texture:" + tex;
            e.Kind = DqixMonsterEdgeKind.TextureProvision;
            e.Provenance = "container-chain";
            e.Uncertainty = DqixMonsterEdgeUncertainty.Supported;
            edges.Add(e);
        }
        // Assign IDs.
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in edges)
        {
            string key = (e.From ?? "") + "|" + (e.To ?? "") + "|" + e.Kind + "|" + (e.Provenance ?? "");
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] b = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));
                var sb = new System.Text.StringBuilder();
                foreach (var x in b) sb.Append(x.ToString("x2"));
                string id = "edge:" + sb.ToString();
                int suffix = 1;
                while (used.Contains(id)) { id = "edge:" + sb.ToString() + ":" + suffix++; }
                used.Add(id);
                e.Id = id;
            }
        }
        return edges;
    }

    private static readonly Regex HashRegex = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

    public static string RedactString(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        if (HashRegex.IsMatch(value)) return "<hash>";
        return value;
    }

    public static List<string> RedactPrivateHashes(IEnumerable<string> values)
    {
        var result = new List<string>();
        if (values == null) return result;
        foreach (var v in values)
        {
            if (string.IsNullOrEmpty(v)) continue;
            if (Regex.IsMatch(v, "^[0-9a-fA-F]{64}$"))
                result.Add("<hash>");
            else
                result.Add(v);
        }
        return result;
    }
}