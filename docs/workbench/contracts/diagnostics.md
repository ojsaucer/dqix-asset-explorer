# Contract: diagnostics service (R1)

## 1. Purpose

Capture startup, compilation, dependency, preparation-child stdout/stderr, and
runtime failures. Provide `Open logs`, `Copy summary`, and `Export report` UI.
Redact paths/usernames; exclude ROM bytes, extracted text, images, secrets,
arbitrary attachments. Keep detailed local logs distinct from exports.

## 2. Error record shape

```
{
  "errorId": string (uuid),
  "stage": string,            // see stage ids below
  "timestamp": iso8601,
  "message": string,
  "nested": [ { "stage", "message", "detail" } ],
  "logPath": string (relative to portable root),
  "redactedSummary": string
}
```

## 3. Stage ids

`launcher`, `dependency-check`, `startup-script`, `compilation`, `viewer-startup`,
`preparation`, `runtime`, `export`, `migration`.

## 4. Redaction rules

- Replace absolute user paths with `<path>` and usernames with `<user>`.
- Never serialize game bytes, extracted text, images, environment secrets,
  arbitrary attachments.
- Detailed local logs may include full paths (local only); exports use redacted.

## 5. Export report

- Opt-in, previewable, allowlisted fields only.
- Contains stage, error IDs, nested causes, redacted paths, app version,
  timestamps. No game data.

## 6. Fallback

- If UI cannot initialize, launcher prints a minimal message with log path.
- Log location must be discoverable even before UI.