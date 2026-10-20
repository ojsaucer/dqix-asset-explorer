# Portable startup first slice — 2026-10-19

Implemented, not full workbench/release acceptance.

## Diagnosis and changes

- Historical silent GUI exit did not reproduce: unchanged launcher opened the
  existing validated library, exposed a responsive main window, and closed normally.
  Its earlier exit cause remains unknown; preparation is not established as a blocker.
- Startup now records per-process lifecycle JSONL under workspace `diagnostics/`:
  discovery, checkpoint reading, catalog verification, construction, map attachment,
  Shown, closing/closed, message-loop exit, and failures. Catalog verification alone
  remains distinct from form readiness. UI exceptions use the outer error boundary.
- Missing packaged helpers and runtime evidence resources previously produced an
  unhelpful missing `Hash` property error. The initializer now explicitly identifies
  the missing dependency, and sprite-layout evidence names the missing resource path.
- Startup failures show stage/cause/local log and exit nonzero. When the selected
  diagnostic root cannot be written, diagnostic-only fallback uses the Windows temp
  directory. VBS uses a run-specific temporary failure handshake, never guesses the
  newest diagnostic, and no longer automatically exports reports or uses a shared
  clipboard file. Exports remain opt-in through the existing redacted allowlist API.

## Portable-root contract

- Flat release/development folder: default managed workspace is its reserved
  `DQIX_DATA/` child. No external sibling, LocalAppData default, installer, network,
  or implicit historical-data migration is introduced.
- Optional structured layout: put the app in `<root>/app/` and create
  `<root>/dqix-portable.json` containing
  `{"schemaVersion":1,"applicationDirectory":"app"}`. Default workspace then is
  `<root>/data/`. Moving a folder named `app` alone does not claim its parent.
- Precedence: explicit `-Workspace`, `DQIX_WORKSPACE`, `DQIX_VIEWER_WORKSPACE`, default.
  Launcher and both preparation entry points share this resolver.
- Preparation rejects a workspace containing application code, arbitrary code
  children, application/tool inputs under the managed data root, ROM inputs inside
  managed data, and reparse paths. Only the exact reserved flat-layout child gains
  the former blanket overlap rule's narrow exception. Existing hash checks remain.
- Existing explicit checkpoints retain their recorded DataWorkspace and associated
  selection/cache defaults. No receipt rewrite, relocation, research/project storage
  migration, or guaranteed drive-letter independence is claimed by this slice.

## Verification

`Test-DqixPortableStartup.ps1 -CheckpointPath <existing-checkpoint> -Gui`:
39 checks passed, including hidden-process startup and a confirmed error-presentation
handshake. The GUI observer uses a process-scoped window-opening event, not a delayed
guess that a user has left an error dialog open.
It builds a source-only allowlisted scratch package, substitutes synthetic ROM-bound
evidence only inside that private fixture package, and actually runs the packaged
initializer. This is not certification of unmodified real-ROM packaged preparation.
It tests missing-dependency diagnostics and path-redacted exports. The optional GUI
cases inspect a visible native handle and a WM_NULL response within two seconds,
then close only their owned process windows. Lifecycle traces establish normal close.
Child stdout/stderr drain concurrently; waits are bounded, without relaunch polling.
Evidence is retained in uniquely named Windows temp `opencode/dqix-portable-startup-*`
directories, never included in the release allowlist. Final passing evidence run:
`dqix-portable-startup-8d3533171c104675b0c8eae42e12ea93`. Its main viewer PID 23668,
native handle 4592474, and error-dialog PID 20408, handle 8522510, were visible and
responsive. Both owned windows were closed by the test; the viewer recorded normal
closing/closed/message-loop exit and returned exit code zero.

- Existing checkpoint: actual validation returned 113340 assets, 139170 occurrences,
  1446 sprite sources, 268 map sources. The test asserts the asset count and successful
  initialization; the stdout evidence contains all returned counts.
- `Test-DqixPreparationContracts.ps1`: 20 checks passed; synthetic stages only.
- `Test-DqixReleaseSafety.ps1`: 97 checks passed, including allowlisted packaging,
  existing-output preservation, path guards, and receipt tamper rejection.
- No new ROM preparation or full clean-room run. No ongoing preparation children
  stopped, immutable run files changed, stage outputs deleted, or Force used.
- Existing modifications to `DqixAreaScenes.cs`, the main form, and other agents'
  untracked files were preserved.
- Whole-tree `git diff --check` still reports existing CRLF/trailing-whitespace
  findings in prior modifications; those unrelated changes were not normalized.

## Remaining blockers

Durable project transactions/restore recovery, complete research save/reopen and
linked review/conflict controls, trustworthy reference generation and ROM-backed
asset-to-code evidence, real relocation, optional prepared-source reconnect, measured
performance, external-drive/filesystem and manual UI acceptance remain outstanding.
Do not interpret this slice as Gates A–F or G0–G4 completion.
