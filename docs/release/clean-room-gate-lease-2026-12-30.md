# Clean-room gate-lease fix (2026-12-30)

## Defect

`scripts/Test-DqixReleaseSafety.ps1` passed 145 checks alone with the lock free, but failed
inside the ROM-free gate. `scripts/Test-DqixCleanRoom.ps1` takes the shared `gate` lease at
its start. The gate suite runs as a child process of the gate, and the gate already holds
that lease, so the clean-room call was refused by its own ancestor. The refusal replaced the
expected `fresh` rejection.

## Fix

- `ci/Invoke-DqixExclusive.ps1`: `Enter-DqixExclusive` gains the opt-in switch
  `-AcceptEnclosingGateLease`. When the lock is held, the caller is accepted only when all
  of these are true:
  - the caller asked for the `gate` lock name and passed the switch;
  - the holder record names `gate` on this machine;
  - the holder process id is a live ancestor of the calling process.
  The accepted lease is inherited (`Inherited=$true`, `Stream=$null`), so
  `Exit-DqixExclusive` does not delete the ancestor's lock or release its handle. Every
  other holder, every other lock name and every non-descendant caller is refused with the
  same message as before.
- `scripts/Test-DqixCleanRoom.ps1`: passes `-AcceptEnclosingGateLease` to its gate lease.
  The `Assert-DqixFreshOutput` check and all later checks are unchanged. The child
  preparation still uses `-SkipExclusiveLock` only while the clean-room holds the gate lease.
- `tests/agent4/Test-DqixExclusiveLock.ps1`: adds checks for the descendant acceptance, the
  gate-name limit, and the refusal of a non-descendant caller while a foreign gate lease is
  held. 17 checks pass.

## Proofs

All proofs used a private temporary lock directory, so no machine lock was taken and Agent 1
was not disturbed. `J:\dqix-locks` had no lock file before, during or after the proofs.

1. Alone, lock free:
   `J:\dqix-agent4-lease-proof-2026-12-30\logs\proof-a-lock-free.log`
   exit 0, `PASS: 145 release/path/discovery checks.`
   SHA-256 `86596ba8f75a78f4bbb3348113d324e5ff359dd6a17fdc20d305fd8ab61f4156`
2. Same check while an ancestor process holds the `gate` lease:
   `J:\dqix-agent4-lease-proof-2026-12-30\logs\proof-b-enclosing-gate.log` (wrapper exit 0)
   and `proof-b-holder-child.txt` (child exit 0, 145 checks).
   SHA-256 `251fbb25ae36dfceb50b01d3464b73b406b1f66d7aed5def656d82f579fbd4fc`
   SHA-256 `ea4b8eef304df4cfc883fc6161b04166a84e6c97758ca97e8f5b6a5264da0679`
3. Foreign `gate` holder in a separate process, caller is not its descendant:
   `J:\dqix-agent4-lease-proof-2026-12-30\logs\proof-c-foreign-holder.log`
   the clean-room call is refused with `DQIX exclusive operation 'gate' refused ... held by
   operation 'gate' for 'foreign gate lease'`, so the check fails as before (exit 1) and the
   `fresh` rejection is not reached.
   SHA-256 `17603ba000b9501b4eba0ecfe540039b03dbbceb8209df67118741bd6c741718`

## Not run

No full gate was run in this turn. The fix still needs a full ROM-free gate run on the
integration head to confirm `Test-DqixReleaseSafety.ps1` passes inside the gate.
