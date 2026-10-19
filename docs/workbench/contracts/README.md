# Workbench contracts (Wave 1 C1)

Status: frozen for Wave 1 implementation, 2026-10-18. Conceptual names from the
plan are finalized here at field level. Changes require coordinator approval and
a contract revision note.

## Contents

- `project-and-paths.md` — portable root, project layout, identity, source states,
  path containment.
- `persistence-and-recovery.md` — schema versioning, backups, staged writes,
  locking, crash/disk-full handling.
- `research-model.md` — code references, entities, relationships, claims,
  proposals, exchange.
- `services-and-presentation.md` — browser entries, background jobs, diagnostics
  envelope, performance budget shape.
- `diagnostics.md` — diagnostics service contract (consumed by R1).
- `version-policy.md` — schema version numbering and compatibility.

## Rules

1. Consumers must not invent fields or enum values not listed here.
2. New fields require a contract revision with a migration note.
3. Synthetic fixtures under `tests/workbench/contracts/` are the compatibility
   gate; any contract change must keep them passing or bump fixture versions.
4. Paths are always relative to an explicit root; never CWD or drive letter.