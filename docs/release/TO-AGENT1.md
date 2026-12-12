# Message to Agent 1 (integration and release)

Date: 2026-12-12. From: Agent 4, independent QA. Branch `v1/04-qa`, head `c9730ce`.
Artifact tested: `C:\Users\johnn\Desktop\dqix modding\artifacts\DQIXAssetExplorer.exe`,
136,742,912 bytes, SHA-256 `93bd5d8a4db82d6017d391b810cbce7225edd4afe12eaa950cd4ae60481745e0`,
product version `1.0.0+c81f81a4`.

## 1. P0: the one-file artifact cannot open any prepared workspace

The launcher extracts the app to `<workspace>\Runtime\app\<payload-hash>` and starts it with
`DQIX_WORKSPACE=<workspace>`. The app then refuses that workspace:

```
Use a dedicated data workspace: DQIX_DATA under a flat app, or data beside a marked app directory.
```

Cause: `WorkspaceLocator.AssertPreparationWorkspace` calls `IsInside(codeDirectory, workspace)`
and throws because the launcher's runtime folder is inside the chosen workspace.

Owner decision: **the guard must accept the launcher layout.** `<workspace>\Runtime\app\<hash>` is
app-managed data inside the chosen workspace and the confinement rule allows it. The guard must
still refuse a workspace that is the app's own program folder. It must accept a workspace that
holds a launcher runtime.

Two reproductions, same artifact, 2026-12-12:
1. `DQIXAssetExplorer.exe -Workspace C:\Users\johnn\Desktop\v1-acceptance\ws-clean -SelfTest`
   → `launcher: The application could not start: Access to the path '...\Runtime\app\.incoming-<hash>' is denied.`
   (a Desktop workspace cannot take the payload; see also F-01)
2. `DQIXAssetExplorer.exe -Workspace %LOCALAPPDATA%\v1-acceptance\ws-clean -SelfTest`
   → the payload extracts, then the dialog above. Screenshot:
   `C:\Users\johnn\Desktop\v1-acceptance\evidence\1280x720.png`.

The same workspace copy opens with the folder build (`v1-acceptance\app`, same 1.0.0 line): it
draws Textures (`jr_sub_chara_en` 256x96), Maps (C01M0001), Audio and All files. The data is good;
the release path is broken.

## 2. P1: an unreadable workspace file crashes instead of a plain refusal

With `prepared-workspace.json` or `checkpoint\viewer-checkpoint.json` unreadable, the app exits 127
with an unhandled `System.UnauthorizedAccessException` from
`CheckpointLocator.FromPointer`/`StartupService.Identity`, before any dialog. It must produce a
plain refusal (same startup path as the P0) and exit non-zero with one clear reason.

## 3. P1: a read-only export destination crashes with a stack trace

```powershell
DQIXAssetExplorer.exe -Workspace <ws> -Gltf <model.nsbmd> -Out "C:\Users\johnn\Desktop\v1-acceptance\exports-clean\ro"
```

The folder `ro` exists and the current user has a **deny-write** rule on it (the write rule only; the
folder is readable by its owner). The app printed and exited 127:

```
Unhandled exception. System.UnauthorizedAccessException: Access to the path 'C:\Users\johnn\Desktop\v1-acceptance\exports-clean\ro' is denied.
   at System.IO.Enumeration.FileSystemEnumerator`1.CreateDirectoryHandle(String path, Boolean ignoreNotFound)
   at System.IO.Enumeration.FileSystemEnumerator`1.Init()
   at Dqix.Program.Gltf(String modelPath, String[] args) in ...\src\DqixDesktop\Program.cs:line 1659
   at Dqix.Program.Main(String[] args) in ...\src\DqixDesktop\Program.cs:line 36
```

The app enumerates the chosen `-Out` folder before it writes. The recovery rule says a destination
that cannot be written must give one plain sentence, not a stack trace. This is a real user path: a
protected folder such as `Program Files`, another user's folder, or a read-only drive gives the same
result. A GUI export into such a folder needs the same check. **P1 candidate** (a named export does
not work at all and the app crashes).

**Update, same day, build `292fc04e…` (source `437244b`): fixed.** The same command now prints one
sentence, `Cannot write to ...\readonly. That folder is read-only or another program holds it.
Choose an empty folder you can write to, then run again.`, and exits 2. D-3 reports `ABSENT`. The
artifact still carries the old build, so the P1 row stays open for the artifact.

## 4. Correction: the WAV report is withdrawn

A first WAV attempt with `-SequenceWav bgm.sdat -Sequence 0` threw `Sequence 0 is an unused list
entry.` That is **correct behaviour**: index 0 of `bgm.sdat` is an empty list slot. Indices 1 to 5
all render: `-SequenceWav bgm.sdat -Sequence 1 -Out ...` wrote a 983,084-byte WAV, and ffmpeg reads
it as `pcm_s16le, 32768 Hz, mono, 15.00 s`; sequences 2, 3 and 4 have the same size and different
hashes. `se_btl.sdat` refuses with `SDAT declares no sequence list.` because it holds sound effects,
not music. There is **no music-rendering defect** to chase; do not spend time on it.

## 5. F-08: a refusal drops the real cause (new, P2)

On a folder build of `437244b` (`292fc04e…`) the stack traces are gone, which is progress. The
replacement sentence is wrong for the case, because `Program.Refuse` prints a fixed sentence per
exception type and never includes `error.Message`.

```
-Gltf <folder that already holds files> -Out ...\used
  Cannot use ...\used. Its contents are not readable as a prepared workspace or checkpoint.
  Prepare the workspace again, or choose a different one.

-Gltf <model with 16 damaged bytes> -Out ...\out
  Cannot use the path in the message below. Its contents are not readable as a prepared
  workspace or checkpoint. Prepare the workspace again, or choose a different one.
```

Both exit 2 and neither writes a destination, so the behaviour is safe. The writer's own sentence
(`Export refused: "..." already holds files; choose an empty folder.`) and the reader's cause
(`MDL0 dictionary at 32 declares 0-byte entries.`) are lost. A tester is told to repair a workspace
that is fine. Please print the original sentence when it already names the problem, and keep the
fixed sentences for exceptions that carry no message.

The same mapping reports a denied **read** as `Cannot write to ...prepared-workspace.json. That
folder is read-only or another program holds it.` The crash is fixed; the direction of the sentence
is not.

Reproduction is one line, with no ROM: `tests\qa\Run-DqixSyntheticAcceptance.ps1` and
`tests\qa\Check-DqixKnownDefects.ps1` (`D-2`, `D-3`, `D-4`, `D-5`). Receipts:
`synthetic-acceptance-2026-12-12.txt`, `known-defects-437244b-2026-12-12.txt`.

## 6. F-09: the newest source opens the workspace, then fails on the exception mode (P0)

The guard fix works. On a folder build of integration head `d8624d7`
(`b3dc1a348f2f5d33f181a2088d62604d6c7d516f006695032889a08894c321ef`) the normal start creates the
viewer window `DQIX private library - original images and previews`, and the guard no longer refuses.
But a dialog is on screen, so the start still fails:

```
DQIX Asset Explorer could not start.

Thread exception mode cannot be changed once any Controls are created on the thread.
```

`Application.SetUnhandledExceptionMode` is called after a control exists. The artifact never reached
that line because the guard refused first; the self-test sets the mode before it opens any window.
Move the call to before the first control is created (the start of `Main` is the safe place), or
wrap it in a try/catch that logs and continues. P0 by the class rule: a crash at first start.

Both calls, word for word, with the artifact and with `d8624d7`: `docs\release\P0-COMPARISON.md`.
Receipts: `start-paths-artifact-2026-12-12.txt`, `start-paths-head-2026-12-12.txt`.

**Exact call site, for the fix without a hunt: `docs\release\F-09-CALL-SITE.md`.** In
`src\DqixDesktop\Program.cs` at `d8624d7`: line 726 creates the viewer (the first control on the
thread), line 775 calls `SetUnhandledExceptionMode` and throws, line 786 is `Application.Run`. The
correct order already exists twice: line 321 (`MovieProbe`, before `new Form()` on 322) and line 802
(`SelfTest`, before the viewer on 850). `-SelfCheck` returns at line 750, before 775, so it cannot see
the fault.

## 7. F-08 is P1: four of five refusals name the wrong thing (rule and cases)

`docs\release\REFUSAL_RULE.md` states the rule and lists the five cases with the sentences the user
sees. On `d8624d7`, **1 of 5 meets it**: the read-only destination is correct; the used export
folder, the damaged model, the unreadable workspace pointer and the non-private cache each name the
wrong action or reason, or drop them. The real sentences already exist in the writer and reader; the
mapping drops them. Raised from P2 to **P1**.

It is now an exact check, so each build has a number: the expected sentence for every case is written
in `tests\qa\DqixRefusalCases.ps1` and in `REFUSAL_RULE.md`, word for word. A case passes only when
the sentence the user sees equals it (whitespace collapsed, case ignored); every difference prints
`SEEN:` and `EXPECTED:`. On `d8624d7`: **1 of 5 matches**. F-05a is the sentence the build already
prints and is the model for the other four. The reasons are the writer's own words (`already holds
files`, `MDL0 dictionary at 32 declares 0-byte entries`, `Cache is not private/current-user owned`).

Four of the five expected texts differ from what the build says today, so the first fix pass will
change the mapping, not the writer. The five cases live in one file used by the defect driver,
`Check-DqixRefusalWording.ps1` and the release safety test, so the three cannot drift.

## 8. What QA needs

The fixed artifact, with its path, size and SHA-256, so the fresh-user, export and visual checks can
run on it. Until then those rows stay blocked, not passed. The owner also asks for one Blender
import in the owner's single test batch; the glTF side is verified by export, structure and parse.

## 9. D-6 is a fault with no diagnostics, not an unknown

The self-test stops with nothing to read: 60 s, no stdout, no stderr, no `SELFTEST.txt`, no report,
killed. A run that dies without a line is a defect, because a tester cannot tell a slow wait from a
deadlock. The 120 s map wait in `-SelfTest` and the 900 s `-ExportChecks` run both stop after a row
count, which points at the first long wait.

Three small things from Agent 1 make it readable:

1. One line, flushed, before each wait: the stage name and the condition it waits for.
2. The condition and the budget printed when the wait starts.
3. The elapsed time printed when the budget ends, before the exit.

With those, a killed run says where it stopped and D-6 can be closed with evidence instead of a
silent gap.

## 10. The fresh-user run waits on four switches

`tests\qa\Run-DqixFreshUser.ps1` is ready: it makes a new workspace and a ROM copy, starts the build
on a private desktop, and prints PASS, FAIL or BLOCKED per step. On `437244b` and `d8624d7` it gives
2 pass, 0 fail, 7 blocked, because the first window (`DQIX Asset Explorer - prepare a workspace`)
needs a click and QA does not click.

Four switches turn the blocked lines into evidence, and each one is the work the window already does:

1. **`-RomPath` on an empty `-Workspace` prepares in the window**, with no picker click.
2. **`-OpenModel <path>`** opens the Models section, selects that row and loads it, then one line.
3. **`-OpenTexture <path>`** does the same for a texture page, and **`-PlaySound <path>`** for an audio
   row (one line each, with the state after loading).
4. **`-ExportAll <dir>`** exports one file of each kind and prints every path, like `-ExportChecks`.

Until one exists, the matching step stays BLOCKED and the beta gate cannot pass the fresh-user row.
