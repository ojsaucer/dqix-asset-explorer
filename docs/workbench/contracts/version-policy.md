# Contract: version policy

- Schema versions are integers starting at 1.
- Breaking change increments major (e.g. 1 -> 2) and requires migration +
  backup.
- Additive change increments minor within same major; old readers ignore unknown
  fields but must not fail.
- `schemaVersion` field is required in every durable JSON.
- App declares `minSupportedSchema` and `maxSupportedSchema`; outside range
  opens read-only or fails clearly.
- Fixtures declare `fixtureVersion`; contract tests check compatibility.