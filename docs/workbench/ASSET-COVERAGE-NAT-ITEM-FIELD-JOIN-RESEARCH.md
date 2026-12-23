# NAT item-field join research

Date: 2026-10-23. Scope: read-only research and a new-file-only candidate
inspector. No ROM, asset, UI, or existing source file was changed.

## Result

The only item-field claim supported by the reviewed decomp is the lookup
comparator: `FindElementByKey020dedd0` calls `GetField0x18Short`, whose body
reads a **signed 16-bit value at element offset `+0x18`**. In an eight-word,
`0x20`-byte element this is word 6, low halfword. This identifies the field
used by the runtime comparator; it does **not** prove that a raw
`0x3c + n*0x20` NAT slice is already a decoded element or that the field is an
item ID in the user-facing sense.

No NAT category word or model/resource word is decoded. Runtime `kind`, visible
item text, generated paths, and party object indices are retained as observed
candidates only.

## Evidence

| Claim | Status | Evidence |
|---|---|---|
| Element size is eight `unsigned int` values / `0x20` bytes | proven | `src/Combat/Main/FindElementByKey020dedd0.cpp:3-5`; `func_0201099c.cpp:112-114` |
| Lookup compares its argument with element `+0x18` as signed short | proven | `GetField0x18Short.cpp:3-5`; `FindElementByKey020dedd0.cpp:27-49` |
| Generic loader has packed count/flag and variable offset/count copying | proven | `func_020de888.cpp:18-64`; `ComputeOffsetFromFields.cpp:3-15` |
| English input is `itemdt_en.nat`, 101,500 bytes; `0x3c` prefix plus 3,170 structural `0x20` slices | structural/inferred | decoded member hash `23c2ae9a7231cc126cdd81f7bc48e93d60b576f241a8a79df91a6935ab3355f4`; arithmetic recorded in `ASSET-COVERAGE-ITEM-NAT-SLOT-RESEARCH.md` |
| Runtime `+0x18` values and visible item/path rows | observed candidate | `all-equipment-runtime.json`; rows include Rusty Sword `0x4E38` → `p_w024.nsbmd`, Rusty Shield `0x5211` → `p_s009.nsbmd`, and five additional controlled rows |
| Runtime kind is the NAT category | unknown | no reviewed declaration makes that binding |
| A NAT word is the model/resource key | unknown | generated path proves consumption, not the source field |

The generic loader is the reason this work does not promote raw record order or
word values. `func_020de888` copies a header-derived region and a count-derived
region, then iterates/remaps entries. The raw NAT byte stream must be correlated
at the actual lookup/copy boundary before a structural slice can be called the
returned element.

## Candidate output contract

`Inspect-DqixItemSemanticCandidates.ps1` emits JSON with:

* all eight raw little-endian words for every structural slice;
* a candidate signed-short `word[6]` value, explicitly labeled structural-only;
* runtime rows joined only by equality with observed `+0x18`, with unique and
  ambiguous matches distinguished;
* runtime `kind` as `runtime-observed-candidate`, never as a decoded NAT
  category;
* generated paths as `runtime-observed-candidate` model/resource evidence,
  never as a decoded NAT model field;
* explicit `unknown`/`not-decoded` category and model field entries.

It never guesses category names from `kind`, filename prefixes, archive order,
record order, or plausible numeric ranges. It also does not claim a match is
the result of `FindElementByKey` without a captured lookup key, returned
pointer, copied eight words, and verified NAT image.

## Usage (PowerShell 5.1)

```powershell
.\scripts\Inspect-DqixItemSemanticCandidates.ps1 `
  -NatPath .\itemdt_en.nat `
  -RuntimePath "$env:LOCALAPPDATA\Temp\opencode\asset-coverage-runtime-validation-20261022\all-equipment-runtime.json" `
  -OutputPath .\research\item-semantic-candidates.json
```

`-DecompRoot` is reserved as provenance metadata for a future exact checkout
validation pass; the current script uses the reviewed source citations above
and does not scan untrusted source text to invent field meanings.

## Promotion gate

Promotion requires one controlled item change captured at the loader or
Overlay 9 copy loop with: localized NAT hash, lookup key, returned element
pointer, all eight copied words, destination, and exact runtime resource member
hash. Until then, `+0x18` is a comparator-supported field candidate; category,
item ID naming, semantic slot, and model/resource NAT field remain unknown.
