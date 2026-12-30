[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$token = [Threading.CancellationToken]::None
$root = Split-Path -Parent $OutputPath
[IO.Directory]::CreateDirectory($root) | Out-Null
$checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
$buildRoot = Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
if (![IO.Path]::IsPathRooted([string]$checkpoint.DataWorkspace)) { $checkpoint.DataWorkspace = [IO.Path]::GetFullPath((Join-Path $buildRoot ([string]$checkpoint.DataWorkspace))) }
if (![IO.Path]::IsPathRooted([string]$checkpoint.ManifestDirectory)) { $checkpoint.ManifestDirectory = [IO.Path]::GetFullPath((Join-Path $buildRoot ([string]$checkpoint.ManifestDirectory))) }
if ($checkpoint.PSObject.Properties['ResourcePackages']) { $checkpoint.PSObject.Properties.Remove('ResourcePackages') }
$startupPath = Join-Path $root 'same-container-checkpoint.json'
$checkpoint | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $startupPath -Encoding UTF8
$startup = & (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupPath `
    -CacheDirectory (Join-Path $root 'same-container-startup-cache') `
    -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken $token
try {
    $library = $startup.Library
    $options = $library.ModelOptions
    $options.ConverterPath = Join-Path $root 'apicula-not-installed.exe'
    $resources = [DqixModelResources]::new($library,$options)
    $index = $resources.BuildIndex($token,$null)
    $requested = @('d_h170c.nsbmd','d_h170a.nsbmd','d_h000c.nsbmd','d_h000a.nsbmd','p_h010f.nsbmd','p_h010a.nsbmd')
    $results = [Collections.Generic.List[object]]::new()
    foreach ($memberName in $requested) {
        $context = @($index.Contexts | Where-Object { [IO.Path]::GetFileName([string]$_.NativePath) -ieq $memberName } | Select-Object -First 1)[0]
        if (!$context) { throw "Semantic context missing for $memberName" }
        $sourceArchive = ([string]$context.Source -split '\s*>\s*')[0]
        $archivePath = Join-Path (Join-Path $checkpoint.DataWorkspace 'UNPACKED\data') $sourceArchive
        $archiveBytes = [IO.File]::ReadAllBytes($archivePath)
        $archive = [DqixGpcVerifier]::Read($archiveBytes)
        $modelMembers = @($archive.Members | Where-Object { $_.Name -ieq $memberName })
        if ($modelMembers.Count -ne 1) { throw "Expected one exact GP2 model member for $memberName; found $($modelMembers.Count)." }
        $modelMember = $modelMembers[0]
        $memberHash = [DqixGpcVerifier]::Hash($modelMember.Data)
        if ($memberHash -ine [string]$context.NativeSHA256) { throw "GP2 member hash differs from the semantic index for $memberName." }
        $model = [DqixNsbmd]::Read($modelMember.Data,$memberName)
        $materialResults = [Collections.Generic.List[object]]::new()
        foreach ($material in $model.Materials) {
            $candidates = [Collections.Generic.List[object]]::new()
            foreach ($bank in @($archive.Members | Where-Object { $_.Name -match '(?i)\.nsbtx$' })) {
                $probe = [DqixNsbmdModel]::new()
                $probe.ModelName = $model.ModelName
                $probe.Materials.Add($material)
                $names = [Collections.Generic.List[string]]::new()
                $names.Add([string]$material.TextureName)
                try { $added = [DqixNsbtx]::AttachNames($bank.Data,$probe,($archivePath + '!' + $bank.Name),$names) }
                catch { continue }
                if ($added -lt 1) { continue }
                $texture = $probe.FindTexture([string]$material.TextureName)
                $paletteHits = @($probe.PaletteNames | Where-Object { [string]::Equals([string]$_,[string]$material.PaletteName,[StringComparison]::Ordinal) })
                $pixels = 0
                if ($texture -and $texture.Rgba) { $pixels = [int]($texture.Rgba.Length / 4) }
                $rgbaHash = $null
                if ($texture -and $texture.Rgba) { $sha = [Security.Cryptography.SHA256]::Create(); try { $rgbaHash = [BitConverter]::ToString($sha.ComputeHash($texture.Rgba)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() } }
                $candidates.Add([ordered]@{bankMember=$bank.Name;bankMemberIndex=$bank.Index;bankMemberSha256=[DqixGpcVerifier]::Hash($bank.Data);textureName=$texture.Name;format=$texture.Format;width=$texture.Width;height=$texture.Height;decodedPixels=$pixels;rgbaSha256=$rgbaHash;paletteName=$material.PaletteName;matchingPaletteNames=$paletteHits.Count;paletteCount=$probe.Palettes.Count;rgbaBytes=($(if ($texture.Rgba) {$texture.Rgba.Length} else {0}))})
            }
            $materialResults.Add([ordered]@{materialIndex=$material.Index;materialName=$material.Name;textureName=$material.TextureName;paletteName=$material.PaletteName;sourceArchive=$sourceArchive;sourceArchiveSignature=$archive.Signature;modelMemberIndex=$modelMember.Index;modelMemberSha256=$memberHash;matchingBankCount=$candidates.Count;matchingBanks=$candidates.ToArray()})
        }
        $ownTextures = @($model.Textures | ForEach-Object { $ownHash = $null; if ($_.Rgba) { $ownSha = [Security.Cryptography.SHA256]::Create(); try { $ownHash = [BitConverter]::ToString($ownSha.ComputeHash($_.Rgba)).Replace('-', '').ToLowerInvariant() } finally { $ownSha.Dispose() } }; [ordered]@{index=$_.Index;name=$_.Name;format=$_.Format;width=$_.Width;height=$_.Height;pixelCount=($(if ($_.Rgba) {$_.Rgba.Length / 4} else {0}));rgbaSha256=$ownHash;paletteIndex=$_.PaletteIndex;paletteCount=$_.PaletteCount} })
        $productionBindings = [Collections.Generic.List[object]]::new()
        $actualBindings = $resources.ResolveExportBindings($context,$token)
        foreach ($actual in $actualBindings) {
            try { $productionBindings.Add([ordered]@{material=$actual.Material;textureName=$actual.TextureName;paletteName=$actual.PaletteName;textured=$actual.Textured;provenance=$actual.Provenance;candidateCount=$actual.BindingCandidateCount;chosenBankIdentity=$actual.ChosenBankIdentity;pixelSha256=$actual.ContentSHA256;reason=$actual.Reason}) }
            finally { $actual.Dispose() }
        }
        $results.Add([ordered]@{modelMember=$memberName;modelName=$model.ModelName;source=$context.Source;sourceArchive=$sourceArchive;modelMemberIndex=$modelMember.Index;modelMemberSha256=$memberHash;ownTex0Count=$ownTextures.Count;ownTextures=$ownTextures;materials=$materialResults.ToArray();productionBindings=$productionBindings.ToArray()})
    }
    $mapContext = @($index.Contexts | Where-Object { [string]$_.Source -like 'data\map\B01M05.amdj > B01M0500.nsbmd*' } | Select-Object -First 1)[0]
    $mapCheck = $null
    if ($mapContext) {
        $mapRows = [Collections.Generic.List[object]]::new()
        $mapBindings = $resources.ResolveExportBindings($mapContext,$token)
        foreach ($mapBinding in $mapBindings) { try { $mapRows.Add([ordered]@{material=$mapBinding.Material;textureName=$mapBinding.TextureName;provenance=$mapBinding.Provenance;reason=$mapBinding.Reason;textured=$mapBinding.Textured}) } finally { $mapBinding.Dispose() } }
        $mapCheck = [ordered]@{source=$mapContext.Source;bindingCount=$mapRows.Count;bindings=$mapRows.ToArray()}
    }
    [ordered]@{schemaVersion=1;proof='exact GP2 archive member co-residency + exact BMD0 texture/palette names + NSBTX decode';results=$results.ToArray();mapControl=$mapCheck} |
        ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
    Write-Output ("models={0}; output={1}" -f $results.Count,$OutputPath)
    $results | ForEach-Object { $modelMemberName = $_.modelMember; $_.materials | ForEach-Object { [pscustomobject]@{model=$modelMemberName;material=$_.materialIndex;texture=$_.textureName;palette=$_.paletteName;candidateBanks=$_.matchingBankCount;bank=($_.matchingBanks | ForEach-Object {$_.bankMember}) -join ',';pixels=($_.matchingBanks | ForEach-Object {$_.decodedPixels}) -join ',';format=($_.matchingBanks | ForEach-Object {$_.format}) -join ','} } } | Format-Table -Wrap -AutoSize
} finally { if ($library -and $library.Catalog) { $library.Catalog.Dispose() } }
