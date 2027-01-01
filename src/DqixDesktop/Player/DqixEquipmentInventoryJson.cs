using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

// Read-only adapter from the frozen equipment-index JSON shape to the UI-neutral
// inventory model. No slot, 3D, or compatibility promotion occurs here.
public static class DqixEquipmentInventoryJson
{
    public static DqixEquipmentInventoryModel Load(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
        if (!File.Exists(path)) throw new FileNotFoundException("Equipment index not found.", path);
        string json = File.ReadAllText(path);
        // The frozen full inventory is intentionally retained (including unknown
        // rows) and is larger than JavaScriptSerializer's small default limit.
        // Keep a bounded upper limit rather than silently truncating evidence.
        JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        object parsed = serializer.DeserializeObject(json);
        Dictionary<string, object> root = parsed as Dictionary<string, object>;
        if (root == null) throw new InvalidDataException("Equipment index root is not an object.");
        object version;
        if (!root.TryGetValue("schemaVersion", out version) || Convert.ToInt32(version) != 1)
            throw new InvalidDataException("Unsupported equipment index schema.");
        object rawRows;
        if (!root.TryGetValue("rows", out rawRows)) throw new InvalidDataException("Equipment index rows are missing.");
        object[] rows = rawRows as object[];
        if (rows == null) throw new InvalidDataException("Equipment index rows are not an array.");
        DqixEquipmentInventoryModel model = new DqixEquipmentInventoryModel();
        foreach (object raw in rows)
        {
            Dictionary<string, object> row = raw as Dictionary<string, object>;
            if (row == null) throw new InvalidDataException("Equipment index contains a malformed row.");
            model.Add(ToRow(row));
        }
        return model;
    }

    private static DqixEquipmentInventoryRow ToRow(Dictionary<string, object> row)
    {
        DqixEquipmentInventoryRow result = new DqixEquipmentInventoryRow();
        result.RowId = StringValue(row, "rowId");
        result.DisplayName = StringValue(row, "displayName");
        result.CandidateKind = StringValue(row, "candidateKind");
        Dictionary<string, object> semantic = ObjectValue(row, "semantic");
        result.Slot = StringValue(semantic, "slot", "unknown");
        result.SlotStatus = StringValue(semantic, "status", "unknown");
        Dictionary<string, object> rendering = ObjectValue(row, "rendering");
        result.ThreeDStatus = StringValue(rendering, "threeDStatus", "unknown");
        Dictionary<string, object> compatibility = FirstObject(row, "compatibility");
        result.Compatibility = StringValue(compatibility, "compatible", "unknown");
        result.NativeSignature = StringValue(rendering, "nativeSignature", "unknown");
        // The preparation-generated index records a verified member separately from runtime traces.
        // Keep the explicit path without manufacturing a runtime row.
        result.ResourcePath = StringValue(row, "resourcePath", result.ResourcePath);
        object runtimeRaw;
        if (row.TryGetValue("runtime", out runtimeRaw) && runtimeRaw is object[])
        {
            foreach (object item in (object[])runtimeRaw)
            {
                Dictionary<string, object> runtime = item as Dictionary<string, object>;
                if (runtime == null) continue;
                result.ResourcePath = StringValue(runtime, "generatedResourcePath", result.ResourcePath);
                if (String.IsNullOrEmpty(result.DisplayName)) result.DisplayName = StringValue(runtime, "itemLabel");
            }
        }
        result.SourceHash = StringValue(row, "rowId");
        Dictionary<string, object> provenance = FirstObject(row, "provenance");
        result.Provenance = StringValue(provenance, "type");
        result.Detail = StringValue(provenance, "claim");
        Dictionary<string, object> gp2 = FirstObject(row, "gp2");
        result.SourceHash = StringValue(gp2, "memberSha256", result.SourceHash);
        return result;
    }

    private static Dictionary<string, object> ObjectValue(Dictionary<string, object> value, string key)
    {
        object result; return value != null && value.TryGetValue(key, out result) ? result as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
    }
    private static Dictionary<string, object> FirstObject(Dictionary<string, object> value, string key)
    {
        object result; if (value == null || !value.TryGetValue(key, out result)) return new Dictionary<string, object>();
        object[] array = result as object[]; return array != null && array.Length > 0 ? array[0] as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
    }
    private static string StringValue(Dictionary<string, object> value, string key, string fallback = "")
    {
        object result; if (value == null || !value.TryGetValue(key, out result) || result == null) return fallback;
        return Convert.ToString(result) ?? fallback;
    }
}
