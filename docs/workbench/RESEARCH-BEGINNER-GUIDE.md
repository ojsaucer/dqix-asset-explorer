# Research Workbench beginner guide

Status: documentation for the current WinForms Research panel controls. This is a
practical guide, not a new approval path and not human acceptance. Use the optional
**Guided help** inside the panel for the same ideas in shorter form.

## What this guide is for

The Research panel lets a person record:

- what they observed in a texture or source;
- a **hypothesis** about the purpose of an asset, with a proposed name and rationale;
- the exact region and source revision they examined;
- a **local** review by a named reviewer;
- a metadata-only export that another person can import and review offline.

It does **not** prove that a proposed name is correct. A source citation, a local
review, a successful build or an import round trip are different things; this guide
keeps them separate.

## Two ways to open research

| Situation | Open this | What it means |
| --- | --- | --- |
| You have the prepared viewer workspace and want to inspect assets/source | The viewer's **Explore / research mode** and the **Research** inspector tab | The viewer can supply a selected asset and, where prepared data exists, the bounded source investigation. |
| You have metadata only (for example a second-person review packet) and no ROM/prepared workspace | The standalone window: `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Open-DqixResearchWindow.ps1` | Metadata-only import, inspection, local review and export. It needs no ROM and does not prepare or extract game data. The fixed source-investigation pilot is not hosted here. |

The **flat public bundle does not include the standalone window's default nested
`data\reference-index\reference-index.json`.** If the in-window citation check
reports unavailable, use the packet's own `reference-index.json` with the bundled
read-only CLI:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\DqixCitationCheck.ps1 `
    -IndexPath "<packet>\reference-index.json" `
    -ResearchPath "<packet>\research-export.json"
```

A citation check compares supplied metadata. It never contacts GitHub, never fetches
the repository, and is not verification.

## The optional Guided help surface

On **Proposals and local review**, the named **Guided help** button opens an optional
panel. It has:

- concise numbered steps by default;
- **Explain it simply** for a first-time reviewer who wants the shortest, plainest
  step-by-step wording;
- **Show concepts and limits** for the longer explanation of evidence, save/export,
  local review, import conflicts and the offline reviewer path;
- **Hide guided help** to close it.

Opening, expanding or hiding help only changes visible text and focus. It does not
approve a proposal, acknowledge a manual reference, choose an asset or citation,
rename code, change a schema or change the research store. At the supported minimum
size the editor column scrolls; required actions are not collapsed.

## Vocabulary in plain language

| Term in the panel | Plain meaning |
| --- | --- |
| **Observation** | Something the tool can show or you can read: a texture, its asset ID, a byte offset, a source line. It is not a name. |
| **Hypothesis** | Your proposed **purpose-based name** plus **Rationale / uncertainty**. It is a claim you are making, not a verified fact. |
| **Source citation / reference pin** | Where you looked: `Reference repository`, `Full pinned commit`, `Reference region`, `Module` and `Address`. |
| **Region/revision pin** | The region (USA/EUR/JPN) and exact 40-hex source revision that were examined. A different revision is not the same evidence. |
| **Semantic name** | The meaning or purpose asserted by the proposed name. A citation can support context but does not prove this meaning. |
| **Local review / Reviewed** | A named person added a review with rationale and timestamp in this project. It is **local only**, not upstream naming acceptance. |
| **Build validation** | A separate field for real build results. A local review does not change it. `NotValidated` stays `NotValidated`. |
| **Save research** | Writes the project's durable research state. Creating or updating a proposal in memory is not a save. |
| **Export metadata report** | Writes a separate JSON + Markdown copy. It is not a durable research save and never creates proposals. |
| **Import conflict decision** | An explicit `Keep existing` or `Use incoming` choice for an incoming record that differs from yours. Unresolved conflicts block the import. |
| **Citation check** | An exact-only metadata cross-check against whichever reviewed index is configured. It is not verification. |
| **Source investigation pilot** | A read-only bounded investigation of **numeric monster record 2** only, not whichever asset you selected. |

## Tutorial: observation, hypothesis, local review, save and reopen

### 1. Create or open a project

1. Set **Portable root** to a short writable directory. Long paths can exceed the
   Windows transaction path budget.
2. Set **Project name**.
3. Choose **New project**.
4. To reopen later, set **Project directory** and choose **Open project**.
   **Close project** releases the project lease.

The status line reports whether the project is open, read-only, or pending recovery.
A project directory is a portable project, not a copy of the ROM. The
**Project source status** area reports the stored ROM source identity; connecting or
clearing it changes only that project identity path, not research records.

### 2. Choose the asset you are describing

Select the texture in the viewer. The panel's **Selected research asset** label shows
the current ID and label. Selecting an asset is an observation step; it does not
approve a semantic name and does not create a proposal.

### 3. Use the source-investigation pilot only for what it is

Open **Source investigation...** on a prepared viewer. The action is
**Investigate monster record 2**.

- It is specifically the **numeric monster record 2** pilot.
- It does **not** investigate an arbitrary selected asset or infer an ID from a
  display name.
- It is read-only. It does not prepare a ROM, extract resources or rename code.
- **Source-bound texture** and **Relevant source function** are separate explicit
  choices. The panel does not choose either for you.
- **Use citation in my proposal** copies a citation into a **new** draft only. It
  does not approve the proposed semantic name. A stored proposal keeps its existing
  reference.

If the viewer has no prepared workspace, the action reports that it is unavailable.
The standalone metadata-only window does not host this pilot.

### 4. Write the hypothesis

On **Proposals and local review**:

1. Enter **Purpose-based proposed name**.
2. Enter **Author**.
3. Enter **Rationale / uncertainty**. Say what you observed, what you are guessing,
   and what remains uncertain.
4. If you have a real source reference, fill **Reference repository**,
   **Full pinned commit (40 hex)**, **Reference region**, **Module**, **Address** and
   optionally **Symbol**.
5. If you have no verified code link, explicitly check
   **Manual reference: user hypothesis, NOT verified proof** and fill the manual
   reference fields. This acknowledgement keeps the record a hypothesis.

Then choose **Create hypothesis proposal**. To change an existing proposal, select it
and choose **Update selected proposal**. Updating resets its current state to
`Hypothesis`; historical reviews are retained but the current revision must be
reviewed again.

**Create/Update only changes memory.** Choose **Save research** to persist it. If you
close or switch projects with unsaved changes, the panel asks Save / Discard / Cancel.
Cancel keeps the project open.

### 5. Read the citation boundary

A citation is a locator:

- `Reference repository` must be `owner/repository`;
- `Full pinned commit` must be the full 40-hex revision;
- `Reference region` is the game region;
- `Module` is `arm9`, `arm7`, `overlay_N`/`ovNNN` or the accepted autoload form;
- `Address` is `0x` plus eight hex digits.

The pin says **where and when** the evidence came from. It does **not** prove that
the proposed name means what you claim. A manual reference stays a hypothesis. The
optional **Check citations** action compares stored pins with a configured reviewed
index; it is exact-only, can report unavailable, and never writes research or marks a
record stale. A match means the metadata matches the supplied index, not that the
semantic name or game behaviour is proven.

### 6. Add a local review

1. Select the stored proposal row in the proposals grid.
2. Enter **Reviewer** and **Review rationale**.
3. Choose **Review selected proposal locally**.
4. Choose **Save research**.

The selected proposal's **Evidence and local review history** shows the source pin,
claim state, build validation and each linked review with:

- `When:` timestamp,
- `Reviewer:` name,
- `Rationale:` text.

**Selected proposal local review history** also summarizes the latest reviewer and
timestamp. This is the same persisted review data after reopening; the display makes
it discoverable, it does not change review semantics.

`Reviewed` means a local review was recorded. It is **not upstream acceptance** and
does **not** validate a build. `Build validation` is shown separately.

### 7. Save, close, reopen and confirm the details

1. Choose **Save research** and confirm the status reports a durable save.
2. Choose **Close project**.
3. Set **Project directory** and choose **Open project**.
4. Select the stored proposal row again.
5. Select the proposal and press **Show review history** if you cannot find the details.
   It moves focus to the evidence area below the proposal list. Read **Selected
   proposal local review history** and **Evidence and local review history**. The
   reviewer, rationale and timestamp should still be visible.

If they are not visible, do not assume the review was lost. Check that you selected
the right row, that the project directory is the same one, and that the status is not
a read-only or pending-recovery state. The review record is stored separately from
the proposal state; the panel displays linked reviews by proposal ID.

### 8. Export metadata

Open **Import / export**:

1. Set **New JSON report path (Markdown alongside)** or choose **Choose report path**.
2. Choose **Export metadata report**.
3. The panel writes a JSON file and a paired Markdown file. Keep both for a human
   reader; the JSON is what another project imports.

Export refuses while an editor change is uncommitted, and it never creates proposals.
It is a separate copy, not a durable research write. Do not export into `research\`
as a substitute for **Save research**.

### 9. Import safely and resolve conflicts

1. Set **Import JSON path** or choose **Choose import**.
2. Choose **Preview import**. Preview validates size, shape, schema and records before
   any mutation.
3. If **Import conflict decisions** has rows, read each `Existing` and `Incoming`
   value and set **Explicit decision** to `Keep existing` or `Use incoming`.
4. Choose **Apply reviewed import**. It refuses all mutation while a conflict is
   unresolved.
5. Choose **Save research** to persist the applied import.

Unchanged duplicates are skipped. Nothing is silently overwritten. A successful
import is still a local metadata change; it is not proof or acceptance. Exchange
packages contain metadata only, no game bytes.

### 10. Recover only when recovery is reported

**Recover saved research** is only enabled when the status reports pending recovery.
It reloads the known saved original or committed new state and retains recovery
evidence. It is not a broad cleanup, repair or cache reset command. Read the
confirmation before proceeding.

## Offline / no-ROM standalone reviewer path

This path is for a reviewer who receives metadata and reviewed references, not the
owner's private prepared workspace.

1. From the extracted application bundle, launch the standalone window:

   ```powershell
   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\scripts\Open-DqixResearchWindow.ps1
   ```

   Do not use the ordinary texture-viewer launcher for a metadata-only review; it
   expects prepared data.

2. Create a project with a short **Portable root** and a descriptive **Project name**,
   then **New project**.

3. In **Import / export**, set **Import JSON path** to the packet's
   `research-export.json`, choose **Preview import**, resolve any conflict rows, choose
   **Apply reviewed import**, then **Save research**.

4. In **Proposals and local review**, inspect each proposal's name, rationale, author,
   state and source pin. Select the proposal and read **Evidence and local review
   history**; `Reviewed`, `Hypothesis` and `Build validation` are separate facts.

5. Add your own review: **Reviewer**, **Review rationale**, **Review selected proposal
   locally**, then **Save research**. Your review is a new local record with your
   identity and timestamp; it is not independent human acceptance of the whole packet.

6. On **Import / export**, export a fresh **Export metadata report** and return the
   JSON. Note anything you could not verify without the private prepared workspace.

7. If a reviewed `reference-index.json` is supplied, run the read-only CLI shown near
   the top of this guide. A successful command is not proof that every pin matches;
   inspect every status and reason.

Limits of this path:

- no ROM, no game bytes, no extracted resources, no prepared data;
- the reviewer cannot re-observe the original resource chain or prove semantic names;
- the fixed numeric record 2 source pilot is unavailable in the standalone window;
- the flat public bundle does not promise a default nested citation index;
- a returned local review is not upstream acceptance, build validation or certified
  proof.

## What Guided help never does

- It does not approve a proposal or acknowledge a manual reference.
- It does not choose a texture, source citation or citation index.
- It does not rename code or change a schema.
- It does not hide uncertainty or turn a citation into proof.
- It does not save, export, import, review or recover anything.

## Troubleshooting

| What you see | What to do |
| --- | --- |
| **Create hypothesis proposal** is disabled | Open a writable project and select an asset. Pending recovery and read-only projects block editing. |
| A message about a manual hypothesis | Check **Manual reference: user hypothesis, NOT verified proof** only when you really have a manual reference; it stays a hypothesis. |
| **Save research** is disabled | The project may be read-only or pending recovery. Use **Recover saved research** only when recovery is actually reported. |
| Citation check says unavailable | No index is configured, or the flat bundle lacks the default nested index. Use an explicitly supplied reviewed index with the CLI. |
| Import says unresolved conflicts | Set **Explicit decision** for every row; nothing is applied until all conflicts have a choice. |
| No review details after reopen | Select the stored proposal row and confirm you reopened the same project directory. The details are in **Evidence and local review history**, not only the `Reviewed` column. |
| Actions seem below the fold at minimum size | Scroll the editor column. Guided help does not collapse required actions or fields. |

## Evidence and limits for this guide

- Controls and labels described here are the current `DqixResearchPanel` surface,
  including the optional **Guided help** panel and the selected-review summary.
- `Test-DqixResearchGuidance.ps1` uses synthetic metadata-only projects to check that
  help is discoverable, keyboard reachable, does not mutate store/draft/pin/selection,
  explains the required boundaries, and that a saved local review's reviewer,
  rationale and timestamp are visible after close/reopen and row selection.
- Existing research window, review-correction, end-to-end workflow and research
  navigation suites are also targeted during integration.
- This is not real-ROM, prepared-workspace, build, clean-room, physical-DPI or
  screen-reader acceptance. It does not prove game semantics or upstream naming
  acceptance, and it does not promise a default nested citation index in the flat
  public bundle.
