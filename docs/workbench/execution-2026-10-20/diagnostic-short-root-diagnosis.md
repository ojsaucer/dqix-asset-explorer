# Short-root source-repair startup diagnosis

Read-only diagnosis, 2026-10-21. No source/test edits, fixture edits, game-data access, preparation, or actions on existing processes. Only this report was written. Original logs were preserved.

## Finding

**Line 477 is an invalid containment oracle: it searches formatted Windows PowerShell stderr for one contiguous absolute workspace string. Windows PowerShell wraps that string across physical lines.** A disk-free child-process reproduction with the failed run's exact workspace spelling produces `ExitCode=1`, raw-stderr regex match `False`, and unformatted-summary regex match `True`, despite a correctly contained `Local log` path.

The expected startup rejection is the v1-pointer relocation guard, not an OS/path-length failure:

> Prepared workspace uses a legacy absolute data path outside this ROM scope; relocation is required. Run Repair-DqixPreparedWorkspace.ps1 -Workspace '…\startup moved with spaces' (plan first, then -Apply).

`New-RepairFixture` writes a v1 pointer with absolute original paths (test lines 68–72); `Move-RepairFixture` moves its root without rebinding those paths (75–82). `Read-DqixPreparedWorkspace` compares the old absolute data path against the new ROM scope and throws at `DqixWorkspace.ps1:173`, before checkpoint use. The old path need not exist for this containment rejection.

## Evidence and limitations

- Original log: `C:\Users\johnn\AppData\Local\Temp\opencode\c5a20f0\Test-DqixSourceRepairUi.ps1.log` (UTF-16; read with `Get-Content -Encoding Unicode`). It records passes for exit code 1 (474), relocation presentation (475), and unchanged scope snapshot (476), then fails only 477.
- Original fixture run was `…\c5a20f0\opencode\dqix-source-repair-ui-c43eb94db45c`. That directory is no longer retained. The test's unconditional `finally` removes it at 482–487, including startup lifecycle/diagnostic JSON. The child helper returns stderr only in memory (84–101); the test does not print/save that stderr when 477 fails. Consequently the original startup stderr and actual diagnostic filename/location cannot be independently recovered from this log. Do not present the reproduction as recovered original stderr.
- The retained JSON `…\c5a20f0\opencode\viewer-diagnostics\diagnostics\diagnostic-5a3e3152-2487-4bcd-b66e-b401861926eb.json` belongs to the separate portable-map `crash7-moved` RecoveryRequired test, not this failure. It must not be used as evidence of a fallback/misplaced source-repair diagnostic.
- Disk-free reproduction used a fresh Windows PowerShell STA child with redirected stdout/stderr and `Write-Error -Message $summary -ErrorAction Continue`, matching the launcher's presentation mechanism. No fixture or script files were created. Relevant actual text output:

```text
RAW_MATCH=False
SUMMARY_MATCH=True
…
'C:\Users\johnn\AppData\Local\Temp\opencode\c5a20f0\opencode\dqix-source-repair-ui-c43eb94db45c\startup moved with
spaces' (plan first, then -Apply).
Local log: C:\Users\johnn\AppData\Local\Temp\opencode\c5a20f0\opencode\dqix-source-repair-ui-c43eb94db45c\startup
moved with spaces\diagnostics\diagnostic-00000000-0000-0000-0000-000000000000.json
```

The GUID above is a synthetic placeholder, not an original diagnostic ID. Earlier EncodedCommand probes emitted CLIXML; the final probe used `-Command` and confirmed ordinary text wrapping, so CLIXML is not needed to explain the failure.

## Launcher/guard assessment

`Start-DqixTextureViewer.ps1:98–100` resolves and assigns the selected workspace, then checks pending repairs. Startup repair uses the distinct `$discoveryRepairScope` (134–148), not `$Workspace`. A suppressed/ValidateOnly confirmation declines; the original discovery failure is rethrown (150–152). The trap selects `$Workspace` for ordinary relocation errors (39), writes a diagnostic beneath its `diagnostics` directory (40–49), and only then formats the summary with `Write-Error` (51–55). RecoveryRequired intentionally uses external diagnostics instead; ordinary diagnostic creation/write failures also have an explicit temp fallback.

There is no evidence in the original transcript of an earlier OS/path failure or workspace clobber. Formatting alone is demonstrably sufficient to cause this exact assertion failure. Because original per-child evidence was deleted, actual disk containment for that particular execution remains unverified—not disproved.

## Minimal proposed correction (not applied)

Use the existing `-FailureSummaryPath` launcher parameter for this child, with a unique summary file outside the prepared ROM scope. Read its UTF-16 raw content, extract the final `Local log:` line, and assert:

1. The reported diagnostic is an existing file, not `Diagnostic writing failed:` or a temp fallback.
2. Its normalized parent directory equals exactly `<resolved startupMoved.Root>\diagnostics` (case-insensitive Windows path equality), and its filename is the expected `diagnostic-<GUID>.json` shape.
3. Its JSON reports the expected relocation failure/stage; keep exit-code, stderr relocation, and unchanged-ROM-scope snapshot checks.

This changes only the test's observation channel and strengthens actual containment proof. Do not simply remove 477, match a basename, accept any workspace substring, or normalize all whitespace: legitimate spaces are part of the selected path, and a suggested repair command can mention the workspace even when the diagnostic was written elsewhere. No launcher or containment-guard change is justified by this failure.
