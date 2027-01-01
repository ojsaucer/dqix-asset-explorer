using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Dqix.Data;

internal static class Program
{
    static int checks;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        checks++;
        Console.WriteLine("PASS: " + message);
    }

    static DqixRow Row(params string[] pairs)
    {
        var row = new DqixRow();
        for (int i = 0; i < pairs.Length; i += 2) row.Add(pairs[i], pairs[i + 1]);
        return row;
    }

    static DqixViewerLibrary Library(string workspace, string sourcePath, string sourceHash, string metadata)
    {
        string sourceFull = Path.IsPathRooted(sourcePath) ? sourcePath : Path.Combine(workspace, sourcePath);
        var asset = Row("AssetId", "asset:one", "SourceTexture", "model.nsbmd", "PixelHash", new string('a', 64),
            "ThumbnailPath", "", "Category", "Monsters", "Width", "1", "Height", "1", "Tags", "", "OccurrenceCount", "1",
            "Path", sourceFull);
        var occurrence = Row("AssetId", "asset:one", "CanonicalPath", sourceFull, "Kind", "nitro-texture", "Source", "archive/member",
            "SourcePath", sourcePath, "SourceSHA256", sourceHash, "OriginalId", "member-one", "ReplacementMetadata", metadata,
            "Category", "Monsters", "SourceContextCategory", "Monsters", "SourceContextSubcategory", "", "Subcategory", "");
        return new DqixViewerLibrary(new[] { asset }, new[] { occurrence }, Path.Combine(workspace, "manifests"), Array.Empty<string>());
    }

    static DqixViewerLibrary EmptyLibrary(string workspace)
    {
        return new DqixViewerLibrary(Array.Empty<DqixRow>(), Array.Empty<DqixRow>(), Path.Combine(workspace, "manifests"), Array.Empty<string>());
    }

    static DqixModelIndex Index(string workspace, DqixViewerLibrary library)
    {
        string source = Path.Combine(workspace, "inputs", "source.nsbmd");
        string native = Path.Combine(workspace, "inputs", "native.nsbmd");
        var context = new DqixModelContext
        {
            Id = "context-one", Source = "archive/member", OriginalId = "member-one", SourcePath = source,
            SourceSHA256 = "source-hash", NativePath = native, NativeSHA256 = "native-hash", WrapperChain = ""
        };
        DqixCatalogRow record = new DqixCatalogRow(library.Occurrences[0]);
        FieldInfo recordsField = typeof(DqixModelContext).GetField("Records", BindingFlags.Instance | BindingFlags.NonPublic);
        ((List<DqixCatalogRow>)recordsField.GetValue(context)).Add(record);
        context.AssetIds.Add("asset:one");
        var index = new DqixModelIndex { AdmittedOccurrenceRows = 1, MetadataRowsResolved = 1, InventoryRows = 0 };
        index.Contexts.Add(context);
        return index;
    }

    static string InvokeRead(string cache, DqixModelOptions options, DqixViewerLibrary library, string identity, out string reason)
    {
        MethodInfo read = typeof(DqixModelIndexCache).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic);
        object[] args = { cache, options, library, identity, CancellationToken.None, null };
        object result = read.Invoke(null, args);
        reason = (string)args[5];
        return result == null ? null : ((DqixModelIndex)result).Contexts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    static void Write(string cache, DqixModelOptions options, DqixModelIndex index, string identity)
    {
        MethodInfo write = typeof(DqixModelIndexCache).GetMethod("Write", BindingFlags.Static | BindingFlags.NonPublic);
        write.Invoke(null, new object[] { cache, options, index, identity });
    }

    static void Prepare(string workspace)
    {
        Directory.CreateDirectory(Path.Combine(workspace, "inputs"));
        Directory.CreateDirectory(Path.Combine(workspace, "TEXTURE_EXPORT"));
        File.WriteAllBytes(Path.Combine(workspace, "inputs", "source.nsbmd"), new byte[] { 1, 2, 3 });
        File.WriteAllBytes(Path.Combine(workspace, "inputs", "native.nsbmd"), new byte[] { 4, 5, 6 });
        File.WriteAllText(Path.Combine(workspace, "TEXTURE_EXPORT", "files.csv"), "Path,SHA256\n");
    }

    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "dqix-index-identity-" + Guid.NewGuid().ToString("N"));
        string copied = root + "-copy";
        try
        {
            Prepare(root);
            string metadata = "{\"DecodedRelativePath\":\"inputs/native.nsbmd\",\"DecodedSHA256\":\"native-hash\"}";
            var library = Library(root, "inputs/source.nsbmd", "source-hash", metadata);
            var options = new DqixModelOptions { Workspace = root };
            string identity = DqixModelIndexCache.CatalogIdentityFor(library, root, CancellationToken.None);
            string cache = Path.Combine(root, "model.idx");
            Write(cache, options, Index(root, library), identity);
            string reason;
            Check(InvokeRead(cache, options, library, identity, out reason) == "1", "second open accepts the unchanged saved index");
            Check(InvokeRead(cache, options, library, identity, out reason) == "1", "repeated open continues to reuse the saved index");

            var changed = Library(root, "inputs/source.nsbmd", "changed-source-hash", metadata);
            string changedIdentity = DqixModelIndexCache.CatalogIdentityFor(changed, root, CancellationToken.None);
            Check(identity != changedIdentity, "a changed catalog produces a different exact catalog identity");
            Check(InvokeRead(cache, options, changed, changedIdentity, out reason) == null && reason == "the occurrence catalog changed since the saved index",
                "changed catalog is refused with a rebuild reason");

            Prepare(copied);
            var copiedLibrary = Library(copied, "inputs/source.nsbmd", "source-hash", metadata);
            var copiedOptions = new DqixModelOptions { Workspace = copied };
            string copiedIdentity = DqixModelIndexCache.CatalogIdentityFor(copiedLibrary, copied, CancellationToken.None);
            string copiedCache = Path.Combine(copied, "model.idx");
            Write(copiedCache, copiedOptions, Index(copied, copiedLibrary), copiedIdentity);
            string copiedCount = InvokeRead(copiedCache, copiedOptions, copiedLibrary, copiedIdentity, out reason);
            Check(copiedCount == "1",
                "copied workspace with relative catalog paths reattaches its rows");
            Check(identity == copiedIdentity, "catalog identity is independent of the copied workspace root");

            string movedCount = InvokeRead(cache, copiedOptions, copiedLibrary, copiedIdentity, out reason);
            Check(movedCount == null && reason == "the saved index belongs to another workspace",
                "a copied cache from another root is rejected with an explicit workspace reason");

            string openRoot = root + "-open";
            Prepare(openRoot);
            File.WriteAllText(Path.Combine(openRoot, "TEXTURE_EXPORT", "files.csv"), "Signature,Source,Extension,Id,Parent,Path,SHA256\n");
            var emptyLibrary = EmptyLibrary(openRoot);
            var openOptions = new DqixModelOptions { Workspace = openRoot, CacheDirectory = "Cache" };
            openOptions.CompiledIdentity.Add("test.module", "module");
            openOptions.CompiledIdentity.Add("test.version", "version");
            openOptions.CompiledIdentity.Add("test.runtime", "runtime");
            openOptions.CompiledIdentity.Add("test.marker", "marker");
            var emptyResources = new DqixModelResources(emptyLibrary, openOptions);
            DqixModelIndexCache.Note firstNote;
            DqixModelIndexCache.Open(emptyResources, emptyLibrary, openOptions, CancellationToken.None, null, out firstNote);
            Check(!firstNote.FromCache, "first public Open builds and saves the synthetic index");
            DqixModelIndexCache.Note secondNote;
            DqixModelIndexCache.Open(emptyResources, emptyLibrary, openOptions, CancellationToken.None, null, out secondNote);
            Check(secondNote.FromCache, "second public Open reuses the saved synthetic index");
            var changedLibrary = Library(openRoot, "inputs/source.nsbmd", "changed-source-hash", "{}");
            var changedResources = new DqixModelResources(changedLibrary, openOptions);
            DqixModelIndexCache.Note changedNote;
            var changedProgress = new List<string>();
            DqixModelIndexCache.Open(changedResources, changedLibrary, openOptions, CancellationToken.None, changedProgress.Add, out changedNote);
            Check(!changedNote.FromCache && changedProgress.Any(message => message.Contains("occurrence catalog changed")),
                "public Open rebuilds after catalog identity changes and reports the cause");
            Console.WriteLine("Model index identity: " + checks + " checks passed.");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(copied)) Directory.Delete(copied, true);
            if (Directory.Exists(root + "-open")) Directory.Delete(root + "-open", true);
        }
    }
}
