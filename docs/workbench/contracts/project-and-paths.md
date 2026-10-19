# Contract: project and paths

## 1. Portable root

- A portable root is a directory chosen by the user (default: the application's
  own directory). It contains:
  - `app/` — application versions (read-only to projects).
  - `mode.json` — mode marker (`portable` boolean + version).
  - `settings.json` — app settings.
  - `reference-index/` — redistributable reference index (I1).
  - `projects/` — project folders.
  - `diagnostics/` — local logs (never exported by default).
- Persistent state defaults here. No LocalAppData, registry, or developer
  checkout is used in normal operation.

## 2. Project layout

A project is a directory under `<root>/projects/<project-id>/` containing:

- `project.json` — identity and metadata (schema-versioned).
- `research/` — durable research/selections/changes (versioned).
- `generated/` — disposable cache/index data.
- `outputs/` — supported exports.
- `rom/` (optional) — owned ROM copy, only with explicit consent.

Deleting `generated/` never deletes research or edits.

## 3. project.json fields

```
{
  "schemaVersion": int,            // see version-policy.md
  "projectId": string (uuid),
  "displayName": string,
  "createdAt": iso8601,
  "updatedAt": iso8601,
  "portableRootRelative": bool,    // paths stored relative to root
  "romSource": RomSource | null,
  "decompReference": DecompReference | null
}
```

## 4. RomSource

```
{
  "kind": "external-link" | "owned-copy",
  "relativePath": string,          // relative to project root; never rooted/absolute
  "fullHash": string (sha256 of full ROM),
  "sizeBytes": int,
  "connected": bool
}
```

- Identity uses full ROM hash. Shortened folder names never establish identity.
- External sources may be linked; disconnected sources report `connected=false`
  and expose a reconnect UI.

## 5. Source identity (nested)

```
ContainerId -> MemberId -> SubresourceId -> Hash
```

Display names are not keys. Missing source states distinguish:
- `cached-browsing` — readable cached browsing available.
- `preview-unavailable` — previews require original bytes.
- `operation-requires-source` — operation needs original bytes.

Reconnection revalidates the source by full hash.

## 6. DecompReference

```
{
  "repository": string,
  "commit": string (full sha),
  "region": string,
  "immutableUrl": string
}
```

Addresses are revision-bound; upstream changes mark references stale, never
silently remap.

## 7. Path containment rules

- Persist paths relative to an explicit portable/project root wherever possible.
- Never depend on CWD or drive letter.
- Reject traversal (`..`), rooted/absolute paths in portable-relative fields,
  and link/reparse escapes from managed output roots.
- Do not weaken existing protected-input or containment checks.
- External sources are resolved explicitly; reconnect revalidates.