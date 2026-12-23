[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$BeforeQueue,
    [Parameter(Mandatory=$true)][string]$AfterQueue,
    [Parameter(Mandatory=$true)][string]$TestReceipt,
    [Parameter(Mandatory=$true)][string]$EmptyNativeEvidence,
    [Parameter(Mandatory=$true)][string]$CensusDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$PriorNativeEvidenceDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $OutputDirectory){throw 'Summary output must be fresh.'}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
function Hash($p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
$before=@{};foreach($r in (Import-Csv $BeforeQueue)){$before[$r.ContextId]=$r}
$after=@(Import-Csv $AfterQueue);$test=Get-Content $TestReceipt -Raw|ConvertFrom-Json
$parser=Join-Path $Workspace 'src\DqixDesktop\Models\DqixModelGeometry.cs'
if((Hash $parser) -ne $test.ParserSHA256 -or $test.Checks -ne $test.Passed -or !$test.InputsUnchanged){throw 'Test receipt does not bind current parser or all passing checks.'}
$transitions=@(foreach($r in $after){
    $old=$before[$r.ContextId]
    $item=Get-Content (Join-Path $CensusDirectory ('items\'+$r.ContextId+'.json')) -Raw|ConvertFrom-Json
    if($item.ContextId -ne $r.ContextId -or $item.NativeSHA256 -ne $r.NativeSHA256 -or $item.GeometryPayloadSHA256 -ne $r.DAESHA256){throw 'Per-context retained binding/converter identity mismatch.'}
    [pscustomobject]@{ContextId=$r.ContextId;Source=$r.Source;OriginalId=$r.OriginalId;NativeModelIndices=$r.NativeModelIndices;NativeSHA256=$r.NativeSHA256;DAESHA256=$r.DAESHA256;Native=$r.Native;OriginalNative=$r.OriginalNative;OriginalSource=$r.OriginalSource;DAE=$r.DAE;OldMechanism=$old.CurrentError;NewMechanism=$r.CurrentError;OldGeometry=$old.GeometrySupport;NewGeometry=$r.GeometrySupport;CensusSourceWrapper=$item.SourceWrapper;CensusNativeParse=$item.NativeParse;CachedConverterDisposition=$item.Converter;ConverterReceipt=$item.ConverterReceipt;CensusMaterialCoverage=$r.MaterialCoverage;CensusVerifiedBindings=$r.VerifiedBindings;CensusMaterials=$r.Materials;CensusMaterialReasons=($item.MaterialReasons -join ' | ');GeometryParsedWithCurrentHelper=$true;Rendered='UNTESTED M4';MaterialCoverageCurrent='UNTESTED material-owner/M4'}}
)
$transitions|Export-Csv (Join-Path $OutputDirectory 'context-transitions.csv') -NoTypeInformation
$gains=@($transitions|Where-Object NewGeometry -EQ 'geometry-ready')
$remaining=@($transitions|Where-Object NewGeometry -NE 'geometry-ready')
$mechanisms=@($remaining|Group-Object NewMechanism|ForEach-Object {[pscustomobject]@{Mechanism=$_.Name;Contexts=$_.Count;UniqueNative=@($_.Group.NativeSHA256|Sort-Object -Unique).Count}})
$mechanisms|Export-Csv (Join-Path $OutputDirectory 'remaining-mechanisms.csv') -NoTypeInformation
$classTransitions=@($transitions|Group-Object OldMechanism,NewMechanism|ForEach-Object {[pscustomobject]@{OldMechanism=$_.Group[0].OldMechanism;NewMechanism=$_.Group[0].NewMechanism;Contexts=$_.Count}})
$classTransitions|Export-Csv (Join-Path $OutputDirectory 'class-transitions.csv') -NoTypeInformation
$empty=@(Import-Csv $EmptyNativeEvidence)
if($empty.Count -ne 152 -or @($empty|Where-Object {$_.Error -or $_.Models -ne '1' -or $_.Shapes -ne '0' -or ($_.Vertices -and $_.Vertices -ne '0')}).Count){throw 'Native empty-model evidence is not the exact 152-case zero-shape class.'}
$rank=@(
    [pscustomobject]@{Priority=1;Class='constant-homogeneous bind metadata';BeforeContexts=201;GeometryGains=@($gains|Where-Object OldMechanism -EQ 'Projective transforms are unsupported.').Count;Risk='bounded';Evidence='Full two-sided all16-coefficient neutral products independently checked. Constant homogeneous terms retained; active geometry/perspective still rejected.';Disposition='implemented; later polygon blockers retained'},
    [pscustomobject]@{Priority=2;Class='simple planar concave quadrilaterals';BeforeContexts=79;GeometryGains=@($gains|Where-Object OldMechanism -EQ 'Concave quad is unsupported.').Count;Risk='bounded';Evidence='Interior diagonal, area and winding proved; native raw37 vertices/111 components each verified on p_w716 and p_w719.';Disposition='implemented only for unambiguous planar fill; nonplanar/touching/crossing blocked'},
    [pscustomobject]@{Priority=3;Class='empty converter geometry';BeforeContexts=152;GeometryGains=0;Risk='no admissible geometry';Evidence='All152 retained native payloads parse to exactly one model with zero shapes. Three aliases,149 unique payloads.';Disposition='blocked native-empty, not a multiple-model selection failure; no geometry fabricated'},
    [pscustomobject]@{Priority=4;Class='nonunit quantized affine skinning';BeforeContexts=119;GeometryGains=0;Risk='unverified end-to-end GPU/cache arithmetic';Evidence='Prior z000a CPU per-term Q12 flooring proof is a starting point, not a full GPU replay contract. Real d_b619 five-term command sums257.';Disposition='not enabled; no normalization, projection fixup or approximate fallback'},
    [pscustomobject]@{Priority=5;Class='five native skin influences';BeforeContexts=1;GeometryGains=0;Risk='bounded metadata extension';Evidence='d_b619 native command byte1152 contains weights113,77,10,54,3 (sum257). Exact five-unit synthetic control passes; sixth influence rejected.';Disposition='five accepted structurally, actual model transitions to true nonunit failure'},
    [pscustomobject]@{Priority=6;Class='oversized inverse-bind metadata';BeforeContexts=3;GeometryGains=0;Risk='exporter singular-matrix perturbation/ill conditioning';Evidence='Existing absolute numeric bounds unchanged; no authoritative stable native matrix replacement was established.';Disposition='blocked, no finite-value threshold relaxation'}
)
$rank|Export-Csv (Join-Path $OutputDirectory 'ranked-queue.csv') -NoTypeInformation
$samples=@(
    $gains|Where-Object Source -Match 'p_w716.nsbmd|p_w719.nsbmd'
    $gains|Where-Object OldMechanism -EQ 'Projective transforms are unsupported.'|Group-Object CensusMaterialCoverage|ForEach-Object {$_.Group[0]}
    $gains|Where-Object OldMechanism -EQ 'Concave quad is unsupported.'|Group-Object CensusMaterialCoverage|ForEach-Object {$_.Group[0]}
)|Sort-Object ContextId -Unique
$samples|Export-Csv (Join-Path $OutputDirectory 'm4-real-load-samples.csv') -NoTypeInformation
$files=@('DqixModelGeometry.cs','Audit-DqixRetainedGeometry.ps1','Test-DqixGeometryRecovery.ps1','Test-DqixNativeGeometryEvidence.cs','Test-DqixQuadEvidence.cs','Summarize-DqixGeometryRecovery.ps1')
$fingerprints=@(foreach($name in $files){$p=Join-Path $Workspace $name;[pscustomobject]@{Name=$name;Path=$p;SHA256=(Hash $p)}})
$fingerprints|Export-Csv (Join-Path $OutputDirectory 'owned-code-fingerprints.csv') -NoTypeInformation
$priorEvidence=@()
if($PriorNativeEvidenceDirectory){
    $priorEvidence=@(foreach($name in @('README.md','NativeSkinTrace.cs','tests.json','evidence\apicula-joint_tree.rs','evidence\apicula-render_cmds.rs','evidence\apicula-gpu_cmds.rs')){
        $p=Join-Path $PriorNativeEvidenceDirectory $name
        [pscustomobject]@{Name=$name;Path=$p;SHA256=(Hash $p);Scope='Existing local evidence read only; not a new native precision proof'}
    })
    $priorEvidence|Export-Csv (Join-Path $OutputDirectory 'existing-native-evidence-fingerprints.csv') -NoTypeInformation
}
$receipt=[ordered]@{
    Utc=[DateTime]::UtcNow.ToString('o');BaselineContexts=4480;PriorGeometryReadyArithmetic=3908;RetainedGeometryParsed=$after.Count;NewGeometryGains=$gains.Count;GeometryReadyArithmetic=3908+$gains.Count;RemainingGeometry=$remaining.Count;SourceFailuresOutsideGeometryOwner=17
    GeometryReadyArithmeticIsRenderedCount=$false;ParserVersion=$test.ParserVersion;ParserSHA256=$test.ParserSHA256;Checks=$test.Checks;TestReceipt=$TestReceipt;TestProtectedPaths=$test.ProtectedPaths;InputsUnchanged=$true
    Rank=$rank;RemainingMechanisms=$mechanisms;ClassTransitions=$classTransitions;OwnedCode=$fingerprints;RealLoadSamples=(Join-Path $OutputDirectory 'm4-real-load-samples.csv');PerContextTransitions=(Join-Path $OutputDirectory 'context-transitions.csv')
    NativePositionProof=$test.NativePositionProof;ExistingNativeEvidence=$priorEvidence;NativeQuantizedSkinning='NOT ENABLED: per-term CPU contract known, end-to-end GPU/cache precision unverified';NativeRasterColorNormalFidelity='NOT CERTIFIED'
    Preserved='Shared COLOR/NORMAL/noUV handling, exact material identity, active geometry projective rejection, numeric limits, unit weights, existing convex diagonal; no Resources/Preview/Viewer/startup/docs edits'
    CacheInvalidation='Geometry.Version increment; parent resource key already incorporates version plus helper identity'
    OtherModels='Unchanged baseline3908 not exhaustively reparsed; targeted strict/shared/noUV regression only';M4='Actual load/render delegated to parent; all221 gains unrendered in this batch'
    Converters=0;Collection=0;OriginalWrites=0;OwnerWindowChanges=0;CheckpointActivation=0;PublicAssets=0;OutputDirectory=$OutputDirectory
}
$receipt|ConvertTo-Json -Depth 10|Set-Content (Join-Path $OutputDirectory 'completion-receipt.json')
$receipt|ConvertTo-Json -Depth 5
