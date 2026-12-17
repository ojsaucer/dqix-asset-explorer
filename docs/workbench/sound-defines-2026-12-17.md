# Sound defines (SADL): Wave 3 reader and preview panel (2026-12-17)

Agent 2, branch `work/agent2`, covering the commits up to the current tip. Read-only check of the 4 census `sound-defines` rows. No
ROM-derived asset is committed.

## Reference repository check for SADL

The six campaign reference repositories were re-cloned shallow and checked at these exact commits
on 2026-12-17. Searches covered `.sadl`, `sadl`, `bgm.sadl`, `se_btl`, `se_norm`, `sound_data`,
`WAVE_BG`, `#define` and `#pragma once`.

| Repository | Exact commit | SADL reader found |
|---|---|---|
| `ZevyaDev/dqix-decomp` (branch `decomp-matching`) | `a106274e8358f70e2f37ddad5edafc97205ac1cf` | None. No `.sadl` file, no SADL parser, no sound-define reader. |
| `DQIX/dqix-decomp` | `b7566b81000fbf7ae6c5518de7b7b1a0bb0009b7` | None. No `.sadl` file, no SADL parser, no sound-define reader. |
| `DQIX-3DS` | `d2198899ca8f5469e8d72eabc90b93c63cb3de6d` | None. No `.sadl` file, no SADL parser, no sound-define reader. |
| `DQ9Recompiled` | `51dc7350d74e75c1ff252ae351fd226a90908842` | None. No `.sadl` file, no SADL parser, no sound-define reader. |
| `Dragon-Quest-IX-Modern` | `052943b8ee519cea23e8d48d0baac214b489c8f3` | None. The only `sadl` hits are unrelated text in `runtime/pl_mpeg.h` and `runtime/stb_image.h`; no SADL reader. |
| `dqix-enhanced` | `49060dd7f1f44797264d44a157acfa60bfc13ab4` | None. The only `sadl` hit is unrelated text in `runtime/stb_image.h`; no SADL reader. |

No repository, file or function implements SADL. The format record below is therefore from our
ROM samples and the existing repository notes, not from a reference decoder.

## Format record

- `data/data/sound/bgm.sadl` (5,755 B): 258 lines, all `#define NAME<tab>VALUE`, CRLF, values
  0..156, no duplicate names.
- `data/data/sound/se_btl.sadl` (63,853 B): 2,534 lines, all `#define NAME<tab>VALUE` (some lines
  use `#define<tab>NAME<tab>VALUE`), CRLF, values 0..935, 2,435 unique names; 9 names repeat
  (99 extra rows), all with the same value per name.
- `data/data/sound/se_norm.sadl` (45,658 B): 1,665 lines, all `#define NAME<tab>VALUE`, CRLF,
  values 0..461, no duplicate names.
- `data/data/sound/sound_data.sadl` (245 B): starts `#pragma once`; it contains `#include` lines
  and no `#define`; it keeps the exact refusal `refused: no #def header.`.

The reader accepts a `#def` header, then parses `#define NAME VALUE` lines with tabs or spaces
between tokens. Blank lines, `//` comments, trailing `//` comments and other `#` directives are
skipped; malformed `#define` lines and non-directive lines are named refusals. Names and values
stay as stored; duplicate names are kept and marked. No SSAR join is proved; the existing notes
`research/unidentified/13-small-containers.md` and `docs/specs/ssar-sound-effect-binding.md`
describe `.sadl` as plain `#define` text that names waves/samples/sequences by index.

## Reader and panel

- `DqixSoundDefinesPreview.Read(byte[] storedBytes, string name)` returns `Status` (`ok` or
  `refused`), `Reason`, `Family` (`sound-defines`), `Layout`, `Note`, `SourceSHA256`,
  `StoredLength`, `DecodedLength`, `Records`, `UniqueNames`, `DuplicateNames`, `DuplicateRows`,
  `SkippedLines`, dynamic `Columns`, `ColumnWidths` and `Rows`.
- Columns: `line`, `name`, `value`, `duplicate`, `occurrences`.
- `DqixSoundDefinesPreview.Refuse(name, reason)`, `Describe()`,
  `RenderTableBitmap(width, height, maxRows)` and `ExportTableBitmap(...)` follow the existing
  preview conventions in `DqixGameplayData.cs`.
- `DqixSoundDefinesPreviewPanel` shows the rows in `SoundDefinesPreviewGrid` with summary/status
  labels and exposes `ShowSoundDefines(bytes, name)`, `ShowMember(archivePath, memberName)`,
  `ExportDisplayed(...)`, `ControlReport()`, `RequiredControls` and `MissingControls(report)`.
- `ShowMember` accepts a loose `.sadl` path directly and package members through
  `DqixArchiveTree.Read` (the same member lookup pattern as the BEFF panel).
- The refusal for `sound_data.sadl` is exactly `refused: no #def header.` in `Reason`. The panel
  status adds the `Refused <name>:` prefix, so it reads `Refused sound_data.sadl: refused: no #def header.`.

## Real-data result (4 rows)

Verified against the 4 decoded files from the Wave 3 read-only workspace dump:

| File | Size | Status | Rows | Unique names | Duplicate names | Duplicate rows |
|---|---:|---|---:|---:|---:|---:|
| `bgm.sadl` | 5,755 B | ok | 258 | 258 | 0 | 0 |
| `se_btl.sadl` | 63,853 B | ok | 2,534 | 2,435 | 9 | 99 |
| `se_norm.sadl` | 45,658 B | ok | 1,665 | 1,665 | 0 | 0 |
| `sound_data.sadl` | 245 B | refused | 0 | 0 | 0 | 0 |

- **3 parsed** / **1 refused** / **4,457 preview rows** / **4,358 unique names**.
- `sound_data.sadl` refusal: `refused: no #def header.`.
- Real headless panel probe: `bgm.sadl` rendered 258 rows, bitmap 960x540, PNG export succeeded
  (SHA-256 `90c2302cc68b4b3ca628d0a38499765f7b4186cb87eaa046f9592736a676a64e`); loose
  `ShowMember` succeeded for the three `#def` files and kept the refusal for `sound_data.sadl`.
- The test dump and exported PNG are temporary and are not in the repository.

## Checks run

- `CompileAll2.ps1`: `compile ok`.
- `tests/readers/sounddefines/Test-DqixSoundDefinesPreview.ps1` (Windows PowerShell `-STA`,
  synthetic bytes): 24 checks passed (tabs/spaces, CRLF, comments, blank lines, duplicate names,
  skipped directive, exact refusal for `#pragma`/null/empty/short bytes, malformed lines, no-row
  refusal, dynamic panel, bitmap, PNG export, loose `ShowMember`, missing-archive refusal).
- `tests/readers/nat/Test-DqixNatPreview.ps1` (`-STA`): 31 checks passed.
- `Test-DqixGameplayData.ps1` (`-STA`): 38 existing gameplay-data checks passed.
- Real-data headless probe over the 4 SADL rows: 3 parsed, 1 refused, 4,457 rows, 0 failures;
  real panel render and PNG export succeeded.
- No exe build and no GUI screen test were run.

## Handoff for Agent 1

- Route tag: **`Sound defines`**.
- Route `sound-defines` in `DqixAllFilesRoute.Route` to `Sound defines` (currently returns the
  named `No viewer for sound-defines entries yet.` no-panel result; the SADL row keeps
  `refused: no #def header.`).
- Host `DqixSoundDefinesPreviewPanel` in `DqixTextureViewer.OpenMember`:
  - package member: call `SoundDefinesPreviewPanel.ShowMember(archivePath, memberName)`;
  - loose `.sadl`: call `SoundDefinesPreviewPanel.ShowSoundDefines(File.ReadAllBytes(path), displayName)`
    or `ShowMember(path, fileName)`.
- Public methods: `DqixSoundDefinesPreview.Read`, `DqixSoundDefinesPreview.Refuse`,
  `DqixSoundDefinesPreview.Describe`, `DqixSoundDefinesPreview.RenderTableBitmap`,
  `DqixSoundDefinesPreview.ExportTableBitmap`; `DqixSoundDefinesPreviewPanel.ShowSoundDefines`,
  `ShowMember`, `ExportDisplayed`, `ControlReport`, `RequiredControls`, `MissingControls`.
- Required controls: `SoundDefinesPreviewGrid`, `SoundDefinesPreviewSummary`,
  `SoundDefinesPreviewStatus`.
- All existing no-panel wording and shared files are untouched by Agent 2.
