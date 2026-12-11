# Four V1.0 limits for the owner to decide

Agent 04, 2026-12-11. Branch `csharp-migration`.
**Nothing below is waived or approved.** Each item stays an open task until the owner answers it.
Numbers are measured; cost and loss are estimates and say so.

---

## Limit 1 - 4,510 models whose texture cannot be bound

**What is refused.** 13,114 model occurrences exist. 4,210 export as glTF; 1,367 of those carry a
texture. 4,510 models have no material record at all, and 1,844 textures that belong to them are only
bound later or not at all. The export still writes geometry; it cannot name or attach the texture, so
those models deliver as untextured geometry, never as a faithful textured export.

**Why the current evidence cannot resolve it.** The material record we read does not exist in those
files, and the patch that would name the texture lives in code we have not proved: the pairing
dictionary or the runtime loader path in the game binary. A guess from the file name is exactly the
fabrication the directive forbids, so we stop at "no material record".

**What a fix would cost.** One focused research cycle: locate the runtime loader that binds a model to
a texture, prove it on two or three of the 4,510, then write the fallback binder and re-run the model
corpus. Estimate 3 to 5 working days, plus a full model corpus run (13,114 files).

**What the user loses if it stays open.** About one third of all models preview and export without
their texture. Blender import still works, but the user must find the texture by hand.

---

## Limit 2 - 30,993 files with no family (21,734 unique contents)

**What is unidentified.** Of 79,695 files in the ROM population, 30,993 are unidentified: 21,734
unique contents. The largest signature groups are `0x01000000` (6,586 files), `0x02000000` (3,762),
`0x04000000` (1,979), `0x03000000` (1,930), `NARC` (1,195) and `0x06000000` (1,119). Every one is
listed, hex-viewable and exportable byte for byte; none has an interpreted preview.

**Why the current evidence cannot resolve it.** We have no reader and no proved structure for these
signatures. The `NARC` group is a real lead: those are containers we can open by signature but the
census counts them as unidentified because the family rule did not classify them, so a rule fix, not
new reverse engineering, may recover about 1,195 files. The rest need decompilation or a published
format source before any name is honest.

**What a fix would cost.** The `NARC` rule fix is small: half a day plus a census rerun. The other
26,000 files need family-by-family research: estimate 10 to 20 working days, and some will stay
unknown. The rewritten per-resource census (open task L7) is needed first, or any number we publish
will not reconcile.

**What the user loses if it stays open.** Nearly 39% of the population is browsable and extractable
but not understood. The product can truthfully say "unknown, bytes safe", not "complete".

---

## Limit 3 - about 1,900 sound-effect sequence entries

**What is not exercised.** The retail SDATs hold SSAR sequence archives. The record counts are decoded:
819 used records in `se_norm`, 1,081 used in `se_btl` (1,900 used in total), 812 and 2,513 unused, and
no `SSBR` in the retail SDATs. Music is proved: 82 sequences, 82 banks, 59 wave archives, 723 samples;
sequence 1 rendered 8,809 notes and 8,792 voices to an 88,931,982 B WAV in 1,356,990 ms, with 17
unresolved notes. The 1,900 sound-effect entries have counts and structure but no play, no WAV and no
MIDI export proved, and the shared sequence pools are not reconciled with them.

**Why the current evidence cannot resolve it.** The entries point into shared sequence and bank pools.
A count is not a decode: we have not run the renderer on those entries, and we do not know how many
resolve to a full instrument set. Proving them needs the same reader with a new entry path.

**What a fix would cost.** Estimate 2 to 4 working days: bind the SSAR entries to their sequences and
banks, render a sample of at least 100, export WAV and MIDI, count refusals by reason, and add a
rom-free suite with a synthetic SSAR.

**What the user loses if it stays open.** About 1,900 short sound effects (menu, battle, UI) cannot be
previewed or exported as audio, while music can. The Audio viewer shows the counts but not the sound.

---

## Limit 4 - the clean-room run that acceptance needs

**What is not run.** A fresh preparation from a clean ROM, every section opened, as release
acceptance (dossier D21). The ROM-free gate proves the code paths; it does not prove the product on a
clean machine with a real ROM.

**Why the current evidence cannot resolve it.** It needs two things we do not have in this chat: the
owner's ROM file and the owner's explicit approval to start a 20 to 40 minute preparation that writes
a new workspace.

**What a fix would cost.** One preparation run of 20 to 40 minutes, then a manual pass through every
viewer (about 30 to 45 minutes of clicking), on a machine with the ROM and with 62 GB free. No code
change is expected; defects found would be new tasks.

**What the user loses if it stays open.** V1.0 cannot be certified. Everything else can be green and
the product still ships untested on the one path a new user takes first.

---

## What the owner is asked to do

For each limit: approve it as a V1.0 limit, or keep it as a blocker. Any answer other than "approve"
leaves the task open in the ledger.
