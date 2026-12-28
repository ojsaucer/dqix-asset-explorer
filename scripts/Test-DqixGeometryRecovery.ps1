[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$BeforeQueue,
    [Parameter(Mandatory=$true)][string]$AfterQueue,
    [Parameter(Mandatory=$true)][string]$SharedAttributeCohort,
    [Parameter(Mandatory=$true)][string]$CensusDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$Workspace=[IO.Path]::GetFullPath($Workspace)
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $OutputDirectory){throw 'Focused test output must be fresh.'}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
$checks=[Collections.Generic.List[object]]::new();$protected=@{};$token=[Threading.CancellationToken]::None
function Hash($p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function Protect($p,$expected=''){if(!$protected.ContainsKey($p)){$h=Hash $p;if($expected -and $h -ne $expected.ToLowerInvariant()){throw "Input hash mismatch: $p"};$protected[$p]=$h}}
function Assert($name,$ok){$checks.Add([pscustomobject]@{Name=$name;Passed=[bool]$ok});if(!$ok){throw "FAIL: $name"}}
function ErrorText($e){while($e.InnerException){$e=$e.InnerException};$e.Message}
function Read($p){[DqixModelGeometry]::Read($p,$token)}
function Floats($a){(@($a|ForEach-Object {([double]$_).ToString('R',[Globalization.CultureInfo]::InvariantCulture)}) -join ' ')}
function Save($name,[xml]$x){$p=Join-Path $OutputDirectory ($name+'.dae');$x.Save($p);$p}
function Reject($name,[xml]$x,$pattern){$errorText='';try{Read (Save $name $x)|Out-Null}catch{$errorText=ErrorText $_.Exception};Assert $name ($errorText -match $pattern)}
function Ns([xml]$x){$n=[Xml.XmlNamespaceManager]::new($x.NameTable);$n.AddNamespace('c','http://www.collada.org/2005/11/COLLADASchema');,$n}
function Xml($p){[xml][IO.File]::ReadAllText($p)}
$identity=[double[]]@(1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1)
function Fixture([double[]]$coordinates,[double[]]$joint=$identity,[double[]]$inverse=$identity,[double[]]$weights=@()){
    $position=Floats $coordinates;$matrix=Floats $identity;$n=$weights.Count
    $instance='<instance_geometry url="#geometry">'
    $controller='';$joints=''
    if($n){
        $instance='<instance_controller url="#controller">'
        $names=(@(0..($n-1)|ForEach-Object {'joint'+$_}) -join ' ')
        $inverseValues=Floats (@(0..($n-1)|ForEach-Object {if($_ -eq 0){$inverse}else{$identity}}))
        $vertexIndices=(@(0..3|ForEach-Object {0..($n-1)|ForEach-Object {"$_ $_"}}) -join ' ')
        $joints=(@(0..($n-1)|ForEach-Object {'<node id="joint'+$_+'"><matrix>'+$(if($_ -eq 0){Floats $joint}else{Floats $identity})+'</matrix></node>'}) -join '')
        $controller=@"
<library_controllers><controller id="controller"><skin source="#geometry">
<source id="joints"><Name_array id="joint-array" count="$n">$names</Name_array></source>
<source id="inverse"><float_array id="inverse-array" count="$($n*16)">$inverseValues</float_array><technique_common><accessor source="#inverse-array" count="$n" stride="16"/></technique_common></source>
<source id="weights"><float_array id="weight-array" count="$n">$(Floats $weights)</float_array><technique_common><accessor source="#weight-array" count="$n" stride="1"/></technique_common></source>
<joints><input semantic="JOINT" source="#joints"/><input semantic="INV_BIND_MATRIX" source="#inverse"/></joints>
<vertex_weights count="4"><input semantic="JOINT" source="#joints" offset="0"/><input semantic="WEIGHT" source="#weights" offset="1"/><vcount>$n $n $n $n</vcount><v>$vertexIndices</v></vertex_weights>
</skin></controller></library_controllers>
"@
    }
    $close=if($n){'</instance_controller>'}else{'</instance_geometry>'}
    [xml]@"
<COLLADA xmlns="http://www.collada.org/2005/11/COLLADASchema" version="1.4.1">
<library_materials><material id="material0" name="test"/></library_materials>
<library_geometries><geometry id="geometry"><mesh>
<source id="positions"><float_array id="position-array" count="12">$position</float_array><technique_common><accessor source="#position-array" count="4" stride="3"/></technique_common></source>
<source id="uv"><float_array id="uv-array" count="8">0 0 1 0 1 1 0 1</float_array><technique_common><accessor source="#uv-array" count="4" stride="2"/></technique_common></source>
<vertices id="vertices"><input semantic="POSITION" source="#positions"/><input semantic="TEXCOORD" source="#uv"/></vertices>
<polylist material="symbol0" count="1"><input semantic="VERTEX" source="#vertices" offset="0"/><vcount>4</vcount><p>0 1 2 3</p></polylist>
</mesh></geometry></library_geometries>$controller
<library_visual_scenes><visual_scene id="scene">$joints<node id="model"><matrix>$matrix</matrix>$instance<bind_material><technique_common><instance_material symbol="symbol0" target="#material0"/></technique_common></bind_material>$close</node></visual_scene></library_visual_scenes>
<scene><instance_visual_scene url="#scene"/></scene></COLLADA>
"@
}
$sourcePath=Join-Path $Workspace 'src\DqixDesktop\Models\DqixModelGeometry.cs';$startupPath=Join-Path $Workspace 'DqixViewerStartup.cs'
foreach($p in @($sourcePath,$startupPath,$BeforeQueue,$AfterQueue,$SharedAttributeCohort)){Protect $p}
$source=[IO.File]::ReadAllText($sourcePath);$startup=[IO.File]::ReadAllText($startupPath)
$start=$startup.IndexOf('    public static void NoLinks(string path)');$end=$startup.IndexOf('    public static void PrivateDirectory(string path)',$start)
$guard='public static class DqixViewerStartup { static void Check(bool c,string s) {if(!c)throw new System.IO.InvalidDataException(s);}'+$startup.Substring($start,$end-$start)+'}'
Add-Type -TypeDefinition ($source+$guard) -ReferencedAssemblies @('System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore')
Add-Type -Path (Join-Path $Workspace 'src\DqixDesktop\Tests\Test-DqixNativeGeometryEvidence.cs') -ReferencedAssemblies @('System.Core')
Add-Type -Path (Join-Path $Workspace 'src\DqixDesktop\Tests\Test-DqixQuadEvidence.cs') -ReferencedAssemblies @('System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore')
$before=@{};foreach($r in (Import-Csv $BeforeQueue)){$before[$r.ContextId]=$r}
$after=@(Import-Csv $AfterQueue)
Assert 'Exact retained 555-context queue identity' ($before.Count -eq 555 -and $after.Count -eq 555 -and @($after|Where-Object {!$before.ContainsKey($_.ContextId)}).Count -eq 0)
$realChecks=[Collections.Generic.List[object]]::new()
foreach($r in @($after|Where-Object GeometrySupport -EQ 'geometry-ready')){
    Protect $r.DAE $r.DAESHA256;Protect $r.Native $r.NativeSHA256
    Protect $r.OriginalNative $r.NativeSHA256
    $m=Read $r.DAE
    Assert ('Formerly rejected original now has geometry: '+$r.ContextId) ($m.Triangles -gt 0 -and $m.Vertices -gt 0 -and !$m.Bounds.IsEmpty)
    Assert ('Original exact material identity retained: '+$r.ContextId) (@($m.Parts|Where-Object {$_.MaterialName -cne $m.MaterialNames[$_.MaterialIndex]}).Count -eq 0)
    Assert ('Neutral bind residual unchanged threshold: '+$r.ContextId) ($m.BindResidual -lt 0.0002)
    $bindProof=[DqixQuadEvidence+DqixBindEvidence]::Inspect($r.DAE)
    Assert ('Independent all-coefficient scalar bind products: '+$r.ContextId) ($bindProof.MaximumTwoSidedResidual -lt 0.0002 -and [Math]::Abs($m.BindResidual-$bindProof.MaximumTwoSidedResidual) -lt 1e-10)
    $realChecks.Add([pscustomobject]@{ContextId=$r.ContextId;Source=$r.Source;DAE=$r.DAE;Native=$r.Native;Before=$before[$r.ContextId].CurrentError;After='geometry-ready';Vertices=$m.Vertices;Triangles=$m.Triangles;ConcaveQuads=$m.ConcaveQuads;BindResidual=$m.BindResidual;MaterialCoverage=$r.MaterialCoverage;SourceProof='Original/native/DAE exact hash binding; mathematically checked COLLADA neutral bind and planar polygon fill; no GPU fidelity assertion';Rendered='UNTESTED M4'})
}
# Check all four prior shared-attribute/no-UV layouts without rerunning that cohort.
$shared=@(Import-Csv $SharedAttributeCohort)
foreach($g in ($shared|Group-Object Layout)){
    $candidates=@($g.Group|Where-Object {!$before.ContainsKey($_.ContextId)})
    if(!$candidates.Count){throw "No retained regression representative for $($g.Name)"}
    $selected=$candidates[0];$m=Read $selected.DAE
    Protect $selected.DAE;Protect $selected.Native $selected.NativeSHA256
    Assert ('Shared attribute behavior preserved: '+$g.Name) ($m.SourceNormals.Count -eq $(if($g.Name -match 'NORMAL'){$m.Vertices}else{0}) -and $m.SourceColors.Count -eq $(if($g.Name -match 'COLOR'){$m.Vertices}else{0}))
    Assert ('Explicit UV presence preserved: '+$g.Name) (@($m.Parts|Where-Object {$_.HasTextureCoordinates -ne ($g.Name -match 'TEXCOORD')}).Count -eq 0)
}
foreach($r in @($shared|Where-Object Layout -EQ 'POSITION+COLOR')){
    Protect $r.DAE;Protect $r.Native $r.NativeSHA256;$m=Read $r.DAE
    Assert ('Both actual no-UV contexts preserve explicit untextured geometry: '+$r.ContextId) (@($m.Parts|Where-Object {$_.UV.Count -ne 0 -or $_.HasTextureCoordinates -or $_.Disposition -ne 'explicit-untextured'}).Count -eq 0)
}
$strict=@(Import-Csv (Join-Path $CensusDirectory 'model-results.csv')|Where-Object GeometrySupport -EQ 'geometry-ready'|Group-Object {$_.Source.Split('\')[1]}|Select-Object -First 5|ForEach-Object {$_.Group[0]})
foreach($r in $strict){
    $item=Get-Content (Join-Path $CensusDirectory ('items\'+$r.ContextId+'.json')) -Raw|ConvertFrom-Json
    $dae=@($item.EvidenceFiles|Where-Object Path -Like '*.dae')[0];Protect $dae.Path $dae.SHA256
    $m=Read $dae.Path;Assert ('Existing strict real geometry preserved: '+$r.Source) ($m.Triangles -gt 0)
}
# All orientations and both windings use independently measured Newell polygon area.
$base=@(@(0,0),@(2,0),@(.5,.5),@(0,2))
foreach($axis in 0..2){foreach($reverse in @($false,$true)){foreach($rotation in 0..3){
    $xy=@(for($i=0;$i -lt 4;$i++){$j=($rotation+$(if($reverse){4-$i}else{$i}))%4;,$base[$j]})
    $coordinates=@(foreach($p in $xy){if($axis -eq 0){0;$p[0];$p[1]}elseif($axis -eq 1){$p[0];0;$p[1]}else{$p[0];$p[1];0}})
    $name="concave-$axis-$reverse-$rotation";$m=Read (Save $name (Fixture $coordinates))
    $part=$m.Parts[0];$normal=[Windows.Media.Media3D.Vector3D]::new(0,0,0)
    for($i=0;$i -lt 4;$i++){$a=$part.Positions[$i];$b=$part.Positions[($i+1)%4];$normal.X+=($a.Y-$b.Y)*($a.Z+$b.Z);$normal.Y+=($a.Z-$b.Z)*($a.X+$b.X);$normal.Z+=($a.X-$b.X)*($a.Y+$b.Y)}
    $sum=0.0;$winding=$true
    for($i=0;$i -lt 6;$i+=3){$a=$part.Positions[$part.Indices[$i]];$b=$part.Positions[$part.Indices[$i+1]];$c=$part.Positions[$part.Indices[$i+2]];$cross=[Windows.Media.Media3D.Vector3D]::CrossProduct(($b-$a),($c-$a));$sum+=$cross.Length;if([Windows.Media.Media3D.Vector3D]::DotProduct($cross,$normal) -le 0){$winding=$false}}
    Assert ($name+' exact area/winding/interior diagonal') ($m.ConcaveQuads -eq 1 -and $part.Indices.Count -eq 6 -and $winding -and [Math]::Abs($sum-$normal.Length) -lt 1e-12)
    Assert ($name+' source vertices UVs and material unchanged') ($part.Positions.Count -eq 4 -and $part.UV.Count -eq 4 -and $part.UV[2].X -eq 1 -and $part.UV[2].Y -eq 0 -and $part.MaterialIndex -eq 0)
}}}
$square=[double[]]@(0,0,0,2,0,0,2,2,0,0,2,0)
$m=Read (Save 'convex-original-diagonal' (Fixture $square))
Assert 'Convex quad keeps original 0-2 diagonal exactly' (($m.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3' -and $m.ConcaveQuads -eq 0)
$m=Read (Save 'nonplanar-concave-preview' (Fixture @(0,0,0,2,0,0,.5,.5,.25,0,2,0)))
Assert 'Nonplanar concave uses explicit preview fan and records approximation' ($m.NonplanarQuads -eq 1 -and $m.ConcaveQuads -eq 1 -and ($m.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
$bow=Read (Save 'bowtie-native-fan' (Fixture @(0,0,0,2,2,0,0,2,0,2,0,0)))
Assert 'Bowtie uses the native source-order 0-2 fan and records it' ($bow.SelfIntersectingQuads -eq 1 -and $bow.ConcaveQuads -eq 1 -and ($bow.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
$touch=Read (Save 'touching-native-fan' (Fixture @(0,0,0,2,0,0,0,2,0,1,0,0)))
Assert 'Touching nonadjacent edge uses the native source-order 0-2 fan' ($touch.SelfIntersectingQuads -eq 1 -and ($touch.Parts[0].Indices -join ',') -ceq '0,1,2,0,2,3')
$joint=[double[]]@(0.00001,0,0,0,0,0.00001,0,0,0,0,0.00001,0,0,0,0,2)
$inverse=[double[]]@(100000,0,0,0,0,100000,0,0,0,0,100000,0,0,0,0,.5)
$m=Read (Save 'reciprocal-full-bind' (Fixture $square $joint $inverse @(1)))
Assert 'Reciprocal homogeneous factors multiplied not discarded or normalized' ($m.BindResidual -lt 1e-12 -and $m.Parts[0].Positions[1].X -eq 2)
$legacyEpsilon=[double[]]$identity.Clone();$legacyEpsilon[12]=1e-10
$m=Read (Save 'legacy-affine-tolerance' (Fixture $square $legacyEpsilon $identity @(1)))
Assert 'Existing affine tolerance preserved without dropping its coefficients' ($m.BindResidual -gt 0 -and $m.BindResidual -lt 0.0002)
$bad=[double[]]$inverse.Clone();$bad[15]=.4
Reject 'Wrong reciprocal homogeneous term remains nonneutral' (Fixture $square $joint $bad @(1)) 'non-neutral static skin'
$bad=[double[]]$joint.Clone();$bad[12]=.01
Reject 'True perspective bind terms are not ignored' (Fixture $square $bad $inverse @(1)) 'constant-homogeneous'
$x=Fixture $square;$x.SelectSingleNode('//c:node[@id="model"]/c:matrix',(Ns $x)).InnerText=Floats $joint
Reject 'Active geometry homogeneous W2 remains rejected' $x 'Projective transforms'
$bad=[double[]]$joint.Clone();$bad[0]=0
Reject 'Singular bind cannot satisfy neutral matrix proof' (Fixture $square $bad $inverse @(1)) 'non-neutral static skin'
$m=Read (Save 'five-unit-influences' (Fixture $square $identity $identity @(.25,.25,.25,.125,.125)))
Assert 'Five source-proven influences work only with exact unit sum' ($m.Joints -eq 5 -and $m.BindResidual -eq 0)
Reject 'Six unproven influences remain bounded' (Fixture $square $identity $identity @(.25,.25,.125,.125,.125,.125)) 'Skin influence limit'
Reject '255-over-256 weights never normalized' (Fixture $square $identity $identity @(.3984375,.3984375,.19921875)) 'nonunit skin weights'
Reject '257-over-256 five-influence weights never normalized' (Fixture $square $identity $identity @(.44140625,.30078125,.2109375,.0390625,.01171875)) 'nonunit skin weights'
Reject 'Negative weights remain invalid' (Fixture $square $identity $identity @(-.125,1)) 'Invalid skin weights'
$x=Fixture $square;$x.SelectSingleNode('//c:polylist/c:p',(Ns $x)).InnerText='0 1 2 4'
Reject 'Quad bounds remain enforced' $x 'Geometry index out of bounds'
$x=Fixture $square;$x.SelectSingleNode('//c:polylist/c:p',(Ns $x)).InnerText='0 1 2'
Reject 'Quad index count remains enforced' $x 'Primitive index count mismatch'
$x=Fixture $square;$x.SelectSingleNode('//c:float_array[@id="position-array"]',(Ns $x)).InnerText='NaN 0 0 2 0 0 2 2 0 0 2 0'
Reject 'Nonfinite source remains rejected' $x 'Invalid finite'
$x=Fixture $square;$x.SelectSingleNode('//c:float_array[@id="position-array"]',(Ns $x)).InnerText='100000000 0 0 2 0 0 2 2 0 0 2 0'
Reject 'Original coordinate bounds remain unchanged' $x 'Invalid finite'
$nativeProof=[Collections.Generic.List[object]]::new()
foreach($r in @($after|Where-Object Source -Match 'p_w716.nsbmd|p_w719.nsbmd')){
    $models=@([DqixNativeGeometryEvidence]::Read($r.Native))
    $raw=@($models[0].Shapes|ForEach-Object {$_.RawPositions})
    $x=Xml $r.DAE;$positions=$x.SelectSingleNode('//c:source[@id="positions"]/c:float_array',(Ns $x))
    $values=@($positions.InnerText.Split([char[]]$null,[StringSplitOptions]::RemoveEmptyEntries)|ForEach-Object {[double]::Parse($_,[Globalization.CultureInfo]::InvariantCulture)})
    $equal=$raw.Count*3 -eq $values.Count
    for($i=0;$equal -and $i -lt $raw.Count;$i++){for($j=0;$j -lt 3;$j++){if([float]$raw[$i][$j] -ne [float]$values[$i*3+$j]){$equal=$false}}}
    Assert ('Independent native vertex opcodes match every converted float32 position: '+$r.Source) $equal
    $firstPolygon=$x.SelectSingleNode('//c:polylist/c:p',(Ns $x)).InnerText.Split([char[]]$null,[StringSplitOptions]::RemoveEmptyEntries)
    Assert ('First native quad strip corroborates original polygon sequence: '+$r.Source) ($models[0].Shapes[0].BeginModes[0] -eq 3 -and ($firstPolygon[0..3] -join ',') -eq '0,1,3,2')
    $nativeProof.Add([pscustomobject]@{ContextId=$r.ContextId;NativeSHA256=$r.NativeSHA256;RawVertices=$raw.Count;Float32Components=$values.Count;EveryPositionEquals=$equal;GPUPrimitiveModes=@($models[0].Shapes[0].BeginModes);Scope='Raw native position/first quad-strip topology proof; not GPU fill, lighting, normals or raster fidelity'})
}
$five=@($after|Where-Object Source -Match 'd_b619.nsbmd')[0]
$commands=@([DqixNativeGeometryEvidence]::ReadSkinCommands($five.Native))
$command=@($commands|Where-Object Terms -EQ 5)[0]
Assert 'Native five-influence command at byte1152 preserves all257 weight units' ($command.Offset -eq 1152 -and $command.SumBytes -eq 257 -and ($command.Weights -join ',') -eq '113,77,10,54,3')
Assert 'Real five-influence model remains rejected at true nonunit mechanism' ($five.CurrentError -match 'nonunit skin weights')
$commands|ConvertTo-Json -Depth 5|Set-Content (Join-Path $OutputDirectory 'native-five-influence-commands.json')
$bytes=[IO.File]::ReadAllBytes($five.Native);$bytes[$command.Offset+2]=255
$badNative=Join-Path $OutputDirectory 'negative-truncated-skin-terms.nsbmd';[IO.File]::WriteAllBytes($badNative,$bytes)
$errorText='';try{[DqixNativeGeometryEvidence]::ReadSkinCommands($badNative)|Out-Null}catch{$errorText=ErrorText $_.Exception}
Assert 'Native skin term bounds negative control fails explicitly' ($errorText -match 'Native skin term bounds')
$realChecks|Export-Csv (Join-Path $OutputDirectory 'recovered-originals.csv') -NoTypeInformation
$nativeProof|ConvertTo-Json -Depth 5|Set-Content (Join-Path $OutputDirectory 'native-position-proof.json')
$preservation=@(foreach($p in $protected.Keys){$afterHash=Hash $p;[pscustomobject]@{Path=$p;Before=$protected[$p];After=$afterHash;Unchanged=($afterHash -eq $protected[$p])}})
$preservation|Export-Csv (Join-Path $OutputDirectory 'preservation.csv') -NoTypeInformation
Assert 'All protected original inputs and parser remain byte-identical during tests' (@($preservation|Where-Object {!$_.Unchanged}).Count -eq 0)
$checks|Export-Csv (Join-Path $OutputDirectory 'checks.csv') -NoTypeInformation
$receipt=@{Utc=[DateTime]::UtcNow.ToString('o');Checks=$checks.Count;Passed=@($checks|Where-Object Passed).Count;RecoveredOriginals=$realChecks.Count;NativePositionProof=$nativeProof;ParserVersion=[DqixModelGeometry]::Version;ParserSHA256=(Hash $sourcePath);ProtectedPaths=$protected.Count;InputsUnchanged=$true;Converters=0;Collection=0;Render='UNTESTED M4';QuantizedSkinning='NOT ENABLED: CPU coefficient rule known; full GPU/cache replay not verified';OutputDirectory=$OutputDirectory}
$receipt|ConvertTo-Json -Depth 7|Set-Content (Join-Path $OutputDirectory 'receipt.json')
$receipt|ConvertTo-Json -Depth 7
