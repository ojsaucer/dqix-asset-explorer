<#
.SYNOPSIS
Validates the production, source-bound model loader with same-container skeletal clip playback and embedded WPF UI.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 STA process. Uses the verified checkpoint
and actual native NPC, enemy, object and wolf models. Only fresh test caches,
fixtures, captures and reports are written; native assets and saved picks are
never changed. The default view selects the first animation clip when one exists
and uses the rest pose only when no clip exists (Jay 2026-12-27); explicit Rest pose
captures stay byte-identical, and attached same-container clips are sampled at the
measured source rate, smooth (SRT slerp) by default with an optional stepped mode, and are
same-container evidence only, not certified game-time assignment. Nonunit
skinning remains an explicit production rejection.
#>
[CmdletBinding()]
param([string]$CheckpointPath,[string]$TestRoot,[switch]$TraceModelCacheStaging)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
if('DqixModelResources' -as [type]){throw 'Run in a fresh PowerShell process.'}
if(!$CheckpointPath){$CheckpointPath=Join-Path (Split-Path -Parent $PSScriptRoot) 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
if(!$TestRoot){$TestRoot=Join-Path (Split-Path -Parent $PSScriptRoot) 'TEXTURE_LIBRARY_V2.work\static-model-20261013\validation'}
$run=Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
$previousStagingTrace=[Environment]::GetEnvironmentVariable('DQIX_MODEL_CACHE_TRACE','Process')
if($TraceModelCacheStaging){[Environment]::SetEnvironmentVariable('DQIX_MODEL_CACHE_TRACE',(Join-Path $run 'model-cache-staging-trace.log'),'Process')}
if(-not ('DqixInjectedCacheSharingViolation' -as [type])){
    Add-Type -TypeDefinition @'
using System;
using System.IO;
public sealed class DqixInjectedCacheSharingViolation : IOException
{
    public DqixInjectedCacheSharingViolation() : base("Injected cache directory sharing violation") { HResult = unchecked((int)0x80070020); }
}
public static class DqixInjectedCacheTimestampHook
{
    public static int Calls;
    public static void Fail(string path) { System.Threading.Interlocked.Increment(ref Calls); throw new DqixInjectedCacheSharingViolation(); }
}
'@
}
$checks=[Collections.Generic.List[object]]::new()
$models=[Collections.Generic.List[object]]::new()
$rejections=[Collections.Generic.List[object]]::new()
$exportIds=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$protected=@{}
$library=$null;$viewer=$null;$browser=$null
$token=[Threading.CancellationToken]::None
$index=$null;$failure=$null
function Assert([string]$Name,[bool]$Value){
    $checks.Add([pscustomobject]@{Test=$Name;Passed=$Value})
    if(!$Value){throw "FAIL: $Name"}
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $errorText=''
    try{& $Action|Out-Null}catch{$errorText=$_.Exception.ToString()}
    $rejections.Add([pscustomobject]@{Test=$Name;Expected=$Pattern;Rejected=($errorText -match $Pattern);Evidence=$errorText})
    if($errorText -notmatch $Pattern){Write-Warning "Rejection evidence for ${Name}: $errorText"}
    Assert $Name ($errorText -match $Pattern)
}
function Pump([scriptblock]$Ready,[string]$Label,[int]$Seconds=120){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    do{
        [Windows.Forms.Application]::DoEvents()
        if(& $Ready){return}
        if($clock.Elapsed.TotalSeconds -gt $Seconds){throw "Timed out: $Label"}
        Start-Sleep -Milliseconds 20
    }while($true)
}
function Field($Object,[string]$Name){
    return ,$Object.GetType().GetField($Name,[Reflection.BindingFlags]'Instance,NonPublic').GetValue($Object)
}
function Remember([string]$Path){
    if(!$protected.ContainsKey($Path)){$protected[$Path]=(Get-FileHash -LiteralPath $Path).Hash}
}
function PixelsEqual([Drawing.Bitmap]$A,[Drawing.Bitmap]$B){
    if($A.Width -ne $B.Width -or $A.Height -ne $B.Height){return $false}
    for($y=0;$y -lt $A.Height;$y++){for($x=0;$x -lt $A.Width;$x++){
        if($A.GetPixel($x,$y).ToArgb() -ne $B.GetPixel($x,$y).ToArgb()){return $false}
    }}
    return $true
}
function Fixture([string]$Name,[string]$Text){
    $path=Join-Path $run ($Name+'.dae');[IO.File]::WriteAllText($path,$Text);return $path
}
function DaeReject([string]$Name,[string]$Text,[string]$Pattern){
    $p=Fixture $Name $Text
    Reject $Name {[DqixModelGeometry]::Read($p,$token)} $Pattern
}
function AnimatedFixture([int]$Samples,[string]$RootLast=''){
    # Hand-computable two-joint skin: joint0 (root) and joint1 (its child) both rest at identity,
    # a unit-weight triangle (v0,v1 on joint0; v2 on joint1), clip skillA moves joint0 +X and
    # clip skillB moves joint1 +Z. Parameterised so the sample-count bound can be exercised.
    # $RootLast overrides joint0's final sample, so a rotation (not just a translation) can be
    # exercised: a translating-only fixture cannot detect a transposed rotation interpolation.
    $time=((0..($Samples-1)) -join ' ')
    $linear=((1..$Samples|ForEach-Object {'LINEAR'}) -join ' ')
    $identity=(1..$Samples|ForEach-Object {'1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1'})
    $lastRoot='1 0 0 10 0 1 0 0 0 0 1 0 0 0 0 1'
    if($RootLast){$lastRoot=$RootLast}
    $root=$identity.Clone();$root[$Samples-1]=$lastRoot
    $child=$identity.Clone();$child[$Samples-1]='1 0 0 0 0 1 0 0 0 0 1 20 0 0 0 1'
    $frames=$Samples*16;$end=$Samples-1
    @"
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<asset><unit meter="1"/><up_axis>Y_UP</up_axis></asset>
<library_materials><material id="material0" name="native-material"/></library_materials>
<library_geometries><geometry id="geometry0"><mesh>
<source id="pos"><float_array id="pa" count="9">0 0 0 4 0 0 0 4 0</float_array><technique_common><accessor source="#pa" count="3" stride="3"/></technique_common></source>
<vertices id="verts"><input semantic="POSITION" source="#pos"/></vertices>
<triangles count="1" material="m"><input semantic="VERTEX" source="#verts" offset="0"/><p>0 1 2</p></triangles>
</mesh></geometry></library_geometries>
<library_controllers><controller id="controller0"><skin source="#geometry0">
<bind_shape_matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</bind_shape_matrix>
<source id="jointnames"><Name_array id="jointnames-a" count="2">joint0 joint1</Name_array><technique_common><accessor source="#jointnames-a" count="2" stride="1"/></technique_common></source>
<source id="invbind"><float_array id="invbind-a" count="32">1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</float_array><technique_common><accessor source="#invbind-a" count="2" stride="16"/></technique_common></source>
<source id="weights"><float_array id="weights-a" count="3">1 1 1</float_array><technique_common><accessor source="#weights-a" count="3" stride="1"/></technique_common></source>
<joints><input semantic="JOINT" source="#jointnames"/><input semantic="INV_BIND_MATRIX" source="#invbind"/></joints>
<vertex_weights count="3"><input semantic="JOINT" source="#jointnames" offset="0"/><input semantic="WEIGHT" source="#weights" offset="1"/><vcount>1 1 1</vcount><v>0 0 0 0 1 2</v></vertex_weights>
</skin></controller></library_controllers>
<library_animations>
<animation id="a0">
<source id="a0-time"><float_array id="a0-time-a" count="$Samples">$time</float_array><technique_common><accessor source="#a0-time-a" count="$Samples" stride="1"/></technique_common></source>
<source id="a0-mat"><float_array id="a0-mat-a" count="$frames">$($root -join ' ')</float_array><technique_common><accessor source="#a0-mat-a" count="$Samples" stride="16"/></technique_common></source>
<source id="a0-int"><Name_array id="a0-int-a" count="$Samples">$linear</Name_array><technique_common><accessor source="#a0-int-a" count="$Samples" stride="1"/></technique_common></source>
<sampler id="a0-sampler"><input semantic="INPUT" source="#a0-time"/><input semantic="OUTPUT" source="#a0-mat"/><input semantic="INTERPOLATION" source="#a0-int"/></sampler>
<channel source="#a0-sampler" target="joint0/transform"/>
</animation>
<animation id="a1">
<source id="a1-time"><float_array id="a1-time-a" count="$Samples">$time</float_array><technique_common><accessor source="#a1-time-a" count="$Samples" stride="1"/></technique_common></source>
<source id="a1-mat"><float_array id="a1-mat-a" count="$frames">$($child -join ' ')</float_array><technique_common><accessor source="#a1-mat-a" count="$Samples" stride="16"/></technique_common></source>
<source id="a1-int"><Name_array id="a1-int-a" count="$Samples">$linear</Name_array><technique_common><accessor source="#a1-int-a" count="$Samples" stride="1"/></technique_common></source>
<sampler id="a1-sampler"><input semantic="INPUT" source="#a1-time"/><input semantic="OUTPUT" source="#a1-mat"/><input semantic="INTERPOLATION" source="#a1-int"/></sampler>
<channel source="#a1-sampler" target="joint1/transform"/>
</animation>
</library_animations>
<library_animation_clips>
<animation_clip id="anim0" name="skillA" end="$end"><instance_animation url="#a0"/></animation_clip>
<animation_clip id="anim1" name="skillB" end="$end"><instance_animation url="#a1"/></animation_clip>
</library_animation_clips>
<library_visual_scenes><visual_scene id="scene0" name="unit">
<node id="node"><matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix>
<instance_controller url="#controller0"><bind_material><technique_common><instance_material symbol="m" target="#material0"/></technique_common></bind_material></instance_controller>
</node>
<node id="joint0"><matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix>
<node id="joint1"><matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix></node>
</node>
</visual_scene></library_visual_scenes>
<scene><instance_visual_scene url="#scene0"/></scene>
</COLLADA>
"@
}
function PosedPoints([string]$Text,[int]$Clip,[double]$Seconds,[bool]$Smooth=$true){
    $mesh=[DqixModelGeometry]::Read((Fixture ('posed-'+$Clip+'-'+$Seconds+'-'+$Smooth) $Text),$token)
    [DqixModelSkin]::Pose($mesh,$Clip,$Seconds,$Smooth)
    return $mesh.Parts[0].Positions
}
function PointsMatch($Points,[double[]]$Expected){
    if($Points.Count*3 -ne $Expected.Count){return $false}
    for($i=0;$i -lt $Points.Count;$i++){
        if([Math]::Abs($Points[$i].X-$Expected[$i*3]) -ge 1e-9 -or [Math]::Abs($Points[$i].Y-$Expected[$i*3+1]) -ge 1e-9 -or
            [Math]::Abs($Points[$i].Z-$Expected[$i*3+2]) -ge 1e-9){return $false}
    }
    return $true
}
function MaxPointDelta($A,$B){
    $max=0.0
    for($i=0;$i -lt $A.Count;$i++){
        $dx=$A[$i].X-$B[$i].X;$dy=$A[$i].Y-$B[$i].Y;$dz=$A[$i].Z-$B[$i].Z
        $d=[Math]::Sqrt($dx*$dx+$dy*$dy+$dz*$dz)
        if($d -gt $max){$max=$d}
    }
    return $max
}
function CloneContext($Original,[bool]$Records){
    $clone=[DqixModelContext]::new()
    foreach($field in $clone.GetType().GetFields()){
        if($field.FieldType -eq [string]){$field.SetValue($clone,$field.GetValue($Original))}
    }
    foreach($name in @('WithheldAnimations','WithheldModels')){
        $field=$clone.GetType().GetField($name)
        $field.SetValue($clone,$field.GetValue($Original))
    }
    foreach($member in $Original.Animations){$clone.Animations.Add($member)}
    if($Records){
        $target=Field $clone 'Records'
        foreach($record in (Field $Original 'Records')){
            # DqixRow enumerates key/value pairs, so Select-Object * would pipe its entries as an
            # Object[]; copy the resolved values explicitly instead.
            $copy=New-Object 'Dqix.Data.DqixRow'
            foreach($pair in $record.Resolve()){$copy.Add($pair.Key,$pair.Value)}
            $target.Add([DqixCatalogRow]::new($copy))
        }
    }
    return $clone
}
function Context([string]$Pattern,[bool]$Admitted=$true){
    $matches=@($index.Contexts|Where-Object {$_.Source -match $Pattern -and (!$Admitted -or $_.AssetIds.Count -gt 0)})
    Assert "Unique explicit context: $Pattern" ($matches.Count -eq 1)
    return $matches[0]
}
function Preview($Context){
    $browser.SelectContext($Context.Id)
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} $Context.Source
    if($browser.LastError){throw "Model source $($Context.Source) unavailable: $($browser.LastError)"}
    Assert "Embedded model loads: $($Context.Source)" ($null -ne $browser.CurrentResult -and !$browser.LastError)
    return $browser.CurrentResult
}
function MaterialProof($Context,$Result,[int]$MaterialIndex=-1){
    $native=[DqixTextureEvidence]::Read($Context.NativePath)
    $bindings=[DqixTextureEvidence]::ReadStaticMaterialBindings($Context.NativePath)
    $original=[DqixModelGeometry]::Read((Get-ChildItem "$($Result.CacheDirectory)\converted" -Filter '*.dae').FullName,$token)
    foreach($part in $Result.Mesh.Parts){
        if(!$part.TexturePath -or ($MaterialIndex -ge 0 -and $part.MaterialIndex -ne $MaterialIndex)){continue}
        $pair=@($bindings|Where-Object MaterialIndex -EQ $part.MaterialIndex)[0]
        $rows=@($library.ById[$part.AssetId].Occurrences|Where-Object {
            [DqixViewerLibrary]::Field($_,'OriginalId') -ceq $Context.OriginalId -and
            [DqixViewerLibrary]::Field($_,'Source') -ceq $Context.Source
        })
        $matches=@($rows|Where-Object {
            $m=[DqixViewerLibrary]::Field($_,'ReplacementMetadata')|ConvertFrom-Json
            # A DS direct-colour (format 7) material references its texture with no palette-list entry, so its raw
            # palette name is legitimately absent on both sides and the serializer omits that null field entirely,
            # which strict mode reports as a missing property. Every palette-bearing material still compares the
            # exact base64 palette name.
            $paletteName=$null
            if($m.PSObject.Properties['PaletteNameBytes']){$paletteName=$m.PaletteNameBytes}
            $textureNamed=$m.TextureNameBytes -ceq [Convert]::ToBase64String($pair.TextureNameBytes)
            $paletteNamed=if($null -eq $pair.PaletteNameBytes){!$paletteName}else{$paletteName -ceq [Convert]::ToBase64String($pair.PaletteNameBytes)}
            $textureNamed -and $paletteNamed
        })
        Assert "Exact source/material raw-byte association $($Context.OriginalId)/$($part.MaterialIndex)" ($matches.Count -eq 1)
        $m=[DqixViewerLibrary]::Field($matches[0],'ReplacementMetadata')|ConvertFrom-Json
        Assert 'Material metadata retains exact native/source SHA256' ($m.DecodedSHA256 -ieq $Context.NativeSHA256 -and $m.SourceSHA256 -ieq $Context.SourceSHA256)
        $tex=@($native.Textures|Where-Object {[DqixTextureEvidence]::RawNameEquals($_.NameBytes,$pair.TextureNameBytes)})[0]
        # A DS direct-colour (format 7) material names no palette, so no native palette matches its absent raw name;
        # strict mode rejects indexing that empty match list, so keep the palette absent exactly as the production
        # binding does and let Decode read the palette-free direct-colour texels.
        $pal=$null
        if($pair.PaletteNameBytes){$pal=@($native.Palettes|Where-Object {[DqixTextureEvidence]::RawNameEquals($_.NameBytes,$pair.PaletteNameBytes)})[0]}
        $decoded=[DqixTextureEvidence]::Decode($tex,$pal)
        $canonical=$library.ReadNative($library.ById[$part.AssetId])
        $atlas=[Drawing.Bitmap]::new($part.TexturePath)
        try{
            Assert 'Native decoded RGBA equals canonical pixels (including alpha)' (PixelsEqual $decoded $canonical)
            $raw=@($original.Parts|Where-Object MaterialIndex -EQ $part.MaterialIndex)[0]
            $bytes=[IO.File]::ReadAllBytes($Context.NativePath)
            $addressMethod=[DqixModelResources].GetMethod('MaterialAddresses',[Reflection.BindingFlags]'Static,NonPublic')
            $addresses=$addressMethod.Invoke($null,[object[]]@($bytes,$bindings))
            $a=$addresses[$part.MaterialIndex]
            # Production samples the atlas in the space the material's own addressing transform maps the geometry into,
            # so the independently re-derived domain must apply that same scale/offset before the tile count is compared.
            $minU=0.0;$maxU=1.0;$minV=0.0;$maxV=1.0
            foreach($i in $raw.Indices){
                $tU=$raw.UV[$i].X*$a.UMultiplier+$a.UOffset;$tV=$raw.UV[$i].Y*$a.VMultiplier+$a.VOffset
                $minU=[Math]::Min($minU,$tU);$maxU=[Math]::Max($maxU,$tU)
                $minV=[Math]::Min($minV,$tV);$maxV=[Math]::Max($maxV,$tV)
            }
            $lowU=[int][Math]::Floor($minU);$lowV=[int][Math]::Floor($minV)
            $width=([int][Math]::Ceiling($maxU)-$lowU)*$decoded.Width+2
            $height=([int][Math]::Ceiling($maxV)-$lowV)*$decoded.Height+2
            Assert "Native addressing atlas dimensions independently match UV domain $($Context.OriginalId)/$($part.MaterialIndex) [atlas $($atlas.Width)x$($atlas.Height) domain ${width}x${height}]" ($atlas.Width -eq $width -and $atlas.Height -eq $height)
            $equal=$true
            for($y=0;$y -lt $atlas.Height;$y++){for($x=0;$x -lt $atlas.Width;$x++){
                $sx=$x+$lowU*$decoded.Width-1;$sy=$y+$lowV*$decoded.Height-1
                # Independent integer implementation; does not call AddressTexel.
                $coords=@($sx,$sy);$dims=@($decoded.Width,$decoded.Height)
                $repeats=@($a.RepeatS,$a.RepeatT);$mirrors=@($a.MirrorS,$a.MirrorT)
                for($axis=0;$axis -lt 2;$axis++){
                    $d=$dims[$axis];$v=$coords[$axis]
                    if(!$repeats[$axis]){$v=[Math]::Max(0,[Math]::Min($d-1,$v))}
                    else{
                        $period=$d;if($mirrors[$axis]){$period=2*$d}
                        $v=$v%$period;if($v -lt 0){$v+=$period}
                        if($v -ge $d){$v=$period-1-$v}
                    }
                    $coords[$axis]=$v
                }
                if($atlas.GetPixel($x,$y).ToArgb() -ne $decoded.GetPixel($coords[0],$coords[1]).ToArgb()){$equal=$false;break}
            };if(!$equal){break}}
            Assert "Every derived RGBA texel matches native $($a.S)/$($a.T) sampling" $equal
            Assert 'Atlas hash binds the exact image displayed by WPF' ([DqixModelResources]::Hash($part.TexturePath,$token) -ceq $part.TextureSHA256)
        }finally{$decoded.Dispose();$canonical.Dispose();$atlas.Dispose()}
    }
}
try{
    $checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw|ConvertFrom-Json
    Remember ([IO.Path]::GetFullPath($CheckpointPath))
    foreach($m in $checkpoint.Manifests){Remember (Join-Path $checkpoint.ManifestDirectory $m.Name)}
    foreach($p in @('texture-export-status.json','dqix-language-evidence.json','dqix-sprite-layout-evidence.json')){Remember (Join-Path (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') $p)}
    foreach($p in @(Get-ChildItem "$PSScriptRoot\..\VIEWER_USER_DATA\selections" -File -Recurse -ErrorAction SilentlyContinue)){Remember $p.FullName}
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory "$run\startup-cache" -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
    # The model cache and the saved-selection store are both guarded against escaping the checkpoint
    # workspace. When the run folder sits outside the prepared build (it usually does) both move to a
    # fresh folder inside that build and are removed with the rest of the run.
    $scratchRoot="$run"
    if($checkpoint.DataWorkspace){$scratchRoot=Join-Path $checkpoint.DataWorkspace ('VIEWER_USER_DATA\model-preview-'+[guid]::NewGuid().ToString('N'))}
    $library=$startup.Library;$library.ModelOptions.CacheDirectory="$scratchRoot\model-cache"
    # The counts are the checkpoint's own declaration, not one build's constants: the library must
    # load exactly what the checkpoint it was given says it holds.
    $declaredAssets=[int]$checkpoint.CanonicalAssets; $declaredOccurrences=[int]$checkpoint.Occurrences
    Assert 'Full compact catalog exact asset/occurrence counts' ($declaredAssets -gt 0 -and $declaredOccurrences -gt 0 -and $library.Items.Count -eq $declaredAssets -and $library.OccurrenceCount -eq $declaredOccurrences -and $library.Catalog)
    Assert 'No eager PSObject assets/occurrences storage' (!$library.GetType().GetFields([Reflection.BindingFlags]'Instance,NonPublic,Public').Where({$_.FieldType -eq [Management.Automation.PSObject[]]}).Count)
    $resources=[DqixModelResources]::new($library,$library.ModelOptions)
    [Windows.Forms.Application]::EnableVisualStyles()
    # The viewer guards its saved-selection directory against escaping the workspace, so when the run folder
    # sits outside the prepared build the selections go to a fresh folder inside the checkpoint workspace and
    # are removed with the rest of the run.
    $selectionsRoot="$scratchRoot\selections"
    $viewer=[DqixTextureViewer]::new($library,$selectionsRoot);$viewer.SuppressErrorDialogs=$true
    $viewer.AttachMaps($startup.Maps)
    $viewer.Show()
    Pump {$viewer.ActiveSection -eq 'All Files' -or $viewer.InspectorReady} 'startup section'
    $viewer.NavigateTo('Textures')
    Pump {$viewer.InspectorReady} 'native inspector'
    Assert 'Model tab is lazy: no browser before explicit activation' ($null -eq $viewer.ModelBrowser)
    $viewer.OpenModels();$browser=$viewer.ModelBrowser
    # The index is built on a worker: waiting for idle workers alone can return in the gap before the
    # worker registers. Wait for the index itself, then for the workers to settle.
    Pump {$browser.IndexReady} 'production source index' 360
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'production source index workers'
    Assert 'Production model index is available before individual preview certification' $browser.IndexReady
    $index=$browser.Index
    Assert 'Model index excludes contexts without a native hash and file inside the workspace' (@($index.Contexts | Where-Object { [string]::IsNullOrWhiteSpace($_.NativeSHA256) -or [string]::IsNullOrWhiteSpace($_.NativePath) -or !(Test-Path -LiteralPath $_.NativePath -PathType Leaf) }).Count -eq 0)
    # The saved index must be reused by a second Open with the same options; a rebuild would
    # rewrite the .idx file and report "rebuilt" instead of "from the saved index".
    $modelCachePath=[DqixModelIndexCache]::PathFor($library.ModelOptions)
    Assert 'Production model index saved its cache artefact' (Test-Path -LiteralPath $modelCachePath -PathType Leaf)
    $modelCacheHash=(Get-FileHash -LiteralPath $modelCachePath -Algorithm SHA256).Hash
    $modelCacheTicks=[IO.File]::GetLastWriteTimeUtc($modelCachePath).Ticks
    $cacheNote=$null; $cacheClock=[Diagnostics.Stopwatch]::StartNew()
    $cacheIndex=[DqixModelIndexCache]::Open($resources,$library,$library.ModelOptions,$token,$null,[ref]$cacheNote)
    $cacheClock.Stop()
    Assert 'A second model-index Open reuses the saved index without rebuilding' ($cacheNote.FromCache -and $cacheNote.Detail -match 'from the saved index' -and $cacheIndex.Contexts.Count -eq $index.Contexts.Count -and (Get-FileHash -LiteralPath $modelCachePath -Algorithm SHA256).Hash -ceq $modelCacheHash -and [IO.File]::GetLastWriteTimeUtc($modelCachePath).Ticks -eq $modelCacheTicks)
    $index.Contexts|Select-Object Id,OriginalId,Source,IndexError,@{n='Assets';e={$_.AssetIds.Count}}|Export-Csv "$run\contexts.csv" -NoTypeInformation -Encoding UTF8
    Assert 'Indexed contexts have unique stable IDs' (@($index.Contexts|Group-Object Id|Where-Object Count -GT 1).Count -eq 0)

    # A model file opened from outside the library (a catalog member) still previews, with no library pick.
    $loosePath = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000006\files\ev999990400.nsbmd'
    if (Test-Path -LiteralPath $loosePath) {
        $looseId = $browser.OpenLooseModel($loosePath)
        # Show() in a headless run does not always make the form the active window, so the panel's own
        # selection-driven preview can stay unstarted. Start it exactly the way the panel does.
        if ($null -eq $browser.CurrentContext -and !$browser.IsBusy) { $browser.StartPreview($false) }
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'opened loose model'
        Write-Host "Opened model: id=$looseId context=$(if($browser.CurrentContext){$browser.CurrentContext.Id}else{'<none>'}) result=$(if($browser.CurrentResult){'present'}else{'<none>'}) status=$($browser.StatusText) error=$($browser.LastError)"
        # The context ID is the same identity hash an indexed context carries, so the normal verification
        # runs on the opened copy; the file name travels in Source instead.
        Assert 'An opened model file becomes its own context and is previewed' ($looseId -match '^[0-9a-f]{64}$' -and $null -ne $browser.CurrentContext -and $browser.CurrentContext.Id -eq $looseId -and $browser.CurrentContext.Source -match 'ev999990400\.nsbmd' -and $null -ne $browser.CurrentResult -and $browser.CurrentResult.Mesh.Triangles -gt 0)
        Assert 'Opening the same file twice reuses its context' (($browser.OpenLooseModel($loosePath)) -eq $looseId)
    } else { Write-Host 'SKIPPED: no TEXTURE_EFFECTS model fixture for the opened-file check.' }
    Assert 'Index groups bounded metadata resolutions instead of full occurrence materialization' ($index.MetadataRowsResolved -lt $index.AdmittedOccurrenceRows)
    Write-Host "Model index: $($index.Contexts.Count) contexts, $($index.AdmittedOccurrenceRows) admitted rows, $($index.MetadataRowsResolved) resolved groups, $($index.InventoryRows) inventory rows"
    $representatives=@(
        @{Role='NPC';Pattern='np028a\.nsbmd$'},
        @{Role='complete-enemy';Pattern=' > z001a\.mon >'},
        @{Role='object';Pattern=' > kanoke\.nsbmd$'},
        @{Role='wolf';Pattern='ms_ookami_01\.chr > s108\.nsbmd$'}
    )
    $firstContext=$null;$firstResult=$null
    $thumbnailLoads=[Collections.Generic.List[object]]::new()
    foreach($sample in $representatives){
        $c=Context $sample.Pattern
        Remember $c.SourcePath;Remember $c.NativePath
        $thumbClock=[Diagnostics.Stopwatch]::StartNew()
        $thumbResult=$resources.LoadThumbnail($c,$token,$null)
        $thumbColdMs=$thumbClock.Elapsed.TotalMilliseconds
        $thumbClock.Restart()
        $thumbWarm=$resources.LoadThumbnail($c,$token,$null)
        $thumbWarmMs=$thumbClock.Elapsed.TotalMilliseconds
        Assert "$($sample.Role) thumbnail load omits attached clips" ($thumbResult.AttachedAnimations -eq 0 -and $thumbResult.Mesh.Clips.Count -eq 0)
        Assert "$($sample.Role) thumbnail conversion is reused" ($thumbWarm.CacheHit -and $thumbWarm.CacheKey -eq $thumbResult.CacheKey)
        $result=Preview $c
        Assert "$($sample.Role) thumbnail preserves full rest geometry and bindings" ($thumbResult.Mesh.Triangles -eq $result.Mesh.Triangles -and $thumbResult.TexturedMaterials -eq $result.TexturedMaterials)
        if($c.Animations.Count -gt 0){
            Assert "$($sample.Role) thumbnail conversion cannot hide interactive clips" ($thumbResult.CacheKey -ne $result.CacheKey -and $result.AttachedAnimations -eq $c.Animations.Count)
        }
        $thumbnailLoads.Add([pscustomobject]@{Role=$sample.Role;ColdLoadMs=$thumbColdMs;WarmLoadMs=$thumbWarmMs;SkippedAnimations=$c.Animations.Count})
        $thumbnailLoads | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'thumbnail-load-times.json') -Encoding UTF8
        Assert "$($sample.Role) is real nonempty production geometry" ($result.Mesh.Vertices -gt 0 -and $result.Mesh.Triangles -gt 0)
        Assert "$($sample.Role) uses complete verified native texture bindings" ($result.TexturedMaterials -eq $result.Mesh.Parts.Count)
        MaterialProof $c $result
        foreach($part in $result.Mesh.Parts){$null=$exportIds.Add($part.AssetId)}
        $capture=$browser.CapturePreview($sample.Role+'.png')
        $renderedMaterials=$browser.SceneMaterialCount;$renderedTriangles=$browser.SceneTriangleCount
        Assert "$($sample.Role) embedded renderer actually contains all model triangles" ($renderedMaterials -eq $result.Mesh.Parts.Count -and $renderedTriangles -eq $result.Mesh.Triangles)
        $image=[Drawing.Bitmap]::new($capture);$foreground=0
        try{for($y=80;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
            $p=$image.GetPixel($x,$y);if($p.R -ne 28 -or $p.G -ne 32 -or $p.B -ne 42){$foreground++}
        }}}finally{$image.Dispose()}
        Assert "$($sample.Role) capture contains meaningful rendered foreground" ($foreground -gt 100)
        Assert 'UI displays exact context/native/source/converter provenance and limitations' ($browser.ProvenanceText.Contains($c.Id) -and $browser.ProvenanceText.Contains($c.SourceSHA256) -and $browser.ProvenanceText.Contains($c.NativeSHA256) -and $browser.ProvenanceText.Contains([DqixModelResources]::ConverterSHA256) -and $browser.ProvenanceText.Contains('Nonunit skinning is unavailable'))
        [IO.File]::WriteAllText((Join-Path $run ($sample.Role+'-provenance.txt')),$result.Provenance)
        $models.Add([pscustomobject]@{Role=$sample.Role;Context=$c.Id;Source=$c.Source;OriginalId=$c.OriginalId;SourceSHA256=$c.SourceSHA256;NativeSHA256=$c.NativeSHA256;Vertices=$result.Mesh.Vertices;Triangles=$result.Mesh.Triangles;RenderedTriangles=$renderedTriangles;Materials=$result.Mesh.Parts.Count;TexturedMaterials=$result.TexturedMaterials;Joints=$result.Mesh.Joints;BindResidual=$result.Mesh.BindResidual;NonplanarQuads=$result.Mesh.NonplanarQuads;ForegroundPixels=$foreground;Capture=$capture;Cache=$result.CacheDirectory;CacheKey=$result.CacheKey})
        if(!$firstContext){$firstContext=$c;$firstResult=$result}
    }
    # The game-rule fallback assertions below clone np028a and clear its records. If np028a ever gained a
    # native flat material it would render its native grey instead of pink and invalidate those expectations.
    Assert "Missing-row fallback model has zero native flat materials [flat=$($firstResult.FlatColorMaterials)]" ($firstResult.FlatColorMaterials -eq 0 -and @($firstResult.Mesh.Parts|Where-Object HasFlatColor).Count -eq 0)
    # A model unwrapped from a same-container archive (.chr NARC / LZ10 member) keeps its TEX0 palette inside the
    # decoded member, so the admitted palette hash is the native member hash while the declared source hash is the
    # container's. Both must bind, because the palette's decoded bytes are independently hashed against that member.
    $containerBound=Context 'btarc\.nsarc > eb0321\.chr > eb0321\.nsbmd$'
    Assert 'Container-unwrapped source hash differs from its decoded native member hash' ($containerBound.SourceSHA256 -cne $containerBound.NativeSHA256)
    $containerResult=Preview $containerBound
    Assert 'Container-unwrapped model resolves its own TEX0 palette for every material' ($containerResult.TexturedMaterials -eq $containerResult.Mesh.Parts.Count -and $containerResult.TexturedMaterials -gt 0)
    MaterialProof $containerBound $containerResult
    # A DS direct-colour (format 7) texture stores its RGB555 colour in the texel itself and legitimately has no
    # palette, so its material references the texture with no palette-list entry. That single admitted absent-palette
    # row must still bind (the exactly-one rule is unchanged), so the model is fully textured rather than pink.
    $directColour=Context 'ex1000\.chr > ex1000\.nsbmd$'
    Remember $directColour.SourcePath;Remember $directColour.NativePath
    $directColourResult=Preview $directColour
    $directPart=@($directColourResult.Mesh.Parts|Where-Object MaterialIndex -EQ 0)
    Assert 'Direct-colour (format 7) palette-less material binds its exact admitted row' ($directPart.Count -eq 1 -and $directPart[0].TexturePath)
    Assert 'Direct-colour model resolves every material, not just its palette-bearing ones' ($directColourResult.TexturedMaterials -eq $directColourResult.Mesh.Parts.Count -and $directColourResult.TexturedMaterials -gt 0)
    # Scoped to the palette-less material this change admits; the other materials of this effect context predate it.
    MaterialProof $directColour $directColourResult 0
    # A native material that references no texture at all (no texture-list entry, native width/height 0 and
    # TEXIMAGE_PARAM 0) carries a native diffuse colour. It must render as that flat colour instead of pink, while
    # TexturedMaterials keeps counting texture-bound parts only (existing assertions depend on that). This weapon
    # model's flat material is real visible geometry (pink-path-only models such as the em00xx effects carry
    # degenerate zero-area Scene_Material placeholders, whose flat colour cannot reach a pixel).
    $flatColour=Context 'p_w812\.nsbmd$'
    Remember $flatColour.SourcePath;Remember $flatColour.NativePath
    $flatResult=Preview $flatColour
    Assert "Flat-colour model is real production geometry with native flat materials [flat=$($flatResult.FlatColorMaterials) parts=$($flatResult.Mesh.Parts.Count)]" ($flatResult.Mesh.Vertices -gt 0 -and $flatResult.Mesh.Triangles -gt 0 -and $flatResult.FlatColorMaterials -ge 1)
    $flatParts=@($flatResult.Mesh.Parts|Where-Object HasFlatColor)
    Assert "Flat-colour part is flagged and counted exactly [flat=$($flatResult.FlatColorMaterials) flagged=$($flatParts.Count) parts=$($flatResult.Mesh.Parts.Count)]" ($flatParts.Count -eq $flatResult.FlatColorMaterials)
    Assert "Flat-colour accountant never exceeds rendered parts [textured=$($flatResult.TexturedMaterials) flat=$($flatResult.FlatColorMaterials) parts=$($flatResult.Mesh.Parts.Count)]" ($flatResult.TexturedMaterials + $flatResult.FlatColorMaterials -le $flatResult.Mesh.Parts.Count)
    if($flatParts.Count -eq $flatResult.Mesh.Parts.Count){
        Assert "Fully-flat model accounts every rendered part [flat=$($flatResult.FlatColorMaterials) parts=$($flatResult.Mesh.Parts.Count)]" ($flatResult.FlatColorMaterials -eq $flatResult.Mesh.Parts.Count)
    }
    $grey=$flatParts[0]
    Assert "Native flat material is neutral grey and opaque [RGB $($grey.FlatR),$($grey.FlatG),$($grey.FlatB) alpha=$($grey.NativeAlpha) double=$($grey.DoubleSided)]" ($grey.FlatR -eq $grey.FlatG -and $grey.FlatG -eq $grey.FlatB -and $grey.FlatR -eq 181 -and $grey.NativeAlpha -eq 31 -and !$grey.DoubleSided)
    Assert "Flat material keeps its truthful native reason and disposition [reason '$($grey.Reason)' disposition '$($grey.Disposition)']" ($grey.Reason -ceq 'material-has-no-texture-list-reference' -and $grey.Disposition -match 'flat material colour')
    Assert "Flat result disposition records the native flat wording [disposition '$($flatResult.Disposition)']" ($flatResult.Disposition -match 'flat material colour')
    Assert "Flat-material provenance records the native colour word and no DS equivalence claim [$( @($flatResult.Provenance -split "`n" | Where-Object {$_ -match 'flat material colour'}).Count ) flat lines]" ($flatResult.Provenance.Contains('Native DIF_AMB') -and $flatResult.Provenance.Contains('no DS lighting/alpha/culling equivalence'))
    if($browser.GpuStatus -match '(?i)(GPU|software) drew:'){
        # Prove the flat colour reached the raster: no magenta-pink fallback pixels, and neutral grey pixels present.
        $shot=$browser.CapturePreview('flat-native-colour.png')
        $image=[Drawing.Bitmap]::new($shot);$pink=$false;$greyPixels=0
        try{for($y=0;$y -lt $image.Height;$y++){for($x=0;$x -lt $image.Width;$x++){
            $p=$image.GetPixel($x,$y)
            if($p.R -gt 120 -and $p.R -gt $p.B -and $p.B -gt $p.G){$pink=$true}
            if([Math]::Abs($p.R-$p.G) -lt 8 -and [Math]::Abs($p.G-$p.B) -lt 8 -and $p.R -gt 140){$greyPixels++}
        }}}finally{$image.Dispose()}
        Assert "Flat-colour model raster has no pink fallback and neutral grey pixels [grey=$greyPixels pink=$pink]" (!$pink -and $greyPixels -gt 0)
    }else{
        $vp=Field $browser 'viewport';$nativeGrey=$false
        foreach($g in @($vp.Children[0].Content.Children|Where-Object {$_ -is [Windows.Media.Media3D.GeometryModel3D]})){
            $brush=$g.Material.Brush
            if($brush -is [Windows.Media.SolidColorBrush] -and $brush.Color.R -eq 181 -and $brush.Color.G -eq 181 -and $brush.Color.B -eq 181){$nativeGrey=$true}
        }
        Assert 'Native flat material renders as a neutral grey solid-colour brush in the retained WPF path' $nativeGrey
    }
    $plain=Context ' > kanoke\.nsbmd$'
    $plainResult=Preview $plain
    Assert 'Non-animated object context attaches and withholds no same-container clips' ($plain.Animations.Count -eq 0 -and $plain.WithheldAnimations -eq 0 -and $plain.WithheldModels -eq 0)
    Assert 'Non-animated object preview has no clips and no animation assignment' ($plainResult.Mesh.Clips.Count -eq 0 -and $plainResult.AttachedAnimations -eq 0 -and $plainResult.AnimationDisposition -ceq 'none')
    $null=Preview $firstContext
    $animCombo=$browser.Controls.Find('AnimationClip',$true)[0]
    Assert 'First animation clip is selected by default after loading an animated model' ($null -ne $animCombo -and $animCombo.Items.Count -ge 2 -and $animCombo.SelectedIndex -eq 1 -and [int](Field $browser 'clipIndex') -eq 0 -and $animCombo.AccessibleDescription.Contains('first animation clip is the default'))
    $browser.ClearClip()
    $staticCapture=$browser.CaptureFrame(($firstContext.Id+'.png'),[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight)
    $staticHash=(Get-FileHash -LiteralPath $staticCapture).Hash
    $member=$firstContext.Animations[0]
    $clip=$firstResult.Mesh.Clips[0]
    Assert 'Animated NPC attaches exactly one same-container skeletal member' ($firstContext.Animations.Count -eq 1 -and $firstContext.WithheldAnimations -eq 0)
    Assert 'Attached animation member is a real NSBCA leaf with a valid hash' ($member.Name -match '\.nsbca$' -and $member.Bytes -gt 0 -and $member.SHA256 -match '^[0-9a-f]{64}$' -and (Test-Path -LiteralPath $member.Path -PathType Leaf))
    Assert 'Animated NPC result exposes one attached poseable clip' ($firstResult.AttachedAnimations -eq 1 -and $firstResult.Mesh.Clips.Count -eq 1 -and [DqixModelSkin]::Supported($firstResult.Mesh))
    # The disposition names every animation kind it counted. On the real checkpoint the representative NPC
    # carries one NSBCA and no material, colour or pattern animation, so the exact text is the one below;
    # the count word is "skeletal, N material, N colour, N pattern", not the older "N clip(s)".
    Assert "Animation disposition records same-container source binding [disposition '$($firstResult.AnimationDisposition)']" ($firstResult.AnimationDisposition -ceq 'same-container-source-bound: 1 skeletal, 0 material, 0 colour, 0 pattern')
    Assert 'Animation provenance marks same-container evidence and names the member and clip' ($firstResult.Provenance.Contains('same-container evidence only') -and $firstResult.Provenance.Contains('not certified game-time assignment') -and $firstResult.Provenance.Contains($member.SHA256) -and $firstResult.Provenance.Contains($clip.Name))
    Assert 'Attached clip starts at zero and keeps the 60 Hz source cadence' ($clip.Tracks[0].Times[0] -eq 0 -and [Math]::Abs(1.0/($clip.Tracks[0].Times[1]-$clip.Tracks[0].Times[0])-60.0) -lt 1e-9 -and $clip.Duration -gt 0)
    Assert 'Browser exposes exactly the one attached same-container clip' ($browser.Clips.Count -eq 1 -and $browser.StatusText.Contains('same-container clip'))
    Assert 'SelectClip selects the attached clip at rest' ($browser.SelectClip($clip.Name) -and $browser.AnimationFrame -eq 0 -and $browser.AnimationTime -eq 0)
    $zeroA=$browser.CaptureFrameAt('anim-0-a.png',[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,0.0)
    $zeroB=$browser.CaptureFrameAt('anim-0-b.png',[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,0.0)
    Assert 'Clip capture at time zero is byte-deterministic' ((Get-FileHash -LiteralPath $zeroA).Hash -ceq (Get-FileHash -LiteralPath $zeroB).Hash)
    $midA=$browser.CaptureFrameAt('anim-mid-a.png',[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,($clip.Duration/2.0))
    Assert 'Mid-clip capture moves pixels away from the zero capture' ((Get-FileHash -LiteralPath $midA).Hash -cne (Get-FileHash -LiteralPath $zeroA).Hash)
    $midB=$browser.CaptureFrameAt('anim-mid-b.png',[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight,($clip.Duration/2.0))
    Assert 'Mid-clip capture repeats byte-identically' ((Get-FileHash -LiteralPath $midB).Hash -ceq (Get-FileHash -LiteralPath $midA).Hash)
    $browser.ShowAnimationFrame(10)
    Assert 'Advanced frame stepper poses the exact requested source frame' ($browser.AnimationFrame -eq 10 -and [Math]::Abs($browser.AnimationTime-10.0/60.0) -lt 1e-9)
    $browser.PlayAnimation($clip.Name)
    Assert 'PlayAnimation starts the selected clip' ($browser.IsAnimating)
    $browser.PauseAnimation()
    Assert 'PauseAnimation stops playback and retains the shown frame' (!$browser.IsAnimating -and $browser.AnimationFrame -eq 10)
    $browser.ClearClip()
    Assert 'ClearClip returns to the static rest pose' ($browser.AnimationFrame -eq 0 -and !$browser.IsAnimating)
    $restCapture=$browser.CaptureFrame(($firstContext.Id+'.png'),[DqixModelBrowser]::ScreenWidth,[DqixModelBrowser]::ScreenHeight)
    Assert 'Rest capture after clip playback is byte-identical to the static baseline' ((Get-FileHash -LiteralPath $restCapture).Hash -ceq $staticHash)
    $position=$browser.CameraPosition;$browser.Orbit(0.3,0.2)
    Assert 'Orbit changes the actual embedded camera' ($browser.CameraPosition -ne $position)
    $position=$browser.CameraPosition;$browser.Zoom(0.8)
    Assert 'Zoom changes the actual embedded camera' ($browser.CameraPosition -ne $position)
    $browser.ResetCamera();$position=$browser.CameraPosition;$browser.Orbit(0.6,-0.4);$browser.ResetCamera()
    Assert 'Reset restores deterministic finite fit camera' ($browser.CameraPosition -eq $position -and ![double]::IsNaN($position.X))
    $browser.Fit();Assert 'Fit retains deterministic camera' ($browser.CameraPosition -eq $position)
    $hit=$resources.Load($firstContext,$false,$token,$null)
    Assert 'Second exact load is a verified cache hit' ($hit.CacheHit -and $hit.CacheKey -ceq $firstResult.CacheKey -and $hit.Mesh.Triangles -eq $firstResult.Mesh.Triangles)
    $timestampHookField=[DqixModelResources].GetField('CacheTimestampForTest',[Reflection.BindingFlags]'Static,NonPublic')
    [DqixInjectedCacheTimestampHook]::Calls=0
    $timestampHook=[Delegate]::CreateDelegate([Action[string]],[DqixInjectedCacheTimestampHook].GetMethod('Fail'))
    $timestampHookField.SetValue($null,$timestampHook)
    try{$timestampFallback=$resources.Load($firstContext,$false,$token,$null)}finally{$timestampHookField.SetValue($null,$null)}
    Assert 'A locked cache-entry timestamp retries then preserves a valid cache hit' ($timestampFallback.CacheHit -and [DqixInjectedCacheTimestampHook]::Calls -eq 3)
    $dae=(Get-ChildItem "$($hit.CacheDirectory)\converted" -Filter '*.dae').FullName
    $goodDae=[IO.File]::ReadAllText($dae)
    [IO.File]::AppendAllText($dae,' ')
    Reject 'Cache corruption rejects instead of silently displaying stale geometry' {$resources.Load($firstContext,$false,$token,$null)} 'cache changed'
    $rebuilt=$resources.Load($firstContext,$true,$token,$null)
    Assert 'Explicit rebuild regenerates corrupted derived cache' (!$rebuilt.CacheHit -and $rebuilt.Mesh.Triangles -eq $hit.Mesh.Triangles)
    [IO.File]::WriteAllText("$($rebuilt.CacheDirectory)\extra.txt",'unexpected')
    Reject 'Unexpected cache file rejects strictly' {$resources.Load($firstContext,$false,$token,$null)} 'Unexpected files'
    $rebuilt=$resources.Load($firstContext,$true,$token,$null)
    $receipt=Get-Content "$($rebuilt.CacheDirectory)\receipt.json" -Raw|ConvertFrom-Json
    $receipt.Key='changed';[IO.File]::WriteAllText("$($rebuilt.CacheDirectory)\receipt.json",($receipt|ConvertTo-Json -Depth 8))
    Reject 'Cache receipt context/key mismatch rejects' {$resources.Load($firstContext,$false,$token,$null)} 'receipt identity'
    $null=$resources.Load($firstContext,$true,$token,$null)
    $cachedAnimation=@(Get-ChildItem -LiteralPath $rebuilt.CacheDirectory -Filter 'anim-*.nsbca' -File)
    Assert 'Animated cache entry stages exactly one same-container member' ($cachedAnimation.Count -eq 1)
    [IO.File]::AppendAllText($cachedAnimation[0].FullName,' ')
    Reject 'Tampered staged same-container animation rejects as a changed cache file' {$resources.Load($firstContext,$false,$token,$null)} 'cache changed'
    $animRebuilt=$resources.Load($firstContext,$true,$token,$null)
    Assert 'Explicit rebuild regenerates the staged same-container member byte-for-byte' ((Get-FileHash -LiteralPath (Join-Path $animRebuilt.CacheDirectory 'anim-0.nsbca')).Hash -ieq $firstContext.Animations[0].SHA256)
    $animationTampered=CloneContext $firstContext $false
    $fakeAnimation=[DqixAnimationMember]::new()
    # The staged member must live inside the guarded workspace, otherwise the read is refused as an escape
    # before the hash check that this case exists to exercise.
    $fakeAnimation.Path=Join-Path $scratchRoot 'changed-animation.nsbca'
    $fakeAnimation.SHA256=$firstContext.Animations[0].SHA256
    $fakeAnimation.Name=$firstContext.Animations[0].Name
    $fakeAnimation.Bytes=$firstContext.Animations[0].Bytes
    $animationBytes=[IO.File]::ReadAllBytes($firstContext.Animations[0].Path)
    $animationBytes[0]=$animationBytes[0] -bxor 1
    [IO.File]::WriteAllBytes($fakeAnimation.Path,$animationBytes)
    $animationTampered.Animations[0]=$fakeAnimation
    $identity=[DqixModelResources].GetMethod('Identity',[Reflection.BindingFlags]'Static,NonPublic')
    $animationTampered.Id=$identity.Invoke($null,[object[]]@($animationTampered))
    Reject 'Changed same-container source animation member rejects' {$resources.Load($animationTampered,$false,$token,$null)} 'animation member changed'
    $old=$firstContext.Id;$firstContext.Id=('0'*64)
    try{Reject 'Mutated context identity rejects' {$resources.Load($firstContext,$false,$token,$null)} 'context identity'}finally{$firstContext.Id=$old}
    $old=$firstContext.SourceSHA256;$firstContext.SourceSHA256=('0'*64)
    try{Reject 'Mutated source hash/context rejects' {$resources.Load($firstContext,$false,$token,$null)} 'context identity|source hash'}finally{$firstContext.SourceSHA256=$old}
    $old=$firstContext.NativePath;$firstContext.NativePath=$models[1].Cache+'\source.nsbmd'
    try{Reject 'Wrong native member context rejects even for local cache file' {$resources.Load($firstContext,$false,$token,$null)} 'context identity'}finally{$firstContext.NativePath=$old}
    $old=$firstContext.InventorySHA256;$firstContext.InventorySHA256=('0'*64)
    try{Reject 'Changed inventory binding rejects' {$resources.Load($firstContext,$false,$token,$null)} 'inventory changed'}finally{$firstContext.InventorySHA256=$old}
    $poisoned=CloneContext $firstContext $true
    foreach($row in (Field $poisoned 'Records')){$row.Resolve().Source='a different same-filename source'}
    $p=$resources.Load($poisoned,$false,$token,$null)
    Assert 'Wrong occurrence source row cannot bind a canonical asset; the exact own TEX0 still previews' ($p.TexturedMaterials -eq $firstResult.TexturedMaterials -and @($p.Mesh.Parts|Where-Object AssetId).Count -eq 0 -and $p.Provenance.Contains("Bound from the model's own TEX0"))
    $poisoned=CloneContext $firstContext $true
    foreach($row in (Field $poisoned 'Records')){
        $m=$row.Resolve().ReplacementMetadata|ConvertFrom-Json
        $m|Add-Member -NotePropertyName WrapperChain -NotePropertyValue '|{"Type":"LZ10"}' -Force
        $row.Resolve().ReplacementMetadata=$m|ConvertTo-Json -Compress -Depth 8
    }
    $p=$resources.Load($poisoned,$false,$token,$null)
    Assert 'Wrong metadata wrapper provenance cannot bind a canonical asset; the exact own TEX0 still previews' ($p.TexturedMaterials -eq $firstResult.TexturedMaterials -and @($p.Mesh.Parts|Where-Object AssetId).Count -eq 0 -and $p.Provenance.Contains("Bound from the model's own TEX0"))
    $poisoned=CloneContext $firstContext $true
    $records=Field $poisoned 'Records';foreach($row in @($records.ToArray())){$records.Add($row)}
    $p=$resources.Load($poisoned,$false,$token,$null)
    Assert 'Duplicate source/material candidates never choose first match' ($p.TexturedMaterials -eq 0 -and $p.Provenance.Contains('Ambiguous admitted native binding'))
    $poisoned=CloneContext $firstContext $true
    foreach($row in (Field $poisoned 'Records')){
        $m=$row.Resolve().ReplacementMetadata|ConvertFrom-Json;$m.PixelOffset++
        $row.Resolve().ReplacementMetadata=$m|ConvertTo-Json -Compress -Depth 8
    }
    $p=$resources.Load($poisoned,$false,$token,$null)
    Assert 'Wrong native texture offsets reject rather than trust raw names' ($p.TexturedMaterials -eq 0)
    $asset=$library.ById[$firstResult.Mesh.Parts[0].AssetId];$oldPath=$asset.Path
    $different=Join-Path $run 'wrong-rgba.png';$bitmap=[Drawing.Bitmap]::new($oldPath)
    try{$bitmap.SetPixel(0,0,[Drawing.Color]::FromArgb($bitmap.GetPixel(0,0).ToArgb() -bxor 1));$bitmap.Save($different,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
    $asset.Path=$different
    try{
        $p=$resources.Load($firstContext,$false,$token,$null)
        Assert 'Changed canonical RGBA cannot become native material pixels' ($p.TexturedMaterials -lt $firstResult.TexturedMaterials -and $p.Provenance.Contains('visibly untextured'))
    }finally{$asset.Path=$oldPath}
    $wrongNative=CloneContext $firstContext $false
    # Same rule as the staged member above: a source outside the guarded workspace is refused as an
    # escape before the native hash check runs, so the changed copy lives inside it.
    $wrongNative.SourcePath=Join-Path $scratchRoot 'changed-original.nsbmd'
    $bytes=[IO.File]::ReadAllBytes($firstContext.SourcePath);$bytes[0]=$bytes[0] -bxor 1
    [IO.File]::WriteAllBytes($wrongNative.SourcePath,$bytes)
    $identity=[DqixModelResources].GetMethod('Identity',[Reflection.BindingFlags]'Static,NonPublic')
    $wrongNative.Id=$identity.Invoke($null,[object[]]@($wrongNative))
    Reject 'Actual changed original bytes fail native SHA256 verification' {$resources.Load($wrongNative,$false,$token,$null)} 'source hash changed'
    $oldHash=$library.ModelOptions.HelperHashes['DqixModelGeometry.cs'];$library.ModelOptions.HelperHashes['DqixModelGeometry.cs']='0'*64
    try{Reject 'Changed startup-bound helper hash requires restart' {$resources.Load($firstContext,$false,$token,$null)} 'helper changed'}finally{$library.ModelOptions.HelperHashes['DqixModelGeometry.cs']=$oldHash}
    Assert 'Actual converter executable is the fixed verified build' ((Get-FileHash "$PSScriptRoot\..\apicula-latest-windows\apicula.exe").Hash -ieq [DqixModelResources]::ConverterSHA256)
    # The prepared build stores every model decoded: the extraction and texture stages already replayed
    # the LZ10/NARC wrappers, so a context here names its native bytes and carries no chain (0 of 8,806
    # contexts have one). Prove that on the real enemy asset, then prove the wrapper guards reject bytes
    # they must not accept, using a real container from the same build.
    $enemy=Context ' > z001a\.mon >'
    Assert "Every indexed model in this build is decoded, with no pending wrapper replay [chain '$($enemy.WrapperChain)']" ([string]::IsNullOrEmpty($enemy.WrapperChain) -and $enemy.SourcePath -ceq $enemy.NativePath -and [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($enemy.SourcePath),0,4) -eq 'BMD0')
    $buildRoot=Split-Path (Split-Path $CheckpointPath -Parent) -Parent
    $mon=@(Get-ChildItem -LiteralPath (Join-Path $buildRoot 'TEXTURE_EXPORT\assets') -Filter 'z001a.mon' -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1)
    Assert "A real NARC container is present for the wrapper guards [$($mon.Count) file(s)]" ($mon.Count -eq 1 -and [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($mon[0].FullName),0,4) -eq 'NARC')
    $narcBytes=[IO.File]::ReadAllBytes($mon[0].FullName)
    Reject 'NARC member index outside the container rejects' {[DqixModelResources]::NarcMember($narcBytes,999999,0,16)} 'index/table'
    Reject 'Wrong NARC member offset rejects' {[DqixModelResources]::NarcMember($narcBytes,0,1,16)} 'identity/offset'
    $badNarc=[byte[]]$narcBytes.Clone();$badNarc[4]=$badNarc[4] -bxor 1
    Reject 'Wrong NARC byte order rejects' {[DqixModelResources]::NarcMember($badNarc,0,0,16)} 'NARC wrapper'
    Reject 'LZ10 wrapper guard rejects an already decoded model' {[DqixModelResources]::Lz10([IO.File]::ReadAllBytes($enemy.SourcePath),$token)} 'LZ10 wrapper'
    Reject 'Truncated LZ10 rejects' {[DqixModelResources]::Lz10([byte[]]@(0x10,5,0,0,0,1),$token)} 'truncated'
    $cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
    try{
        Reject 'Pre-cancelled index rejects without conversion' {$resources.BuildIndex($cancel.Token,$null)} 'cancel'
        Reject 'Pre-cancelled loader rejects without conversion' {$resources.Load($firstContext,$true,$cancel.Token,$null)} 'cancel'
        Reject 'Pre-cancelled strict DAE reader rejects' {[DqixModelGeometry]::Read($dae,$cancel.Token)} 'cancel'
    }finally{$cancel.Dispose()}
    $browser.SelectContext($firstContext.Id);$browser.StartPreview($true)
    $generation=$browser.Generation;$browser.CancelPending()
    Pump {$browser.ActiveWorkers -eq 0} 'cancelled worker drain'
    Assert 'Cancellation invalidates generation and clears scene/provenance' ($browser.Generation -gt $generation -and !$browser.IsBusy -and !$browser.CurrentResult -and !$browser.CurrentContext -and !$browser.ProvenanceText)
    # The cache lives under the workspace-scoped scratch root, not the run folder.
    Assert 'Cancelled conversions leave no pending cache directories' (@(Get-ChildItem "$scratchRoot\model-cache" -Directory -Filter 'pending-*' -ErrorAction SilentlyContinue).Count -eq 0)
    $browser.SelectContext($firstContext.Id)
    $wolf=Context 'ms_ookami_01\.chr > s108\.nsbmd$';$browser.SelectContext($wolf.Id)
    Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'stale result suppression'
    Assert 'Only the newest selected source is displayed' ($browser.CurrentContext.Id -ceq $wolf.Id -and $browser.CurrentResult.ContextId -ceq $wolf.Id -and $browser.ProvenanceText.Contains($wolf.NativeSHA256))
    $missing=CloneContext $firstContext $false
    $untextured=$resources.Load($missing,$false,$token,$null)
    Assert 'Missing admitted-binding row binds the exact own TEX0 by the game rule' ($untextured.Mesh.Triangles -gt 0 -and $untextured.TexturedMaterials -eq $untextured.Mesh.Parts.Count -and @($untextured.Mesh.Parts|Where-Object {!$_.TexturePath}).Count -eq 0 -and $untextured.Provenance.Contains("Bound from the model's own TEX0") -and @($untextured.Mesh.Parts|Where-Object AssetId).Count -eq 0)
    # A monster whose material names carry opaque 16-byte raw bytes still binds its own TEX0 by exact raw bytes.
    $opaque=Context ' > z017b\.mon > z017b\.cchr > decoded\.cchr > z017b\.nsbmd$' $false
    $opaqueResult=$resources.Load($opaque,$false,$token,$null)
    Assert 'Opaque 16-byte own TEX0 names bind by exact raw bytes' ($opaqueResult.Mesh.Triangles -gt 0 -and $opaqueResult.TexturedMaterials -eq $opaqueResult.Mesh.Parts.Count -and @($opaqueResult.Mesh.Parts|Where-Object {!$_.TexturePath}).Count -eq 0 -and $opaqueResult.Provenance.Contains("Bound from the model's own TEX0"))
    # A real model whose texture name no bank carries and no game chain picks stays pink and is reported.
    $exception=Context ' > T01M0001\.nsbmd > decoded\.nsbmd$' $false
    $untextured=$resources.Load($exception,$false,$token,$null)
    Assert 'Unresolvable texture name yields explicit untextured geometry, never guessed pixels' ($untextured.Mesh.Triangles -gt 0 -and $untextured.TexturedMaterials -eq 0 -and @($untextured.Mesh.Parts|Where-Object TexturePath).Count -eq 0 -and $untextured.Provenance.Contains('visibly untextured') -and $untextured.Provenance.Contains('Game-rule binding refused'))
    $originalRecords=Field $exception 'Records';[DqixCatalogRow[]]$savedRecords=$originalRecords.ToArray();$originalRecords.Clear()
    try{
        $displayed=Preview $exception
        Assert 'Actual UI labels missing original textures plainly and retains exact binding limitations in Details' ($displayed.TexturedMaterials -eq 0 -and $browser.ProvenanceText.Contains('visibly untextured') -and $browser.StatusText.Contains('Some textures unavailable') -and $browser.StatusText.Contains('no verified original texture'))
        if($browser.GpuStatus -match '(?i)(GPU|software) drew:'){
            $shot=$browser.CapturePreview('missing-native-binding.png')
            $image=[Drawing.Bitmap]::new($shot);$pink=$false
            try{for($y=0;$y -lt $image.Height -and !$pink;$y++){for($x=0;$x -lt $image.Width;$x++){
                $p=$image.GetPixel($x,$y);if($p.R -gt 120 -and $p.R -gt $p.B -and $p.B -gt $p.G){$pink=$true;break}
            }}}finally{$image.Dispose()}
            Assert 'Actual missing-binding geometry uses visibly pink material, never converter images' $pink
        }else{
            $vp=Field $browser 'viewport';$pink=$true
            foreach($g in @($vp.Children[0].Content.Children|Where-Object {$_ -is [Windows.Media.Media3D.GeometryModel3D]})){
                if($g.Material.Brush -isnot [Windows.Media.SolidColorBrush] -or $g.Material.Brush.Color.R -ne 230 -or $g.Material.Brush.Color.G -ne 65 -or $g.Material.Brush.Color.B -ne 175){$pink=$false}
            }
            Assert 'Actual missing-binding geometry uses visibly pink material, never converter images' $pink
            $null=$browser.CapturePreview('missing-native-binding.png')
        }
    }finally{$originalRecords.AddRange($savedRecords)}
    # The loader normalizes nonunit skin weights per vertex (up to 5 influences) instead of refusing them;
    # the refusal that remains is the degenerate zero or non-finite sum, which Test-DqixGeometryRecovery
    # proves on its own fixtures. Both real z000a contexts load, so the old refusal expectation is stale.
    $z000=Context ' > z000a\.mon >'
    Remember $z000.SourcePath;Remember $z000.NativePath
    $z000Result=$resources.Load($z000,$false,$token,$null)
    Assert "Real z000a loads with normalized skin weights [joints $($z000Result.Mesh.Joints) triangles $($z000Result.Mesh.Triangles)]" ($z000Result.Mesh.Triangles -gt 0 -and $z000Result.Mesh.Joints -gt 0 -and $z000Result.Provenance.Contains('Nonunit skin weights are normalized per vertex') -and $z000Result.Provenance.Contains('Nonunit skinning is unavailable'))
    $empty=Context 'b022a_c\.nsbmd$' $false
    Remember $empty.SourcePath;Remember $empty.NativePath
    Reject 'Real converter zero exit with empty geometry never becomes success' {$resources.Load($empty,$false,$token,$null)} 'Empty geometry'
    foreach($blocked in @($empty)){
        $browser.SelectContext($blocked.Id)
        Pump {!$browser.IsBusy -and $browser.ActiveWorkers -eq 0} 'explicit unsupported model disposition'
        Assert "Unsupported model is unavailable in actual UI: $($blocked.Source)" (!$browser.CurrentResult -and $browser.LastError -and $browser.StatusText.Contains('Preview unavailable') -and $browser.ProvenanceText.Contains($blocked.NativeSHA256))
    }
    DaeReject 'External XML entity is prohibited' ('<!DOCTYPE COLLADA [<!ENTITY e SYSTEM "file:///C:/Windows/win.ini">]>'+($goodDae -replace '<\?xml[^?]*\?>','')) 'DTD|DOCTYPE'
    DaeReject 'External fragment path is prohibited' ($goodDae.Replace('url="#','url="https://invalid.example/')) 'local COLLADA'
    DaeReject 'Image parent traversal is prohibited' ($goodDae -replace '<init_from>[^<]*</init_from>','<init_from>..\native.png</init_from>') 'External image paths'
    DaeReject 'Duplicate COLLADA IDs reject' ($goodDae.Replace('id="material0"','id="geometry0"')) 'Duplicate|Unresolved|mapping'
    DaeReject 'Nonfinite geometry rejects' ($goodDae -replace '(<float_array[^>]*>)\s*[-+0-9.eE]+','$1NaN') 'finite COLLADA'
    DaeReject 'Out of bounds geometry index rejects' ($goodDae -replace '(<p>)\s*[0-9]+','${1}999999') 'bounds'
    [xml]$emptyDoc=$goodDae
    $ns=[Xml.XmlNamespaceManager]::new($emptyDoc.NameTable);$ns.AddNamespace('c','http://www.collada.org/2005/11/COLLADASchema')
    foreach($primitive in $emptyDoc.SelectNodes('//c:mesh/c:polylist|//c:mesh/c:triangles',$ns)){
        $primitive.SetAttribute('count','0')
        foreach($element in $primitive.SelectNodes('c:vcount|c:p',$ns)){$element.InnerText=''}
    }
    DaeReject 'Empty primitive cannot count as successful geometry' $emptyDoc.OuterXml 'Empty geometry'
    DaeReject 'Unsupported animation rejects' ($goodDae.Replace('</COLLADA>','<library_animations/></COLLADA>')) 'Unsupported COLLADA feature'
    DaeReject 'Animated DAE without an animation-clip library rejects' ($goodDae -replace '(?s)<library_animation_clips>.*?</library_animation_clips>','') 'Unsupported COLLADA feature'
    DaeReject 'Animation channel that targets a non-joint node rejects' ($goodDae -replace 'target="[^"]*/transform"','target="jointZZZ/transform"') 'not a skin joint'
    DaeReject 'Projective skeleton-bind transform rejects' ($goodDae -replace '(<matrix[^>]*>)[^<]*','${1}1 0 0 0 0 1 0 0 0 0 1 0 1 0 0 1') 'constant-homogeneous'
    $unitDae=@'
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<asset><unit meter="1"/><up_axis>Y_UP</up_axis></asset>
<library_materials><material id="material0" name="native-material"/></library_materials>
<library_geometries><geometry id="geometry0"><mesh>
<source id="pos"><float_array id="pa" count="9">0 0 0 1 0 0 0 1 0</float_array><technique_common><accessor source="#pa" count="3" stride="3"/></technique_common></source>
<source id="uv"><float_array id="ua" count="6">0 0 1 0 0 1</float_array><technique_common><accessor source="#ua" count="3" stride="2"/></technique_common></source>
<vertices id="verts"><input semantic="POSITION" source="#pos"/><input semantic="TEXCOORD" source="#uv"/></vertices>
<triangles count="1" material="m"><input semantic="VERTEX" source="#verts" offset="0"/><p>0 1 2</p></triangles>
</mesh></geometry></library_geometries>
<library_visual_scenes><visual_scene id="scene0" name="unit">
<node id="node0"><matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix>
<instance_geometry url="#geometry0"><bind_material><technique_common><instance_material symbol="m" target="#material0"/></technique_common></bind_material></instance_geometry>
</node></visual_scene></library_visual_scenes><scene><instance_visual_scene url="#scene0"/></scene>
</COLLADA>
'@
    $unitPath=Fixture 'unit-triangle' $unitDae
    $unitMesh=[DqixModelGeometry]::Read($unitPath,$token)
    Assert 'Strict triangles dialect retains positions/UV/indices without skinning' ($unitMesh.Vertices -eq 3 -and $unitMesh.Triangles -eq 1 -and $unitMesh.Joints -eq 0 -and $unitMesh.Parts[0].UV[0].Y -eq 1)
    $animDae=AnimatedFixture 2
    $animPath=Fixture 'animated-skeleton' $animDae
    $animMesh=[DqixModelGeometry]::Read($animPath,$token)
    Assert 'Hand-built two-joint skeleton is accepted with exactly two clips' ($animMesh.Vertices -eq 3 -and $animMesh.Triangles -eq 1 -and $animMesh.Joints -eq 2 -and $animMesh.Clips.Count -eq 2)
    Assert 'Animated fixture clips have distinct nonempty names, one track each, starting at zero' (@($animMesh.Clips|Where-Object {$_.Tracks.Count -ne 1 -or $_.Tracks[0].Times[0] -ne 0 -or !$_.Name}).Count -eq 0 -and $animMesh.Clips[0].Name -cne $animMesh.Clips[1].Name)
    Assert 'Animated fixture is poseable with two one-second 60 Hz tracks' ([DqixModelSkin]::Supported($animMesh) -and (@($animMesh.Clips|Where-Object {[DqixModelSkin]::Frames($_) -ne 2 -or [DqixModelSkin]::SampleRate($_) -ne 1.0}).Count -eq 0))
    Assert 'Rest pose reproduces the raw bind triangle exactly' (PointsMatch (PosedPoints $animDae (-1) 0.0) @(0,0,0,4,0,0,0,4,0))
    Assert 'Root clip translation poses the hand-computed triangle' (PointsMatch (PosedPoints $animDae 0 1.0) @(10,0,0,14,0,0,10,4,0))
    Assert 'Child clip translation composes through the joint hierarchy' (PointsMatch (PosedPoints $animDae 1 1.0) @(0,0,0,4,0,0,0,4,20))
    Assert 'Smooth sampling interpolates a root translation halfway between keys' (PointsMatch (PosedPoints $animDae 0 0.5 $true) @(5,0,0,9,0,0,5,4,0))
    Assert 'Stepped sampling holds the previous key instead of interpolating' (PointsMatch (PosedPoints $animDae 0 0.5 $false) @(0,0,0,4,0,0,0,4,0))
    Assert 'Smooth sampling is the default pose mode' (PointsMatch (PosedPoints $animDae 0 0.5) @(5,0,0,9,0,0,5,4,0))
    Assert 'Smooth and stepped agree exactly at an authored key' ((PointsMatch (PosedPoints $animDae 0 1.0 $true) @(10,0,0,14,0,0,10,4,0)) -and (PointsMatch (PosedPoints $animDae 0 1.0 $false) @(10,0,0,14,0,0,10,4,0)))
    Assert 'Every hand-built clip track is safe to interpolate' (@($animMesh.Clips|Where-Object {-not [DqixModelSkin]::Smooth($_.Tracks[0])}).Count -eq 0)
    Assert 'Browser defaults to smooth motion sampling' $browser.SmoothMotion
    $browser.SmoothMotion=$false
    Assert 'Smooth motion can be switched to stepped' (!$browser.SmoothMotion)
    $browser.SmoothMotion=$true
    Assert 'Smooth motion restores after the toggle' $browser.SmoothMotion
    # A rotating fixture: joint0 turns +90 degrees about Z between its two keys, so the in-between
    # pose has a hand-computable direction. A translating-only fixture cannot detect a transposed
    # rotation interpolation, which is exactly the defect this guards.
    $rotDae=AnimatedFixture 2 '0 -1 0 0 1 0 0 0 0 0 1 0 0 0 0 1'
    Assert 'Rotating fixture keeps both authored keys exact under smooth sampling' (
        (PointsMatch (PosedPoints $rotDae 0 0.0 $true) @(0,0,0,4,0,0,0,4,0)) -and
        (PointsMatch (PosedPoints $rotDae 0 1.0 $true) @(0,0,0,0,4,0,-4,0,0)))
    Assert 'Smooth rotation interpolates halfway in the correct direction' (
        PointsMatch (PosedPoints $rotDae 0 0.5 $true) @(0,0,0,2.8284271247461903,2.8284271247461903,0,-2.8284271247461903,2.8284271247461903,0))
    Assert 'Stepped rotation holds the previous key instead of interpolating' (
        PointsMatch (PosedPoints $rotDae 0 0.5 $false) @(0,0,0,4,0,0,0,4,0))
    Assert 'Smooth pose converges to its authored key instead of jumping' ((MaxPointDelta (PosedPoints $rotDae 0 1.0) (PosedPoints $rotDae 0 0.999999)) -lt 0.001)
    Assert 'Smooth pose leaves its authored key continuously' ((MaxPointDelta (PosedPoints $rotDae 0 0.0) (PosedPoints $rotDae 0 0.000001)) -lt 0.001)
    DaeReject 'Animation interpolation markers must all be LINEAR' ($animDae.Replace('LINEAR LINEAR','STEP STEP')) 'interpolation'
    DaeReject 'Animation output count must equal times times sixteen' ($animDae.Replace('<float_array id="a0-time-a" count="2">0 1</float_array>','<float_array id="a0-time-a" count="3">0 1 2</float_array>').Replace('source="#a0-time-a" count="2"','source="#a0-time-a" count="3"')) 'Animation output count mismatch'
    DaeReject 'Animation times must strictly increase from zero' ($animDae.Replace('<float_array id="a0-time-a" count="2">0 1</float_array>','<float_array id="a0-time-a" count="2">0.5 1</float_array>')) 'strictly increasing from zero'
    DaeReject 'More than 3600 animation samples rejects' (AnimatedFixture 3601) 'Unsupported animation sample count'
    DaeReject 'Control characters in a clip name reject' ($animDae.Replace('name="skillA"','name="skillA&#9;B"')) 'Invalid animation clip name'
    DaeReject 'Projective node transform rejects' ($unitDae.Replace('<matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix>','<matrix>1 0 0 0 0 1 0 0 0 0 1 0 1 0 0 1</matrix>')) 'Projective'
    DaeReject 'Zero triangle primitive is empty geometry' ($unitDae.Replace('count="1" material','count="0" material').Replace('<p>0 1 2</p>','<p></p>')) 'Empty geometry'
    DaeReject 'Finite input matrices cannot overflow transformed coordinate bounds' ($unitDae.Replace('<matrix>1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1</matrix>','<matrix>99999999 0 0 99999999 0 99999999 0 0 0 0 99999999 0 0 0 0 1</matrix>')) 'Transformed geometry'
    DaeReject 'Accessor count mismatch rejects' ($unitDae.Replace('count="3" stride="3"','count="2" stride="3"')) 'Accessor count/stride'
    DaeReject 'Negative geometry index rejects' ($unitDae.Replace('<p>0 1 2</p>','<p>-1 1 2</p>')) 'bounded COLLADA'
    DaeReject 'Unresolved material fragment rejects' ($unitDae.Replace('target="#material0"','target="#missing"')) 'Unresolved fragment'
    DaeReject 'Unsupported node scale rejects instead of dropping transform' ($unitDae.Replace('<node id="node0">','<node id="node0"><scale>2 2 2</scale>')) 'Unsupported COLLADA transform'
    DaeReject 'Animation library without a skin rejects' ($unitDae.Replace('</COLLADA>','<library_animations/></COLLADA>')) 'Unsupported COLLADA feature'
    $large=Fixture 'oversized' (' '*8000001)
    Reject 'Eight MB DAE bound rejects before parsing' {[DqixModelGeometry]::Read($large,$token)} 'eight MB'
    Reject 'Local path traversal rejects' {[DqixModelResources]::LocalPath($run,'..\escape')} 'escapes'
    Reject 'UNC resource rejects' {[DqixModelResources]::LocalPath($run,'\\host\share\model')} 'explicit local'
    Reject 'Alternate data stream rejects' {[DqixModelResources]::LocalPath($run,'model:payload')} 'escapes|stream|format is not supported'
    # D2 regression: files.csv records absolute paths from the build location. A moved prepared build
    # holds its own build folder name, so an inventory path recorded elsewhere is rebased onto this build;
    # an absolute path without it is still refused.
    $movedBuild = Join-Path $run 'b-1234'
    $recordedOld = Join-Path $run 'old-location\ws\x\b-1234\UNPACKED\data\data\ani\al_qu.spr'
    $rebased = [DqixModelResources]::InventoryPath($movedBuild, $recordedOld)
    Assert 'A recorded inventory path from another build location rebases onto this build' ($rebased -ieq (Join-Path $movedBuild 'UNPACKED\data\data\ani\al_qu.spr'))
    $inside = Join-Path $movedBuild 'UNPACKED\data\data\ani\inside.spr'
    Assert 'An inventory path already inside this build stays' ([DqixModelResources]::InventoryPath($movedBuild, $inside) -ieq $inside)
    Assert 'A relative inventory path still resolves under this build' ([DqixModelResources]::InventoryPath($movedBuild, 'UNPACKED\data\rel.bin') -ieq (Join-Path $movedBuild 'UNPACKED\data\rel.bin'))
    Reject 'A recorded inventory path with no this-build segment is still refused' {[DqixModelResources]::InventoryPath($movedBuild, 'C:\elsewhere\other\b-9999\file.bin')} 'escapes'
    $target=Join-Path $run 'junction-target';[IO.Directory]::CreateDirectory($target)|Out-Null
    $junction=Join-Path $run 'junction'
    & $env:ComSpec /c "mklink /J `"$junction`" `"$target`"" |Out-Null
    Assert 'Reparse fixture is an actual junction' ((Get-Item $junction).Attributes -band [IO.FileAttributes]::ReparsePoint)
    try{
        [IO.File]::WriteAllText((Join-Path $target 'model.dae'),$unitDae)
        Reject 'Reparse-point model/cache paths reject' {[DqixModelResources]::LocalPath($run,'junction\model.dae')} 'reparse|link'
        Reject 'Strict DAE reader itself rejects reparse-point input' {[DqixModelGeometry]::Read((Join-Path $junction 'model.dae'),$token)} 'reparse|link'
    }finally{[IO.Directory]::Delete($junction)}
    foreach($mode in @('clamp','repeat','mirror')){
        $repeat=$mode -ne 'clamp';$mirror=$mode -eq 'mirror'
        for($v=-17;$v -le 17;$v++){
            $expected=[Math]::Max(0,[Math]::Min(3,$v))
            if($repeat){$period=4;if($mirror){$period=8};$expected=$v%$period;if($expected -lt 0){$expected+=$period};if($expected -ge 4){$expected=$period-1-$expected}}
            Assert "Native $mode integer addressing $v" ([DqixModelResources]::AddressTexel($v,4,$repeat,$mirror) -eq $expected)
        }
    }
    Reject 'Invalid native sampling dimensions reject' {[DqixModelResources]::AddressTexel(0,0,$true,$false)} 'dimension limit'
    $quadrants=[Drawing.Bitmap]::new(4,4)
    try{
        for($y=0;$y -lt 4;$y++){for($x=0;$x -lt 4;$x++){$quadrants.SetPixel($x,$y,[Drawing.Color]::FromArgb(50+$y*40,$x*50,$y*50,10+$x+$y))}}
        foreach($s in @('clamp','repeat','mirror')){foreach($t in @('clamp','repeat','mirror')){
            $part=[DqixModelPart]::new()
            $part.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(1,0,0));$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,1,0))
            $part.UV.Add([Windows.Point]::new(-0.5,-0.5));$part.UV.Add([Windows.Point]::new(1.5,0));$part.UV.Add([Windows.Point]::new(0,1.5))
            $part.Indices.AddRange([int[]]@(0,1,2))
            $mode=[DqixModelResources+Addressing]::new();$flags=[uint32]0
            if($s -ne 'clamp'){$flags=$flags -bor (1 -shl 16)}
            if($t -ne 'clamp'){$flags=$flags -bor (1 -shl 17)}
            if($s -eq 'mirror'){$flags=$flags -bor (1 -shl 18)}
            if($t -eq 'mirror'){$flags=$flags -bor (1 -shl 19)}
            $mode.Parameters=$flags
            $atlas=[DqixModelResources]::SamplingAtlas($part,$quadrants,$mode,$token)
            try{
                Assert "Bounded padded atlas for $s S / $t T includes negative and outside UVs" ($atlas.Width -eq 14 -and $atlas.Height -eq 14)
                $equal=$true
                for($y=0;$y -lt 14;$y++){for($x=0;$x -lt 14;$x++){
                    $coords=@(($x-5),($y-5));$names=@($s,$t)
                    for($axis=0;$axis -lt 2;$axis++){
                        $v=$coords[$axis]
                        if($names[$axis] -eq 'clamp'){$v=[Math]::Max(0,[Math]::Min(3,$v))}
                        else{$period=4;if($names[$axis] -eq 'mirror'){$period=8};$v=$v%$period;if($v -lt 0){$v+=$period};if($v -ge 4){$v=$period-1-$v}}
                        $coords[$axis]=$v
                    }
                    if($atlas.GetPixel($x,$y).ToArgb() -ne $quadrants.GetPixel($coords[0],$coords[1]).ToArgb()){$equal=$false}
                }}
                Assert "All RGBA pixels including guard borders retain native $s/$t addressing" $equal
                Assert 'UV remap keeps fractional positions rather than folding vertices' ([Math]::Abs($part.UV[0].X-3.0/14) -lt 1e-12 -and [Math]::Abs($part.UV[1].X-11.0/14) -lt 1e-12)
            }finally{$atlas.Dispose()}
        }}
        # Commit 3fdb718 widened the atlas domain bound from 8 to 32 texels (real models repeat that far),
        # so the old fixture at UV 9 now sits inside the supported bound and is no longer unbounded.
        # Keep the guard honest with a UV clearly past 32: it must reject before it allocates a bitmap.
        $part=[DqixModelPart]::new();$part.Positions.Add([Windows.Media.Media3D.Point3D]::new(0,0,0));$part.UV.Add([Windows.Point]::new(40,0));$part.Indices.Add(0)
        Reject 'Unbounded UV atlas domain rejects without allocation' {[DqixModelResources]::SamplingAtlas($part,$quadrants,[DqixModelResources+Addressing]::new(),$token)} 'UV domain'
    }finally{$quadrants.Dispose()}
    $viewer.Selection.Set($library.Items[0].Id,$true)
    # The cohort is the checkpoint's own declaration (asserted above), not one build's constants: this run's
    # prepared build declares 15,961 assets / 20,954 occurrences, not the historical 113,340 / 139,170.
    Assert "Derived model previews never enter native selection/library catalog [items $($library.Items.Count) occurrences $($library.OccurrenceCount)]" ($viewer.Selection.Count -eq 1 -and $library.Items.Count -eq $declaredAssets -and $library.OccurrenceCount -eq $declaredOccurrences -and !$library.ById.ContainsKey($firstResult.CacheKey))
    if($run.StartsWith((Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work'),[StringComparison]::OrdinalIgnoreCase)){
        [IO.Directory]::CreateDirectory("$run\exports")|Out-Null
        Reject 'Model proof/cache tree cannot become a native export destination' {$library.Export([string[]]@($exportIds),"$run\exports",$null,$null)} 'protected native/source/library'
    }
    $exportParent=Join-Path $PSScriptRoot ('TEST_MODEL_NATIVE_EXPORT\'+[IO.Path]::GetFileName($run))
    [IO.Directory]::CreateDirectory($exportParent)|Out-Null
    $export=$library.Export([string[]]@($exportIds),$exportParent,$null,$null)
    Assert 'Full-cohort native library Export accepts only representative canonical picks' ($export.AssetCount -eq $exportIds.Count)
    $exported=@(Import-Csv "$($export.OutputDirectory)\assets.csv")
    foreach($row in $exported){
        $path=Join-Path $export.OutputDirectory ($row.Path.Replace('/','\'))
        Assert 'Full-cohort native export copies original PNG bytes, not derived atlases' ((Get-FileHash $path).Hash -ceq (Get-FileHash $library.ById[$row.AssetId].Path).Hash)
    }
    $occurrences=@(Import-Csv "$($export.OutputDirectory)\occurrences.csv")
    Assert 'Native export retains exact occurrence accounting/provenance' ($occurrences.Count -eq $export.OccurrenceCount -and @($occurrences|Where-Object {$_.SourcePath -like "$scratchRoot\model-cache*"}).Count -eq 0)
    $browser.SelectContext($firstContext.Id);$browser.StartPreview($true);$browser.Dispose()
    Pump {$browser.ActiveWorkers -eq 0} 'disposed worker drain'
    Assert 'Disposal cancels workers and removes displayed result/index' ($browser.IsDisposed -and !$browser.CurrentResult -and !$browser.IndexReady)
    foreach($entry in $protected.GetEnumerator()){Assert "Immutable source/manifest/pick unchanged: $($entry.Key)" ((Get-FileHash -LiteralPath $entry.Key).Hash -ceq $entry.Value)}
}catch{$failure=$_.Exception.ToString()+"`n"+$_.ScriptStackTrace;Write-Warning $failure}
finally{
    if($viewer){$viewer.Dispose()}
    if($library -and $library.Catalog){$library.Catalog.Dispose()}
    if(Test-Path "$run\startup-cache"){Remove-Item -LiteralPath "$run\startup-cache" -Recurse -Force}
    if($scratchRoot -and $checkpoint.DataWorkspace -and (Test-Path -LiteralPath $scratchRoot)){
        if($TraceModelCacheStaging){
            [DqixModelCacheTrace]::Log('test-delete-model-cache-root.begin',(Join-Path $scratchRoot 'model-cache'),'caller=Test-DqixModelPreview.finally')
            [DqixModelCacheTrace]::Log('test-delete-viewer-data-subtree.begin',$scratchRoot,'caller=Test-DqixModelPreview.finally')
        }
        Remove-Item -LiteralPath $scratchRoot -Recurse -Force
        if($TraceModelCacheStaging){
            [DqixModelCacheTrace]::Log('test-delete-model-cache-root.ok',(Join-Path $scratchRoot 'model-cache'),'caller=Test-DqixModelPreview.finally')
            [DqixModelCacheTrace]::Log('test-delete-viewer-data-subtree.ok',$scratchRoot,'caller=Test-DqixModelPreview.finally')
        }
    }
    $checks|Export-Csv "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
    $models|ConvertTo-Json -Depth 6|Set-Content "$run\models.json" -Encoding UTF8
    $rejections|ConvertTo-Json -Depth 6|Set-Content "$run\rejections.json" -Encoding UTF8
    [ordered]@{Passed=(!$failure);Failure=$failure;Assertions=$checks.Count;Models=$models.ToArray();ContextCount=$(if($index){$index.Contexts.Count}else{0});AdmittedOccurrenceRows=$(if($index){$index.AdmittedOccurrenceRows}else{0});MetadataGroupsResolved=$(if($index){$index.MetadataRowsResolved}else{0});InventoryRows=$(if($index){$index.InventoryRows}else{0});Limitations='First animation clip is selected by default when the model has one; rest pose is used only when no clip exists. Same-container skeletal clips are sampled at source rate with smooth SRT interpolation by default (stepped mode optional) and approximate timing, and are not certified game-time assignment. Nonunit skinning unavailable. No DS fidelity, equipped-player assembly, native export or replacement claim.';PerformanceGate='Not run; parent-owned gate remains pending.';Artifacts=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\report.json" -Encoding UTF8
}
[Environment]::SetEnvironmentVariable('DQIX_MODEL_CACHE_TRACE',$previousStagingTrace,'Process')
Write-Host "Model validation artifacts: $run"
if($failure){throw "Production model validation failed: $failure"}
Write-Host "$($checks.Count) production model assertions passed."
