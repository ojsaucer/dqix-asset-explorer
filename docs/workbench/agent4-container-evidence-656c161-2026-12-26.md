# Agent 4 acceptance review for 656c161, 2026-12-26

The release under review was `656c1616d7540b054143a20b0d5aea74c74bd031`.
The existing QA branch incorporated it at `c7164e5`. The product sources match the release.
GitLab [pipeline 3250560096](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/pipelines/3250560096)
and [gate job 19329442548](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/jobs/19329442548)
both succeeded. The GitLab test report recorded 141 passed, 12 skipped and 0 failed.
That pipeline predates the Agent 4 change below.

## Workspace completeness

[The container verifier](../../tests/agent4/Verify-DqixContainerIndependent.ps1)
checks the canonical inventory SHA-256, then calls
[Agent 3's verifier](../../tests/agent3/Verify-DqixUnpackedFileCount.ps1)
with the workspace and inventory before loading any sample. The check compares the
unique paths from workspace rows with the unpacked files, excluding .svn directories.
It checks membership. The separate header, member and sample hash checks still apply.

- Accepted workspace `a5bbe96f69256d97/b-0cf8eb52468f`, inventory `inv-run1`.
  The container verifier exited 0 with 7,521 expected and 7,521 actual files, 0 missing and 0 extra.
  The 104,031 inventory rows yielded 5,928 candidate paths, with 5,797 common and 131 rare.
  Both panel counts matched. The scan matched the expected format at every path, including
  the NARC files with a .pac extension and the prefixed GPC1 files.
- Negative control using the same verifier and canonical inventory. In a separate temporary
  UNPACKED tree, create empty placeholders for all accepted paths except
  `data/data/ani/obj_minimap.NCGR`. This keeps every candidate path. The process exited 1
  before reading file contents and reported `expected=7521 actual=7520 missing=1 extra=0`,
  `evidence=inventory` and `first_missing=data/data/ani/obj_minimap.NCGR`.

## NCGR fixture evidence

Commit `987ee76` changed only the mapping field in
[New-NcgrFixture](../../scripts/Test-DqixAllFilesPage.ps1#L1595) and
[BuildNcgr](../../tests/ui/DqixViewerFixProbe.cs#L152). Both write a little-endian
32-bit word immediately after pixel format 3 in the RAHC block.

I matched inventory NCGR paths to the prepared TEXTURE_2D catalog, verified length and
SHA-256 for every member and read the RGCN header and RAHC fields independently in Python.
All 224 rows had pixel format 3. The mapping field at RAHC + 16 (file offset 0x20)
held `0x10` in 214 rows (188 distinct hashes), including `fat:1404`, `fat:1447`,
`fat:1452` and `fat:102!0!0`. The other 10 rows (10 distinct hashes) used
`0x200010`, including `fat:1395!0!1`.
The observed mode 0 value fits the single-tile fixtures. Mode 2 uses a different tile stride.

## Independent results

All local checks ran headlessly. No screen inspection or executable build was performed.

| Check | Passed | Failed | Input |
| --- | ---: | ---: | --- |
| Container | 369 | 0 | Accepted workspace and pinned inventory |
| BEFF | 26,446 | 0 | Same workspace and inventory |
| Minimap | 30 | 0 | Same workspace and inventory |
| Equipment and item index | 66 | 7 | Accepted semantic index, raw tables and inventory |
| Thumbnail page | 38 | 0 | Real index with controlled resolvers |
| Thumbnail pixels | 6 | 0 | Real off-screen viewer, inventory and workspace |
| CI gate audit | 55 | 0 | Release archive with stub suites and controlled Git histories |
| Review regressions | 12 | 0 | Release archive with synthetic and source contract checks |

The viewer reported a stale startup cache and rebuilt it. On first tab open,
`equipment:20024` had a tile and no error. All six sampled model tiles matched
the existing preview path byte for byte.

[The index verifier](../../tests/agent4/Verify-Agent4EquipmentItemIndex.py#L196)
exited 1. It expects generator 1.1. The installed index and
[the release generator](../../src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs#L16)
both identify 1.2. The seven mismatches are below. The 1.1 assertions remain unchanged.

| Field | Expected | Observed |
| --- | --- | --- |
| Generator | 1.1 | 1.2 |
| Index bytes | 37,160,931 | 40,690,029 |
| Source fingerprint prefix | bf8848e2 | 90c42a7c |
| Manifest bytes | 95,235 | 162,741 |
| Equipment with unresolved relations | 246 | 244 |
| Items with unresolved relations | 480 | 478 |
| Manifest unresolved entries | 480 | 478 |

The version change explains why the old baseline needs review. Independently verify
the changed relations before accepting a replacement baseline.
