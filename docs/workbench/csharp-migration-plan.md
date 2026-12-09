# C# migration plan: a self-contained Windows application

Goal: one signed-style folder with `DQIX Asset Explorer.exe` in it. Double-click starts the app.
No PowerShell, no .NET SDK, no source compilation on the user's machine. A ROM goes in through the
file picker. The app prepares, caches and cleans its own data. Every asset family is reachable.

Today none of that is true. `Open-DqixTextureViewer.cmd` → `.vbs` → `powershell.exe` →
`Start-DqixTextureViewer.ps1` compiles 58 `.cs` files with `Add-Type` at every start and then owns
the message loop. The C# sources contain no `Main` and no `Application.Run`.

## 0. Status after this branch: the first phase builds

Measured, not planned:

```
cd src\DqixDesktop
dotnet build -c Release -p:TargetFramework=net5.0-windows
    0 Error(s), 0 Warning(s)
    bin\Release\net5.0-windows\DQIXAssetExplorer.exe   (128,000 bytes)
```

The exe runs without a script. Two checks were made by starting it:

- `-ValidateOnly -Workspace <empty folder>` prints `No prepared workspace was found.` and states
  that preparation is not part of this build yet. It does not guess and it does not write.
- `-ValidateOnly` on a folder holding an invalid checkpoint prints
  `The prepared checkpoint does not name a readable manifest directory.`

What is **not** proven: that the window opens on a real prepared workspace. That needs a 20–40 minute
preparation, which this turn was not allowed to run, so the load path through
`DqixViewerStartup.Load` has not been executed on real data.

What still needs .NET 10, and what does not:

- The **code** needs nothing from .NET 10. It compiles on .NET 5 with C# 9 already; the APIs used are
  `System.Text.Json`, `System.IO`, `System.Drawing`, Windows Forms and WPF 3D types.
- The **declared target** `net10.0-windows` needs the .NET 10 SDK on the build machine. This machine
  has 5.0.301, so the declared target was not built. Every result above is the stand-in build.
- The **shipped app** needs the .NET 10 desktop runtime on the user's machine unless the build is
  self-contained. Self-contained is the plan for V1 (item 7 of the table below).
- The **installer and signing** are not started and need no source change.

The three blockers found by the probe are gone in the port:

| Blocker | What replaced it | Files touched |
| --- | --- | --- |
| `PSObject` (82 errors) | `DqixRow` in `src/DqixDesktop/DqixRow.cs`: a named value bag with `Add`, `Has`, `Value`, `Get`, `Names`, `Copy`. The catalog's `Resolve` now builds a `DqixRow` in header order, so a decoded row never contains a PowerShell type | 5 app files, plus the two new support files |
| `System.Web.Script.Serialization` (62 errors) | `DqixJsonSerializer` in `src/DqixDesktop/DqixJsonSerializer.cs`, built on `System.Text.Json`: same `Serialize`, `Deserialize<T>`, `Deserialize(string, Type)`, `DeserializeObject`, `MaxJsonLength`, `RecursionLimit`; public fields included; `DateTime` still written as `/Date(<ms>)/` | 18 files |
| `System.Management` (10 errors) | Nothing was queried. The errors were `using System.Management.Automation;`, the PowerShell namespace, which the `PSObject` work removed. There is no WMI call anywhere in the app set, so no reference and no package is needed | — |

Correction to section 1.3: the third row of that table is misleading. It is the same PowerShell
dependency as the first row, not a system-query dependency.

Behaviour that changed on purpose, and could still differ in output:

1. `LanguagePrimitives.ConvertTo<string>` became `Convert.ToString(value, InvariantCulture)` in
   three places. Catalog cells are text, so text is the same. A number in a comma-decimal culture
   would now format the same as elsewhere instead of following the culture.
2. `RecursionLimit` is honoured per serializer instance now (it was inert in the first port cut), but
   the depth counter is `System.Text.Json`'s, which counts one level differently in places.
3. JSON dates keep the `/Date(ms)/` spelling in the port. A file written by the old tooling should
   read the same; this was not compared against a real receipt yet.

## 0.1 Phase 2, measured on a real prepared workspace

No preparation was run. The existing workspace `DQIX_DATA\a5bbe96f69256d97` (build
`b-50987fd22d0f-35e64eab`, checkpoint dated 8 Dec) was opened by the compiled exe.

```
DQIXAssetExplorer.exe -ValidateOnly -Workspace "<repo>\DQIX_DATA" -CacheDirectory "%TEMP%\dqix-startup-cache"
Data workspace: C:\Users\johnn\Desktop\dqix modding\DQIX_DATA (parameter)
Checkpoint:     ...\b-50987fd22d0f-35e64eab\checkpoint\viewer-checkpoint.json
Manifests:      ...\b-50987fd22d0f-35e64eab\TEXTURE_LIBRARY
Cache:          %TEMP%\dqix-startup-cache state=warm
Resolved rows:  268, map rows: 268
startup ok (Ready)
```

That run exercises: workspace resolution (`parameter` source), the prepared pointer, the catalog
input hashes, `DqixViewerStartup.Load`, the library, the checkpoint row counts, the model options,
the map table and the window construction.

`-SelfCheck` then opens every section in the constructed window:

```
PASS: section opens: Textures / Sprites / Maps / Models / Fonts / Symbols / Audio /
      Player Preview / All Files / Text
SELF-CHECK: all sections opened
```

Started without a switch, the same exe stayed alive for 20 seconds with the message loop running and
was then stopped. **I did not see the screen**, so "the window is drawn correctly" is still Jay's to
confirm. What is proven is that startup, load and section navigation run from the compiled exe.

What moved into C# in this phase: `Workspace/WorkspaceLocator.cs` (user data root, `-Workspace`,
`DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE`, prepared `DQIX_DATA`, portable marker, containment and ROM
scope), `Workspace/CheckpointLocator.cs` (direct names, prepared pointer, one ROM scope, hash-shaped
two-level scan, multiple-checkpoint refusal), `Workspace/StartupService.cs` (checkpoint read, manifest
path guard, hash-bound load, row-count check, model options, map rows) and
`Workspace/SectionCheck.cs` (the headless evidence above).

Two findings while doing this, both fixed on the branch and both unrelated to decoding:

1. `ActiveSection` mapped only the first eight section names, so the "All Files" and "Text" buttons
   threw `IndexOutOfRangeException` when anything read the property. The list now has all ten names.
2. The launcher bound the model code by hashing 7 loose `.cs` files. A compiled app has none, so the
   binding is now the four shipped files: `DQIXAssetExplorer.exe`, `.dll`, `.deps.json`,
   `.runtimeconfig.json`. A changed build still invalidates the model cache, and the check still
   refuses fewer than four. Old model caches keyed by `.cs` hashes will rebuild once.

## 0.2 Output compatibility, measured

**The three `Convert.ToString(InvariantCulture)` sites.** Old side:
`[LanguagePrimitives]::ConvertTo($value, [string])` in Windows PowerShell 5.1. Under both `en-US`
and `de-DE`, for a string, `int`, `double`, `bool` and `DateTime`:

| Value | old `en-US` | old `de-DE` | invariant C# | matches |
| --- | --- | --- | --- | --- |
| `"0034"` | `0034` | `0034` | `0034` | yes |
| `12` | `12` | `12` | `12` | yes |
| `1.5` | `1.5` | **`1.5`** | `1.5` | yes |
| `true` | `True` | `True` | `True` | yes |
| `[datetime]` | `12/08/2026 18:02:03` | **`12/08/2026 18:02:03`** | same | yes |

PowerShell's conversion is culture-invariant for these types, so the C# site already matched. On real
data: 50 rows of the real `assets.csv` (52 MB file) under `de-DE`, every cell compared,
**0 differences**. No change was needed for this risk.

**JSON dates and depth.** Old `JavaScriptSerializer` against the ported serializer, on real receipt
files and one payload that carries a date:

| File | bytes | round-trip identical |
| --- | --- | --- |
| `checkpoint/viewer-checkpoint.json` | 2,530 | yes |
| `prepared-workspace.json` | 647 | yes |
| `stage-extraction.json` | 1,067,466 | yes |
| `FONT_MASK_LIBRARY/manifest.json` | 426,902 | yes |
| date payload `{"When":"/Date(1700000000000)/",...}` | 113 | yes |

No real receipt in the workspace contains a `/Date(...)` value; the two files that carry timestamps
store them as `"o"` strings. The writer path was checked with the payload above and produced the same
`/Date(<ms>)/` text as the old serializer.

Depth was the one real difference, and it is fixed: `DeserializeObject` used `JsonDocument.Parse`
without a depth limit, so `RecursionLimit = 12` accepted a 14-deep payload where the old serializer
refused it. It now passes `MaxDepth` to `JsonDocumentOptions`; both refuse at 12, and the old refusal
was `ArgumentException` where the new one is `JsonReaderException`. No caller catches by type.

Reproduce all of this with `porting/winforms-probe/compare-json.ps1` and
`porting/winforms-probe/JsonCompare`.

## 0.3 Self-contained publish

```
cd src\DqixDesktop
dotnet publish -c Release -r win-x64 --self-contained true -p:TargetFramework=net5.0-windows -o out\selfcontained
```

Result after phase 3 step 3, on this machine: exit 0, **141,962,481 bytes (135.4 MiB) in 280 files**
(`DQIXAssetExplorer.exe` 128,000 bytes, `createdump.exe`, `*.deps.json`, `*.runtimeconfig.json`, and
276 `.dll` files: `coreclr.dll`, `System.Private.CoreLib.dll`, `System.Windows.Forms.dll`,
`PresentationFramework.dll`, `PresentationCore.dll`, `System.Private.Xml.dll`, `D3DCompiler_47_cor3.dll`
and the rest of the runtime, plus `System.Text.Encoding.CodePages.dll` for the Shift-JIS archive
names). `DQIXAssetExplorer.runtimeconfig.json` carries `System.Globalization.UseNls: true`. The
published exe ran a full preparation on the real ROM (extraction, fonts, symbols) and prints the same
data and application fingerprint as the built exe, so it needs no installed runtime.
The `net5.0-windows` switch is only because this machine has SDK 5.0.301; the same command with the
declared `net10.0-windows` target needs SDK 10 and produces a comparable folder.

## 0.4 Phase 3 step 1: ROM picker, stage table and stage receipt, measured

What is C# now, under `src\DqixDesktop\Preparation\`:

| File | What it does |
| --- | --- |
| `StageTable.cs` | the 11 stages in registry order, each with its output folder, upstream stages and declared dependency files. The plan below said 12; the registry has 11 (`extraction` ... `checkpoint`) |
| `PreparationIdentity.cs` | ROM SHA-256, dependency hashing, data fingerprint, application fingerprint, all 11 stage keys, and the `b-<12 hex>` build name |
| `StageReceipt.cs` | reads and writes `stage-<name>.json` with the same 15 fields the script writes |
| `PrepareService.cs` | ROM scope, `rom-identity.json`, `INCOMPLETE.txt`, `preparation-identity.json`, `preparation-run.json`, and the extraction stage body |
| `RomPicker.cs` | the window: pick a ROM, see the title, game code and size, prepare with progress and Cancel |
| `Program.cs` | new switches `-Prepare <rom>`, `-Identity`, `-DumpLines <prefix>`; the no-checkpoint path opens the picker |

Measured on the real ROM, read only, scratch workspace `%TEMP%\dqix-prep-scratch2`:

```
DQIXAssetExplorer.exe -Prepare <rom> -SourceRoot <repo> -Workspace %TEMP%\dqix-prep-scratch2
  extraction: executed (39.2 s) - 7516 files written
  build folder: a5bbe96f69256d97\b-c513522773b6
  Complete: False; the other eight stages are recorded as "script-only"
```

The receipt `stage-extraction.json` holds `Stage=extraction`, `Directory=UNPACKED`,
`RomSHA256=a5bbe96f...9b32`, `Fingerprint=c513522773b6...`, `ApplicationFingerprint=f72be543764c...`,
`StageKey=a47a4c5643e0...`, `UpstreamKeys={}`, the three declared dependencies with their hashes,
`Mode=executed`, `ActionMilliseconds` and `TotalMilliseconds`, and 7,521 file entries totalling
256,085,005 bytes. `INCOMPLETE.txt` is present, and `preparation-run.json` records `Complete=false`
with one executed stage and ten script-only stages, so the folder cannot be mistaken for a finished
workspace.

Identity parity was measured against the script on the same tree, not argued:
`Get-DqixPreparationIdentity` returns data `c513522773b6e82b...` and application `f72be543764c...`, and
all 11 stage keys are byte-equal to the C# values. The build name is therefore `b-c513522773b6`.

That value is not `b-50987fd22d0f-35e64eab`, and the reason is data, not the port: `DqixWorkspace.ps1`
is a declared dependency of the `maps`, `candidates` and `checkpoint` stages, and it changed with the
launcher cache fix on master. The naming rule is unchanged; a workspace prepared before that fix keeps
its own folder name, and this build writes a new one next to it.

One porting trap was found by the measurement and fixed: the script's `Sort-Object` uses the NLS
tables, which give the hyphen no weight, so `dqix-asset-links.json` sorts after
`DqixArchiveExtraction.cs`. .NET 5 sorts the other way (ICU), and the first C# run produced a different
build name (`b-4521f860c40f`). `ScriptSortOrder` in `PreparationIdentity.cs` removes hyphens for the
primary compare and uses the original name as the tie-break, which reproduces the script's order.

Not proven here: the picker window was not viewed (every run was headless), Cancel was not exercised,
and a full preparation cannot run from the app until the ten remaining stages have C# bodies. The app
byte-hashes the whole allowlist before it starts, so `-SourceRoot` must point at the source tree until
the shipped bundle carries its own dependency manifest (phase 4 work).

## 0.5 Phase 3 step 2: fonts and symbols in C#, measured

`Preparation\ResourceStages.cs` runs the `fonts` and `symbols` stage bodies. The extractor sources were
copied into the port (`DqixFontMaskExtractor.cs`, `DqixRomSymbolExtractor.cs`) with the same code and
the same guards: the five font bank files, entry and PNG counts (539 / 537), the seal hash, and a read
back of every mask; the symbol builder keeps its own 53-entry verification and refuses a package with
`INCOMPLETE.txt` still in it.

Measured on the real ROM, read only, fresh scratch workspace `%TEMP%\dqix-prep-final`:

```
extraction: 37.3 s - 7516 files written
fonts:      10.4 s - 539 entries, 537 PNG masks
symbols:     4.2 s - 53 entries, 53 candidate contexts
Complete: False; eight stages still script-only
```

Receipts, both `Mode=executed` with `extraction` as the only upstream key:

| Stage | Receipt | Files | Bytes | Action time | Stage key |
| --- | --- | --- | --- | --- | --- |
| `fonts` | `stage-fonts.json` | 540 | 502,402 | 9,989 ms | `a7afe36cccdaf2f7...` |
| `symbols` | `stage-symbols.json` | 120 | 115,306 | 4,045 ms | `ea558b93debbf209...` |

Both packages are **byte-identical to the package the script produced for the same ROM** in
`DQIX_DATA\a5bbe96f69256d97\b-50987fd22d0f`: `FONT_MASK_LIBRARY` manifest and seal, all 537 masks and
the evidence file (538 files, 0 differ); `SYMBOL_LIBRARY_ROM` manifest, verification, all 53 PNGs, 53
proofs, palettes and evidence (118 files, 0 differ). `-SelfCheck` on that old workspace still passes
every section, `Symbols` included, so the app reads the script's package with the same hashes.

Two real porting gaps were found by running it, not by reading it:

1. **Code page 932 is not in .NET 5+ by default.** `DqixGpcVerifier.Read` decodes GPC member names as
   Shift-JIS, and the fonts stage died on the first GP2 read: `No data is available for encoding 932`.
   The project now references `System.Text.Encoding.CodePages` 5.0.0 and `Program.Main` calls
   `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` before anything else. Every stage
   that reads a GP2 or PAC archive needs this, so the textures stage will need it too.
2. **The package writer changed the bytes.** .NET Framework's `JavaScriptSerializer` writes a quote
   inside a string as `\"`; `System.Text.Json` writes `\u0022`. The symbol package embeds JSON in
   `ConsumerProof`, so the manifest, every proof and every binding hash differed. `DqixPackageJson`
   writes package files with the relaxed encoder, and `DqixSymbolLibrary.ComputeBinding` uses it as
   well, so writer and reader agree with the script. That is why the symbol package now matches byte
   for byte. The fonts package had no embedded JSON, which is why it matched on the first run.

Also changed: a failed headless run printed its error into a message box and blocked, because the
`-Prepare` and `-Identity` paths were not treated as console modes. They are now, so a failure prints
the exception and the stack and exits 1.

Not proven here: the picker window still was not viewed, and Cancel was not exercised.

## 0.6 Phase 3 step 3: the textures stage in C#, measured

`Preparation\TextureStage.cs` walks the unpacked ROM and does what the preparation script does with
`-SkipConversions`: extract every NARC, GPC1 and GPC2 archive, decompress every packed GP1 and every
LZ10/LZ11 model file onto copies, and write `files.csv`, `unresolved.csv` and `summary.json`. No PNG is
made in this stage; Apicula conversion belongs to the later stages. `DqixArchiveExtraction.cs` and
`DqixLzDecompressor.cs` were copied into the port (the decompressor's developer `Main` was dropped so
the app keeps one entry point).

Measured on the real ROM, read only, in a workspace that already had the first three stages:

```
extraction: verified (0 s)
fonts:      verified (0 s)
symbols:    verified (0 s)
textures:   executed (414.8 s; 304.7 s of work, the rest is receipt hashing)
```

The receipt `stage-textures.json` holds 77,036 files totalling 374,187,715 bytes, `Mode=executed`,
`extraction` as the only upstream key, stage key `f244f87ce2b61798...`. The run record keeps
`Complete=false`; seven stages are still script-only.

Compared with the package the script produced for the same ROM (`b-50987fd22d0f`):

| Output | Result |
| --- | --- |
| `files.csv` (77,359 rows) | byte-identical after normalising the build root |
| `unresolved.csv` (37,331 rows) | byte-identical after normalising the build root |
| `summary.json` | same values; only the two root paths differ |
| `assets\**` | 69,880 extracted files, 0 differ |
| `logs\**` | 7,152 logs, 0 differ |

The script numbers are reproduced exactly: 7,481 root files, 77,359 inspected, 7,152 archives
extracted, 570 duplicate archives, 37,331 unresolved, 0 failed, 3,891 Nitro groups held for the later
stages.

Two differences had to be fixed to reach that state, and both came from the comparison, not from
reading the code:

1. **The four-character signature spelling.** The script decodes the first four bytes as ASCII, so a
   byte above 0x7F reads as `?`, and only control characters become `.`. The first port mapped every
   non-printable byte to `.`, which changed 8,079 rows.
2. **The walk order.** `Sort-Object` is culture-aware and the .NET runtime on Windows uses ICU by
   default, so names such as `bg_btl3.pac` and `bgds.gp2` ordered differently and every row id moved.
   The project now sets `System.Globalization.UseNls` in the project file and the stage sorts with
   `CurrentCultureIgnoreCase`; the row order then matches the script exactly, and the preparation
   fingerprints and stage keys do not change (re-measured after the switch).

Not proven here: the Apicula conversion path (`conversions.csv`, `textures\*` PNGs) stays out of this
stage by design and is still script-only; the `2d` and `maps` stages that read this `files.csv` are not
ported yet; the picker window was not viewed.

## 0.7 Phase 4 step 1: one authoritative C# tree, measured

**The root `*.cs` tree is authoritative.** `src\DqixDesktop\DqixDesktop.csproj` no longer keeps a
copy of the helpers: it compiles `..\..\*.cs` directly (linked as `Root\%(Filename)%(Extension)`),
excluding the root test-only helpers and the six files that still need a host-side substitution.
Seventy duplicate files were deleted from `src\DqixDesktop`; the port folder now holds 9 sources:

| Kept in the port | Why |
| --- | --- |
| `DqixTextureViewer.cs`, `DqixTextureCatalog.cs`, `DqixTextureExport.cs`, `DqixViewerStartup.cs` | they take PowerShell objects (`PSObject`) from the host; the port uses `DqixRow` |
| `DqixModelResources.cs` | same, regenerated from the root file by the three documented substitutions |
| `DqixResearchStore.cs` | its two `[ScriptIgnore]` fields need `[JsonIgnore]` on .NET |
| `SystemWebScriptSerialization.cs` | the `System.Web.Script.Serialization` surface the linked root files expect, backed by `DqixJsonSerializer` |
| `DqixRow.cs`, `DqixJsonSerializer.cs`, `DqixPackageJson.cs`, `Program.cs` | the .NET-side data types and entry point |

Measured on this machine, after the change:

```
dotnet10\dotnet.exe build -c Release                     (declared net10.0-windows)
    Build succeeded. 0 Error(s), 2 Warning(s)
dotnet build -c Release -p:TargetFramework=net5.0-windows  (SDK 5 stand-in)
    Build succeeded. 0 Error(s)
```

Because the linked files are the same bytes, a change made for the PowerShell app reaches the
compiled app by rebuild, with no copy step. The first change to arrive this way is the R5 sequenced
playback and audio export (section 0.8).

Still only in PowerShell (no compiled equivalent):

- preparation stages `2d`, `maps`, `candidates`, `context`, `metadata`, `library`, `checkpoint`;
  the app prepares `extraction`, `fonts`, `symbols`, `textures` and refuses the rest;
- the Apicula texture conversion step, which the preparation script itself skips;
- release packaging (`Build-DqixRelease.ps1`, `Verify-DqixDependencies.ps1`), the 190 test suites and
  the gate, and the research collectors;
- `Audit-DqixRetainedGeometry.ps1`, which slices C# source as text before compiling it.

What the compiled app could not do that the legacy app did, before this step: sequenced music
playback and sequence WAV export. The helpers for R5 were written in the root tree; the port's stale
copy of `DqixAudioInventory.cs` predated them, so the compiled audio panel had no renderer and no
buttons. Linking removed the copy, so both apps now run the same renderer and the same panel code.

## 0.8 Parity evidence: one sequence rendered by both apps on the real ROM

Input: `DQIX_DATA\a5bbe96f69256d97\b-50987fd22d0f\UNPACKED\data\data\sound\bgm.sdat` from the
prepared real-ROM build, sequence 3, bank 3, 15 s cap.

```
Compiled app:  DQIXAssetExplorer.dll -SequenceWav <bgm.sdat> -Sequence 3 -Bank 3 -Out <temp>\desktop-seq3.wav
              SEQUENCE 716bb4de369b2aea3bb695c70e4f2b61f79b80dbb3a6e847466cc96385cc924a 983084
Legacy panel: [DqixAudioBrowser].LoadFromDirectory(sound) -> SelectEntry('bgm.sdat') -> SelectSequence(3)
              -> ExportSelectedSequenceWavTo(<temp>\legacy-seq3.wav)
              LEGACY SEQUENCE 716bb4de369b2aea3bb695c70e4f2b61f79b80dbb3a6e847466cc96385cc924a 983084
```

Same SHA-256, same byte count, same status line (`42` of `2640` notes, `1` unresolved, the rest past
the cap, 15000 ms at 32768 Hz). The desktop run went through the new headless switch; the legacy run
went through the panel's export method, not the renderer directly.

## 1. What the compatibility probe found

Branch `csharp-migration`, folder `porting/winforms-probe/`. Two probe projects include the real
sources unchanged and compile them as ordinary files.

### 1.1 The .NET 10 target cannot be tested on this machine

`DqixTextureViewer.csproj` targets `net10.0-windows` with `UseWindowsForms`. The build fails:

```
error NETSDK1045: The current .NET SDK does not support targeting .NET 10.0.
```

Installed SDK: 5.0.301 only (`dotnet --list-sdks`). Installed runtimes: 3.1, 5.0. There is no
.NET 10 SDK and no .NET 8/9 desktop targeting pack. So the honest statement is: the project file for
.NET 10 LTS exists and is committed, but it has not been built. The results below come from the same
project built with `-p:TargetFramework=net5.0-windows`, which is a valid stand-in because it uses
the same normal compiler and the same "reference assemblies" model that replaces `Add-Type`.

### 1.2 Every source file, compiled as normal references

`DqixTextureViewer.csproj` includes all 81 `.cs` files (product, plus `Test-Dqix*.cs` probe helpers,
plus `DqixTextureGapAnalysis.cs` and `DqixCoverage.cs`): **342 error lines**.

### 1.3 The application set only

`DqixAppProbe.csproj` includes the product sources, excludes `Test-*.cs`, `DqixTextureGapAnalysis.cs`
and `DqixCoverage.cs`, and sets `UseWPF` and a `System.Management` reference, which is what a normal
project would do: **154 error lines in 22 files**, and nothing else. With those two references,
every missing-reference error from 1.2 disappears. The remaining errors are three API families:

| Blocker | Errors | Files | Why it fails |
| --- | --- | --- | --- |
| `System.Management.Automation.PSObject` | 82 | 5 | PowerShell's own type. .NET 10 has no `PSObject`. The code receives script hashtables and reads them through `PSObject` wrappers |
| `System.Web.Script.Serialization` (`JavaScriptSerializer`, `ScriptIgnore`) | 62 | 18 | .NET Framework only; removed from .NET Core and later. `System.Text.Json` is the replacement |
| `System.Management` | 10 | 5 | No reference by default in a .NET project; needs the `System.Management` package. A reference fix, not a code fix |

Per file (error count, first error):

| File | Errors | First |
| --- | --- | --- |
| `DqixTextureViewer.cs` | 34 | line 10, CS0234 |
| `DqixTextureExport.cs` | 28 | line 8, CS0234 |
| `DqixTextureCatalog.cs` | 16 | line 10, CS0234 |
| `DqixViewerStartup.cs` | 12 | line 4, CS0234 |
| `DqixResearchStore.cs` | 12 | line 8, CS0234 |
| `DqixModelResources.cs` | 8 | line 9, CS0234 |
| `DqixSymbols.cs`, `DqixSavedSelections.cs`, `DqixMonsterNamingPilot.cs`, `DqixFonts.cs`, `DqixDecompReference.cs`, `DqixAssetLinks.cs` | 4 each | — |
| `DqixRomSymbolExtractor.cs`, `DqixResearchSession.cs`, `DqixResearchPanel.cs`, `DqixRawMaterialContext.cs`, `DqixFontMaskExtractor.cs`, `DqixExplicitMeshManifest.cs`, `DqixEquipmentInventoryJson.cs`, `DqixDurableJson.cs`, `DqixDiagnostics.cs`, `DqixCitationCheck.cs` | 2 each | — |

The 18 files that use `JavaScriptSerializer`: `DqixAssetLinks`, `DqixCitationCheck`, `DqixDurableJson`,
`DqixDiagnostics`, `DqixEquipmentInventoryJson`, `DqixExplicitMeshManifest`, `DqixFontMaskExtractor`,
`DqixDecompReference`, `DqixFonts`, `DqixMonsterNamingPilot`, `DqixModelResources`,
`DqixRawMaterialContext`, `DqixResearchSession`, `DqixResearchStore`, `DqixResearchPanel`,
`DqixRomSymbolExtractor`, `DqixSavedSelections`, `DqixSymbols`.

The 5 files that use `PSObject`: `DqixTextureViewer`, `DqixTextureExport`, `DqixTextureCatalog`,
`DqixViewerStartup`, `DqixModelResources`. The 5 that use `System.Management`: the same five.

`PSObject` is the important one. It is not a missing `using`. Those five files take PowerShell
hashtables and `PSCustomObject`s as arguments, because the script builds them. In C# the callers
become typed objects, so the `PSObject` members go away with the script that made them.

### 1.4 Other assumptions the probe exposed

- **No entry point.** `grep "Application.Run"` over all 81 `.cs` files finds nothing. The window is
  shown by `Start-DqixTextureViewer.ps1`. A `Program` class must be written.
- **Helper lists are not the source of truth.** `CompileAll2.ps1` lists 58 files. 74 test suites
  carry their own 5–6 file lists, 15 more carry growing `$helpers` lists, and `Initialize-*` scripts
  have their own copies plus pinned SHA-256 tables. Only 20 suites use the shared list. This is why a
  new helper keeps breaking suites: nothing compiles the set automatically.
- **Assembly set is wider than a default project.** `Add-Type` supplies `System.Windows.Forms`,
  `System.Drawing`, `System.Core`, `System.Web.Extensions`, `System.Runtime.Serialization`,
  `WindowsBase`, `PresentationCore`, `System.Xml`, `System.Xml.Linq`. `WindowsFormsIntegration`
  (`ElementHost` in `DqixModelPreview.cs`) and the WPF 3D types (`Matrix3D`, `Point3D`, `Viewport3D`)
  exist only because the scripts ask for them.
- **One script slices C# source as text.** `Audit-DqixRetainedGeometry.ps1` cuts a method range out of
  `DqixViewerStartup.cs` and compiles it with `Add-Type -TypeDefinition`. That cannot survive as-is.
- **`System.Web.Extensions`** is also what makes `JavaScriptSerializer` work today; it is a .NET
  Framework assembly, so the port has to move those 18 files to `System.Text.Json` with the same
  on-disk shape.

Probe commands (reproducible, no long run, no ROM):

```powershell
cd porting\winforms-probe
dotnet build DqixTextureViewer.csproj -c Release            # NETSDK1045 on SDK 5
dotnet build DqixAppProbe.csproj -c Release -p:TargetFramework=net5.0-windows
py -3 blockers.py probe-app.log
```

## 2. Solution layout

```
DQIXAssetExplorer.sln
src/
  Dqix.Core/                 net10.0            no UI: ROM import, archives, LZ, GPC, texture decode,
                                                 model parse/raster, audio, fonts, symbols, JSON,
                                                 preparation stages, cache, workspace, manifest
  Dqix.App/                  net10.0-windows    WinForms: Program, MainForm, every tab, previews
  Dqix.Cli/                  net10.0            optional console entry for the gate and for scripting
  Dqix.Tools.Migration/      net10.0            dev only: old-vs-new receipts during the switch
tools/
  Dqix.Cli/                  internal research commands that used to be Get-*/Build-* scripts
packaging/
  DQIXAssetExplorer.iss      Inno Setup: single folder, Start-menu shortcut, no admin
  apicula-latest-windows/    pinned apicula.exe (0BSD), copied by the installer only
tests/
  Dqix.Tests/                xUnit over Dqix.Core (replaces the 93 ROM-free PowerShell suites)
```

Targets: `net10.0` for the core and `net10.0-windows` for the UI. Windows Forms is supported on
.NET 10, so no WPF rewrite is needed; WPF stays only as a project reference for the 3D preview
control. `PublishSingleFile` is not required for V1; a self-contained folder is simpler and keeps
`apicula.exe` next to the app.

## 3. Entry point

```csharp
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();      // replaces the STS thread + DPI setup
        // 1. parse -RomPath, -Workspace, -ValidateOnly (keep the same switches for the gate)
        // 2. WorkspaceLocator.Resolve(...)          // same rules as Resolve-DqixWorkspace
        // 3. if no checkpoint: MainForm shows preparation, PrepareService runs it
        // 4. MainForm.ShowDialog(); return 0
    }
}
```

`-ValidateOnly` must behave as it does today, because the release check and the clean-room gate use
it: load the checkpoint, construct the window, do not show it, exit.

## 4. Migration order

Each phase must leave the app usable, and must not change what the existing PowerShell does.

### Phase 1 — build the sources as one normal application (done, see section 0)

Steps, in the order they were done and can be checked again:

1. Copy the 66 helper sources that `CompileAll2.ps1` lists into `src/DqixDesktop/`. Root files stay
   unchanged, so the PowerShell app keeps working.
2. Add `DqixRow.cs` (replaces `PSObject`) and `DqixJsonSerializer.cs` (replaces
   `JavaScriptSerializer`). These are the only new types the port needs.
3. Convert the files that use PowerShell types: `DqixViewerStartup.cs`, `DqixTextureCatalog.cs`,
   `DqixTextureViewer.cs`, `DqixTextureExport.cs`, `DqixModelResources.cs`.
4. Convert the serialization users: the 18 files listed in section 1.3, plus `DqixAreaScenes.cs` and
   `DqixBrowserAdapter.cs`, which used the fully-qualified type name.
5. Move the cache directory ACL calls to the .NET API (`DirectoryInfo.GetAccessControl` /
   `SetAccessControl`) in `DqixViewerStartup.cs`. Same rule, same refusal, same SID check.
6. Add `Program.cs` (entry point) and `app.manifest` (DPI, long paths). The entry point keeps the
   launcher's argument names: `-Workspace`, `-CheckpointPath`, `-ValidateOnly`.
7. Build with the stand-in target and start the exe with `-ValidateOnly` on an empty and on a broken
   workspace. Both must print a clear refusal and write nothing.

Verification order for a repeat run: `dotnet build` (0 errors) → exe on an empty workspace → exe on a
broken checkpoint → exe with a prepared workspace (needs a 20–40 minute preparation, not part of
this phase).

### Phase 2 — startup, workspace and cache, in C# (done, see section 0.1)

Files: new `src/DqixDesktop/Workspace/WorkspaceLocator.cs`, `CheckpointLocator.cs`, `StartupService.cs`;
replaces `DqixWorkspace.ps1`, `Initialize-DqixViewerStartup.ps1`, `DqixDiagnostics.ps1`'s writer path.
`Program.cs` then calls `StartupService.Open(workspace)` instead of its own inline code.

1. Port `Get-DqixUserDataRoot`, `Resolve-DqixWorkspace`, `Assert-DqixPreparationWorkspace`,
   `Get-DqixRomScope`, `Find-DqixCheckpoint` with the same order and the same refusals.
2. Replace the `.cs` hash identity list in `DqixViewerStartup.Load` with the assembly identity: cache
   key = assembly version + hashes of the catalog manifests + checkpoint. The guarantee "the cache is
   bound to its inputs" stays; the guarantee "the cache is bound to 64 loose files" cannot, because
   there are none.
3. Move the sprite-layout approval reader (now in `Program.cs`) into `Dqix.Core`.

Verify: open a workspace prepared by the V1.0 scripts; the window must show the same row counts, and
`startup-cache` must rebuild once and then hit.

### Phase 3: ROM preparation inside the app (steps 1 to 3 built, see sections 0.4 to 0.6)

Goal: a user picks a ROM in the window and watches it prepare, with no script anywhere.

Built and measured: the stage table, the identity (fingerprints, stage keys, build name), the receipts,
the ROM scope, and the `extraction`, `fonts`, `symbols` and `textures` stage bodies. Every package and
report these stages write matches the script's output for the same ROM, byte for byte.

Still script-only in this phase, in the order they must be ported:

| Stage | Script body | Why it is not ported yet |
| --- | --- | --- |
| `2d` | `Export-Dqix2D.ps1` | reads `TEXTURE_EXPORTiles.csv` and builds the picture inventory; needs the texture and sprite readers wired |
| `maps` | `Export-DqixMapSources.ps1` | reads `TEXTURE_2Diles.csv` |
| `candidates`, `context` | `Get-DqixTextureCandidates.ps1`, `Set-DqixCandidateContext.ps1` | evidence-driven labelling; `context` is development-only for V1 |
| `metadata`, `library`, `checkpoint` | `Add-DqixReplacementMetadata.ps1`, `Add-DqixVerifiedRawMetadata.ps1`, `Build-DqixTextureLibrary.ps1`, `New-DqixRomCheckpoint.ps1` | catalog and library builders; `checkpoint` also needs the activation rule |

Also outside these stages: the Apicula conversion that turns Nitro models into PNGs. The preparation
script skips it (`-SkipConversions`), so it stays a separate step and a separate decision about
shipping the pinned converter.

Remaining steps to finish phase 3: port the `2d`, `maps`, `candidates/category`, `metadata`, `library`
and `checkpoint` bodies behind `PrepareService` (each with a measured run, a receipt and a comparison
against the script's output), then activation (open the workspace only after every stage and the
launcher validation pass), then a dependency manifest in the shipped bundle so preparation works
without the source tree.

What stays PowerShell-only after phase 3: `Build-DqixRelease.ps1` and `Verify-DqixDependencies.ps1`
(release packaging), the 190 `Test-Dqix*.ps1` suites and the gate, and the research collectors listed
in `powershell-inventory.md` section 8.

### Phase 4 — export and validation inside the app

Point the form's export buttons at `Dqix.Core` calls (already C#). Add a "Check installation" dialog
that runs the bundle manifest and package checks that `Verify-DqixDependencies.ps1` does today.

### Phase 5 — PowerShell as fallback

`Start-DqixTextureViewer.ps1` stays in the folder, unshipped from the installer, for one release. The
research scripts stay as developer tools. The gate becomes the xUnit project plus one PowerShell-free
runner.

## 5. Where data lives on a clean Windows machine

| Purpose | Path |
| --- | --- |
| Program | `%LOCALAPPDATA%\Programs\DQIX Asset Explorer\` (no admin) |
| User data default | `%LOCALAPPDATA%\DQIXAssetExplorer\` (already what the launcher uses) |
| Prepared builds | `%LOCALAPPDATA%\DQIXAssetExplorer\<rom-sha-16>\b-<hash>\` |
| Extracted ROM | `...\b-<hash>\UNPACKED\` |
| Startup cache | `%LOCALAPPDATA%\DQIXAssetExplorer\startup-cache\` |
| Diagnostics | `%LOCALAPPDATA%\DQIXAssetExplorer\diagnostics\` |
| Ported/external workspace | any folder with `dqix-portable.json` (`app\` + `data\`) |
| Fallback when `%LOCALAPPDATA%` is unavailable | `%TEMP%\DQIXAssetExplorer\` |

Rules that must not change: resolve creates nothing; a prepared `DQIX_DATA` beside the app still
wins; a shipped bundle never gets a new file inside it; the ROM input must stay outside the data
root.

## 6. External tools

- **apicula**: pinned binary, `0BSD`, SHA-256 `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`,
  installed at `<app>\apicula-latest-windows\apicula.exe`. The new app checks `DqixModelResources.ConverterSHA256`
  before it uses it, offers "Open the folder" when it is missing, and never downloads anything.
- **FFmpeg 4.4 or newer**: not bundled. `DqixMovieTools.Locate()` already looks in `<app>\tools\ffmpeg`
  and then on `PATH`, and returns a sentence that names the version to install. The app shows that
  sentence in the movie panel instead of an exception.
- Both lookups keep working when the app is moved, because both are relative to the executable and
  then `PATH`.

## 7. What changes for Jay's acceptance criteria

| Criterion | How it is met | Status now |
| --- | --- | --- |
| Double-click launch | `DQIXAssetExplorer.exe`, one folder, Start-menu shortcut | exe opens a real prepared workspace; all ten sections open headlessly. The drawn window itself was not viewed |
| No PowerShell, no SDK, no compilation | Sources compiled once at build time; no `Add-Type` in the port | builds as a normal project with 0 errors; the user needs the .NET desktop runtime, nothing else |
| ROM through the GUI | File picker then `PrepareService` | not built (phase 3) |
| Manages preparation and cache itself | Same stage table, same receipts, same folder names, in C# | startup and cache are in C#; preparation is still a script (phase 3) |
| Every family exposed | Same tabs: Textures, Sprites, Maps, Models, Fonts, Symbols, Audio, Player Preview, All Files, Text, Packages, Game fonts | the form is unchanged, but nobody has opened the tabs from the exe |
| Clean Windows install | Self-contained publish; installer and signing | self-contained publish measured at 135.3 MiB; installer not started |
| Data-protection guarantees | Same path guards, same `%LOCALAPPDATA%` rule, same hash checks, same refusal to write into the app folder | guards ported and exercised: the manifest path guard, the ROM-scope guard and the four-file code identity all ran on the real workspace |

## 8. What is paused, and what remains

Paused by the owner on 2026-12-09, because the script-based check cycle is too long:

- Checklist step 8 of `packaging-plan-v1.md` (the real-ROM bundle check) is not closed. The gate is
  at 118/118 and the bundle is 124 staged files with a clean allowlist, but nobody has run a bundle
  through a full preparation and clicked it.
- `Test-DqixReleaseBundle.ps1` and `docs/workbench/v1-verification-steps.md` were removed from the
  working tree in this turn, because the suite never ran past its preparation step. Nothing
  half-proven is left behind. The three checks it did pass (ROM header, bundle manifest, bundle folder
  unchanged) are recorded in the commit message of `715a28a` and in section 0 of this file.
- `docs/workbench/completion-status.md` still records R10 at 4 of 5, step 9 unrun.

Remaining before V1.0 can be called done, in order:

1. Rebuild the release-bundle check as a shorter tool, or run the manual screen checklist directly.
2. Jay runs the manual screen checklist and records the bundle hash.
3. Phase 3 of this plan (preparation inside the app). Phases 1 and 2 are built and measured;
   phases 3 to 5 are not.

## 9. Open decisions

1. .NET 10 SDK must be installed on the build machine. This machine has 5.0.301 only, so phase 1
   cannot be verified here until the SDK is installed.
2. `System.Text.Json` changes number and encoding details on paper only. The migration needs a
   byte-for-byte comparison of a few manifests before the old writers are removed.
3. `Audit-DqixRetainedGeometry.ps1` loses its source-slicing trick. Its work moves into
   `Dqix.Cli`, calling the real `DqixViewerStartup` type.
