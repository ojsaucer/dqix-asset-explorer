using System;
using System.Collections.Generic;

/// <summary>Platform-neutral model loading and cache configuration.</summary>
public sealed class DqixModelOptions
{
    public string Workspace, CacheDirectory;
    public string CodeDirectory;
    public string ConverterPath;
    public string CodeFolder;
    public readonly List<string> PreviewProtectedDirectories = new List<string>();
    public readonly Dictionary<string, string> HelperHashes = new Dictionary<string, string>(StringComparer.Ordinal);
    public readonly Dictionary<string, string> CompiledIdentity = new Dictionary<string, string>(StringComparer.Ordinal);
}
