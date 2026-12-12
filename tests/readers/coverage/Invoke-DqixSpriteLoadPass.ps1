# Sprite loader pass: run the application's own `.spr` loader over every `sprite` row.
#
# Read-only. Each row is read at its true ROM offset and passed to
# `DqixSpritePreview.Load(bytes, censusSHA256, false)`, the same call the viewer makes. A row counts
# as loaded only when that call returns without an exception. The loader's commit is recorded, so the
# claim says which code proved it.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Census,
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$CodeRoot,
    [string]$Out = (Join-Path $env:TEMP 'a03-spr')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out | Out-Null }
Add-Type -Path @(
    (Join-Path $CodeRoot 'DqixExportRules.cs'),
    (Join-Path $CodeRoot 'DqixGraphics.cs'),
    (Join-Path $CodeRoot 'DqixSpritePreview.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions', 'System.Drawing') -ErrorAction Stop

$rows = @(Import-Csv -LiteralPath $Census)
$byPath = @{}
foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$path, [int]$guard) {
    if ($memo.ContainsKey($path)) { return $memo[$path] }
    $r = $byPath[$path]; $o = [long]$r.offset
    if ([int]$r.depth -gt 0) { $o = $o + (AbsOffset ([string]$r.container) ($guard - 1)) }
    $memo[$path] = $o; return $o
}

$sprite = @($rows | Where-Object { $_.family -eq 'sprite' })
$rom = [IO.File]::Open($RomPath, 'Open', 'Read', 'ReadWrite')
$res = New-Object System.Collections.Generic.List[object]
$ok = 0; $bad = 0
$reasons = @{}
foreach ($r in $sprite) {
    $size = [int]$r.size
    $buf = New-Object byte[] $size
    $rom.Position = (AbsOffset ([string]$r.path) 32)
    $got = 0
    while ($got -lt $size) { $k = $rom.Read($buf, $got, $size - $got); if ($k -le 0) { break }; $got += $k }
    $status = 'refused'; $reason = ''; $wrapper = ''
    try {
        $doc = [DqixSpritePreview]::Load($buf, [string]$r.sha256, $false)
        $status = 'loaded'
    }
    catch {
        $reason = $_.Exception.Message
        # A wrapped row carries the size-x8 prefix, then the payload with its own hash. Retry on the
        # payload only when that prefix is present; nothing is guessed.
        if ($size -ge 6 -and $buf[4] -eq 0) {
            $u = [BitConverter]::ToUInt32($buf, 0)
            if ([long]($u -shr 3) -eq $size) {
                $payload = New-Object byte[] ($size - 5)
                [Array]::Copy($buf, 5, $payload, 0, $size - 5)
                $ph = -join ([Security.Cryptography.SHA256]::Create().ComputeHash($payload) | ForEach-Object { $_.ToString('x2') })
                try {
                    $doc = [DqixSpritePreview]::Load($payload, $ph, $false)
                    $status = 'loaded-after-wrapper'; $reason = ''; $wrapper = 'size-x8 + zero byte, payload at +5'
                }
                catch { $reason = $_.Exception.Message }
            }
        }
        if ($status -eq 'loaded-after-wrapper') { }
        elseif ([string]::IsNullOrEmpty($reason)) { $reason = 'unknown' }
        if ($status -ne 'loaded-after-wrapper') {
            if ($reason.Length -gt 90) { $reason = $reason.Substring(0, 90) }
            if (-not $reasons.ContainsKey($reason)) { $reasons[$reason] = 0 }; $reasons[$reason]++
        }
    }
    if ($status -eq 'loaded' -or $status -eq 'loaded-after-wrapper') { $ok++ } else { $bad++ }
    $res.Add([pscustomobject]@{ path = $r.path; layer = $r.layer; size = $size; status = $status; wrapper = $wrapper; reason = $reason })
}
$rom.Dispose()
$commit = (& git -C $CodeRoot rev-parse --short HEAD 2>$null)
$res | Export-Csv -LiteralPath (Join-Path $Out 'sprite-loads.csv') -NoTypeInformation -Encoding UTF8
$summary = [pscustomobject]@{
    schema = 'dqix-sprite-load-1'; loader_commit = "$commit"; rows = $sprite.Count
    loaded = $ok; refused = $bad
    refusal_reasons = @($reasons.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 10 | ForEach-Object { "$($_.Value) x $($_.Name)" })
}
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'sprite-load-summary.json') -Encoding UTF8
$summary | ConvertTo-Json -Depth 4 | Write-Output
exit 0
