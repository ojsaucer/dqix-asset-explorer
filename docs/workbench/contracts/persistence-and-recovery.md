# Contract: persistence and recovery

## 1. Schema versioning

- Every durable schema has `schemaVersion` (int, monotonic).
- Unknown newer schemas: open read-only or fail clearly; never overwritten by
  an older app.
- Older schemas: migrated with backup first.

## 2. Backup and downgrade

- Back up before migration (copy of whole project or affected files with
  timestamp suffix).
- Retain old-format data so the previous app remains usable.
- Downgrade = reopen retained old project; never write new data with old code.

## 3. Staged writes

- Write to temp file in same directory, flush, then atomic replace where
  supported.
- Maintain a recovery record (`.recovery.json`) listing in-progress operations.
- On startup, detect interrupted writes and offer explicit recovery; never
  silently overwrite the last valid durable save.

## 4. Locking

- Project lock file `project.lock` with PID + timestamp.
- Second instance opening same project: read-only mode or clear error.
- Lock released on clean exit; stale lock detection via PID liveness.

## 5. Failure handling

- Disk-full: fail the operation, preserve last valid state, surface structured
  error.
- Disconnect (external drive removed): mark sources unavailable, keep cached
  browsing where valid, no partial durable write.
- Cancellation: cooperative; partial writes rolled back via recovery record.

## 6. Cache vs durable

- `generated/` is disposable; deleting/regenerating never deletes research.
- Cache keys include source/context/dependency/tool versions.