<#
.SYNOPSIS
Read-only citation check tests for DqixCitationCheck against the reviewed reference index.
.DESCRIPTION
The real data\reference-index\reference-index.json (format 2, e40c44b) is the primary
fixture; small synthetic index files cover shapes the real index cannot represent
(ambiguous, unresolved and padded entries). Research comes from a synthetic leased project
under a unique temp directory. The check is a metadata cross-check only: it never verifies,
never writes and never marks records stale. This test proves only that the mechanics behave
as documented; no ROM preparation or extraction runs.
#>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
$repo=Split-Path -Parent $PSScriptRoot
. "$repo\tests\workbench\ResearchControls.ps1"
. "$repo\tests\workbench\ResearchFixture.ps1"
. "$PSScriptRoot\DqixCitationCheck.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\citchk-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Reject([scriptblock]$Action,[string]$Pattern,[string]$Name){
    $message=''
    try{& $Action | Out-Null}catch{$message=$_.Exception.Message}
    Check ($message.Length -gt 0 -and $message -match $Pattern) $Name
}
function SnapshotTree([string]$Root){
    if(!(Test-Path -LiteralPath $Root -PathType Container)){return ''}
    $lines=New-Object 'System.Collections.Generic.List[string]'
    foreach($item in @(Get-ChildItem -LiteralPath $Root -Recurse -Force | Sort-Object FullName)){
        $relative=$item.FullName.Substring($Root.Length).TrimStart('\')
        if($item.PSIsContainer){$lines.Add('dir '+$relative)}
        else{
            # The live lease holds project.lock with delete-on-close, so it cannot be
            # hashed from this process; it is recorded as locked and compared by presence.
            $hash='locked'
            try{$hash=[DqixDurableJson]::Hash($item.FullName)}catch{$hash='locked'}
            $lines.Add('file '+$relative+' '+$item.Length+' '+$hash)
        }
    }
    return ($lines -join "`n")
}
function Write-IndexJson([string]$Path,[hashtable]$Overrides){
    $document=[ordered]@{
        FormatVersion=2
        Repository='https://github.com/ZevyaDev/dqix-decomp'
        Commit='e40c44b35bc9583a8a0afaca2e8751f8da294533'
        Branch=$null
        Region='USA'
        Modules=@('arm9')
        Overlays=@()
        Symbols=@()
        SourceRanges=@()
    }
    foreach($key in @($Overrides.Keys)){$document[$key]=$Overrides[$key]}
    [IO.File]::WriteAllText($Path,($document|ConvertTo-Json -Depth 8),(New-Object Text.UTF8Encoding($false)))
}
function Invoke-CitationCli([object[]]$CliArguments){
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=Join-Path $PSHOME 'powershell.exe'
    $arguments=New-Object 'System.Collections.Generic.List[string]'
    foreach($argument in @('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'DqixCitationCheck.ps1'))){$arguments.Add([string]$argument)}
    foreach($argument in $CliArguments){$arguments.Add([string]$argument)}
    $start.Arguments=($arguments|ForEach-Object {'"'+($_ -replace '"','""')+'"'}) -join ' '
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$start
    try{
        if(!$process.Start()){throw 'The citation check process failed to start.'}
        $outTask=$process.StandardOutput.ReadToEndAsync();$errTask=$process.StandardError.ReadToEndAsync()
        if(!$process.WaitForExit(120000)){$process.Kill();throw 'The citation check process timed out.'}
        [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($outTask,$errTask),10000)
        $script:cliExit=$process.ExitCode
        return ($outTask.Result+"`n"+$errTask.Result)
    } finally {
        if(!$process.HasExited){$process.Kill()}
        $process.Dispose()
    }
}
function New-ReviewedPin([string]$Module,[string]$Address,[string]$Symbol){
    $pin=[DqixResearchStore+CodeReference]::new()
    $pin.repository='ZevyaDev/dqix-decomp'
    $pin.commit='e40c44b35bc9583a8a0afaca2e8751f8da294533'
    $pin.region='USA'
    $pin.module=$Module
    $pin.address=$Address
    $pin.symbol=$Symbol
    return $pin
}
function New-CitationFixtureStore($MatchPin,$ModuleMissPin,$SymbolMissPin){
    $store=[DqixResearchStore]::Create();$now='2026-10-19T00:00:00.0000000+00:00'
    $store.entities.Add([DqixResearchStore+Entity]@{id='asset:synthetic';type='asset';label='Synthetic fixture texture'})
    $store.entities.Add([DqixResearchStore+Entity]@{id='code:synthetic';type='code';label='Synthetic code reference; not verified'})
    $store.relationships.Add([DqixResearchStore+Relationship]@{id='relationship:synthetic';from='asset:synthetic';to='code:synthetic';kind='reference';provenance='user-claim';uncertainty='hypothesis';sourcePin=$SymbolMissPin})
    $store.claims.Add([DqixResearchStore+Claim]@{id='claim:synthetic';entityId='asset:synthetic';author='Synthetic claim author';rationale='Synthetic claim rationale; no proof';createdAt=$now;updatedAt=$now;sourcePin=$MatchPin})
    $store.proposals.Add([DqixResearchStore+FieldProposal]@{id='proposal:zeta';entityId='asset:synthetic';parentType='Asset';proposedName='synthetic_zeta';rationale='Synthetic rationale';author='Synthetic proposal author z';createdAt=$now;updatedAt=$now;referenceProvenance='user-claim';codeReference=$MatchPin})
    $store.proposals.Add([DqixResearchStore+FieldProposal]@{id='proposal:alpha';entityId='asset:synthetic';parentType='Asset';proposedName='synthetic_alpha';rationale='Synthetic rationale';author='Synthetic proposal author a';createdAt=$now;updatedAt=$now;referenceProvenance='user-claim';codeReference=$ModuleMissPin})
    return [DqixResearchStore]::FromJson([DqixResearchStore]::ExportJson($store))
}

$indexPath=Join-Path $repo 'data\reference-index\reference-index.json'
$indexHashBefore=[DqixDurableJson]::Hash($indexPath)
$session=$null
$window=$null
try{
    # A. Load: the real reviewed index and the fail-closed refusals (each writes nothing).
    $index=[DqixCitationCheck+CitationIndex]::Load($indexPath)
    Check ($index.FormatVersion -eq 2) 'the real reviewed index loads as format 2'
    Check ($index.Repository -ceq 'https://github.com/ZevyaDev/dqix-decomp') 'the real index names the reviewed repository'
    Check ($index.Commit -ceq 'e40c44b35bc9583a8a0afaca2e8751f8da294533') 'the real index pins commit e40c44b'
    Check ($index.Region -ceq 'USA') 'the real index covers region USA'
    Check (@($index.Modules).Count -eq 3 -and @($index.Modules) -contains 'arm9' -and @($index.Modules) -contains 'ov025' -and @($index.Modules) -contains 'ov000') 'the real index lists the three reviewed modules'
    Check (@($index.Symbols).Count -eq 12) 'the real index lists 12 symbol entries'
    Check (@($index.SourceRanges).Count -eq 13) 'the real index lists 13 source ranges'
    $emptyIndex=Join-Path $tmp 'empty.json';[IO.File]::WriteAllText($emptyIndex,'')
    $malformed=Join-Path $tmp 'malformed.json';[IO.File]::WriteAllText($malformed,'{"FormatVersion":')
    $formatOne=Join-Path $tmp 'format-1.json';Write-IndexJson $formatOne @{FormatVersion=1}
    $badCommit=Join-Path $tmp 'bad-commit.json';Write-IndexJson $badCommit @{Commit='abc123'}
    $badRepository=Join-Path $tmp 'no-repository.json';Write-IndexJson $badRepository @{Repository=''}
    $badRegion=Join-Path $tmp 'no-region.json';Write-IndexJson $badRegion @{Region=''}
    $noModules=Join-Path $tmp 'no-modules.json';Write-IndexJson $noModules @{Modules=@()}
    $snapshotBefore=SnapshotTree $tmp
    Reject {[DqixCitationCheck+CitationIndex]::Load((Join-Path $tmp 'missing.json'))} 'not found' 'a missing index file is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($emptyIndex)} 'is empty' 'an empty index file is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($malformed)} 'not valid JSON' 'malformed JSON is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($formatOne)} 'format 2 is required' 'format version 1 is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($badCommit)} '40-hex' 'a commit that is not 40 hex is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($badRepository)} 'Repository is required' 'an empty repository is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($badRegion)} 'Region is required' 'an empty region is refused'
    Reject {[DqixCitationCheck+CitationIndex]::Load($noModules)} 'no indexed modules' 'an index without modules is refused'
    Check ((SnapshotTree $tmp) -ceq $snapshotBefore) 'every load refusal left the temp directory byte-identical'

    # B. Statuses through the reviewed index (exact-only matching).
    $matchPin=New-ReviewedPin 'arm9' '0x0206ef48' '_Z28RelocateThreeFields_0206ef48P12List0206f170P17MonsterDefinition'
    $match=[DqixCitationCheck]::CheckPin($index,$matchPin)
    Check ($match.Status -ceq 'Match') 'an exact reviewed pin reports Match'
    Check ($match.Module -ceq 'arm9' -and $match.Address -ceq '0x0206ef48' -and $match.Symbol -ceq $matchPin.symbol) 'a Match fills module, address and the indexed symbol'
    Check ($match.SourcePath -ceq 'src/Combat/Main/RelocateThreeFields.cpp') 'a Match fills the reviewed source path'
    Check ($match.ImmutableUrl -ceq 'https://github.com/ZevyaDev/dqix-decomp/blob/e40c44b35bc9583a8a0afaca2e8751f8da294533/src/Combat/Main/RelocateThreeFields.cpp#L6-L12') 'a Match fills the reviewed immutable URL'
    Check ($match.Reason -match 'exactly') 'a Match reason states the exact match'
    $casePin=New-ReviewedPin 'arm9' '0x0206ef48' $matchPin.symbol
    $casePin.repository='zevyadev/DQIX-DECOMP'
    Check (([DqixCitationCheck]::CheckPin($index,$casePin)).Status -ceq 'Match') 'a case-varied pin repository still reports Match'
    $foreignPin=New-ReviewedPin 'arm9' '0x0206ef48' $matchPin.symbol
    $foreignPin.repository='someone-else/dqix-decomp'
    $foreign=[DqixCitationCheck]::CheckPin($index,$foreignPin)
    Check ($foreign.Status -ceq 'RepositoryMismatch') 'a pin from another repository reports RepositoryMismatch'
    Check ($null -eq $foreign.SourcePath -and $null -eq $foreign.ImmutableUrl) 'RepositoryMismatch fills no source path or immutable URL'
    Check (($foreign.Reason -match [regex]::Escape($foreignPin.repository)) -and ($foreign.Reason -match [regex]::Escape($index.Repository))) 'the RepositoryMismatch reason names both repositories'
    $foreignOldPin=New-ReviewedPin 'arm9' '0x0206ef48' $matchPin.symbol
    $foreignOldPin.repository='someone-else/dqix-decomp';$foreignOldPin.commit='0'*40
    Check (([DqixCitationCheck]::CheckPin($index,$foreignOldPin)).Status -ceq 'RepositoryMismatch') 'repository identity is checked before the commit'
    $repoSymbols=@(@{Name='func_repo';Symbol='func_repo';Address='0x02020000';Module='arm9';Status='resolved';Resolution='resolved';SourcePath='src/repo.cpp'})
    $repoPin=New-ReviewedPin 'arm9' '0x02020000' 'func_repo'
    $dotGitIndexPath=Join-Path $tmp 'index-dotgit-repository.json'
    Write-IndexJson $dotGitIndexPath @{Repository='https://github.com/ZevyaDev/dqix-decomp.git/';Symbols=$repoSymbols}
    Check (([DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($dotGitIndexPath)),$repoPin)).Status -ceq 'Match') 'an index repository with .git and a trailing slash normalizes to owner/repository'
    $bareIndexPath=Join-Path $tmp 'index-bare-repository.json'
    Write-IndexJson $bareIndexPath @{Repository='ZevyaDev/dqix-decomp';Symbols=$repoSymbols}
    Check (([DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($bareIndexPath)),$repoPin)).Status -ceq 'Match') 'a bare owner/repository index repository reports Match'
    $gitlabRepository='https://gitlab.com/ZevyaDev/dqix-decomp'
    $gitlabIndexPath=Join-Path $tmp 'index-gitlab-repository.json'
    Write-IndexJson $gitlabIndexPath @{Repository=$gitlabRepository;Symbols=$repoSymbols}
    $gitlab=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($gitlabIndexPath)),$repoPin)
    Check ($gitlab.Status -ceq 'RepositoryMismatch') 'a non-GitHub index repository reports RepositoryMismatch'
    Check (($gitlab.Reason -match 'cannot be compared to owner/repository') -and ($gitlab.Reason -match [regex]::Escape($repoPin.repository)) -and ($gitlab.Reason -match [regex]::Escape($gitlabRepository)) -and ($gitlab.Reason -match [regex]::Escape('https://github.com/<owner>/<repository>'))) 'the non-GitHub reason says owner/repository cannot be compared and states the expected GitHub form'
    $badRepositoryValues=@('http://github.com/ZevyaDev/dqix-decomp','https://github.com/ZevyaDev/dqix-decomp?tab=readme','https://github.com/ZevyaDev/dqix-decomp#readme','https://github.com/ZevyaDev/dqix-decomp/extra','ZevyaDev/dqix-decomp/extra','https://github.com//dqix-decomp','https://github.com/ZevyaDev/dqix decomp')
    $allRejected=$true
    foreach($badRepository in $badRepositoryValues){
        $badIndex=[DqixCitationCheck+CitationIndex]::new();$badIndex.Repository=$badRepository
        if(([DqixCitationCheck]::CheckPin($badIndex,$repoPin)).Status -cne 'RepositoryMismatch'){$allRejected=$false}
    }
    Check $allRejected 'other schemes, query/fragment, extra segments, empty segments and invalid characters fail closed'
    $addressOnlyPin=New-ReviewedPin 'arm9' '0x0206ef48' $null
    $addressOnly=[DqixCitationCheck]::CheckPin($index,$addressOnlyPin)
    Check ($addressOnly.Status -ceq 'AddressOnly') 'a pin without an asserted symbol reports AddressOnly'
    Check ($addressOnly.Reason -match [regex]::Escape($matchPin.symbol)) 'the AddressOnly reason names the indexed symbol'
    $symbolMismatch=[DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'arm9' '0x0206ef48' 'func_0206ef48_demangled'))
    Check ($symbolMismatch.Status -ceq 'SymbolMismatch') 'a wrong symbol at an indexed address reports SymbolMismatch'
    Check (($symbolMismatch.Reason -match [regex]::Escape('func_0206ef48_demangled')) -and ($symbolMismatch.Reason -match [regex]::Escape($matchPin.symbol))) 'the SymbolMismatch reason shows both spellings'
    $oldPin=New-ReviewedPin 'arm9' '0x0206ef48' $matchPin.symbol;$oldPin.commit='0'*40
    $revision=[DqixCitationCheck]::CheckPin($index,$oldPin)
    Check ($revision.Status -ceq 'RevisionMismatch') 'a pin against another commit reports RevisionMismatch'
    Check ($revision.Reason -match [regex]::Escape($index.Commit)) 'the RevisionMismatch reason names the reviewed commit'
    $eurPin=New-ReviewedPin 'arm9' '0x0206ef48' $matchPin.symbol;$eurPin.region='EUR'
    $region=[DqixCitationCheck]::CheckPin($index,$eurPin)
    Check ($region.Status -ceq 'RegionUnsupported') 'a non-USA pin reports RegionUnsupported'
    Check ($region.Reason -match 'USA') 'the RegionUnsupported reason names the reviewed region'
    $moduleMiss=[DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'ov001' '0x0206ef48' $matchPin.symbol))
    Check ($moduleMiss.Status -ceq 'ModuleNotIndexed') 'a module outside the reviewed set reports ModuleNotIndexed'
    Check (($moduleMiss.Reason -match 'arm9') -and ($moduleMiss.Reason -match 'ov025')) 'the ModuleNotIndexed reason lists the indexed modules'
    $overlay25=[DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'overlay_25' '0x021e771c' 'func_ov025_021e771c'))
    Check ($overlay25.Status -ceq 'ModuleNotIndexed') 'overlay_25 is not the reviewed identifier ov025 (exact-only identity)'
    Check (([DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'ov025' '0x021e771c' 'func_ov025_021e771c'))).Status -ceq 'Match') 'the exact reviewed module ov025 still matches'
    $outside=[DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'arm9' '0x00000000' $null))
    Check ($outside.Status -ceq 'OutsideIndex') 'an indexed module with an unindexed address reports OutsideIndex'
    Check (($outside.Reason -match '0x00000000') -and ($outside.Reason -match 'outside the reviewed manifest coverage')) 'the OutsideIndex reason names the address and the reviewed manifest coverage'
    $ambiguousPath=Join-Path $tmp 'index-ambiguous.json'
    Write-IndexJson $ambiguousPath @{Symbols=@(
        @{Name='func_a';Symbol='func_a';Address='0x0206ef48';Module='arm9';Status='resolved';Resolution='resolved';SourcePath='src/a.cpp'},
        @{Name='func_b';Symbol='func_b';Address='0x0206ef48';Module='arm9';Status='resolved';Resolution='resolved';SourcePath='src/b.cpp'})}
    $ambiguous=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($ambiguousPath)),$matchPin)
    Check ($ambiguous.Status -ceq 'Ambiguous') 'two index entries at one module and address report Ambiguous'
    Check (($ambiguous.Reason -match 'func_a') -and ($ambiguous.Reason -match 'func_b')) 'the Ambiguous reason lists the candidate symbols'
    $unresolvedPath=Join-Path $tmp 'index-unresolved.json'
    Write-IndexJson $unresolvedPath @{Symbols=@(@{Name='func_x';Symbol='func_x';Address='0x0206ef94';Module='arm9';Status='unresolved';Resolution='unresolved';Reason='delinks containment missing'})}
    $unresolved=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($unresolvedPath)),(New-ReviewedPin 'arm9' '0x0206ef94' 'func_x'))
    Check ($unresolved.Status -ceq 'UnresolvedEntry') 'an unresolved index entry reports UnresolvedEntry'
    Check ($unresolved.Reason -match 'delinks containment missing') 'the UnresolvedEntry reason keeps the recorded reason'
    $unresolvedReasonPath=Join-Path $tmp 'index-unresolved-reason.json'
    Write-IndexJson $unresolvedReasonPath @{Symbols=@(@{Name='func_y';Symbol='func_y';Address='0x0206f230';Module='arm9';Status='unresolved';Resolution='unresolved';UnresolvedReason='no exact symbol name'})}
    $unresolvedReason=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($unresolvedReasonPath)),(New-ReviewedPin 'arm9' '0x0206f230' 'func_y'))
    Check ($unresolvedReason.Status -ceq 'UnresolvedEntry' -and $unresolvedReason.Reason -match 'no exact symbol name') 'UnresolvedReason is surfaced when Reason is absent'
    $norangesPath=Join-Path $tmp 'index-noranges.json'
    Write-IndexJson $norangesPath @{Symbols=@(@{Name='func_0206ef94';Symbol='func_0206ef94';Address='0x0206ef94';Module='arm9';Status='resolved';Resolution='resolved';SourcePath='src/Combat/Main/func_0206ef94.cpp'})}
    $noranges=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($norangesPath)),(New-ReviewedPin 'arm9' '0x0206ef94' 'func_0206ef94'))
    Check ($noranges.Status -ceq 'Match' -and $null -eq $noranges.ImmutableUrl) 'a Match without a resolved range leaves the immutable URL empty'
    $unresolvedRangePath=Join-Path $tmp 'index-unresolved-range.json'
    Write-IndexJson $unresolvedRangePath @{Symbols=@(@{Name='func_0206ef94';Symbol='func_0206ef94';Address='0x0206ef94';Module='arm9';Status='resolved';Resolution='resolved'});SourceRanges=@(@{Path='src/Combat/Main/func_0206ef94.cpp';Module='arm9';Symbol='func_0206ef94';Status='unresolved';ImmutableUrl='https://example.invalid/x'})}
    $unresolvedRange=[DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($unresolvedRangePath)),(New-ReviewedPin 'arm9' '0x0206ef94' 'func_0206ef94'))
    Check ($unresolvedRange.Status -ceq 'Match' -and $null -eq $unresolvedRange.ImmutableUrl) 'an unresolved source range never contributes an immutable URL'
    $paddedPath=Join-Path $tmp 'index-padded.json'
    Write-IndexJson $paddedPath @{Symbols=@(@{Name='func_0206ef48';Symbol='func_0206ef48';Address=' 0x0206ef48 ';Module='arm9';Status='resolved';Resolution='resolved'})}
    Check (([DqixCitationCheck]::CheckPin(([DqixCitationCheck+CitationIndex]::Load($paddedPath)),(New-ReviewedPin 'arm9' '0x0206ef48' 'func_0206ef48'))).Status -ceq 'Match') 'address padding in an index entry is trimmed before the exact comparison'
    $invalid=[DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'arm9' '0x0206EF4' $null))
    Check ($invalid.Status -ceq 'InvalidPin') 'a malformed pin reports InvalidPin'
    Check (!([String]::IsNullOrWhiteSpace($invalid.Reason))) 'the InvalidPin reason carries the validation message'
    $nullPin=[DqixResearchStore+CodeReference]$null
    Check (([DqixCitationCheck]::CheckPin($index,$nullPin)).Status -ceq 'InvalidPin') 'a null pin reports InvalidPin instead of throwing'
    Reject {[DqixCitationCheck]::CheckPin($null,$matchPin)} 'index' 'CheckPin refuses a null index'
    Reject {[DqixCitationCheck]::CheckStore($index,$null)} 'store' 'CheckStore refuses a null store'

    # C. CheckStore ordering, identity and summary.
    $moduleMissPin=New-ReviewedPin 'overlay_14' '0x02100000' $null
    $symbolMissPin=New-ReviewedPin 'arm9' '0x0206ef48' 'not_the_reviewed_symbol'
    $fixtureStore=New-CitationFixtureStore $matchPin $moduleMissPin $symbolMissPin
    $fixtureStoreBefore=[DqixResearchStore]::ExportJson($fixtureStore)
    $results=[DqixCitationCheck]::CheckStore($index,$fixtureStore)
    Check (@($results).Count -eq 4) 'CheckStore checks every proposal, claim and relationship'
    Check ((@($results|ForEach-Object {$_.RecordId}) -join ',') -ceq 'proposal:alpha,proposal:zeta,claim:synthetic,relationship:synthetic') 'CheckStore orders proposals by id ordinal ascending, then claims, then relationships'
    Check ((@($results|ForEach-Object {$_.RecordType}) -join ',') -ceq 'proposal,proposal,claim,relationship') 'CheckStore labels every record type'
    Check ((@($results|ForEach-Object {$_.Author}) -join '|') -ceq 'Synthetic proposal author a|Synthetic proposal author z|Synthetic claim author|') 'CheckStore carries proposal/claim authors and an empty relationship author'
    Check ((@($results|ForEach-Object {$_.Status}) -join ',') -ceq 'ModuleNotIndexed,Match,Match,SymbolMismatch') 'CheckStore reports the expected per-record status'
    $summary=[DqixCitationCheck]::Summarize($results)
    Check ($summary -ceq '4 citations: 2 match, 1 symbol-mismatch, 1 module-not-indexed') 'the summary counts lowercase status labels in the documented order'
    Check (($summary -notmatch '(?i)verified') -and ($summary -notmatch '(?i)proof')) 'the summary never claims verification or proof'
    Check (([DqixCitationCheck]::Summarize($results)) -ceq $summary) 'the summary is deterministic'
    $orderInput=New-Object 'System.Collections.Generic.List[DqixCitationCheck+CitationResult]'
    $orderInput.Add($foreign);$orderInput.Add($revision);$orderInput.Add([DqixCitationCheck]::CheckPin($index,(New-ReviewedPin 'arm9' '0x0206EF4' $null)));$orderInput.Add($match)
    Check (([DqixCitationCheck]::Summarize($orderInput)) -ceq '4 citations: 1 match, 1 repository-mismatch, 1 revision-mismatch, 1 invalid-pin') 'the summary orders repository-mismatch immediately before revision-mismatch'
    $foreignStore=[DqixResearchStore]::Create()
    $foreignStore.proposals.Add([DqixResearchStore+FieldProposal]@{id='proposal:foreign';author='Foreign proposal author';codeReference=$foreignPin})
    $foreignResults=[DqixCitationCheck]::CheckStore($index,$foreignStore)
    Check (@($foreignResults).Count -eq 1 -and $foreignResults[0].Status -ceq 'RepositoryMismatch') 'CheckStore propagates RepositoryMismatch'
    Check ($foreignResults[0].RecordType -ceq 'proposal' -and $foreignResults[0].RecordId -ceq 'proposal:foreign' -and $foreignResults[0].Author -ceq 'Foreign proposal author') 'CheckStore keeps record identity on RepositoryMismatch'
    $emptySummary=[DqixCitationCheck]::Summarize((New-Object 'System.Collections.Generic.List[DqixCitationCheck+CitationResult]'))
    Check ($emptySummary -ceq '0 citations: none') 'an empty result set summarises to zero citations'
    Check (([DqixResearchStore]::ExportJson($fixtureStore)) -ceq $fixtureStoreBefore) 'CheckStore mutates nothing in the checked store'
    $cliDir=Join-Path $tmp 'cli'
    [void][IO.Directory]::CreateDirectory($cliDir)
    $fixtureExportPath=Join-Path $cliDir 'fixture-export.json'
    [IO.File]::WriteAllText($fixtureExportPath,$fixtureStoreBefore,(New-Object Text.UTF8Encoding($false)))

    # D. Read-only proof on a real leased project.
    $session=[DqixResearchSession]::Create((Join-Path $tmp 'portable'),'Citation check fixture')
    Check (!$session.Dirty) 'the synthetic project starts clean'
    $session.SelectAsset('asset:synthetic','Synthetic citation texture')
    [void]$session.Propose('synthetic_citation_candidate','Synthetic rationale; hypothesis only.','Synthetic author',$matchPin)
    $session.Save()
    $researchPath=$session.ResearchPath
    $researchBefore=[DqixDurableJson]::Hash($researchPath)
    $storeResults=[DqixCitationCheck]::CheckStore($index,$session.Store)
    Check (@($storeResults).Count -eq 2 -and @($storeResults|Where-Object {$_.Status -ceq 'Match'}).Count -eq 2) 'the leased session store matches through CheckStore'
    Check (!$session.Dirty) 'CheckStore leaves session.Dirty false'
    Check (([DqixDurableJson]::Hash($researchPath)) -ceq $researchBefore) 'CheckStore leaves research.json byte-identical'
    $fixtureStoreAfter=[DqixResearchStore]::FromJson([DqixDurableJson]::ReadText($fixtureExportPath))
    Check (@($fixtureStoreAfter.proposals).Count -eq 2 -and @($fixtureStoreAfter.claims).Count -eq 1) 'the exported fixture package round-trips for the CLI checks'

    # E. CLI wrapper: human output, JSON output and fail-closed input errors.
    $cliOut=Invoke-CitationCli @('-IndexPath',$indexPath,'-ResearchPath',$fixtureExportPath)
    Check ($script:cliExit -eq 0) 'the CLI exits 0 while mismatching pins exist'
    Check (($cliOut -match 'module-not-indexed') -and ($cliOut -match 'symbol-mismatch')) 'the human output reports the mismatch statuses'
    Check ($cliOut -match 'Summary: 4 citations: 2 match, 1 symbol-mismatch, 1 module-not-indexed') 'the human output prints the deterministic summary line'
    Check ($cliOut -match [regex]::Escape($index.Commit)) 'the human output names the reviewed index commit'
    $projectOut=Invoke-CitationCli @('-IndexPath',$indexPath,'-ResearchPath',$researchPath)
    Check ($script:cliExit -eq 0 -and $projectOut -match 'proposal proposal:[0-9a-f]+ \(Synthetic author\): Match - ') 'the CLI checks a project research.json as well as an export package'
    $jsonOut=Invoke-CitationCli @('-IndexPath',$indexPath,'-ResearchPath',$fixtureExportPath,'-Json')
    Check ($script:cliExit -eq 0) 'the JSON mode also exits 0 with mismatches'
    $parsed=$jsonOut|ConvertFrom-Json
    Check ((@($parsed.PSObject.Properties.Name) -join ',') -ceq 'Index,Summary,Results') 'the JSON output carries Index, Summary and Results in a fixed order'
    Check ($parsed.Index.repository -ceq 'https://github.com/ZevyaDev/dqix-decomp' -and $parsed.Index.commit -ceq $index.Commit -and $parsed.Index.region -ceq 'USA' -and $parsed.Index.formatVersion -eq 2) 'the JSON index block carries repository, commit, region and version'
    Check ($parsed.Summary -ceq $summary) 'the JSON summary matches the in-process summary'
    Check ((@($parsed.Results|ForEach-Object {$_.status}) -join ',') -ceq 'ModuleNotIndexed,Match,Match,SymbolMismatch') 'the JSON results keep the deterministic record order and statuses'
    Check ((@($parsed.Results|Where-Object {$_.status -ceq 'Match'})[0].immutableUrl) -match '^https://github\.com/ZevyaDev/dqix-decomp/blob/e40c44b') 'a JSON Match carries the reviewed immutable URL'
    $cliSnapshotBefore=SnapshotTree $cliDir
    $missingResearch=Invoke-CitationCli @('-IndexPath',$indexPath,'-ResearchPath',(Join-Path $tmp 'missing-research.json'))
    Check ($script:cliExit -ne 0 -and $missingResearch -match 'Research file not found') 'a missing research path exits non-zero with a clear message'
    $missingIndex=Invoke-CitationCli @('-IndexPath',(Join-Path $tmp 'missing-index.json'),'-ResearchPath',$fixtureExportPath)
    Check ($script:cliExit -ne 0 -and $missingIndex -match 'Reference index not found') 'a missing index path exits non-zero with a clear message'
    Check ((SnapshotTree $cliDir) -ceq $cliSnapshotBefore) 'every CLI refusal wrote nothing'

    # F. Panel: actual controls, read-only click and honest unavailable states.
    $window=[DqixResearchWindow]::new()
    $window.Show();[Windows.Forms.Application]::DoEvents()
    $panel=$window.Panel
    Check ($panel.ReferenceIndexPath -ceq $window.ReferenceIndexPath) 'the research window passes the reference index path through'
    $window.ReferenceIndexPath=$indexPath
    Check ($panel.ReferenceIndexPath -ceq $indexPath) 'setting the window property sets the panel path'
    $button=ResearchControl $panel 'CheckCitations'
    $rows=ResearchControl $panel 'CitationResults'
    $summaryControl=ResearchControl $panel 'CitationSummary'
    Check ($button.Text -ceq 'Check citations') 'the citation button uses the documented label'
    Check ($button.AccessibleName -ceq 'Check citations') 'the citation button has an accessible name'
    Check ($rows.AccessibleName -ceq 'Citation check results') 'the citation results list has an accessible name'
    Check ($summaryControl.AccessibleName -ceq 'Citation check summary') 'the citation summary label has an accessible name'
    Check (!$button.Enabled) 'the citation button is disabled without an open session'
    $button.Enabled=$true
    $button.PerformClick();[Windows.Forms.Application]::DoEvents()
    Check ($summaryControl.Text -ceq 'Citation check unavailable: no research project is open.') 'a no-session click reports the unavailable message without throwing'
    Check ($window.Visible) 'a no-session click keeps the host alive'
    Check (!$button.Enabled) 'the session-less state disables the citation button again'
    $panel.DefaultPortableRoot=$tmp
    ClickResearch $panel 'NewProject'
    $panelSession=$panel.Session
    Check ($null -ne $panelSession -and $button.Enabled) 'opening a project enables the citation button'
    $panelSession.SelectAsset('asset:synthetic','Synthetic panel texture')
    [void]$panelSession.Propose('synthetic_panel_candidate','Synthetic panel rationale; hypothesis only.','Synthetic panel author',$matchPin)
    $panelSession.Save()
    $panel.ReferenceIndexPath=$indexPath
    $panelResearchBefore=[DqixDurableJson]::Hash($panelSession.ResearchPath)
    $panelProjectBefore=SnapshotTree $panelSession.ProjectDirectory
    ClickResearch $panel 'CheckCitations'
    Check ($rows.Items.Count -eq 2) 'the panel lists one row per stored citation'
    Check (@($rows.Items|Where-Object {"$_" -match '^proposal proposal:[0-9a-f]+: Match - '}).Count -eq 1) 'a Match row carries the record identity and the status'
    Check (@($rows.Items|Where-Object {"$_" -match '\(src/Combat/Main/RelocateThreeFields\.cpp\)$'}).Count -eq 2) 'Match rows name the reviewed source path'
    Check ($summaryControl.Text -match '^2 citations: 2 match ') 'the panel summary counts the results'
    Check ($summaryControl.Text.Contains($index.Commit)) 'the panel summary names the reviewed index commit'
    Check ($summaryControl.Text.Contains('No research was modified.')) 'the panel summary states that no research was modified'
    Check (!$panelSession.Dirty) 'the citation check leaves session.Dirty false'
    Check (([DqixDurableJson]::Hash($panelSession.ResearchPath)) -ceq $panelResearchBefore) 'the citation check leaves the panel research.json byte-identical'
    Check ((SnapshotTree $panelSession.ProjectDirectory) -ceq $panelProjectBefore) 'the citation check creates no file in the project'
    $panel.ReferenceIndexPath=Join-Path $tmp 'missing-index.json'
    ClickResearch $panel 'CheckCitations'
    Check ($summaryControl.Text -match 'unavailable' -and $summaryControl.Text.Contains((Join-Path $tmp 'missing-index.json'))) 'a missing index path is reported as unavailable with the path named'
    Check ($rows.Items.Count -eq 0) 'a failed check clears the previous rows'
    Check ($window.Visible) 'a failed load never closes or crashes the panel'
    Check (!$panelSession.Dirty) 'the failed load also changes no research'

    Check (([DqixDurableJson]::Hash($indexPath)) -ceq $indexHashBefore) 'the reviewed reference index is byte-identical after every check'
    Write-Output "PASS: $script:checks citation check checks. Synthetic evidence: $tmp"
}finally{
    if($null -ne $window){$window.Dispose()}
    if($null -ne $session){$session.Dispose()}
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
