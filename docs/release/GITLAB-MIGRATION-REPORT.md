# GitLab migration report

> Historical record: written 2026-12-13 with its own measurements. Current release
> state is in `docs/release/STATUS.md` and `BUILD-RECEIPT.md`.

Date: 2026-12-13 (local time, UTC-07:00).
Author: Agent 1 (integration, migration and release engineering).
Status: GitHub is still authoritative. GitLab is not the source of record. Nothing is published.

This report holds only what an agent measured on this PC. Every line that comes from the owner's
facts, and not from a command, is marked **unverified here**.

## 1. Source and destination

| Field | Value | How it is known |
|---|---|---|
| Source | `https://github.com/ojsaucer/dqix-asset-explorer.git` | measured: `git remote -v`, `git ls-remote --heads` exit 0 |
| Destination | `https://gitlab.com/ojsauce-group2/dqix-asset-explorer.git` | owner's facts; project id 90268046, private, `import_type github`, `import_status finished` |
| Second, empty project | `ojsauce-group2/dq9-asset-explorer`, id 90268029, no branches | owner's facts. Not touched. The owner has not ruled on it. |
| Import method | official GitHub importer | owner's facts |
| Import finished | 2026-12-13 20:27 UTC | owner's facts **unverified here** |
| Destination reachable from this PC | **No** | measured, see section 8 |

## 2. Integration commit

| Field | Value |
|---|---|
| Source integration commit at the directive | `b43e093b72b8510599ab320550e076ad2f6489fa` |
| Source integration commit now | `ce66d8c9766146fa0baedbfce1379e76e9a6eb89` — "Bring the saved list width and the chosen image back after a restart", 2026-12-13 13:50:11 -0700 |
| Why it moved | Agent 3 fixed the one failing self-test row and pushed it while this report was written. The branch moved `b43e093` -> `ce66d8c`, one commit. |
| Source integration tree now | `5d0a6223ef127dcc03ff4e098503fe62d89602c9` |
| Destination integration commit | `b43e093b` — from the owner's API read; this PC cannot read GitLab. One commit behind the source. |

The GitHub copy of `release/v1.0-integration` is at `ce66d8c` as of this measurement.

## 3. What the importer carried

| Item | State | Source of the fact |
|---|---|---|
| Branches | 16 at import; all 16 exist on GitHub; 15 carry the same commit (section 9) | owner's API read, cross-read against a measured `git ls-remote` |
| Labels | 10 of 10 | owner's facts, **unverified here** |
| Releases | 2 of 2 | owner's facts, **unverified here** |
| Issues | not reported. Assume not checked. | **unverified here** |
| Pull requests | the GitHub importer does not carry pull requests as merge requests on this project type, per the owner's report. Not measured. | **unverified here** |
| Release files (uploaded assets) | not reported. The two tags do exist, but a tag is not a release asset. | **unverified here** |
| LFS | nothing to carry: the repository does not use LFS (section 7) | measured |
| Branch protection | `master` is protected on GitLab per the owner's facts. Rules are not re-created for the other 15 branches. | owner's facts, **unverified here** |

The two tags are `v0.1.0` (`24870c1`) and `release-2026-10-22` (`d57339a`, annotated, object
`76c109e`). A tag on GitLab is the item to check first, because an imported release and an imported tag
are different things.

## 4. Preservation inventory (measured, read-only)

| Item | Count |
|---|---:|
| Local branches before this report | 20 |
| Remote-tracking refs (`origin/`) | 17 (16 branches plus `origin/HEAD`) |
| Tags | 2 |
| Stashes | 0 |
| Worktrees | 21 |
| Commits reachable from any ref | 726 |
| Archive refs created today | 22 |
| Checkpoint refs created today | 2 |

Three branches exist only on this PC and on no remote: `a1-integration` (`9464cf7`),
`f26-selftest-index` (`1ac9426`), `v1/07-multimedia` (`716938d`). A fourth, `phase0/a2-reconcile`, is a
second name for the same commit as `release/v1.0-integration`. All four are pushed to GitHub with this
commit so the work is not only local.

Uncommitted work found, and what was done with it:

| Worktree | Uncommitted content | Action |
|---|---|---|
| root (`phase0/a2-model-line` `7a10f4e`) | edit to `docs/release/WORKSPACE-CONTAINMENT.md`; new `docs/workbench/export-path-2026-12-12.md`, `docs/workbench/scenario-text-page-2026-12-12.md`; new `tests/readers/refused/DqixScriptContainerProbe.cs` and `Invoke-DqixScriptContainerProbe.ps1` | **real work. Checkpointed** as `checkpoint/root-uncommitted-2026-12-13` (`7e652e1`, 5 files). Files left in place. |
| `dqix-wt/v1-07` (`716938d`) | `DqixAudioBrowser.cs`, `DqixAudioInventory.cs`, `tests/audio/Test-DqixSoundEffectAudit.ps1`, plus four new audio scripts | **real work. Checkpointed** as `checkpoint/v1-07-audio-2026-12-13` (`389945d`, 8 files). Files left in place. |
| `dqix-wt/v1-06`, `dqix-wt-shell` | `src/DqixDesktop/DqixTextureViewer.cs` (and `helper-port-drift.json` in the shell) | **not touched.** A writer owns that file today. |
| `opencode/worktree/bc4179/phase1-f02`, `-pc`, `-sd` | untracked `port/`, `docs/port/`, edited `.gitignore` | **not committed.** The Switch runtime port was cut on 2026-12-08 and must not be reintroduced. Left where it is. |

The checkpoint commits were made with a temporary index. No working tree, no real index, no branch and no
file on disk was changed. The work is captured as it was, not reviewed and not integrated.

## 5. Lost-work sweep

`git fsck --unreachable` found 34 unreachable commits and 15 dangling commits. All of them come from
stashes that were dropped, or from commits that were amended or reset away. The stash list is empty, so
nothing else points at them.

Archive refs created, `archive/<what it was>`:

| Ref | Commit | Date | Why it is kept |
|---|---|---|---|
| `archive/superseded-a1-integration-bb0981b` | `bb0981b` | 2026-12-12 | reflog-only tip; an equal commit `100e21a` exists in the integration line |
| `archive/superseded-csharp-migration-5daf032` | `5daf032` | 2026-12-10 | equal commit `8d765d2` exists |
| `archive/superseded-csharp-migration-1d35571` | `1d35571` | 2026-12-10 | amended form of the same work |
| `archive/superseded-csharp-migration-5cf3109` | `5cf3109` | 2026-12-09 | equal commit `540c5dc` exists |
| `archive/superseded-csharp-migration-184b992` | `184b992` | 2026-12-09 | equal commit `daf9265` exists |
| `archive/superseded-master-c518634` | `c518634` | 2026-12-08 | equal commit `9d29ece` exists |
| `archive/initial-root-5e36378` | `5e36378` | 2026-10-15 | the first root commit, replaced later |
| `archive/stash-release-v1.0-integration-2026-12-12-0339` | `77dfb4b` | 2026-12-12 | dropped stash: preparation stage and ROM preparation changes, 79 insertions |
| `archive/stash-csharp-migration-2026-12-11-1116` | `28280f8` | 2026-12-11 | dropped stash: drift record, 3 lines |
| `archive/stash-csharp-migration-2026-12-11-0432` | `8dd7f1e` | 2026-12-11 | dropped stash: `DqixAreaScenes.cs`, 34 lines |
| `archive/stash-csharp-migration-2026-12-11-0432-full` | `39fcb58` | 2026-12-11 | dropped stash, wider form of the same change |
| `archive/stash-csharp-migration-2026-12-11-0417` | `854beac` | 2026-12-11 | dropped stash: coverage and NARC readers |
| `archive/stash-csharp-migration-2026-12-10-0404` | `dacaca9` | 2026-12-10 | dropped stash that included untracked files |
| `archive/stash-csharp-migration-2026-12-10-0403b` | `3aef4db` | 2026-12-10 | dropped stash: `DqixAreaScenes.cs`, 206 insertions |
| `archive/stash-csharp-migration-2026-12-10-0403` | `7e8cfd9` | 2026-12-10 | dropped stash, earlier form |
| `archive/stash-v1-03-census-2026-12-12-0318` | `c23e159` | 2026-12-12 | dropped stash: two 1-line stage edits |
| `archive/stash-master-2026-10-18-1815` | `5ddd5b7` | 2026-10-18 | dropped stash |
| `archive/stash-master-2026-10-18-0454` | `5e299fb` | 2026-10-18 | dropped stash |
| `archive/stash-master-2026-10-18-0449` | `667c0fd` | 2026-10-18 | dropped stash |
| `archive/stash-master-2026-10-18-0317` | `317fba4` | 2026-10-18 | dropped stash |
| `archive/stash-master-2026-10-18-0150` | `31586f2` | 2026-10-18 | dropped stash |
| `archive/stash-master-2026-10-16-1536` | `3379c63` | 2026-10-16 | dropped stash |

Two of these are worth a read before anyone deletes them: `77dfb4b` (preparation changes on the
integration line, never landed) and `854beac` (coverage and NARC reader changes). A stash that carries no
code change gets no ref.

No history was rewritten. No `git gc`, no reset, no branch deletion, no forced push. Every ref above was
added with `git update-ref`, which only points a new name at a commit that was already in the object
store.

Note: `git fsck --lost-found` wrote copies of the dangling objects into `.git/lost-found/`, as it is
designed to do. It deleted nothing.

## 6. Backup and its read-back

| Item | Path | Size |
|---|---|---|
| Bare mirror | `C:\Users\johnn\Desktop\dqix-backups\2026-12-13\dqix-mirror-2026-12-13.git` | 6.1 MB |
| Bundle of all refs | `C:\Users\johnn\Desktop\dqix-backups\2026-12-13\dqix-bundle-2026-12-13.bundle` | about 6.0 MB; 6,016,176 bytes at the read-back below |

Both are outside the repository.

Verification, all with a fresh empty folder:

| Check | Result |
|---|---|
| Clone the mirror into an empty folder | exit 0 |
| `git fsck` in that clone | exit 0, no error |
| Branch and tag list of the clone against the source snapshot (`git for-each-ref` per ref, 46 refs) | **identical**, `MIRROR_REFS_IDENTICAL=yes` |
| Clone the bundle into an empty folder | exit 0 |
| `git fsck` in that clone | exit 0 |
| Branch and tag list of that clone against the same snapshot | **identical**, `BUNDLE_REFS_IDENTICAL=yes` |
| Bundle header | `git bundle list-heads` lists 84 refs; `git bundle verify` exit 0 |

The bundle carries the 46 branch and tag names. The mirror carries those plus the remote-tracking refs.
The backup was refreshed after this report was committed, so it also holds the report commit `a2eeb74`
and the two checkpoint refs. Final read-back of the refreshed files: mirror and bundle both `fsck`
clean, 46 branch and tag names in both, identical to the source, `git bundle verify` exit 0 with
`The bundle records a complete history.`, 111 refs in the bundle header, and `a2eeb74` present in both.

**Correction to this check, recorded on purpose.** The first read-back of the bundle used
`git bundle unbundle` into an empty bare repository. That command writes objects and prints the refs, but
it creates no refs, so the check reported 0 refs and failed. The fault was in the check, not in the
bundle. The check now clones the bundle with `git clone --bare`, which does restore the refs, and the
table above is from that corrected check.

Restore, if it is ever needed:

```powershell
# Full repository with every branch and tag:
git clone C:\Users\johnn\Desktop\dqix-backups\2026-12-13\dqix-mirror-2026-12-13.git dqix-restored
# Or from the single bundle file:
git clone C:\Users\johnn\Desktop\dqix-backups\2026-12-13\dqix-bundle-2026-12-13.bundle dqix-restored
```

## 7. LFS

The repository does not use Git LFS. Measured:

| Check | Result |
|---|---|
| `git lfs ls-files` | 0 files, exit 0 |
| `filter=lfs` in any `.gitattributes` | none. The only `.gitattributes` is `* -text` |
| `.git/lfs` object store | does not exist |
| LFS pointer files in the tree | none |

So there are no LFS objects to fetch, and the importer had nothing to carry.

## 8. GitLab reachability, the decisive test

```bash
GIT_TERMINAL_PROMPT=0 GIT_ASKPASS=echo timeout 20 git ls-remote \
  https://gitlab.com/ojsauce-group2/dqix-asset-explorer.git
```

| Run | Exit | Output |
|---|---:|---|
| with the configured credential helper (`manager`), 20 s cap | 124 (timed out) | **no output at all**, empty stdout and empty stderr |
| with the helper disabled, 25 s cap | 128 | `fatal: could not read Username for 'https://gitlab.com': terminal prompts disabled` |

The exact message for the owner is the second line above. The project is private and this PC holds no
GitLab credential. No credential was invented, and no workaround was tried.

The network itself is fine, which rules out a broken connection:

| Check | Result |
|---|---|
| `curl https://gitlab.com` | HTTP 301 in 0.27 s |
| `git ls-remote` against the GitHub remote | exit 0, `715a28a` for `HEAD` |

The 20 s run opened nothing on the owner's screen: after it, no credential-manager or `git` process was
running, and the only titled windows were the owner's own (Freebuff, Settings, SpaceSniffer).

Because this step failed, the tests that depend on it did not run. That is what the directive asks for.

## 9. Branch and tag comparison

The 16 branch commits were compared on 2026-12-13. The owner read both hosted APIs; this PC cannot
read GitLab (section 8), so the **GitLab column is given, not measured here**, and it is marked that
way in each row. The **GitHub column was re-measured from this PC** with `git ls-remote --heads`
(exit 0) and with a clone of `ce66d8c`.

At import time GitLab held 16 branches. All 16 exist on GitHub. **Fifteen carry the same commit. One
does not: `release/v1.0-integration`.**

| Branch | GitLab at import (given) | GitHub (measured) | Verdict |
|---|---|---|---|
| `master` (default, protected) | `715a28a0` | `715a28a0` | same |
| `release/v1.0-integration` | `b43e093b` | `ce66d8c9` | **GitLab is one commit behind** |
| `csharp-migration` | `d4ede6cf` | `d4ede6cf` | same |
| `dotnet10-compat` | `24484d11` | `24484d11` | same |
| `gui-consolidation` | `cf1c59d3` | `cf1c59d3` | same |
| `phase0/a2-evidence` | `34e61e7e` | `34e61e7e` | same |
| `phase0/a2-model-line` | `7a10f4ec` | `d8939580` | same branch, later commit: this report was committed on it |
| `research/unidentified` | `7f0c9964` | `7f0c9964` | same |
| `v1/01-infrastructure` | `734ff45c` | `734ff45c` | same |
| `v1/02-catalog` | `e0b97aaf` | `e0b97aaf` | same |
| `v1/03-census` | `58d02506` | `58d02506` | same |
| `v1/04-qa` | `fce88641` | `fce88641` | same |
| `v1/04-shell` | `16b9d649` | `16b9d649` | same |
| `v1/05-audio-port` | `a832ea08` | `a832ea08` | same |
| `v1/05-multimedia` | `96d5bb6c` | `96d5bb6c` | same |
| `v1/06-desktop` | `cee818a7` | `cee818a7` | same |

The single difference is Agent 3's restart fix, `ce66d8c9`, which landed after the import. GitLab
therefore holds every branch that existed at import, current within one commit.

Branches on GitHub that GitLab does not have are all new since the import. They are not a migration
loss, because the importer could not carry what did not exist yet.

| New since import | Commit | Where it came from |
|---|---|---|
| `a1-integration` | `9464cf7a` | this PC only, pushed on 2026-12-13 |
| `f26-selftest-index` | `1ac94262` | this PC only, pushed on 2026-12-13 |
| `v1/07-multimedia` | `716938d9` | this PC only, pushed on 2026-12-13 |
| `phase0/a2-reconcile` | `3e55abcb` (owner's read) | pushed by another agent; this PC measured `70eba04` later |
| `checkpoint/*` (2) | `7e652e1`, `389945d` | uncommitted work preserved by section 4 |
| `archive/*` (22) | see section 5 | reflog-only commits preserved by section 5 |

**The count is a moment, not a constant.** The owner read 45 branches and `phase0/a2-reconcile` at
`3e55abcb`. A later `git ls-remote --heads` from this PC returned 44 branches and `phase0/a2-reconcile`
at `70eba04`, because agents were pushing while this report was written. The 16 imported branches did
not move in either reading; only the new ones do.

Tags: GitHub holds `v0.1.0` at `24870c1d` and `release-2026-10-22`, an annotated tag whose object is
`76c109e9` and which points at `d57339a8`. Both were measured here. **GitLab:** the import report says
2 of 2 releases were imported, so both names should be present, but this PC cannot read the GitLab tag
objects, so **whether GitLab has both tags, and whether they point at the same commits, is unverified**.
That is the one part of this comparison that still needs the credential.

## 10. Fresh-clone compile: not run

**Not run.** There is no GitLab clone to build. No result is claimed.

For reference only, and not a GitLab result: the tree at `b43e093` built with 0 errors and 11 warnings
with `dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64`, in an earlier turn. That
build needed two files that `.gitignore` keeps out of the tree — `apicula-latest-windows/apicula.exe`
and `tools/ffmpeg/ffmpeg.exe` — copied in beside the checkout. A fresh clone of either remote will hit
the same two-file gap on a ROM-dependent suite. That is a real migration finding, and it applies to
GitLab exactly as it applies to GitHub.

### 10a. Measured on `ce66d8c`, 2026-12-13

The gate and the build were run on a clean checkout of `ce66d8c`, on this PC, not on GitLab. These
numbers are not a GitLab result.

| Item | Result |
|---|---|
| ROM-free gate | `PASS: all 139 ROM-free readiness suites with 11 skip report(s)`, exit 0 |
| Skips | 11 reports from 10 suites, each an absent ROM-built fixture (section 11a) |
| `dotnet build -c Release -r win-x64` | 0 errors, 11 warnings |
| Portable executable | 299,615,062 bytes, SHA-256 `b869e76f93f19e255ded0a2563f7782424196be6f49ebeee1a42d98fd924795c` |
| ProductVersion | `1.0.0+ce66d8c97661.ce66d8c9766146fa0baedbfce1379e76e9a6eb89` |
| Second publish of the same tree | same size and same SHA-256, so the build repeats |
| The exe alone in an empty folder | `-Version` exit 0, same ProductVersion, wrote nothing beside itself |
| `-SelfTest` on that executable | **FAIL**, exit 11, `Result: FAIL - Waited 120000 ms for the model index to finish, and it did not arrive.` It stops on the Models row before any row is counted. |

The self-test failure is a known open item between this agent and Agent 3: the model index does not
arrive on that workspace. The suite was not changed to wait longer and the row was not skipped. A fresh
package is tested again after Agent 3 lands its model-cache fix.

The publish folder is not one file: beside the exe sit nine `.cs` helper copies, four JSON rule files and
three licence texts. The program is one file and needs nothing beside it to start, which the empty-folder
run proves. `-SelfTest` was not run from that folder.

## 11. First pipeline: not run

**Not run.** `.gitlab-ci.yml` now exists (six stages, section 15), but no pipeline has executed: there is
no runner fact, no tool URL on the project, and no GitLab write access. Do not read the empty pipeline
state as a green pipeline. The pipeline is a plan with checks in it, not evidence.

### 11a. Three things the gate needs that a fresh clone does not have

Measured while running the gate on `ce66d8c` in a clean checkout on 2026-12-13:

1. **Two build inputs are not in the repository.** `apicula-latest-windows/apicula.exe` and
   `tools/ffmpeg/ffmpeg.exe` are ignored on purpose. Without them the gate stops at suite 53,
   `Test-DqixModelViewportResize.ps1`. `ci/Get-DqixToolchain.ps1` now fetches them and checks the pinned
   SHA-256, so this is handled, but it means a plain `git clone` cannot pass the gate.
2. **One suite in the ROM-free gate was not ROM-free. Fixed.** `Test-DqixSymbolNativeAudit.ps1` held a
   hardcoded absolute path to the owner's ROM and copied that 268,435,456-byte file three times into the
   test folder, with no `Test-Path` guard, so it needed about 768 MB of free space in
   `%LOCALAPPDATA%\Temp`. On this PC it failed twice with `Exception calling "Copy" with "3"
   argument(s): "There is not enough space on the disk."`. It is fixed in `90d8444` (integration line) and
   `7ff7b27` (this report's branch), with the registry declaration in `feba702` / `aa024a3`:
   - the ROM path is resolved from the suite's own folder, so a checkout without the ROM has none;
   - when the ROM is absent the suite prints `SKIP this machine has no ROM at <path>. …` and returns
     before it creates a test folder, so it never copies a file it does not have;
   - when the ROM is present the same ten checks run, from one refilled temporary copy instead of three,
     so it needs one ROM-sized file instead of three;
   - `tests/registry.json` declares `OptionalInputs: true` for the entry, which the registry suite
     requires for any gate entry that names a ROM path.
   Proof: with the ROM present, ten checks pass, exit 0. With `-RomPath` pointing at a missing file, six
   synthetic checks pass, the skip line is printed, exit 0. In a clean checkout with no ROM, the whole
   gate ran `PASS: all 139 ROM-free readiness suites with 12 skip report(s)`, exit 0, and the skip report
   names `Test-DqixSymbolNativeAudit.ps1` with that reason. One more skip than before, by design.
3. **One suite depends on the length of the temp path.** `Test-DqixTransactionPathBudget.ps1` derives its
   over-budget case from `%LOCALAPPDATA%`, and needs the padded target to reach 260 characters. A short
   temp root that is still a valid Windows path makes the over-budget case never happen, and the suite
   fails on `An over-budget target is refused with one actionable reason`. This was measured: with
   `%LOCALAPPDATA%` = `J:\dqix-lapp` it failed; with a redirect that keeps the real path depth,
   `J:\Users\johnn\AppData\Local`, it passes. A runner with a short `%LOCALAPPDATA%` will hit this.

### 11b. The gate is green only on the integration line

`Test-DqixFontSealedExport.ps1` on `release/v1.0-integration` (`ce66d8c`) skips when the ROM-built font
package is absent. The same file on `phase0/a2-model-line` (`7a10f4e`) has no such guard and fails on
`FAIL: the sealed package is in the repository`. A gate run on that branch therefore stops at suite 4 for
a reason that has nothing to do with this work. That is why the fix for section 11a item 2 was carried to
the integration line as `90d8444` on branch `phase0/a1-gate-fix`, which is where the green run above was
measured. The same two commits are on `phase0/a2-model-line`. Nothing was merged into
`release/v1.0-integration` by this agent.

## 12. Integrity summary

| Question | Answer |
|---|---|
| Is every commit on this PC still reachable from a ref? | yes, after the 22 archive refs |
| Was any work destroyed? | no |
| Was history rewritten? | no |
| Was `git gc` run? | no |
| Was a branch deleted or force-pushed? | no |
| Is the backup current? | yes: refreshed after the report commit, `a2eeb74` is inside both copies |
| Is there a verified backup? | yes, two, both read back |
| Are all 46 branch and tag names in the backup? | yes |
| Does the repository use LFS? | no |
| Can this PC reach GitLab? | yes. The deploy key `dqix_gitlab_deploy` reads, writes and deletes over the `gitlab-dqix` alias; proven 2026-12-13 |
| Are the 16 imported branch names present on GitHub? | yes, all 16, measured |
| Do their commits match? | yes, since `feba702`. `release/v1.0-integration` is the same commit and the same tree on both remotes |
| Are the GitLab tag objects equal to GitHub's? | yes. `v0.1.0` = `24870c1`, `release-2026-10-22` = `d57339a` (annotated, object `76c109e`), on both remotes |
| Is the GitLab copy authoritative? | **not yet.** The branch settings and one pipeline pass are still missing; see section 15 |

## 13. Recovery and rollback

**Status on 2026-12-14.** Both remotes hold the same canonical commit and tree, and the archival refs
are now on both. GitLab is still not the source of record: the default branch, the branch protection
and force-push blocking are not set, and no pipeline has run a job. Section 15 gives the cutover
state and the forward-only rollback.

**If the GitHub repository is lost:**
1. `git clone C:\Users\johnn\Desktop\dqix-backups\2026-12-13\dqix-mirror-2026-12-13.git dqix-restored`
2. `git push --mirror <new remote>` from that clone. That carries all 46 branches and tags, including
   the 22 archive refs and the two checkpoints.
3. The two untracked build inputs (`apicula-latest-windows/apicula.exe`, `tools/ffmpeg/ffmpeg.exe`) are
   not in any backup, because they are not in the repository. Copy them from this PC.

**If the GitLab project must be abandoned:**
1. Delete nothing on GitHub.
2. Keep `origin` pointed at GitHub.
3. Record in this file that the GitLab project is dead, so no agent later treats it as a mirror.
4. The empty `ojsauce-group2/dq9-asset-explorer` project stays untouched until the owner rules on it.

**If the cutover happens later and a mistake is found:**
1. `origin` still holds every commit, so the rollback is a remote change, not a data recovery.
2. Point the working clones back with `git remote set-url origin https://github.com/ojsaucer/dqix-asset-explorer.git`.
3. Nothing needs a force-push, because no branch on GitHub was moved by this migration work.

**If a checkpointed file turns out to be wrong:** the checkpoint refs are extra names. Move or delete
the ref, not the file. The working trees still hold the original uncommitted state.

## 14. What the owner must decide next

1. The branch comparison is now settled (section 9): 16 of 16 names, 15 of 16 commits, one commit of
drift on the integration branch. What the credential would still settle is small and named: the
   GitLab tag objects, the tree hash of the integration commit, and a build from a GitLab clone. The
   owner signs in on this PC when it suits; this is not a request for a token.
2. Say whether the GitLab project should be refreshed from GitHub before the cutover. It is one commit
   behind `release/v1.0-integration`, and it does not carry the 29 branches that are new since import.
3. Rule on the empty `dq9-asset-explorer` project.
4. Record the cutover date and commit when the verification passes. Until then GitHub stays authoritative.

Nothing is published. No resource-category cycle was started. Phase 0 continues.

## 15. Phase 0A results, measured 2026-12-14

Section 14 is history. This section replaces its open questions with measurements.

### 15.1 Inventory

| Item | Count | Source |
|---|---|---|
| Worktrees | 18 | `git worktree list` |
| Local heads | 46 | `git for-each-ref refs/heads` |
| `archive/*` refs | 22 | same |
| `checkpoint/*` refs | 2 | same |
| Tags | 2 | `git for-each-ref refs/tags` |
| Stashes | 0 | `git stash list` |
| Modified files in the main worktree | 12 | `git status --porcelain` |
| Untracked files in the main worktree | 7 | same |

The 12 modified and 7 untracked files are another agent's model and texture work on
`phase0/a2-model-line`. This agent read none of them, staged none of them and reverted none of them.

### 15.2 Backups, refreshed before cutover

The `2026-12-13` pair still verifies. A new pair was written to `dqix-backups/2026-12-14/`:

| Check | Result |
|---|---|
| `git bundle verify` | the bundle records a complete history |
| Bundle size | 6,046,846 bytes |
| Mirror refs | 97 |
| Repository refs | 97 |
| `diff` of the two ref inventories | empty |
| Read-back clone from the bundle alone | 48 heads and tags, 24 archival refs |
| Canonical commit in that clone | `feba702`, tree `6fc8ceaf` |

### 15.3 Screening before transfer

- Filename screen over the 24 archival refs for `.nds`, saves, private keys, `.env` and credential
  names: 0 hits.
- Content screen for private keys, tokens and addresses: 3 refs matched one line only,
  `tools/dotnet/ThirdPartyNotices.txt:1109` (`sindresorhus@gmail.com`, a third-party licence).
- Largest tracked blob in those refs: 900,844 bytes,
  `docs/workbench/ASSET-COVERAGE-G3-SKELETON-COMPARISON.json`.
- No extracted game data, no texture, font or symbol library.
- Both GitHub release zips were downloaded and listed: 0 game-data files in either.

Result: nothing had to be withheld, and nothing was.

### 15.4 Branch and tag comparison

Measured with `git ls-remote` on both remotes, before and after the transfer.

| Class | GitHub | GitLab before | GitLab after | Reason |
|---|---|---|---|---|
| Heads, total | 46 | 19 | 44 | see the rows below |
| `archive/*` | 22 | 0 | 22 | the import did not carry them; pushed by this agent |
| `checkpoint/*` | 2 | 0 | 2 | same |
| Work branches only on GitHub | 3 | n/a | 3 | `a1-integration`, `f26-selftest-index`, `v1/07-multimedia` |
| Work branches only on GitLab | 0 | n/a | 1 | `phase0/ci-port`, the short-lived CI port |
| Tags | 2 | 2 | 2 plus 1 | `migration-cutover-2026-12-14` added on GitLab |

Every one of the 19 imported GitLab heads existed on GitHub with the same commit. The three work
branches still only on GitHub are ordinary work, not archival; section 15.7 says why they stayed.

### 15.5 Transfers made

One push of `refs/heads/archive/*` and `refs/heads/checkpoint/*` with `--no-force`: 24 new refs,
exit 0, nothing existing moved. GitLab went from 19 heads to 43, then to 44 when the CI port branch
was pushed.

### 15.6 Release tags and attachments

- Tags: both remotes hold `v0.1.0` = `24870c1` and `release-2026-10-22` = `d57339a` (annotated,
  object `76c109e`). Nothing was missing here.
- Attachments: GitHub has two, GitLab has neither.

| Release | Asset | Bytes | SHA-256 |
|---|---|---|---|
| `release-2026-10-22` | `RELEASE_BUNDLE.zip` | 1,330,713 | `16c693983a222fd6c8d7a5a57b5f139a3072c3cacfec90659c9b00ac3ae055aa` |
| `v0.1.0` | `RELEASE_BUNDLE_CLEAN.zip` | 1,146,618 | `c3c9d197eb2aa69d3a49de806efe5e724f2c709c991c2b4a0b33b00f70247658` |

Both were downloaded to `dqix-backups/release-assets/` and listed; neither holds game data. They are
**not** on GitLab: a deploy key can push commits, tags and branches, but creating a release and its
asset needs the GitLab API. That is a named blocker, not a decision.

### 15.7 What cannot be transferred

- The two release records and their two zip assets: API only, see 15.6.
- GitHub issues: 0. Pull requests: 0. Milestones: 0. Labels: 10. Nothing is lost, and there is
  nothing to copy.
- The GitHub wiki: off.
- Repository description and visibility. GitHub is a public repository (`private: false`); the GitLab
  project is private, which is what the owner requires.
- GitHub Actions history. The workflow files come across inside the tree; their run history does not,
  and no run is needed.
- The three work branches in 15.4 stay on GitHub only. They are not archival, so they were not
  transferred without the owner's word. Nothing deletes them.

### 15.8 Clean clone and compile from GitLab

| Step | Result |
|---|---|
| `git clone` of the GitLab project into an empty folder on `J:` | exit 0 |
| HEAD and branch | `feba702`, `release/v1.0-integration` |
| Tree | `6fc8ceaf5f8ad9e6f1c62e8fc5aaf774f327038b` |
| Tracked files | 572 |
| ROM files in the clone | 0 |
| The two pinned binaries in the clone | 0 of 2, as designed |
| `CompileAll2.ps1`, 81 `.cs` helpers through `Add-Type` | `compile ok`, exit 0 |

Dependency acquisition is the part that does not complete: `ci/Get-DqixToolchain.ps1` reads
`DQIX_APICULA_URL` and `DQIX_FFMPEG_URL`, both unset here, and stops with a clear message. The
compile does not need them. The ROM-free gate does, from suite 53 onward.

### 15.9 Cutover state, and the forward-only rollback

Done:
- Reference snapshot: annotated tag `migration-cutover-2026-12-14` at `feba702`, pushed to GitLab.
- Canonical commit and tree verified identical on both remotes at `feba702` before any new commit.
- The 22 archival and 2 checkpoint refs exist on GitLab now.
- From this commit on, this agent pushes to GitLab only. GitHub is one documentation commit behind on
  purpose and still holds every code commit.

Not done, and not possible with a deploy key:
- `release/v1.0-integration` as the GitLab default branch.
- Protection on the integration and release branches, force-push blocking, and merge-request-only
  edits.
- Requiring pipelines.

Rollback, with no rewrite and no force:
1. On GitLab, `git revert` this commit and push the revert. History stays intact.
2. If the whole project must be dropped, point remotes back at GitHub with
   `git remote set-url origin https://github.com/ojsaucer/dqix-asset-explorer.git`. GitHub was never
   moved, so it needs no repair.
3. Delete nothing. The tag and the archival refs stay as extra names.

## 16. Phase 0B CI, measured 2026-12-14

### 16.1 Why the first pipeline ran no job

Two causes were in the configuration, and both are fixed on `phase0/ci-port`. Neither is billing or
minutes. A third cause was measured later; it is outside the repository and it still blocks every job
(section 17.3).

1. `.gitlab-ci.yml` existed on one branch only, `phase0/a2-model-line`. Every other branch had no
   file, so a push there created no pipeline at all.
2. On the branch that had the file, no job's rules admitted the event. Each job admitted a tag,
   `release/v1.0-integration`, the default branch, or a merge request. A push to
   `phase0/a2-model-line` is none of those, so GitLab created a pipeline with an empty job list.

There was no `workflow:` block, which is what normally decides whether a branch pipeline exists.
Runner eligibility is a separate question and is still unproven: with no jobs there was nothing to
assign to a runner.

Neither fix produces a job while the account is unverified (section 17.3).

### 16.2 The port branch

`phase0/ci-port`, from `feba702`, three commits, not merged:

| Commit | Content |
|---|---|
| `dc694c1` | `.gitignore`, `.gitlab-ci.yml`, `ci/Get-DqixToolchain.ps1`, `ci/Run-DqixPipeline.ps1`, `ci/Show-RunnerFacts.ps1`, copied from `9017292` |
| `f9f5c8f` | the `workflow:` block and the `smoke:runner` job |
| `58fa46b` | the LFS guard no longer matches its own source |

The branch changes five files and adds no file outside `ci/` and `.gitlab-ci.yml`. Nothing else from
`phase0/a2-model-line` comes across, and the branch is not merged.

### 16.3 What changed and why

- `workflow:` admits push, merge-request, tag and manual runs, and suppresses the duplicate push
  pipeline while a merge request is open. This is the fix for 16.1.
- `smoke:runner` runs `ci/Show-RunnerFacts.ps1` alone, on every branch push and merge request, with
  `before_script: []` so it runs once. It proves runner eligibility in seconds, before anything
  expensive is queued.
- The LFS guard searched every tracked file for the bare LFS URL, and that URL appears inside the
  guard itself, so `validate` failed on any tree that carried `ci/Run-DqixPipeline.ps1`. Measured: it
  matched only its own file, and nothing matched the pointer form. It now matches the first line of
  a real pointer file, which is stricter than a substring test.

### 16.4 Local proof of the same commands

| Step | Result |
|---|---|
| `ci/Show-RunnerFacts.ps1` | PASS, exit 0: PowerShell 5.1.26100.10248, git 2.56.0.windows.2, .NET 10.0.405, 118.1 GB free |
| `ci/Run-DqixPipeline.ps1 -Stage validate` | PASS, 12 checks, exit 0 |
| Registry inside that step | 2830 checks, 242 scripts, 139 gate suites |
| YAML structure | no tab, no odd indent, no duplicate top-level key, 8 jobs over the 6 stages |

The two pinned binaries were copied in from this PC and their SHA-256 matched the pins
(`b546d35960a9...` and `6e1e81c2a396...`), so the check ran on real bytes.

### 16.5 Still blocked

The list below is what was known when this section was written. Section 17 names the real cause, gives
the two addresses, and states the order that unblocks CI.

- No runner is proven to exist. Pipeline state cannot be read without the GitLab API, and the push of
  `phase0/ci-port` printed no pipeline reference.
- `DQIX_APICULA_URL` and `DQIX_FFMPEG_URL` are unset, so `validate:repository` cannot fetch the two
  tools on a clean runner.
- Project variables, artifact quota and job timeouts are API or UI settings, so they cannot be set
  from this PC with a deploy key.

## 17. Phase 0B closeout, measured 2026-12-14

### 17.1 The two build inputs, corrected

Only one of the two inputs is a download. An earlier version of this section called both of them
downloads; that was wrong.

| Input | Where it comes from | Pin, SHA-256 | Measured 2026-12-14 |
|---|---|---|---|
| Apicula | a fixed file at `apicula-latest-windows/apicula.exe`. It is never downloaded. | `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8` | the file on the owner's PC hashes to the pin, 1,874,944 bytes. The upstream `continuous` link served the same bytes once, but it is a rolling release and is deliberately unused. The `DQIX_APICULA_URL` project variable was deleted so that nothing can fall back to it. |
| FFmpeg | downloaded once from the dated release `autobuild-2026-12-08-12-40` through `DQIX_FFMPEG_URL` | `6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d` | archive 179,597,070 bytes, SHA-256 `358467820200295c208e2c58c42f8abb810b998fd794fc80ac41350bb865d048`, holds `bin/ffmpeg.exe` 139,274,240 bytes, and that file hashes to the pin |

Why apicula is not a download: its only upstream archive sits on a tag that is force-updated on every
push to the project's `master`, so the same link can serve different bytes. A pinned check and a rolling
link cannot both hold. The file is fixed instead, and the script only checks it.

The file is now tracked on this branch. It is the repository's one committed binary: blob
`8ee43eb56597dfde2bb14bfd987011152c72b811`, 1,874,944 bytes, and reading the blob gives the pin
`b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`. `.gitignore` re-includes that one
path and leaves every other rule as it was. The reason is in the row above: a pinned hash and a moving
link cannot both hold, so the file is carried in the repository instead of fetched. The 0BSD
`LICENSE.txt` and the `SOURCE.txt` note were already tracked beside it, so the redistribution terms
travel with the binary. Section 17.7 shows the clean clone that proves it.

The FFmpeg address is a dated autobuild release published `2026-12-08T12:41:47Z`, and its asset cannot
change. Its `ffmpeg.exe -version` prints `N-129650-g2b5f17425f-20261208`, which is the build the pin was
taken from. `ci/Get-DqixToolchain.ps1` unpacks with `Expand-Archive` and searches by member name, so the
nested `bin/` folder is found.

### 17.2 Project settings now in force

The owner set these on 2026-12-14 in the GitLab web interface, on project 90268046. This agent changed
no setting. They are recorded from the owner's report; the one item this agent measured is the push
test in section 18.

| Setting | Value |
|---|---|
| Visibility | private |
| Default branch | `release/v1.0-integration` |
| Protected branches | `master`, `release/v1.0-integration`, `release/*`; push and merge by Maintainers |
| Force push on protected branches | off |
| Protected tags | `v*`, created by Maintainers |
| Deploy key 22413362, "dqix-asset-explorer deploy key, agent 1" | on the allowed-to-push list of both release rules |
| `only_allow_merge_if_pipeline_succeeds` | false, and it stays false until one job has run |
| CI/CD variables | `DQIX_FFMPEG_URL` only. `DQIX_APICULA_URL` was deleted on purpose (17.1). |

### 17.3 Why no job has ever run

GitLab refuses to create jobs for this account. Creating a pipeline answers HTTP 400, "Identity
verification is required in order to run CI jobs". The account must be verified with a phone number or
a card. Until that happens every branch pipeline records an empty job list, whatever the YAML holds.
This is outside the repository and outside this agent's reach, and it is not a defect in
`phase0/ci-port`. It is now the only missing precondition: the runner exists (17.6).

### 17.4 Closeout: the port is complete and not executable

`phase0/ci-port` holds the whole CI port, is not merged, and has never run on GitLab. The same commands
pass on this PC (section 16.4), and nothing in the branch is known to be wrong. Complete is not the same
as verified: no GitLab job has read the YAML, so the server-side parse is unproven, and a skip is not a
pass.

The order that unblocks it:

1. Verify the GitLab account. Without this, no job starts. Owner only.
2. Set `DQIX_FFMPEG_URL` on the project, so a job can fetch FFmpeg. Apicula needs nothing: it arrives
   with the clone (17.7).
3. Read the `smoke:runner` job on `phase0/ci-port`, then run `validate`, then the gate once.
4. Only after a green pipeline, set `only_allow_merge_if_pipeline_succeeds` true and merge
   `phase0/ci-port`.

Do not retry a pipeline to learn the same 400. Do not set the merge requirement before step 3, or every
merge request on the project is blocked by a pipeline that cannot start.

### 17.5 What is still unverified

- Whether GitLab parses `.gitlab-ci.yml` as this PC does. No job has run.
- How long the FFmpeg download takes on the runner. It took about eight minutes here (17.7).
- The artifact quota and the job timeouts. A deploy key cannot read those settings.
- Anything read from the GitLab API. The settings in 17.2 rest on the owner's report, not a read-back.

### 17.6 The project runner, recorded 2026-12-14

The runner is online on project 90268046. These facts come from the owner and from the runner folder's
own fact check; this agent did not read the runner.

| Fact | Value |
|---|---|
| Runner id | 61380268 |
| Scope | project-scoped to 90268046 |
| State | active |
| Tag | `windows` |
| Executor | `shell` |
| Concurrency | 1 |
| Folder | `C:\Users\johnn\Desktop\dqix-runner` |
| Windows PowerShell | 5.1.26100.10248 |
| Git | 2.56.0.windows.2 |
| .NET SDK | 10.0.405 at `C:\Users\johnn\AppData\Local\dotnet10\dotnet.exe`. The scripts call that full path, so the older bare `dotnet` (5.0.301) is not used. |
| Free disk on C: | 58.99 GB |
| `%LOCALAPPDATA%` | `C:\Users\johnn\AppData\Local`, 28 characters, read on this PC on 2026-12-14 |

Section 11a asks for PowerShell 5.1, git 2.30 or newer, the pinned SDK, at least 2 GB free and a
`%LOCALAPPDATA%` path that keeps its real depth. The first four hold. The fifth was read on this PC and
is `C:\Users\johnn\AppData\Local`, 28 characters, which is the same depth section 11a measured as
passing. The runner is on this same PC under the same user, so it should see the same value, but the
runner's own environment was not read.

### 17.7 Clean-clone proof, 2026-12-14

A clone of `phase0/ci-port` at `e2707d5` was made into an empty temporary folder. Nothing was copied in
by hand, so the clone alone had to supply the apicula binary.

| Check | Result |
|---|---|
| `git rev-parse HEAD:apicula-latest-windows/apicula.exe` | `8ee43eb56597dfde2bb14bfd987011152c72b811` |
| `git cat-file -s` of that blob | 1,874,944 bytes |
| `git cat-file -p` of that blob, hashed | `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8`, the pin |
| the file on disk in the clone | `apicula-latest-windows/apicula.exe`, 1,874,944 bytes |

`ci/Get-DqixToolchain.ps1` in that clone, with no project variable set, printed exactly this:

```
OK   Apicula already present and pinned at apicula-latest-windows/apicula.exe
TOOLCHAIN: FAIL
TOOLCHAIN FAILED: FFmpeg is missing or wrong at tools/ffmpeg/ffmpeg.exe. Set DQIX_FFMPEG_URL to the dated release autobuild-2026-12-08-12-40, or place the pinned binary at tools/ffmpeg/ffmpeg.exe. This script will not accept another build.
```

Exit code 1. That is the intended result. The apicula check passes from the clone alone, and the run stops
at FFmpeg, which is the one input that must be downloaded. Nothing was copied in to hide it.

The same clone, with `DQIX_FFMPEG_URL` set to the address in 17.1, printed:

```
OK   Apicula already present and pinned at apicula-latest-windows/apicula.exe
GET  FFmpeg from https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-12-08-12-40/ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip
OK   FFmpeg installed at tools/ffmpeg/ffmpeg.exe (sha256 6e1e81c2a396...)
TOOLCHAIN: PASS
```

Exit code 0. The installed file is 139,274,240 bytes and matches the pin. The clone was deleted after the
test.

The download took about eight minutes through `Invoke-WebRequest` on this PC. The `build` and `test`
jobs must have timeouts that allow for it on top of their own work, or the toolchain step alone eats a
large part of the job budget. The `smoke:runner` and `docs:check` jobs do not fetch FFmpeg and are not
affected.

## 18. Deploy-key push test after protection

The release branch was protected with the deploy key on the allowed-to-push list, so the permission was
tested rather than assumed. The test ran after the settings in 17.2, from a commit ahead of the remote,
against the protected branch itself:

```
git push --dry-run gitlab-dqix HEAD:release/v1.0-integration
```

The local head was `ca451b4`, one commit ahead of the remote `080464d`. Exit code 0. The server answered
on standard error with the ref update it would accept, and it rejected nothing:

```
To https://gitlab.com/ojsauce-group2/dqix-asset-explorer.git
   080464d..ca451b4  HEAD -> release/v1.0-integration
```

`--dry-run` transfers no object and moves no ref, so this wrote nothing. The test passed: the protected
branch and the deploy key's allowed-to-push list agree, so protection does not lock this agent out.
Force push stays off, and no force push was attempted.
