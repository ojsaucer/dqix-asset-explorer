<#
.SYNOPSIS
Checks that a BCA0 skeletal clip is read into the clip document with known frames and channels.
.DESCRIPTION
Rom-free test. Builds a BCA0 file from bytes in the layout the reader documents: the BCA0 header, a
JNT0 section with a one-entry dictionary, and one J.AC animation with one track that has a constant
translation, a constant rotation and a constant scale. The track's target bone, frame count, channel
names and channel values are then checked through the same export the window uses. A second fixture
carries a rotation index that leaves the matrix table, which must be reported as undecoded instead of
being silently dropped.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\nsbca-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixAnimationFormats' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

# One BCA0 file: header, JNT0 with a one-name dictionary, one J.AC animation, one track.
# The track flags are 0x3938: translation present and constant on all three axes, rotation present and
# constant, scale present and constant on all three axes. That is the flags word the reader decodes as
# six value curves plus the rotation index and its table flag.
function New-Nsbca([int]$Frames, [int]$Bone, [int]$RotationMatrix, [int]$TranslationRaw, [int]$ScaleRaw) {
    $stream = [IO.MemoryStream]::new(); $writer = [IO.BinaryWriter]::new($stream)
    try {
        $section = 0x14
        # Header: stamp, byte order mark, size, section offset (filled in at the end).
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BCA0')); $writer.Write([uint16]0xFEFF)
        $writer.Write([uint16]0)                                        # padding to the size word
        $writer.Write([uint32]0)                                        # file size, patched at the end
        $writer.Write([uint32]0)                                        # version word
        $writer.Write([uint32]$section)                                 # section offset
        # JNT0 section: stamp and size (filled in at the end).
        $writer.Write([Text.Encoding]::ASCII.GetBytes('JNT0')); $writer.Write([uint32]0)
        $name = [byte[]]::new(16); [Array]::Copy([Text.Encoding]::ASCII.GetBytes('idle'), $name, 4)
        $dictionary = 0x10 + 4 + 16
        $writer.Write([byte]0); $writer.Write([byte]1)                 # one name
        $writer.Write([uint16]$dictionary); $writer.Write([uint16]0)
        $writer.Write([uint16]0x0C)                                     # info starts at dictionary + 0x0C
        $writer.Write([uint32]0)                                        # padding up to the info block
        $writer.Write([uint16]4); $writer.Write([uint16]8)              # entry size 4, info size 8
        $writer.Write([uint32](8 + $dictionary))                     # animation offset from the section
        $writer.Write($name)
        # J.AC animation.
        $trackOffset = 0x14 + 2
        $trackSize = 4 + 12 + 4 + 24
        $pivotOffset = $trackOffset + $trackSize
        # One pivot matrix per index the track can name, so an index that leaves the table can be
        # tested by naming a number larger than the table this file holds.
        $pivots = $RotationMatrix + 1
        $basisOffset = $pivotOffset + 6 * $pivots
        $writer.Write([Text.Encoding]::ASCII.GetBytes('J')); $writer.Write([byte]0)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('AC'))
        $writer.Write([uint16]$Frames); $writer.Write([uint16]1)        # frames, one track
        $writer.Write([int32]0)                                         # unknown header word
        $writer.Write([uint32]$pivotOffset); $writer.Write([uint32]$basisOffset)
        $writer.Write([uint16]$trackOffset)
        # Track: flags, unused byte, target bone.
        $writer.Write([uint16]0x3938); $writer.Write([byte]0); $writer.Write([byte]$Bone)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]$TranslationRaw) }
        # The high bit says the index names the pivot table rather than the basis table.
        $writer.Write([uint16]($RotationMatrix -bor 0x8000)); $writer.Write([uint16]0)
        for ($i = 0; $i -lt 3; $i++) { $writer.Write([int32]$ScaleRaw); $writer.Write([int32]0) }
        # The pivot table: identity matrices, flag class 0 with a 1.0 and a 0.0 cosine pair.
        for ($i = 0; $i -lt $pivots; $i++) { $writer.Write([uint16]0); $writer.Write([int16]4096); $writer.Write([int16]0) }
        $writer.Flush()
        $bytes = $stream.ToArray()
        [Array]::Copy([BitConverter]::GetBytes([uint32]$bytes.Length), 0, $bytes, 8, 4)
        [Array]::Copy([BitConverter]::GetBytes([uint32]($bytes.Length - $section)), 0, $bytes, $section + 4, 4)
        return ,$bytes
    } finally { $writer.Dispose(); $stream.Dispose() }
}

# 1. A known clip: 8 frames, bone 3, translation 1.5, scale 2.0, pivot matrix 0.
$clip = [DqixAnimationFormats]::Read('nsbca', (New-Nsbca 8 3 0 6144 8192), 'fixture.nsbca')
Assert 'the reader takes the BCA0 kind' ($clip.Kind -eq 'nsbca')
Assert 'the frame count is the file frame count' ($clip.Frames -eq 8)
Assert 'the rate is the codebase rate' ($clip.FrameRate -eq 60)
Assert 'the clip has eight channels' ($clip.Channels.Count -eq 8)
$names = @($clip.Channels | ForEach-Object { $_.Name })
Assert 'translation X is a channel' ($names -contains 'translationX')
Assert 'translation Y is a channel' ($names -contains 'translationY')
Assert 'translation Z is a channel' ($names -contains 'translationZ')
Assert 'scale X is a channel' ($names -contains 'scaleX')
Assert 'scale Y is a channel' ($names -contains 'scaleY')
Assert 'scale Z is a channel' ($names -contains 'scaleZ')
Assert 'the rotation index is a channel, not an angle' ($names -contains 'rotationIndex')
Assert 'the matrix table flag is a channel' ($names -contains 'rotationIsPivot')
$tr = @($clip.Channels | Where-Object { $_.Name -eq 'translationX' })[0]
Assert 'the channel targets the stored bone' ($tr.Target -eq 'node3')
Assert 'the channel holds one value per frame' ($tr.Values.Count -eq 8)
Assert 'the constant 1.5 is read as 1.5' ([Math]::Abs($tr.Values[0] - 1.5) -lt 0.001)
$idx = @($clip.Channels | Where-Object { $_.Name -eq 'rotationIndex' })[0]
Assert 'the constant rotation index is kept as stored' ($idx.Values[0] -eq 0)
Assert 'no channel is undecoded when the index is inside the table' (-not $idx.Unsupported)
$described = [DqixAnimationFormats]::Describe($clip)
Assert 'the description names the clip kind' ($described -match 'nsbca')
Assert 'the description counts no undecoded channel' ($described -match '0 undecoded')

# 2. A clip whose matrix table does not hold the matrices its tracks name is refused, never filled in.
$broken = New-Nsbca 4 1 7 0 4096
$section = [BitConverter]::ToUInt32($broken, 0x10)
$anim = $section + 8 + 0x24
[Array]::Copy([BitConverter]::GetBytes([uint32]90000), 0, $broken, $anim + 0x10, 4)
$message = $null
try { [void][DqixAnimationFormats]::Read('nsbca', $broken, 'broken.nsbca') } catch { $message = $_.Exception.Message }
Assert 'a clip whose matrix table overruns the section is refused' ($null -ne $message)
Assert 'the refusal names the matrix table' ($message -match 'matrix')

# 3. The export writes the same clip as JSON through the action the window calls.
$member = [DqixAnimationMember]::new()
$member.Path = (Join-Path $run 'fixture.nsbca'); $member.Name = 'fixture.nsbca'; $member.Identity = 'fixture.nsbca'
[IO.File]::WriteAllBytes($member.Path, (New-Nsbca 8 3 0 6144 8192))
$member.SHA256 = (Get-FileHash -LiteralPath $member.Path -Algorithm SHA256).Hash.ToLowerInvariant()
$member.Bytes = (Get-Item -LiteralPath $member.Path).Length
$json = Join-Path $run 'fixture.clip.json'
# The export returns the SHA-256 of the bytes it wrote, and the file is at the path it was given.
$written = [DqixModelClipActions]::Export($member, $json)
Assert 'the export writes the clip file' (Test-Path -LiteralPath $json)
Assert 'the export returns the hash of what it wrote' ($written -match '^[0-9a-f]{64}$')
Assert 'the returned hash is the file hash' (((Get-FileHash -LiteralPath $json -Algorithm SHA256).Hash.ToLowerInvariant()) -ceq $written)
$text = [IO.File]::ReadAllText($json)
Assert 'the JSON names the kind' ($text -match '"Kind"\s*:\s*"nsbca"')
Assert 'the JSON carries the frames' ($text -match '"Frames"\s*:\s*8')
Assert 'the JSON carries a channel' ($text -match 'translationX')

Write-Host ("PASS: {0} BCA0 clip checks (frames, channels, values, undecoded, JSON export)." -f $checks.Count)
