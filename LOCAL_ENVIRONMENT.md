# LOCAL_ENVIRONMENT.md — Jay's machine and local setup

Machine-specific facts. Keep credentials, keys and tokens out of this file and out of git.

## Hardware
Intel i7-9750H, NVIDIA RTX 2060, 16 GB RAM, Windows. Display often at 150% scale.
C: is nearly full. Use J: for builds, exes, worktrees, scratch and outputs.

## Paths on Jay's PC
- Repo: `C:\Users\johnn\Desktop\dqix modding`
- Worktrees: `C:\Users\johnn\Desktop\dqix-wt\<name>`
- CI artifacts: `C:\ci\artifacts`
- QA evidence: `J:/q4-stabilization-qa/`
- ROM: `C:\Users\johnn\Desktop\v1-acceptance\rom\dqix.nds`
  (`Dragon Quest IX - Sentinels of the Starry Skies (USA) (Fr,Es,En).nds`, game YDQE,
  268,435,456 bytes, sha256 a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32)
- GitLab runner on this PC: `dqix-windows-jay-pc` (id 61380268). Start it after each reboot by
  double-clicking `C:\Users\johnn\Desktop\dqix-runner\Start-DqixRunner.cmd`.
- Blender 5.3.1 is installed for checking GLB exports.

## Repo and Git
- GitLab project `ojsauce-group2/dqix-asset-explorer` (id 90268046), private. Remote `gitlab-dqix`
  uses the SSH deploy key (`~/.ssh/dqix_gitlab_deploy`). Never use HTTPS logins or stored tokens.
- GitHub `ojsaucer/dqix-asset-explorer` is an optional copy only. It is stale.
- Release branch: `release/v1.0-integration`.
- Shell is Windows PowerShell 5.1 (`powershell.exe`), not `pwsh`.

## Agents
- Agents 1 to 3: Codex GPT-6-Luna, medium effort. Agent 4: Freebuff DeepSeek V4.1 Flash.
  Tell Jay before changing a model or provider.
- Only a Code chat on the DQ9-Asset-Explorer project can run programs on Jay's PC. The cloud
  Linux box (project DQ9-Asset-Explorer-Linux) can install .NET 10 but has no repo access.
- Agent sessions cannot see an off-screen window. The final visual look is done by Jay.

## Heavy operations
One at a time: full gate, full ROM preparation, coverage regeneration, heavy benchmarks. Take the
shared lock. Build exes only when Jay asks, on a release tag, or for a build worth testing; say
where the build is stored.
