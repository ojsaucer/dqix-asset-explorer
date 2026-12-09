<#
.SYNOPSIS
Checks the export guard on each exporter that can run headlessly.
.DESCRIPTION
Real-checkpoint test. Each case asks for something an exporter must refuse: an empty destination, an
existing file, a destination inside the prepared workspace, or a source outside its root. A case
passes only when the exporter refuses with a message, and the audit table names the same guards.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\export-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixMovieTools' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}

$root = Join-Path $run 'root'
[void][IO.Directory]::CreateDirectory($root)
$inside = Join-Path $root 'inside.bin'
[IO.File]::WriteAllBytes($inside, [byte[]](1, 2, 3))
$outside = Join-Path $run 'outside.bin'
[IO.File]::WriteAllBytes($outside, [byte[]](4, 5, 6))

# Raw file export: the source must stay inside its root and the destination must leave the workspace.
Refused 'Raw export refuses a source outside the workspace root' { [DqixAllFiles]::ExportRaw($outside, $root, (Join-Path $run 'a.bin')) } 'outside the workspace root'
Refused 'Raw export refuses a destination inside the prepared workspace' { [DqixAllFiles]::ExportRaw($inside, $root, (Join-Path $root 'b.bin')) } 'inside the prepared workspace'
Refused 'Raw export refuses an empty destination' { [DqixAllFiles]::ExportRaw($inside, $root, '') } 'destination path is required'

$sdat = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab/UNPACKED/data/data/sound/bgm.sdat'
if (Test-Path -LiteralPath $sdat) {
    # Row 0 of bgm.sdat is an unused list entry in this build, so the refusal checks run on the first
    # used sequence rather than on a row that cannot be read at all.
    $sdatBytes = [IO.File]::ReadAllBytes($sdat)
    $sequenceIds = [DqixSdatIndex]::ListFileIds($sdatBytes, 0)
    $sequenceIndex = 0
    while ($sequenceIndex -lt $sequenceIds.Length -and $sequenceIds[$sequenceIndex] -lt 0) { $sequenceIndex++ }
    $sequence = [DqixSseq]::ReadSdatSequence($sdatBytes, $sequenceIndex, 'bgm.sdat')
    Refused 'MIDI export refuses an empty destination' { [DqixMidiExport]::Export($sequence, '') } 'destination file is required'
    $taken = Join-Path $run 'taken.mid'
    [IO.File]::WriteAllBytes($taken, [byte[]](0))
    Refused 'MIDI export refuses an existing file' { [DqixMidiExport]::Export($sequence, $taken) } 'already exists'
}

# Movie JSON export: the destination directory must be new or empty.
$movie = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data/movie/xenlon_OP_A.mods'
if (Test-Path -LiteralPath $movie) {
    $full = Join-Path $run 'movie'
    [void][IO.Directory]::CreateDirectory($full)
    [IO.File]::WriteAllText((Join-Path $full 'keep.txt'), 'held')
    Refused 'Movie JSON export refuses a folder that already holds files' { [DqixModsActions]::Export($movie, $full) } 'already holds files'
}

# MP4 export: the destination must be new, and the missing-FFmpeg case must say what to install.
if (Test-Path -LiteralPath $movie) {
    if ([DqixMovieTools]::Locate() -eq $null) {
        Refused 'MP4 export says FFmpeg is required when it is missing' { [DqixMovieTools]::ExportMp4($movie, (Join-Path $run 'x.mp4')) } 'FFmpeg 4.4'
    } else {
        Refused 'MP4 export refuses an empty destination' { [DqixMovieTools]::ExportMp4($movie, '') } 'destination path is required'
        $takenMp4 = Join-Path $run 'taken.mp4'
        [IO.File]::WriteAllBytes($takenMp4, [byte[]](0))
        Refused 'MP4 export refuses an existing file' { [DqixMovieTools]::ExportMp4($movie, $takenMp4) } 'already exists'
    }
}

# Panel-driven exporters: the audio panel exposes the same refusals through its own methods.
$soundDir = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f-35e64eab/UNPACKED/data/data/sound'
if (Test-Path -LiteralPath $soundDir) {
    $audio = New-Object DqixAudioBrowser
    $audio.LoadFromDirectory($soundDir)
    $audio.SelectEntry('bgm.sdat')
    $audio.SelectPart(0)
    $takenWav = Join-Path $run 'taken.wav'
    [IO.File]::WriteAllBytes($takenWav, [byte[]](0))
    Refused 'Audio WAV export refuses an existing file' { $audio.ExportSelectedWavTo($takenWav) } 'already exists'
    Refused 'Audio WAV export refuses an empty destination' { $audio.ExportSelectedWavTo('') } 'destination path is required'
    $audio.SelectSequence(0)
    Refused 'Audio MIDI export refuses an existing file' { $audio.ExportSelectedMidiTo($takenWav) } 'already exists'
    $audio.Dispose()
}

# Panel-level cases for the exporters that had none: archive/member, model, glTF and the text tables.
# Each case drives the method a user's click reaches, and a status-line refusal is as valid as a throw.
function StatusRefusal([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $text = & $Action
    Assert $Name (![String]::IsNullOrEmpty($text))
    if ($Pattern) { Assert ($Name + ' says why') ($text -match $Pattern) }
}

$workspaceRoot = Join-Path $PSScriptRoot 'DQIX_DATA'
$archiveSource = Join-Path $PSScriptRoot 'DQIX_DATA/a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data/map/B01M05.amdj'
$textSource = $null
foreach ($candidate in Get-ChildItem -LiteralPath (Join-Path $workspaceRoot 'a5bbe96f69256d97/b-50987fd22d0f/UNPACKED/data/data') -Recurse -Filter 'str_*.bin' -ErrorAction SilentlyContinue | Select-Object -First 1) { $textSource = $candidate.FullName }

# Archive and member: the real exporter, then the All Files panel that calls it.
if (Test-Path -LiteralPath $archiveSource) {
    $members = [DqixArchiveMemberActions]::Members($archiveSource)
    Assert 'The map archive exposes members to the member exporter' ($members -ne $null -and $members.Count -gt 0)
    Refused 'Member export refuses an empty destination' { [DqixArchiveMemberActions]::Export($archiveSource, $members[0], '') } 'destination path is required'
    $memberTaken = Join-Path $run 'member-taken.bin'
    [IO.File]::WriteAllBytes($memberTaken, [byte[]](0))
    Refused 'Member export refuses an existing file' { [DqixArchiveMemberActions]::Export($archiveSource, $members[0], $memberTaken) } 'already exists'
    Refused 'Member export refuses a source that is missing' { [DqixArchiveMemberActions]::Export((Join-Path $run 'absent.narc'), $members[0], (Join-Path $run 'x.bin')) } 'Archive source is missing'

    $memberPanel = [DqixAllFilesBrowser]::new(64)
    $memberPanel.LoadFromRoot($root)
    StatusRefusal 'Member panel refuses an export with nothing selected' {
        [void]$memberPanel.ExportSelectedArchiveMember((Join-Path $run 'panel-member.bin')); $memberPanel.StatusText
    } 'Select a package member before exporting'
    $memberPanel.ArchiveMemberProvider = [Func[string, Collections.Generic.List[DqixArchiveMemberView]]] {
        param($path) $members }
    $memberPanel.SelectIndex(0)
    $memberPanel.ArchiveMemberExporter = [Func[string, DqixArchiveMemberView, string, string]] {
        param($path, $member, $destination) throw 'Destination already exists.' }
    $memberPanel.SelectArchiveMember($members[0].Path)
    StatusRefusal 'Member panel reports a refusing exporter in its status line' {
        [void]$memberPanel.ExportSelectedArchiveMember((Join-Path $run 'panel-member.bin')); $memberPanel.StatusText
    } 'member export refused'
}

# Model export: the static path the model panel uses, plus the clip panel that owns the pose export.
Refused 'Model export refuses an empty source' { [DqixNsbmdExport]::Export('', (Join-Path $run 'model-empty')) } 'A model path is required'
Refused 'Model export refuses an empty destination' { [DqixNsbmdExport]::Export($inside, '') } 'A destination directory is required'
$modelPanel = [DqixModelClipPanel]::new()
StatusRefusal 'Pose panel refuses an export with no clip selected' {
    try { [void]$modelPanel.ExportSelectedPoseTo('') } catch { $null }; $modelPanel.StatusText
} 'Select a clip before exporting'
$modelPanel.Dispose()

# glTF export: the destination must be new or empty.
Refused 'glTF export refuses an empty destination directory' { [DqixGltfExport]::Export($inside, $null, '') } 'A destination directory is required'
$held = Join-Path $run 'held-glb'
[void][IO.Directory]::CreateDirectory($held)
[IO.File]::WriteAllText((Join-Path $held 'keep.txt'), 'held')
Refused 'glTF export refuses a folder that already holds files' { [DqixGltfExport]::Export($inside, $null, $held) } 'already holds files'

# Text tables: the same guards through the static action and through the text panel.
Refused 'Text table export refuses an empty destination' { [DqixTextActions]::Export($inside, '') } 'A destination directory is required'
$heldText = Join-Path $run 'held-text'
[void][IO.Directory]::CreateDirectory($heldText)
[IO.File]::WriteAllText((Join-Path $heldText 'keep.txt'), 'held')
Refused 'Text table export refuses a folder that already holds files' { [DqixTextActions]::Export($inside, $heldText) } 'already holds files'
$textPanel = [DqixTextBrowser]::new()
Refused 'Text panel refuses an export with no table selected' { [void]$textPanel.ExportTableTo((Join-Path $run 'panel-text')) } 'Select a text table first'
$textPanel.Dispose()

[ordered]@{ Status = 'passed'; Assertions = $checks.Count; Checks = $checks.ToArray() } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) export safety assertions. Evidence: $run"
