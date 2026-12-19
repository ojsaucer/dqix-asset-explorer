# src/ desktop application source

`src/` holds the current C# desktop application. It is no longer empty
scaffolding. The layout is:

- `DqixDesktop/` - the main desktop project (`DqixDesktop.csproj`, 60 `.cs`
  files): the viewer and pages, the preparation stages under `Preparation/`,
  the startup and workspace code under `Workspace/`, and the shell code under
  `Shell/`. See `DqixDesktop/README.md` for build and publish details.
- `DqixLauncher/` - the small launcher project (`DqixLauncher.csproj`,
  `Program.cs`).

Build with `Publish-DqixSingleFile.ps1` (or `dotnet build` on
`src/DqixDesktop/DqixDesktop.csproj`). The runtime helper sources at the repo
root (`*.cs`, compiled by `CompileAll2.ps1`) stay at the root; `src/` is the
compiled desktop project, not the whole source tree.

When moving or adding source files, update the build files, helper lists,
hash/identity checks, tests and the release allowlist (`dqix-release-files.json`
and `DqixPreparationStages.ps1`). New runtime files must also be registered in
`CompileAll2.ps1` and the startup fingerprint.
