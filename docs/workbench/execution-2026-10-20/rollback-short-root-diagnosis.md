# Short-root rollback diagnosis

## Finding

Confirmed source defect: rollback's temporary filename crosses the Windows PowerShell/.NET path-length boundary even though the ordinary replacement temporary filename fits. This is not evidence of a scanner transient. No production or test files were edited; only isolated authored-metadata probes were run, without ROM preparation or interruption suites.

## Original run and evidence limits

- Log: `C:\Users\johnn\AppData\Local\Temp\opencode\c5a20f0\Test-DqixWorkspaceRelocation.ps1.log` (read with `Get-Content`; encoded log is rejected as binary by the file reader).
- Failure is `Test-DqixWorkspaceRelocation.ps1:397`: `Failed apply did not restore the checkpoint bytes.` Assertions at 395–396 had already established a failed apply with an error and unchanged pointer bytes.
- Retained run root: `C:\Users\johnn\AppData\Local\Temp\opencode\c5a20f0\opencode\dqix-workspace-relocation-fe2782202ea843e49e6594d4e3b8ea7a`.
- Recursive inspection found **no retained failed-apply fixture, repair journal, or repair backups**. The only file remaining under that relocation run was the unrelated `project root B with spaces\projects\8fa5ee98691e4df4bdcc07ea4fa2b56e\research\research.json.dqix-journal.json.resolved-019cd33274bb4fd1a9a2e290767115a2` (222 bytes). The test finally block at 459–463 normalizes attributes and attempts recursive removal. Thus the original `$failed.Error` and exact original hashes cannot be recovered from these files; the assertion log does not print them.

## Deterministic isolated reproduction

Loaded current repair source and extracted only `Write-Utf8` and `New-TestFixture` via the test's PowerShell AST (no execution of the test body). Created one moved synthetic fixture and marked its pointer read-only, matching lines 381–397.

1. Short control root `C:\Users\johnn\AppData\Local\Temp\opencode\rb-db2612`: expected pointer replacement denial; checkpoint restored byte-exactly; two original backups retained; journal removed. Checkpoint before/after SHA256: `F405B74D0702E71F0FA7CA3F5FA8ED6AC9CC64180614F18136600DCAA6F8D9F5`.
2. Length-matched root `C:\Users\johnn\AppData\Local\Temp\opencode\rb-4faacc\xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx`, moved fixture `negative failed apply moved\aaaaaaaaaaaaaaaa`: reproduces the reported assertion condition deterministically.

The original run's inferred checkpoint path and the length-matched probe's actual checkpoint path both have these lengths:

| Path | Characters |
| --- | ---: |
| Checkpoint target | 216 |
| Ordinary atomic-write temporary (`target.<32 hex>.tmp`) | 253 |
| Restore temporary (`target.<32 hex>.restore.tmp`) | 261 |
| Checkpoint original backup | 233 |

Exact probe errors:

```text
Exception calling "Replace" with "3" argument(s): "Access to the path is denied."
Rollback: restored <scope>\prepared-workspace.json;
rollback refused; journal and backups retained:
Exception calling "Copy" with "3" argument(s): "Could not find a part of the path
'<scope>\b-relocation-build\checkpoint\viewer-checkpoint.json.e54b409d77b24338a9848a970590799b.restore.tmp'."
```

The pointer denial is intentional. The second exception is the defect. Returned status was `RecoveryRequired`. Note that “restored pointer” is misleading wording here: the reverse rollback loop found the pointer already at its original hash and skipped restoration, then appended that message anyway.

### Probe journal/backup state before recovery

Journal `repair.recovery.json` existed with two entries; all retained-byte/transform validation passed through `Get-DqixRecoveryEntries`. Backup directory: `.dqix-repair-backups\e3418d73e893`.

| Entry | Original retained backup | Original SHA256 | Replacement SHA256 |
| --- | --- | --- | --- |
| Checkpoint | `viewer-checkpoint.json.bak-850185f5` | `73B0C95BE68CFEFA92B2F13F1D7DC5C19B7B6B20669E0D84BA9EC56ED7C849B0` | `42423EDDEB0F09E53809BD2EE237ADEA01F0D01927AD853DD6320D2605739CA8` |
| Pointer | `prepared-workspace.json.bak-9a5a175a` | `64FE65B9D335ADCB0317A323BB602ECB72F6E9F0383D7E419C3AAC89D42FBBA6` | `756ADAED25787C2E93A5D8DF298D5A203B9E37A073107B5887B8038082D1349B` |

Checkpoint target remained at replacement SHA256 (1957 bytes versus original 1853). Pointer remained original (718 bytes). Staged replacements `0.new` (checkpoint) and `1.new` (pointer, 416 bytes) and both original backups remained intact. These are probe hashes, not recovered original-run hashes.

## Source mechanism and minimal safe fix

- `Repair-DqixPreparedWorkspace.ps1:765–785`: ordinary atomic bytes writer uses the shorter `.tmp` suffix; replacement at 777 succeeds for the checkpoint.
- `:1146–1176`: journal entries/replacements are ordered checkpoint first, pointer last. Pointer replacement encounters the intended read-only denial after the checkpoint has changed.
- `:1206–1229`: exception rollback validates the retained transaction and reverses its entries; on restore failure it correctly retains journal/backups and reports `RecoveryRequired`.
- **`:822–833`, especially 825 and 828**: restoration builds a longer, target-basename-prefixed `.restore.tmp` path, then `File.Copy` fails at 261 characters. Explicit recovery uses the same helper (`:980–989`), so an unmodified retry cannot cure this path-length problem.

Minimal proposed production change (not applied): replace only the restore-temp filename construction at 825 with a short unique sibling filename, retaining the same directory, copy-without-overwrite, flush, atomic replace, hash verification, and fail-closed recovery checks:

```powershell
$temp = Join-Path $directory ('.dqix-restore-' + [guid]::NewGuid().ToString('N') + '.tmp')
```

Validated this change **in memory only**, overriding `Restore-DqixRepairBackup` in a separate probe invocation and running explicit recovery solely against the isolated length-matched fixture. Its temporary path is 244 characters. Result: `Recovered=true`, `Error=null`, status `Relocatable` (correct for the restored moved v1 pair), checkpoint restored to `73B0C95BE68CFEFA92B2F13F1D7DC5C19B7B6B20669E0D84BA9EC56ED7C849B0`, journal removed, both backups retained. Probe fixture files remain under the two named roots; no user data/processes were changed or deleted.

Do not relax the byte-exact rollback assertion or merely shorten the test root to hide this case. After the production fix is authorized, retain/add a targeted regression covering this filename-length asymmetry. Broader long-path support is separate: this minimal fix addresses the demonstrated 253-versus-261 boundary without claiming arbitrary-length paths work.
