<#
.SYNOPSIS
Verifies the read-only area-model <-> map-file association manifest analyzer and generator.
.DESCRIPTION
Three layers. (1) Synthetic fixture cases build minimal BMBL/BMDJ scripts in PowerShell,
run DqixAreaModelManifest.Analyze on directly constructed archives and guard the mirrored
loader rules (record kinds, companion selection, mask/bank resolution, placement links,
blockers, unmatched scripts, unattached members). (2) Real-area pilots (F02, S03, B01M05)
compare the analyzer against an independent raw-instruction oracle and pinned per-record
values. (3) The generator runs against a copied mini tree and the real UNPACKED tree; guard
runs pin the fresh-directory, inside-inputs and unknown-area rejections, the filtered run
pins the O00a shared-AMBL association plus index statuses, and the full survey pins every total,
the blocked inventory and the B06M03/C04M10 duplicate-archive pair (the source of the
4328 vs 4321 files.csv coverage gap). No original archive, inventory or cache file is
written; protected inputs are re-hashed at the end.
Run in a fresh Windows PowerShell 5.1 process (for example:
powershell -NoProfile -File .\Test-DqixAreaModelManifest.ps1).
#>
[CmdletBinding()]
param([switch]$SkipFullSurvey)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if('DqixAreaModelManifest' -as [type]){throw 'Run in a fresh PowerShell process.'}
$tokens=$null;$parseErrors=$null
$null=[Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\Get-DqixAreaModelManifest.ps1",[ref]$tokens,[ref]$parseErrors)
if(@($parseErrors).Count -gt 0){throw "Syntax error in Get-DqixAreaModelManifest.ps1: $($parseErrors[0].Message)"}
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths @("$PSScriptRoot\src\DqixDesktop\Maps\DqixAreaModelManifest.cs")
$token=[Threading.CancellationToken]::None
$unpacked=Join-Path $PSScriptRoot 'UNPACKED'
$mapRoot=Join-Path $unpacked 'data\data\map'
$generator=Join-Path $PSScriptRoot 'Get-DqixAreaModelManifest.ps1'
$checks=0
function Assert([string]$Name,[bool]$Passed){
    $script:checks++
    if(!$Passed){throw "FAIL: $Name"}
    Write-Host "PASS: $Name"
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $text=''
    try{& $Action|Out-Null}catch{$text=$_.Exception.ToString()}
    $script:checks++
    if($text -notmatch $Pattern){throw "FAIL: $Name ($text)"}
    Write-Host "PASS: $Name"
}
function Compare-Lists([string]$Name,$Expected,$Actual){
    $e=@($Expected|Sort-Object)
    $a=@($Actual|Sort-Object)
    $ok=$e.Count -eq $a.Count
    if($ok){for($i=0;$i -lt $e.Count;$i++){if($e[$i] -cne $a[$i]){$ok=$false;break}}}
    if(!$ok){Write-Host ("  oracle: "+($e -join ' ; '));Write-Host ("  actual: "+($a -join ' ; '))}
    Assert $Name $ok
}
function New-Op([int]$Opcode,[object[]]$Arguments){return [pscustomobject]@{Opcode=$Opcode;Args=@($Arguments)}}
function New-IntArg([int]$Value){return [pscustomobject]@{Kind=1;Value=$Value}}
function New-TextArg([string]$Value){return [pscustomobject]@{Kind=0;Value=$Value}}
function New-NumberArg([double]$Value){return [pscustomobject]@{Kind=2;Value=[single]$Value}}
function New-GroupOp([string]$Name,[double]$X=0,[double]$Y=0,[double]$Z=0){return (New-Op 0x65 @((New-IntArg 0),(New-NumberArg $X),(New-NumberArg $Y),(New-NumberArg $Z),(New-TextArg $Name)))}
function New-BankOp([string]$Name){return (New-Op 0x6c @((New-IntArg 0),(New-TextArg $Name)))}
function New-RecordOp([int]$Key,[string]$Name,[int]$Flags=0,[int]$Mask=0){return (New-Op 0x6c @((New-IntArg $Key),(New-TextArg $Name),(New-IntArg $Flags),(New-IntArg $Mask)))}
function New-NameOp([string]$Name){return (New-Op 0x70 @((New-TextArg $Name)))}
function New-PlacementOp([int]$Key,[int]$Resource,[double]$X,[double]$Y,[double]$Z,[int]$Parent){return (New-Op 0x6f @((New-IntArg $Key),(New-IntArg $Resource),(New-NumberArg $X),(New-NumberArg $Y),(New-NumberArg $Z),(New-IntArg $Parent),(New-IntArg 0)))}
function New-DqixScriptBytes([object[]]$Instructions){
    $strings=[IO.MemoryStream]::new()
    $blocks=[Collections.Generic.List[byte[]]]::new()
    foreach($item in $Instructions){
        $argc=@($item.Args).Count
        if($argc -gt 8){throw 'Fixture instruction argument limit.'}
        $tagBytes=[int][Math]::Ceiling($argc/4.0)
        $argOffset=(3+$tagBytes+3) -band (-bnot 3)
        $block=[byte[]]::new($argOffset+$argc*4)
        [BitConverter]::GetBytes([uint16]$item.Opcode).CopyTo($block,0)
        $block[2]=[byte]$argc
        for($i=0;$i -lt $argc;$i++){
            $arg=$item.Args[$i]
            $tagIndex=3+[int][Math]::Floor($i/4)
            $block[$tagIndex]=$block[$tagIndex] -bor ([byte]$arg.Kind -shl (2*($i%4)))
            $value=0
            if($arg.Kind -eq 1){$value=[int]$arg.Value}
            elseif($arg.Kind -eq 2){$value=[BitConverter]::ToInt32([BitConverter]::GetBytes([single]$arg.Value),0)}
            else{
                $text=[string]$arg.Value
                if($text.Length -eq 0){$value=-1}
                else{$value=[int]$strings.Position;$bytes=[Text.Encoding]::GetEncoding(932).GetBytes($text);$strings.Write($bytes,0,$bytes.Length);$strings.WriteByte(0)}
            }
            [BitConverter]::GetBytes([int]$value).CopyTo($block,$argOffset+$i*4)
        }
        $blocks.Add($block)
    }
    $bodyLength=0
    foreach($b in $blocks){$bodyLength+=$b.Length}
    $head=[byte[]]::new(16)
    [BitConverter]::GetBytes([int]$Instructions.Count).CopyTo($head,0)
    [BitConverter]::GetBytes([int](16+$bodyLength)).CopyTo($head,4)
    [BitConverter]::GetBytes([int]$strings.Length).CopyTo($head,8)
    $stream=[IO.MemoryStream]::new()
    $stream.Write($head,0,16)
    foreach($b in $blocks){$stream.Write($b,0,$b.Length)}
    $stringBytes=$strings.ToArray();$stream.Write($stringBytes,0,$stringBytes.Length)
    return $stream.ToArray()
}
function New-Sig([string]$Signature){return [byte[]]([Text.Encoding]::ASCII.GetBytes($Signature)+[byte[]]::new(12))}
function New-Bmd0([string]$Signature='BMD0'){return (New-Sig $Signature)}
function New-Member([string]$Name,[byte[]]$Data){return [pscustomobject]@{Name=$Name;Data=$Data}}
function New-DqixArchive([string]$Name,[object[]]$Members){
    $archive=[DqixAreaScenes+Archive]::new()
    $archive.Path=$Name;$archive.SHA256=('0'*64)
    $index=0
    foreach($entry in $Members){
        $member=[DqixAreaScenes+Member]::new()
        $member.Name=$entry.Name;$member.Data=$entry.Data;$member.Index=$index;$member.Offset=(16+8*$index)
        $member.StoredLength=$entry.Data.Length
        $member.StoredHash=[DqixAssetContainers]::Hash($entry.Data)
        $member.NativeHash=[DqixAssetContainers]::Hash($entry.Data)
        $archive.Members.Add($member.Name,$member)
        $index++
    }
    return $archive
}
function Get-FixtureResult([object[]]$AmblMembers,[object[]]$AmdjMembers){
    return [DqixAreaModelManifest]::Analyze((New-DqixArchive 'fixture.ambl' $AmblMembers),(New-DqixArchive 'fixture.amdj' $AmdjMembers),$token)
}
function Get-Decl($Result,[string]$Name){
    $match=@($Result.Declarations|Where-Object {$_.Name -ceq $Name})
    if($match.Count -ne 1){throw "FAIL: expected exactly one declaration for $Name (found $($match.Count))."}
    return $match[0]
}
function Assert-Companion([string]$Name,$Declaration,[string]$Extension,[bool]$Stored,[int]$Flag,[int]$Slot){
    $match=@($Declaration.Companions|Where-Object {$_.Extension -ceq $Extension})
    Assert $Name ($match.Count -eq 1 -and $match[0].Flag -eq $Flag -and $match[0].Slot -eq $Slot -and (($null -ne $match[0].Member) -eq $Stored))
}
Assert 'Analyzer exposes the manifest format version' ([DqixAreaModelManifest]::Version -ceq 'dqix-area-model-manifest-1')
Assert 'Association basis is pinned to declaration records' ([DqixAreaModelManifest]::AssociationBasis.StartsWith('Declarations only:') -and [DqixAreaModelManifest]::AssociationBasis.Contains('0x6c') -and [DqixAreaModelManifest]::AssociationBasis.Contains('unattached'))
Reject 'Null AMBL archives reject' {[DqixAreaModelManifest]::Analyze($null,(New-DqixArchive 'x.amdj' @()),$token)} 'ArgumentNullException|amdjd|ambl|Value cannot be null'
$cancelSource=[Threading.CancellationTokenSource]::new()
try{
    $cancelSource.Cancel()
    $cancelled=$false
    try{[void][DqixAreaModelManifest]::Analyze((New-DqixArchive 'c.ambl' @((New-Member 'TEST.bmbl' (New-DqixScriptBytes @((New-GroupOp 'TEST')))))),(New-DqixArchive 'c.amdj' @()),$cancelSource.Token)}catch{if(($_.Exception -is [OperationCanceledException]) -or ($_.Exception.InnerException -is [OperationCanceledException])){$cancelled=$true}}
    Assert 'Analyzer observes cancellation' $cancelled
}finally{$cancelSource.Dispose()}

Write-Host '--- synthetic declaration scan'
$bmd0=New-Bmd0
$testScript=New-DqixScriptBytes @(
    (New-NameOp 'TESTBANK')
    (New-RecordOp 0 'TESTM0000')
    (New-RecordOp 1 'TESTM0001' 16)
    (New-RecordOp 2 'TESA0000')
    (New-RecordOp 3 'TESTM0002' 65 1)
    (New-RecordOp 4 'TESTM0003' 8)
    (New-PlacementOp 0 3 1.0001 20.5 30.75 7)
    (New-PlacementOp 5 99 1.0 -2.0 3.0 9))
$ambl=@(
    (New-Member 'TEST.bmbl' (New-DqixScriptBytes @(
        (New-GroupOp 'TEST' 1.5 -2.0 4.0)
        (New-BankOp 'TESTBANK')
        (New-Op 0x6d @()))))
    (New-Member 'TESTBANK.nsbtx' (New-Sig 'BTX0')))
$amdj=@(
    (New-Member 'TEST.bmdj' $testScript)
    (New-Member 'OTHER.bmdj' (New-DqixScriptBytes @((New-RecordOp 0 'GHOSTMODEL'))))
    (New-Member 'TESTM0000.nsbmd' $bmd0)
    (New-Member 'TESTM0001.nsbmd' $bmd0)
    (New-Member 'TESTM0002.nsbmd' $bmd0)
    (New-Member 'TESTM0002.nsbca' (New-Sig 'BCA0'))
    (New-Member 'TESTM0003.nsbmd' $bmd0)
    (New-Member 'GHOSTMODEL.nsbmd' $bmd0)
    (New-Member 'TESTM9999.nsbmd' $bmd0))
$r=Get-FixtureResult $ambl $amdj
Assert 'Fixture A is supported without blockers' ($r.Supported -eq $true -and $r.Blockers.Count -eq 0)
Assert 'Fixture A reads the BMBL group and position' ($r.Groups.Count -eq 1 -and $r.Groups[0].Name -ceq 'TEST' -and $r.Groups[0].X -eq 1.5 -and $r.Groups[0].Y -eq -2.0 -and $r.Groups[0].Z -eq 4.0)
Assert 'Fixture A attaches the matched script to its group' ($r.Groups[0].Scripts.Count -eq 1 -and $r.Groups[0].Scripts[0] -ceq 'TEST.bmdj')
Assert 'Fixture A resolves the shared bank identity' ($r.Banks.Count -eq 1 -and $r.Banks[0].Name -ceq 'TESTBANK' -and $r.Banks[0].Member.Name -ceq 'TESTBANK.nsbtx' -and $r.Banks[0].Member.Signature -ceq 'BTX0')
Assert 'Fixture A lists matched and unmatched scripts in archive order' ($r.Scripts.Count -eq 2 -and $r.Scripts[0].Name -ceq 'TEST.bmdj' -and $r.Scripts[0].Matched -eq $true -and $r.Scripts[0].MemberSHA256 -ceq [DqixAssetContainers]::Hash($testScript) -and $r.Scripts[0].Names.Count -eq 1 -and $r.Scripts[0].Names[0] -ceq 'TESTBANK' -and $r.Scripts[1].Name -ceq 'OTHER.bmdj' -and $r.Scripts[1].Matched -eq $false)
Assert 'Fixture A scans only the matched script' ($r.Declarations.Count -eq 5 -and @($r.Declarations|Where-Object {$_.Name -ceq 'GHOSTMODEL'}).Count -eq 0)
$d0=Get-Decl $r 'TESTM0000'
Assert 'Fixture A keeps the plain model record' ($d0.Group -ceq 'TEST' -and $d0.Script -ceq 'TEST.bmdj' -and $d0.Key -eq 0 -and $d0.Kind -ceq 'model' -and $d0.Flags -eq 0 -and $d0.Mask -eq 0 -and $null -ne $d0.Model -and $d0.Model.Name -ceq 'TESTM0000.nsbmd' -and $d0.NativeModelValid -eq $true -and $d0.Companions.Count -eq 0 -and ($d0.PlacementKeys -join ',') -ceq '')
$d1=Get-Decl $r 'TESTM0001'
Assert 'Fixture A flags &16 records as packages' ($d1.Kind -ceq 'package' -and $d1.Flags -eq 16 -and $d1.Companions.Count -eq 1)
Assert-Companion 'Fixture A looks up the unstored BCFG package slot' $d1 'bcfg' $false 16 -1
$d2=Get-Decl $r 'TESA0000'
Assert 'Fixture A classifies name[3]==A records as collisions' ($d2.Kind -ceq 'collision' -and $null -eq $d2.Model -and $d2.Companions.Count -eq 0)
$d3=Get-Decl $r 'TESTM0002'
Assert 'Fixture A masks record flags to six bits' ($d3.Flags -eq 1 -and $d3.Mask -eq 1 -and $null -eq $d3.Unavailable)
Assert-Companion 'Fixture A selects the stored skeletal companion' $d3 'nsbca' $true 1 0
$d4=Get-Decl $r 'TESTM0003'
Assert-Companion 'Fixture A records an unstored pattern companion' $d4 'nsbtp' $false 8 2
Assert 'Fixture A truncates placement positions to 1/4096' ($r.Scripts[0].Placements.Count -eq 2 -and $r.Scripts[0].Placements[0].Key -eq 0 -and $r.Scripts[0].Placements[0].Resource -eq 3 -and $r.Scripts[0].Placements[0].Parent -eq 7 -and $r.Scripts[0].Placements[0].Flags -eq 15 -and $r.Scripts[0].Placements[0].X -eq 1.0 -and $r.Scripts[0].Placements[0].Y -eq 20.5 -and $r.Scripts[0].Placements[0].Z -eq 30.75 -and $r.Scripts[0].Placements[0].ResourceName -ceq 'TESTM0002')
Assert 'Fixture A keeps unresolved placement resources explicit' ($r.Scripts[0].Placements[1].Key -eq 5 -and $r.Scripts[0].Placements[1].Resource -eq 99 -and $null -eq $r.Scripts[0].Placements[1].ResourceName -and ($d4.PlacementKeys -join ',') -ceq '')
Assert 'Fixture A reports stored-but-undeclared models in archive order' ($r.Unattached.Count -eq 2 -and $r.Unattached[0].Name -ceq 'GHOSTMODEL.nsbmd' -and $r.Unattached[1].Name -ceq 'TESTM9999.nsbmd')
$all=@($r.Declarations|Where-Object {$_.PlacementKeys.Count -gt 0})
Assert 'Fixture A links each placement to its declaration' ($all.Count -eq 1 -and $all[0].Name -ceq 'TESTM0002' -and ($all[0].PlacementKeys -join ',') -ceq '0')
Write-Host '--- synthetic blockers and unavailable records'
$ambl=@(
    (New-Member 'TEST.bmbl' (New-DqixScriptBytes @((New-GroupOp 'TEST'),(New-BankOp 'GONEBANK')))))
$r=Get-FixtureResult $ambl @()
Assert 'Fixture B blocks on a missing declared bank' ($r.Supported -eq $false -and $r.Blockers.Count -eq 1 -and $r.Blockers[0] -ceq 'Missing BMBL shared texture bank: GONEBANK' -and $r.Banks.Count -eq 0)
$r=Get-FixtureResult @() @()
Assert 'Fixture C blocks when no BMBL groups exist' ($r.Supported -eq $false -and $r.Blockers.Count -eq 1 -and $r.Blockers[0] -ceq 'No supported BMBL scene groups.')
Write-Host '--- synthetic bank alias resolution'
$ambl=@(
    (New-Member 'F.bmbl' (New-DqixScriptBytes @((New-GroupOp 'F02'),(New-BankOp 'F020M00T1'))))
    (New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX0')))
$r=Get-FixtureResult $ambl @(
    (New-Member 'F02.bmdj' (New-DqixScriptBytes @((New-NameOp 'F020M00T1'),(New-RecordOp 0 'F020M0001' 0 1))))
    (New-Member 'F020M0001.nsbmd' $bmd0))
Assert 'Unique leading-zero bank alias is accepted when no exact stored bank exists' ($r.Supported -eq $true -and $r.Blockers.Count -eq 0 -and $r.Banks.Count -eq 1 -and $r.Banks[0].Name -ceq 'F020M00T1' -and $r.Banks[0].StoredName -ceq 'F20M00T1' -and $r.Banks[0].Aliased -eq $true -and $null -ne $r.Banks[0].Member -and $r.Banks[0].Member.Name -ceq 'F20M00T1.nsbtx' -and $null -eq $r.Declarations[0].Unavailable)
$aliasAmbl=New-DqixArchive 'alias.ambl' @((New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX0')))
$aliasStored=$null;$aliasError=$null
$aliasMember=[DqixAreaScenes]::ResolveBankMember($aliasAmbl,'F020M00T1',[ref]$aliasStored,[ref]$aliasError)
Assert 'Loader resolves the same unique alias' ($null -ne $aliasMember -and $aliasMember.Name -ceq 'F20M00T1.nsbtx' -and $aliasStored -ceq 'F20M00T1' -and $null -eq $aliasError)
$ambl=@(
    (New-Member 'F.bmbl' (New-DqixScriptBytes @((New-GroupOp 'F02'),(New-BankOp 'F020M00T1'))))
    (New-Member 'F020M00T1.nsbtx' (New-Sig 'BTX0'))
    (New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX1')))
$r=Get-FixtureResult $ambl @()
Assert 'Exact stored bank wins over an alias candidate' ($r.Supported -eq $true -and $r.Banks.Count -eq 1 -and $r.Banks[0].StoredName -ceq 'F020M00T1' -and $r.Banks[0].Aliased -eq $false -and $r.Banks[0].Member.Name -ceq 'F020M00T1.nsbtx')
$aliasAmbl=New-DqixArchive 'alias.ambl' @((New-Member 'F020M00T1.nsbtx' (New-Sig 'BTX0')),(New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX1')))
$aliasStored=$null;$aliasError=$null
$aliasMember=[DqixAreaScenes]::ResolveBankMember($aliasAmbl,'F020M00T1',[ref]$aliasStored,[ref]$aliasError)
Assert 'Loader prefers the exact stored bank' ($null -ne $aliasMember -and $aliasMember.Name -ceq 'F020M00T1.nsbtx' -and $aliasStored -ceq 'F020M00T1' -and $null -eq $aliasError)
$ambl=@(
    (New-Member 'F.bmbl' (New-DqixScriptBytes @((New-GroupOp 'F02'),(New-BankOp 'F020M00T1'))))
    (New-Member 'F20M00T2.nsbtx' (New-Sig 'BTX0')))
$r=Get-FixtureResult $ambl @()
Assert 'Zero alias matches keeps the area blocked' ($r.Supported -eq $false -and $r.Banks.Count -eq 0 -and $r.Blockers.Count -eq 1 -and $r.Blockers[0] -ceq 'Missing BMBL shared texture bank: F020M00T1')
$ambl=@(
    (New-Member 'F.bmbl' (New-DqixScriptBytes @((New-GroupOp 'F02'),(New-BankOp 'F020M00T1'))))
    (New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX0'))
    (New-Member 'F0020M00T1.nsbtx' (New-Sig 'BTX0')))
$r=Get-FixtureResult $ambl @()
Assert 'Multiple alias matches keep the area blocked and name the candidates' ($r.Supported -eq $false -and $r.Banks.Count -eq 0 -and $r.Blockers.Count -eq 1 -and $r.Blockers[0] -ceq 'Ambiguous BMBL shared texture bank alias: F020M00T1 matches F0020M00T1,F20M00T1.')
$aliasAmbl=New-DqixArchive 'alias.ambl' @((New-Member 'F20M00T1.nsbtx' (New-Sig 'BTX0')),(New-Member 'F0020M00T1.nsbtx' (New-Sig 'BTX0')))
$aliasStored=$null;$aliasError=$null
$aliasMember=[DqixAreaScenes]::ResolveBankMember($aliasAmbl,'F020M00T1',[ref]$aliasStored,[ref]$aliasError)
Assert 'Loader refuses an ambiguous bank alias' ($null -eq $aliasMember -and $aliasError -ceq 'Ambiguous BMBL shared texture bank alias: F020M00T1 matches F0020M00T1,F20M00T1.')
$r=Get-FixtureResult @((New-Member 'TEST.bmbl' ([byte[]]::new(8)))) @()
Assert 'Fixture H records a malformed BMBL and the empty group scan' ($r.Supported -eq $false -and $r.Blockers.Count -eq 2 -and $r.Blockers[0] -ceq 'TEST.bmbl: raw: Truncated area data.' -and $r.Blockers[1] -ceq 'No supported BMBL scene groups.')

$ambl=@((New-Member 'TEST.bmbl' (New-DqixScriptBytes @((New-GroupOp 'TEST'),(New-BankOp 'TESTBANK')))),(New-Member 'TESTBANK.nsbtx' (New-Sig 'BTX0')))
$failures=@(
    @{Name='duplicate resource keys';Script=(New-DqixScriptBytes @((New-RecordOp 0 'TESTM0000'),(New-RecordOp 0 'TESTM0001')));Message='Duplicate/invalid BMDJ resource.'},
    @{Name='resource alternatives';Script=(New-DqixScriptBytes @((New-Op 0x72 @())));Message='Resource alternatives require a newer scene loader.'},
    @{Name='unknown opcodes';Script=(New-DqixScriptBytes @((New-Op 0x99 @())));Message='Unknown BMDJ opcode: 153'},
    @{Name='unsupported placement dialects';Script=(New-DqixScriptBytes @((New-Op 0x6f @((New-IntArg 0),(New-IntArg 1),(New-NumberArg 0),(New-NumberArg 0),(New-NumberArg 0),(New-IntArg 0)))));Message='Unsupported BMDJ placement dialect.'},
    @{Name='duplicate placement keys';Script=(New-DqixScriptBytes @((New-PlacementOp 0 0 0 0 0 0),(New-PlacementOp 0 0 0 0 0 0)));Message='Duplicate BMDJ placement key.'},
    @{Name='overloaded name lists';Script=(New-DqixScriptBytes @((New-NameOp 'A'),(New-NameOp 'B'),(New-NameOp 'C'),(New-NameOp 'D'),(New-NameOp 'E'),(New-NameOp 'F'),(New-NameOp 'G'),(New-NameOp 'H'),(New-NameOp 'I')));Message='Scene group bounds.'},
    @{Name='nonfinite arguments';Script=(New-DqixScriptBytes @((New-Op 0x6d @((New-NumberArg ([double]::NaN))))));Message='raw: Nonfinite scene argument.'})
foreach($case in $failures){
    $r=Get-FixtureResult $ambl @((New-Member 'TEST.bmdj' $case.Script))
    Assert ("Fixture D records " + $case.Name + " as a blocker") ($r.Supported -eq $false -and $r.Declarations.Count -eq 0 -and $r.Scripts[0].Blockers.Count -eq 1 -and $r.Scripts[0].Blockers[0] -ceq $case.Message -and $r.Blockers[0] -ceq ('TEST.bmdj: '+$case.Message))
}
$r=Get-FixtureResult $ambl @((New-Member 'TEST.bmdj' (New-DqixScriptBytes @((New-NameOp 'A'),(New-NameOp 'B'),(New-NameOp 'C'),(New-NameOp 'D'),(New-NameOp 'E'),(New-NameOp 'F'),(New-NameOp 'G'),(New-NameOp 'H'),(New-NameOp 'I')))))
Assert 'Fixture D keeps partially scanned name findings' ($r.Scripts[0].Names.Count -eq 9)

Write-Host '--- synthetic record-level unavailable states'
$ambl=@(
    (New-Member 'E.bmbl' (New-DqixScriptBytes @((New-GroupOp 'E'),(New-BankOp 'TSTB0'),(New-BankOp 'TSTB0X'))))
    (New-Member 'TSTB0.nsbtx' (New-Sig 'BTX0'))
    (New-Member 'TSTB0X.nsbtx' (New-Sig 'BTX0')))
$r=Get-FixtureResult $ambl @((New-Member 'E.bmdj' (New-DqixScriptBytes @((New-NameOp 'TSTB0'),(New-RecordOp 0 'E0000000' 0 1)))),(New-Member 'E0000000.nsbmd' $bmd0))
Assert 'Fixture E1 keeps the stored model but flags an ambiguous bank' ($r.Supported -eq $true -and $r.Declarations.Count -eq 1 -and $null -ne $r.Declarations[0].Model -and $r.Declarations[0].Unavailable -ceq 'Ambiguous BMDJ texture bank selection.')
$ambl=@((New-Member 'E.bmbl' (New-DqixScriptBytes @((New-GroupOp 'E'),(New-BankOp 'BANK')))),(New-Member 'BANK.nsbtx' (New-Sig 'BTX0')))
$r=Get-FixtureResult $ambl @((New-Member 'E.bmdj' (New-DqixScriptBytes @((New-NameOp 'BANK'),(New-RecordOp 0 'E0000000' 0 2)))))
Assert 'Fixture E2 flags a mask bit without a BMDJ name' ($r.Supported -eq $true -and $r.Declarations[0].Unavailable -ceq 'Texture bank mask references missing BMDJ name.')
$r=Get-FixtureResult $ambl @((New-Member 'E.bmdj' (New-DqixScriptBytes @((New-NameOp 'QQQBANK'),(New-RecordOp 0 'E0000000' 0 1)))))
Assert 'Fixture E3 flags a bank the AMBL never loaded' ($r.Supported -eq $true -and $r.Declarations[0].Unavailable -ceq 'BMDJ texture bank is not loaded by AMBL.')

$ambl=@((New-Member 'F.bmbl' (New-DqixScriptBytes @((New-GroupOp 'F')))))
$r=Get-FixtureResult $ambl @(
    (New-Member 'F.bmdj' (New-DqixScriptBytes @(
        (New-Op 0x6c @((New-IntArg 0),(New-TextArg 'MISSINGMODEL')))
        (New-RecordOp 1 'BADMODEL'))))
    (New-Member 'BADMODEL.nsbmd' (New-Sig 'JUNK')))
Assert 'Fixture F reports missing members without a model identity' ($r.Supported -eq $true -and $r.Declarations.Count -eq 2 -and $null -eq (Get-Decl $r 'MISSINGMODEL').Model -and (Get-Decl $r 'MISSINGMODEL').NativeModelValid -eq $false)
Assert 'Fixture F reports stored members with non-BMD0 signatures' ($null -ne (Get-Decl $r 'BADMODEL').Model -and (Get-Decl $r 'BADMODEL').NativeModelValid -eq $false)

$ambl=@((New-Member 'G.bmbl' (New-DqixScriptBytes @((New-GroupOp 'ALPHA'),(New-GroupOp 'BETA')))))
$r=Get-FixtureResult $ambl @(
    (New-Member 'ALPHA.bmdj' (New-DqixScriptBytes @((New-RecordOp 0 'ALPHAM0000'))))
    (New-Member 'ALPHABETA.bmdj' (New-DqixScriptBytes @((New-RecordOp 0 'BOTH0000'),(New-PlacementOp 3 0 0 0 0 0))))
    (New-Member 'ALPHAM0000.nsbmd' $bmd0)
    (New-Member 'BOTH0000.nsbmd' $bmd0))
$order=@($r.Declarations|ForEach-Object {$_.Group+'/'+$_.Script+'/'+$_.Name})
Assert 'Fixture G repeats shared scripts per group in loader order' (($order -join ' ') -ceq 'ALPHA/ALPHA.bmdj/ALPHAM0000 ALPHA/ALPHABETA.bmdj/BOTH0000 BETA/ALPHABETA.bmdj/BOTH0000')
Assert 'Fixture G keeps group-major script membership' (($r.Groups[0].Scripts -join ',') -ceq 'ALPHA.bmdj,ALPHABETA.bmdj' -and ($r.Groups[1].Scripts -join ',') -ceq 'ALPHABETA.bmdj')
Assert 'Fixture G scopes placement links per group' ((@($r.Declarations|Where-Object {$_.Name -ceq 'BOTH0000' -and ($_.PlacementKeys -join ',') -ceq '3'}).Count) -eq 2 -and ($order.Count) -eq 3)
Assert 'Fixture G attaches no unattached members' ($r.Unattached.Count -eq 0)
Write-Host '--- pilot parity against a raw instruction oracle'
function Format-Num([double]$Value){return $Value.ToString('R',[Globalization.CultureInfo]::InvariantCulture)}
function Convert-Truncated([double]$Value){return [Math]::Truncate($Value*4096)/4096}
function Convert-TruncatedVector($Instruction,[int]$Index){
    $values=New-Object 'double[]' 3
    for($k=0;$k -lt 3;$k++){$values[$k]=Convert-Truncated $Instruction.Number($Index+$k)}
    return $values
}
function Get-OrderedMembers($Archive){return @($Archive.Members.Values|Sort-Object -Property Index,Name)}
function Get-PilotOracle($ambl,$amdj){
    $groups=[Collections.Generic.List[object]]::new()
    $bankNames=[Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
    foreach($m in (Get-OrderedMembers $ambl)){
        if(!$m.Name.EndsWith('.bmbl',[StringComparison]::Ordinal)){continue}
        foreach($i in [DqixAreaScenes]::ReadScript($m.Data)){
            if($i.Opcode -eq 0x65){
                $position=Convert-TruncatedVector $i 1
                $groups.Add([ordered]@{Name=$i.Text(4);X=$position[0];Y=$position[1];Z=$position[2];Scripts=[Collections.Generic.List[string]]::new()})
            }
            if($i.Opcode -eq 0x6c){foreach($a in $i.Args){if(($a -is [string]) -and $a.Length -gt 0){[void]$bankNames.Add([IO.Path]::GetFileNameWithoutExtension($a))}}}
        }
    }
    $banks=[Collections.Generic.List[object]]::new()
    foreach($name in $bankNames){
        $member=$null
        [void]$ambl.Members.TryGetValue($name+'.nsbtx',[ref]$member)
        $banks.Add([ordered]@{Name=$name;Member=$member})
    }
    $members=Get-OrderedMembers $amdj
    $scripts=[Collections.Generic.List[object]]::new()
    foreach($m in $members){
        if(!$m.Name.EndsWith('.bmdj',[StringComparison]::Ordinal)){continue}
        $scripts.Add([ordered]@{Name=$m.Name;Member=$m;MatchedGroups=[Collections.Generic.List[string]]::new();Records=@();Placements=@();Names=@()})
    }
    foreach($s in $scripts){foreach($g in $groups){if($s.Name.Contains($g.Name)){$s.MatchedGroups.Add($g.Name);[void]$g.Scripts.Add($s.Name)}}}
    foreach($s in $scripts){
        if($s.MatchedGroups.Count -eq 0){continue}
        $keys=[Collections.Generic.HashSet[int]]::new()
        $placementKeys=[Collections.Generic.HashSet[int]]::new()
        $records=[Collections.Generic.List[object]]::new()
        $placements=[Collections.Generic.List[object]]::new()
        $names=[Collections.Generic.List[string]]::new()
        foreach($i in [DqixAreaScenes]::ReadScript($s.Member.Data)){
            if($i.Opcode -eq 0x6c){
                $key=$i.Int(0)
                if($i.Args.Length -lt 2 -or $keys.Contains($key)){throw 'Oracle BMDJ duplicate resource.'}
                [void]$keys.Add($key)
                $flags=0;if($i.Args.Length -ge 3){$flags=$i.Int(2) -band 63}
                $mask=0;if($i.Args.Length -ge 4){$mask=$i.Int(3)}
                $records.Add([ordered]@{Key=$key;Name=[IO.Path]::GetFileNameWithoutExtension($i.Text(1));Flags=$flags;Mask=$mask})
            }elseif($i.Opcode -eq 0x6f){
                if(@(7,10,13,14) -notcontains $i.Args.Length){throw 'Oracle BMDJ placement dialect.'}
                if($placementKeys.Contains($i.Int(0))){throw 'Oracle BMDJ duplicate placement.'}
                [void]$placementKeys.Add($i.Int(0))
                $position=Convert-TruncatedVector $i 2
                if($i.Args.Length -gt 10){[void](Convert-TruncatedVector $i 7)}
                if($i.Args.Length -gt 7){[void](Convert-TruncatedVector $i $(if($i.Args.Length -gt 10){10}else{7}))}
                $flags=15;if($i.Args.Length -gt 13){$flags=($i.Int(13) -band 255) -bxor 0x30}
                $placements.Add([ordered]@{Key=$i.Int(0);Resource=$i.Int(1);Parent=$i.Int(5);Flags=$flags;X=$position[0];Y=$position[1];Z=$position[2]})
            }elseif($i.Opcode -eq 0x70){$names.Add([IO.Path]::GetFileNameWithoutExtension($i.Text(0)))}
            elseif($i.Opcode -eq 0x72){throw 'Oracle BMDJ resource alternatives.'}
            elseif(@(0x6a,0x6b,0x6d,0x6e,0x71) -notcontains $i.Opcode){throw "Oracle BMDJ unknown opcode $($i.Opcode)."}
        }
        if($records.Count -gt 512 -or $placements.Count -gt 2048 -or $names.Count -gt 8){throw 'Oracle BMDJ bounds.'}
        $s.Records=$records;$s.Placements=$placements;$s.Names=$names
    }
    $declared=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $declarationTuples=[Collections.Generic.List[string]]::new()
    $linkTuples=[Collections.Generic.List[string]]::new()
    foreach($g in $groups){
        foreach($s in $scripts){
            if($s.MatchedGroups -cnotcontains $g.Name){continue}
            foreach($record in $s.Records){
                $kind='model'
                if($record.Name.Length -ge 4 -and $record.Name[3] -eq [char]'A'){$kind='collision'}
                elseif(($record.Flags -band 16) -ne 0){$kind='package'}
                $native=$false;$companions=''
                if($kind -cne 'collision'){
                    [void]$declared.Add($record.Name)
                    $model=$null
                    [void]$amdj.Members.TryGetValue($record.Name+'.nsbmd',[ref]$model)
                    if($null -ne $model){$native=($model.Data.Length -ge 4 -and [Text.Encoding]::ASCII.GetString($model.Data,0,4) -ceq 'BMD0')}
                    $list=[Collections.Generic.List[string]]::new()
                    foreach($entry in [DqixModelResources+DqixZoneObjectResources]::Entries()){
                        if($entry.Mask -eq 0){break}
                        if(($entry.Mask -band $record.Flags) -eq 0){continue}
                        $extra=$null
                        [void]$amdj.Members.TryGetValue($record.Name+'.'+$entry.Extension,[ref]$extra)
                        $list.Add($entry.Extension+':'+$entry.Mask+':'+$entry.Slot+':'+$(if($null -ne $extra){'stored'}else{'missing'}))
                    }
                    $companions=$list -join ','
                }
                $unavailable=''
                if($kind -cne 'collision' -and $record.Mask -ne 0){
                    for($n=0;$n -lt 8;$n++){
                        if(($record.Mask -band (1 -shl $n)) -eq 0){continue}
                        if($n -ge $s.Names.Count){$unavailable='Texture bank mask references missing BMDJ name.';break}
                        $matches=0
                        foreach($bank in $banks){if($bank.Name.Contains($s.Names[$n])){$matches++}}
                        if($matches -eq 0){$unavailable='BMDJ texture bank is not loaded by AMBL.';break}
                        if($matches -gt 1){$unavailable='Ambiguous BMDJ texture bank selection.';break}
                    }
                }
                $declarationTuples.Add($g.Name+'|'+$s.Name+'|'+$record.Key+'|'+$record.Name+'|'+$record.Flags+'|'+$record.Mask+'|'+$kind+'|'+$native+'|'+$companions+'|'+$unavailable)
                foreach($placement in $s.Placements){if($placement.Resource -eq $record.Key){$linkTuples.Add($g.Name+'|'+$s.Name+'|'+$placement.Key+'|'+$record.Key)}}
            }
        }
    }
    $groupTuples=[Collections.Generic.List[string]]::new()
    foreach($g in $groups){$groupTuples.Add($g.Name+'|'+(Format-Num $g.X)+'|'+(Format-Num $g.Y)+'|'+(Format-Num $g.Z)+'|'+($g.Scripts -join ','))}
    $bankTuples=[Collections.Generic.List[string]]::new()
    foreach($b in $banks){$bankTuples.Add($b.Name+'|'+$(if($null -ne $b.Member){$b.Member.Name}else{''})+'|'+$(if($null -ne $b.Member){$b.Member.NativeHash}else{''}))}
    $scriptTuples=[Collections.Generic.List[string]]::new()
    foreach($s in $scripts){$scriptTuples.Add($s.Name+'|'+($s.MatchedGroups -join ',')+'|'+$s.Placements.Count+'|'+($s.Names -join ','))}
    $placementTuples=[Collections.Generic.List[string]]::new()
    foreach($s in $scripts){
        foreach($placement in $s.Placements){
            $target=$null
            foreach($record in $s.Records){if($record.Key -eq $placement.Resource){$target=$record;break}}
            $placementTuples.Add($s.Name+'|'+$placement.Key+'|'+$placement.Resource+'|'+$placement.Parent+'|'+$placement.Flags+'|'+(Format-Num $placement.X)+'|'+(Format-Num $placement.Y)+'|'+(Format-Num $placement.Z)+'|'+$(if($null -ne $target){$target.Name}else{''}))
        }
    }
    $unattached=[Collections.Generic.List[string]]::new()
    $stored=0
    foreach($m in $members){
        if(!$m.Name.EndsWith('.nsbmd',[StringComparison]::Ordinal)){continue}
        $stored++
        if(!$declared.Contains($m.Name.Substring(0,$m.Name.Length-6))){$unattached.Add($m.NativeHash)}
    }
    $matched=0;foreach($s in $scripts){if($s.MatchedGroups.Count -gt 0){$matched++}}
    return [ordered]@{Groups=$groupTuples;Banks=$bankTuples;Scripts=$scriptTuples;Declarations=$declarationTuples;Placements=$placementTuples;Links=$linkTuples;Unattached=$unattached;Stored=$stored;Matched=$matched}
}
function Get-AnalyzerTuples($result,$amdj){
    $groupTuples=[Collections.Generic.List[string]]::new()
    foreach($g in $result.Groups){$groupTuples.Add($g.Name+'|'+(Format-Num $g.X)+'|'+(Format-Num $g.Y)+'|'+(Format-Num $g.Z)+'|'+($g.Scripts -join ','))}
    $bankTuples=[Collections.Generic.List[string]]::new()
    foreach($b in $result.Banks){$bankTuples.Add($b.Name+'|'+$(if($null -ne $b.Member){$b.Member.Name}else{''})+'|'+$(if($null -ne $b.Member){$b.Member.NativeHash}else{''}))}
    $scriptTuples=[Collections.Generic.List[string]]::new()
    foreach($s in $result.Scripts){$scriptTuples.Add($s.Name+'|'+($s.MatchedGroups -join ',')+'|'+$s.Placements.Count+'|'+($s.Names -join ','))}
    $declarationTuples=[Collections.Generic.List[string]]::new()
    $linkTuples=[Collections.Generic.List[string]]::new()
    foreach($d in $result.Declarations){
        $companions=($d.Companions|ForEach-Object {$_.Extension+':'+$_.Flag+':'+$_.Slot+':'+$(if($null -ne $_.Member){'stored'}else{'missing'})}) -join ','
        $declarationTuples.Add($d.Group+'|'+$d.Script+'|'+$d.Key+'|'+$d.Name+'|'+$d.Flags+'|'+$d.Mask+'|'+$d.Kind+'|'+$d.NativeModelValid+'|'+$companions+'|'+$(if($d.Unavailable){$d.Unavailable}else{''}))
        foreach($key in $d.PlacementKeys){$linkTuples.Add($d.Group+'|'+$d.Script+'|'+$key+'|'+$d.Key)}
    }
    $placementTuples=[Collections.Generic.List[string]]::new()
    foreach($s in $result.Scripts){foreach($p in $s.Placements){$placementTuples.Add($s.Name+'|'+$p.Key+'|'+$p.Resource+'|'+$p.Parent+'|'+$p.Flags+'|'+(Format-Num $p.X)+'|'+(Format-Num $p.Y)+'|'+(Format-Num $p.Z)+'|'+$(if($p.ResourceName){$p.ResourceName}else{''}))}}
    $unattached=[Collections.Generic.List[string]]::new()
    foreach($u in $result.Unattached){$unattached.Add($u.NativeHash)}
    $stored=0;foreach($m in $amdj.Members.Values){if($m.Name.EndsWith('.nsbmd',[StringComparison]::Ordinal)){$stored++}}
    $matched=0;foreach($s in $result.Scripts){if($s.Matched){$matched++}}
    return [ordered]@{Groups=$groupTuples;Banks=$bankTuples;Scripts=$scriptTuples;Declarations=$declarationTuples;Placements=$placementTuples;Links=$linkTuples;Unattached=$unattached;Stored=$stored;Matched=$matched}
}
function Test-Pilot([string]$Area){
    $amblPath=[DqixAreaScenes]::ResolveAmblPath($mapRoot,$Area,$token)
    $ambl=[DqixAreaScenes]::ReadArchive($amblPath,$token)
    $amdj=[DqixAreaScenes]::ReadArchive((Join-Path $mapRoot ($Area+'.amdj')),$token)
    $result=[DqixAreaModelManifest]::Analyze($ambl,$amdj,$token)
    Assert "$Area pilot is supported without blockers" ($result.Supported -eq $true -and $result.Blockers.Count -eq 0)
    $oracle=Get-PilotOracle $ambl $amdj
    $tuples=Get-AnalyzerTuples $result $amdj
    Compare-Lists "$Area groups match the raw oracle" $oracle.Groups $tuples.Groups
    Compare-Lists "$Area banks match the raw oracle" $oracle.Banks $tuples.Banks
    Compare-Lists "$Area scripts match the raw oracle" $oracle.Scripts $tuples.Scripts
    Compare-Lists "$Area declarations match the raw oracle" $oracle.Declarations $tuples.Declarations
    Compare-Lists "$Area placements match the raw oracle" $oracle.Placements $tuples.Placements
    Compare-Lists "$Area placement links match the raw oracle" $oracle.Links $tuples.Links
    Compare-Lists "$Area unattached models match the raw oracle" $oracle.Unattached $tuples.Unattached
    Assert "$Area stored model count matches the raw oracle" ($oracle.Stored -eq $tuples.Stored -and $oracle.Matched -eq $tuples.Matched)
    return $result
}
if(!(Test-Path -LiteralPath $mapRoot -PathType Container)){
    Write-Host "SKIP: the real-area pilots and the generator survey read the repo UNPACKED tree ($mapRoot), which this checkout does not have; only the synthetic fixture layer ran."
    Write-Host "PASS: $checks synthetic checks."
    exit 0
}
$f02=Test-Pilot 'F02'
Assert 'F02 group, bank and script pins' ($f02.Groups.Count -eq 1 -and $f02.Groups[0].Name -ceq 'F02M0000' -and $f02.Groups[0].X -eq 0 -and $f02.Banks.Count -eq 1 -and $f02.Banks[0].Name -ceq 'F02M00T1' -and $f02.Banks[0].Member.Name -ceq 'F02M00T1.nsbtx' -and $f02.Banks[0].Member.Signature -ceq 'BTX0' -and $f02.Scripts.Count -eq 1 -and $f02.Scripts[0].Name -ceq 'F02M0000.bmdj' -and ($f02.Scripts[0].MatchedGroups -join ',') -ceq 'F02M0000')
Assert 'F02 count pins' ($f02.Declarations.Count -eq 28 -and @($f02.Declarations|Where-Object {$_.Kind -ceq 'model'}).Count -eq 27 -and @($f02.Declarations|Where-Object {$_.Kind -ceq 'package'}).Count -eq 0 -and @($f02.Declarations|Where-Object {$_.Kind -ceq 'collision'}).Count -eq 1 -and @($f02.Declarations|ForEach-Object {$_.PlacementKeys.Count}|Measure-Object -Sum).Sum -eq 28 -and $f02.Unattached.Count -eq 0 -and @($f02.Declarations|Where-Object {$null -eq $_.Model -and $_.Kind -cne 'collision'}).Count -eq 0)
$d=Get-Decl $f02 'F02M9998'
Assert 'F02M9998 mirrors the declared pattern model' ($d.Key -eq 24 -and $d.Flags -eq 8 -and $d.Mask -eq 1 -and $d.Kind -ceq 'model' -and $null -ne $d.Model -and $d.NativeModelValid -eq $true -and ($d.PlacementKeys -join ',') -ceq '40')
Assert-Companion 'F02M9998 keeps its stored pattern companion' $d 'nsbtp' $true 8 2
$d=Get-Decl $f02 'F02M9999'
Assert 'F02M9999 mirrors the declared texture-slot model' ($d.Key -eq 25 -and $d.Flags -eq 4 -and $d.Mask -eq 1 -and $d.Kind -ceq 'model' -and $null -ne $d.Model -and ($d.PlacementKeys -join ',') -ceq '41')
Assert-Companion 'F02M9999 keeps its stored UV-animation companion' $d 'nsbta' $true 4 3
$s03=Test-Pilot 'S03'
Assert 'S03 group, bank and script pins' ($s03.Groups.Count -eq 1 -and $s03.Groups[0].Name -ceq 'S03M0000' -and $s03.Banks.Count -eq 1 -and $s03.Banks[0].Name -ceq 'S03M00T1' -and $s03.Banks[0].Member.Signature -ceq 'BTX0' -and $s03.Scripts[0].Name -ceq 'S03M0000.bmdj' -and ($s03.Scripts[0].MatchedGroups -join ',') -ceq 'S03M0000')
Assert 'S03 count pins' ($s03.Declarations.Count -eq 14 -and @($s03.Declarations|Where-Object {$_.Kind -ceq 'model'}).Count -eq 10 -and @($s03.Declarations|Where-Object {$_.Kind -ceq 'collision'}).Count -eq 4 -and @($s03.Declarations|ForEach-Object {$_.PlacementKeys.Count}|Measure-Object -Sum).Sum -eq 14 -and $s03.Unattached.Count -eq 0)
Assert 'S03 collision inventory pins' ((@($s03.Declarations|Where-Object {$_.Kind -ceq 'collision'}|ForEach-Object {$_.Name}) -join ',') -ceq 'S03A0000,S03A00D1,S03A00D2,S03A00D3' -and @($s03.Declarations|Where-Object {$_.Kind -ceq 'collision'}|Where-Object {$null -ne $_.Model}).Count -eq 0)
$d=Get-Decl $s03 'S03M0000'
Assert 'S03M0000 mirrors the declared texture-slot model' ($d.Key -eq 0 -and $d.Flags -eq 4 -and $d.Mask -eq 1 -and $d.Kind -ceq 'model' -and ($d.PlacementKeys -join ',') -ceq '0')
Assert-Companion 'S03M0000 keeps its stored UV-animation companion' $d 'nsbta' $true 4 3
$d=Get-Decl $s03 'S03M00N1'
Assert 'S03M00N1 mirrors the combined-animation model' ($d.Key -eq 9 -and $d.Flags -eq 42 -and $d.Mask -eq 1 -and $d.Kind -ceq 'model' -and ($d.PlacementKeys -join ',') -ceq '10')
Assert-Companion 'S03M00N1 keeps its stored color-animation companion' $d 'nsbma' $true 2 1
Assert-Companion 'S03M00N1 keeps its stored pattern companion' $d 'nsbtp' $true 8 2
$d=Get-Decl $s03 'S03A0000'
Assert 'S03A0000 mirrors the unstored collision record' ($d.Key -eq 1 -and $d.Kind -ceq 'collision' -and $null -eq $d.Model -and ($d.PlacementKeys -join ',') -ceq '1')
$b01=Test-Pilot 'B01M05'
Assert 'B01M05 group, bank and script pins' ($b01.Groups.Count -eq 1 -and $b01.Groups[0].Name -ceq 'B01M0500' -and $b01.Banks.Count -eq 1 -and $b01.Banks[0].Name -ceq 'B01M05T1' -and $b01.Banks[0].Member.Signature -ceq 'BTX0' -and $b01.Scripts[0].Name -ceq 'B01M0500.bmdj' -and ($b01.Scripts[0].MatchedGroups -join ',') -ceq 'B01M0500')
Assert 'B01M05 count pins' ($b01.Declarations.Count -eq 9 -and @($b01.Declarations|Where-Object {$_.Kind -ceq 'model'}).Count -eq 9 -and @($b01.Declarations|Where-Object {$_.Kind -ceq 'collision'}).Count -eq 0 -and @($b01.Declarations|ForEach-Object {$_.PlacementKeys.Count}|Measure-Object -Sum).Sum -eq 9 -and $b01.Unattached.Count -eq 0 -and @($b01.Declarations|Where-Object {$null -eq $_.Model}).Count -eq 0)
$d=Get-Decl $b01 'B01M05L1'
Assert 'B01M05L1 mirrors the declared UV-animation model' ($d.Key -eq 1 -and $d.Flags -eq 4 -and $d.Mask -eq 0 -and ($d.PlacementKeys -join ',') -ceq '1')
Assert-Companion 'B01M05L1 keeps its stored UV-animation companion' $d 'nsbta' $true 4 3
$d=Get-Decl $b01 'B01M05N1'
Assert 'B01M05N1 mirrors the declared UV-animation model' ($d.Key -eq 2 -and $d.Flags -eq 4 -and $d.Mask -eq 0 -and ($d.PlacementKeys -join ',') -ceq '2')
Assert-Companion 'B01M05N1 keeps its stored UV-animation companion' $d 'nsbta' $true 4 3
$sharedAreas=[ordered]@{O00a=@(14,1,15);O00b=@(17,0,16);O01a=@(14,0,14);O01b=@(16,0,15)}
foreach($area in $sharedAreas.Keys){
    $resolved=[DqixAreaScenes]::ResolveAmblPath($mapRoot,$area,$token)
    Assert "$area resolves only its BMBL-named shared companion" ($resolved -ceq (Join-Path $mapRoot ($area.Substring(0,3)+'.ambl')))
    $shared=Test-Pilot $area
    $pins=$sharedAreas[$area]
    Assert "$area declaration/stored/unattached pins" ($shared.Declarations.Count -eq $pins[0] -and $shared.Unattached.Count -eq $pins[1] -and (@($shared.Declarations|Where-Object {$_.Model}).Count + $shared.Unattached.Count) -eq $pins[2])
}
Assert 'Scene discovery includes all four BMBL-backed AMDJ variants' ((@([DqixAreaScenes]::Discover($PSScriptRoot)|Where-Object {$_ -in @('O00a','O00b','O01a','O01b')}) -join ',') -ceq 'O00a,O00b,O01a,O01b')
Write-Host '--- generator runs and guards'
$protected=[ordered]@{}
foreach($area in @('F02','S03','B01M05','C04M10','B06M03','O00','O01','O00a','O00b','O01a','O01b')){
    foreach($extension in @('amdj','ambl')){
        $path=Join-Path $mapRoot ($area+'.'+$extension)
        if(Test-Path -LiteralPath $path){$protected[$path]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    }
}
$inventory=Join-Path $PSScriptRoot 'TEXTURE_EXPORT\files.csv'
if(Test-Path -LiteralPath $inventory){$protected[$inventory]=(Get-FileHash -LiteralPath $inventory -Algorithm SHA256).Hash}
$run=Join-Path $PSScriptRoot ('TEST_AREA_MODEL_MANIFEST.work\'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)

$synthWorkspace=Join-Path $run 'synth-workspace'
$synthRoot=Join-Path $synthWorkspace 'UNPACKED'
$synthMap=Join-Path $synthRoot 'data\data\map'
[void][IO.Directory]::CreateDirectory($synthMap)
foreach($name in @('F02.amdj','F02.ambl','S03.amdj','S03.ambl','O00a.amdj')){
    $copy=Join-Path $synthMap $name
    Copy-Item -LiteralPath (Join-Path $mapRoot $name) -Destination $copy
    $protected[$copy]=(Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash
}
$synthOut=Join-Path $run 'synth-out'
& $generator -UnpackedDirectory $synthRoot -OutputDirectory $synthOut
Assert 'Synth run writes both manifest files and removes the incomplete marker' ((Test-Path -LiteralPath (Join-Path $synthOut 'dqix-area-model-manifest.json')) -and (Test-Path -LiteralPath (Join-Path $synthOut 'dqix-area-model-manifest-summary.json')) -and !(Test-Path -LiteralPath (Join-Path $synthOut 'INCOMPLETE.txt')))
$synthSummary=Get-Content -LiteralPath (Join-Path $synthOut 'dqix-area-model-manifest-summary.json') -Raw|ConvertFrom-Json
Assert 'Synth run pairs two areas and blocks the unpaired O00a' ($synthSummary.Sources.AmdjCount -eq 3 -and $synthSummary.Sources.AmblCount -eq 2 -and $synthSummary.Sources.PairedCount -eq 2 -and ($synthSummary.Sources.UnpairedAmdj -join ',') -ceq 'O00a' -and @($synthSummary.Sources.UnpairedAmbl).Count -eq 0)
Assert 'Synth run reports the sorted area list' ((@($synthSummary.Areas|ForEach-Object {$_.Area}) -join ',') -ceq 'F02,O00a,S03')
Assert 'Synth run pins the aggregate counts' ($synthSummary.Totals.AreasSurveyed -eq 3 -and $synthSummary.Totals.SupportedAreas -eq 2 -and $synthSummary.Totals.BlockedAreas -eq 1 -and $synthSummary.Totals.Declarations -eq 42 -and $synthSummary.Totals.DeclaredModels -eq 37 -and $synthSummary.Totals.DeclaredCollisions -eq 5 -and $synthSummary.Totals.StoredModels -eq 52 -and $synthSummary.Totals.UnattachedModels -eq 15)
Assert 'Synth run identifies the blocked area' ((@($synthSummary.BlockedAreas) -join ',') -ceq 'O00a')

Write-Host '--- C# builder, app-path output and reuse'
$builderLog=[Collections.Generic.List[string]]::new()
$builderAction=[Action[string]]{param($message) $builderLog.Add($message)}
$first=[DqixAreaModelManifestBuilder]::Ensure($synthWorkspace,$null,$builderAction,$token)
$builderOut=$first.OutputDirectory
Assert 'Builder writes a complete manifest at the workspace app path' ($first.Built -and !$first.Reused -and !$first.Skipped -and $first.Areas -eq 3 -and $first.Supported -eq 2 -and $first.Blocked -eq 1 -and $builderOut -ieq (Join-Path $synthWorkspace 'AREA_MODEL_MANIFEST') -and (Test-Path -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest.json')) -and (Test-Path -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest-summary.json')) -and (Test-Path -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest-source.json')) -and (Test-Path -LiteralPath (Join-Path $builderOut 'areas\F02.json')) -and !(Test-Path -LiteralPath (Join-Path $builderOut 'INCOMPLETE.txt')) -and @(Get-ChildItem -LiteralPath $synthWorkspace -Directory -Filter 'AREA_MODEL_MANIFEST.building-*').Count -eq 0)
$builderSummary=Get-Content -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest-summary.json') -Raw|ConvertFrom-Json
Assert 'Builder reproduces the generator summary counts' ($builderSummary.SchemaVersion -eq 1 -and $builderSummary.Version -ceq $synthSummary.Version -and $builderSummary.AssociationBasis -ceq $synthSummary.AssociationBasis -and $builderSummary.Sources.AmdjCount -eq 3 -and $builderSummary.Sources.AmblCount -eq 2 -and $builderSummary.Sources.PairedCount -eq 2 -and ($builderSummary.Sources.UnpairedAmdj -join ',') -ceq 'O00a' -and ($builderSummary.BlockedAreas -join ',') -ceq 'O00a' -and (@($builderSummary.Areas|ForEach-Object {$_.Area}) -join ',') -ceq 'F02,O00a,S03' -and $builderSummary.Totals.AreasSurveyed -eq $synthSummary.Totals.AreasSurveyed -and $builderSummary.Totals.SupportedAreas -eq $synthSummary.Totals.SupportedAreas -and $builderSummary.Totals.BlockedAreas -eq $synthSummary.Totals.BlockedAreas -and $builderSummary.Totals.Declarations -eq $synthSummary.Totals.Declarations -and $builderSummary.Totals.DeclaredModels -eq $synthSummary.Totals.DeclaredModels -and $builderSummary.Totals.DeclaredPackages -eq $synthSummary.Totals.DeclaredPackages -and $builderSummary.Totals.DeclaredCollisions -eq $synthSummary.Totals.DeclaredCollisions -and $builderSummary.Totals.MissingModelMembers -eq $synthSummary.Totals.MissingModelMembers -and $builderSummary.Totals.UnavailableRecords -eq $synthSummary.Totals.UnavailableRecords -and $builderSummary.Totals.Placements6F -eq $synthSummary.Totals.Placements6F -and $builderSummary.Totals.PlacementPairs73 -eq $synthSummary.Totals.PlacementPairs73 -and $builderSummary.Totals.StoredModels -eq $synthSummary.Totals.StoredModels -and $builderSummary.Totals.DeclaredStoredModels -eq $synthSummary.Totals.DeclaredStoredModels -and $builderSummary.Totals.UnattachedModels -eq $synthSummary.Totals.UnattachedModels -and $builderSummary.Totals.UniqueModelHashes -eq $synthSummary.Totals.UniqueModelHashes -and $builderSummary.Totals.SharedModelHashes -eq $synthSummary.Totals.SharedModelHashes)
$builderF02=[DqixAreaAssociationReader]::Area($synthWorkspace,$builderOut,'F02',$token)
Assert 'Viewer reader verifies the builder slice and hash receipt' ($builderF02['Area']['Area'] -ceq 'F02' -and @($builderF02['Area']['Declarations']).Count -eq 28 -and $builderSummary.AreaFiles.F02 -ceq (Get-FileHash -LiteralPath (Join-Path $builderOut 'areas\F02.json') -Algorithm SHA256).Hash.ToLowerInvariant())
$builderManifest=Get-Content -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest.json') -Raw|ConvertFrom-Json
$builderSource=Get-Content -LiteralPath (Join-Path $builderOut 'dqix-area-model-manifest-source.json') -Raw|ConvertFrom-Json
Assert 'Builder stores workspace-relative map paths and no wall-clock stamp' ($builderSummary.Sources.MapRoot -ceq 'UNPACKED/data/data/map' -and $builderManifest.Sources.MapRoot -ceq 'UNPACKED/data/data/map' -and $builderF02['Area']['AmdjPath'] -ceq 'UNPACKED/data/data/map/F02.amdj' -and $builderF02['Area']['AmblPath'] -ceq 'UNPACKED/data/data/map/F02.ambl' -and $builderSource.MapRoot -ceq 'UNPACKED/data/data/map' -and $builderSource.PSObject.Properties['BuiltAtUtc'] -eq $null -and ([IO.File]::ReadAllText((Join-Path $builderOut 'dqix-area-model-manifest.json')) -notlike ('*'+$run+'*')))
$builderF02Link=[DqixAreaAssociationReader]::ResolveMap($synthWorkspace,$builderOut,'data\pack_lv5\minimap.gp2 > F02M0001.obg','4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b',$token)
Assert 'Minimap link resolves from the builder manifest' ($null -ne $builderF02Link -and $builderF02Link.Area -ceq 'F02' -and $builderF02Link.Group -ceq 'F02M0000')
$builderFiles=@('dqix-area-model-manifest.json','dqix-area-model-manifest-summary.json','dqix-area-model-manifest-source.json','areas\F02.json')
$builderBefore=@{}
foreach($name in $builderFiles){$file=Join-Path $builderOut $name;$builderBefore[$name]=@((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash,(Get-Item -LiteralPath $file).LastWriteTimeUtc.Ticks)}
Start-Sleep -Milliseconds 60
$second=[DqixAreaModelManifestBuilder]::Ensure($synthWorkspace,$null,$builderAction,$token)
$unchanged=$true
foreach($name in $builderFiles){$file=Join-Path $builderOut $name;$now=@((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash,(Get-Item -LiteralPath $file).LastWriteTimeUtc.Ticks);if($now[0] -cne $builderBefore[$name][0] -or $now[1] -ne $builderBefore[$name][1]){$unchanged=$false}}
Assert 'Builder reuses a matching manifest without rewriting files' ($second.Reused -and !$second.Built -and $second.Areas -eq 3 -and $second.Supported -eq 2 -and $second.Blocked -eq 1 -and $second.Message -like 'Reused existing area manifest*' -and $unchanged)
Assert 'Builder log reports the build once and reuse once' (@($builderLog|Where-Object {$_ -like 'Building area model manifest*'}).Count -eq 1)
[IO.File]::Delete((Join-Path $builderOut 'areas\S03.json'))
$sliceThird=[DqixAreaModelManifestBuilder]::Ensure($synthWorkspace,$null,$builderAction,$token)
Assert 'Builder rebuilds a manifest with a missing area slice' ($sliceThird.Built -and !$sliceThird.Reused -and $sliceThird.Areas -eq 3 -and $sliceThird.Supported -eq 2 -and $sliceThird.Blocked -eq 1 -and (Test-Path -LiteralPath (Join-Path $builderOut 'areas\S03.json')))
$extraAmdj=Join-Path $synthMap 'F99.amdj';$extraAmbl=Join-Path $synthMap 'F99.ambl'
Copy-Item -LiteralPath (Join-Path $synthMap 'F02.amdj') -Destination $extraAmdj
Copy-Item -LiteralPath (Join-Path $synthMap 'F02.ambl') -Destination $extraAmbl
try{
    $third=[DqixAreaModelManifestBuilder]::Ensure($synthWorkspace,$null,$builderAction,$token)
    Assert 'Builder rebuilds when the workspace map file set changes' ($third.Built -and !$third.Reused -and $third.Areas -eq 4 -and $third.Supported -eq 3 -and $third.Blocked -eq 1)
}finally{Remove-Item -LiteralPath $extraAmdj,$extraAmbl -Force -ErrorAction SilentlyContinue}
$emptyWorkspace=Join-Path $run 'empty-workspace'
[void][IO.Directory]::CreateDirectory($emptyWorkspace)
$skip=[DqixAreaModelManifestBuilder]::Ensure($emptyWorkspace,$null,$builderAction,$token)
Assert 'Builder skips a workspace without prepared map data' ($skip.Skipped -and !$skip.Built -and !$skip.Reused -and $skip.Message -like 'No UNPACKED map data*' -and !(Test-Path -LiteralPath (Join-Path $emptyWorkspace 'AREA_MODEL_MANIFEST')))
$noArchives=Join-Path $run 'no-archive-workspace'
[void][IO.Directory]::CreateDirectory((Join-Path $noArchives 'UNPACKED\data\data\map'))
Reject 'Builder rejects an empty map directory without writing output' {[DqixAreaModelManifestBuilder]::Ensure($noArchives,$null,$builderAction,$token)} 'Area discovery bounds'
Assert 'Rejected builder run leaves no manifest folder' (!(Test-Path -LiteralPath (Join-Path $noArchives 'AREA_MODEL_MANIFEST')))
Write-Host ("INFO: builder synthetic: build {0} ms, reuse {1} ms, rebuild {2} ms; areas={3} supported={4} blocked={5}" -f $first.Milliseconds,$second.Milliseconds,$third.Milliseconds,$first.Areas,$first.Supported,$first.Blocked)

$guardOut=Join-Path $synthRoot 'guard-out'
Reject 'Generator refuses output inside the unpacked inputs' {& $generator -UnpackedDirectory $synthRoot -OutputDirectory $guardOut} 'inside the unpacked original inputs'
Assert 'Rejected inside-inputs output is not created' (!(Test-Path -LiteralPath $guardOut))

$badOut=Join-Path $run 'bad-area-out'
Reject 'Generator rejects an unknown requested area' {& $generator -UnpackedDirectory $unpacked -OutputDirectory $badOut -Areas @('F02','NOPE')} 'not a stored .amdj archive'
Assert 'Rejected area run leaves the incomplete marker' ((Test-Path -LiteralPath (Join-Path $badOut 'INCOMPLETE.txt')))
Assert 'Rejected area run writes no manifest' (!(Test-Path -LiteralPath (Join-Path $badOut 'dqix-area-model-manifest.json')))

$filteredOut=Join-Path $run 'filtered-out'
& $generator -UnpackedDirectory $unpacked -OutputDirectory $filteredOut -Areas @('F02','S03','B01M05','O00a')
$filteredManifestPath=Join-Path $filteredOut 'dqix-area-model-manifest.json'
$filteredSummary=Get-Content -LiteralPath (Join-Path $filteredOut 'dqix-area-model-manifest-summary.json') -Raw|ConvertFrom-Json
$filteredManifest=Get-Content -LiteralPath $filteredManifestPath -Raw|ConvertFrom-Json
$filteredHash=(Get-FileHash -LiteralPath $filteredManifestPath -Algorithm SHA256).Hash
Reject 'Generator refuses an existing output directory' {& $generator -UnpackedDirectory $unpacked -OutputDirectory $filteredOut -Areas @('F02')} 'fresh manifest output directory'
Assert 'Refused rerun leaves the manifest untouched' ((Get-FileHash -LiteralPath $filteredManifestPath -Algorithm SHA256).Hash -ceq $filteredHash)
Assert 'Filtered run sorts the requested areas' ((@($filteredSummary.Areas|ForEach-Object {$_.Area}) -join ',') -ceq 'B01M05,F02,O00a,S03')
Assert 'Filtered run pins the aggregate counts' ($filteredSummary.Totals.AreasSurveyed -eq 4 -and $filteredSummary.Totals.SupportedAreas -eq 4 -and $filteredSummary.Totals.BlockedAreas -eq 0 -and $filteredSummary.Totals.Declarations -eq 65 -and $filteredSummary.Totals.DeclaredModels -eq 60 -and $filteredSummary.Totals.DeclaredPackages -eq 0 -and $filteredSummary.Totals.DeclaredCollisions -eq 5 -and $filteredSummary.Totals.MissingModelMembers -eq 0 -and $filteredSummary.Totals.UnavailableRecords -eq 0 -and $filteredSummary.Totals.StoredModels -eq 61 -and $filteredSummary.Totals.DeclaredStoredModels -eq 60 -and $filteredSummary.Totals.UnattachedModels -eq 1)
Assert 'Filtered run records the shared O00 AMBL companion' (@($filteredSummary.BlockedAreas).Count -eq 0 -and @($filteredSummary.Sources.SharedAmblPairs).Count -eq 1 -and $filteredSummary.Sources.SharedAmblPairs[0].Area -ceq 'O00a' -and $filteredSummary.Sources.SharedAmblPairs[0].AmblPath.EndsWith('O00.ambl'))
Assert 'Filtered generator stores workspace-relative map paths' ($filteredSummary.Sources.MapRoot -ceq 'UNPACKED/data/data/map' -and $filteredSummary.Sources.SharedAmblPairs[0].AmblPath -ceq 'UNPACKED/data/data/map/O00.ambl' -and @($filteredManifest.Areas|Where-Object {$_.AmdjPath -notlike 'UNPACKED/data/data/map/*' -or $_.AmblPath -notlike 'UNPACKED/data/data/map/*'}).Count -eq 0)
$o00=@($filteredManifest.Areas|Where-Object {$_.Area -ceq 'O00a'})[0]
Assert 'Filtered run matches O00a declarations through the shared BMBL group' ($o00.Supported -eq $true -and $o00.Blockers.Count -eq 0 -and $o00.Counts.Declarations -eq 14 -and $o00.Counts.StoredModels -eq 15 -and $o00.Counts.UnattachedModels -eq 1 -and @($o00.Groups|Where-Object {$_.Name -ceq 'O00a'}).Count -eq 1)
$o00Index=@($filteredManifest.ModelIndex|ForEach-Object {$_.MapFiles}|Where-Object {$_.Area -ceq 'O00a'})
Assert 'Filtered run distinguishes O00a declared and unattached members' ($o00Index.Count -eq 15 -and @($o00Index|Where-Object {$_.Status -ceq 'declared'}).Count -eq 14 -and @($o00Index|Where-Object {$_.Status -ceq 'unattached'}).Count -eq 1)
$index=@($filteredManifest.ModelIndex|Where-Object {@($_.Names) -contains 'F02M9998'})
Assert 'Filtered run indexes the declared F02 model' ($index.Count -eq 1 -and $index[0].MapFiles.Count -eq 1 -and $index[0].MapFiles[0].Area -ceq 'F02' -and $index[0].MapFiles[0].MemberName -ceq 'F02M9998.nsbmd' -and $index[0].MapFiles[0].Status -ceq 'declared' -and $index[0].MapFiles[0].Unavailable -eq $false -and ($index[0].MapFiles[0].Groups -join ',') -ceq 'F02M0000' -and ($index[0].MapFiles[0].Scripts -join ',') -ceq 'F02M0000.bmdj')
Assert 'Filtered manifest pins the schema, version, commit and limitations' ($filteredManifest.SchemaVersion -eq 1 -and $filteredManifest.Version -ceq 'dqix-area-model-manifest-1' -and $filteredManifest.DecompCommit -ceq '0b28ea8118a11dec15116562829e2c09aa3bcc5f' -and $filteredManifest.AssociationBasis -ceq [DqixAreaModelManifest]::AssociationBasis -and @($filteredManifest.Limitations).Count -eq 5 -and (@($filteredManifest.Limitations) -join ' ') -like '*No name-similarity heuristics*')
$readerAreas=[DqixAreaAssociationReader]::Areas($PSScriptRoot,$filteredOut,$token)
Assert 'Viewer reader lists only manifest areas' (($readerAreas -join ',') -ceq 'B01M05,F02,O00a,S03')
$f02Link=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$filteredOut,'data\pack_lv5\minimap.gp2 > F02M0001.obg','4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b',$token)
if(Test-Path -LiteralPath (Join-Path $PSScriptRoot 'UNPACKED\data\data\pack_lv5\minimap.gp2') -PathType Leaf){
    Assert 'Minimap loader links every F02 target included in the manifest' ($null -ne $f02Link -and $null -eq $f02Link.Area -and (@($f02Link.Targets|ForEach-Object {$_.Area}) -join ',') -ceq 'F02,S03' -and @($f02Link.Targets|Where-Object {$_.Supported}).Count -eq 2 -and @($f02Link.Targets|Where-Object {$_.Area -ceq 'F02' -and $_.Group -ceq 'F02M0000'}).Count -eq 1 -and $f02Link.MapSHA256 -ceq '4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b')
}else{
    Assert 'Minimap zone key selects exactly the supported F02 BMBL group' ($null -ne $f02Link -and $f02Link.Area -ceq 'F02' -and $f02Link.Group -ceq 'F02M0000' -and $f02Link.MapSHA256 -ceq '4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b')
}
Assert 'Minimap zone link never routes a missing or unpaired area' ($null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$filteredOut,'data\pack_lv5\minimap.gp2 > O00M0001.obg','175420712aa3d82da6ee65ba3277733d5f4b711b30469df9f67857b8ddb07d88',$token))
Assert 'Minimap zone link does not accept labels, arbitrary suffixes or incorrect source namespaces' ($null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$filteredOut,'Stornway','4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b',$token) -and $null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$filteredOut,'data\pack_lv5\minimap.gp2 > F02M0002.obg','4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b',$token) -and $null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$filteredOut,'other > F02M0001.obg','4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b',$token))
$view=[DqixAreaAssociationReader]::Area($PSScriptRoot,$filteredOut,'F02',$token)
$viewArea=$view['Area'];$viewIndex=@($view['ModelIndex'])
Assert 'Viewer reader verifies and exposes the F02 pilot slice' ($viewArea['Area'] -ceq 'F02' -and @($viewArea['Declarations']).Count -eq 28 -and $viewIndex.Count -eq 27 -and $filteredSummary.AreaFiles.F02 -ceq (Get-FileHash -LiteralPath (Join-Path $filteredOut 'areas\F02.json') -Algorithm SHA256).Hash.ToLowerInvariant())
$sharedView=[DqixAreaAssociationReader]::Area($PSScriptRoot,$filteredOut,'O00a',$token)
Assert 'Viewer reader verifies O00a through shared O00 AMBL' ($sharedView['Area']['Supported'] -eq $true -and @($sharedView['Area']['Declarations']).Count -eq 14 -and @($sharedView['Area']['Unattached']).Count -eq 1 -and @($sharedView['ModelIndex']).Count -eq 15)
Reject 'Viewer reader rejects an area not covered by the manifest' {[DqixAreaAssociationReader]::Area($PSScriptRoot,$filteredOut,'C04M10',$token)} 'not included'
Reject 'Viewer reader rejects unsafe names' {[DqixAreaAssociationReader]::Area($PSScriptRoot,$filteredOut,'..\F02',$token)} 'Unsafe area'
Reject 'Viewer reader rejects incomplete output' {[DqixAreaAssociationReader]::Area($PSScriptRoot,$badOut,'F02',$token)} 'incomplete'
Reject 'Viewer reader rejects a slice without a matching receipt' {[DqixAreaAssociationReader]::Area($PSScriptRoot,$synthOut,'B01M05',$token)} 'not included'
$sliceFile=Join-Path $synthOut 'areas\F02.json'
$sliceBytes=[IO.File]::ReadAllBytes($sliceFile)
try{
    $changedSlice=[byte[]]$sliceBytes.Clone();$changedSlice[20]=$changedSlice[20] -bxor 1;[IO.File]::WriteAllBytes($sliceFile,$changedSlice)
    Reject 'Viewer reader rejects a changed area slice' {[DqixAreaAssociationReader]::Area($synthWorkspace,$synthOut,'F02',$token)} 'slice changed'
}finally{[IO.File]::WriteAllBytes($sliceFile,$sliceBytes)}
$f02Copy=Join-Path $synthMap 'F02.amdj'
$before=[IO.File]::ReadAllBytes($f02Copy)
try{
    $modified=[byte[]]$before.Clone();$modified[20]=$modified[20] -bxor 1;[IO.File]::WriteAllBytes($f02Copy,$modified)
    Reject 'Viewer reader rejects changed original archives' {[DqixAreaAssociationReader]::Area($synthWorkspace,$synthOut,'F02',$token)} 'AMDJ changed'
}finally{[IO.File]::WriteAllBytes($f02Copy,$before)}
if([Threading.Thread]::CurrentThread.GetApartmentState() -eq [Threading.ApartmentState]::STA){
    $window=[DqixAreaAssociationsForm]::new($PSScriptRoot,$filteredOut,'F02')
    try{
        $window.Show();[Windows.Forms.Application]::DoEvents()
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while($window.StatusText -like 'Verifying*'){
            [Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15
            if($clock.Elapsed.TotalSeconds -gt 30){throw 'Association inspector timed out.'}
        }
        $rows=[Windows.Forms.ListView]$window.Controls.Find('AssociationModels',$true)[0]
        Assert 'Viewer renders 28 F02 declaration rows' ($rows.Items.Count -eq 28 -and $window.StatusText -like '*28 declarations*')
        $pattern=@($rows.Items|Where-Object {$_.SubItems[2].Text -ceq 'F02M9998'})
        Assert 'Viewer identifies the F02 pattern model as declared' ($pattern.Count -eq 1 -and $pattern[0].SubItems[0].Text -ceq 'declared' -and $pattern[0].SubItems[3].Text -ceq 'F02M9998.nsbmd')
        $pattern[0].Selected=$true
        $detail=[Windows.Forms.TextBox]$window.Controls.Find('AssociationDetails',$true)[0]
        Assert 'Viewer displays script, hash, companion and map-file evidence' ($detail.Text.Contains('F02M0000.bmdj') -and $detail.Text.Contains('DecodedSHA256:') -and $detail.Text.Contains('Companion: nsbtp') -and $detail.Text.Contains('F02.amdj > F02M9998.nsbmd'))
        $select=[Windows.Forms.ComboBox]$window.Controls.Find('AssociationArea',$true)[0]
        $select.SelectedItem='S03'
        $clock.Restart();while($window.StatusText -like 'Verifying*'){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15;if($clock.Elapsed.TotalSeconds -gt 30){throw 'S03 association inspector timed out.'}}
        Assert 'Viewer shows the S03 collision records without invented model members' ($rows.Items.Count -eq 14 -and @($rows.Items|Where-Object {$_.SubItems[0].Text -ceq 'collision' -and $_.SubItems[3].Text -ceq ''}).Count -eq 4)
        $select.SelectedItem='B01M05'
        $clock.Restart();while($window.StatusText -like 'Verifying*'){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15;if($clock.Elapsed.TotalSeconds -gt 30){throw 'B01M05 association inspector timed out.'}}
        Assert 'Viewer shows nine declared B01M05 models' ($rows.Items.Count -eq 9 -and @($rows.Items|Where-Object {$_.SubItems[0].Text -ceq 'declared'}).Count -eq 9)
        $select.SelectedItem='O00a'
        $clock.Restart();while($window.StatusText -like 'Verifying*'){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 15;if($clock.Elapsed.TotalSeconds -gt 30){throw 'O00a association inspector timed out.'}}
        Assert 'Viewer shows declared and unattached O00a models under shared AMBL' ($rows.Items.Count -eq 15 -and @($rows.Items|Where-Object {$_.SubItems[0].Text -ceq 'declared'}).Count -eq 14 -and @($rows.Items|Where-Object {$_.SubItems[0].Text -ceq 'unattached'}).Count -eq 1 -and $window.StatusText -like '*supported*')
    }finally{$window.Close();$window.Dispose()}
}
function Assert-Window([string]$Text,[string]$Name,[string]$Anchor,[string[]]$Patterns,[int]$Length=1200){
    $match=[regex]::Match($Text,$Anchor)
    if(!$match.Success){throw "FAIL: $Name (anchor not found: $Anchor)"}
    $window=$Text.Substring($match.Index,[Math]::Min($Length,$Text.Length-$match.Index))
    $missing=@($Patterns|Where-Object {![regex]::IsMatch($window,$_)})
    if($missing.Count -gt 0){Write-Host ("  window: "+$window);throw "FAIL: $Name (missing: $($missing -join ' | '))"}
    $script:checks++
    Write-Host "PASS: $Name"
}
if(!$SkipFullSurvey){
    Write-Host '--- generator full survey'
    $fullOut=Join-Path $run 'full-out'
    & $generator -UnpackedDirectory $unpacked -OutputDirectory $fullOut
    $fullSummary=Get-Content -LiteralPath (Join-Path $fullOut 'dqix-area-model-manifest-summary.json') -Raw|ConvertFrom-Json
    $fullPath=Join-Path $fullOut 'dqix-area-model-manifest.json'
    $fullText=[IO.File]::ReadAllText($fullPath)
    Assert 'Full survey writes both files and removes the incomplete marker' ((Test-Path -LiteralPath $fullPath) -and !(Test-Path -LiteralPath (Join-Path $fullOut 'INCOMPLETE.txt')))
    Assert 'Full survey pins the source inventory' ($fullSummary.Sources.AmdjCount -eq 669 -and $fullSummary.Sources.AmblCount -eq 681 -and $fullSummary.Sources.PairedCount -eq 665 -and ($fullSummary.Sources.UnpairedAmdj -join ',') -ceq 'O00a,O00b,O01a,O01b' -and @($fullSummary.Sources.UnpairedAmbl).Count -eq 16 -and ($fullSummary.Sources.UnpairedAmbl -join ',') -ceq 'ats_B,ats_C,ats_D,ats_E,ats_F,ats_H,ats_K,ats_M,ats_O,ats_R,ats_S,ats_T,ats_X,ats_Z,O00,O01')
    Assert 'Full survey pins every aggregate total' ($fullSummary.Totals.AreasSurveyed -eq 669 -and $fullSummary.Totals.SupportedAreas -eq 661 -and $fullSummary.Totals.BlockedAreas -eq 8 -and $fullSummary.Totals.Declarations -eq 5341 -and $fullSummary.Totals.DeclaredModels -eq 4096 -and $fullSummary.Totals.DeclaredPackages -eq 112 -and $fullSummary.Totals.DeclaredCollisions -eq 1133 -and $fullSummary.Totals.MissingModelMembers -eq 2 -and $fullSummary.Totals.UnavailableRecords -eq 22 -and $fullSummary.Totals.StoredModels -eq 4328 -and $fullSummary.Totals.DeclaredStoredModels -eq 4206 -and $fullSummary.Totals.UnattachedModels -eq 122 -and $fullSummary.Totals.UniqueModelHashes -eq 4272 -and $fullSummary.Totals.SharedModelHashes -eq 47)
    Assert 'Full survey pins the blocked area inventory' ((@($fullSummary.BlockedAreas) -join ',') -ceq 'B01M73,B01M75,B02M02,B04M03,B08M03,D17M04,F21,H07')
    Assert 'Full survey verifies four shared AMBL variant pairs' ((@($fullSummary.Sources.SharedAmblPairs|ForEach-Object {$_.Area}) -join ',') -ceq 'O00a,O00b,O01a,O01b' -and $fullSummary.Sources.SharedAmblPairs[0].AmblSHA256 -ceq '6df207a62b6f666511e5cbe969daafff75bbc9ac53c307603fccacb41b1eaffd')
    $areaMap=@{}
    foreach($a in $fullSummary.Areas){$areaMap[$a.Area]=$a}
    Assert 'Full survey pins the duplicate-archive pair counts' ($areaMap['C04M10'].Supported -eq $true -and $areaMap['C04M10'].Counts.Declarations -eq 7 -and $areaMap['C04M10'].Counts.StoredModels -eq 7 -and $areaMap['C04M10'].Counts.UnattachedModels -eq 0 -and $areaMap['B06M03'].Counts.Declarations -eq 7 -and $areaMap['B06M03'].Counts.StoredModels -eq 7)
    Assert 'Full survey pins the missing-member areas' ($areaMap['D13M02'].Counts.MissingModelMembers -eq 1 -and $areaMap['M08M06'].Counts.MissingModelMembers -eq 1)
    Assert 'Full survey pins the unavailable-record area' ($areaMap['B01M08'].Counts.UnavailableRecords -eq 1)
    Assert 'Full survey pins the blocked-anomaly areas and recovered O00a' ($areaMap['B01M75'].Supported -eq $false -and $areaMap['F20'].Supported -eq $true -and $areaMap['F20'].Counts.UnavailableRecords -eq 0 -and $areaMap['O00a'].Supported -eq $true -and $areaMap['O00a'].Counts.StoredModels -eq 15 -and $areaMap['O00a'].Counts.UnattachedModels -eq 1)
    $f20Slice=Get-Content -LiteralPath (Join-Path $fullOut 'areas\F20.json') -Raw|ConvertFrom-Json
    $f20Bank=@($f20Slice.Area.Banks|Where-Object {$_.Name -ceq 'F020M00T1'})
    Assert 'Full survey records the F20 bank alias visibly in the slice' ($f20Slice.Area.Supported -eq $true -and $f20Bank.Count -eq 1 -and $f20Bank[0].StoredName -ceq 'F20M00T1' -and $f20Bank[0].Aliased -eq $true -and $f20Bank[0].Stored -eq $true -and $f20Bank[0].Signature -ceq 'BTX0')
    Assert 'Full survey emits one hash-receipted slice per surveyed map file' (@($fullSummary.AreaFiles.PSObject.Properties).Count -eq 669 -and @(Get-ChildItem -LiteralPath (Join-Path $fullOut 'areas') -File -Filter '*.json').Count -eq 669)
    $stornway=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > C01M0001.obg','4d0d298fb614ad201cdf422c936e167b4824cf51a2f65154cfe59953ca9a8cfd',$token)
    $stornwayAreas='C01,C01M03,C01M04,C01M05,C01M06,C01M07,C01M08,C01M09,C01M10,C01M12,R01M01,R01M02,R01M03,R01M07,R01M08,R01M09,R01M10,R02M01,R02M02,R02M03,R02M04,R02M05,R03M01,R03M02,R03M03,R03M04,R03M05,R03M06,R04M01,R04M02,R04M03,R04M04,R04M05,R04M06,R05M01'
    Assert 'Stornway minimap loader links its thirty-five C01 and R 3D areas' ($null -ne $stornway -and $null -eq $stornway.Area -and (@($stornway.Targets|ForEach-Object {$_.Area}) -join ',') -ceq $stornwayAreas -and @($stornway.Targets|Where-Object {$_.Supported}).Count -eq 35)
    $loaderObgs=[ordered]@{
        'C01M0001'=@('4d0d298fb614ad201cdf422c936e167b4824cf51a2f65154cfe59953ca9a8cfd',$stornwayAreas)
        'F02M0001'=@('4fb8cbab8c00db683d068ff7cbd623e89b38d9f5e6a7f7fa9fd43f71fd01807b','F02,S03,S03M01,S04')
        'F09M0001'=@('7950181222927f01766a7af854915f0b996fab2d16732adfcba45cb539811b07','F09,S08,S08M01')
        'F10M0001'=@('36e74b5d0660b24c48c71efbce213503c600189cf570e0a11f082317dc72f7ad','F10,F54,S12,S12M01,S12M02')
        'F12M0001'=@('95adb06e25048d2e81fae94ce0ac726cf63a8ce9be780ce84fb7485aef6aad40','F12,S10,S10M01')
        'F23M0001'=@('015cd88a5c516bc0aeb023e18eb6ad6c20ac49ae2284059c57d5780c4af71ece','F23,S11,S11M01')
    }
    $loaderResolved=@{}
    foreach($obg in $loaderObgs.Keys){
        $resolved=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,('data\pack_lv5\minimap.gp2 > '+$obg+'.obg'),$loaderObgs[$obg][0],$token)
        $loaderResolved[$obg]=$resolved
        $expected=$loaderObgs[$obg][1]
        Assert ("Minimap loader links every "+$obg+" target included in the full manifest") ($null -ne $resolved -and $null -eq $resolved.Area -and (@($resolved.Targets|ForEach-Object {$_.Area}) -join ',') -ceq $expected -and @($resolved.Targets|Where-Object {$_.Supported}).Count -eq @($expected.Split(',')).Count)
    }
    $datLoaderLinks=@(
        @('C01M0001','R01M01','C01',50101,'0x6C'),@('C01M0001','R01M02','C01',50102,'0x6C'),@('C01M0001','R01M03','C01',50103,'0x6C'),
        @('C01M0001','R01M07','C01',50107,'0x6C'),@('C01M0001','R01M08','C01',50108,'0x6C'),@('C01M0001','R01M09','C01',50109,'0x6C'),@('C01M0001','R01M10','C01',50110,'0x6C'),
        @('C01M0001','R02M01','C01',50201,'0x6C'),@('C01M0001','R02M02','C01',50202,'0x6C'),@('C01M0001','R02M03','C01',50203,'0x6C'),@('C01M0001','R02M04','C01',50204,'0x6C'),@('C01M0001','R02M05','C01',50205,'0x6C'),
        @('C01M0001','R03M01','C01',50301,'0x6C'),@('C01M0001','R03M02','C01',50302,'0x6C'),@('C01M0001','R03M03','C01',50303,'0x6C'),@('C01M0001','R03M04','C01',50304,'0x6C'),@('C01M0001','R03M05','C01',50305,'0x6C'),@('C01M0001','R03M06','C01',50306,'0x6C'),
        @('C01M0001','R04M01','C01',50401,'0x6C'),@('C01M0001','R04M02','C01',50402,'0x6C'),@('C01M0001','R04M03','C01',50403,'0x6C'),@('C01M0001','R04M04','C01',50404,'0x6C'),@('C01M0001','R04M05','C01',50405,'0x6C'),@('C01M0001','R04M06','C01',50406,'0x6C'),@('C01M0001','R05M01','C01',50501,'0x6C'),
        @('F02M0001','S03M01','S03',5301,'0x6C'),
        @('F09M0001','S08M01','S08',5801,'0x6C'),
        @('F12M0001','S10M01','S10',6001,'0x6C'),
        @('F23M0001','S11M01','S11',6101,'0x6C'),
        @('F10M0001','S12M01','S12',6201,'0x6C'),@('F10M0001','S12M02','S12',6202,'0x6C')
    )
    $mapListInstructions=[DqixAreaScenes]::ReadScript([IO.File]::ReadAllBytes((Join-Path $unpacked 'data\data\map\maplist9.bin')))
    $mapListRows=@($mapListInstructions|Where-Object {$_.Opcode -eq 0x67})
    $minimapArchive=[DqixGpcVerifier]::Read([IO.File]::ReadAllBytes((Join-Path $unpacked 'data\data\pack_lv5\minimap.gp2')))
    $bmmpScripts=@{}
    foreach($member in $minimapArchive.Members){
        if($member.Name.EndsWith('.bmmp',[StringComparison]::OrdinalIgnoreCase)){
            $bmmpScripts[[IO.Path]::GetFileNameWithoutExtension($member.Name)]=[DqixAreaScenes]::ReadScript($member.Data)
        }
    }
    foreach($row in $datLoaderLinks){
        $obg=$row[0];$area=$row[1];$code=$row[2];$mapId=[int]$row[3];$opcode=[Convert]::ToInt32($row[4].Substring(2),16)
        $rows=@($mapListRows|Where-Object {@($_.Args).Length -eq 22 -and $_.Args[0] -is [int] -and $_.Args[0] -eq $mapId -and $_.Args[4] -is [string] -and $_.Args[4] -ceq $area})
        $ambl=[DqixAreaScenes]::ReadArchive([DqixAreaScenes]::ResolveAmblPath($mapRoot,$area,$token),$token)
        $dats=@($ambl.Members.Values|Where-Object {$_.Name.EndsWith('.dat',[StringComparison]::Ordinal)})
        $datCodes=@()
        if($dats.Count -eq 1){$datCodes=@([DqixAreaScenes]::ReadScript($dats[0].Data)|Where-Object {$_.Opcode -eq 0x68 -and @($_.Args).Length -eq 1 -and $_.Args[0] -is [string]}|ForEach-Object {$_.Args[0]})}
        $listed=$false;$obgListed=$false
        if($bmmpScripts.ContainsKey($code)){
            foreach($instruction in $bmmpScripts[$code]){
                if($instruction.Opcode -in @(0x66,0x6E) -and $null -ne $instruction.Args -and $instruction.Args.Length -ge 2 -and $instruction.Args[1] -is [string] -and $instruction.Args[1] -ceq $obg){$obgListed=$true}
                if($instruction.Opcode -ne $opcode -or $null -eq $instruction.Args){continue}
                $start=if($opcode -eq 0x6C){2}else{0}
                for($i=$start;$i -lt $instruction.Args.Length;$i++){if($instruction.Args[$i] -is [int] -and $instruction.Args[$i] -eq $mapId){$listed=$true}}
            }
        }
        $target=@($loaderResolved[$obg].Targets|Where-Object {$_.Area -ceq $area})
        Assert ("Loader evidence .dat 0x68 code "+$code+", maplist9 0x67 map id "+$mapId+", "+$code+".bmmp "+$row[4]+" OBG "+$obg+" links "+$area) ($rows.Count -eq 1 -and $dats.Count -eq 1 -and $datCodes.Count -eq 1 -and $datCodes[0] -ceq $code -and $listed -and $obgListed -and $target.Count -eq 1 -and $target[0].Supported)
    }
    $s07Link=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > S07M0001.obg','46704070297ab7d181bcb8e9d990012c9e02f90a844910d2cb72a49f3e437af4',$token)
    Assert 'Ambiguous S07 loader link requires a choice, never an automatic target' ($s07Link.Area -eq $null -and (@($s07Link.Targets|ForEach-Object {$_.Area}) -join ',') -ceq 'S07,S07M07' -and @($s07Link.Targets|Where-Object {$_.Supported}).Count -eq 2)
    $world=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > O00M0001.obg','175420712aa3d82da6ee65ba3277733d5f4b711b30469df9f67857b8ddb07d88',$token)
    Assert 'World map presents both BMBL-backed O00 area variants' ($world.Area -eq $null -and (@($world.Targets|ForEach-Object {$_.Area}) -join ',') -ceq 'O00a,O00b' -and @($world.Targets|Where-Object {$_.Supported}).Count -eq 2)
    $mg=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > D01M0101_MG.obg','ab1a4fc5a438fddedc1e0d9dbe9412802b1f02bc5b4b1fcf452961689d946fed',$token)
    $f38=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > F38M0001.obg','f31d2c966dd573f6071858bccc9dbeb61e47b049b05ef63973975e5627a05597',$token)
    Assert 'Pinned alternate map and F38 loader links remain exact' ($mg.Area -ceq 'D01M01' -and $mg.Group -ceq 'D01M0100' -and $f38.Area -eq $null -and ((@($f38.Targets|ForEach-Object {$_.Area})|Sort-Object) -join ',') -ceq 'F38,F44,H05,H06' -and @($f38.Targets|Where-Object {$_.Supported}).Count -eq 4)
    Assert 'Exception links reject mismatched source hashes' ($null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > D01M0101_MG.obg',('0'*64),$token) -and $null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > F38M0001.obg',('0'*64),$token) -and $null -eq [DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > O00M0001.obg',('0'*64),$token))
    foreach($case in @(
        @('D17M0401','da5546295203d6a59e912ba3ba9fa484aa3fb42995f5a4c6e48e9b412f666b62','D17M04'),
        @('F21M0001','8b82b8dfa350c3ab48ee4b6a773c51f323f83395814424d458eb3da98b4969b9','F21'))){
        $link=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,('data\pack_lv5\minimap.gp2 > '+$case[0]+'.obg'),$case[1],$token)
        Assert ("Blocked map "+$case[0]+" offers source evidence, not a 3D preview") ($link.Area -ceq $case[2] -and $link.Targets.Count -eq 1 -and !$link.Targets[0].Supported -and $link.Targets[0].Blocker -like 'Missing BMBL shared texture bank:*')
    }
    $f20Link=[DqixAreaAssociationReader]::ResolveMap($PSScriptRoot,$fullOut,'data\pack_lv5\minimap.gp2 > F20M0001.obg','923d91d5f129031a9f93c2ef815c9867253327a5721141844865a78856a2a78f',$token)
    Assert 'F20 minimap link is supported through the recorded bank alias' ($null -ne $f20Link -and $null -eq $f20Link.Area -and ((@($f20Link.Targets|ForEach-Object {$_.Area})|Sort-Object) -join ',') -ceq 'F20,F49,H14' -and @($f20Link.Targets|Where-Object {$_.Supported}).Count -eq 3 -and @($f20Link.Targets|Where-Object {$null -ne $_.Blocker}).Count -eq 0)
    $duplicate=[DqixAreaAssociationReader]::Area($PSScriptRoot,$fullOut,'C04M10',$token)
    $duplicateModel=@($duplicate['ModelIndex']|Where-Object {@($_['Names']) -contains 'B06M0300'})
    Assert 'Viewer reader exposes both verified map files for a shared model hash' ($duplicateModel.Count -eq 1 -and (@($duplicateModel[0]['MapFiles']|ForEach-Object {$_['Area']}) -join ',') -ceq 'B06M03,C04M10' -and @($duplicate['Area']['Declarations']).Count -eq 7)
    $missing=[DqixAreaAssociationReader]::Area($PSScriptRoot,$fullOut,'D13M02',$token)
    Assert 'Viewer reader preserves a declared but unstored model' (@($missing['Area']['Declarations']|Where-Object {$_['Name'] -ceq 'D13M0203' -and $null -eq $_['Member']}).Count -eq 1)
    $unavailable=[DqixAreaAssociationReader]::Area($PSScriptRoot,$fullOut,'B01M08',$token)
    Assert 'Viewer reader preserves a stored model with unavailable bank selection' (@($unavailable['Area']['Declarations']|Where-Object {$_['Name'] -ceq 'B01M0801' -and $_['Unavailable'] -ceq 'BMDJ texture bank is not loaded by AMBL.'}).Count -eq 1)
    Assert-Window $fullText 'Full survey indexes the shared B06M0300 model across two map files' '"DecodedSHA256":\s*"29d1d18be22ba4efbe4348ba8460b358c9eb6a53ab2a84d0e842040c9470fdf2"' @('"Area":\s*"B06M03"','"Area":\s*"C04M10"','"MemberName":\s*"B06M0300\.nsbmd"','"Status":\s*"declared"','"Groups":\s*\[\s*"B06M0300"\s*\]','"Scripts":\s*\[\s*"B06M0300\.bmdj"\s*\]') 1600
    Assert-Window $fullText 'Full survey records the C04M10 duplicate archive hash' '"AmdjPath":\s*"[^"]*C04M10\.amdj"' @('"AmdjSHA256":\s*"86261ee08c2dbc4f25bb6db13bdcfbd4942a1c68b33927432e59c0b8248d9b2f"','"Supported":\s*true') 600
    Assert-Window $fullText 'Full survey records the B06M03 duplicate archive hash' '"AmdjPath":\s*"[^"]*B06M03\.amdj"' @('"AmdjSHA256":\s*"86261ee08c2dbc4f25bb6db13bdcfbd4942a1c68b33927432e59c0b8248d9b2f"') 600
    Assert-Window $fullText 'Full survey records the unstored D13M0203 member' '"Name":\s*"D13M0203"' @('"Kind":\s*"model"','"Member":\s*null') 500
    Assert-Window $fullText 'Full survey records the unstored m08M0600 member' '"Name":\s*"m08M0600"' @('"Kind":\s*"model"','"Member":\s*null') 500
    Assert-Window $fullText 'Full survey records the B01M0801 bank-mask anomaly' '"Name":\s*"B01M0801"' @('"Member":\s*\{','"Unavailable":\s*"BMDJ texture bank is not loaded by AMBL\."') 1600
    Assert 'Full survey records the remaining missing-bank anomalies' ($fullText.Contains('Missing BMBL shared texture bank: B01M61T1') -and $fullText.Contains('Missing BMBL shared texture bank: B07M73T1') -and !$fullText.Contains('Missing BMBL shared texture bank: F020M00T1'))
    Assert-Window $fullText 'Full survey records the F20 bank alias visibly in the manifest' '"Name":\s*"F020M00T1"' @('"StoredName":\s*"F20M00T1"','"Aliased":\s*true','"Stored":\s*true','"Signature":\s*"BTX0"') 700
    $inventoryHash='17BEC81A675609352A8975A6B8A94485786A97F892BA493DADA67D67CF1B1F5B'
    if(Test-Path -LiteralPath $inventory){
        if($protected[$inventory] -ceq $inventoryHash){
            $rows=@(Get-Content -LiteralPath $inventory|Select-String -Pattern '\.amdj > [^,"]*\.nsbmd"')
            $c04=@(Get-Content -LiteralPath $inventory|Where-Object {$_ -match 'C04M10'})
            $c04Members=@(Get-Content -LiteralPath $inventory|Where-Object {$_ -match 'C04M10\.amdj > '})
            $c04Amdj=@($c04|Where-Object {$_ -match 'C04M10\.amdj"'})
            $c04Ambl=@($c04|Where-Object {$_ -match 'C04M10\.ambl"'})
            Assert 'Inventory coverage gap pins the files.csv member rows' ($rows.Count -eq 4321 -and $c04.Count -eq 2 -and @($c04|Where-Object {$_ -notmatch 'duplicate-archive'}).Count -eq 0 -and $c04Amdj.Count -eq 1 -and $c04Amdj[0] -match 'a005217' -and $c04Ambl.Count -eq 1 -and $c04Ambl[0] -match 'a005216')
            Assert 'Duplicate-archive members are inventoried once' ($c04Members.Count -eq 0 -and $fullSummary.Totals.StoredModels -eq $rows.Count + $areaMap['C04M10'].Counts.StoredModels)
        }else{Write-Warning 'files.csv differs from the pinned inventory; skipping the coverage-gap reconciliation.'}
    }else{Write-Warning 'files.csv is unavailable; skipping the inventory coverage-gap reconciliation.'}
}

Write-Host '--- integrity'
$changed=@($protected.Keys|Where-Object {(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash -cne $protected[$_]})
if($changed.Count -gt 0){Write-Host ('  changed: '+($changed -join '; '))}
Assert 'Protected archives, copies and the inventory are unchanged' ($changed.Count -eq 0)
Write-Host "PASS: $checks area-model-manifest checks. Artifacts: $run"
