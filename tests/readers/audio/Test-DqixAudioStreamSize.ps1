# Focused real-data check for the SDAT stream size defect:
# DqixAudioInventory.ReadStream used to set stream.Size = 0, so the native export path
# wrote 0 bytes. This test reads the real bgm.sdat from the accepted workspace and
# checks that each STRM has its FAT size, that SelectedNativeBytes/ExportSelectedNativeTo
# return the exact stored resource bytes, that the native export button stays enabled, and
# that stream decode still works. It also checks the desktop viewer guard no longer forces
# STRM parts to metadata only.
# Read-only over the workspace; writes only under -TestRoot. Needs Windows PowerShell -STA.
[CmdletBinding()]
param(
    [string]$Workspace = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$TestRoot,
    [string]$Root
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-audio-stream-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
$soundDir = Join-Path $Workspace 'UNPACKED\data\data\sound'
$bgmPath = Join-Path $soundDir 'bgm.sdat'
if (!(Test-Path -LiteralPath $bgmPath -PathType Leaf)) { throw "Real bgm.sdat not found: $bgmPath" }
if ($null -eq ('DqixSdat' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }

$script:passed = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:passed++
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

$bytes = [IO.File]::ReadAllBytes($bgmPath)
$archive = [DqixSdat]::Read($bytes, 'bgm.sdat')
Assert 'real bgm.sdat lists 3 streams' ($archive.Streams.Count -eq 3)

$browser = [DqixAudioBrowser]::new()
try {
    $browser.LoadFromDirectory($soundDir)
    $browser.SelectEntry('bgm.sdat')
    Assert 'the audio panel lists the streams with the samples' ($browser.PartCount -eq 726)
    Assert 'the first part is STRM #0' ($browser.SelectedPartLabel -match '^STRM #0')
    $expectedPart = 0
    foreach ($stream in $archive.Streams) {
        $idx = $stream.Index
        Assert "STRM #$idx reports a positive FAT size" ($stream.Size -gt 0)
        Assert "STRM #$idx stays inside the file" ($stream.Offset -ge 0 -and $stream.Offset + $stream.Size -le $bytes.Length)
        Assert "STRM #$idx starts with the STRM stamp" ([Text.Encoding]::ASCII.GetString($bytes, $stream.Offset, 4) -eq 'STRM')
        $stored = [byte[]]::new($stream.Size)
        [Array]::Copy($bytes, $stream.Offset, $stored, 0, $stream.Size)
        $storedHash = Get-Sha256Bytes $stored

        $browser.SelectPart($expectedPart)
        Assert "part $expectedPart selects STRM #$idx" ($browser.SelectedPartLabel -match ("^STRM #" + $idx + ":"))
        $nativeButton = $browser.Controls.Find('ExportAudioNative', $true)[0]
        Assert "STRM #$idx keeps the native export button enabled" ($null -ne $nativeButton -and $nativeButton.Enabled -and $nativeButton.Text -eq 'Export native')
        $native = $browser.SelectedNativeBytes()
        Assert "STRM #$idx SelectedNativeBytes returns the stored resource bytes" ($native.Length -eq $stream.Size -and (Get-Sha256Bytes $native) -eq $storedHash)

        $outPath = Join-Path $run ("strm-$idx.bin")
        $exportHash = $browser.ExportSelectedNativeTo($outPath)
        $onDisk = [IO.File]::ReadAllBytes($outPath)
        Assert "STRM #$idx native export writes the stored resource bytes" ($onDisk.Length -eq $stream.Size -and $exportHash -eq $storedHash)

        $decoded = [DqixAudioDecode]::DecodeStream($bytes, $stream)
        Assert "STRM #$idx still decodes with the positive size" ($decoded.Length -eq $stream.NumSamples * $stream.Channels)
        Write-Host ("STRM #{0}: offset {1}, size {2} bytes, SHA-256 {3}" -f $idx, $stream.Offset, $stream.Size, $storedHash)
        $expectedPart++
    }
} finally {
    $browser.Dispose()
}

# Guard removal: the desktop viewer must not force STRM parts to metadata only. Only a
# selection whose native bytes are empty may disable the button.
$viewerSource = [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\DqixTextureViewer.cs'))
$guardMatch = [regex]::Match($viewerSource, '(?s)private void RefreshAudioNativeGuard\(\)\s*\{(?<body>.*?)\r?\n    \}')
Assert 'the desktop viewer has the audio native guard' $guardMatch.Success
$guardBody = $guardMatch.Groups['body'].Value
Assert 'the guard no longer forces STRM parts to metadata only' ($guardBody -notmatch 'StartsWith\("STRM"' -and $guardBody -notmatch 'metadataOnly\s*=\s*true')
Assert 'the guard still disables a zero-byte native selection' ($guardBody -match 'SelectedNativeBytes\(\)\.Length == 0')
Assert 'the guard label no longer names an SDAT stream part' ($guardBody -notmatch 'SDAT stream part')
Assert 'the audio status no longer says native formats are metadata-only' ($viewerSource -notmatch 'native formats are metadata-only')
Assert 'the audio heading and navigation no longer label audio as metadata only' ($viewerSource -notmatch 'Audio - metadata and bounded WAV' -and $viewerSource -notmatch 'Metadata / PCM WAV')

Write-Host ("PASS: {0} SDAT stream size checks (real bgm.sdat, 3 streams, positive FAT sizes, native bytes match resource, native button enabled, guard narrowed, decode intact)." -f $script:passed)
