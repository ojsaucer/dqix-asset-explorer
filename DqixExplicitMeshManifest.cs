using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

public static class DqixExplicitMeshManifest
{
    public static void LoadInto(string manifestPath, DqixExplicitMeshProvider provider)
    {
        if (String.IsNullOrEmpty(manifestPath) || provider == null) throw new ArgumentNullException();
        if (!File.Exists(manifestPath)) throw new FileNotFoundException("Mesh manifest not found.", manifestPath);
        JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        object parsed = serializer.DeserializeObject(File.ReadAllText(manifestPath));
        Dictionary<string, object> root = parsed as Dictionary<string, object>;
        object raw;
        if (root != null)
        {
            if (!root.TryGetValue("rows", out raw) || !(raw is object[])) throw new InvalidDataException("Mesh manifest rows are missing.");
        }
        else if (parsed is object[]) raw = parsed;
        else throw new InvalidDataException("Mesh manifest is neither an object nor an array.");
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
        foreach (object item in (object[])raw)
        {
            Dictionary<string, object> row = item as Dictionary<string, object>; if (row == null) throw new InvalidDataException("Malformed mesh manifest row.");
            string member = Value(row, "member"); string hash = Value(row, "sourceMemberSHA256");
            if (String.IsNullOrEmpty(member)) member = Value(row, "memberName");
            if (String.IsNullOrEmpty(hash)) hash = Value(row, "memberSHA256");
            if (String.IsNullOrEmpty(member) || String.IsNullOrEmpty(hash)) throw new InvalidDataException("Mesh manifest row lacks member/hash.");
            string outputDirectory = Value(row, "outputDirectory");
            string dae = String.IsNullOrEmpty(outputDirectory)
                ? Path.Combine(directory, Path.GetFileNameWithoutExtension(member) + ".dae")
                : Path.Combine(outputDirectory, Path.GetFileNameWithoutExtension(member) + ".dae");
            provider.RegisterResource(member, hash, dae);
        }
    }
    static string Value(Dictionary<string, object> row, string key){object value;return row.TryGetValue(key,out value)&&value!=null?Convert.ToString(value):"";}
}
