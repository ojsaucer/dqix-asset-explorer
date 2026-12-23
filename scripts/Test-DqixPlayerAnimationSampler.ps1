[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$samplerSource = Get-Content -LiteralPath (Join-Path $root 'src\DqixDesktop\Player\DqixPlayerAnimationSampler.cs') -Raw
$modelStub = 'public sealed class DqixModelClip { public string Name; public double Duration; }'
Add-Type -TypeDefinition ($samplerSource + "`r`n" + $modelStub) -ReferencedAssemblies @('System.Drawing','System.Core')
$clip = [DqixModelClip]::new(); $clip.Name = 'stand'; $clip.Duration = 2.0
$seen = [Collections.Generic.List[double]]::new()
$render = [Func[double,System.Drawing.Bitmap]] { param($seconds)
    $seen.Add($seconds)
    $b = [Drawing.Bitmap]::new(4, 3, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $v = [int]([Math]::Round($seconds * 1000))
    for ($y = 0; $y -lt 3; $y++) { for ($x = 0; $x -lt 4; $x++) { $b.SetPixel($x, $y, [Drawing.Color]::FromArgb(255, (($v + $x) -band 255), (($v + $y) -band 255), $v -band 255)) } }
    return $b
}
$a = [DqixPlayerAnimationSampler]::Capture($clip, 0.25, 0.75, 3, $render)
if ($a.FrameCount -ne 3 -or $a.NormalizedTimes[0] -ne 0.25 -or $a.NormalizedTimes[2] -ne 0.75) { throw 'normalized sample endpoints are incorrect' }
if ($seen[0] -ne 0.5 -or $seen[2] -ne 1.5) { throw 'normalized times were not converted to clip seconds' }
$b = [DqixPlayerAnimationSampler]::Capture($clip, 0.25, 0.75, 3, $render)
if (($a.FrameSHA256 -join ',') -ne ($b.FrameSHA256 -join ',')) { throw 'sampling is not deterministic' }
$failed = $false
try { [DqixPlayerAnimationSampler]::NormalizedTime(0.8, 0.2, 0, 2) | Out-Null } catch { $failed = $true }
if (!$failed) { throw 'reversed normalized range was accepted' }
Write-Output 'PASS: deterministic normalized player animation sampler'
