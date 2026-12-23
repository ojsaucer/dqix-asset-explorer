<# Synthetic second-person review packet builder + reviewer round-trip mechanics.
No ROM preparation/extraction; no real research workflow. A human second-person
review is NOT executed here and is never claimed. #>
[CmdletBinding()]param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh PowerShell STA process.'}
$repo=Split-Path -Parent $PSScriptRoot
$dependencyFiles=@('DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixExportRules.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs') | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path $repo $_) -PathType Leaf) { Join-Path $repo $_ } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path ($repo) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $repo ('src\DqixDesktop\' + $_) } ) }) }
. "$PSScriptRoot\DqixHostCompile.ps1"
Add-DqixHostCoreTypes -Root $repo -Paths $dependencyFiles
. "$repo\tests\workbench\ResearchFixture.ps1"
. "$PSScriptRoot\New-DqixSecondPersonReviewPacket.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\spr-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0
function Check([bool]$Ok,[string]$Name){if(!$Ok){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
function Reject([scriptblock]$Action,[string]$Pattern,[string]$Name){
    $message=''
    try{& $Action | Out-Null}catch{$message=$_.Exception.Message}
    Check ($message.Length -gt 0 -and $message -match $Pattern) $Name
}
function TestTreeDigest([string]$Root){
    $root=[DqixDurableJson]::SafePath($Root).TrimEnd('\')
    $lines=New-Object 'System.Collections.Generic.List[string]'
    $pending=New-Object 'System.Collections.Generic.Stack[string]'
    $pending.Push($root)
    while($pending.Count -gt 0){
        $current=$pending.Pop()
        $relative=$current.Substring($root.Length).TrimStart('\')
        if($relative.Length -gt 0){$lines.Add('dir '+$relative)}
        foreach($file in [IO.Directory]::GetFiles($current)){
            $full=[DqixDurableJson]::SafePath($file)
            $lines.Add('file '+$full.Substring($root.Length+1)+' '+(Get-Item -LiteralPath $full).Length+' '+[DqixDurableJson]::Hash($full))
        }
        foreach($child in [IO.Directory]::GetDirectories($current)){$pending.Push([DqixDurableJson]::SafePath($child))}
    }
    $lines.Sort([StringComparer]::Ordinal)
    return [DqixDurableJson]::HashText([String]::Join("`n",$lines))
}
function FileSha([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()}
$session=$null;$sessionA=$null;$sessionB=$null
try{
    # Owner project with a real lease: production session APIs only.
    $root=Join-Path $tmp 'portable'
    $session=[DqixResearchSession]::Create($root,'Second-person packet owner fixture')
    $projectA=$session.ProjectDirectory
    Check (Test-Path -LiteralPath (Join-Path $projectA 'project.lock')) 'owner project is created under a real live lease'
    $session.SelectAsset('asset:synthetic-owner','Synthetic owner texture')
    $pin=New-ResearchFixturePin
    $proposalId=$session.Propose('synthetic_second_person_candidate','Synthetic owner rationale; hypothesis for packet mechanics only.','Owner author',$pin)
    $ownerReviewId=$session.Review($proposalId,'Owner local reviewer','Synthetic owner local review, not proof.')
    $now='2026-10-19T00:00:00.0000000+00:00'
    $claim=[DqixResearchStore+Claim]@{id='claim:synthetic-owner';entityId='asset:synthetic-owner';author='Owner author';rationale='Synthetic claim record for packet mechanics only.';createdAt=$now;updatedAt=$now;sourcePin=$pin}
    [DqixResearchStore]::PersistClaim($session.Store,$claim) | Out-Null
    Check ($session.Store.claims.Count -eq 1 -and $session.Store.claims[0].id -eq 'claim:synthetic-owner') 'fixture claim is persisted through the production store API'
    $romDirectory=Join-Path $projectA 'rom';[void][IO.Directory]::CreateDirectory($romDirectory)
    $romBytes=New-Object byte[] 2048
    for($i=0;$i -lt 2048;$i++){$romBytes[$i]=[byte](($i*13+29)%251)}
    $sourceRelative='rom\synthetic-source.nds'
    [IO.File]::WriteAllBytes((Join-Path $projectA $sourceRelative),$romBytes)
    $sourceHash=[DqixDurableJson]::Hash((Join-Path $projectA $sourceRelative))
    [DqixPortableProject]::SetProjectRomSource($session.Lease,'owned-copy',$sourceRelative,$sourceHash,2048)
    $projectJson=[DqixDurableJson]::Parse([IO.File]::ReadAllText((Join-Path $projectA 'project.json')))
    Check ($projectJson['romSource']['fullHash'] -ceq $sourceHash -and $projectJson['romSource']['kind'] -ceq 'owned-copy') 'owner project records a synthetic romSource with a distinctive full hash'
    $externalDirectory=Join-Path $tmp 'private external source'
    [void][IO.Directory]::CreateDirectory($externalDirectory)
    $externalRom=Join-Path $externalDirectory 'distinctive-external-source.nds'
    [IO.File]::WriteAllBytes($externalRom,$romBytes)
    $reconnect=[DqixPortableProject]::ReconnectProjectRomSource($session.Lease,$externalRom)
    Check ($reconnect.Accepted -and !$reconnect.InsideProject) 'external source path is accepted for the session only and persists nothing'
    $session.Save()
    $session.Dispose();$session=$null
    Check (!(Test-Path -LiteralPath (Join-Path $projectA 'project.lock'))) 'closing the owner project releases the lease'

    # Build twice with the same inputs and PacketId; the second build uses the
    # script entry point, the first the dot-sourceable function.
    $packetDir=Join-Path $tmp 'packet-one'
    $readiness=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory $packetDir
    Check ($readiness.Ready) ('readiness reports ready for the closed saved owner project: '+$readiness.Reason)
    $projectDigestBefore=TestTreeDigest $projectA
    $inputPaths=@((Join-Path $repo 'data\dqix-monster-naming-pilot-sources.json'),(Join-Path $repo 'data\reference-index\reference-index.json'),(Join-Path $repo 'docs\workbench\second-person-review-packet.md'))
    $inputHashesBefore=@($inputPaths | ForEach-Object {FileSha $_})
    $result=New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $packetDir
    Check ($result.PacketId -ceq ('review-'+$result.ProjectId)) 'packet id defaults to review-<projectId>'
    $expectedNames=@('packet-manifest.json','research-export.json','research-export.md','pilot-manifest.json','reference-index.json','review-guide.md')
    $actualNames=@(Get-ChildItem -LiteralPath $packetDir -Force | ForEach-Object Name)
    Check ($actualNames.Count -eq 6 -and @($expectedNames | Where-Object {$_ -notin $actualNames}).Count -eq 0) 'packet contains exactly the documented six files'
    $packetManifest=[IO.File]::ReadAllText((Join-Path $packetDir 'packet-manifest.json')) | ConvertFrom-Json
    Check ($packetManifest.PacketSchemaVersion -eq 1) 'packet manifest declares PacketSchemaVersion 1'
    Check ($packetManifest.PacketId -ceq $result.PacketId -and $packetManifest.ProjectId -ceq $result.ProjectId -and $packetManifest.ProjectName -ceq 'Second-person packet owner fixture') 'packet manifest carries packet and project identity'
    Check ($packetManifest.ResearchSchemaVersion -eq 2) 'packet manifest records the research schema version'
    Check ($null -eq $packetManifest.GeneratedAtUtc) 'packet manifest writes no wall-clock value (GeneratedAtUtc null)'
    Check (@($packetManifest.Files).Count -eq 5 -and @(@($packetManifest.Files) | ForEach-Object Name | Where-Object {$_ -notin $expectedNames}).Count -eq 0) 'packet manifest lists the five content files'
    $checksumsOk=$true
    foreach($entry in $packetManifest.Files){
        $full=Join-Path $packetDir $entry.Name
        if((FileSha $full) -cne $entry.SHA256 -or (Get-Item -LiteralPath $full).Length -ne $entry.Bytes){$checksumsOk=$false}
    }
    Check $checksumsOk 'packet manifest sizes and SHA256 match every listed file'
    $exportJson=[IO.File]::ReadAllText((Join-Path $packetDir 'research-export.json'))
    Check ([DqixResearchStore]::TestPackage($exportJson,$null)) 'exported research package passes TestPackage'
    $exportStore=[DqixResearchStore]::FromJson($exportJson)
    Check ($exportStore.proposals.Count -eq 1 -and $exportStore.proposals[0].id -ceq $proposalId -and $exportStore.claims.Count -eq 1 -and $exportStore.reviews.Count -eq 1 -and $exportStore.entities.Count -eq 2 -and $exportStore.relationships.Count -eq 1) 'export keeps every record and identity'
    Check ($exportStore.proposals[0].codeReference.repository -ceq $pin.repository -and $exportStore.proposals[0].codeReference.commit -ceq $pin.commit -and $exportStore.proposals[0].codeReference.region -ceq $pin.region -and $exportStore.proposals[0].codeReference.module -ceq $pin.module -and $exportStore.proposals[0].codeReference.address -ceq $pin.address) 'export keeps the proposal citation pin'
    Check ($exportStore.claims[0].sourcePin.commit -ceq $pin.commit -and $exportStore.reviews[0].id -ceq $ownerReviewId -and $exportStore.proposals[0].history[0].id -ceq $ownerReviewId) 'export keeps claim pin, review identity and linked history'
    $exportMarkdown=[IO.File]::ReadAllText((Join-Path $packetDir 'research-export.md'))
    Check ($exportMarkdown.Contains('synthetic_second_person_candidate') -and $exportMarkdown.Contains('No game bytes')) 'markdown export is readable and states the metadata-only rule'

    $packetDir2=Join-Path $tmp 'packet-two'
    $result2=& "$PSScriptRoot\New-DqixSecondPersonReviewPacket.ps1" -ProjectDirectory $projectA -OutputDirectory $packetDir2
    Check ($result2.PacketId -ceq $result.PacketId) 'script entry point builds with the same default packet id'
    foreach($name in @('research-export.json','research-export.md','pilot-manifest.json','reference-index.json','review-guide.md','packet-manifest.json')){
        Check ((FileSha (Join-Path $packetDir $name)) -ceq (FileSha (Join-Path $packetDir2 $name))) ('deterministic build: '+$name)
    }

    # Redaction: nothing sensitive may appear in any packet file.
    $redactedStrings=@($sourceHash,$sourceRelative,$externalRom,$projectA,$tmp)
    $clean=$true
    foreach($name in $actualNames){
        $text=[IO.File]::ReadAllText((Join-Path $packetDir $name))
        foreach($secret in $redactedStrings){if($text.IndexOf($secret,[StringComparison]::OrdinalIgnoreCase) -ge 0){$clean=$false;Write-Host ("LEAK in "+$name+": "+$secret)}}
    }
    Check $clean 'no romSource hash, source path, external path or absolute project path appears in any packet file'
    Check (@($packetManifest.Redactions).Count -eq 3) 'packet manifest lists the three redactions'
    Check ((@($packetManifest.Redactions) -join ' | ') -match 'romSource identity' -and (@($packetManifest.Redactions) -join ' | ') -match 'external source paths omitted' -and (@($packetManifest.Redactions) -join ' | ') -match 'history archives stay private') 'redactions explicitly name the omitted identities'

    # Builds must not modify the project tree or the checkout inputs.
    Check ((TestTreeDigest $projectA) -ceq $projectDigestBefore) 'owner project tree hash is unchanged by both builds'
    Check ((@($inputPaths | ForEach-Object {FileSha $_}) -join ',') -ceq ($inputHashesBefore -join ',')) 'pilot manifest, reference index and guide bytes are unchanged'

    # Reviewer round trip: fresh project B imports, reviews, exports; owner merges back.
    $sessionB=[DqixResearchSession]::Create($root,'Second-person reviewer fixture')
    $projectB=$sessionB.ProjectDirectory
    $draftB=$sessionB.PreviewImport($exportJson)
    Check ($draftB.Preview.valid -and $draftB.Conflicts.Count -eq 0) 'fresh reviewer project previews the packet with no conflicts'
    $appliedB=$sessionB.ApplyImport($draftB,$null)
    Check ($appliedB.valid) 'reviewer project imports the packet cleanly'
    Check ($sessionB.Store.proposals[0].id -ceq $proposalId -and $sessionB.Store.claims[0].id -ceq 'claim:synthetic-owner' -and $sessionB.Store.entities.Count -eq 2 -and $sessionB.Store.relationships.Count -eq 1) 'reviewer import keeps all record identities'
    Check ($sessionB.Store.proposals[0].proposedName -ceq 'synthetic_second_person_candidate' -and $sessionB.Store.proposals[0].author -ceq 'Owner author' -and $sessionB.Store.proposals[0].rationale -ceq 'Synthetic owner rationale; hypothesis for packet mechanics only.') 'reviewer import keeps names, authorship and rationale'
    Check ($sessionB.Store.proposals[0].codeReference.commit -ceq $pin.commit -and $sessionB.Store.claims[0].sourcePin.commit -ceq $pin.commit -and $sessionB.Store.proposals[0].history.Count -eq 1 -and $sessionB.Store.proposals[0].history[0].reviewer -ceq 'Owner local reviewer') 'reviewer import keeps citations, source pins and history'
    $independentReviewId=$sessionB.Review($proposalId,'Independent second person','Independent synthetic review; mechanics only, not proof.')
    $sessionB.Save()
    Check ($sessionB.Store.reviews.Count -eq 2 -and $sessionB.Store.proposals[0].history.Count -eq 2) 'independent review is added by the reviewer through production APIs'
    $bPackage=Join-Path $tmp 'roundtrip\b-package.json'
    [void][IO.Directory]::CreateDirectory((Split-Path $bPackage))
    [void]$sessionB.ExportReport($bPackage)
    Check ((Test-Path -LiteralPath $bPackage) -and (Test-Path -LiteralPath ([IO.Path]::ChangeExtension($bPackage,'.md')))) 'reviewer exports the return package'
    $sessionB.Dispose();$sessionB=$null

    $sessionA=[DqixResearchSession]::Open($projectA)
    $incoming=[IO.File]::ReadAllText($bPackage)
    $draftA=$sessionA.PreviewImport($incoming)
    Check ($draftA.Preview.valid) 'returned package previews valid in the owner project'
    $proposalConflicts=@($draftA.Conflicts | Where-Object {$_.recordId -ceq $proposalId})
    Check ($draftA.Conflicts.Count -eq 1 -and $proposalConflicts.Count -eq 1 -and $proposalConflicts[0].reason -match 'explicit choice required') 'the reviewer review event surfaces as one explicit proposal conflict'
    $choices=[Collections.Generic.Dictionary[string,bool]]::new()
    foreach($conflict in $draftA.Conflicts){$choices[[DqixResearchStore]::ConflictKey($conflict.recordType,$conflict.recordId)]=$true}
    $appliedA=$sessionA.ApplyImport($draftA,$choices)
    Check ($appliedA.valid) 'owner merges the returned package with explicit choices'
    Check ($sessionA.Store.proposals[0].id -ceq $proposalId -and $sessionA.Store.proposals[0].author -ceq 'Owner author') 'owner proposal identity and authorship are retained'
    $independent=@($sessionA.Store.reviews | Where-Object {$_.reviewer -ceq 'Independent second person'})
    $ownerReviews=@($sessionA.Store.reviews | Where-Object {$_.reviewer -ceq 'Owner local reviewer'})
    Check ($independent.Count -eq 1 -and $independent[0].id -ceq $independentReviewId) 'owner gains the independent review with its own identity'
    Check ($ownerReviews.Count -eq 1 -and $independent.Count -eq 1) 'both review authors are identifiable side by side'
    Check ($sessionA.Store.proposals[0].codeReference.commit -ceq $pin.commit -and $sessionA.Store.proposals[0].codeReference.repository -ceq $pin.repository -and $sessionA.Store.claims[0].sourcePin.commit -ceq $pin.commit) 'proposal and claim source pins survive the round trip'
    $historyIds=@($sessionA.Store.proposals[0].history | ForEach-Object id)
    Check ($historyIds -contains $ownerReviewId -and $historyIds -contains $independentReviewId) 'proposal history links both reviews'
    $sessionA.Save()
    $reopened=[DqixResearchStore]::FromJson([IO.File]::ReadAllText((Join-Path $projectA 'research\research.json')))
    Check ($reopened.reviews.Count -eq 2 -and @($reopened.reviews | Where-Object {$_.reviewer -ceq 'Independent second person'}).Count -eq 1) 'merged reviewer data is durable in the owner project'

    # Owner edits the proposal after the reviewer export: conflicts must be explicit.
    $sessionA.Store.proposals[0].offset=0
    $sessionA.Store.proposals[0].bitRange=[DqixResearchStore+BitRange]@{start=9;length=7}
    $sessionA.Save()
    $draftA2=$sessionA.PreviewImport($incoming)
    Check ($draftA2.Preview.valid -and @($draftA2.Conflicts | Where-Object {$_.recordId -ceq $proposalId}).Count -eq 1) 'changed owner bit range previews as a detected conflict'
    $beforeJson=[DqixResearchStore]::ExportJson($sessionA.Store)
    $archivePath=Join-Path $projectA 'research\history'
    $archiveBefore=@(Get-ChildItem -LiteralPath $archivePath -Filter '*.json').Count
    $refused=$sessionA.ApplyImport($draftA2,$null)
    Check (!$refused.valid -and @($refused.errors | Where-Object {$_ -match 'Unresolved import conflict'}).Count -ge 1) 'unresolved conflicting apply is refused with a clear error'
    $afterJson=[DqixResearchStore]::ExportJson($sessionA.Store)
    $archiveAfter=@(Get-ChildItem -LiteralPath $archivePath -Filter '*.json').Count
    if ($afterJson -cne $beforeJson -or $archiveAfter -ne $archiveBefore) {
        # Name the difference, so a one-off is a fact and not a mystery.
        $at=0; $limit=[Math]::Min($afterJson.Length,$beforeJson.Length)
        while ($at -lt $limit -and $afterJson[$at] -eq $beforeJson[$at]) { $at++ }
        Write-Host ("before: " + $beforeJson.Length + " chars; after: " + $afterJson.Length + " chars; first difference at char " + $at)
        Write-Host ("before around: " + $beforeJson.Substring([Math]::Max(0,$at-40), [Math]::Min(120,$beforeJson.Length-[Math]::Max(0,$at-40))))
        Write-Host ("after around:  " + $afterJson.Substring([Math]::Max(0,$at-40), [Math]::Min(120,$afterJson.Length-[Math]::Max(0,$at-40))))
        Write-Host ("archive files before: " + $archiveBefore + "; after: " + $archiveAfter)
    }
    Check (($afterJson -ceq $beforeJson) -and $archiveAfter -eq $archiveBefore) 'refused apply mutates nothing and archives nothing'
    $choices2=[Collections.Generic.Dictionary[string,bool]]::new()
    foreach($conflict in $draftA2.Conflicts){$choices2[[DqixResearchStore]::ConflictKey($conflict.recordType,$conflict.recordId)]=$true}
    $appliedA2=$sessionA.ApplyImport($draftA2,$choices2)
    Check ($appliedA2.valid) 'explicit conflict resolution applies the reviewer package'
    Check ($null -eq $sessionA.Store.proposals[0].bitRange -and @($sessionA.Store.reviews | Where-Object {$_.reviewer -ceq 'Independent second person'}).Count -eq 1 -and @($sessionA.Store.proposals[0].history | Where-Object {$_.id -ceq $independentReviewId}).Count -eq 1) 'resolved apply retains the incoming reviewer data'
    $sessionA.Save()

    # Refusals: each condition writes nothing.
    $sessionA.Dispose();$sessionA=$null
    $leased=[DqixResearchSession]::Open($projectA)
    $leasedOut=Join-Path $tmp 'refused-leased'
    $leasedReadiness=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory $leasedOut
    Check (!$leasedReadiness.Ready -and $leasedReadiness.Reason -match 'close the project first' -and $leasedReadiness.Reason -match 'stale-owner inspection is explicit') 'leased project readiness refuses with the explicit close-first reason'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $leasedOut} 'Close the project first' 'leased project build is refused'
    Check ((Test-Path -LiteralPath (Join-Path $projectA 'project.lock')) -and !(Test-Path -LiteralPath $leasedOut)) 'leased refusal keeps project.lock and writes nothing'
    $leased.Dispose()

    $freshId=[DqixPortableProject]::CreateProject($root,'Never-saved synthetic project')
    $freshProject=Join-Path $root ('projects\'+$freshId)
    $freshOut=Join-Path $tmp 'refused-unsaved'
    $freshReadiness=Get-DqixReviewPacketReadiness -ProjectDirectory $freshProject -OutputDirectory $freshOut
    Check (!$freshReadiness.Ready -and $freshReadiness.Reason -match 'research\\research.json is missing') 'never-saved project readiness refuses for the missing research file'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $freshProject -OutputDirectory $freshOut} 'has not been saved yet' 'never-saved project build is refused'
    Check (!(Test-Path -LiteralPath $freshOut) -and !(Test-Path -LiteralPath (Join-Path $freshProject 'research\research.json'))) 'never-saved refusal writes nothing and creates no research'

    $nonEmpty=Join-Path $tmp 'refused-nonempty';[void][IO.Directory]::CreateDirectory($nonEmpty)
    $sentinel=Join-Path $nonEmpty 'keep.txt';[IO.File]::WriteAllText($sentinel,'keep')
    $nonEmptyReadiness=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory $nonEmpty
    Check (!$nonEmptyReadiness.Ready -and $nonEmptyReadiness.Reason -match 'not empty') 'non-empty output readiness refuses'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $nonEmpty} 'not empty' 'non-empty output build is refused'
    Check ([IO.File]::ReadAllText($sentinel) -ceq 'keep' -and @(Get-ChildItem -LiteralPath $nonEmpty -Force).Count -eq 1) 'non-empty refusal leaves the directory byte-for-byte untouched'

    $insideResearch=Join-Path $projectA 'research\review-packet'
    $insideReadiness=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory $insideResearch
    Check (!$insideReadiness.Ready -and $insideReadiness.Reason -match 'inside the project research directory') 'output inside research readiness refuses'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $insideResearch} 'inside the project research directory' 'output inside research build is refused'
    Check (!(Test-Path -LiteralPath $insideResearch)) 'output-inside-research refusal creates nothing'

    $missingOut=Join-Path $tmp 'refused-missing-input'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $missingOut -ReferenceIndexPath (Join-Path $tmp 'missing-index.json')} 'Input file missing' 'missing input file build is refused'
    Check (!(Test-Path -LiteralPath $missingOut)) 'missing-input refusal writes nothing'

    $badIdOut=Join-Path $tmp 'refused-bad-id'
    Reject {New-DqixSecondPersonReviewPacket -ProjectDirectory $projectA -OutputDirectory $badIdOut -PacketId '..\escape'} 'file-name-safe identifier' 'path-traversal packet id is refused'
    Check (!(Test-Path -LiteralPath $badIdOut)) 'invalid packet id refusal writes nothing'

    $guideCopy=Join-Path $tmp 'guide-copy.md'
    [IO.File]::Copy($inputPaths[2],$guideCopy)
    $customReady=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory (Join-Path $tmp 'custom-ready') -ReferenceIndexPath $inputPaths[1] -ReviewGuidePath $guideCopy
    Check ($customReady.Ready) 'readiness accepts explicit input paths'
    $customMissing=Get-DqixReviewPacketReadiness -ProjectDirectory $projectA -OutputDirectory (Join-Path $tmp 'custom-missing') -ReferenceIndexPath $inputPaths[1] -ReviewGuidePath (Join-Path $tmp 'missing-guide.md')
    Check (!$customMissing.Ready -and $customMissing.Reason -match 'review guide' -and $customMissing.Reason -match 'missing-guide.md') 'readiness names the explicit missing input path'

    Check ((@($inputPaths | ForEach-Object {FileSha $_}) -join ',') -ceq ($inputHashesBefore -join ',')) 'pilot manifest, reference index and guide remain unchanged after every refusal'
    Write-Output "PASS: $script:checks second-person review packet checks. Synthetic evidence: $tmp"
}finally{
    foreach($openSession in @($session,$sessionA,$sessionB)){if($null -ne $openSession){$openSession.Dispose()}}
}
