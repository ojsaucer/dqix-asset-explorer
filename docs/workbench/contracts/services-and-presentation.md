# Contract: services and presentation

## 1. BrowserEntry

```
{
  "id": string (stable identity),
  "displayLabel": string,
  "capabilities": string[],
  "unavailableReason": string | null,
  "previewRecipe": string | null,
  "relationships": string[] (edge ids)
}
```

Preserve native vs derived distinctions.

## 2. BackgroundJob

```
{
  "jobId": string,
  "stage": string,
  "progress": number | null,   // null = indeterminate
  "cancellable": bool,
  "result": any | null,
  "failure": StructuredFailure | null,
  "generation": int             // stale-result guard
}
```

UI updates use dispatch and stale-result generation guards. Pause inactive
previews; reject stale background results.

## 3. Diagnostics envelope (see diagnostics.md)

Stage/error IDs, nested causes, no game bytes. Opt-in, previewable, allowlisted
export, redacts personal paths by default. Detailed local logs distinct from
exports.

## 4. Performance budget shape

```
{
  "metric": string,
  "condition": string,
  "budget": number,
  "unit": string,
  "measured": number | null
}
```

Budgets: cold/warm startup, first useful results, query latency, preview
latency, UI heartbeat, peak memory, cache growth, external-drive I/O. Numeric
values set after baseline measurement (Gate G0).