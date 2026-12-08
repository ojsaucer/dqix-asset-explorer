# G3 real Player Preview sample receipt

Date: 2026-10-23. Result: **individually renderable controlled samples;
assembly blocked**.

| Part | Native member hash | DAE SHA-256 | Texture SHA-256 | Runtime role |
|---|---|---|---|---|
| Rusty Sword / `p_w024.nsbmd` | `d7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c` | `2b2a81048050b6de2c1bb91ebae3a56b10ef41889dd7d3d7a2c5c8cc0004ce45` | `68230f3fb3b2ed9415e40fc6b169d283f75db37344cb0efbd2f85b10447fa988` | proven controlled weapon, object 28 |
| Rusty Shield / `p_s009.nsbmd` | `0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6` | `edd8601fdf49a003a2b2c7975a8da9cd6b75878b4a1cc09164ef744557a86e51` | `ff039fd515e131ddf8339c9ffcca5159738aa12f84743ea6a0f3664593d08e82` | proven controlled shield, object 29 |

The real provider resolves each exact member hash, binds the co-located PNG,
hashes it before render, and the Rusty Sword render acceptance passes. The
parts have no proven shared target skeleton, attachment bone/name, or
attachment transform. Therefore no composed character is emitted and no
assembly claim is promoted. Rejected assembly reason: `missing-skeleton` /
`attachment-unknown`.

Required G3 follow-up: capture a context-to-model join and named/native bone
mapping in one repeated runtime run. Until then these remain individually
renderable diagnostic rigid samples.

The structural comparison receipt
`docs/workbench/ASSET-COVERAGE-G3-SKELETON-COMPARISON.json` confirms the
boundary: `d_b209.nsbmd` has 11 converted joints, while each controlled rigid
sample has one joint and is therefore a `rigid-attachment-candidate` with
compatibility `unknown`. This is not a proof of native attachment identity.
