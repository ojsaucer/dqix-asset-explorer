<#
.SYNOPSIS
Synthetic bounded verified-leaf tests. Does not run or modify coverage regressions.
#>
[CmdletBinding()]
param([string]$OutputDirectory)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$OutputDirectory){$OutputDirectory=New-DqixTestRun 'vl' -PathOnly;$ownTestRoot=$true}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if (('DqixCoverage' -as [type]) -or ('DqixGpcVerifier' -as [type])) {
    try {
        & (Join-Path $PSHOME 'powershell.exe') -NoProfile -NonInteractive -ExecutionPolicy Bypass `
            -File $PSCommandPath -OutputDirectory $OutputDirectory
        $isolatedExit = $LASTEXITCODE
    } finally { if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet} }
    if ($isolatedExit -ne 0) { throw "Isolated verified-leaf tests failed ($isolatedExit)." }
    return
}
$root=[IO.Path]::GetFullPath($OutputDirectory)
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet}; throw $failure }
if(Test-Path -LiteralPath $root){throw 'Test evidence must be fresh.'}
[IO.Directory]::CreateDirectory($root)|Out-Null
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixCoverage.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs"
$script:checks=0
$proofs=[Collections.Generic.List[object]]::new()
$negatives=[Collections.Generic.List[object]]::new()
function Assert([bool]$Condition,[string]$Message){
    if(!$Condition){throw "FAILED: $Message"}
    $script:checks++
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $failed=$false
    try{& $Action|Out-Null}catch{
        $failed=$true
        Assert ($_.Exception.ToString() -match $Pattern) "$Name explicit blocker: $($_.Exception.Message)"
        $negatives.Add([pscustomobject]@{Name=$Name;Error=$_.Exception.Message})
    }
    Assert $failed "$Name rejects"
}
function U16([byte[]]$B,[int]$O,[int]$V){[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V),0,$B,$O,2)}
function U32([byte[]]$B,[int]$O,[uint32]$V){[Buffer]::BlockCopy([BitConverter]::GetBytes($V),0,$B,$O,4)}
function Text([byte[]]$B,[int]$O,[string]$V){
    $text=[Text.Encoding]::ASCII.GetBytes($V);[Buffer]::BlockCopy($text,0,$B,$O,$text.Length)
}
function Pac([string[]]$Names,[object[]]$Payloads){
    $stream=[IO.MemoryStream]::new()
    for($i=0;$i -lt $Names.Length;$i++){
        $payload=[byte[]]$Payloads[$i]
        $step=(80+$payload.Length+15) -band (-bnot 15)
        $b=[byte[]]::new($step);Text $b 0 $Names[$i]
        U32 $b 64 80;U32 $b 68 $payload.Length;U32 $b 72 $step
        [Buffer]::BlockCopy($payload,0,$b,80,$payload.Length);$stream.Write($b,0,$b.Length)
    }
    $stream.Write([byte[]]::new(80),0,80)
    $b=$stream.ToArray();$stream.Dispose();return ,$b
}
function Lz([byte[]]$Bytes){
    $stream=[IO.MemoryStream]::new()
    $stream.WriteByte(16);$stream.WriteByte([byte]($Bytes.Length -band 255))
    $stream.WriteByte([byte](($Bytes.Length -shr 8) -band 255));$stream.WriteByte([byte](($Bytes.Length -shr 16) -band 255))
    for($i=0;$i -lt $Bytes.Length;$i+=8){$stream.WriteByte(0);$stream.Write($Bytes,$i,[Math]::Min(8,$Bytes.Length-$i))}
    $b=$stream.ToArray();$stream.Dispose();return ,$b
}
function Narc([byte[]]$Payload){
    $b=[byte[]]::new(60+$Payload.Length)
    Text $b 0 'NARC';U16 $b 4 0xfffe;U16 $b 6 0x100;U32 $b 8 $b.Length;U16 $b 12 16;U16 $b 14 3
    Text $b 16 'BTAF';U32 $b 20 20;U16 $b 24 1;U32 $b 32 $Payload.Length
    Text $b 36 'BTNF';U32 $b 40 16;U32 $b 44 4
    Text $b 52 'GMIF';U32 $b 56 (8+$Payload.Length)
    [Buffer]::BlockCopy($Payload,0,$b,60,$Payload.Length)
    return ,$b
}
function Gpc([byte[]]$Payload,[bool]$Compressed){
    $b=[byte[]]::new($(if($Compressed){56+$Payload.Length}else{44+$Payload.Length}))
    Text $b 0 $(if($Compressed){'GPC2'}else{'GPC1'})
    U16 $b 4 1;U16 $b 6 5
    $crc=[DqixGpcVerifier]::NameCRC([Text.Encoding]::ASCII.GetBytes('tile.bin'))
    if($Compressed){
        U16 $b 8 9;U16 $b 10 13;U16 $b 12 3;U16 $b 14 3;U32 $b 16 (($Payload.Length+4)/4)
        U32 $b 20 96;U32 $b 24 $crc;U32 $b 32 ($Payload.Length+4)
        U32 $b 36 96;Text $b 40 'tile.bin';U32 $b 52 ($Payload.Length*8)
        [Buffer]::BlockCopy($Payload,0,$b,56,$Payload.Length)
    }else{
        U16 $b 8 8;U16 $b 10 11;U32 $b 16 ($Payload.Length/4)
        U32 $b 20 $crc;U32 $b 28 $Payload.Length;Text $b 32 'tile.bin'
        [Buffer]::BlockCopy($Payload,0,$b,44,$Payload.Length)
    }
    return ,$b
}
function NewCase([string]$Name,[string[]]$Sources,[object[]]$Payloads,[string[]]$Chains){
    $directory=Join-Path $root $Name;[IO.Directory]::CreateDirectory($directory)|Out-Null
    $path=Join-Path $directory ([IO.Path]::GetFileName($Sources[0]))
    [IO.File]::WriteAllBytes($path,[byte[]]$Payloads[0])
    $rows=@(for($i=0;$i -lt $Sources.Length;$i++){
        [pscustomobject][ordered]@{
            LedgerKey=$Sources[$i]+'|indexes='+$Chains[$i];LedgerSource=$Sources[$i];Source=$Sources[$i]
            Ancestor=$(if($i -eq 0){''}else{$Sources[$i-1]});MemberIndexChain=$Chains[$i]
            SHA256=[DqixGpcVerifier]::Hash([byte[]]$Payloads[$i])
            Path=$(if($i -eq 0){$path}else{''});Original=$(if($i -eq 0){'True'}else{'False'})
        }
    })
    $ledger=Join-Path $directory 'coverage.csv'
    $rows|Export-Csv -LiteralPath $ledger -NoTypeInformation -Encoding UTF8
    return [pscustomobject]@{Directory=$directory;Ledger=$ledger;Rows=$rows;Leaf=$rows[$rows.Count-1];Path=$path}
}
function Resolver($Case){
    return [DqixCoverage]::CreateVerifiedLeafResolver($root,$Case.Ledger,[string[]]@($Case.Leaf.LedgerKey))
}
function Prove($Case){
    $resolver=Resolver $Case
    $leaf=$resolver.Resolve($Case.Leaf.LedgerKey,$Case.Leaf.SHA256,$Case.Leaf.MemberIndexChain)
    Assert ([DqixGpcVerifier]::Hash($leaf.Bytes) -eq $Case.Leaf.SHA256) 'leaf exact bytes'
    Assert ($leaf.RootSHA256 -eq $Case.Rows[0].SHA256) 'pinned original root hash'
    Assert ($leaf.IndexChain -eq $Case.Leaf.MemberIndexChain) 'exact index chain'
    Assert ([DqixGpcVerifier]::Hash([Text.Encoding]::UTF8.GetBytes($leaf.Proof)) -eq $leaf.IndexProofSHA256) 'index proof hash'
    $proof=$leaf.Proof|ConvertFrom-Json
    Assert ($proof.Steps.Count -eq ($leaf.IndexChain -split '/').Count) 'one independently hashed edge per chain step'
    $resolver.VerifyRootsUnchanged()
    $proofs.Add([pscustomobject]@{Name=[IO.Path]::GetFileName($Case.Directory);Proof=$proof;IndexProofSHA256=$leaf.IndexProofSHA256})
    return $resolver
}
$char=[byte[]]::new(48)
Text $char 0 'CHAR';U16 $char 4 1;U16 $char 6 1;U16 $char 8 1;U16 $char 10 0x7c00;U32 $char 12 32
$plain=NewCase 'pac' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
$r=Prove $plain
$returned=$r.Resolve($plain.Leaf.LedgerKey,$plain.Leaf.SHA256,'0')
$returned.Bytes[0]=0
Assert ($r.Resolve($plain.Leaf.LedgerKey,$plain.Leaf.SHA256,'0').Bytes[0] -eq 67) 'caller byte mutation cannot corrupt cached proof'
$lz=Lz $char
$null=Prove (NewCase 'lz' @('root.lz','root.lz > @lz10') @($lz,$char) @('root','0'))
$null=Prove (NewCase 'nested-narc-lz' @('root.narc','root.narc\member0','root.narc\member0 > @lz10') @((Narc $lz),$lz,$char) @('root','0','0/0'))
$gpc2=Gpc $char $true
$null=Prove (NewCase 'gpc2' @('root.gp2','root.gp2 > tile.bin') @($gpc2,$char) @('root','0'))
$gpc1=Gpc $char $false
$packed=[byte[]]::new(4+$gpc1.Length);U32 $packed 0 ($gpc1.Length*8);[Buffer]::BlockCopy($gpc1,0,$packed,4,$gpc1.Length)
$null=Prove (NewCase 'packed-gp1' @('root.gp1','root.gp1 > decompressed.gpc1','root.gp1 > decompressed.gpc1 > tile.bin') @($packed,$gpc1,$char) @('root','0','0/0'))
$duplicate=Pac @('same.bin','same.bin') @($char,$char)
$dup=NewCase 'duplicate-index' @('root.pac','root.pac > same.bin [index=1]') @($duplicate,$char) @('root','1')
$null=Prove $dup
$ambiguous=NewCase 'duplicate-name-only' @('root.pac','root.pac > same.bin') @($duplicate,$char) @('root','1')
Reject 'duplicate name without indexed identity' { $rr=Resolver $ambiguous;$rr.Resolve($ambiguous.Leaf.LedgerKey,$ambiguous.Leaf.SHA256,'1') } 'Indexed leaf source/chain differs'
Reject 'declared leaf hash mismatch' { $r.Resolve($plain.Leaf.LedgerKey,('0'*64),'0') } 'Expected leaf SHA256 differs'
Reject 'declared index mismatch' { $r.Resolve($plain.Leaf.LedgerKey,$plain.Leaf.SHA256,'1') } 'Expected index chain differs'
Reject 'unplanned identity' { $r.Resolve('missing-key',$plain.Leaf.SHA256,'0') } 'Leaf ledger identity missing'
Reject 'bounded request set' { [DqixCoverage]::CreateVerifiedLeafResolver($root,$plain.Ledger,[string[]]::new(4097)) } 'exceeds 4096 bound'
$missingIndex=NewCase 'missing-index' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','7')
Reject 'out-of-range member index' { $rr=Resolver $missingIndex;$rr.Resolve($missingIndex.Leaf.LedgerKey,$missingIndex.Leaf.SHA256,'7') } 'Authoritative member index missing'
$nonOriginal=NewCase 'non-original-root' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
$nonOriginal.Rows[0].Original='False';$nonOriginal.Rows|Export-Csv $nonOriginal.Ledger -NoTypeInformation -Encoding UTF8
Reject 'extracted container cannot replace original root' { Resolver $nonOriginal } 'terminate at an original root'
$cycle=NewCase 'cyclic-ancestry' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
$cycle.Rows[0].Ancestor=$cycle.Leaf.LedgerSource;$cycle.Rows|Export-Csv $cycle.Ledger -NoTypeInformation -Encoding UTF8
Reject 'cyclic ledger ancestry' { Resolver $cycle } 'ancestry exceeds bound or cycles'
$outside=NewCase 'outside-root' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
$outside.Rows[0].Path="$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixCoverage.cs";$outside.Rows|Export-Csv $outside.Ledger -NoTypeInformation -Encoding UTF8
Reject 'outside original root' { $rr=Resolver $outside;$rr.Resolve($outside.Leaf.LedgerKey,$outside.Leaf.SHA256,'0') } 'Original root path missing/outside workspace'
$badRoot=NewCase 'changed-root' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
[IO.File]::WriteAllBytes($badRoot.Path,[byte[]]@(1,2,3))
Reject 'root bytes differ from ledger' { $rr=Resolver $badRoot;$rr.Resolve($badRoot.Leaf.LedgerKey,$badRoot.Leaf.SHA256,'0') } 'Original root SHA256 differs'
$badLeaf=NewCase 'wrong-indexed-hash' @('root.pac','root.pac > tile.bin') @((Pac @('tile.bin') @(,$char)),$char) @('root','0')
$badLeaf.Leaf.SHA256='0'*64;$badLeaf.Rows|Export-Csv $badLeaf.Ledger -NoTypeInformation -Encoding UTF8
Reject 'indexed payload differs from ledger' { $rr=Resolver $badLeaf;$rr.Resolve($badLeaf.Leaf.LedgerKey,$badLeaf.Leaf.SHA256,'0') } 'SHA256 differs from pinned ledger'
$inner=Pac @('tile.bin') @(,$char)
$container=NewCase 'container-as-leaf' @('root.pac','root.pac > inner.pac') @((Pac @('inner.pac') @(,$inner)),$inner) @('root','0')
Reject 'container cannot substitute leaf' { $rr=Resolver $container;$rr.Resolve($container.Leaf.LedgerKey,$container.Leaf.SHA256,'0') } 'leaf is a container'
$sprite=[byte[]]::new(138);U16 $sprite 0 16;U16 $sprite 2 3
for($i=0;$i -lt 16;$i++){U16 $sprite (4+8*$i) 8;U16 $sprite (6+8*$i) 8};U32 $sprite 132 1
$null=Prove (NewCase 'spr-priority' @('root.pac','root.pac > sprite.spr') @((Pac @('sprite.spr') @(,$sprite)),$sprite) @('root','0'))
$spriteTraversal=NewCase 'spr-not-lz' @('sprite.spr','sprite.spr > @lz10') @($sprite,$char) @('root','0')
Reject 'valid SPR cannot become LZ10' { $rr=Resolver $spriteTraversal;$rr.Resolve($spriteTraversal.Leaf.LedgerKey,$spriteTraversal.Leaf.SHA256,'0') } 'non-container'
$corrupt=[byte[]]$gpc2.Clone();$corrupt[24]=$corrupt[24] -bxor 1
$badGpc=NewCase 'bad-crc' @('root.gp2','root.gp2 > tile.bin') @($corrupt,$char) @('root','0')
Reject 'GPC filename CRC validation preserved' { $rr=Resolver $badGpc;$rr.Resolve($badGpc.Leaf.LedgerKey,$badGpc.Leaf.SHA256,'0') } 'invalid container'
$badLz=NewCase 'truncated-lz' @('root.lz','root.lz > @lz10') @([byte[]]@(16,4,0,0,128,0,0),$char) @('root','0')
Reject 'malformed compression never yields leaf' { $rr=Resolver $badLz;$rr.Resolve($badLz.Leaf.LedgerKey,$badLz.Leaf.SHA256,'0') } 'non-container or invalid container'
$cachedRoot=[IO.File]::ReadAllBytes($plain.Path);$cachedRoot[80]=0;[IO.File]::WriteAllBytes($plain.Path,$cachedRoot)
Reject 'cached roots are rechecked' { $r.Resolve($plain.Leaf.LedgerKey,$plain.Leaf.SHA256,'0') } 'Original root changed after verified inspection'
Reject 'end-of-run root proof validation' { $r.VerifyRootsUnchanged() } 'Original root changed after verified inspection'
$proofs.ToArray()|ConvertTo-Json -Depth 16|Set-Content "$root\proofs.json" -Encoding UTF8
$negatives.ToArray()|ConvertTo-Json -Depth 5|Set-Content "$root\negative-tests.json" -Encoding UTF8
@{Assertions=$script:checks;Status='passed';PositiveProofs=$proofs.Count;NegativeCases=$negatives.Count}|ConvertTo-Json|Set-Content "$root\summary.json" -Encoding UTF8
Write-Host "$script:checks verified-leaf assertions passed. Evidence: $root"
if($ownTestRoot){Clear-DqixTestRun -Path $OutputDirectory -Quiet}
