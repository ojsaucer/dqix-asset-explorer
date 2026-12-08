# Asset coverage: one-item runtime validation plan

Date: 2026-10-22

## Purpose and boundaries

This is a read-only DeSmuME/Ghidra procedure for proving what changes when one
equipment item is changed. It is not an implementation recipe. Do not patch the
ROM, save, assets, or application. Use the USA ROM/build and record its exact
SHA-256. A numeric object offset is evidence of a runtime role, not by itself
proof that an item is weapon, armor, foot, hand, or another semantic slot.

The first pass should use one known weapon and one known shield, then repeat for
each unresolved candidate. Keep a clean save/state, fixed party order, fixed
camera, fixed map/menu path, and one changed item per comparison.

## Addresses and static preparation

1. In Ghidra, import the exact USA ARM9/overlay set with the matching dsd/dsd-
   ghidra configuration. Confirm the image/overlay load addresses before using
   addresses below; do not silently apply a relocation.
2. Label or bookmark:
   - `0x021b38c8`: Overlay 17 resource/object load path (`func_ov017_021b38c8`).
   - `0x02072e94`: resource path builder (`func_02072e94`).
   - `0x020e6d74`: eight `(appearanceIndex, recordIndex)` byte pairs:
     `(0,0),(1,1),(4,5),(5,6),(6,7),(7,8),(8,9),(0,0)`.
   - `0x020f2a30` / `0x020f2a38`: item NAT and item GP2 pointers.
3. At each function, identify the prologue, return instruction, caller, and
   argument registers in the actual build. Treat `r0-r3` as hypotheses until
   the decompiler/call site confirms them; do not assume a C signature from a
   register value alone.
4. Annotate the proven party-object formula from `BuildOffsetTable02072e34`:
   for party index `n`, relevant indices are `12*n+0x13` (base/shadow),
   `+0x14` (weapon), `+0x15` (shield), `+0x1b` (head), `+0x1c` (accessory),
   and `+0x1d` (extra). The other table entries remain unlabeled.

## DeSmuME setup

1. Open the pinned USA ROM in DeSmuME 0.9.13. Enable the ARM9 debugger and
   Lua console/script support. Disable cheats, frame advance side effects,
   turbo, and audio if they change timing. Save a state immediately before
   entering the reproducible equipment screen/refresh action.
2. Set execution breakpoints at `0x021b38c8` and `0x02072e94`. If overlay
   loading makes the first address unavailable, break after Overlay 17 is
   resident and verify the mapped address in the debugger. Break on both
   entry and return for the first item; later runs may use only the relevant
   entry breakpoint plus a watch/logging script.
3. Use a distinct run ID for each capture. Never edit memory to force an item;
   select the item through the normal game UI or load a separately documented
   pre-existing state. Record ROM hash, emulator version, state hash, date,
   frame number, and party member index before running.

## One-item experiment

For each item, produce paired runs:

1. **Before:** load the clean state, refresh/open the equipment view, and let
   the same model settle for a fixed number of frames. Capture the screen,
   debugger register/memory snapshot, breakpoint trace, and loaded resources.
2. **Change:** change exactly one item ID in the UI (or use a documented save
   whose sole delta is that item), leave all other party/equipment fields
   unchanged, and repeat the identical refresh/action.
3. **After:** capture at the same logical event and frame offset. If the game
   does not load a resource, capture the failed path and error/return status;
   absence is evidence, not a successful empty model.
4. Repeat the pair once from a reloaded state. A result that occurs only once
   is `unstable`, not a semantic classification.

## Breakpoint observations

At `0x02072e94`, record on entry and return:

- frame, PC, LR, `r0-r3`, SP, and the caller address;
- all pointer arguments as both address and bounded hex/string dump;
- the completed path, expected format `p_%c%03d%s%s.%s`;
- kind/category inputs, numeric item key, optional suffix fields, and return
  value/error indication;
- the archive/member lookup result and native type (`nsbmd`, `nsbtx`, etc.).

At `0x021b38c8`, record:

- frame, party index, task/object argument(s), `r0-r3`, LR, and return value;
- the object index selected or written, destination pointer, and resource key;
- model/texture load success, failure, or cache hit;
- target parent object and bone index/name if the call reaches attachment;
- a short instruction trace around the call, sufficient to link the path
  builder event to this object load.

Do not infer an object index from a path alone. Correlate the call with the
party index and the object table read/write observed in memory.

## Object-index and memory captures

For party member `n`, calculate and inspect at minimum:

```text
base/shadow = 12*n + 0x13
weapon      = 12*n + 0x14
shield      = 12*n + 0x15
head        = 12*n + 0x1b
accessory   = 12*n + 0x1c
extra       = 12*n + 0x1d
```

The labels above are proven runtime object roles where stated; do not extend
them to the remaining offsets. For each index, capture a fixed-size record
before and after (object pointer/ID, enabled/loaded flag, model pointer,
texture pointer, parent pointer, bone/transform pointer, and any nearby item
key/category fields identified by Ghidra). Also capture the relevant appearance
IDs and item-record bytes, but preserve unknown field names as `field+offset`.

Recommended JSONL/log fields:

```text
runId, phase, romSha256, stateSha256, frame, partyIndex,
itemKeyBefore, itemKeyAfter, categoryBefore, categoryAfter,
breakpoint, pc, lr, r0, r1, r2, r3, path, objectIndex,
objectRecordBefore, objectRecordAfter, modelHash, textureHash,
parentIndex, boneIndexOrName, loadStatus, screenshotSha256, notes
```

## Before/after comparison and acceptance

Mark a one-item result `proven-change` only when both repetitions show the same
item-key delta, the same path/object correlation, and a stable model/texture
load outcome. Mark `unchanged` when all relevant records, calls, and pixels
remain equal. Mark `unknown` when the item is not loaded, multiple paths change,
the cache obscures the origin, or object/bone correlation is missing. Mark
`incompatible` only when a deterministic load/attachment failure is observed.

A candidate may be promoted to a semantic slot only if the controlled change
changes the expected object index, resource path, attachment/transform, and
rendered result without unrelated equipment changes. Armor, foot, hand,
accessory, and extra require their own one-item experiments; do not copy the
weapon/shield conclusion to them.

## Automation split

### DeSmuME Lua can automate

- frame counting, run IDs, deterministic pause/resume, and repeated state
  checkpoints (where supported by the installed Lua API);
- reading documented memory ranges and dumping fixed-size object/appearance
  records before/after;
- polling the PC/breakpoint state if the build exposes debugger state to Lua,
  logging frame/party/item values, and taking synchronized screenshots;
- computing SHA-256 for emitted dumps/screenshots if a trusted hashing helper
  is available, or emitting files for an external hash command;
- replaying the same menu-input sequence and writing JSONL records.

Lua must not patch memory, select an item by writing IDs, or claim a breakpoint
argument meaning it cannot observe. Keep raw dumps even when a helper parser
fails.

### Manual Ghidra/DeSmuME debugger work is required

- confirming overlay mapping, function boundaries, calling convention, and
  which register/pointer is the item, kind, object, or return value;
- setting/validating code breakpoints and stepping through the two functions;
- resolving indirect pointers, cache-hit versus fresh-load behavior, and the
  exact object-table write/attachment instruction;
- identifying field offsets, category semantics, bone names, and archive
  member relationships from disassembly plus runtime evidence;
- visually judging the before/after model, texture, attachment, and clipping;
- diagnosing timing-sensitive failures, overlay misses, or a Lua API that
  cannot expose debugger state.

## Evidence package and hashes

Store one directory per candidate, with `before/`, `after/`, and `repeat/`:

```text
rom.sha256
state-before.dsv.sha256
state-after.dsv.sha256
trace.jsonl
memory-before.bin / memory-after.bin
screen-before.png / screen-after.png
resource-paths.txt
manifest.json
```

Hash every file with SHA-256 and put `{relativePath, byteLength, sha256}` in
`manifest.json`; hash the manifest last and record its hash in the review note.
Include tool versions, ROM/state provenance, breakpoint addresses, Lua script
hash, Ghidra project/export hash, and a human-readable conclusion. A report is
not complete if it contains screenshots without raw memory/trace evidence or
hashes.

## Stop conditions and deliverable

Stop and label the run `blocked` if the wrong region/overlay is mapped, the
state is not reproducible, the item changes more than one field, or the path
cannot be tied to an object. Deliver a table of candidates with status,
item-key delta, category, path, object index, model/texture hashes, attachment,
screen hashes, and evidence-manifest hash. Keep unresolved numeric mappings
explicitly unknown; this plan does not authorize automatic equipment semantics.
