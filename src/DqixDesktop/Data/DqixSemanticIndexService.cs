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
            if (String.IsNullOrWhiteSpace(workspace))
                throw new ArgumentException("A prepared workspace folder is required for the semantic index.", "workspace");

            // A verified index is a complete startup input in its own right. Generated
            // workspaces can contain the index without the source tables, so check it before
            // invoking the table-backed generator. Force remains an explicit rebuild request.
            DqixSemanticIndex existing = DqixSemanticIndex.Load(workspace, "");
            if (!force && existing.IsLoaded)
            {
                summary = "Reused verified prebuilt semantic index: " + existing.EntityCount.ToString() + " entities.";
                return existing;
            }

            try
            {
                summary = Ensure(workspace, force);
            }
            catch (Exception failure)
            {
                if (existing.IsLoaded)
                    throw new InvalidOperationException("A valid prebuilt SEMANTIC_INDEX\\semantic-index.json is present, but the requested prepared-table rebuild failed: " + failure.Message, failure);
                if (existing.Status == DqixSemanticIndex.StatusMissing)
                    throw new InvalidOperationException("No prebuilt SEMANTIC_INDEX\\semantic-index.json is present, and the prepared-table index could not be built: " + failure.Message, failure);
                throw new InvalidOperationException("The prebuilt SEMANTIC_INDEX\\semantic-index.json is not valid (" + existing.StatusMessage + "), and the prepared-table index could not be built: " + failure.Message, failure);
            }
            return DqixSemanticIndex.Load(workspace, "");
        }
    }
}
