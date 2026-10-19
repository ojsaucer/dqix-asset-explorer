using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public static class DqixDiagnostics
{
    public class NestedCause
    {
        public string stage;
        public string message;
        public string detail;
    }

    public class DiagnosticError
    {
        public string errorId;
        public string stage;
        public string timestamp;
        public string message;
        public List<NestedCause> nested;
        public string logPath;
        public string redactedSummary;
    }

    private static readonly Regex DrivePathRegex =
        new Regex(@"[A-Za-z]:\\[^\r\n""']*|[A-Za-z]:/[^\r\n""']*", RegexOptions.Compiled);
    private static readonly Regex UserSegmentRegex =
        new Regex(@"\\Users\\[^\\]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        string result = DrivePathRegex.Replace(text, "<path>");
        result = UserSegmentRegex.Replace(result, "\\<user>");
        return result;
    }

    public static DiagnosticError NewError(string stage, string message)
    {
        return new DiagnosticError
        {
            errorId = Guid.NewGuid().ToString(),
            stage = stage,
            timestamp = DateTime.UtcNow.ToString("o"),
            message = message,
            nested = new List<NestedCause>(),
            logPath = null,
            redactedSummary = Redact(message)
        };
    }

    public static void AddNested(DiagnosticError error, string stage, string message, string detail)
    {
        if (error == null) return;
        error.nested.Add(new NestedCause { stage = stage, message = Redact(message), detail = Redact(detail) });
    }

    public static string BuildRedactedSummary(DiagnosticError error)
    {
        if (error == null) return string.Empty;
        string summary = error.stage + ": " + Redact(error.message);
        if (error.nested.Count > 0)
        {
            summary += " (causes: ";
            var parts = new List<string>();
            foreach (var n in error.nested) parts.Add(n.stage + "=" + n.message);
            summary += string.Join("; ", parts) + ")";
        }
        return Redact(summary);
    }

    public static string WriteLog(string rootPath, DiagnosticError error)
    {
        if (error == null) throw new ArgumentNullException("error");
        if (string.IsNullOrEmpty(rootPath)) throw new ArgumentNullException("rootPath");
        string diagDir = System.IO.Path.Combine(rootPath, "diagnostics");
        System.IO.Directory.CreateDirectory(diagDir);
        string fileName = "diagnostic-" + error.errorId + ".json";
        string fullPath = System.IO.Path.Combine(diagDir, fileName);
        error.logPath = "diagnostics/" + fileName;
        error.redactedSummary = BuildRedactedSummary(error);
        var serializer = new JavaScriptSerializer();
        string json = serializer.Serialize(error);
        System.IO.File.WriteAllText(fullPath, json);
        return error.logPath;
    }

    public static string ExportReport(DiagnosticError error)
    {
        if (error == null) return string.Empty;
        // Allowlisted redacted fields only.
        var allowlisted = new Dictionary<string, object>
        {
            { "errorId", error.errorId },
            { "stage", error.stage },
            { "timestamp", error.timestamp },
            { "redactedSummary", Redact(error.redactedSummary ?? BuildRedactedSummary(error)) },
            { "logPath", error.logPath }
        };
        var serializer = new JavaScriptSerializer();
        return serializer.Serialize(allowlisted);
    }
}