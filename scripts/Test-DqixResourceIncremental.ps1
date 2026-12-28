[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
. (Join-Path $PSScriptRoot 'DqixPreparationCache.ps1')

$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function Reject([scriptblock]$Action, [string]$Pattern) {
    $message = ''
    try { & $Action | Out-Null } catch { $message = $_.Exception.ToString() }
    Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."
}
function HashText([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Assert-Set([string[]]$Actual, [string[]]$Expected, [string]$Message) {
    $a = @($Actual | Sort-Object)
    $e = @($Expected | Sort-Object)
    Assert (($a -join '|') -ceq ($e -join '|')) ("$Message (actual: " + ($a -join ', ') + "; expected: " + ($e -join ', ') + ")")
}
function Get-ManifestRecords([string]$Path) {
    $manifest = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    $map = @{}
    foreach ($record in @($manifest.Records)) { $map[[string]$record.Identity] = $record }
    return $map
}
function Get-Index([string]$Path) {
    return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json)
}

$run = Join-Path $env:TEMP ('dqix-resource-incremental-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    $storeRoot = Join-Path $run 'store'
    $store = New-DqixResourceStore -Root $storeRoot
    $manifestPath = Join-Path $storeRoot 'resource-manifest.json'
    $indexPath = Join-Path $storeRoot 'resource-index.json'

    $decoders = @{ archive = 'd-archive-1'; texture = 'd-texture-1'; model = 'd-model-1'; preview = 'd-preview-1'; font = 'd-font-1'; symbol = 'd-symbol-1' }
    $processors = @{ archive = 'p-archive-1'; texture = 'p-texture-1'; model = 'p-model-1'; preview = 'p-preview-1'; font = 'p-font-1'; symbol = 'p-symbol-1' }

    $state = @{
        archiveFoo = 'archive-foo-v1'; texFoo0 = 'tex-foo0-v1'; texFoo1 = 'tex-foo1-v1'; texBar0 = 'tex-foo0-v1'
        modelA = 'model-a-v1'; previewA = 'preview-a-v1'; modelB = 'model-b-v1'; previewB = 'preview-b-v1'
        sheetFoo0 = 'sheet-foo0-v1'; nestedTex = 'nested-tex-v1'; badTex = 'bad-tex-v1'
    }

    $modelAId = [DqixIncrementalResourceIdentity]::Build('model', 'data/models/a.nsbm', '')
    $modelBId = [DqixIncrementalResourceIdentity]::Build('model', 'data/models/b.nsbm', '')
    $texFoo0Id = [DqixIncrementalResourceIdentity]::Build('texture', 'data/foo.narc', 'member[0000]')
    $texFoo1Id = [DqixIncrementalResourceIdentity]::Build('texture', 'data/foo.narc', 'member[0001]')
    $texBar0Id = [DqixIncrementalResourceIdentity]::Build('texture', 'data/bar.narc', 'member[0000]')
    $archiveFooId = [DqixIncrementalResourceIdentity]::Build('archive', 'data/foo.narc', '')
    $previewAId = [DqixIncrementalResourceIdentity]::Build('preview', 'data/models/a.nsbm', 'preview')
    $previewBId = [DqixIncrementalResourceIdentity]::Build('preview', 'data/models/b.nsbm', 'preview')
    $sheetFoo0Id = [DqixIncrementalResourceIdentity]::Build('preview', 'data/foo.narc', 'member[0000]/sheet')
    $nestedTexId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/foo.narc', 'member[0000]/member[0001]')
    $badTexId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/bad.bin', '')
    $extraArchiveId = [DqixIncrementalResourceIdentity]::Build('archive', 'data/extra.narc', '')
    $extraMemberId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/extra.narc', 'member[0000]')

    function Get-Descriptors([hashtable]$State) {
        $omit = @()
        if ($State.ContainsKey('omit')) { $omit = @($State['omit']) }
        $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
        if ($omit -notcontains 'archiveFoo') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath 'data/foo.narc' -ContentSHA256 (HashText $State['archiveFoo']) -Bytes $State['archiveFoo'].Length)) }
        if ($omit -notcontains 'texFoo0') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/foo.narc' -ContainerChain 'member[0000]' -ContentSHA256 (HashText $State['texFoo0']) -Bytes $State['texFoo0'].Length)) }
        if ($omit -notcontains 'texFoo1') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/foo.narc' -ContainerChain 'member[0001]' -ContentSHA256 (HashText $State['texFoo1']) -Bytes $State['texFoo1'].Length)) }
        if ($omit -notcontains 'texBar0') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/bar.narc' -ContainerChain 'member[0000]' -ContentSHA256 (HashText $State['texBar0']) -Bytes $State['texBar0'].Length)) }
        if ($omit -notcontains 'modelA') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath 'data/models/a.nsbm' -ContentSHA256 (HashText $State['modelA']) -Bytes $State['modelA'].Length)) }
        if ($omit -notcontains 'previewA') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/models/a.nsbm' -ContainerChain 'preview' -ContentSHA256 (HashText $State['previewA']) -Bytes $State['previewA'].Length -DependsOn @($modelAId))) }
        if ($omit -notcontains 'modelB') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath 'data/models/b.nsbm' -ContentSHA256 (HashText $State['modelB']) -Bytes $State['modelB'].Length)) }
        if ($omit -notcontains 'previewB') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/models/b.nsbm' -ContainerChain 'preview' -ContentSHA256 (HashText $State['previewB']) -Bytes $State['previewB'].Length -DependsOn @($modelBId))) }
        if ($omit -notcontains 'sheetFoo0') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/foo.narc' -ContainerChain 'member[0000]/sheet' -ContentSHA256 (HashText $State['sheetFoo0']) -Bytes $State['sheetFoo0'].Length -DependsOn @($texFoo0Id))) }
        if ($omit -notcontains 'nestedTex') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/foo.narc' -ContainerChain 'member[0000]/member[0001]' -ContentSHA256 (HashText $State['nestedTex']) -Bytes $State['nestedTex'].Length)) }
        if ($omit -notcontains 'badTex') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/bad.bin' -ContentSHA256 (HashText $State['badTex']) -Bytes $State['badTex'].Length)) }
        if ($State.ContainsKey('extraArchive') -and $omit -notcontains 'extraArchive') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath 'data/extra.narc' -ContentSHA256 (HashText $State['extraArchive']) -Bytes $State['extraArchive'].Length)) }
        if ($State.ContainsKey('extraMember') -and $omit -notcontains 'extraMember') { [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/extra.narc' -ContainerChain 'member[0000]' -ContentSHA256 (HashText $State['extraMember']) -Bytes $State['extraMember'].Length)) }
        return $list.ToArray()
    }

    $script:processed = New-Object 'System.Collections.Generic.List[string]'
    $script:processorCalls = 0
    $script:failOnIdentity = ''
    $script:contentByIdentity = @{}
    $processor = {
        param($input)
        $script:processorCalls++
        $d = $input.Resource
        $script:processed.Add($d.Identity)
        if ($script:failOnIdentity -and $d.Identity -eq $script:failOnIdentity) { throw 'synthetic processor failure' }
        $out = New-Object DqixResourceOutput
        if ($d.SourcePath -eq 'data/bad.bin') {
            $out.Status = 'refused'
            $out.Reason = 'synthetic named refusal'
            return $out
        }
        $depText = ''
        foreach ($dep in $d.DependsOn) {
            if ($script:contentByIdentity.ContainsKey($dep)) { $depText += '|dep=' + $script:contentByIdentity[$dep] }
        }
        $body = $d.Kind + '|' + $d.ContentSHA256 + $depText
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = 'artifact.bin'
        [IO.File]::WriteAllText((Join-Path $input.OutputDirectory 'artifact.bin'), $body)
        $out.Artifacts.Add($artifact)
        $out.Fields['Kind'] = $d.Kind
        return $out
    }

    function Invoke-Run([hashtable]$State, [hashtable]$Decoders, [hashtable]$Processors) {
        $descriptors = Get-Descriptors $State
        $script:contentByIdentity = @{}
        foreach ($d in $descriptors) { $script:contentByIdentity[$d.Identity] = $d.ContentSHA256 }
        $script:processed.Clear()
        $script:processorCalls = 0
        $result = Invoke-DqixIncrementalResourcePreparation -Store $store -Resources $descriptors -DecoderVersions $Decoders -ProcessorVersions $Processors -Processor $processor
        return [pscustomobject]@{ Result = $result; Descriptors = $descriptors; Processed = @($script:processed); Calls = $script:processorCalls }
    }

    # ---- 1. Full run -------------------------------------------------------
    $r1 = Invoke-Run $state $decoders $processors
    Assert ($r1.Result.Committed) 'Full run did not commit.'
    Assert ($r1.Calls -eq $r1.Descriptors.Count) 'Full run did not process every resource.'
    Assert ($r1.Result.TotalRecords -eq $r1.Descriptors.Count) 'Manifest record count differs from discovered resources.'
    Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'Manifest was not written.'
    Assert (Test-Path -LiteralPath $indexPath -PathType Leaf) 'Index was not written.'
    $records1 = Get-ManifestRecords $manifestPath
    Assert ($records1.Count -eq $r1.Descriptors.Count) 'Manifest record count differs.'
    Assert ($records1[$texFoo0Id].Status -ceq 'ok') 'Texture record status is not ok.'
    Assert ($records1[$texFoo0Id].DecoderVersion -ceq 'd-texture-1') 'Texture decoder version not recorded.'
    Assert ($records1[$texFoo0Id].ProcessorVersion -ceq 'p-texture-1') 'Texture processor version not recorded.'
    Assert (@($records1[$texFoo0Id].Artifacts).Count -eq 1) 'Texture record has no artifact.'
    Assert ($records1[$badTexId].Status -ceq 'refused' -and $records1[$badTexId].Reason -ceq 'synthetic named refusal') 'Refusal was not recorded with its reason.'
    Assert (@($records1[$badTexId].Artifacts).Count -eq 0) 'Refused resource recorded artifacts.'
    Assert ($records1.ContainsKey($nestedTexId)) 'Nested archive member identity is missing.'
    Assert ($nestedTexId -cne $texFoo0Id -and $nestedTexId -cne $texFoo1Id) 'Nested archive member identity collided with a sibling.'
    Assert ($records1[$texFoo0Id].ContentSHA256 -ceq $records1[$texBar0Id].ContentSHA256) 'Duplicate content did not keep the same content hash.'
    Assert ($texFoo0Id -cne $texBar0Id) 'Duplicate content collapsed two resource identities.'
    $index1 = Get-Index $indexPath
    Assert ($index1.Count -eq $r1.Descriptors.Count) 'Index count differs.'
    Assert ($index1.Kinds.texture -eq 5) 'Index texture count differs.'
    $dupHash = HashText $state['texFoo0']
    Assert (@($index1.Content.$dupHash).Count -eq 2) 'Index did not map duplicate content to both identities.'
    Assert (@($index1.Dependencies.$previewAId) -contains $modelAId) 'Index dependency edge is missing.'
    Assert (@($index1.Dependents.$modelAId) -contains $previewAId) 'Index dependent edge is missing.'
    Assert (@($index1.Dependents.$texFoo0Id) -contains $sheetFoo0Id) 'Index dependent edge for texture preview is missing.'
    $manifestHash1 = $r1.Result.ManifestSHA256
    $indexHash1 = $r1.Result.IndexSHA256
    $manifestBytes1 = [IO.File]::ReadAllBytes($manifestPath)
    $indexBytes1 = [IO.File]::ReadAllBytes($indexPath)

    # ---- 2. No change: reuse everything, byte-identical manifest and index --
    $r2 = Invoke-Run $state $decoders $processors
    Assert ($r2.Calls -eq 0) 'No-change run called the processor.'
    Assert ($r2.Result.Processed.Count -eq 0) 'No-change run processed resources.'
    Assert ($r2.Result.Reused.Count -eq $r1.Descriptors.Count) 'No-change run did not reuse every resource.'
    Assert ($r2.Result.ManifestSHA256 -ceq $manifestHash1) 'No-change run changed the manifest hash.'
    Assert ($r2.Result.IndexSHA256 -ceq $indexHash1) 'No-change run changed the index hash.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($manifestPath)) -ceq [Convert]::ToBase64String($manifestBytes1)) 'No-change run changed manifest bytes.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($indexPath)) -ceq [Convert]::ToBase64String($indexBytes1)) 'No-change run changed index bytes.'

    # ---- 3. One texture changes: that texture and its dependent preview ----
    # texFoo0 and texBar0 share one artifact object in the first run. Changing texFoo0 must keep
    # that object on disk because texBar0 still references it.
    $sharedObjectHash = [string]@($records1[$texFoo0Id].Artifacts)[0].SHA256
    $sharedObjectPath = Join-Path (Join-Path $storeRoot 'objects') $sharedObjectHash
    Assert (Test-Path -LiteralPath $sharedObjectPath -PathType Leaf) 'Shared artifact object was not written.'
    $state['texFoo0'] = 'tex-foo0-v2'
    $r3 = Invoke-Run $state $decoders $processors
    Assert-Set $r3.Result.Processed @($texFoo0Id, $sheetFoo0Id) 'One texture change processed the wrong set.'
    Assert ($r3.Calls -eq 2) 'One texture change called the processor more than twice.'
    $records3 = Get-ManifestRecords $manifestPath
    Assert (Test-Path -LiteralPath $sharedObjectPath -PathType Leaf) 'Shared artifact object was removed while a second record still references it.'
    Assert ($sharedObjectHash -ceq [string]@($records3[$texBar0Id].Artifacts)[0].SHA256) 'Unchanged record no longer references the shared object.'
    Assert ([string]@($records3[$texFoo0Id].Artifacts)[0].SHA256 -cne $sharedObjectHash) 'Invalidated record still references the old object.'
    Assert (($records3[$texBar0Id] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records1[$texBar0Id] | ConvertTo-Json -Depth 10 -Compress)) 'Unchanged duplicate record was rewritten.'
    Assert (($records3[$modelAId] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records1[$modelAId] | ConvertTo-Json -Depth 10 -Compress)) 'Unchanged model record was rewritten.'
    $index3 = Get-Index $indexPath
    Assert (@($index3.Content.$dupHash).Count -eq 1 -and @($index3.Content.$dupHash)[0] -ceq $texBar0Id) 'Index content map kept the changed identity under the old hash.'
    $newHash = HashText $state['texFoo0']
    Assert (@($index3.Content.$newHash) -contains $texFoo0Id) 'Index content map did not add the new hash.'

    # ---- 4. Texture decoder changes: all textures and their dependents -----
    $decoders['texture'] = 'd-texture-2'
    $r4 = Invoke-Run $state $decoders $processors
    Assert-Set $r4.Result.Processed @($texFoo0Id, $texFoo1Id, $texBar0Id, $nestedTexId, $badTexId, $sheetFoo0Id) 'Texture decoder change processed the wrong set.'
    $records4 = Get-ManifestRecords $manifestPath
    Assert (($records4[$modelAId] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records3[$modelAId] | ConvertTo-Json -Depth 10 -Compress)) 'Texture decoder change rewrote a model record.'
    Assert (($records4[$archiveFooId] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records3[$archiveFooId] | ConvertTo-Json -Depth 10 -Compress)) 'Texture decoder change rewrote the archive record.'
    Assert ($records4[$texFoo0Id].DecoderVersion -ceq 'd-texture-2') 'New texture decoder version was not recorded.'

    # ---- 5. One model changes: model and its dependent preview -------------
    $modelAOldHash = [string]@($records4[$modelAId].Artifacts)[0].SHA256
    $modelAOldPath = Join-Path (Join-Path $storeRoot 'objects') $modelAOldHash
    $state['modelA'] = 'model-a-v2'
    $r5 = Invoke-Run $state $decoders $processors
    Assert-Set $r5.Result.Processed @($modelAId, $previewAId) 'One model change processed the wrong set.'
    $records5 = Get-ManifestRecords $manifestPath
    $modelANewHash = [string]@($records5[$modelAId].Artifacts)[0].SHA256
    Assert (-not (Test-Path -LiteralPath $modelAOldPath -PathType Leaf)) 'Invalidated record left its old unreferenced object in the store.'
    Assert (Test-Path -LiteralPath (Join-Path (Join-Path $storeRoot 'objects') $modelANewHash) -PathType Leaf) 'Invalidated record did not keep its new object.'
    Assert (($records5[$modelBId] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records4[$modelBId] | ConvertTo-Json -Depth 10 -Compress)) 'Model change rewrote the unrelated model record.'
    Assert (($records5[$previewBId] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records4[$previewBId] | ConvertTo-Json -Depth 10 -Compress)) 'Model change rewrote the unrelated preview record.'

    # ---- 6. Model processor version changes: models and their previews -----
    $processors['model'] = 'p-model-2'
    $r6 = Invoke-Run $state $decoders $processors
    Assert-Set $r6.Result.Processed @($modelAId, $modelBId, $previewAId, $previewBId) 'Model processor change processed the wrong set.'
    $records6 = Get-ManifestRecords $manifestPath
    Assert (($records6[$texFoo0Id] | ConvertTo-Json -Depth 10 -Compress) -ceq ($records5[$texFoo0Id] | ConvertTo-Json -Depth 10 -Compress)) 'Model processor change rewrote a texture record.'

    # ---- 7. New archive added: archive and its descendants only ------------
    $state['extraArchive'] = 'archive-extra-v1'
    $state['extraMember'] = 'extra-member-v1'
    $r7 = Invoke-Run $state $decoders $processors
    Assert-Set $r7.Result.Processed @($extraArchiveId, $extraMemberId) 'New archive processed the wrong set.'
    $records7 = Get-ManifestRecords $manifestPath
    Assert ($records7.ContainsKey($extraArchiveId) -and $records7.ContainsKey($extraMemberId)) 'New archive descendants are missing from the manifest.'

    # ---- 8. Removed resources ---------------------------------------------
    $state['omit'] = @('texBar0')
    $r8 = Invoke-Run $state $decoders $processors
    Assert-Set $r8.Result.Processed @() 'Removing an unreferenced texture processed resources.'
    Assert-Set $r8.Result.Removed @($texBar0Id) 'Removed texture was not reported.'
    $records8 = Get-ManifestRecords $manifestPath
    Assert (-not $records8.ContainsKey($texBar0Id)) 'Removed texture is still in the manifest.'
    $index8 = Get-Index $indexPath
    Assert (-not $index8.Content.PSObject.Properties[$dupHash]) 'Removed texture is still in the index content map.'
    Assert ($index8.Count -eq $records8.Count) 'Index count did not follow the removal.'

    $state['omit'] = @('texBar0', 'modelB')
    $r9 = Invoke-Run $state $decoders $processors
    Assert-Set $r9.Result.Removed @($modelBId) 'Removed model was not reported.'
    Assert-Set $r9.Result.Processed @($previewBId) 'Dependent of a removed model was not reprocessed.'
    $previewEntry = @($r9.Result.Plan.Process | Where-Object { $_.Identity -ceq $previewBId })
    Assert ($previewEntry.Count -eq 1 -and $previewEntry[0].Reason -ceq 'dependency-removed') 'Removed dependency reason was not recorded.'
    $records9 = Get-ManifestRecords $manifestPath
    Assert (-not $records9.ContainsKey($modelBId)) 'Removed model is still in the manifest.'
    Assert ($records9.ContainsKey($previewBId)) 'Dependent preview was dropped from the manifest.'

    # ---- 9. Corrupted artifact object: only that resource and dependents ---
    $modelArtifact = @($records9[$modelAId].Artifacts)[0]
    $objectPath = Join-Path (Join-Path $storeRoot 'objects') $modelArtifact.SHA256
    [IO.File]::WriteAllText($objectPath, 'tampered object bytes')
    $r10 = Invoke-Run $state $decoders $processors
    Assert-Set $r10.Result.Processed @($modelAId, $previewAId) 'Corrupted artifact processed the wrong set.'
    $modelEntry = @($r10.Result.Plan.Process | Where-Object { $_.Identity -ceq $modelAId })
    Assert ($modelEntry.Count -eq 1 -and $modelEntry[0].Reason -ceq 'artifact-missing') 'Corrupted artifact reason was not recorded.'
    Assert ((Test-Path -LiteralPath $objectPath -PathType Leaf) -and ((Get-FileHash -LiteralPath $objectPath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $modelArtifact.SHA256)) 'Corrupted artifact object was not restored to its recorded hash.'

    # ---- 9b. Missing artifact object: the engine notices and rebuilds it -----
    Remove-Item -LiteralPath $objectPath -Force
    $r10b = Invoke-Run $state $decoders $processors
    Assert-Set $r10b.Result.Processed @($modelAId, $previewAId) 'Missing artifact processed the wrong set.'
    $missingEntry = @($r10b.Result.Plan.Process | Where-Object { $_.Identity -ceq $modelAId })
    Assert ($missingEntry.Count -eq 1 -and $missingEntry[0].Reason -ceq 'artifact-missing') 'Missing artifact reason was not recorded.'
    Assert ((Test-Path -LiteralPath $objectPath -PathType Leaf) -and ((Get-FileHash -LiteralPath $objectPath -Algorithm SHA256).Hash.ToLowerInvariant() -ceq $modelArtifact.SHA256)) 'Missing artifact object was not recreated.'

    # ---- 10. Interrupted run keeps the previous committed state ------------
    $beforeManifest = [IO.File]::ReadAllBytes($manifestPath)
    $beforeIndex = [IO.File]::ReadAllBytes($indexPath)
    $committedBefore10 = Get-ManifestRecords $manifestPath
    $modelACommittedHash = [string]@($committedBefore10[$modelAId].Artifacts)[0].SHA256
    $modelACommittedPath = Join-Path (Join-Path $storeRoot 'objects') $modelACommittedHash
    Assert (Test-Path -LiteralPath $modelACommittedPath -PathType Leaf) 'Committed model object was missing before the interrupted run.'
    $state['modelA'] = 'model-a-v3'
    $state['modelB'] = 'model-b-v3'
    $state['omit'] = @('texBar0')
    $script:failOnIdentity = $modelBId
    Reject { Invoke-Run $state $decoders $processors } 'Resource processing failed'
    $script:failOnIdentity = ''
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($manifestPath)) -ceq [Convert]::ToBase64String($beforeManifest)) 'Interrupted run changed the committed manifest.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($indexPath)) -ceq [Convert]::ToBase64String($beforeIndex)) 'Interrupted run changed the committed index.'
    Assert (Test-Path -LiteralPath $modelACommittedPath -PathType Leaf) 'Interrupted run removed an object still referenced by the committed manifest.'
    $leftovers = @(Get-ChildItem -LiteralPath $storeRoot -Directory -Filter '.staging-*' -ErrorAction SilentlyContinue)
    Assert ($leftovers.Count -eq 0) 'Interrupted run left a staging directory.'
    $stale = Join-Path $storeRoot '.staging-dead'
    [void][IO.Directory]::CreateDirectory($stale)
    $r11 = Invoke-Run $state $decoders $processors
    Assert ($r11.Result.Committed) 'Run after an interrupted run did not commit.'
    Assert (-not (Test-Path -LiteralPath $stale)) 'A stale staging directory was not cleaned.'
    Assert-Set $r11.Result.Processed @($modelAId, $modelBId, $previewAId, $previewBId) 'Run after interruption processed the wrong set.'
    Assert (-not (Test-Path -LiteralPath $modelACommittedPath -PathType Leaf)) 'Recovered run left the old committed object behind after it became unreferenced.'
    $records11 = Get-ManifestRecords $manifestPath
    $modelARecoveredHash = [string]@($records11[$modelAId].Artifacts)[0].SHA256
    Assert (Test-Path -LiteralPath (Join-Path (Join-Path $storeRoot 'objects') $modelARecoveredHash) -PathType Leaf) 'Recovered run did not keep the new model object.'

    # ---- 11. Reproducibility: incremental equals a clean full run ----------
    $incrementalManifest = [IO.File]::ReadAllBytes($manifestPath)
    $incrementalIndex = [IO.File]::ReadAllBytes($indexPath)
    $freshRoot = Join-Path $run 'fresh'
    $freshStore = New-DqixResourceStore -Root $freshRoot
    $freshDescriptors = Get-Descriptors $state
    $script:contentByIdentity = @{}
    foreach ($d in $freshDescriptors) { $script:contentByIdentity[$d.Identity] = $d.ContentSHA256 }
    $script:processed.Clear()
    $script:processorCalls = 0
    $freshResult = Invoke-DqixIncrementalResourcePreparation -Store $freshStore -Resources $freshDescriptors -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($freshResult.Committed) 'Clean full run did not commit.'
    $freshManifest = [IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-manifest.json'))
    $freshIndex = [IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-index.json'))
    Assert ([Convert]::ToBase64String($incrementalManifest) -ceq [Convert]::ToBase64String($freshManifest)) 'Incremental manifest differs from a clean full manifest.'
    Assert ([Convert]::ToBase64String($incrementalIndex) -ceq [Convert]::ToBase64String($freshIndex)) 'Incremental index differs from a clean full index.'
    $incrementalObjects = @(Get-ChildItem -LiteralPath (Join-Path $storeRoot 'objects') -File | ForEach-Object { $_.Name } | Sort-Object)
    $freshObjects = @(Get-ChildItem -LiteralPath (Join-Path $freshRoot 'objects') -File | ForEach-Object { $_.Name } | Sort-Object)
    Assert (($incrementalObjects -join '|') -ceq ($freshObjects -join '|')) 'Incremental object set differs from a clean full build.'

    # ---- 12. Decoder and processor versions are independent ----------------
    $srcRoot = Join-Path $run 'src'
    [void][IO.Directory]::CreateDirectory($srcRoot)
    $rootFiles = @('DqixNarc.cs', 'DqixAssetContainers.cs', 'DqixLzDecompressor.cs', 'DqixGpcVerifier.cs', 'DqixGp2Extractor.cs',
        'DqixArchiveExtraction.cs', 'DqixGraphics.cs', 'DqixTextureEvidence.cs', 'DqixModelGeometry.cs', 'DqixModelResources.cs',
        'DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs', 'DqixModelRaster.cs', 'DqixFonts.cs', 'DqixFontMaskExtractor.cs', 'DqixSymbols.cs',
        'DqixRomSymbolExtractor.cs', 'DqixTextureViewer.cs')
    foreach ($name in $rootFiles) { Copy-Item -LiteralPath ($(if (Test-Path -LiteralPath (Join-Path $PSScriptRoot ('..\' + $name)) -PathType Leaf) { Join-Path $PSScriptRoot ('..\' + $name) } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf) { Join-Path $PSScriptRoot $name } else { $( $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Join-Path $PSScriptRoot '..') 'data') -File -Filter $name -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot ('..\src\DqixDesktop\' + $name) } ) })) -Destination (Join-Path $srcRoot $name) }
    $prepDir = Join-Path $srcRoot 'src\DqixDesktop\Preparation'
    [void][IO.Directory]::CreateDirectory($prepDir)
    foreach ($name in @('TextureStage.cs', 'TwoDStage.cs', 'CandidateStage.cs', 'CandidateNitro.cs', 'FontsStage.cs', 'SymbolsStage.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('..\src\DqixDesktop\Preparation\' + $name)) -Destination (Join-Path $prepDir $name)
    }
    $dv1 = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pv1 = Get-DqixResourceProcessorVersions -Root $srcRoot
    Assert ($dv1['texture'] -match '^[a-f0-9]{64}$' -and $pv1['texture'] -match '^[a-f0-9]{64}$') 'Version helpers did not return SHA-256 values.'
    [IO.File]::AppendAllText((Join-Path $srcRoot 'DqixTextureViewer.cs'), "`n// viewer-only edit")
    $dv2 = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pv2 = Get-DqixResourceProcessorVersions -Root $srcRoot
    foreach ($kind in @('archive', 'texture', 'model', 'preview', 'font', 'symbol')) {
        Assert ($dv2[$kind] -ceq $dv1[$kind]) "Viewer edit changed the $kind decoder version."
        Assert ($pv2[$kind] -ceq $pv1[$kind]) "Viewer edit changed the $kind processor version."
    }
    [IO.File]::AppendAllText((Join-Path $srcRoot 'DqixGraphics.cs'), "`n// texture decoder edit")
    $dv3 = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pv3 = Get-DqixResourceProcessorVersions -Root $srcRoot
    Assert ($dv3['texture'] -cne $dv1['texture']) 'Texture decoder edit did not change the texture decoder version.'
    foreach ($kind in @('archive', 'model', 'preview', 'font', 'symbol')) { Assert ($dv3[$kind] -ceq $dv1[$kind]) "Texture decoder edit changed the $kind decoder version." }
    foreach ($kind in @('archive', 'texture', 'model', 'preview', 'font', 'symbol')) { Assert ($pv3[$kind] -ceq $pv1[$kind]) "Texture decoder edit changed the $kind processor version." }
    [IO.File]::AppendAllText((Join-Path $prepDir 'TwoDStage.cs'), "`n// texture processor edit")
    $dv4 = Get-DqixResourceDecoderVersions -Root $srcRoot
    $pv4 = Get-DqixResourceProcessorVersions -Root $srcRoot
    Assert ($pv4['texture'] -cne $pv1['texture']) 'Texture processor edit did not change the texture processor version.'
    Assert ($pv4['model'] -ceq $pv1['model'] -and $pv4['archive'] -ceq $pv1['archive']) 'Texture processor edit changed an unrelated processor version.'
    foreach ($kind in @('archive', 'texture', 'model', 'preview', 'font', 'symbol')) { Assert ($dv4[$kind] -ceq $dv3[$kind]) "Texture processor edit changed the $kind decoder version." }

    # ---- 13. Validation fails closed ---------------------------------------
    $good = Get-Descriptors $state
    $duplicate = @($good[0], $good[0])
    Reject { $store.Plan($duplicate, (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors)) } 'Duplicate resource identity'
    $missingDecoder = @{ archive = 'd-archive-1'; model = 'd-model-1'; preview = 'd-preview-1'; font = 'd-font-1'; symbol = 'd-symbol-1' }
    Reject { $store.Plan($good, (ConvertTo-DqixResourceVersionMap $missingDecoder), (ConvertTo-DqixResourceVersionMap $processors)) } 'No decoder version declared'
    $selfDep = New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/self.bin' -ContentSHA256 (HashText 'self') -DependsOn @([DqixIncrementalResourceIdentity]::Build('texture', 'data/self.bin', ''))
    Reject { $store.Plan(@($selfDep), (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors)) } 'cannot depend on itself'
    $badHash = New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/badhash.bin' -ContentSHA256 'not-a-hash'
    Reject { $store.Plan(@($badHash), (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors)) } 'SHA-256'
    $escapeProcessor = [DqixResourceProcessor]{
        param($input)
        $out = New-Object DqixResourceOutput
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = '../escape.bin'
        $out.Artifacts.Add($artifact)
        return $out
    }
    $escapeRoot = Join-Path $run 'escape'
    $escapeStore = New-DqixResourceStore -Root $escapeRoot
    $escapeDescriptor = New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/escape.bin' -ContentSHA256 (HashText 'escape')
    Reject { $escapeStore.Apply(@($escapeDescriptor), (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors), $escapeProcessor, [Threading.CancellationToken]::None) } 'leaves the resource folder'
    $unknownProcessor = [DqixResourceProcessor]{
        param($input)
        $out = New-Object DqixResourceOutput
        $out.Status = 'maybe'
        return $out
    }
    Reject { $escapeStore.Apply(@($escapeDescriptor), (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors), $unknownProcessor, [Threading.CancellationToken]::None) } 'unknown status'
    $refusedWithArtifact = [DqixResourceProcessor]{
        param($input)
        $out = New-Object DqixResourceOutput
        $out.Status = 'refused'
        $out.Reason = 'synthetic'
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = 'artifact.bin'
        [IO.File]::WriteAllText((Join-Path $input.OutputDirectory 'artifact.bin'), 'x')
        $out.Artifacts.Add($artifact)
        return $out
    }
    Reject { $escapeStore.Apply(@($escapeDescriptor), (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors), $refusedWithArtifact, [Threading.CancellationToken]::None) } 'must not produce artifacts'

    # ---- 14. A corrupt manifest is rebuilt, not trusted --------------------
    $corruptRoot = Join-Path $run 'corrupt'
    $corruptStore = New-DqixResourceStore -Root $corruptRoot
    [void][IO.Directory]::CreateDirectory($corruptRoot)
    [IO.File]::WriteAllText((Join-Path $corruptRoot 'resource-manifest.json'), '{bad manifest')
    $corruptPlan = $corruptStore.Plan($good, (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors))
    Assert ($corruptPlan.ManifestInvalid) 'Corrupt manifest was not reported invalid.'
    Assert ($corruptPlan.Process.Count -eq $good.Count) 'Corrupt manifest did not schedule every resource.'
    $script:contentByIdentity = @{}
    foreach ($d in $good) { $script:contentByIdentity[$d.Identity] = $d.ContentSHA256 }
    $script:processed.Clear()
    $script:processorCalls = 0
    $corruptResult = Invoke-DqixIncrementalResourcePreparation -Store $corruptStore -Resources $good -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($corruptResult.Committed -and $corruptResult.TotalRecords -eq $good.Count) 'Corrupt manifest was not rebuilt.'
    $rebuilt = Get-ManifestRecords (Join-Path $corruptRoot 'resource-manifest.json')
    Assert ($rebuilt.Count -eq $good.Count) 'Rebuilt manifest record count differs.'
    $corruptIndexPath = Join-Path $corruptRoot 'resource-index.json'
    $corruptManifestPath = Join-Path $corruptRoot 'resource-manifest.json'
    $rebuiltProblem = ''
    $rebuiltIndex = (New-DqixResourceStore -Root $corruptRoot).LoadIndex([ref]$rebuiltProblem)
    Assert ($null -ne $rebuiltIndex -and $rebuiltProblem -ceq '' -and $rebuiltIndex.Count -eq $good.Count -and $rebuiltIndex.ManifestSHA256 -ceq (HashText ([IO.File]::ReadAllText($corruptManifestPath, [Text.Encoding]::UTF8)))) 'Rebuilt manifest did not produce a valid index.'
    $cleanIndexBytes = [IO.File]::ReadAllBytes($corruptIndexPath)
    $cleanManifestBytes = [IO.File]::ReadAllBytes($corruptManifestPath)

    # Corrupt index next to a valid manifest: rejected, rebuilt without reprocessing resources.
    [IO.File]::WriteAllText($corruptIndexPath, '{bad index')
    $corruptIndexProblem = ''
    $badIndex = (New-DqixResourceStore -Root $corruptRoot).LoadIndex([ref]$corruptIndexProblem)
    Assert ($null -eq $badIndex -and $corruptIndexProblem.Length -gt 0) 'Corrupt index was accepted.'
    $script:contentByIdentity = @{}
    foreach ($d in $good) { $script:contentByIdentity[$d.Identity] = $d.ContentSHA256 }
    $script:processed.Clear()
    $script:processorCalls = 0
    $indexRepair = Invoke-DqixIncrementalResourcePreparation -Store $corruptStore -Resources $good -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($indexRepair.Committed -and $indexRepair.Processed.Count -eq 0 -and $script:processorCalls -eq 0) 'Corrupt index was not recovered without reprocessing unchanged resources.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptIndexPath)) -ceq [Convert]::ToBase64String($cleanIndexBytes)) 'Corrupt index was not rebuilt to the deterministic index.'

    # Missing index next to a valid manifest: rebuilt from the manifest on the next run.
    Remove-Item -LiteralPath $corruptIndexPath -Force
    $missingIndexProblem = ''
    $noIndex = (New-DqixResourceStore -Root $corruptRoot).LoadIndex([ref]$missingIndexProblem)
    Assert ($null -eq $noIndex) 'A missing index was returned as loaded.'
    $script:processed.Clear()
    $script:processorCalls = 0
    $missingIndexRun = Invoke-DqixIncrementalResourcePreparation -Store $corruptStore -Resources $good -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($missingIndexRun.Committed -and $missingIndexRun.Processed.Count -eq 0) 'Missing index reprocessed unchanged resources.'
    Assert ((Test-Path -LiteralPath $corruptIndexPath -PathType Leaf) -and [Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptIndexPath)) -ceq [Convert]::ToBase64String($cleanIndexBytes)) 'Missing index was not rebuilt to the deterministic index.'

    # Missing manifest with a still-valid index: full rebuild, equal to a clean build.
    Remove-Item -LiteralPath $corruptManifestPath -Force
    $missingManifestPlan = $corruptStore.Plan($good, (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors))
    Assert ($missingManifestPlan.TotalExisting -eq 0 -and $missingManifestPlan.Process.Count -eq $good.Count) 'Missing manifest did not schedule every resource.'
    $script:processed.Clear()
    $script:processorCalls = 0
    $missingManifestRun = Invoke-DqixIncrementalResourcePreparation -Store $corruptStore -Resources $good -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($missingManifestRun.Committed -and $missingManifestRun.Processed.Count -eq $good.Count -and $script:processorCalls -eq $good.Count) 'Missing manifest did not run a full rebuild.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptManifestPath)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-manifest.json')))) 'Missing manifest rebuild differs from a clean full manifest.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptIndexPath)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-index.json')))) 'Missing manifest rebuild index differs from a clean full index.'

    # Corrupt manifest with an index still present: rejected and rebuilt to the clean build.
    [IO.File]::WriteAllText($corruptManifestPath, '{bad manifest')
    $reCorruptPlan = $corruptStore.Plan($good, (ConvertTo-DqixResourceVersionMap $decoders), (ConvertTo-DqixResourceVersionMap $processors))
    Assert ($reCorruptPlan.ManifestInvalid -and $reCorruptPlan.Process.Count -eq $good.Count) 'Corrupt manifest next to an index did not schedule every resource.'
    $script:processed.Clear()
    $script:processorCalls = 0
    $reCorruptRun = Invoke-DqixIncrementalResourcePreparation -Store $corruptStore -Resources $good -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    Assert ($reCorruptRun.Committed -and $reCorruptRun.Processed.Count -eq $good.Count) 'Corrupt manifest next to an index was not rebuilt.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptManifestPath)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-manifest.json')))) 'Corrupt manifest rebuild differs from a clean full manifest.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes($corruptIndexPath)) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $freshRoot 'resource-index.json')))) 'Corrupt manifest rebuild index differs from a clean full index.'

    # ---- 15. Crash between index and manifest writes -----------------------
    # The index carries ManifestSHA256. A stale index next to a manifest (even with the same
    # record count) is rejected on load and rebuilt by the next apply, and the result equals
    # a clean full rebuild.
    $crashDecoders = @{ texture = 'd-crash-t1'; preview = 'd-crash-p1' }
    $crashProcessors = @{ texture = 'p-crash-t1'; preview = 'p-crash-p1' }
    $crashTexId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/crash-t.bin', '')
    $crashPrevId = [DqixIncrementalResourceIdentity]::Build('preview', 'data/crash-p.bin', 'preview')
    function Get-CrashDescriptors([string]$TexValue, [string]$PrevValue) {
        $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/crash-t.bin' -ContentSHA256 (HashText $TexValue) -Bytes $TexValue.Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/crash-p.bin' -ContainerChain 'preview' -ContentSHA256 (HashText $PrevValue) -Bytes $PrevValue.Length -DependsOn @($crashTexId)))
        return $list.ToArray()
    }
    $crashProcessor = {
        param($input)
        $d = $input.Resource
        $out = New-Object DqixResourceOutput
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = 'artifact.bin'
        [IO.File]::WriteAllText((Join-Path $input.OutputDirectory 'artifact.bin'), ($d.Kind + '|' + $d.ContentSHA256))
        $out.Artifacts.Add($artifact)
        return $out
    }
    function Invoke-CrashRun([string]$Root, [object[]]$Descriptors) {
        $s = New-DqixResourceStore -Root $Root
        return Invoke-DqixIncrementalResourcePreparation -Store $s -Resources $Descriptors -DecoderVersions $crashDecoders -ProcessorVersions $crashProcessors -Processor $crashProcessor
    }
    function Hash-FileText([string]$Path) {
        return HashText ([IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8))
    }
    $crashV1 = Get-CrashDescriptors 'crash-tex-v1' 'crash-prev-v1'
    $crashV2 = Get-CrashDescriptors 'crash-tex-v2' 'crash-prev-v1'
    $cleanRootV1 = Join-Path $run 'crash-clean-v1'
    $cleanRootV2 = Join-Path $run 'crash-clean-v2'
    $cleanResV1 = Invoke-CrashRun $cleanRootV1 $crashV1
    $cleanResV2 = Invoke-CrashRun $cleanRootV2 $crashV2
    Assert ($cleanResV1.TotalRecords -eq 2 -and $cleanResV2.TotalRecords -eq 2) 'Crash fixture did not keep the same record count.'
    $manifest1Bytes = [IO.File]::ReadAllBytes((Join-Path $cleanRootV1 'resource-manifest.json'))
    $index1Bytes = [IO.File]::ReadAllBytes((Join-Path $cleanRootV1 'resource-index.json'))
    $manifest2Bytes = [IO.File]::ReadAllBytes((Join-Path $cleanRootV2 'resource-manifest.json'))
    $index2Bytes = [IO.File]::ReadAllBytes((Join-Path $cleanRootV2 'resource-index.json'))
    Assert ([Convert]::ToBase64String($manifest1Bytes) -cne [Convert]::ToBase64String($manifest2Bytes)) 'Crash fixture manifests did not differ.'
    Assert ([Convert]::ToBase64String($index1Bytes) -cne [Convert]::ToBase64String($index2Bytes)) 'Crash fixture indexes did not differ.'
    $manifest2Hash = Hash-FileText (Join-Path $cleanRootV2 'resource-manifest.json')
    $cleanIndex2 = Get-Index (Join-Path $cleanRootV2 'resource-index.json')
    Assert ($cleanIndex2.ManifestSHA256 -ceq $manifest2Hash) 'Index does not record the manifest hash it was built from.'
    Assert ($cleanIndex2.Count -eq 2) 'Crash fixture index count differs.'

    # Crash shape A: stale index next to the newer manifest, same record count.
    $staleRoot = Join-Path $run 'crash-stale-index'
    Copy-Item -LiteralPath $cleanRootV2 -Destination $staleRoot -Recurse
    Copy-Item -LiteralPath (Join-Path $cleanRootV1 'resource-index.json') -Destination (Join-Path $staleRoot 'resource-index.json') -Force
    $staleStore = New-DqixResourceStore -Root $staleRoot
    $staleProblem = ''
    $staleLoaded = $staleStore.LoadIndex([ref]$staleProblem)
    Assert ($null -eq $staleLoaded) 'Stale index next to a newer manifest was accepted.'
    Assert ($staleProblem -match 'does not match the manifest') 'Stale index was not rejected for a manifest hash mismatch.'
    $staleRun = Invoke-CrashRun $staleRoot $crashV2
    Assert ($staleRun.Committed) 'Run after stale index did not commit.'
    Assert ($staleRun.Processed.Count -eq 0) 'Stale index run reprocessed unchanged resources.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $staleRoot 'resource-manifest.json'))) -ceq [Convert]::ToBase64String($manifest2Bytes)) 'Stale index run changed the manifest.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $staleRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String($index2Bytes)) 'Stale index was not rebuilt to the clean full index.'
    $repairedProblem = ''
    $repairedIndex = (New-DqixResourceStore -Root $staleRoot).LoadIndex([ref]$repairedProblem)
    Assert ($null -ne $repairedIndex -and $repairedProblem -ceq '') "Rebuilt index did not load clean: $repairedProblem"
    Assert ($repairedIndex.ManifestSHA256 -ceq $manifest2Hash) 'Rebuilt index does not name the current manifest.'

    # Crash shape B: new index written before the older manifest was committed.
    $earlyRoot = Join-Path $run 'crash-early-index'
    Copy-Item -LiteralPath $cleanRootV1 -Destination $earlyRoot -Recurse
    Copy-Item -LiteralPath (Join-Path $cleanRootV2 'resource-index.json') -Destination (Join-Path $earlyRoot 'resource-index.json') -Force
    $earlyStore = New-DqixResourceStore -Root $earlyRoot
    $earlyProblem = ''
    $earlyLoaded = $earlyStore.LoadIndex([ref]$earlyProblem)
    Assert ($null -eq $earlyLoaded) 'Index ahead of the manifest on disk was accepted.'
    Assert ($earlyProblem -match 'does not match the manifest') 'Index ahead of the manifest was not rejected for a manifest hash mismatch.'
    $earlyRun = Invoke-CrashRun $earlyRoot $crashV2
    Assert ($earlyRun.Committed) 'Run after uncommitted index did not commit.'
    Assert ($earlyRun.Processed.Count -eq 2) 'Run after uncommitted index did not process the changed resources.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $earlyRoot 'resource-manifest.json'))) -ceq [Convert]::ToBase64String($manifest2Bytes)) 'Run after uncommitted index differs from the clean full manifest.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $earlyRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String($index2Bytes)) 'Run after uncommitted index differs from the clean full index.'

    # Legacy index without a manifest hash is not trusted.
    $legacyRoot = Join-Path $run 'crash-legacy-index'
    Copy-Item -LiteralPath $cleanRootV2 -Destination $legacyRoot -Recurse
    $legacyText = [Text.Encoding]::UTF8.GetString($index2Bytes)
    $legacyText = [Text.RegularExpressions.Regex]::Replace($legacyText, '(?m)^\s*"ManifestSHA256":[^\r\n]*\r?\n', '')
    [IO.File]::WriteAllText((Join-Path $legacyRoot 'resource-index.json'), $legacyText, (New-Object Text.UTF8Encoding($false)))
    $legacyProblem = ''
    $legacyLoaded = (New-DqixResourceStore -Root $legacyRoot).LoadIndex([ref]$legacyProblem)
    Assert ($null -eq $legacyLoaded) 'Legacy index without a manifest hash was accepted.'
    $legacyRun = Invoke-CrashRun $legacyRoot $crashV2
    Assert ($legacyRun.Processed.Count -eq 0) 'Legacy index run reprocessed unchanged resources.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $legacyRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String($index2Bytes)) 'Legacy index was not rebuilt to the clean full index.'

    # ---- 16. Concurrent run is refused -------------------------------------
    $lockStream = [IO.File]::Open((Join-Path $storeRoot '.resource.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        Reject { Invoke-Run $state $decoders $processors } 'Another incremental resource run'
    } finally { $lockStream.Dispose() }

    # ---- 17. Archive/model decoders and a shared dependency graph ----------
    # Independent store so the earlier scenarios stay untouched. One shared texture feeds two
    # different model previews; each archive has a member that depends on it.
    $matrixRoot = Join-Path $run 'matrix'
    $matrixStore = New-DqixResourceStore -Root $matrixRoot
    $matrixDecoders = @{ archive = 'a-d1'; texture = 't-d1'; model = 'm-d1'; preview = 'p-d1' }
    $matrixProcessors = @{ archive = 'a-p1'; texture = 't-p1'; model = 'm-p1'; preview = 'p-p1' }
    $sharedTexId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/shared.narc', 'member[0000]')
    $archAId = [DqixIncrementalResourceIdentity]::Build('archive', 'data/a.narc', '')
    $archBId = [DqixIncrementalResourceIdentity]::Build('archive', 'data/b.narc', '')
    $memberAId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/a.narc', 'member[0001]')
    $memberBId = [DqixIncrementalResourceIdentity]::Build('texture', 'data/b.narc', 'member[0001]')
    $matrixModel1Id = [DqixIncrementalResourceIdentity]::Build('model', 'data/m1.nsbm', '')
    $matrixModel2Id = [DqixIncrementalResourceIdentity]::Build('model', 'data/m2.nsbm', '')
    $matrixModel3Id = [DqixIncrementalResourceIdentity]::Build('model', 'data/m3.nsbm', '')
    $matrixPrev1Id = [DqixIncrementalResourceIdentity]::Build('preview', 'data/m1.nsbm', 'preview')
    $matrixPrev2Id = [DqixIncrementalResourceIdentity]::Build('preview', 'data/m2.nsbm', 'preview')
    $matrixPrev3Id = [DqixIncrementalResourceIdentity]::Build('preview', 'data/m3.nsbm', 'preview')
    $matrixState = @{ shared = 'shared-v1'; archA = 'arch-a-v1'; archB = 'arch-b-v1'; memberA = 'member-a-v1'; memberB = 'member-b-v1';
        m1 = 'm1-v1'; m2 = 'm2-v1'; m3 = 'm3-v1'; p1 = 'p1-v1'; p2 = 'p2-v1'; p3 = 'p3-v1' }
    function Get-MatrixDescriptors([hashtable]$Values) {
        $list = New-Object 'System.Collections.Generic.List[DqixResourceDescriptor]'
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/shared.narc' -ContainerChain 'member[0000]' -ContentSHA256 (HashText $Values['shared']) -Bytes $Values['shared'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath 'data/a.narc' -ContentSHA256 (HashText $Values['archA']) -Bytes $Values['archA'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'archive' -SourcePath 'data/b.narc' -ContentSHA256 (HashText $Values['archB']) -Bytes $Values['archB'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/a.narc' -ContainerChain 'member[0001]' -ContentSHA256 (HashText $Values['memberA']) -Bytes $Values['memberA'].Length -DependsOn @($archAId)))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/b.narc' -ContainerChain 'member[0001]' -ContentSHA256 (HashText $Values['memberB']) -Bytes $Values['memberB'].Length -DependsOn @($archBId)))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath 'data/m1.nsbm' -ContentSHA256 (HashText $Values['m1']) -Bytes $Values['m1'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath 'data/m2.nsbm' -ContentSHA256 (HashText $Values['m2']) -Bytes $Values['m2'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'model' -SourcePath 'data/m3.nsbm' -ContentSHA256 (HashText $Values['m3']) -Bytes $Values['m3'].Length))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/m1.nsbm' -ContainerChain 'preview' -ContentSHA256 (HashText $Values['p1']) -Bytes $Values['p1'].Length -DependsOn @($matrixModel1Id, $sharedTexId)))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/m2.nsbm' -ContainerChain 'preview' -ContentSHA256 (HashText $Values['p2']) -Bytes $Values['p2'].Length -DependsOn @($matrixModel2Id, $sharedTexId)))
        [void]$list.Add((New-DqixResourceDescriptor -Kind 'preview' -SourcePath 'data/m3.nsbm' -ContainerChain 'preview' -ContentSHA256 (HashText $Values['p3']) -Bytes $Values['p3'].Length -DependsOn @($matrixModel3Id)))
        return $list.ToArray()
    }
    function Invoke-MatrixRun([string]$Root, [object[]]$Descriptors, [hashtable]$Dec, [hashtable]$Proc) {
        $target = if ($Root -ceq $matrixRoot) { $matrixStore } else { New-DqixResourceStore -Root $Root }
        $script:contentByIdentity = @{}
        foreach ($d in $Descriptors) { $script:contentByIdentity[$d.Identity] = $d.ContentSHA256 }
        $script:processed.Clear()
        $script:processorCalls = 0
        $result = Invoke-DqixIncrementalResourcePreparation -Store $target -Resources $Descriptors -DecoderVersions $Dec -ProcessorVersions $Proc -Processor $processor
        return [pscustomobject]@{ Result = $result; Processed = @($script:processed) }
    }
    $matrix0 = Invoke-MatrixRun $matrixRoot (Get-MatrixDescriptors $matrixState) $matrixDecoders $matrixProcessors
    Assert ($matrix0.Result.Committed -and $matrix0.Result.Processed.Count -eq 11) 'Shared-dependency fixture did not process every resource.'
    $matrixIndex = Get-Index (Join-Path $matrixRoot 'resource-index.json')
    Assert (@($matrixIndex.Dependents.$sharedTexId).Count -eq 2) 'Shared texture does not list both dependent previews.'
    # Archive decoder change: archives and their dependent members, nothing else.
    $matrixDecoders['archive'] = 'a-d2'
    $matrix1 = Invoke-MatrixRun $matrixRoot (Get-MatrixDescriptors $matrixState) $matrixDecoders $matrixProcessors
    Assert-Set $matrix1.Processed @($archAId, $archBId, $memberAId, $memberBId) 'Archive decoder change processed the wrong set.'
    # Model decoder change: models and their dependent previews, nothing else.
    $matrixDecoders['model'] = 'm-d2'
    $matrix2 = Invoke-MatrixRun $matrixRoot (Get-MatrixDescriptors $matrixState) $matrixDecoders $matrixProcessors
    Assert-Set $matrix2.Processed @($matrixModel1Id, $matrixModel2Id, $matrixModel3Id, $matrixPrev1Id, $matrixPrev2Id, $matrixPrev3Id) 'Model decoder change processed the wrong set.'
    # Shared texture content change: the shared texture and both previews that use it; the third
    # model's preview and all models and archives stay cached.
    $matrixState['shared'] = 'shared-v2'
    $matrix3 = Invoke-MatrixRun $matrixRoot (Get-MatrixDescriptors $matrixState) $matrixDecoders $matrixProcessors
    Assert-Set $matrix3.Processed @($sharedTexId, $matrixPrev1Id, $matrixPrev2Id) 'Shared texture change processed the wrong set.'
    $matrixCleanRoot = Join-Path $run 'matrix-clean'
    $null = Invoke-MatrixRun $matrixCleanRoot (Get-MatrixDescriptors $matrixState) $matrixDecoders $matrixProcessors
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $matrixRoot 'resource-manifest.json'))) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $matrixCleanRoot 'resource-manifest.json')))) 'Incremental manifest differs from a clean full manifest after shared change.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $matrixRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $matrixCleanRoot 'resource-index.json')))) 'Incremental index differs from a clean full index after shared change.'

    # ---- 18. A store from before the fix with an existing orphan ----------------
    # The fix cleans all unreferenced object files after a successful manifest commit. If a
    # run does not commit, the pre-fix orphan is tolerated unchanged with the old manifest.
    $orphanRoot = Join-Path $run 'pre-fix-orphan'
    $orphanStore = New-DqixResourceStore -Root $orphanRoot
    $orphanDecoders = @{ texture = 'd-orphan-t1' }
    $orphanProcessors = @{ texture = 'p-orphan-t1' }
    $orphanProcessor = {
        param($input)
        $d = $input.Resource
        $out = New-Object DqixResourceOutput
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = 'artifact.bin'
        [IO.File]::WriteAllText((Join-Path $input.OutputDirectory 'artifact.bin'), ('orphan|' + $d.ContentSHA256))
        $out.Artifacts.Add($artifact)
        return $out
    }
    function Get-OrphanDescriptor([string]$Value) {
        return New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/orphan.bin' -ContentSHA256 (HashText $Value) -Bytes $Value.Length
    }
    $orphanV1 = Get-OrphanDescriptor 'orphan-v1'
    $orphanV2 = Get-OrphanDescriptor 'orphan-v2'
    $orphanV3 = Get-OrphanDescriptor 'orphan-v3'
    $null = Invoke-DqixIncrementalResourcePreparation -Store $orphanStore -Resources @($orphanV1) -DecoderVersions $orphanDecoders -ProcessorVersions $orphanProcessors -Processor $orphanProcessor
    $orphanV1Bytes = 'orphan|' + (HashText 'orphan-v1')
    $orphanV1Hash = HashText $orphanV1Bytes
    $orphanV1Path = Join-Path (Join-Path $orphanRoot 'objects') $orphanV1Hash
    Assert (Test-Path -LiteralPath $orphanV1Path -PathType Leaf) 'Pre-fix fixture did not write the v1 object.'
    $null = Invoke-DqixIncrementalResourcePreparation -Store $orphanStore -Resources @($orphanV2) -DecoderVersions $orphanDecoders -ProcessorVersions $orphanProcessors -Processor $orphanProcessor
    Assert (-not (Test-Path -LiteralPath $orphanV1Path -PathType Leaf)) 'Invalidated record left the v1 object before the pre-fix simulation.'
    # Recreate the old object file exactly as a store written before the fix would hold it: the
    # committed manifest is v2 and does not reference this v1 object.
    [IO.File]::WriteAllText($orphanV1Path, $orphanV1Bytes, (New-Object Text.UTF8Encoding($false)))
    $orphanManifestText = [IO.File]::ReadAllText((Join-Path $orphanRoot 'resource-manifest.json'), [Text.Encoding]::UTF8)
    Assert (([regex]::Matches($orphanManifestText, [regex]::Escape($orphanV1Hash))).Count -eq 0) 'Pre-fix orphan is unexpectedly referenced by the manifest.'
    $orphanManifestBytes = [IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-manifest.json'))
    $orphanIndexBytes = [IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-index.json'))
    $orphanV2Hash = [string]@((Get-ManifestRecords (Join-Path $orphanRoot 'resource-manifest.json'))[$orphanV2.Identity].Artifacts)[0].SHA256
    $orphanV2Path = Join-Path (Join-Path $orphanRoot 'objects') $orphanV2Hash
    $orphanFail = { param($input) throw 'synthetic failure before commit' }
    Reject { Invoke-DqixIncrementalResourcePreparation -Store $orphanStore -Resources @($orphanV3) -DecoderVersions $orphanDecoders -ProcessorVersions $orphanProcessors -Processor $orphanFail } 'Resource processing failed'
    Assert (Test-Path -LiteralPath $orphanV1Path -PathType Leaf) 'A run that did not commit removed the pre-fix orphan.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-manifest.json'))) -ceq [Convert]::ToBase64String($orphanManifestBytes)) 'Uncommitted run changed the manifest next to a pre-fix orphan.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String($orphanIndexBytes)) 'Uncommitted run changed the index next to a pre-fix orphan.'
    $orphanRun = Invoke-DqixIncrementalResourcePreparation -Store $orphanStore -Resources @($orphanV2) -DecoderVersions $orphanDecoders -ProcessorVersions $orphanProcessors -Processor $orphanProcessor
    Assert ($orphanRun.Committed -and $orphanRun.Processed.Count -eq 0) 'Run after a pre-fix orphan did not reuse the unchanged v2 record.'
    Assert (-not (Test-Path -LiteralPath $orphanV1Path -PathType Leaf)) 'A committed run did not clean the pre-fix orphan.'
    Assert (Test-Path -LiteralPath $orphanV2Path -PathType Leaf) 'A committed run removed the referenced v2 object.'
    $orphanObjects = @(Get-ChildItem -LiteralPath (Join-Path $orphanRoot 'objects') -File | ForEach-Object { $_.Name } | Sort-Object)
    Assert (($orphanObjects -join '|') -ceq $orphanV2Hash) 'Store after pre-fix orphan cleanup has an unexpected object set.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-manifest.json'))) -ceq [Convert]::ToBase64String($orphanManifestBytes)) 'Pre-fix orphan cleanup changed manifest bytes.'
    Assert ([Convert]::ToBase64String([IO.File]::ReadAllBytes((Join-Path $orphanRoot 'resource-index.json'))) -ceq [Convert]::ToBase64String($orphanIndexBytes)) 'Pre-fix orphan cleanup changed index bytes.'

    Write-Output "PASS: $checks resource-level incremental processing checks."
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
