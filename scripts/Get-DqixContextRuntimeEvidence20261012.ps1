[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$UnpackedDirectory,
    [string]$OutputPath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if($UnpackedDirectory -and !$RomRoot){$RomRoot=$UnpackedDirectory}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence\runtime-context.json')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputPath) { throw 'Runtime evidence output must be fresh.' }
if (!('DqixOverlayEvidence' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixOverlayEvidence.cs" }
$root = (Resolve-Path -LiteralPath $RomRoot).Path.TrimEnd('\')
$header = [IO.File]::ReadAllBytes("$root\header.bin")
$arm = [IO.File]::ReadAllBytes("$root\arm9.bin")
$stored = [BitConverter]::ToUInt32($header,0x2c)
if ([BitConverter]::ToUInt32($header,0x28) -ne 0x02000000 -or $arm.Length -ne $stored+12 -or
    [BitConverter]::ToUInt32($arm,$stored) -ne [Convert]::ToUInt32('DEC00621',16)) { throw 'Unexpected USA ARM9 origin/module footer.' }
$payload = [byte[]]::new($stored)
[Array]::Copy($arm,$payload,$stored)
$image = [DqixOverlayEvidence]::DecodeBlz($payload,$payload.Length+[BitConverter]::ToUInt32($payload,$payload.Length-4))
$strings = [Collections.Generic.List[object]]::new()
foreach ($spec in @(
    @(0x020f0434,24,'Character trick archive pattern'),
    @(0x020f044c,16,'Localized trick SPR pattern'),
    @(0x020f045c,11,'Unlocalized trick SPR pattern'),
    @(0x020f0467,16,'Trick sprite outer archive'),
    @(0x020ef7c4,16,'Eight-window sprite resource pattern'),
    @(0x020efb68,16,'Damage-number sprite source name')
)) {
    $strings.Add([pscustomobject]@{
        Module='arm9'; Address=('0x{0:X8}' -f $spec[0]); Role=$spec[2]
        Value=[DqixOverlayEvidence]::ReadAsciiString($image,$spec[0]-0x02000000,$spec[1])
    })
}
$table = [IO.File]::ReadAllBytes("$root\y9.bin")
$overlays = [Collections.Generic.List[object]]::new()
foreach ($id in 0,17) {
    $offsets = @(for ($p=0; $p -le $table.Length-32; $p+=32) { if ([BitConverter]::ToUInt32($table,$p) -eq $id) { $p } })
    if ($offsets.Count -ne 1) { throw 'Missing or duplicated overlay record.' }
    $p = $offsets[0]; $origin=[BitConverter]::ToUInt32($table,$p+4); $size=[BitConverter]::ToUInt32($table,$p+8)
    $packed=[BitConverter]::ToUInt32($table,$p+28)
    $path=Join-Path "$root\overlay" ('overlay_{0:D4}.bin' -f $id)
    $bytes=[IO.File]::ReadAllBytes($path)
    if (($packed -shr 24) -ne 1 -or ($packed -band 0xffffff) -ne $bytes.Length) { throw 'Unexpected compressed overlay mapping.' }
    $decoded=[DqixOverlayEvidence]::DecodeBlz($bytes,$size)
    $overlays.Add([pscustomobject]@{ Id=$id; Origin=('0x{0:X8}' -f $origin); InitializedBytes=$size; SourceSHA256=(Get-FileHash $path -Algorithm SHA256).Hash })
    if ($id -eq 0) {
        $strings.Add([pscustomobject]@{ Module='overlay0'; Address='0x02183A5A'; Role='Battle resource archive'
            Value=[DqixOverlayEvidence]::ReadAsciiString($decoded,0x02183a5a-$origin,21) })
    }
    else {
        foreach ($spec in @(@(0x021d76a6,21,'Field cast archive format'),@(0x021d76bf,10,'Placement member selector'),@(0x021d76c9,8,'Cast member selector'))) {
            $strings.Add([pscustomobject]@{ Module='overlay17'; Address=('0x{0:X8}' -f $spec[0]); Role=$spec[2]
                Value=[DqixOverlayEvidence]::ReadAsciiString($decoded,$spec[0]-$origin,$spec[1]) })
        }
    }
}
[ordered]@{
    SchemaVersion=1; DecompCommit='cfa6f3853d38bec8283798dde99c1dc13ead5c13'
    HeaderSHA256=(Get-FileHash "$root\header.bin" -Algorithm SHA256).Hash
    Arm9SHA256=(Get-FileHash "$root\arm9.bin" -Algorithm SHA256).Hash
    RuntimeTableSHA256=(Get-FileHash "$root\y9.bin" -Algorithm SHA256).Hash
    Arm9StoredBytes=$stored; Arm9DecodedBytes=$image.Length
    ResolvedStrings=@($strings.ToArray()); Overlays=@($overlays.ToArray())
    References=@('src/Combat/Main/func_0205308c.cpp:42-100','src/Combat/Main/LoadEightEntriesFromTable.cpp:14-27','src/Combat/Overlay_0/func_ov000_02166a94.cpp:68-149','src/Combat/Overlay_17/func_ov017_021a2c14.cpp:72-122','config/usa/arm9/symbols.txt','config/usa/arm9/overlays/ov000/symbols.txt','config/usa/arm9/overlays/ov017/symbols.txt')
    PublicationPerformed=$false; Limitation='Exact runtime context only; no language, palette, layout or individual identity inference.'
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Resolved $($strings.Count) pinned runtime context strings without exporting raw image bytes."
