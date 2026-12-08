# Asset-coverage research tools inventory

Research tools are kept outside the application and ROM workspace under
`%LOCALAPPDATA%\Temp\opencode\dqix-research-tools-20261022`.

## Obtained and verified

| Tool | Version/pin | Status | Evidence |
|---|---|---|---|
| `dqix-decomp` | fork branches fetched; main `0ab187e4dcf44cc058aafbb50403773ab782b4d2` | Source available | read-only clone |
| `ds-decomp` / `dsd` | `v0.10.2` | Windows binary verified | SHA256 `9e59b7d05707352f44a9fecf2e655cd61c946040cfee9115cc0f5c251edc1c10` |
| `dsd-ghidra` | `v0.5.0` | Archive verified | SHA256 `49d0c0b60330d5239bbbd210dc94274bda445352cd78fa7d5d3c38fbacda1e90` |
| DeSmuME | `0.9.13 win64` | Portable archive obtained | SHA256 `CBF710B8E6B29F0904E289A9B9A895548A2D7C7AF5A3145C8279B97A69A09276` |
| no$gba | `3.06` debug build | Official archive verified and extracted | SHA256 `4e3ba995405038de103e679ea64938e64dbf06a95cea8c3ecbaa896eaeffaa62` |
| Lua runtime | Lua 5.1.5 x64 | DLL verified and placed beside research DeSmuME | ZIP SHA256 `ce9166e7c7f160a615a380b6a207b3495db4dd8573035f93d8eb2a807386b687`; DLL SHA256 `CF92E36935712AA6CA3D7B3FCC65A77956307A3F67FF09C8F4CDD4E6A7B24069` |
| `dqix-script-disasm` | current source clone | Source available | read-only clone |
| Ghidra | `11.2.1` official build | Archive verified and extracted | SHA256 `ce4db5117da0fbaf8f33863fec4f40902f754f06b68945a59fb1c0f9b1bc461c` |
| Temurin JDK | `21.0.12.1` x64 | Portable JDK verified | SHA256 `f9d6e191ab098c0d416e7d588a24420a8621cd2f4720dab2459b8b7b2d2d8b4e` |

No tool has been added to the application release bundle. No ROM or extracted
game asset was uploaded or modified.

## Still needed

- Ghidra host configuration is ready in the research directory. The matching
  `dsd-ghidra` extension is installed into that isolated Ghidra tree, and
  headless startup was verified with the portable Java 21 JDK. It has not yet
  been run against the ROM.
- A usable decompression/extraction workflow for the selected checkpoint, using
  the existing local GP2/GPC/NARC tooling where possible.
- Optional native-audio research tooling only after an explicit G4 decision;
  no decoder is currently approved.
- Optional no$gba license/tool, if DeSmuME cannot expose the required runtime
  resource traces. It is not required for the first static evidence pass.

## Recommended order

1. Install/extract the official Ghidra 11.2.1 distribution beside the verified
   `dsd-ghidra` package.
2. Use `dsd v0.10.2` with the matching decomp configuration and pinned USA ROM.
3. Use DeSmuME only for read-only runtime observation after static addresses and
   resource paths are identified.
4. Record every tool version/hash in the G3 evidence manifest.
