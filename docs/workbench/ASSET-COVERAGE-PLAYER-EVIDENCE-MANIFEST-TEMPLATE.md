# Player assembly evidence manifest template

The following is a metadata-only template. Values are placeholders and must not
be treated as game-semantic proof.

```json
{
  "schemaVersion": 1,
  "manifestId": "",
  "sourceHash": "",
  "provenance": "inferred",
  "confidence": "unknown",
  "parts": [
    {
      "partId": "",
      "sourceHash": "",
      "archive": "chara_pc.gp2",
      "skeletonId": "",
      "slot": "",
      "status": "unknown",
      "confidence": "unknown",
      "detail": ""
    }
  ],
  "compatibility": [
    {
      "sourceSkeletonId": "",
      "targetSkeletonId": "",
      "compatible": false,
      "reason": "",
      "confidence": "unknown"
    }
  ],
  "candidateSlots": {},
  "explicitSelections": []
}
```

Allowed evidence labels are `proven`, `inferred`, `candidate`, and `unknown`.
Part acceptance requires skeleton compatibility and explicit transforms. A slot
mapping remains candidate until runtime tables or equivalent evidence support it.
