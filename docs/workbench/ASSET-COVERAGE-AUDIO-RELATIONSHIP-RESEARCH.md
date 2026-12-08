# Audio relationship research (SDAT containers)

Status: research only. No synthesis, decoding, or filename-based relationship guessing is authorized.

## Scope

This document records what is known and unknown about SDAT containers and their
sequence/bank/sample relationships. It is not an implementation plan and does not
authorize playback, synthesis, or semantic naming.

## Recognized signatures

The audio inventory recognizes these native signatures:

- Containers: `SDAT`
- Members: `STRM`, `SWAV`, `SWAR`, `SSEQ`, `SSAR`, `SSBR`, `SBNK`
- Standalone: `WAV`, `OGG`

Recognition is signature-based only. A recognized signature does not imply
decodability, direct playability, or any relationship to other resources.

## Known facts

- SDAT is a container signature encountered in the asset set.
- SDAT members are individually signature-tagged (`SSEQ`, `SBNK`, `SWAV`, etc.).
- The inventory schema can represent container, direct-playability flags,
  sequence/bank/sample classification, related resources, preview status, reason
  code, detail, provenance, and confidence.
- WAV (uncompressed PCM) is the only format with an approved bounded playback
  slice; all SDAT-member formats remain metadata-only.
- Pause is unsupported; playback reports deterministic failures.

## Unknowns

- Whether a given SDAT file's internal table of contents maps member IDs to
  offsets; the on-disk layout beyond the four-byte signature is not documented
  here.
- Which `SSEQ` sequences reference which `SBNK` banks and which `SWAV`/`SWAR`
  samples.
- Whether banks are self-contained or share samples across containers.
- Whether `STRM` streams are standalone playable or container-dependent.
- Whether `SSAR`/`SSBR` are sequence archives or bank archives.
- Any runtime or game-state rule that selects a bank for a sequence.
- Any filename-to-semantics mapping.

## Required evidence before any relationship claim

A relationship claim requires at least one of:

1. A documented, reproducible parse of the container header and member table,
   with offsets and sizes verified against source hashes.
2. A captured runtime trace or decompilation reference showing the sequence-to-bank
   or bank-to-sample binding, with the relevant code path identified.
3. An explicit user selection recorded as `user-selected`, with source hashes.

Each claim must be labelled `inferred`, `candidate`, or `user-selected` and must
carry provenance and confidence. Signature presence alone is insufficient.

## Explicitly not authorized

- Synthesizing audio from sequences and banks.
- Guessing instrument, sequence, bank, or sample relationships from filenames.
- Assigning semantic names from visual or auditory appearance.
- Treating archive membership or filename similarity as proof.
- Any ROM writing, replacement, export, or game-state mutation.

## Next step

Relationship research: obtain container-layout and binding evidence. Until then,
all SDAT-member rows remain metadata-only with reason code `metadata-only`.
