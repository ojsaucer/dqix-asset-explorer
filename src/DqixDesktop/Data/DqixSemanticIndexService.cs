// In-exe driver for the v1 semantic index generator. The generator is compiled into this
// application, so preparation, the viewer's background refresh and the rebuild action can all
// produce the verified index without running any repository script. The existing generator
// fingerprint decides whether any work is needed: a good current index is not rebuilt.
using System;
using System.IO;

namespace Dqix.Working
{
    public static class DqixSemanticIndexService
    {
        /// <summary>Ensures the verified index exists for one prepared build. Returns the generator summary.</summary>
        public static string Ensure(string workspace, bool force)
        {
            if (String.IsNullOrWhiteSpace(workspace))
                throw new ArgumentException("A prepared workspace folder is required for the semantic index.", "workspace");
            string full = Path.GetFullPath(workspace);
            return DqixSemanticIndexGenerator.Run(full, "", "", force);
        }

        /// <summary>Loads the index after Ensure; a run that failed leaves the previous or missing state visible.</summary>
        public static DqixSemanticIndex LoadOrEnsure(string workspace, bool force, out string summary)
        {
            summary = Ensure(workspace, force);
            return DqixSemanticIndex.Load(workspace, "");
        }
    }
}
