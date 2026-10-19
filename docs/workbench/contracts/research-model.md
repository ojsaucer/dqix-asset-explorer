# Contract: research model

## 1. CodeReference

```
{
  "repository": string,
  "commit": string (full sha),
  "region": string,
  "module": string,          // module/overlay
  "address": string,         // revision-bound
  "symbol": string | null,   // current symbol/path
  "contentFingerprint": string | null
}
```

Addresses are revision-bound; upstream changes mark stale or suggest candidates;
never silently remap by name or address.

## 2. Entities

Asset, GameContext, CodeLocation, Structure, Field, Claim, Evidence, Proposal,
ReviewEvent. Asset names and code names remain distinct.

## 3. Relationship (edge)

```
{
  "id": string,
  "from": string (entity id),
  "to": string (entity id),
  "kind": "containment" | "reference" | "loading" | "texture-provision" | "observation",
  "provenance": string,
  "uncertainty": "verified" | "supported" | "hypothesis",
  "sourcePin": CodeReference | null
}
```

No substring match is promoted to a verified per-asset connection. Each edge
carries provenance and uncertainty.

## 4. Claim states

`Hypothesis | Supported | Reviewed | Rejected | Superseded`.

Record author, reviewer, timestamps, rationale, review history. `Reviewed` means
locally reviewed, not accepted upstream. Build validation has separate status
and scope.

## 5. FieldProposal

```
{
  "id": string,
  "parentType": string,
  "offset": int | null,
  "bitRange": { "start": int, "length": int } | null,
  "proposedName": string,
  "rationale": string,
  "claimState": ClaimState,
  "codeReference": CodeReference
}
```

## 6. Exchange (metadata-only)

- Versioned metadata-only package with stable record IDs.
- Duplicate detection; explicit conflict resolution.
- Bounded parsing (size/depth limits), schema checks, safe links, path
  containment.
- No game images or bytes in default exports.
- No silent overwrite.