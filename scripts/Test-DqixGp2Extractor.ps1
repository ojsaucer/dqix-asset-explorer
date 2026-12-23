[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
# Targeted single-member GP2 extractor checks, mirroring decomp
# src/Combat/Main/ExtractFileFromGP2.cpp:27-49 (commit 887e99fb;
# dqix-decomp-leads.json NewDevelopmentLeads[3]) + FileIO.h:43-49.
Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs","$PSScriptRoot\..\src\DqixDesktop\Export\DqixExportRules.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixGp2Extractor.cs")
$checks=0
function Assert([bool]$condition,[string]$name){if(!$condition){throw "FAIL: $name"};$script:checks++}
function Reject([scriptblock]$body,[string]$name){
    $failed=$false
    try{& $body|Out-Null}catch{$failed=$true}
    Assert $failed $name
}
# StringReplaceLanguageTag substitution (FileIO.h:43-49; cf. gl_<LG>.pac).
Assert ([DqixGp2Extractor]::ReplaceLanguageTag('gl_<LG>.pac','en') -ceq 'gl_en.pac') 'Language tag substitutes'
Assert ([DqixGp2Extractor]::ReplaceLanguageTag('dqa_01.spr','en') -ceq 'dqa_01.spr') 'Tagless template passes through'
Reject { [DqixGp2Extractor]::ReplaceLanguageTag('gl_<LG>.pac',$null) } 'Missing language with <LG> must fail'
Reject { [DqixGp2Extractor]::ReplaceLanguageTag('gl_<LG>.pac','en!') } 'Non-alphanumeric language must fail'
Reject { [DqixGp2Extractor]::ReplaceLanguageTag(('x'*126)+'<LG>','en') } 'Overlong localized path must fail'
# Single-member extraction against a real pinned GP2 (read-only; no ROM upload).
$sample="$PSScriptRoot\UNPACKED\data\data\ani\lay_dama.gp2"
if(Test-Path -LiteralPath $sample){
    $bytes=[IO.File]::ReadAllBytes($sample)
    $archive=[DqixGpcVerifier]::Read($bytes)
    Assert ($archive.Members.Count -eq 5) 'Real GPC2 fixture member count'
    $first=$archive.Members[0]
    $size=0
    $leaf=[DqixGp2Extractor]::ExtractFileFromGp2($bytes,$first.Name,[ref]$size)
    # NOTE: PowerShell binds (byte[], string, out int) via [ref]; the
    # (byte[], string, string, out int) overload is covered by the tag test below.
    Assert ($size -eq $first.Data.Length) 'outSize reports decoded member length'
    Assert ([DqixGpcVerifier]::Hash($leaf) -ceq $first.SHA256) 'Extracted member equals verified archive bytes'
    Reject { $sz=0; [DqixGp2Extractor]::ExtractFileFromGp2($bytes,'no_such_member.spr',[ref]$sz) } 'Unknown inner file must fail'
    $tagged=$first.Name.Substring(0,1)+'<LG>'+$first.Name.Substring(1)
    $code=$null
    if($first.Name -match '^(.*?)en(.*)$'){
        $tagged=$matches[1]+'<LG>'+$matches[2];$code='en'
    }
    if($code){
        $size2=0
        $leaf2=[DqixGp2Extractor]::ExtractFileFromGp2($bytes,$tagged,$code,[ref]$size2)
        Assert ([DqixGpcVerifier]::Hash($leaf2) -ceq $first.SHA256) 'Tagged template resolves to the same member'
    } else {
        Reject { [DqixGp2Extractor]::ReplaceLanguageTag($tagged,$null) } 'Tagged synthetic template requires a language'
    }
}
. "$PSScriptRoot\DqixTestOutput.ps1"
$output=New-DqixTestRun 'gp2x'
trap { $failure=$_; Clear-DqixTestRun -Path $output -Quiet; throw $failure }
@{Status='passed';Assertions=$checks;PublicationPerformed=$false}|ConvertTo-Json|Set-Content -LiteralPath "$output\summary.json" -Encoding UTF8
Write-Output "$checks GP2 extractor assertions passed. Report: $output\summary.json"
Clear-DqixTestRun -Path $output -Quiet
