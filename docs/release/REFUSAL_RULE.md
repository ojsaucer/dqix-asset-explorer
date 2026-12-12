# The refusal rule, and five cases against it

Date: 2026-12-12. Build tested: integration head `d8624d7`, folder build, exe 162,816 bytes,
SHA-256 `b3dc1a348f2f5d33f181a2088d62604d6c7d516f006695032889a08894c321ef`.
Receipt: `refusal-wording-head-2026-12-12.txt`. Driver:
`tests\qa\Check-DqixRefusalWording.ps1`, one line, no ROM needed.

## The rule

Every refusal a user can cause must:

1. **Name the path** it is about, as the user typed it or as the app resolved it.
2. **Say what was done to it**: read, write, open, list, decode.
3. **Say the reason**: missing, denied, not private, damaged, already holds files, wrong format.
4. **Not send the user to an unrelated fix.** A used export folder is not a broken workspace.
5. Be one sentence, exit non-zero, and print no stack trace.

A sentence that meets 5 but not 1 to 3 is a wrong refusal. It costs the user more time than a
crash with a stack trace, because it points at the wrong repair.

## The five cases, with the words the user sees

| Case | Command | The sentence the user sees | Path | Action | Reason | Verdict |
|------|---------|----------------------------|------|--------|--------|---------|
| F-05a read-only destination | `-Gltf <model> -Out <denied folder>` | `Cannot write to C:\...\readonly. That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again.` | yes | yes (write) | yes (read-only) | **pass** |
| F-05b used destination | `-Gltf <model> -Out <folder already holding files>` | `Cannot use C:\...\used. Its contents are not readable as a prepared workspace or checkpoint. Prepare the workspace again, or choose a different one.` | yes | no | no | **fail** |
| F-07 damaged model | `-Gltf <16 damaged bytes> -Out <new folder>` | `Cannot use the path in the message below. Its contents are not readable as a prepared workspace or checkpoint. Prepare the workspace again, or choose a different one.` | no | no | no | **fail** |
| F-03 unreadable pointer | deny read on `prepared-workspace.json`, then `-SelfTest` | `Cannot write to C:\...\prepared-workspace.json. That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again.` | yes | wrong (write, not read) | wrong (denied read, not a read-only folder) | **fail** |
| F-02 cache not private | enable inheritance on `startup-cache`, then `-SelfTest` | `Cannot use the path in the message below. Its contents are not readable as a prepared workspace or checkpoint. Prepare the workspace again, or choose a different one.` | no | no | no | **fail** |

The cache's access rule was put back after the case (`protected=True`, as before). The other cases
write only into a fresh temporary folder.

Result: **1 of 5 cases meet the rule.** All five exit non-zero and print no stack trace, so the
crash class is closed; the sentence class is not.

## Cause

`Program.Refuse` maps the exception type to one of three fixed sentences and never includes
`error.Message`:

- `UnauthorizedAccessException` → `Cannot write to <path>. That folder is read-only or another
  program holds it. …`
- `FileNotFoundException` / `DirectoryNotFoundException` → `Cannot read <path>. …`
- anything else, including every `InvalidDataException` → `Cannot use <path>. Its contents are not
  readable as a prepared workspace or checkpoint. …`

The writer and reader already produce the right words: `Export refused: "<folder>" already holds
files; choose an empty folder.`, `MDL0 dictionary at 32 declares 0-byte entries.`,
`Cache is not private/current-user owned.` All three are replaced.

## What to change

1. When `error.Message` already names a path and a reason, print it as it stands.
2. Only use a fixed sentence when the message has no useful text.
3. Split the "cannot write" sentence from a denied **read**: `Cannot read <path>. Access is
   denied.` and `Cannot write to <path>. The folder is read-only or held by another program.`
4. Keep the exit code and the stack-free rule as they are now.

## How to retest

```
powershell -NoProfile -File tests\qa\Check-DqixRefusalWording.ps1 -Exe <build>\DQIXAssetExplorer.exe -Workspace <prepared ws>
```

It prints the five sentences and `SUMMARY: n of 5 cases meet the rule`, and exits non-zero while any
case fails.

## The expected sentence, word for word

`tests\qa\DqixRefusalCases.ps1` holds these five texts. `<path>` is the path the case uses. A case
passes only when the sentence the user sees equals the expected one, after whitespace is collapsed
and case is ignored. The flags (path, attempt, reason) are printed as diagnostics, not as the verdict.
Each text uses the reason the writer or reader already produces.

| Case | Expected sentence |
|------|-------------------|
| F-05a read-only destination | `Cannot write to <path>. That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again.` |
| F-05b used destination | `Cannot write to <path>. It already holds files. Choose an empty folder, then run again.` |
| F-07 damaged model | `Cannot read <path>. The model is damaged: MDL0 dictionary at 32 declares 0-byte entries.` |
| F-03 unreadable pointer | `Cannot read <path>. Access is denied.` |
| F-02 cache not private | `Cannot use the cache <path>. It is not private or current-user owned.` |

F-05a is the sentence the build already prints, so it is the model for the other four. The reasons
`already holds files`, `MDL0 dictionary at 32 declares 0-byte entries` and `Cache is not private/
current-user owned` are the writer's own words, which the current mapping drops.

On `d8624d7`, **1 of 5 matches**: F-05a to the character; the other four differ, and each run prints
`SEEN:` and `EXPECTED:` so the gap is not an opinion.

The beta sign-off is a hard check, not a warning:

```
powershell -NoProfile -STA -ExecutionPolicy Bypass -File Test-DqixReleaseSafety.ps1 -Release -Build <folder> -Workspace <prepared ws>
```

It exits 1 on the first sentence that differs, and `-Release` without `-Build` throws. Without
`-Build` (CI) it prints `D-9 refusal rule: NOT MEASURED here` and the beta gate stays red.

## The same rule in the defect driver

`Check-DqixKnownDefects.ps1` runs D-9 with the same five cases from `tests\qa\DqixRefusalCases.ps1`,
the file both tools share. Each build gets one line per case:

```
WORDING F-05b used export destination => FAIL :: path=True attempt=False reason=False :: Cannot use ...
WORDING: 1 of 5 refusals meet the rule.
DEFECT D-9 refusal wording => REPRODUCED :: 4 of 5 fail: F-05b, F-07, F-03, F-02
```

The flags are the whole judgement: the sentence contains the path, a word for the attempt, and a
word for the reason. A green line needs no reading, and no change in QA when the mapping is fixed.
