<# Bounded, synthetic, whole-schema validation and lossless atomic import tests. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResearchStore.ps1"
. "$PSScriptRoot\..\tests\workbench\ResearchFixture.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\research-store-'+[guid]::NewGuid().ToString('N').Substring(0,12));[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0
function Assert([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++}
function Reject([scriptblock]$Action,[string]$Name){$bad=$false;try{& $Action|Out-Null}catch{$bad=$true};Assert $bad $Name}
$store=New-ResearchFixtureStore;$json=[DqixResearchStore]::ExportJson($store)
Assert (([DqixResearchStore]::FromJson($json)).relationships.Count -eq 1) 'all entity/relationship data round-trips'
Assert ([DqixResearchStore]::PreviewImport($json).valid) 'canonical fixture accepted'
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new()
$badJsons=[Collections.Generic.List[string]]::new()
$badJsons.Add('{"schemaVersion":2,"claims":[{}]}')
$badJsons.Add($json.Replace('"schemaVersion":2','"schemaVersion":999'))
$badJsons.Add($json.Replace('"schemaVersion":2','"schemaVersion":2,"schemaVersion":2'))
$badJsons.Add($json.Replace('"schemaVersion":2','schemaVersion:2'))
$badJsons.Add($json.Replace('"noGameBytes":true','"noGameBytes":false'))
foreach($mutation in @('empty-pin','short-commit','invalid-address','invalid-module','duplicate-id','wrong-shape','dangling-relationship','dangling-review','unknown-field','overflow-bits','invalid-history','future-changes','wrong-type','missing-author','verified-guess','manual-supported','bad-time')) {
    $copy=$serializer.DeserializeObject($json)
    switch($mutation) {
        'empty-pin' {$copy.claims[0].sourcePin=@{}}
        'short-commit' {$copy.proposals[0].codeReference.commit='abc'}
        'invalid-address' {$copy.claims[0].sourcePin.address='somewhere'}
        'invalid-module' {$copy.claims[0].sourcePin.module='arbitrary'}
        'duplicate-id' {$copy.entities[1].id=$copy.entities[0].id}
        'wrong-shape' {$copy.claims=@{not='an array'}}
        'dangling-relationship' {$copy.relationships[0].to='code:missing'}
        'dangling-review' {$copy.reviews=@(@{id='review:invalid';recordId='asset:synthetic';reviewer='Synthetic reviewer';action='reviewed';rationale='no';timestamp='2026-10-19T00:00:00.0000000+00:00'})}
        'unknown-field' {$copy.proposals[0]['gameBytes']='forbidden payload field'}
        'overflow-bits' {$copy.proposals[0].offset=0;$copy.proposals[0].bitRange=@{start=[int]::MaxValue;length=2}}
        'invalid-history' {$copy.claims[0].history=@(@{id='review:missing';recordId='claim:synthetic';reviewer='R';action='reviewed';rationale='no persisted event';timestamp='2026-10-19T00:00:00.0000000+00:00'})}
        'future-changes' {$copy.changeSetSchemaVersion=2}
        'wrong-type' {$copy.entities[0].label=123}
        'missing-author' {$copy.proposals[0].Remove('author')|Out-Null}
        'verified-guess' {$copy.relationships[0].uncertainty='verified'}
        'manual-supported' {$copy.relationships[0].uncertainty='supported'}
        'bad-time' {$copy.claims[0].updatedAt='yesterday'}
    }
    $badJsons.Add($serializer.Serialize($copy))
}
$badJsons.Add('{' + ('"padding":"'+('x'*([DqixResearchStore]::MaxPackageBytes+1))+'"}'))
$badJsons.Add(('['*40)+'0'+(']'*40))
foreach($bad in $badJsons){
    Assert (![DqixResearchStore]::PreviewImport($bad).valid) 'invalid metadata rejected at preview'
    Reject {[DqixResearchStore]::FromJson($bad)} 'same invalid metadata rejected at direct parse'
    $target=New-ResearchFixtureStore;$before=[DqixResearchStore]::ExportJson($target)
    $result=[DqixResearchStore]::ApplyImport($target,$bad)
    Assert (!$result.valid) 'invalid metadata rejected at apply'
    Assert ([DqixResearchStore]::ExportJson($target) -ceq $before) 'invalid apply leaves complete original store unchanged'
}
foreach($field in @('entity-label','proposal-time','claim-time','relationship-stale','bit-range','review-time','history-rationale')){
    $a=New-ResearchFixtureStore;$b=New-ResearchFixtureStore
    switch($field){
        'entity-label' {$b.entities[0].label='Changed label'}
        'proposal-time' {$b.proposals[0].updatedAt='2026-10-20T00:00:00.0000000+00:00'}
        'claim-time' {$b.claims[0].updatedAt='2026-10-20T00:00:00.0000000+00:00'}
        'relationship-stale' {$b.relationships[0].stale=$true}
        'bit-range' {$b.proposals[0].offset=0;$b.proposals[0].bitRange=[DqixResearchStore+BitRange]@{start=4;length=4}}
        default {
            $r=[DqixResearchStore+ReviewEvent]@{id='review:synthetic';recordId='claim:synthetic';reviewer='Synthetic reviewer';action='comment';rationale='Original rationale';timestamp='2026-10-19T00:00:00.0000000+00:00'}
            $a.reviews.Add($r);$a.claims[0].history.Add($r)
            $b=[DqixResearchStore]::FromJson([DqixResearchStore]::ExportJson($a))
            if($field -eq 'review-time'){$b.reviews[0].timestamp='2026-10-20T00:00:00.0000000+00:00';$b.claims[0].history[0].timestamp=$b.reviews[0].timestamp}
            else{$b.reviews[0].rationale='Opposite rationale';$b.claims[0].history[0].rationale=$b.reviews[0].rationale}
        }
    }
    $conflicts=[DqixResearchStore]::DetectConflicts($a,$b)
    Assert ($conflicts.Count -gt 0) "semantic difference $field surfaces as conflict"
    $before=[DqixResearchStore]::ExportJson($a);$incoming=[DqixResearchStore]::ExportJson($b)
    $result=[DqixResearchStore]::ApplyImport($a,$incoming)
    Assert (!$result.valid -and [DqixResearchStore]::ExportJson($a) -ceq $before) 'unresolved conflict rejects atomically, including new records'
    $choices=[Collections.Generic.Dictionary[string,bool]]::new();foreach($c in $conflicts){$choices[[DqixResearchStore]::ConflictKey($c.recordType,$c.recordId)]=$true}
    $result=[DqixResearchStore]::ApplyImportResolved($a,$incoming,$choices)
    Assert $result.valid 'explicit per-record choices apply valid complete merge'
    Assert ([DqixResearchStore]::DetectConflicts($a,$b).Count -eq 0) 'resolved imported fields are not silently lost'
}
$target=[DqixResearchStore]::Create();$result=[DqixResearchStore]::ApplyImport($target,$json)
Assert ($result.valid -and $target.entities.Count -eq 2 -and $target.relationships.Count -eq 1 -and $target.proposals.Count -eq 1) 'import preserves every collection'
$before=[DqixResearchStore]::ExportJson($target);$result=[DqixResearchStore]::ApplyImport($target,$json)
Assert ($result.valid -and $result.skippedDuplicates -eq 5 -and [DqixResearchStore]::ExportJson($target) -ceq $before) 'identical repeated import is nonmutating duplicate skip'
$legacy=$json.Replace('"schemaVersion":2','"schemaVersion":1');$old=[DqixResearchStore]::FromJson($legacy)
Assert $old.IsReadOnly 'recognized schema 1 opens read-only'
Assert ([DqixResearchStore]::ExportJson($old) -ceq $legacy) 'legacy original JSON retained exactly without migration'
Reject {[DqixResearchStore]::AddEntity($old,[DqixResearchStore+Entity]@{id='asset:no';type='asset';label='No'})} 'legacy mutation API blocked'
Assert (![DqixResearchStore]::ApplyImport([DqixResearchStore]::Create(),$legacy).valid) 'legacy import does not silently upgrade'
$out=Join-Path $tmp 'reports';$one=Export-DqixResearch $store $out;$two=Export-DqixResearch $store $out
Assert ($one.JsonPath -ne $two.JsonPath -and (Test-Path $one.MarkdownPath) -and (Test-Path $two.JsonPath)) 'repeated JSON and Markdown exports use fresh paths'
Reject {[DqixResearchStore]::ExportJson($store,$one.JsonPath)} 'existing export never overwritten'
Assert (Test-DqixResearchPackage $one.JsonPath) 'PowerShell validator shares canonical schema boundary'
Assert ([DqixResearchStore]::IsSafeLink('https://example.invalid/research') -and ![DqixResearchStore]::IsSafeLink('javascript:alert(1)')) 'links allow only explicit safe HTTPS'
Write-Output "PASS: $script:checks research schema/import checks. Evidence: $tmp"
