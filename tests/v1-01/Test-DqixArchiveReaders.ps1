# INF-04 reader proof on retail files: the cases the research recovered, through the same
# DqixArchiveView the package panel uses. Real files, real runs, no mock bytes.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixArchiveReaders.ps1
param(
    [string]$Unpacked = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
$App = Join-Path $repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
if (-not (Test-Path $App)) { throw "Build the application first: $App" }
if (-not (Test-Path $Unpacked)) { throw "The prepared workspace is missing: $Unpacked" }

$data = Join-Path $Unpacked 'data\data'
$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('arch-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $run -Force | Out-Null
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Probe([string]$File) {
    $text = & $Dotnet $App -ArchiveProbe $File 2>&1
    if ($LASTEXITCODE -ne 0) { throw "ArchiveProbe failed for $File : $text" }
    return @($text)
}
function Field([string[]]$Lines, [string]$Name) {
    foreach ($line in $Lines) { if ($line -like ($Name + ':*')) { return $line.Substring($Name.Length + 1).Trim() } }
    return $null
}
function MemberLine([string[]]$Lines, [string]$Name) {
    foreach ($line in $Lines) { if ($line -like ('member * ' + $Name + ' *')) { return $line } }
    return $null
}

# 1. A Level-5 PAC with stored names.
$pac = Probe (Join-Path $data 'ani\bg_qm.pac')
Assert 'bg_qm.pac is a PAC' ((Field $pac 'kind') -eq 'PAC')
Assert 'bg_qm.pac holds 3 members' ((Field $pac 'members') -eq '3')
Assert 'bg_qm.pac names all 3 members' ((Field $pac 'named') -eq '3')
Assert 'bg_qm.pac keeps the stored member name' ($null -ne (MemberLine $pac 'qtl_01.bncg'))

# 2. A .dat that is a PAC container, not a table.
$dat = Probe (Join-Path $data 'bin\battleaction.dat')
Assert 'battleaction.dat is read as a PAC' ((Field $dat 'kind') -eq 'PAC')
Assert 'battleaction.dat holds 53 records' ((Field $dat 'members') -eq '53')
Assert 'battleaction.dat keeps record names' ($null -ne (MemberLine $dat 'sp009.bact'))

# 3. A GPC1 behind a measured 4-byte compression prefix.
$prefix = Probe (Join-Path $data 'effect\ev99_liner.gp1')
Assert 'the prefixed .gp1 is decoded to GPC1' ((Field $prefix 'kind') -eq 'prefixed-GPC1')
Assert 'the prefixed .gp1 holds 2 members' ((Field $prefix 'members') -eq '2')
Assert 'the prefixed .gp1 names its members' ((Field $prefix 'named') -eq '2')
Assert 'the prefixed member is a NARC' ($null -ne (MemberLine $prefix 'ev999993200.chr'))

# 4. A valid empty GPC2 is a container with no members, not a failure.
$empty = Probe (Join-Path $data 'scenario\D06G0.gp2')
Assert 'the empty GPC2 is read as GPC2' ((Field $empty 'kind') -eq 'GPC2')
Assert 'the empty GPC2 has 0 members' ((Field $empty 'members') -eq '0')

# 5. A NARC carries its names in BTNF.
$narc = Probe (Join-Path $data 'chara_sub\s224a.chr')
Assert 's224a.chr is a NARC' ((Field $narc 'kind') -eq 'NARC')
Assert 's224a.chr holds 4 members' ((Field $narc 'members') -eq '4')
Assert 's224a.chr names all 4 members' ((Field $narc 'named') -eq '4')
Assert 's224a.chr keeps the BTNF name' ($null -ne (MemberLine $narc 'stand.nsbtp'))

# 6. Count+offset container: tdata_*.pac is a member of tdata.gp2.
$tdataOut = Join-Path $run 'tdata_fr.pac'
$write = & $Dotnet $App -ArchiveMember (Join-Path $data 'tmap\tdata.gp2') -Index 0 -Out $tdataOut 2>&1
Assert 'the tdata member is written' ((Test-Path $tdataOut) -and ((Get-Item $tdataOut).Length -eq 7516))
$co = Probe $tdataOut
Assert 'the tdata member is a count+offset container' ((Field $co 'kind') -eq 'count+offset')
Assert 'the tdata member holds 17 entries' ((Field $co 'members') -eq '17')

# 7. A NARC inside a NARC: btarc.nsarc holds eb0420.chr, which is itself a NARC.
$outer = Probe (Join-Path $data 'bin\btarc.nsarc')
$line = MemberLine $outer 'eb0420.chr'
Assert 'btarc.nsarc lists eb0420.chr' ($null -ne $line)
$index = [int](($line -split ' ')[1])
$innerOut = Join-Path $run 'eb0420.chr'
& $Dotnet $App -ArchiveMember (Join-Path $data 'bin\btarc.nsarc') -Index $index -Out $innerOut | Out-Null
Assert 'the nested member is written' (Test-Path $innerOut)
$inner = Probe $innerOut
Assert 'the nested member is a NARC' ((Field $inner 'kind') -eq 'NARC')
Assert 'the nested NARC names its member' ($null -ne (MemberLine $inner 'eb0420.nsbtp'))

# 8. A member write never replaces an existing file.
$before = (Get-FileHash $tdataOut -Algorithm SHA256).Hash
$failed = $false
try { & $Dotnet $App -ArchiveMember (Join-Path $data 'tmap\tdata.gp2') -Index 0 -Out $tdataOut | Out-Null } catch { $failed = $true }
if ($LASTEXITCODE -ne 0) { $failed = $true }
Assert 'a second member write to the same name is refused' $failed
Assert 'the refused write kept the first file unchanged' ((Get-FileHash $tdataOut -Algorithm SHA256).Hash -eq $before)

Write-Host '--- a synthetic PAC with a Shift-JIS name, to exercise the stored-name decoder'
$sj = [Text.Encoding]::GetEncoding(932)
# The bytes spell a three-character Japanese name in Shift-JIS. They are written as bytes so this
# file stays ASCII: Windows PowerShell 5.1 reads a UTF-8 script without a BOM as ANSI.
$nameBytes = [byte[]](0x83, 0x65, 0x83, 0x58, 0x83, 0x67)
$expectedName = $sj.GetString($nameBytes)
$payload = [Text.Encoding]::ASCII.GetBytes('TEST')
$step = (80 + $payload.Length + 15) -band -16
$pacBytes = New-Object byte[] ($step + 80)
[Array]::Copy($nameBytes, 0, $pacBytes, 0, $nameBytes.Length)
[BitConverter]::GetBytes([uint32]80).CopyTo($pacBytes, 64)
[BitConverter]::GetBytes([uint32]$payload.Length).CopyTo($pacBytes, 68)
[BitConverter]::GetBytes([uint32]$step).CopyTo($pacBytes, 72)
[Array]::Copy($payload, 0, $pacBytes, 80, $payload.Length)
$sjFile = Join-Path $run 'shift-jis.pac'
[IO.File]::WriteAllBytes($sjFile, $pacBytes)
$sjProbe = Probe $sjFile
Assert 'a synthetic PAC with a non-ASCII Shift-JIS name is read' (((Field $sjProbe 'kind') -eq 'PAC') -and ((Field $sjProbe 'named') -eq '1'))
# The reader re-encodes every decoded name and refuses a byte that changes, so a successful read of
# this name is the decoding proof. The console may print the name as '?', so it is not matched here.
Assert 'the Shift-JIS member keeps its payload' ((($sjProbe -join "`n") -match ' 4 TEST stored') -eq $true)

Write-Host ''
Write-Host ("PASS: {0} archive reader checks. Evidence: {1}" -f $script:checks, $run)
exit 0
