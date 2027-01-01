using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// <summary>
/// Projects verified equipment model links from the ROM-derived semantic index into the
/// read-only inventory shape consumed by the player preview. It never promotes inferred links.
/// </summary>
public static class DqixEquipmentInventoryIndexBuilder
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    public static int Write(string semanticIndexPath, string outputPath)
    {
        if (String.IsNullOrWhiteSpace(semanticIndexPath)) throw new ArgumentException("A semantic index path is required.", "semanticIndexPath");
        if (!File.Exists(semanticIndexPath)) throw new FileNotFoundException("The ROM-derived semantic index is missing.", semanticIndexPath);
        if (String.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("An output path is required.", "outputPath");

        JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 128 * 1024 * 1024, RecursionLimit = 128 };
        Dictionary<string, object> semantic = serializer.DeserializeObject(File.ReadAllText(semanticIndexPath, Utf8)) as Dictionary<string, object>;
        if (semantic == null || Text(semantic, "Kind") != "dqix-semantic-index")
            throw new InvalidDataException("The input is not a ROM-derived DQIX semantic index.");
        string romSha = Text(semantic, "RomSHA256");
        if (!IsSha256(romSha)) throw new InvalidDataException("The semantic index has no valid ROM identity.");
        string semanticSha = HashFile(semanticIndexPath);

        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (object entityValue in Items(semantic, "Entities"))
        {
            Dictionary<string, object> entity = entityValue as Dictionary<string, object>;
            if (entity == null || Text(entity, "EntityType") != "equipment") continue;
            string entityId = Text(entity, "EntityId");
            string displayName = EnglishName(entity);
            if (String.IsNullOrWhiteSpace(entityId) || String.IsNullOrWhiteSpace(displayName)) continue;

            Dictionary<string, Dictionary<string, object>> resources = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (object resourceValue in Items(entity, "Resources"))
            {
                Dictionary<string, object> resource = resourceValue as Dictionary<string, object>;
                if (resource == null || Text(resource, "Confidence") != "verified") continue;
                string id = Text(resource, "ResourceId");
                if (!String.IsNullOrEmpty(id) && !resources.ContainsKey(id)) resources.Add(id, resource);
            }

            List<Dictionary<string, object>> verifiedModels = new List<Dictionary<string, object>>();
            foreach (object relationshipValue in Items(entity, "Relationships"))
            {
                Dictionary<string, object> relationship = relationshipValue as Dictionary<string, object>;
                if (relationship == null || Text(relationship, "Type") != "model" || Text(relationship, "Confidence") != "verified") continue;
                Dictionary<string, object> resource;
                if (!resources.TryGetValue(Text(relationship, "TargetResourceId"), out resource)) continue;
                string relative = Text(resource, "RelativePath");
                string memberHash = RecordSha(resource);
                if (relative.IndexOf('!') < 0 || !IsSha256(memberHash)) continue;
                verifiedModels.Add(resource);
            }

            if (verifiedModels.Count == 0)
            {
                rows.Add(MakeRow(entityId, displayName, null, null, null, null, semanticSha));
                continue;
            }
            foreach (Dictionary<string, object> resource in verifiedModels)
            {
                string relative = Text(resource, "RelativePath");
                int split = relative.IndexOf('!');
                string archivePath = relative.Substring(0, split).Replace('/', '\\');
                string memberName = relative.Substring(split + 1);
                string memberHash = RecordSha(resource);
                string sourceRef = Text(Object(resource, "Evidence"), "Source");
                string rowIdentity = entityId + "|" + relative + "|" + memberHash;
                rows.Add(MakeRow(entityId, displayName, relative, archivePath, memberName, memberHash, semanticSha, sourceRef, rowIdentity));
            }
        }
        rows.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b) {
            return String.CompareOrdinal(Convert.ToString(a["rowId"], CultureInfo.InvariantCulture), Convert.ToString(b["rowId"], CultureInfo.InvariantCulture));
        });
        if (rows.Count == 0) throw new InvalidDataException("The semantic index contains no named equipment rows.");

        Dictionary<string, object> output = new Dictionary<string, object>();
        output["schemaVersion"] = 1;
        output["indexId"] = "equipment-sha256:" + semanticSha;
        output["sourceSetHash"] = "sha256:" + semanticSha;
        output["romSHA256"] = romSha;
        output["rows"] = rows.ToArray();
        output["sources"] = new string[] { "ROM-derived semantic index; verified model relationships only" };

        string destination = Path.GetFullPath(outputPath);
        string directory = Path.GetDirectoryName(destination);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, serializer.Serialize(output), Utf8);
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return rows.Count;
    }

    private static Dictionary<string, object> MakeRow(string entityId, string name, string relative, string archive, string member, string memberHash, string semanticSha, string sourceRef = null, string identity = null)
    {
        bool hasModel = !String.IsNullOrEmpty(relative);
        string rowId = "sha256:" + HashText(identity ?? (entityId + "|unresolved"));
        Dictionary<string, object> row = new Dictionary<string, object>();
        row["rowId"] = rowId;
        row["displayName"] = name;
        row["candidateKind"] = hasModel ? "resource" : "item";
        if (hasModel) row["resourcePath"] = member;
        row["semantic"] = new Dictionary<string, object> { { "slot", "unknown" }, { "status", "unknown" }, { "confidence", "unknown" } };
        row["rendering"] = new Dictionary<string, object> { { "threeDStatus", "unknown" }, { "nativeSignature", "unknown" }, { "modelReferences", new object[0] }, { "textureReferences", new object[0] }, { "skeletonId", null }, { "requiredBones", new object[0] }, { "rejectionReason", null } };
        row["compatibility"] = new object[] { new Dictionary<string, object> { { "compatible", "unknown" }, { "reason", "compatibility has not been established" }, { "confidence", "unknown" } } };
        if (hasModel)
        {
            row["gp2"] = new object[] { new Dictionary<string, object> { { "archivePath", archive }, { "memberName", member }, { "memberSha256", memberHash }, { "nativeSignature", "unknown" } } };
        }
        row["provenance"] = new object[] { new Dictionary<string, object> {
            { "type", "semantic-index" }, { "sourceRef", String.IsNullOrEmpty(sourceRef) ? entityId : sourceRef },
            { "sourceSha256", "sha256:" + semanticSha }, { "claim", hasModel ? "Verified ROM-derived model relationship." : "ROM-derived named equipment item; model relationship unresolved." },
            { "status", hasModel ? "verified" : "unknown" }
        } };
        return row;
    }

    private static string EnglishName(Dictionary<string, object> entity)
    {
        foreach (object value in Items(entity, "Names"))
        {
            Dictionary<string, object> name = value as Dictionary<string, object>;
            if (name != null && Text(name, "Language") == "en" && Text(name, "Confidence") == "verified") return Text(name, "Name");
        }
        return "";
    }

    private static string RecordSha(Dictionary<string, object> resource)
    {
        string record = Text(Object(resource, "Evidence"), "Record");
        Match match = Regex.Match(record, "(?:^|;)sha256=([0-9a-fA-F]{64})(?:;|$)");
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : "";
    }
    private static Dictionary<string, object> Object(Dictionary<string, object> value, string key)
    {
        object result;
        return value != null && value.TryGetValue(key, out result) ? result as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
    }
    private static IEnumerable Items(Dictionary<string, object> value, string key)
    {
        object result;
        return value != null && value.TryGetValue(key, out result) ? result as IEnumerable ?? new object[0] : new object[0];
    }
    private static string Text(Dictionary<string, object> value, string key)
    {
        object result;
        return value != null && value.TryGetValue(key, out result) && result != null ? Convert.ToString(result, CultureInfo.InvariantCulture) : "";
    }
    private static bool IsSha256(string value) { return Regex.IsMatch(value ?? "", "^[0-9a-fA-F]{64}$"); }
    private static string HashText(string text)
    {
        using (SHA256 sha = SHA256.Create()) return Hex(sha.ComputeHash(Utf8.GetBytes(text)));
    }
    private static string HashFile(string path)
    {
        using (SHA256 sha = SHA256.Create()) using (FileStream stream = File.OpenRead(path)) return Hex(sha.ComputeHash(stream));
    }
    private static string Hex(byte[] bytes)
    {
        StringBuilder result = new StringBuilder(bytes.Length * 2);
        foreach (byte value in bytes) result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
        return result.ToString();
    }
}
