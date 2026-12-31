# Map Apicula conversion cache

Map conversion output is stored under `<workspace>\VIEWER_USER_DATA\map-conversion-cache-v2`.
It is derived workspace data: it is never written into the repository, ROM folder, or prepared
ROM files. To clear it, close the app and delete that one `map-conversion-cache-v2` directory.

The cache has a 128 MiB steady-state budget, a 128-entry limit, and a 16 MiB per-entry limit.
The entry limit retains about six of the measured heavy-map resource sets; the byte budget is
the primary bound. Entries are evicted least-recently-used first. A scene conversion entry stores the complete
Apicula output directory, including the DAE and referenced texture files. Each file has a
length and SHA-256 in the entry manifest. A complete entry is built in a sibling temporary
directory and published with one directory rename; incomplete temporary directories are never
considered hits. The next load removes temporary directories whose writer process has exited.
Failed reads or validation fall back to a fresh conversion.

The schema version is 2. The key includes hashes of the exact NSBMD and converter animation
bytes passed to Apicula, the converter executable SHA-256 and pinned version, the canonical
argument sequence, and the schema version. A change in any key component creates a miss.
