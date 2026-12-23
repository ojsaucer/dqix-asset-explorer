[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -Path @('DqixRomImport.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixExportRules.cs','DqixGp2Extractor.cs','DqixArchiveExtraction.cs' | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) })
$run=Join-Path $env:TEMP ('opencode\dqix-managed-import-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."}
function U16([byte[]]$B,[int]$P,[uint16]$N){[BitConverter]::GetBytes($N).CopyTo($B,$P)}
function U32([byte[]]$B,[int]$P,[uint32]$N){[BitConverter]::GetBytes($N).CopyTo($B,$P)}
function Text([byte[]]$B,[int]$P,[string]$S){[Text.Encoding]::ASCII.GetBytes($S).CopyTo($B,$P)}
# One named NARC member, authored bytes only.
$narc=[byte[]]::new(76)
Text $narc 0 'NARC';U16 $narc 4 0xFFFE;U16 $narc 6 0x100;U32 $narc 8 76;U16 $narc 12 16;U16 $narc 14 3
Text $narc 16 'BTAF';U32 $narc 20 20;U16 $narc 24 1;U32 $narc 32 4
Text $narc 36 'BTNF';U32 $narc 40 28;U32 $narc 44 8;U16 $narc 50 1;$narc[52]=8;Text $narc 53 'part.spr'
Text $narc 64 'GMIF';U32 $narc 68 12;Text $narc 72 'AAAA'
$out=Join-Path $run 'narc';$preserved=[DqixArchiveExtraction]::ExtractNarc($narc,$out)
Assert ([IO.File]::ReadAllText((Join-Path $out 'part.spr')) -ceq 'AAAA') 'Managed NARC lost the source filename or bytes.'
Assert $preserved 'Safe native name unexpectedly used a fallback.'
Reject {[DqixArchiveExtraction]::ExtractNarc($narc,$out)} 'already exists'
$unsafe=[byte[]]$narc.Clone();$unsafe[52]=2;Text $unsafe 53 '..';$unsafe[55]=0
$unsafeOut=Join-Path $run 'unsafe-narc';$preserved=[DqixArchiveExtraction]::ExtractNarc($unsafe,$unsafeOut)
Assert (!$preserved -and [IO.File]::ReadAllText((Join-Path $unsafeOut '0000.bin')) -ceq 'AAAA') 'Unsafe native name did not retain a safe, exact indexed payload.'
# One uncompressed GPC1 member with independently constructed metadata.
$gpc=[byte[]]::new(44);Text $gpc 0 'GPC1';U16 $gpc 4 1;U16 $gpc 6 5;U16 $gpc 8 8;U16 $gpc 10 10;U16 $gpc 12 3;U16 $gpc 14 2;U32 $gpc 16 1
U32 $gpc 20 ([DqixGpcVerifier]::NameCRC([Text.Encoding]::ASCII.GetBytes('p.spr')));U32 $gpc 28 4;Text $gpc 32 'p.spr';Text $gpc 40 'AAAA'
$gpcOut=Join-Path $run 'gpc';[DqixArchiveExtraction]::ExtractGpc($gpc,$gpcOut)
Assert ([IO.File]::ReadAllText((Join-Path $gpcOut 'p.spr')) -ceq 'AAAA') 'Managed GPC lost filename or bytes.'
# Minimal structurally valid NDS filesystem; deliberately not a real game image.
$rom=[byte[]]::new(1024);Text $rom 0 'SYNTHETIC';Text $rom 12 'YDQE'
U32 $rom 0x20 640;U32 $rom 0x2C 4;Text $rom 640 'ARM9';U32 $rom 644 ([uint32]::Parse('DEC00621',[Globalization.NumberStyles]::HexNumber))
U32 $rom 0x40 512;U32 $rom 0x44 64;U32 $rom 0x48 576;U32 $rom 0x4C 8
U32 $rom 512 8;U16 $rom 518 1;$rom[520]=8;Text $rom 521 'part.spr'
U32 $rom 576 700;U32 $rom 580 704;Text $rom 700 'AAAA'
$romPath=Join-Path $run 'synthetic.nds';[IO.File]::WriteAllBytes($romPath,$rom)
$identity=[DqixRomImport]::Read($romPath)
Assert $identity.Supported 'Synthetic USA code did not parse.'
$data=Join-Path $run 'data'
$count=[DqixRomImport]::ExtractRom($identity,$romPath,$data,[Threading.CancellationToken]::None,$null)
Assert ($count -eq 1 -and [IO.File]::ReadAllText((Join-Path $data 'UNPACKED\data\part.spr')) -ceq 'AAAA') 'ROM extraction lost native identity.'
Assert ((Get-Item -LiteralPath (Join-Path $data 'UNPACKED\arm9.bin')).Length -eq 16) 'Nitro ARM9 footer was not retained.'
Reject {[DqixRomImport]::ExtractRom($identity,$romPath,$data,[Threading.CancellationToken]::None,$null)} 'fresh'
$rom[700]=66;[IO.File]::WriteAllBytes($romPath,$rom)
Reject {[DqixRomImport]::ExtractRom($identity,$romPath,(Join-Path $run 'changed'),[Threading.CancellationToken]::None,$null)} 'ROM changed'
$multi=Join-Path $run 'multiple-roms'
$a=& "$PSScriptRoot\Extract-DqixRom.ps1" -RomPath $romPath -Workspace $multi
$rom[700]=67;[IO.File]::WriteAllBytes($romPath,$rom)
$b=& "$PSScriptRoot\Extract-DqixRom.ps1" -RomPath $romPath -Workspace $multi
Assert ($a.DataWorkspace -ine $b.DataWorkspace -and $a.RomSHA256 -cne $b.RomSHA256) 'Two ROM identities shared an extraction scope.'
Assert ($b.InputDirectory -ieq (Join-Path $b.DataWorkspace 'UNPACKED\data')) 'Extractor did not return its exact filesystem root.'
$rom[520]=2;Text $rom 521 '..';$rom[523]=0;[IO.File]::WriteAllBytes($romPath,$rom);$bad=[DqixRomImport]::Read($romPath)
Reject {[DqixRomImport]::ExtractRom($bad,$romPath,(Join-Path $run 'unsafe-rom'),[Threading.CancellationToken]::None,$null)} 'Unsafe ROM'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject {[DqixRomImport]::ExtractRom($bad,$romPath,(Join-Path $run 'cancelled'),$cancel.Token,$null)} 'cancel'}finally{$cancel.Dispose()}
Write-Output "PASS: $checks managed archive/ROM import checks. Synthetic fixtures retained: $run"
