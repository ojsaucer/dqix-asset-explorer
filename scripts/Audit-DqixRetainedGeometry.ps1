[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CensusDirectory,
    [Parameter(Mandatory=$true)][string]$PriorTransitions,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$Workspace=[IO.Path]::GetFullPath($Workspace)
$CensusDirectory=[IO.Path]::GetFullPath($CensusDirectory)
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $OutputDirectory){throw 'Audit output must be fresh.'}
[IO.Directory]::CreateDirectory($OutputDirectory)|Out-Null
$protected=@{}
function Hash($p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function Protect($p,$expected=''){
    if(!$protected.ContainsKey($p)){$h=Hash $p;if($expected -and $h -ne $expected.ToLowerInvariant()){throw "Retained input hash mismatch: $p"};$protected[$p]=$h}
}
$sourcePath=Join-Path $Workspace 'src\DqixDesktop\Models\DqixModelGeometry.cs'
$startupPath=Join-Path $Workspace 'src\DqixDesktop\DqixViewerStartup.cs'
foreach($p in @($sourcePath,$startupPath,$PriorTransitions,(Join-Path $CensusDirectory 'model-results.csv'),(Join-Path $CensusDirectory 'contexts.csv'))){Protect $p}
foreach($name in @('DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixAllFilesBrowser.cs','Start-DqixTextureViewer.ps1')){ $hit = @(Get-ChildItem -LiteralPath (Join-Path $Workspace 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -First 1); if ($hit.Count -gt 0) { Protect $hit[0].FullName } else { Protect (Join-Path $Workspace ('scripts\' + $name)) } }
$source=[IO.File]::ReadAllText($sourcePath)
$startup=[IO.File]::ReadAllText($startupPath)
$start=$startup.IndexOf('    public static void NoLinks(string path)')
$end=$startup.IndexOf('    public static void PrivateDirectory(string path)',$start)
$guard='public static class DqixViewerStartup { static void Check(bool c,string s) {if(!c)throw new System.IO.InvalidDataException(s);}'+$startup.Substring($start,$end-$start)+'}'
Add-Type -TypeDefinition ($source+$guard) -ReferencedAssemblies @('System.Core','System.Xml','System.Xml.Linq','WindowsBase','PresentationCore')
$gained=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($r in (Import-Csv $PriorTransitions|Where-Object After -EQ 'geometry-ready')){[void]$gained.Add($r.ContextId)}
$contexts=@{};foreach($c in (Import-Csv (Join-Path $CensusDirectory 'contexts.csv'))){$contexts[$c.Id]=$c}
$retained=@(Import-Csv (Join-Path $CensusDirectory 'model-results.csv')|Where-Object {$_.GeometrySupport -eq 'unsupported' -and !$gained.Contains($_.ContextId)})
$rows=[Collections.Generic.List[object]]::new()
foreach($r in $retained){
    $itemPath=Join-Path $CensusDirectory ('items\'+$r.ContextId+'.json');Protect $itemPath
    $item=Get-Content $itemPath -Raw|ConvertFrom-Json
    $daes=@($item.EvidenceFiles|Where-Object Path -Like '*.dae')
    if($daes.Count -ne 1){throw "Expected one retained DAE: $($r.ContextId)"}
    $dae=$daes[0].Path;Protect $dae $daes[0].SHA256
    $native=Join-Path (Split-Path $item.ConverterReceipt) 'source.nsbmd';Protect $native $r.NativeSHA256
    $context=$contexts[$r.ContextId];Protect $context.NativePath $context.NativeSHA256;Protect $context.SourcePath $context.SourceSHA256
    $errorText='';$mesh=$null
    try{$mesh=[DqixModelGeometry]::Read($dae,[Threading.CancellationToken]::None)}catch{$e=$_.Exception;while($e.InnerException){$e=$e.InnerException};$errorText=$e.Message}
    [xml]$x=[IO.File]::ReadAllText($dae);$ns=[Xml.XmlNamespaceManager]::new($x.NameTable);$ns.AddNamespace('c','http://www.collada.org/2005/11/COLLADASchema')
    $geometries=@($x.SelectNodes('//c:geometry',$ns));$matrices=@($x.SelectNodes('//c:matrix',$ns))
    $nonaffine=@(foreach($m in $matrices){$v=@($m.InnerText.Split([char[]]$null,[StringSplitOptions]::RemoveEmptyEntries)|ForEach-Object {[double]::Parse($_,[Globalization.CultureInfo]::InvariantCulture)});if($v.Count -eq 16 -and ([Math]::Abs($v[12])+[Math]::Abs($v[13])+[Math]::Abs($v[14])+[Math]::Abs($v[15]-1)) -ge 1e-8){$m.ParentNode.GetAttribute('id')+':'+($v[12..15] -join ',')}})
    $inverse=$x.SelectSingleNode('//c:skin/c:source/c:float_array[contains(@id,"bind-poses")]',$ns)
    $inverseBottom=@()
    if($inverse){$v=@($inverse.InnerText.Split([char[]]$null,[StringSplitOptions]::RemoveEmptyEntries)|ForEach-Object {[double]::Parse($_,[Globalization.CultureInfo]::InvariantCulture)});$inverseBottom=@(for($i=0;$i -lt $v.Count;$i+=16){if(([Math]::Abs($v[$i+12])+[Math]::Abs($v[$i+13])+[Math]::Abs($v[$i+14])+[Math]::Abs($v[$i+15]-1)) -ge 1e-8){($i/16).ToString()+':'+($v[($i+12)..($i+15)] -join ',')}})}
    $rows.Add([pscustomobject]@{ContextId=$r.ContextId;Source=$r.Source;OriginalId=$r.OriginalId;NativeSHA256=$r.NativeSHA256;DAESHA256=$daes[0].SHA256;DAE=$dae;Native=$native;OriginalNative=$context.NativePath;OriginalSource=$context.SourcePath;NativeModelIndices=($item.NativeModelIndices -join ',');HistoricalError=$r.Error;CurrentError=$errorText;GeometrySupport=$(if($mesh){'geometry-ready'}else{'unsupported'});MaterialCoverage=$r.MaterialCoverage;Materials=$r.Materials;VerifiedBindings=$r.VerifiedBindings;GeometryCount=$geometries.Count;SceneNonaffine=($nonaffine -join ';');InverseNonaffine=($inverseBottom -join ';')})
}
$rows|Export-Csv (Join-Path $OutputDirectory 'queue.csv') -NoTypeInformation
$groups=@($rows|Group-Object CurrentError|ForEach-Object {[pscustomobject]@{Error=$_.Name;Contexts=$_.Count;UniqueNative=@($_.Group.NativeSHA256|Sort-Object -Unique).Count}})
$groups|Export-Csv (Join-Path $OutputDirectory 'mechanisms.csv') -NoTypeInformation
$preservation=@(foreach($p in $protected.Keys){$after=Hash $p;[pscustomobject]@{Path=$p;Before=$protected[$p];After=$after;Unchanged=($after -eq $protected[$p])}})
$preservation|Export-Csv (Join-Path $OutputDirectory 'preservation.csv') -NoTypeInformation
if(@($preservation|Where-Object {!$_.Unchanged}).Count){throw 'Retained inputs or helper changed during queue refresh.'}
$receipt=@{Contexts=$rows.Count;CurrentReady=@($rows|Where-Object GeometrySupport -EQ 'geometry-ready').Count;Mechanisms=$groups;ParserVersion=[DqixModelGeometry]::Version;ParserSHA256=(Hash $sourcePath);Converters=0;InputsUnchanged=$true;ProtectedPaths=$protected.Count;Utc=[DateTime]::UtcNow.ToString('o')}
$receipt|ConvertTo-Json -Depth 6|Set-Content (Join-Path $OutputDirectory 'receipt.json')
$receipt|ConvertTo-Json -Depth 6
