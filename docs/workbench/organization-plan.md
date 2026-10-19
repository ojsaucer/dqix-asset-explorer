# Mechanical organization plan (Wave 4 O1)

Status: **deferred / closed for this pass** (2026-10-19). No files moved. Moves require an
integrator updating source lists, hashes, script-root references, tests, and release
allowlists; that is not authorized in the current scope. Keep this as a future option,
not an open task.

## Candidate isolated modules (move in small batches)

- `DqixDiagnostics.cs` -> `src/Core/Diagnostics/`
- `DqixPortableProject.cs` -> `src/Core/Projects/`
- `DqixDecompReference.cs` -> `src/Research/Reference/`
- `DqixResearchStore.cs` -> `src/Research/Persistence/`
- `DqixMonsterRelationshipProvider.cs` -> `src/Research/Relationships/`
- `DqixBrowserShellModel.cs` -> `src/Desktop/Shell/`
- `DqixResearchWorkflow.cs` -> `src/Research/Workflow/`
- `DqixPreparationCache.cs` -> `src/Core/Caching/`

## Compatibility wrappers

Keep old entry points via thin wrappers:
- PowerShell modules remain at repo root (dot-sourced) and internally load the moved .cs via updated paths.
- `Initialize-DqixViewerStartup.ps1` source list updated to new paths in one integrator commit.

## Compiled-host spike

Time-boxed feasibility spike (parser, renderer, WinForms/WPF, dependency,
licensing, packaging, export parity) runs separately after G2. Adopt only with
explicit parity evidence and approved migration decision; otherwise defer. No
changes to release path during spike.