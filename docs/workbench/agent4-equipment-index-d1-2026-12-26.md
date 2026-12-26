# Agent 4 D1 review for generator 1.2

## Decision

Accept the seven generator 1.2 expectations in
[Verify-Agent4EquipmentItemIndex.py](../../tests/agent4/Verify-Agent4EquipmentItemIndex.py).
The change comes from [66cd4f9](https://gitlab.com/ojsauce-group2/dqix-asset-explorer/-/commit/66cd4f9eb1ceacaafe45f74465f83bfdc69a952c),
which added section 6 metadata and fixed material binding handling.
The later section 7 conversions had no part in these deltas.

| Expectation | 1.1 at 6b566f9 | 1.2 at 656c161 | Causing commit |
| --- | ---: | ---: | --- |
| Generator version | 1.1 | 1.2 | 66cd4f9 |
| Source fingerprint prefix | bf8848e2 | 90c42a7c | 66cd4f9 |
| Index bytes | 37,160,931 | 40,690,029 | 66cd4f9 |
| Manifest bytes | 95,235 | 162,741 | 66cd4f9 |
| Equipment entities with unresolved relationships | 246 | 244 | 66cd4f9 |
| Item entities with unresolved relationships | 480 | 478 | 66cd4f9 |
| Manifest equipment and item unresolved entries | 480 | 478 | 66cd4f9 |

## Reproduction and identity

I exported release `656c1616d7540b054143a20b0d5aea74c74bd031` and the generator and
helper sources at `6b566f9`, the parent of `66cd4f9`. I ran each export's
[Build-DqixSemanticIndex.ps1](../../scripts/Build-DqixSemanticIndex.ps1) in a separate
Windows PowerShell 5.1 process with the same accepted workspace
`a5bbe96f69256d97/b-0cf8eb52468f`, the same `inv-run1` inventory and separate temporary
output directories. The workspace index was left in place. The only changed sources
used by that build were [DqixSemanticIndexGenerator.cs](../../src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs)
and [DqixSemanticEquipmentItems.cs](../../src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs).
Both match the versions at `66cd4f9`.

All 18 input paths and hashes, the ROM identity and schema 1 stayed identical. I recomputed
the SHA-256 over the schema, generator name, ROM hash and ordered input path/hash pairs
and checked it against both manifest and state. Only the generator name changed in that input.

| Generator | Manifest SourceFingerprint |
| --- | --- |
| 1.1 | `bf8848e2a74edbf34a08639b7e4a89203c2ab2c73ce708f498091b60b6a14e3d` |
| 1.2 | `90c42a7cf3529b884dce7f2d46e6a20cdc1372cc71261d78a7f3ee2555634248` |

Each index's length and SHA-256 matched its manifest, and its hash matched state.
The fresh 1.2 index and manifest matched the accepted copies as parsed JSON after excluding
only the two GeneratedUtc values and the timestamp-dependent manifest Output.SHA256.
The verifier keeps the existing eight-character prefix check.

## Two corrected models

The 1.1 error on each affected entity was a material binding parse failure saying
the native display name needed exactly sixteen bytes. The generator attempted to
format a missing name on material 0. The [1.2 reader](../../src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs#L1073)
retains the reason for the absent binding and continues counting references on other materials.

I used the Agent 4 Python GPC reader to decode the two archive members, matched their SHA-256
values to the inventory and independently read the BMD0 material dictionaries, texture and
palette index lists and TEX0 names. The texture and palette lists agreed in both models.

| Equipment and item ID | Archive member | Inventory ID | Material references | Binding counts in both entity types |
| --- | --- | --- | --- | --- |
| 13028 | menu d_b028.nsbmd | fat:6450!955 | d_b028_00 uses 1 and 3, d_b028_01 uses 2 | 0, 0 to 2, 1 |
| 20812 | field p_w812.nsbmd | fat:6449!1283 | p_w812_00 uses 1 | 0 to 1 |

Material 0 was absent from both lists in each model. The resource and relationship
arrays changed only in the binding counts for these textures on the four entity rows.
Targets, names and inferred confidence stayed intact. No texture was attributed to
material 0. Each of the four rows lost only its single parse error.
The manifest lists one record per definition and uses the equipment ID for equipment
definitions, so only `equipment:13028` and `equipment:20812` left that list.
No new unresolved IDs appeared. All retained reasons kept their original text as a
prefix, including the 386 entity rows with expanded explanations.

## Byte reconciliation

I compared all 2,560 entities by ID and measured the compact UTF-8 JSON differences
including keys and separators. All 438 monster entities were unchanged. Equipment
metadata grew by 1,705,278 bytes and item metadata by 1,823,820 bytes. Binding counts
changed between single digits and contributed zero bytes.

| Index change | Bytes |
| --- | ---: |
| 13 new metadata keys on each of 2,122 equipment and item entities, including technical filename, raw usage word, status and confidence | +1,207,094 |
| CharacterRestrictions populated on 1,888 entities | +1,467,024 |
| VocationCompatibility populated on 1,262 entities | +732,686 |
| UnresolvedRelationships explanations and four removed errors, net | +122,294 |
| **Index growth** | **+3,529,098** |

For the manifest I counted the added JSON block including its leading comma and
the changed or removed unresolved lines including delimiters. The other changes
to counts, hashes, version, timestamp and byte fields retained their widths.

| Manifest change | Bytes |
| --- | ---: |
| NewFields and Section6Metadata | +6,259 |
| Expanded icon and model explanations on 194 retained entries | +61,530 |
| Two removed material binding failures | -283 |
| **Manifest growth** | **+67,506** |

Both sums match the file lengths exactly. No product changes or regenerated assets
are included in the QA change.

## Rerun on 656c161

All eight processes exited 0. All results are headless. No checks were skipped.

| Verifier | Passed | Failed | Input |
| --- | ---: | ---: | --- |
| Container | 369 | 0 | Accepted workspace and inventory |
| BEFF | 26,446 | 0 | Accepted workspace and inventory |
| Minimap | 30 | 0 | Accepted workspace and inventory |
| Equipment and item index | 73 | 0 | Fresh 1.2 output, raw workspace tables, archives and inventory |
| Thumbnail page | 38 | 0 | Accepted index with controlled resolvers |
| Thumbnail pixels | 6 | 0 | Real viewer off screen, after startup cache rebuild |
| CI gate audit | 55 | 0 | Release scripts with stub suites and synthetic Git histories |
| Review regressions | 12 | 0 | Synthetic inputs and source contracts |

The audit exercises gate behavior with controlled inputs. These are local results,
separate from release pipeline 3250560096. No GUI inspection, executable build or release
merge was part of this review. The later remote head d9a280b adds only a changelog.
