**Integration update:** Map UV addressing and map scene reuse/GPU state optimizations are included in source integration e0743aa and in the final release head containing this note. Gate results are recorded against the exact final release head in the integration handoff; this runbook does not claim a live-window pass. The c828bd7 executable and measurements below are historical baseline evidence only; do not use that executable for this run. For live acceptance, use the executable built from the final gated head and record its full SHA in the evidence folder. Live viewport framing, repeat/mirror sampling, performance and F02 zoom remain **unverified** until Jay checks them in the real window.

# Acceptance runbook: F02 map workflow and first-frame timing (2026-12-30)

Updated: 2026-12-31 for release head `c828bd7f9210261c1e06a002a327ac70e9dc3640` on
`release/v1.0-integration` (product version `0.8.0`).

Status: prepared, NOT RUN on this head. It follows section 6 of
`directives/master-directive-2026-12-30-integration-stabilization-delivery.md`.
No automated check F1-F8 and no manual item M1-M8 is passed on this head. The evidence folder
`J:\dqix-acceptance-2026-12-30\f02\` does not exist. A skipped or unrun check is not a pass.

## 0. Step status on 2026-12-31

| Step | Status | Evidence |
| --- | --- | --- |
| F1-F4 | Not yet checked | `J:\dqix-acceptance-2026-12-30\f02\` does not exist; exe hash, diagnostics and flow log were not produced on `c828bd7`. |
| F5-F6 | Not yet checked | No capture `f02.png` or pixel check was produced on `c828bd7`. |
| F7-F8 | Not yet checked | No timing runs or `timing-check.txt` were produced on `c828bd7`. |
| M1-M8 | Not yet checked | No manual answer file `J:\dqix-acceptance-2026-12-30\f02\manual-jay.txt` was written on `c828bd7`. |

Overall result on `c828bd7`: NOT RUN. Do not read this runbook as a pass.

### 2026-12-31 findings

- Release head: `c828bd7f9210261c1e06a002a327ac70e9dc3640` on `release/v1.0-integration`.
- Map changes in this head: `75c1873` `Fix map GPU context lifetime and wheel zoom` and
  `a8f04d5` `Clean map swap regression file ending` add the map GPU swap regression harness
  under `tests/agent2/map-gpu-swap/`. These are code-level and harness checks, not an F02
  acceptance run.
- The F02 thresholds in section 4 are unchanged from the 2026-12-30 baseline. No new F02
  first-frame timing was measured on `c828bd7` in this update.
- ROM-free gate on `c828bd7`: 158 suites, 146 passed, 12 skipped, 0 failed, exit 0, 7m26s.
  Log: `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate.log`. The 12 skips are allowlisted
  missing-ROM-asset suites; a skip is not a pass. See
  `docs/release/release-notes-c828bd7f-2026-12-31.md`.

## 1. Fixed inputs (do not choose values at run time)

| Item | Fixed value |
| --- | --- |
| Release head | `c828bd7f9210261c1e06a002a327ac70e9dc3640` (`release/v1.0-integration`, product version `0.8.0`) |
| Merged exe | `J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe` (157,135,360 bytes, SHA-256 `50f62c2f587999abde468c682f59c2060241ff0c5342548a9c93a03e3b7af9de`) |
| Merged source tree | `J:\dqix-master-stage1` (clean worktree at `c828bd7f9210261c1e06a002a327ac70e9dc3640`) |
| ROM-free gate log | `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate.log` (158 suites, 146 passed, 12 skipped, 0 failed, exit 0) |
| Prepared workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| Checkpoint | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json` |
| Evidence folder | `J:\dqix-acceptance-2026-12-30\f02\` |
| Diagnostics JSON | `J:\dqix-acceptance-2026-12-30\f02\f02.diag.json` |
| Flow log | `J:\dqix-acceptance-2026-12-30\f02\f02.flow.tsv` |
| Preferences | `J:\dqix-acceptance-2026-12-30\f02\f02.prefs.json` |
| Capture | `J:\dqix-acceptance-2026-12-30\f02\f02.png` |
| Flow check output | `J:\dqix-acceptance-2026-12-30\f02\flow-checks.txt` |
| Pixel check output | `J:\dqix-acceptance-2026-12-30\f02\pixel-check.txt` |
| Timing JSON | `timing-software.json`, `timing-opengl.json` in the same folder |
| Timing log | `timing-software.log`, `timing-opengl.log` in the same folder |
| Timing check output | `J:\dqix-acceptance-2026-12-30\f02\timing-check.txt` |
| Manual answers | `J:\dqix-acceptance-2026-12-30\f02\manual-jay.txt` |
| Result record | `J:\dqix-acceptance-2026-12-30\f02\result.md` |

Preconditions:

1. The merged exe and the merged source tree exist at the fixed paths. If either is
   missing, stop and report BLOCKED.
2. `J:\dqix-locks\operation.lock` does not exist for the timing runs. If it exists, wait.
   Do not run timing during a gate, clean-room run, or benchmark.
3. The workspace contains `UNPACKED\data\data\map\F02.ambl`, `F02.amdj`, and
   `checkpoint\viewer-checkpoint.json`.

## 2. What opens

- App: the merged Avalonia `DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe`.
- Page: Maps.
- Map: area code `F02`, file `F02.amdj`, asset id `file:a005606#5606` in this workspace.
  - Shared texture bank `F02M00T1`; `F02M0001` links to `S03M01`.
  - Known omission: `F02M0300` is omitted because its converter output contains
    nonfinite numeric data. The rest of the scene still loads. Any other omission is
    unexpected and fails the map content check.
  - Sources: `docs/workbench/DQIX-SCENE-AREA-RESEARCH.md`,
    `docs/workbench/area-model-manifest-2026-12-15.md`,
    `docs/workbench/DQIX-VIEWER-README.md` (areas / scenes).

## 3. Baseline numbers and their source

The starting baseline is from the 2026-12-30 master directive, section 3 (Agent 2):

| Metric | Baseline value |
| --- | ---: |
| Software cold first frame | 8.63 s |
| GPU cold first frame | 12.69 s |
| Software warm redraw | 70.38 ms |
| GPU warm redraw | 236.53 ms |

Origin: directive `directives/master-directive-2026-12-30-integration-stabilization-delivery.md`,
section 3. The underlying sample is the "F02 first-frame timing" table in
`docs/workbench/routed-gpu-evidence-2026-12-29.md`, measured by
`scripts/Measure-DqixMapFirstFrame.ps1` on F02 at a requested 1920x1080 window
(Windows clamped the client to 1278x684) on the reference PC `JAY` (i7-9750H, RTX 2060):
GPU cold 12,692.896 ms, software cold 8,631.569 ms, GPU warm 236.529 ms, software warm
70.375 ms. "Cold" is the first frame after selecting F02; "warm" is a second `FitView`
redraw on the same panel with the scene already resident.

## 4. Thresholds to judge against

Every threshold below is a **target to confirm on the new build**, not a proven result.
The pass/fail value is the median of 3 separate invocations per backend (all runs are
recorded; none is discarded). "Cold" compares `Cold.EndToEndMs`; "warm" compares
`Warm.EndToEndMs`.

| Metric | Pass if | Fail if | Stretch target (reported, not pass/fail) |
| --- | ---: | ---: | ---: |
| Software cold | <= 8,631 ms | > 8,631 ms | <= 8,000 ms |
| GPU cold | <= 12,692 ms | > 12,692 ms | <= 8,631 ms |
| Software warm redraw | <= 70.4 ms | > 70.4 ms | <= 50 ms |
| GPU warm redraw | <= 236.5 ms | > 236.5 ms | <= 70.4 ms |

Comparison is valid only when `ClientSize` in the timing JSON equals `1278x684`, the same
actual size as the baseline. A different client size is a FAIL of `T-size-comparable`
(record it; do not compare).

## 5. What the viewer must show (pass or fail)

Automated checks, judged from the flow log, capture, and timing JSON:

| Check | Pass rule |
| --- | --- |
| `F1 exe hash recorded` | `exe-sha256.txt` holds the SHA-256 of the exe that ran. |
| `F2 map selected` | `f02.diag.json` has `CurrentCategory` = `maps`, `SelectedAssetId` = `file:a005606#5606`, `SelectedAssetName` = `F02.amdj`. |
| `F3 camera fit` | `f02.flow.tsv` has `map-camera-fit` with `area=F02`, `sceneParts` > 0, `fitTriangles` > 0. |
| `F4 map frame` | `f02.flow.tsv` has `map-frame-presented` with `area=F02`, `frame` = `WxH` with W > 0 and H > 0, `parts` > 0, `triangles` > 0. |
| `F5 capture size` | `f02.png` is 1350x850. |
| `F6 textured scene visible` | In crop x 360..1319, y 150..699: non-background pixels >= 60,000; distinct colors among non-background pixels >= 500; non-background pixels <= 500,000. |
| `F7 timing software` | Median of 3 software runs: cold <= 8,631 ms and warm <= 70.4 ms; `ClientSize` = `1278x684`. |
| `F8 timing GPU` | Median of 3 `opengl` runs: cold <= 12,692 ms and warm <= 236.5 ms; `ClientSize` = `1278x684`. |

F6 thresholds are first-run targets for this layout and crop. Record the measured values.
Do not adjust a threshold after the run to make a check pass.

Overall pass rule: PASS only when F1-F8 all pass and every manual item in section 7 is PASS.
A missing log line, a missing capture, a missing timing run, or a missing manual answer is
FAIL for that item. A skipped item is not a pass.

## 6. Commands (run in Windows PowerShell 5.1 from any folder)

### 6.1 Precheck, exe hash, and script hash

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\f02'
if (Test-Path -LiteralPath 'J:\dqix-locks\operation.lock') { throw 'Machine lock is held; wait.' }
New-Item -ItemType Directory -Force -Path $out | Out-Null
(Get-FileHash -LiteralPath 'J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe' -Algorithm SHA256).Hash.ToLowerInvariant() |
  Set-Content -LiteralPath (Join-Path $out 'exe-sha256.txt') -Encoding ASCII
(Get-FileHash -LiteralPath 'J:\dqix-master-stage1\scripts\Measure-DqixMapFirstFrame.ps1' -Algorithm SHA256).Hash.ToLowerInvariant() |
  Set-Content -LiteralPath (Join-Path $out 'timing-script-sha256.txt') -Encoding ASCII
Get-Content -LiteralPath (Join-Path $out 'exe-sha256.txt'), (Join-Path $out 'timing-script-sha256.txt')
```

### 6.2 Launch, capture the map frame, close

Paste this block as one command. It runs the app with fixed options, waits for the F02
frame line and diagnostics, captures the 1350x850 window with `PrintWindow`, then closes
the app.

```powershell
Add-Type -AssemblyName System.Drawing
if (-not ('DqixAccCapture' -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class DqixAccCapture {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
}
"@
}
function Save-DqixWindow([IntPtr]$h, [string]$path) {
  $r = New-Object DqixAccCapture+RECT
  if (-not [DqixAccCapture]::GetWindowRect($h, [ref]$r)) { throw 'GetWindowRect failed.' }
  $w = $r.Right - $r.Left; $hh = $r.Bottom - $r.Top
  if ($w -ne 1350 -or $hh -ne 850) { throw "Window is ${w}x${hh}, expected 1350x850." }
  $dpi = [DqixAccCapture]::GetDpiForWindow($h)
  $bmp = [Drawing.Bitmap]::new($w, $hh, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
  try {
    $g = [Drawing.Graphics]::FromImage($bmp)
    try { $dc = $g.GetHdc(); try { if (-not [DqixAccCapture]::PrintWindow($h, $dc, 2)) { throw 'PrintWindow failed.' } } finally { $g.ReleaseHdc($dc) } } finally { $g.Dispose() }
    $bmp.SetResolution($dpi, $dpi); $bmp.Save($path, [Drawing.Imaging.ImageFormat]::Png)
  } finally { $bmp.Dispose() }
}
$exe = 'J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe'
$ws = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'
$out = 'J:\dqix-acceptance-2026-12-30\f02'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$diag = Join-Path $out 'f02.diag.json'; $prefs = Join-Path $out 'f02.prefs.json'; $flow = Join-Path $out 'f02.flow.tsv'
foreach ($f in @($diag,$prefs,$flow)) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
$arg = '--workspace "' + $ws + '" --prefs "' + $prefs + '" --category maps --select "file:a005606#5606" --tab Preview --width 1350 --height 850 --diag "' + $diag + '"'
$oldFlow = $env:DQIX_AVALONIA_FLOW_DIAGNOSTICS; $oldBackend = $env:DQIX_RENDER_BACKEND
$env:DQIX_AVALONIA_FLOW_DIAGNOSTICS = $flow; $env:DQIX_RENDER_BACKEND = 'auto'
$p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList $arg -PassThru
try {
  $deadline = (Get-Date).AddSeconds(240); $ready = $false
  while ((Get-Date) -lt $deadline -and -not $p.HasExited) {
    $flowOk = (Test-Path -LiteralPath $flow) -and ((Get-Content -LiteralPath $flow -Raw) -match 'map-frame-presented[^\r\n]*area=F02')
    $diagOk = (Test-Path -LiteralPath $diag) -and ((Get-Content -LiteralPath $diag -Raw) -match '"SelectedAssetName"\s*:\s*"F02\.amdj"')
    if ($flowOk -and $diagOk) { $ready = $true; break }
    Start-Sleep -Milliseconds 500
  }
  if (-not $ready) { throw 'Timed out waiting for F02 selection and map-frame-presented.' }
  $p.Refresh(); $hwnd = $p.MainWindowHandle
  if ($hwnd -eq [IntPtr]::Zero) { throw 'No app window found.' }
  [void][DqixAccCapture]::SetWindowPos($hwnd, [IntPtr]::Zero, -2200, -1200, 1350, 850, 0x0010 -bor 0x0040)
  Start-Sleep -Milliseconds 2000
  Save-DqixWindow $hwnd (Join-Path $out 'f02.png')
  Write-Output 'CAPTURED f02.png 1350x850'
} finally {
  $env:DQIX_AVALONIA_FLOW_DIAGNOSTICS = $oldFlow; $env:DQIX_RENDER_BACKEND = $oldBackend
  if (-not $p.HasExited) { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(10000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue } }
}
```

### 6.3 Flow log checks (F2, F3, F4)

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\f02'
$flowText = Get-Content -LiteralPath (Join-Path $out 'f02.flow.tsv') -Raw -ErrorAction Stop
$diagText = Get-Content -LiteralPath (Join-Path $out 'f02.diag.json') -Raw -ErrorAction Stop
$lines = New-Object System.Collections.Generic.List[string]
function Check([string]$Name, [bool]$Ok, [string]$Detail) {
  $lines.Add($(if ($Ok) { 'PASS' } else { 'FAIL' }) + '|' + $Name + '|' + $Detail)
}
Check 'F1-exe-hash' ((Get-Content -LiteralPath (Join-Path $out 'exe-sha256.txt') -Raw -ErrorAction SilentlyContinue) -match '^[0-9a-f]{64}\s*$') 'exe-sha256.txt'
Check 'F2-map-selected' ($diagText -match '"CurrentCategory"\s*:\s*"maps"' -and $diagText -match '"SelectedAssetId"\s*:\s*"file:a005606#5606"' -and $diagText -match '"SelectedAssetName"\s*:\s*"F02\.amdj"') 'diag maps/F02.amdj'
$c = [regex]::Match($flowText, 'map-camera-fit[^\r\n]*area=F02[^\r\n]*sceneParts=(\d+)[^\r\n]*fitTriangles=(\d+)')
Check 'F3-camera-fit' ($c.Success -and [int]$c.Groups[1].Value -gt 0 -and [int]$c.Groups[2].Value -gt 0) $(if ($c.Success) { $c.Value } else { 'map-camera-fit area=F02 line missing' })
$f = [regex]::Match($flowText, 'map-frame-presented[^\r\n]*area=F02; frame=(\d+)x(\d+); parts=(\d+); triangles=(\d+)')
Check 'F4-map-frame' ($f.Success -and [int]$f.Groups[1].Value -gt 0 -and [int]$f.Groups[2].Value -gt 0 -and [int]$f.Groups[3].Value -gt 0 -and [int]$f.Groups[4].Value -gt 0) $(if ($f.Success) { $f.Value } else { 'map-frame-presented area=F02 line missing' })
$lines | Set-Content -LiteralPath (Join-Path $out 'flow-checks.txt') -Encoding ASCII
$lines | ForEach-Object { Write-Output $_ }
```

### 6.4 Capture pixel checks (F5, F6)

```powershell
Add-Type -AssemblyName System.Drawing
if (-not ('DqixAccPixels' -as [type])) {
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
public static class DqixAccPixels {
  static byte[] Load(string path, out int w, out int h) {
    using (var src = new Bitmap(path)) {
      w = src.Width; h = src.Height;
      using (var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
        using (var g = Graphics.FromImage(dst)) g.DrawImageUnscaled(src, 0, 0);
        var data = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { var buf = new byte[data.Stride * h]; System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buf, 0, buf.Length); return buf; }
        finally { dst.UnlockBits(data); }
      }
    }
  }
  public static string CropStats(string path, int x0, int y0, int x1, int y1) {
    int w, h; var buf = Load(path, out w, out h);
    if (w != 1350 || h != 850) return "SIZE=" + w + "x" + h;
    var counts = new Dictionary<int,int>();
    for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) {
      int i = (y * w + x) * 4; int key = (buf[i+2] << 16) | (buf[i+1] << 8) | buf[i];
      int n; counts.TryGetValue(key, out n); counts[key] = n + 1;
    }
    int total = (x1 - x0) * (y1 - y0); int modal = 0, modalN = 0;
    foreach (var p in counts) if (p.Value > modalN) { modalN = p.Value; modal = p.Key; }
    int mr = (modal >> 16) & 255, mg = (modal >> 8) & 255, mb = modal & 255;
    int nonBg = 0; var fgColors = new HashSet<int>();
    foreach (var p in counts) {
      int r = (p.Key >> 16) & 255, g = (p.Key >> 8) & 255, b = p.Key & 255;
      if (Math.Abs(r - mr) + Math.Abs(g - mg) + Math.Abs(b - mb) > 60) { nonBg += p.Value; fgColors.Add(p.Key); }
    }
    return "W=" + w + ";H=" + h + ";TOTAL=" + total + ";NONBG=" + nonBg + ";FGCOLORS=" + fgColors.Count + ";MODAL=" + modal.ToString("X6");
  }
}
"@ -ReferencedAssemblies System.Drawing
}
$out = 'J:\dqix-acceptance-2026-12-30\f02'
$s = [DqixAccPixels]::CropStats((Join-Path $out 'f02.png'), 360, 150, 1320, 700)
function ParseStat([string]$t, [string]$k) { $m = [regex]::Match($t, [regex]::Escape($k) + '=([^;]+)'); if ($m.Success) { return $m.Groups[1].Value } else { return '' } }
$sizeOk = $s -match '^W=1350;H=850;'
$nonBg = [int](ParseStat $s 'NONBG'); $fgColors = [int](ParseStat $s 'FGCOLORS')
$f6 = $sizeOk -and $nonBg -ge 60000 -and $nonBg -le 500000 -and $fgColors -ge 500
@(
  ('F5=' + $(if ($sizeOk) { 'PASS' } else { 'FAIL' }) + ';' + $s),
  ('F6=' + $(if ($f6) { 'PASS' } else { 'FAIL' }) + ';NONBG=' + $nonBg + ';FGCOLORS=' + $fgColors)
) | Set-Content -LiteralPath (Join-Path $out 'pixel-check.txt') -Encoding ASCII
Get-Content -LiteralPath (Join-Path $out 'pixel-check.txt')
```

### 6.5 First-frame timing runs (F7, F8)

Run this block once the machine is quiet. It checks CPU load before each run; if load is
25% or higher, it waits 30 s and retries, up to 5 waits, then stops with BLOCKED. It runs
3 separate invocations per backend with the merged tree's measurement script.

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\f02'
$repo = 'J:\dqix-master-stage1'
$checkpoint = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json'
if (Test-Path -LiteralPath 'J:\dqix-locks\operation.lock') { throw 'Machine lock is held; wait.' }
foreach ($backend in @('software','opengl')) {
  for ($run = 1; $run -le 3; $run++) {
    $waits = 0
    while ($true) {
      $cpu = [int](Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average
      if ($cpu -lt 25) { break }
      $waits++
      if ($waits -gt 5) { throw "CPU load $cpu% is too high for a timing run; stop and report BLOCKED." }
      Start-Sleep -Seconds 30
    }
    $json = Join-Path $out ("timing-$backend-$run.json")
    $log = Join-Path $out ("timing-$backend-$run.log")
    & powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\Measure-DqixMapFirstFrame.ps1') -Backend $backend -CheckpointPath $checkpoint -WindowWidth 1920 -WindowHeight 1080 -OutJson $json *> $log
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $json)) { throw "Timing run $backend $run failed with exit $LASTEXITCODE; see $log." }
    Write-Output ("RUN $backend $run CPU=$cpu " + (Get-Content -LiteralPath $json -Raw))
  }
}
```

### 6.6 Timing thresholds (F7, F8)

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\f02'
$rows = New-Object System.Collections.Generic.List[string]
function Median([double[]]$Values) { $s = @($Values | Sort-Object); return $s[[int][Math]::Floor($s.Count / 2)] }
$allOk = $true
foreach ($pair in @(@('F7-timing-software','software',8631.0,70.4), @('F8-timing-gpu','opengl',12692.0,236.5))) {
  $name = $pair[0]; $backend = $pair[1]; $coldLimit = [double]$pair[2]; $warmLimit = [double]$pair[3]
  $colds = @(); $warms = @(); $sizes = @()
  foreach ($run in 1..3) {
    $path = Join-Path $out ("timing-$backend-$run.json")
    if (-not (Test-Path -LiteralPath $path)) { $allOk = $false; $rows.Add('FAIL|' + $name + '|missing timing-' + $backend + '-' + $run + '.json'); continue }
    $t = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    $colds += [double]$t.Cold.EndToEndMs; $warms += [double]$t.Warm.EndToEndMs; $sizes += [string]$t.ClientSize
  }
  if ($colds.Count -ne 3) { continue }
  $cMed = Median $colds; $wMed = Median $warms
  $sizeOk = (@($sizes | Where-Object { $_ -eq '1278x684' }).Count -eq 3)
  $ok = $sizeOk -and $cMed -le $coldLimit -and $wMed -le $warmLimit
  if (-not $ok) { $allOk = $false }
  $rows.Add(($(if ($ok) { 'PASS' } else { 'FAIL' })) + '|' + $name + ('|coldRuns=' + ($colds -join ',') + ';coldMedian=' + $cMed + ';limit=' + $coldLimit + ';warmRuns=' + ($warms -join ',') + ';warmMedian=' + $wMed + ';limit=' + $warmLimit + ';sizes=' + ($sizes -join ',') + ';sizeRule=1278x684'))
}
if (-not $allOk) { $rows.Add('FAIL|F7-F8-timing|one or more timing thresholds failed') }
$rows.Add(($(if ($allOk) { 'PASS' } else { 'FAIL' })) + '|timing-overall|see rows above')
$rows | Set-Content -LiteralPath (Join-Path $out 'timing-check.txt') -Encoding ASCII
$rows | ForEach-Object { Write-Output $_ }
```

### 6.7 Result file

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\f02'
$parts = @()
foreach ($p in @('flow-checks.txt','pixel-check.txt','timing-check.txt')) {
  $path = Join-Path $out $p
  if (-not (Test-Path -LiteralPath $path)) { $parts += ('FAIL|' + $p + '|missing') } else { $parts += @(Get-Content -LiteralPath $path) }
}
$manual = @(Get-Content -LiteralPath (Join-Path $out 'manual-jay.txt') -ErrorAction SilentlyContinue)
$failed = @($parts | Where-Object { $_ -like 'FAIL|*' -or $_ -match '=FAIL' }) + @($manual | Where-Object { $_ -like 'FAIL*' })
$result = if ($failed.Count -eq 0 -and $manual.Count -ge 8 -and @($manual | Where-Object { $_ -like 'PASS*' }).Count -eq $manual.Count) { 'RESULT: PASS' } else { 'RESULT: FAIL' }
$report = @($parts) + @($manual) + @($result)
$report | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding ASCII
$result
```

## 7. MANUAL STEP - JAY ON HIS OWN SCREEN

This section needs Jay to look at the app on his screen. Run this launch command and leave
the window open.

```powershell
Start-Process -FilePath 'J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe' -WorkingDirectory 'J:\dqix-acceptance-2026-12-30\exe' -ArgumentList '--workspace "C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f" --category maps --select "file:a005606#5606" --prefs "J:\dqix-acceptance-2026-12-30\f02\manual.prefs.json" --width 1350 --height 850'
```

Jay writes one line per item into `J:\dqix-acceptance-2026-12-30\f02\manual-jay.txt`:
`PASS <item> :: <what he saw>` or `FAIL <item> :: <what he saw>`. What he must look at:

| Item | What Jay must look at (PASS rule) |
| --- | --- |
| `M1-scene-shown` | The map view shows a textured terrain scene (not a blank or single-color panel) within 15 s of selecting F02. |
| `M2-backend-label` | The map status line names the renderer, either `software` or `opengl`. Record the exact text. |
| `M3-orbit-pan-zoom` | Drag rotates or orbits the scene, right-drag or pan moves the view, and the wheel zooms; the picture updates within 200 ms during the drag. |
| `M4-switch-area` | Select `B01M05.amdj` in the Maps list, then select `F02.amdj` again: each switch shows the new area within 15 s and the window does not freeze. |
| `M5-reopen-reuse` | After returning to F02, the scene shows again within 1 s and the status or flow text reports a reused resident scene. Record the exact text. |
| `M6-omission-reported` | Open the map details/status area: `F02M0300` is listed as omitted, and no other F02 resource is listed as omitted. |
| `M7-time-state-patterns` | If the merged map view has time-state 0-3 and Play patterns controls: changing time state redraws within 1 s, and Play patterns changes the surface texture over 3 s. If these controls are absent, write FAIL. |
| `M8-export-map` | Use Export and save the map image or scene to `J:\dqix-acceptance-2026-12-30\f02\f02-export.*`. The exported file exists and is larger than 10,000 bytes. Open the exported scene in Blender if it is a GLB (manual step) and confirm terrain geometry and a visible textured material. |

## 8. Result record

Write `J:\dqix-acceptance-2026-12-30\f02\result.md` with: exe SHA-256, timing script
SHA-256, merged commit id, the four median timings and all 3 runs per backend, client
size, measured F5/F6 values, flow values for F3/F4, and `RESULT: PASS` or `RESULT: FAIL`
with every failed item named. Do not mark PASS for an item that was not run.
