// Test-only shims for Test-DqixMetadataPaletteSignature.ps1.
// Windows PowerShell Add-Type targets .NET Framework: it has no System.Text.Json and it does not
// compile the net10 preparation helpers CandidateStage/LibraryStage (those pull workspace and
// serializer dependencies). MetadataStage only uses these members outside the palette signature
// helper under test, so the test compiles the real MetadataStage.cs against these stubs.
using System;
using System.Collections.Generic;
using Dqix.Data;

namespace Dqix.Preparation
{
    public class DqixJsonSerializer
    {
        public object DeserializeObject(string json)
        {
            return new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(json);
        }
    }

    public static class CandidateStage
    {
        public static List<string[]> ReadCsv(string path) { throw new NotSupportedException("test stub"); }
    }

    public static class LibraryStage
    {
        public static DqixRow RowOf(string[] values, string[] header) { return new DqixRow(); }
        public static string CompressedJson(object value) { return "{}"; }
        public static string PsJson(object value, bool indented) { return "{}"; }
        public static void WriteCsv(string path, List<DqixRow> rows, string[] columns) { }
        public static void WriteText(string path, string text, bool bom) { }
    }
}
