Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'

function Initialize-SymbolBattleProofHelpers([string]$Workspace,[string]$ProofDirectoryRelative) {
    $proof=[IO.Path]::GetFullPath((Join-Path $Workspace $ProofDirectoryRelative))
    Assert-Symbol ($proof.StartsWith($Workspace.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) 'Proof helper directory must be inside workspace.'
    $parser=Join-Path (Split-Path (Split-Path $proof -Parent) -Parent) 'UI-symbolpalette-20261014\SymbolPaletteProof.cs'
    & "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths @($parser,(Join-Path $proof 'BattleSubsetPixels.cs'))
    [void][DqixSymbolLibrary]::RelativeFile($Workspace,$ProofDirectoryRelative)
}

function Read-SymbolJson([string]$Path) {
    $serializer=[Web.Script.Serialization.JavaScriptSerializer]::new()
    $serializer.MaxJsonLength=16*1024*1024
    $serializer.DeserializeObject([IO.File]::ReadAllText($Path))
}
function Write-SymbolJson([string]$Path,$Object) {
    [IO.File]::WriteAllText($Path,($Object|ConvertTo-Json -Depth 60),[Text.UTF8Encoding]::new($false))
}
function Assert-Symbol([bool]$Value,[string]$Message) {
    if(!$Value){throw $Message}
}
function Assert-SymbolHash([string]$Path,[string]$Pin) {
    Assert-Symbol ([DqixSymbolLibrary]::Hash($Path) -ieq $Pin) "Changed approved bytes: $Path"
}
function Get-SymbolBattleNative([string]$Workspace,$Manifest) {
    $source=@($Manifest.Sources|Where-Object Id -eq 'obj-bt3-root')
    Assert-Symbol ($source.Count -eq 1) 'Canonical battle root missing.'
    $path=[DqixSymbolLibrary]::RelativeFile($Workspace,$source[0].Path)
    Assert-SymbolHash $path $source[0].SHA256
    $root=[IO.File]::ReadAllBytes($path)
    $pac=@([DqixGpcVerifier]::Read($root).Members|Where-Object Name -eq 'obj_bt3_en.pac')
    Assert-Symbol ($pac.Count -eq 1 -and $pac[0].Index -eq 1) 'Exact English named/indexed GPC member missing.'
    $members=[DqixGraphics]::ReadPac($pac[0].Data)
    $ncer=@($members|Where-Object Name -eq 'obj_bt.NCER')
    $ncgr=@($members|Where-Object Name -eq 'obj_bt.NCGR')
    $nclr=@($members|Where-Object Name -eq 'obj_bt.NCLR')
    Assert-Symbol ($ncer.Count -eq 1 -and $ncgr.Count -eq 1 -and $nclr.Count -eq 1 -and $ncer[0].Index -eq 0 -and $ncgr[0].Index -eq 1 -and $nclr[0].Index -eq 2) 'Exact PAC members missing.'
    @{Root=$root;Ncer=$ncer[0].Data;Ncgr=$ncgr[0].Data;Nclr=$nclr[0].Data;Objects=[SymbolPaletteProof]::ReadCells($ncer[0].Data);Tiles=[DqixGraphics]::ReadNcgr($ncgr[0].Data)}
}
function Assert-SymbolNativeLayout($Entry,$Native) {
    $layout=$Entry.Layout
    Assert-Symbol ($layout.Kind -eq 'native-ncer-cell' -and $layout.RootSourceId -eq 'obj-bt3-root' -and [int]$layout.Cell -eq $Entry.Index) 'Canonical battle layout identity differs.'
    Assert-Symbol ([DqixSymbolLibrary]::Hash([Text.Encoding]::UTF8.GetBytes($Entry.LayoutFingerprintData)) -ieq $Entry.LayoutFingerprint) 'Canonical layout text fingerprint differs.'
    $declared=Read-SymbolLayoutText $Entry.LayoutFingerprintData
    Assert-Symbol ($declared.Kind -eq $layout.Kind -and $declared.RootSourceId -eq $layout.RootSourceId -and [int]$declared.Cell -eq [int]$layout.Cell) 'Layout text identity differs.'
    foreach($shape in @($layout,$declared)){
        Assert-Symbol ($shape.NcerSHA256 -ieq [DqixGpcVerifier]::Hash($Native.Ncer) -and $shape.NcgrSHA256 -ieq [DqixGpcVerifier]::Hash($Native.Ncgr)) 'Native layout member hashes differ.'
        $objects=@($Native.Objects|Where-Object Cell -eq $Entry.Index)
        Assert-Symbol ($objects.Count -eq $shape.Objects.Count) 'Native object count differs.'
        for($i=0;$i -lt $objects.Count;$i++){
            foreach($field in @('Cell','Part','X','Y','Width','Height','Selector','Bank','AttributeOffset','Mapping')){
                Assert-Symbol ([int]$shape.Objects[$i][$field] -eq $objects[$i].$field) "Native numeric layout field differs: $($Entry.Id) $field"
            }
            foreach($field in @('FlipX','FlipY')){
                Assert-Symbol ([Convert]::ToBoolean($shape.Objects[$i][$field]) -eq $objects[$i].$field) "Native boolean layout field differs: $($Entry.Id) $field"
            }
        }
    }
    $minX=($objects.X|Measure-Object -Minimum).Minimum;$minY=($objects.Y|Measure-Object -Minimum).Minimum
    $maxX=($objects|ForEach-Object {$_.X+$_.Width}|Measure-Object -Maximum).Maximum
    $maxY=($objects|ForEach-Object {$_.Y+$_.Height}|Measure-Object -Maximum).Maximum
    Assert-Symbol ($Entry.Width -eq $maxX-$minX -and $Entry.Height -eq $maxY-$minY) 'Native crop dimensions differ.'
    if($layout.ContainsKey('Mapping')){Assert-Symbol ([int]$layout.Mapping -eq 2) 'Unsupported mapping.'}
    if($layout.ContainsKey('SelectorByteScale')){Assert-Symbol ([int]$layout.SelectorByteScale -eq 128) 'Unsupported selector byte scale.'}
}
function Read-SymbolLayoutText([string]$Text) {
    [Web.Script.Serialization.JavaScriptSerializer]::new().DeserializeObject($Text)
}
function Get-SymbolBattleApproval([string]$Workspace,[string]$ProofDirectoryRelative,[string]$ConsumerProofSHA256,[string]$NativeInstructionsSHA256,$Native) {
    $proof=[DqixSymbolLibrary]::RelativeFile($Workspace,$ProofDirectoryRelative)
    $consumer=Join-Path $proof 'subset-proof.private\consumer-proof.private.json'
    $instructions=Join-Path $proof 'native-battle-instructions.private.csv'
    Assert-SymbolHash $consumer $ConsumerProofSHA256
    Assert-SymbolHash $instructions $NativeInstructionsSHA256
    $serializer=[Web.Script.Serialization.JavaScriptSerializer]::new();$serializer.MaxJsonLength=16*1024*1024
    $bindings=$serializer.Deserialize([IO.File]::ReadAllText((Join-Path $proof 'subset-proof.private\palette-bindings.private.json')),[DqixPaletteContexts+Binding[]])
    $resources=[Collections.Generic.Dictionary[string,byte[]]]::new([StringComparer]::Ordinal)
    $resources.Add('battle-root',$Native.Root)
    $resources.Add('native-consumer',[IO.File]::ReadAllBytes($instructions))
    $resources.Add('reviewed-context',[IO.File]::ReadAllBytes($consumer))
    $pins=Import-Csv (Join-Path $proof 'subset-proof.private\approved-binding-pins.private.csv')
    $renders=Import-Csv (Join-Path $proof 'subset-proof.private\verified-renders.private.csv')
    $approved=@{};$cells=@(21,22,23,24,26,27,28,29);$banks=@(11,13,11,13,15,12,12,13)
    Assert-Symbol ($renders.Count -eq 8 -and $pins.Count -eq 8 -and $bindings.Length -eq 8) 'Bounded subset approval requires exactly eight contexts.'
    for($i=0;$i -lt $cells.Count;$i++){
        $id='sub-battle-status-cell{0:D3}-original-bank-loaded' -f $cells[$i]
        $pin=@($pins|Where-Object Id -eq $id);$render=@($renders|Where-Object ContextId -eq $id)
        Assert-Symbol ($pin.Count -eq 1 -and $render.Count -eq 1) 'External subset approval missing or duplicated.'
        $binding=@($bindings|Where-Object Id -eq $id)[0]
        $resolved=[DqixPaletteContexts]::Resolve($id,$bindings,$pin[0].BindingSHA256,$resources)
        $obj=@($Native.Objects|Where-Object Cell -eq $cells[$i])
        Assert-Symbol ($obj.Count -eq 1 -and $obj[0].X -eq -8 -and $obj[0].Y -eq 0 -and $obj[0].Bank -eq $banks[$i] -and $resolved.Engine -eq 'sub' -and $resolved.Bank -eq $banks[$i]) 'Scoped native geometry/engine/bank differs.'
        Assert-Symbol ([int]$render[0].Cell -eq $cells[$i] -and [int]$render[0].Bank -eq $banks[$i] -and [int]$render[0].Selector -eq $obj[0].Selector -and [int]$render[0].SelectorByteScale -eq 128 -and [int]$render[0].NcgrPixelOffset -eq $Native.Tiles.PixelOffset -and [int]$render[0].PaletteOffset -eq $binding.PaletteOffset -and $render[0].PaletteRangeSHA256 -ieq $resolved.PaletteRangeSHA256) 'Render receipt does not match original raw geometry/bank.'
        $approved[$cells[$i]]=@{Context=$resolved;Object=$obj[0];Render=$render[0];Pin=$pin[0].BindingSHA256}
    }
    $approved
}
