# Merge and gate record (2026-12-19)

- Rebase base: `fe7589dc053b8e5af7705a96be97c463a84ae4` (`release/v1.0-integration`).
- Branch `work/a3-database-integrity` head at merge: `cb3334469a2c862beddcc9f0e7a5c53bbdf21a1e`.
- ROM-free gate at rebased `c4294d2` (branch head `cb33344` adds docs only): PASS, exit 0, 145 / 145 suites (136 ran, 9 skipped with exit 0; 12 suites report 14 skipped checks; 0 failures; 499644 ms). Log: `logs/Test-DqixPublicReadiness.log`.
- Focused suites at rebased head: recovery 87 / 87, schema migration 151 / 151, schema versioning 51 / 51 (1 skip), schema versioning ws-a2 60 / 60, repair 28 / 28, transaction 24 / 24, registry 3167 / 3167 (278 scripts, 145 gate suites).
- Merge commit on `release/v1.0-integration`: `17afbc5b31bfc59a3c2c50385be5dbc2439b3c16` (`--no-ff`, parent `fe7589d`).
- Pushed to `origin` and `gitlab-dqix` `release/v1.0-integration`.
