using System.Text.Encodings.Web;
using System.Text.Json;

// System.Web.Script.Serialization (the .NET Framework writer) put a quote inside a string as \" and
// left ASCII alone. System.Text.Json default writes \u0022 instead, which changes package bytes and
// every hash taken over them. Packages that the scripts also write use this writer so the bytes and the
// binding hashes stay the same, and a package made by either side reads the same in the other.
public static class DqixPackageJson
{
    public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        IncludeFields = true,
        MaxDepth = 16
    };

    public static string Serialize(object value)
    {
        return JsonSerializer.Serialize(value, Options);
    }
}
