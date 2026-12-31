**Integration update:** Material animation now carries the active clip identity through playback, and the GPU floor disc fill fades at the ring. These changes are in source integration e0743aa and the final release head containing this note. Gate results are recorded against the exact final release head in the integration handoff; this runbook does not claim a live-window pass. The c828bd7 executable and its prior results below are historical baseline evidence only; use the executable built from the final gated head. In-window material animation, model presentation, disc appearance and all Slime acceptance checks remain **unverified** pending Jay's real-window review.

# Acceptance runbook: Slime monster workflow (2026-12-30)

Updated: 2026-12-31 for release head `c828bd7f9210261c1e06a002a327ac70e9dc3640` on
`release/v1.0-integration` (product version `0.8.0`).

Status: prepared, NOT RUN on this head. It follows section 6 of
`directives/master-directive-2026-12-30-integration-stabilization-delivery.md`.
No automated step A1-A9 and no manual step M1-M10 is passed on this head. The evidence folder
`J:\dqix-acceptance-2026-12-30\slime\` does not exist. A skipped or unrun step is not a pass.

## 0. Step status on 2026-12-31

| Step | Status | Evidence |
| --- | --- | --- |
| A1-A9 | Not yet checked | `J:\dqix-acceptance-2026-12-30\slime\` does not exist; flow log, diagnostics, captures and checks were not produced on `c828bd7`. |
| M1-M5 | Not yet checked | No manual answer file `J:\dqix-acceptance-2026-12-30\slime\manual-jay.txt` was written on `c828bd7`. |
| M6-switch-mid-play | Not yet checked | Partial evidence only: Jay tested the current exe on 2026-12-31 (monster preview, animation playing, load another monster) and said "No more crashes from that scenario". The rest of M6 (new model appears, no Attack frame on it, return to Slime plays Stand) was not checked. Renderer-level evidence below. |
| M7-M10 | Not yet checked | No manual answer file exists on `c828bd7`. |

Overall result on `c828bd7`: NOT RUN. Do not read this runbook as a pass.

### 2026-12-31 findings

- Release head: `c828bd7f9210261c1e06a002a327ac70e9dc3640` on `release/v1.0-integration`
  (merge of `487cd90` `Exercise animated model swap cancellation under GPU load`; includes
  `eb0d11b` `Reset model vertex bindings before procedural grid draws` and `db44cfc`
  `Avoid stale GPU redraw during monster switch`).
- Crash fix in this head: Agent 2 disables model vertex attribute arrays 0 to 5 before the
  procedural grid draw. The new dump showed `glDrawArrays` through the grid pass while a
  model swap was deleting the old vertex buffers.
- Renderer-level harness `tests/agent2/Test-DqixGpuGridModelSwap.ps1` on `c828bd7`:
  401 assertions, 100 animated GPU renders, 20 browser create/swap/teardown cycles using
  Jay's sequence, no crash. The same harness crashed on the unchanged `32f4c11` renderer.
  GDI/USER handles rose 0/4 to 18/22, so handle stability is unproven.
- Jay ran the exe built from this head on 2026-12-31 and reported "No more crashes from that
  scenario" after monster preview, animation playing, load another monster. This is the only
  manual evidence on this head and it covers the no-crash part of M6 only.
- 3D thumbnails: the catalog prefers the raster-12 Stand master; audit 438/438 (`0d04dfb`,
  `d779490`, `dd56802`). Monster camera framing and round disc floor (`8258605`), autoplay
  fix and softened GPU grid floor (`8311d33`), GPU viewport owner-thread dispose (`ecbb1e4`).
- ROM-free gate on `c828bd7`: 158 suites, 146 passed, 12 skipped, 0 failed, exit 0, 7m26s.
  Log: `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate.log`. The 12 skips are allowlisted
  missing-ROM-asset suites; a skip is not a pass. See
  `docs/release/release-notes-c828bd7f-2026-12-31.md`.

## 1. Fixed inputs (do not choose values at run time)

| Item | Fixed value |
| --- | --- |
| Release head | `c828bd7f9210261c1e06a002a327ac70e9dc3640` (`release/v1.0-integration`, product version `0.8.0`) |
| Merged exe | `J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe` (157,135,360 bytes, SHA-256 `50f62c2f587999abde468c682f59c2060241ff0c5342548a9c93a03e3b7af9de`) |
| Prepared workspace | `C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f` |
| ROM-free gate log | `J:\dqix-agent4-gate-c828bd7-2026-12-31\gate.log` (158 suites, 146 passed, 12 skipped, 0 failed, exit 0) |
| Evidence folder | `J:\dqix-acceptance-2026-12-30\slime\` |
| Log file | `J:\dqix-acceptance-2026-12-30\slime\run.log` |
| Diagnostics JSON | `J:\dqix-acceptance-2026-12-30\slime\slime.diag.json` |
| Flow log | `J:\dqix-acceptance-2026-12-30\slime\slime.flow.tsv` |
| Preferences | `J:\dqix-acceptance-2026-12-30\slime\slime.prefs.json` |
| Captures | `slime-stand-a.png`, `slime-stand-b.png` in the same folder |
| Pixel check output | `J:\dqix-acceptance-2026-12-30\slime\pixel-check.txt` |
| Manual answers | `J:\dqix-acceptance-2026-12-30\slime\manual-jay.txt` |

Preconditions:

1. The merged exe exists at the fixed path. If it is missing, stop and report BLOCKED.
2. `J:\dqix-locks\operation.lock` does not exist. If it exists, wait. Do not start during a
   full gate, clean-room run, or benchmark.
3. The workspace contains `checkpoint\viewer-checkpoint.json`, `SEMANTIC_INDEX\semantic-index.json`,
   and `TEXTURE_EXPORT\files.csv`.

## 2. What opens

- App: the merged Avalonia `DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe`.
- Page: Monsters.
- Model: Slime, semantic asset id `monster:0001`.
  - Internal monster ID 1, bestiary number 1, model code `z000a`.
  - Package `enemy.gp2!z000a.mon`, BMD `z000a.cchr!z000a.nsbmd`.
  - Stand clip: `stand` (`cchr/stand.nsbca`). The package has 12 animation/config members;
    9 clips are verified in `mons_info2` and 3 links are Inferred.
  - Source: `docs/specs/slime-profile-connected-2026-12-29.md` and
    `data/slime-profile-2026-12-29.json`.

## 3. What the viewer must show (pass or fail)

Automated checks, judged from the flow log and the captures:

| Check | Pass rule |
| --- | --- |
| `A1 exe hash recorded` | `exe-sha256.txt` holds the SHA-256 of the exe that ran. |
| `A2 selection` | `slime.flow.tsv` has `monster-selection` with `id=monster:0001; found=True`. |
| `A3 model resolved` | `monster-context-resolution` or `monster-frame-request` names the context with `native` containing `z000a`. |
| `A4 model rendered` | `monster-model-loaded` has `parts` > 0, `triangles` > 0, `textures` >= 1. |
| `A5 stand clip` | `stand-clip-choice` has `choice=stand` and `frames` > 0. |
| `A6 first frame` | `monster-frame-result` has `width` > 0, `height` > 0, `backend` equal to `software` or `opengl`, and `reason` does not contain `fail`, `error`, or `blank`. |
| `A7 capture size` | Both PNGs are 1350x850. |
| `A8 textured model visible` | In crop x 360..1319, y 150..699: non-background pixels >= 8,000; blue-dominant pixels (B - R >= 40 and B >= 100) >= 2,000 and >= 20% of non-background pixels; distinct colors among non-background pixels >= 64. |
| `A9 stand animation moves` | Pixels that differ between `slime-stand-a.png` and `slime-stand-b.png` (600 ms apart) by channel difference sum > 30: >= 300 in the same crop. |

The crop is fixed for the 1350x850 window used by the capture helper below. The thresholds
A8 and A9 are first-run targets for this layout and palette; record the measured values.
They are not proven results.

Fields marked "confirm on the new build": context id, parts, triangles, textures, backend,
and reason text. Do not adjust a threshold after the run to make a check pass.

Overall pass rule: PASS only when A1-A9 all pass and every manual item in section 5 is PASS.
A missing log line, a missing capture, or a missing manual answer is FAIL for that item.
A skipped item is not a pass.

## 4. Commands (run in Windows PowerShell 5.1 from any folder)

### 4.1 Precheck and exe hash

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\slime'
if (Test-Path -LiteralPath 'J:\dqix-locks\operation.lock') { throw 'Machine lock is held; wait.' }
New-Item -ItemType Directory -Force -Path $out | Out-Null
(Get-FileHash -LiteralPath 'J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe' -Algorithm SHA256).Hash.ToLowerInvariant() |
  Set-Content -LiteralPath (Join-Path $out 'exe-sha256.txt') -Encoding ASCII
Get-Content -LiteralPath (Join-Path $out 'exe-sha256.txt')
```

### 4.2 Launch, capture two Stand frames, close

Paste this block as one command. It runs the app with fixed options, waits for the Slime
frame, captures two whole-window PNGs 600 ms apart with `PrintWindow`, then closes the app.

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
$out = 'J:\dqix-acceptance-2026-12-30\slime'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$diag = Join-Path $out 'slime.diag.json'; $prefs = Join-Path $out 'slime.prefs.json'; $flow = Join-Path $out 'slime.flow.tsv'
foreach ($f in @($diag,$prefs,$flow)) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
$arg = '--workspace "' + $ws + '" --prefs "' + $prefs + '" --category monsters --select monster:0001 --tab Preview --width 1350 --height 850 --diag "' + $diag + '"'
$oldFlow = $env:DQIX_AVALONIA_FLOW_DIAGNOSTICS; $oldBackend = $env:DQIX_RENDER_BACKEND
$env:DQIX_AVALONIA_FLOW_DIAGNOSTICS = $flow; $env:DQIX_RENDER_BACKEND = 'auto'
$p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -ArgumentList $arg -PassThru
try {
  $deadline = (Get-Date).AddSeconds(240); $ready = $false
  while ((Get-Date) -lt $deadline -and -not $p.HasExited) {
    $flowOk = (Test-Path -LiteralPath $flow) -and ((Get-Content -LiteralPath $flow -Raw) -match 'monster-frame-result')
    $diagOk = (Test-Path -LiteralPath $diag) -and ((Get-Content -LiteralPath $diag -Raw) -match '"SelectedAssetId"\s*:\s*"monster:0001"')
    if ($flowOk -and $diagOk) { $ready = $true; break }
    Start-Sleep -Milliseconds 500
  }
  if (-not $ready) { throw 'Timed out waiting for Slime selection and monster-frame-result.' }
  $p.Refresh(); $hwnd = $p.MainWindowHandle
  if ($hwnd -eq [IntPtr]::Zero) { throw 'No app window found.' }
  [void][DqixAccCapture]::SetWindowPos($hwnd, [IntPtr]::Zero, -2200, -1200, 1350, 850, 0x0010 -bor 0x0040)
  Start-Sleep -Milliseconds 2000
  Save-DqixWindow $hwnd (Join-Path $out 'slime-stand-a.png')
  Start-Sleep -Milliseconds 600
  Save-DqixWindow $hwnd (Join-Path $out 'slime-stand-b.png')
  Write-Output 'CAPTURED slime-stand-a.png slime-stand-b.png 1350x850'
} finally {
  $env:DQIX_AVALONIA_FLOW_DIAGNOSTICS = $oldFlow; $env:DQIX_RENDER_BACKEND = $oldBackend
  if (-not $p.HasExited) { [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(10000)) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue } }
}
```

### 4.3 Flow log checks

Paste the flow log content into `run.log`, then run the check script. It writes one
`PASS|item|detail` or `FAIL|item|detail` line per item into `checks.txt`.

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\slime'
$flowText = Get-Content -LiteralPath (Join-Path $out 'slime.flow.tsv') -Raw -ErrorAction Stop
$diagText = Get-Content -LiteralPath (Join-Path $out 'slime.diag.json') -Raw -ErrorAction Stop
$lines = New-Object System.Collections.Generic.List[string]
function Check([string]$Name, [bool]$Ok, [string]$Detail) {
  $lines.Add($(if ($Ok) { 'PASS' } else { 'FAIL' }) + '|' + $Name + '|' + $Detail)
}
Check 'A1-exe-hash' ((Get-Content -LiteralPath (Join-Path $out 'exe-sha256.txt') -Raw -ErrorAction SilentlyContinue) -match '^[0-9a-f]{64}\s*$') 'exe-sha256.txt'
Check 'A2-selection' ($flowText -match 'monster-selection[^\r\n]*id=monster:0001; found=True') 'monster-selection found=True'
Check 'A2b-diagnostics' ($diagText -match '"CurrentCategory"\s*:\s*"monsters"' -and $diagText -match '"SelectedAssetId"\s*:\s*"monster:0001"') 'diag monsters/monster:0001'
Check 'A3-model-resolved' ($flowText -match '(monster-context-resolution|monster-frame-request)[^\r\n]*z000a') 'z000a named'
$m = [regex]::Match($flowText, 'monster-model-loaded[^\r\n]*parts=(\d+); triangles=(\d+); textures=(\d+)')
Check 'A4-model-rendered' ($m.Success -and [int]$m.Groups[1].Value -gt 0 -and [int]$m.Groups[2].Value -gt 0 -and [int]$m.Groups[3].Value -ge 1) $(if ($m.Success) { $m.Value } else { 'monster-model-loaded line missing' })
$s = [regex]::Match($flowText, 'stand-clip-choice[^\r\n]*choice=([^;]+);[^\r\n]*frames=(\d+)')
Check 'A5-stand-clip' ($s.Success -and $s.Groups[1].Value.Trim() -ieq 'stand' -and [int]$s.Groups[2].Value -gt 0) $(if ($s.Success) { $s.Value } else { 'stand-clip-choice line missing' })
$f = [regex]::Match($flowText, 'monster-frame-result[^\r\n]*width=(\d+); height=(\d+); backend=([^;]+); reason=([^;\r\n]+)')
$okFrame = $f.Success -and [int]$f.Groups[1].Value -gt 0 -and [int]$f.Groups[2].Value -gt 0 -and $f.Groups[3].Value.Trim() -in @('software','opengl') -and $f.Groups[4].Value -notmatch 'fail|error|blank'
Check 'A6-first-frame' $okFrame $(if ($f.Success) { $f.Value } else { 'monster-frame-result line missing' })
$lines | Set-Content -LiteralPath (Join-Path $out 'checks.txt') -Encoding ASCII
$lines | ForEach-Object { Write-Output $_ }
```

### 4.4 Capture pixel checks (A7, A8, A9)

Run this block; it reads both PNGs and appends A7-A9 to `checks.txt` and `pixel-check.txt`.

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
    int nonBg = 0, blue = 0; var fgColors = new HashSet<int>();
    foreach (var p in counts) {
      int r = (p.Key >> 16) & 255, g = (p.Key >> 8) & 255, b = p.Key & 255;
      if (Math.Abs(r - mr) + Math.Abs(g - mg) + Math.Abs(b - mb) > 60) {
        nonBg += p.Value; fgColors.Add(p.Key);
        if (b - r >= 40 && b >= 100) blue += p.Value;
      }
    }
    return "W=" + w + ";H=" + h + ";TOTAL=" + total + ";NONBG=" + nonBg + ";BLUE=" + blue + ";FGCOLORS=" + fgColors.Count + ";MODAL=" + modal.ToString("X6");
  }
  public static int DiffPixels(string pathA, string pathB, int x0, int y0, int x1, int y1, int threshold) {
    int wa, ha, wb, hb; var a = Load(pathA, out wa, out ha); var b = Load(pathB, out wb, out hb);
    if (wa != wb || ha != hb) return -1;
    int diff = 0;
    for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) {
      int i = (y * wa + x) * 4;
      int d = Math.Abs(a[i] - b[i]) + Math.Abs(a[i+1] - b[i+1]) + Math.Abs(a[i+2] - b[i+2]);
      if (d > threshold) diff++;
    }
    return diff;
  }
}
"@ -ReferencedAssemblies System.Drawing
}
$out = 'J:\dqix-acceptance-2026-12-30\slime'
$sa = [DqixAccPixels]::CropStats((Join-Path $out 'slime-stand-a.png'), 360, 150, 1320, 700)
$sb = [DqixAccPixels]::CropStats((Join-Path $out 'slime-stand-b.png'), 360, 150, 1320, 700)
$diff = [DqixAccPixels]::DiffPixels((Join-Path $out 'slime-stand-a.png'), (Join-Path $out 'slime-stand-b.png'), 360, 150, 1320, 700, 30)
function ParseStat([string]$t, [string]$k) { $m = [regex]::Match($t, [regex]::Escape($k) + '=([^;]+)'); if ($m.Success) { return $m.Groups[1].Value } else { return '' } }
$sizeOk = ($sa -match '^W=1350;H=850;') -and ($sb -match '^W=1350;H=850;')
$nonBg = [int](ParseStat $sa 'NONBG'); $blue = [int](ParseStat $sa 'BLUE'); $fgColors = [int](ParseStat $sa 'FGCOLORS')
$a8 = $nonBg -ge 8000 -and $blue -ge 2000 -and ($blue * 100) -ge ($nonBg * 20) -and $fgColors -ge 64
$a9 = $diff -ge 300
$rows = @(
  ('A7=' + $(if ($sizeOk) { 'PASS' } else { 'FAIL' }) + ';A=' + $sa + ';B=' + $sb),
  ('A8=' + $(if ($a8) { 'PASS' } else { 'FAIL' }) + ';NONBG=' + $nonBg + ';BLUE=' + $blue + ';FGCOLORS=' + $fgColors),
  ('A9=' + $(if ($a9) { 'PASS' } else { 'FAIL' }) + ';DIFF=' + $diff)
)
$rows | Set-Content -LiteralPath (Join-Path $out 'pixel-check.txt') -Encoding ASCII
$rows | ForEach-Object { Write-Output $_ }
```

### 4.5 Result file

```powershell
$out = 'J:\dqix-acceptance-2026-12-30\slime'
$checks = @(Get-Content -LiteralPath (Join-Path $out 'checks.txt'))
$pixels = @(Get-Content -LiteralPath (Join-Path $out 'pixel-check.txt'))
$manual = @(Get-Content -LiteralPath (Join-Path $out 'manual-jay.txt') -ErrorAction SilentlyContinue)
$failed = @($checks | Where-Object { $_ -like 'FAIL|*' }) + @($pixels | Where-Object { $_ -match ':FAIL|=FAIL' }) + @($manual | Where-Object { $_ -like 'FAIL*' })
$result = if ($failed.Count -eq 0 -and $manual.Count -ge 10 -and @($manual | Where-Object { $_ -like 'PASS*' }).Count -eq $manual.Count) { 'RESULT: PASS' } else { 'RESULT: FAIL' }
$report = @($checks) + @($pixels) + @($manual) + @($result)
$report | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding ASCII
$result
```

## 5. MANUAL STEP - JAY ON HIS OWN SCREEN

This section needs Jay to look at the app on his screen. Run this launch command and leave
the window open. Do not use the capture helper here; it closes the app.

```powershell
Start-Process -FilePath 'J:\dqix-acceptance-2026-12-30\exe\DQIXAssetExplorer-c828bd7f9210261c1e06a002a327ac70e9dc3640.exe' -WorkingDirectory 'J:\dqix-acceptance-2026-12-30\exe' -ArgumentList '--workspace "C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f" --category monsters --select monster:0001 --prefs "J:\dqix-acceptance-2026-12-30\slime\manual.prefs.json" --width 1350 --height 850'
```

Jay writes one line per item into `J:\dqix-acceptance-2026-12-30\slime\manual-jay.txt`:
`PASS <item> :: <what he saw>` or `FAIL <item> :: <what he saw>`. What he must look at:

| Item | What Jay must look at (PASS rule) |
| --- | --- |
| `M1-stand-autoplays` | The model viewport shows the textured blue Slime when the window opens, and the frame counter changes at least twice in 2 seconds with the clip label `Stand`. |
| `M2-rotate-zoom` | Drag in the viewport changes the view angle and the wheel changes model size; the frame updates within 200 ms of the drag. |
| `M3-attack-once-return` | Click the `Attack` clip button: the clip changes to Attack, plays once, and the label and frames return to `Stand` within 2 seconds after it ends. |
| `M4-pause-restart` | Click `Pause`: the frame counter stops. Click the active clip button again: playback restarts from frame 0. |
| `M5-scrub-speed` | Drag the timeline slider: the displayed frame number changes to the slider value. Change speed from `1x` to `2x`: the frame counter advances about twice as fast. |
| `M6-switch-mid-play` | Start Attack, then select a different monster row while it plays: the new model appears and no Attack frame appears on it. Return to Slime: Stand plays again. |
| `M7-statistics` | Open the Statistics tab: rows show internal monster ID 1, bestiary number 1, model code `z000a`, HP 8, MP 2, Attack 10, Defence 7, Agility 7, Experience 2, Gold 4, common drop item 22000 chance 1/8, rare drop item 22087 chance 1/16. |
| `M8-clip-buttons` | The clip button area shows named buttons including `Stand` and `Attack`, with no `More` dropdown; all rows are reachable with the scroll area. |
| `M9-export-glb` | Use Export and save the textured GLB to `J:\dqix-acceptance-2026-12-30\slime\slime.glb`. The file exists and is larger than 10,000 bytes. Open it in Blender (manual step), and confirm the model has a Slime shape and a visible textured material. |
| `M10-reopen-repeat` | Close and reopen the app with the same command: Slime opens and Stand plays again without a blank viewport. |

## 6. Result record

Write `J:\dqix-acceptance-2026-12-30\slime\result.md` with: exe SHA-256, commit id of the
merged tree, the measured A8/A9 numbers, the flow values for A3-A6, and `RESULT: PASS` or
`RESULT: FAIL` with every failed item named. Do not mark PASS for an item that was not run.
