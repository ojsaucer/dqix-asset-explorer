# Prepared-workspace and project-source repair/reconnect UI

Date: 2026-10-19. Status: implemented and synthetically verified; **not** a release
certification. No real ROM, preparation run, clean-room run, or manual acceptance was
performed. This closes the "minimal repair/reconnect UI" item of the relocation area by
presenting the existing services; it adds no new repair or source logic.

## Scope

Project source status/connect/clear is split by lease ownership:

- **In-process (supported):** the viewer's Research tab panel (`DqixResearchPanel`)
  reads the source status and performs connect/clear through the research session's
  **already-held** `ProjectLease` (`DqixResearchSession.Lease`) using the existing
  `DqixPortableProject.GetProjectSourceStatus` / `SetProjectRomSource` /
  `ClearProjectRomSource` / `ReconnectProjectRomSource` APIs. No second lease is ever
  acquired, and a project open in the viewer is exactly where a reconnect is needed.
- **Dialog (`Open-DqixSourceRepair.ps1`):** prepared-workspace plan/repair plus a
  **status-only** project section. While the viewer holds the project lease the dialog
  cannot take it, so with `-ProjectDirectory` it never offers cross-process project
  mutations; it shows the status and points the user at the Research tab. The
  dot-sourceable connect/clear helpers remain for lease-free CLI/standalone use.

`Open-DqixSourceRepair.ps1` is a WinForms dialog plus dot-sourceable helper functions that
call the services the tests already cover:

- prepared workspace: `Get-DqixPreparedWorkspaceStatus` / `Repair-DqixPreparedWorkspace`
  (`Repair-DqixPreparedWorkspace.ps1`), statuses `Current` / `Relocatable` /
  `Disconnected` / `Ambiguous` / `Invalid`, `-SourceDataWorkspace` reconnect;
- project source: `Get-DqixProjectSourceStatus`, `Connect-DqixProjectRomSource`,
  `Set-DqixProjectRomSource`, `Clear-DqixProjectRomSource` (`DqixPortableProject.ps1`).
  The connect/clear helpers stay published for lease-free use; as a second process they
  fail closed with a lease error while another owner holds the project (covered by a
  negative test), which is why the dialog itself does not call them.

The dialog is reachable three ways:

- the viewer's Research tab `Sources…` button (launches the dialog in a child
  `powershell -NoProfile -STA -ExecutionPolicy Bypass -File <bundle>\Open-DqixSourceRepair.ps1`
  process with the prepared data workspace and the open research project);
- a relocation prompt during viewer startup (`Start-DqixTextureViewer.ps1`);
- direct CLI: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File
  .\scripts\Open-DqixSourceRepair.ps1 -Scope <scope-or-data-workspace> [-RomSHA256 <64hex>]
  [-ProjectDirectory <dir>] [-SuppressConfirmations] [-Window]`.

Dot-sourcing the script only defines functions; the main guard keeps it from opening the
form. `-Window` forces the form even when dot-sourced (explicit launcher hook).

## Function contracts

All functions plan first and never write without an explicit confirmation.

### `Get-DqixSourceRepairPlan -Scope -RomSHA256 -SourceDataWorkspace -ProjectDirectory`

Read-only. `-Scope` accepts a prepared ROM scope directory (contains
`prepared-workspace.json`), a prepared data workspace below such a scope (the viewer
passes `library.ModelOptions.Workspace`), or a prepared workspace root whose single scope
the service discovers. Returns `Scope`, `Workspace`, `RomSHA256`, `Prepared` (service
status), `Project` (project source status when `-ProjectDirectory` is supplied),
`ProjectError`, `Repairable` (`Prepared.Status -eq 'Relocatable'`), `Error` and a
human-readable `Summary`. No writes; an uppercase ROM hash, a missing directory or an
empty scope is reported as a plan error before any service call.

### `Invoke-DqixSourceRepairApply -Scope -RomSHA256 -SourceDataWorkspace -ProjectDirectory -Confirm`

Plans, then calls `-Confirm` with a human-readable summary of the plan and what the apply
would rewrite. Applies only when the answer is truthy **and** the service still reports
`Relocatable` (a `Disconnected` plan may be re-planned with an explicit located
`-SourceDataWorkspace`, and only that re-plan can make it applicable). Returns the service
result including `Applied`, `Writes`, `Backups` and `Error`. A declined answer sets
`Error` to `Repair declined; no files were written.` and changes no byte.

### `Request-DqixStartupRepair -Scope -RomSHA256 -SourceDataWorkspace -Confirm`

Startup helper. Plans; only for `Relocatable` does it call
`Invoke-DqixSourceRepairApply`. Returns `{ Applied; Status; Summary; Error; Result; Plan }`
so the caller can retry checkpoint discovery exactly once when `Applied` is true. `Current`,
`Ambiguous`, `Invalid`, `Disconnected` and a declined answer never write.

### `Connect-DqixSourceRepairSource -ProjectDirectory -ExplicitPath -Confirm`

Lease-free use only (CLI/standalone). Verifies the explicit file against the stored
project identity through the existing reconnect service. An external (outside-project)
file is accepted **for that session only** and persists nothing (visible
`... not persisted: <path>` note). An inside-project file is persisted through the
existing lease and transactional save (`Set-DqixProjectRomSource`) with the same verified
full SHA256. On a rejected file the outcome is fail-closed with the service reason.
When another owner holds the project lease (the viewer keeps an open project locked), the
persistence step fails closed with a lease error and writes nothing; the dialog therefore
never calls this function while `-ProjectDirectory` is supplied.

### `Clear-DqixSourceRepairSource -ProjectDirectory -Confirm`

Lease-free use only (CLI/standalone). Clears only `romSource` through the existing lease
and transactional save. The source file, research files, identity and all other fields are
retained. With another owner holding the lease it fails closed with a lease error and
writes nothing; the dialog therefore never calls this function while `-ProjectDirectory`
is supplied.

### `Open-DqixSourceRepairForm -Scope -RomSHA256 -ProjectDirectory -SuppressConfirmations`

The visual dialog. On open it shows plan/status text only.

| Control (AutomationId / `Name`) | Purpose | Enabled |
| --- | --- | --- |
| `SourceRepairReady` | plan/status text (label; its visible text is the UIA name) | always |
| `RepairNow` | `Invoke-DqixSourceRepairApply` with the confirmation | only for `Relocatable` |
| `LocateData` | folder picker for a `Disconnected` plan (`-SourceDataWorkspace`) | only for `Disconnected` |
| `ProjectSourceStatus` | project source status text, plus the Research tab note when `-ProjectDirectory` is supplied | always |
| `Close` | closes the dialog (no other window is left behind) | always |

The project section is **status-only**: when `-ProjectDirectory` is supplied it shows the
live reason, stored kind and stored relative path and a clear note that project source
changes happen in the viewer's Research tab while the project is open. It exposes no
cross-process connect/clear control (`ConnectSource` / `ClearSource` do not exist). The
`Connect-DqixSourceRepairSource` / `Clear-DqixSourceRepairSource` functions remain for
lease-free CLI/standalone use.

`-SuppressConfirmations` is a documented test/automation hook: it only answers the
confirmation (`Yes`). It does not change any service behavior, and without it every
mutation shows a MessageBox confirmation first.

## Confirmation and no-auto-apply rules

1. Planning never writes; `-Confirm` is called **before** any apply.
2. Apply writes only from the service's `Relocatable` status. `Current` is an idempotent
   no-op; `Disconnected`, `Ambiguous` and `Invalid` are refused with `Error` set.
3. Startup repair is non-interactive-safe: under `-ValidateOnly` or
   `DQIX_SOURCE_REPAIR_PROMPT=suppress` no MessageBox appears and the confirmation
   declines, so a scripted run can never block or auto-repair. Nothing is ever
   auto-applied.
4. External project sources are session-only by design; neither the panel nor the helpers
   ever persist an external absolute path. Only an in-project file may be persisted, with
   its verified full hash, through the lease owner (Research tab panel) or a lease-free
   helper call.
5. Every mutation goes through the existing service write path (retained backups first,
   transactional save, byte-exact rollback on failure).

## Viewer integration

- `DqixResearchPanel` gained one `Sources…` button and a `SourceRepairRequested` event
  plus `ShowSourceRepairMessage` for local reporting. With no host subscribed the button
  only reports locally (`... not hosted here ...`); it never repairs or writes.
- The same panel hosts the **in-process project-source area**: a `ProjectSourceStatus`
  label plus `ConnectProjectSource` / `ClearProjectSource` controls, refreshed whenever
  the session binds, saves, closes or switches (and after each connect/clear). Status
  comes from `session.GetProjectSourceStatus()`, which returns the stored status when
  connected and otherwise re-verifies any retained external session source; it shows
  the reason, stored kind and stored relative path, or
  `connected (external, session-only) <absolute path>` for that external source. A
  session without a stored source, a read-only session or a recovery-pending session
  disables both controls.
  - `DqixResearchSession.Lease` exposes the already-held `DqixPortableProject.ProjectLease`
    read-only (null after `Dispose`); the panel never acquires a second lease and never
    launches a child process to mutate project sources.
  - `ConnectProjectSource(string path)` (public; the control uses it after an
    `OpenFileDialog`): an **inside-project** absolute file is verified and persisted
    through `SetProjectRomSource(session.Lease, kind, projectRelativePath, fullHash,
    sizeBytes)` with the stored kind (or `external-link` when none), and the full hash and
    length are re-verified before any write; an **outside-project** file is verified with
    `ReconnectProjectRomSource(session.Lease, path)` and accepted for the session only
    (`... not persisted: <path>`), never persisted. On acceptance it is retained in
    memory via `session.SetSessionSource(result)` and shown as
    `connected (external, session-only) <absolute path>`; every status read re-verifies
    the file, and an expired/failed re-verification clears the session source and
    reports the stored reason plus the failure note. The session source is cleared on
    session close/reload, on successful in-project persistence, and on an accepted
    source clear. Wrong hash/size, missing or unsafe paths leave `project.json` bytes
    unchanged and show the local error in the panel status; nothing throws out of the
    panel. A wrong-hash attempt never disturbs an already accepted session source.
  - `ClearProjectSource()` asks `ConfirmProjectSourceClear` (an in-panel OK/Cancel
    warning prompt by default, consistent with `ConfirmRecovery`) and then calls
    `ClearProjectRomSource(session.Lease)`: only `romSource` is removed; the source file,
    research files and all other fields are retained. A successful clear also drops any
    in-memory external session source. When the project has no stored source but a
    session source somehow exists, it clears only that in-memory source, reports
    `no-source` and writes nothing.
- `DqixTextureViewer` handles the event in `OpenSourceRepairDialog`: it launches the
  dialog as a separate STA process with the current prepared data workspace
  (`library.ModelOptions.Workspace`) and the current research session `ProjectDirectory`
  when one is open. That child's project section is status-only (it cannot share the
  viewer's lease). Missing script/workspace raises a visible local error through the
  existing `Guard`/status path instead of crashing.
- `DqixResearchWindow` (standalone host) subscribes and reports the request locally; it
  does not crash when the event is unhandled.
- `Start-DqixTextureViewer.ps1` wraps checkpoint discovery: when (and only when) the
  error is the relocation-required message it calls `Request-DqixStartupRepair` with a
  MessageBox confirmation and retries discovery **once** after an applied repair.
  Declining or an ineligible plan rethrows the original error, so the existing failure
  presentation is unchanged.

## Tests and evidence

`Test-DqixSourceRepairUi.ps1` (synthetic only, temp dirs, no ROM/game data; part of
`Test-DqixWorkbenchAcceptance.ps1`). It authors the relocation fixture style (v1 pointer,
synthetic checkpoint/manifests, 1 KB synthetic source and ROM files) and covers:

- dot-sourcing defines the helper functions without opening the form and without loading
  the project wrappers early (the lazy publish is exercised);
- plan is read-only; scope/data-workspace/workspace-root inputs resolve; empty scope and
  uppercase ROM hash are refused before any service call;
- `-Confirm {$false}` performs no write and leaves files byte-identical, and the
  confirmation receives the human-readable summary; `-Confirm {$true}` applies, creates
  two retained backups and reports `Current`; a second apply is an idempotent no-op;
- `Request-DqixStartupRepair` is a no-op on `Current` without asking, declines and
  accepts correctly, and never writes for `Disconnected`;
- `Disconnected` without a located source refuses; a located under-scope data workspace
  re-plans `Relocatable` and applies;
- project section: declined connect/clear write nothing; an external connect is
  session-only and persists nothing (no absolute path in `project.json`, visible
  `not persisted` note); an in-project file is verified and persisted; clear removes only
  `romSource` and keeps research bytes and the source file;
- cross-process lease conflict: with a second owner holding the project lease (the
  viewer's normal state while a project is open) the helper connect/clear path fails
  closed with a lease error and writes nothing — no manifest/research byte changes —
  and keeps the verified source identity after the lease is released;
- dialog project section: launched with `-ProjectDirectory`, it shows the live
  `connected` status (reason, kind, relative path) and the Research tab note, and exposes
  no `ConnectSource` / `ClearSource` controls;
- UI: the dialog runs in a child STA process against the synthetic fixture and is driven
  through UIAutomation on that child's own window (exact AutomationIds, bounded waits, no
  enumeration of other windows): the plan text is visible, `RepairNow` is enabled for
  `Relocatable` and disabled for `Current`, invoking repair updates the status to
  `Current`, `Close` exits the child and leaves no window behind;
- panel/window wiring: one `Sources…` control, the event is raised, and an unhandled
  request never crashes the standalone host;
- startup integration in a fresh process: a relocation failure with the prompt suppressed
  exits non-interactively, writes nothing, keeps the relocation failure message, and the
  diagnostic log stays inside the resolved workspace (proving the dot-sourced dialog did
  not clobber the viewer's `$Workspace`).

`Test-DqixViewerResearchSelection.ps1` (actual main form, same process, synthetic
textures): with the session lease held by the same process, the panel persists an
in-project source as a project-relative `romSource` with the verified full hash; an
external identical file is accepted session-only and persists nothing, sets
`HasSessionSource`/`SessionSourcePath`, and is displayed as
`connected (external, session-only) <path>`; the session status re-verifies it against
the stored identity on every read; a wrong-hash attempt leaves the session source and
display intact; deleting the external file makes the next status read clear the session
source and return the stored `missing` reason with the expiry note and no writes;
recreating and accepting it again works, and persisting the verified in-project source
clears the session source and the status returns to the relative path; a wrong-hash
in-project file is refused with `project.json` bytes unchanged; a declined clear writes
nothing and an accepted clear removes only `romSource` while keeping research bytes and
the source file; the status label reports `connected` / `no-source` and disables both
controls without a stored source; the panel stays usable after session close/reopen.

Result: **PASS: 91 checks** for `Test-DqixSourceRepairUi.ps1` and **PASS: 53 checks**
for `Test-DqixViewerResearchSelection.ps1` (2026-10-20, working tree, no ROM).

Supporting reruns after this change (synthetic/temp only, same working tree):
`Test-DqixWorkspaceRelocation.ps1` PASS 87 checks; `Test-DqixProjectReconnect.ps1` PASS 87
checks; `Test-DqixSchemaMigration.ps1` PASS 99 checks; `Test-DqixReleaseSafety.ps1` PASS
105 checks; `Verify-DqixDependencies.ps1 -Workspace <repo> -SourceOnly` verified 89
required files; `CompileAll2.ps1` compiles the changed C# helpers;
`Test-DqixWorkbenchAcceptance.ps1` 25/25 scripts PASS. `Verify-DqixDependencies.ps1` needs
an explicit `-Workspace` under PowerShell 5.1 (the pre-existing
`[CmdletBinding()]`/`$PSScriptRoot` parameter-default quirk noted in
`external-source-reconnect.md`, unrelated to this change). No preparation was run.

## Limits / deferred

- External project reconnect is retained in memory only for the open session,
  re-verified per status read, displayed as `connected (external, session-only)`, and
  cleared on close/reload/in-project persistence/clear. There is no persistent
  external-source contract and neither the panel nor the helpers persist an external
  file; persistent external reconnect remains deferred.
- The project source file picker has no memory: the last chosen path is not stored or
  pre-filled in a later panel or dialog session.
- No schema migration UI. Project/research schemas and their migration stay API/test-only;
  neither the panel nor the dialog changes a schema version.
- Project source mutations are supported **in-process** through the Research tab panel
  while the project is open. The dialog/helper path cannot share that lease: called
  concurrently by another process it fails closed with a lease error and writes nothing
  (shown as a local error; covered by the cross-process negative test). Prepared-workspace
  repair is unaffected by project leases.
- A project with no stored `romSource` shows `no-source` in the panel and keeps
  connect/clear disabled: there is no stored full-hash identity to verify a file against,
  so a first source still has to be established by lease-free tooling/CLI.
- The startup repair prompt is only tested for its suppressed/declined path in a fresh
  process; the accepted startup path is covered at the `Request-DqixStartupRepair` helper
  level, not by a manual click-through.
- Manual acceptance, real-ROM, external-drive/exFAT and power-loss testing were not
  performed and are not claimed.
