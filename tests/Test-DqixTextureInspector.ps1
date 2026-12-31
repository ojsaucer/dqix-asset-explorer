param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$Workspace = [IO.Path]::GetFullPath($Workspace)
$RomPath = [IO.Path]::GetFullPath($RomPath)
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
New-Item -ItemType Directory -Path $EvidenceDirectory -Force | Out-Null
$compileScript = Join-Path $repo 'scripts\CompileAll2.ps1'
if ($null -eq ('DqixTextureInspector' -as [type])) { . $compileScript }
$logPath = Join-Path $EvidenceDirectory 'texture-inspector-run.log'
Start-Transcript -LiteralPath $logPath -Force | Out-Null
$checks = 0
$failures = 0

function Assert([bool]$condition, [string]$label) {
    $script:checks++
    if ($condition) { Write-Host "PASS $label" }
    else { $script:failures++; Write-Host "FAIL $label" }
}
function Same-Bytes([byte[]]$left, [byte[]]$right) {
    if ($null -eq $left -or $null -eq $right -or $left.Length -ne $right.Length) { return $false }
    for ($i = 0; $i -lt $left.Length; $i++) { if ($left[$i] -ne $right[$i]) { return $false } }
    return $true
}
function Add-Ref([System.Collections.Generic.List[DqixTextureInspectorModelRef]]$list, [string]$id, [string]$path) {
    $list.Add([DqixTextureInspectorModelRef]::FromMemberPath($id, $path))
}

try {
    $identityPath = Join-Path $Workspace 'preparation-identity.json'
    if (!(Test-Path -LiteralPath $identityPath -PathType Leaf)) { throw "Prepared workspace identity missing: $identityPath" }
    $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
    $romHash = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Assert ($identity.RomSHA256 -eq $romHash) 'prepared checkpoint is bound to the supplied USA ROM hash'

    $profilePath = Join-Path $repo 'data\monster-profiles-2026-12-29.json'
    $profileIndex = Get-Content -LiteralPath $profilePath -Raw | ConvertFrom-Json
    Assert ($profileIndex.romSHA256 -eq $romHash) 'monster source index has the same real-ROM hash'
    $inventory = New-Object 'System.Collections.Generic.List[DqixTextureInspectorModelRef]'
    foreach ($profile in $profileIndex.profiles) {
        $modelLink = $profile.model.relationships | Where-Object { $_.type -eq 'model' } | Select-Object -First 1
        if ($null -ne $modelLink -and -not [string]::IsNullOrWhiteSpace($modelLink.source)) {
            Add-Ref $inventory $profile.entityId $modelLink.source
        }
    }
    $selected = New-Object 'System.Collections.Generic.List[DqixTextureInspectorModelRef]'
    foreach ($code in @('z045b','z000a','z084b','z045a','b112a','b105a')) {
        $profile = $profileIndex.profiles | Where-Object { $_.fields.modelCode.Value -ceq $code } | Select-Object -First 1
        if ($null -eq $profile) { throw "Requested monster model code is absent from verified profile index: $code" }
        $modelLink = $profile.model.relationships | Where-Object { $_.type -eq 'model' } | Select-Object -First 1
        if ($null -eq $modelLink) { throw "Verified model relationship absent for $code" }
        Add-Ref $selected $profile.entityId $modelLink.source
    }
    # Two historically pink player-part contexts are deliberately present. Their material references
    # remain visibly unresolved unless the approved same-container rule proves a bank.
    Add-Ref $selected 'pink-player-pd:d_h170c' 'UNPACKED/data/data/pack_lv5/chara_pd.gp2!d_h170c.nsbmd'
    Add-Ref $selected 'pink-player-pc:p_h010f' 'UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_h010f.nsbmd'
    Add-Ref $inventory 'pink-player-pd:d_h170c' 'UNPACKED/data/data/pack_lv5/chara_pd.gp2!d_h170c.nsbmd'
    Add-Ref $inventory 'pink-player-pc:p_h010f' 'UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_h010f.nsbmd'

    Assert ($selected.Count -eq 8) 'eight selected contexts cover pink-cohort player parts and normal monster models'
    $inspector = New-Object DqixTextureInspector($Workspace)
    $results = $inspector.InspectMany($selected.ToArray(), $inventory.ToArray())
    Assert ($results.Count -eq 8) 'native inspector returned one result for each selected context'
    $table = New-Object System.Collections.Generic.List[object]
    $ruleChosen = 0
    $bindingDetails = New-Object System.Collections.Generic.List[object]
    foreach ($result in $results) {
        Assert ($result.MaterialBindingCount -eq $result.Bindings.Count -and $result.MaterialBindingCount -gt 0) "$($result.ModelId): exact material binding count"
        Assert ($result.PartCount -gt 0 -and $result.TriangleCount -gt 0) "$($result.ModelId): native part and triangle counts"
        Assert ($result.UniqueTextureMemberCount -eq $result.Textures.Count) "$($result.ModelId): unique texture count is member identities"
        Assert ($result.UniquePaletteCount -eq $result.Palettes.Count) "$($result.ModelId): unique palette count is member identities"
        foreach ($binding in $result.Bindings) {
            if ($binding.Provenance -like 'rule-chosen*') {
                $ruleChosen++
                Assert ($binding.CandidateCount -gt 0 -and -not [string]::IsNullOrWhiteSpace($binding.ChosenBankIdentity)) "$($result.ModelId): rule-chosen record carries candidate count and bank identity"
            }
            if ($binding.State -eq 'Verified') {
                Assert ($null -ne $binding.MaterialNameSource -and $binding.MaterialNameSource.ByteOffset -ge 0 -and $binding.MaterialNameSource.ByteLength -eq 16) "$($result.ModelId): exact material name source path and offset"
                Assert ($null -ne $binding.TextureSource -and $binding.TextureSource.ByteOffset -ge 0) "$($result.ModelId): verified texture has exact source path and offset"
                if ($binding.PaletteName.Length -gt 0) {
                    Assert ($null -ne $binding.PaletteSource -and $binding.PaletteSource.ByteOffset -ge 0) "$($result.ModelId): verified palette has exact source path and offset"
                }
            }
        }
        foreach ($textureEntry in $result.Textures) {
            Assert ($textureEntry.Width -gt 0 -and $textureEntry.Height -gt 0 -and $textureEntry.FormatCode -ge 1 -and $textureEntry.FormatCode -le 7) "$($result.ModelId): decoded dimensions and stored format code"
            Assert ($textureEntry.BitDepth -gt 0 -and -not [string]::IsNullOrWhiteSpace($textureEntry.FormatName) -and -not [string]::IsNullOrWhiteSpace($textureEntry.StoredTiling)) "$($result.ModelId): format name, bit depth and stored tiling"
            foreach ($paletteEntry in $textureEntry.Palettes) {
                Assert ($paletteEntry.EntryCount -gt 0 -and $paletteEntry.Source.ByteLength -eq $paletteEntry.EntryCount * 2) "$($result.ModelId): palette entry count equals the exact 16-bit source range"
            }
        }
        $detail = $result.Bindings | Where-Object { $_.State -eq 'Verified' } | Select-Object -First 1
        if ($null -eq $detail) { $detail = $result.Bindings | Select-Object -First 1 }
        $table.Add([pscustomobject]@{
            Model = $result.ModelId
            Parts = $result.PartCount
            Triangles = $result.TriangleCount
            MaterialBindings = $result.MaterialBindingCount
            UniqueTextureMembers = $result.UniqueTextureMemberCount
            UniquePalettes = $result.UniquePaletteCount
            OneBinding = ('m{0} {1} -> {2} / {3} [{4}]' -f $detail.MaterialIndex,$detail.MaterialName,$detail.TextureName,$detail.PaletteName,$detail.Provenance)
            BindingState = $detail.State
        })
        foreach ($binding in $result.Bindings) {
            $bindingDetails.Add([pscustomobject]@{
                ModelId=$result.ModelId; MaterialIndex=$binding.MaterialIndex; MaterialName=$binding.MaterialName;
                MaterialNameBytesHex=$binding.MaterialNameBytesHex; TextureName=$binding.TextureName; PaletteName=$binding.PaletteName;
                State=$binding.State; Provenance=$binding.Provenance; Reason=$binding.Reason; CandidateCount=$binding.CandidateCount;
                ChosenBankIdentity=$binding.ChosenBankIdentity; TextureIdentity=$binding.TextureIdentity; PaletteIdentity=$binding.PaletteIdentity; MaterialNameSource=$binding.MaterialNameSource;
                TextureSource=$binding.TextureSource; PaletteSource=$binding.PaletteSource
            })
        }
    }
    Write-Host 'MODEL | MATERIAL BINDINGS | UNIQUE TEXTURE MEMBERS | UNIQUE PALETTES | ONE SOURCE-BOUND MATERIAL DETAIL'
    $table | Format-Table -Wrap | Out-String -Width 240 | Write-Host
    Assert ($ruleChosen -gt 0) 'approved rule-chosen bank path exercised by selected no-TEX0 player models'

    $admire = $results | Where-Object { $_.ModelId -eq 'monster:0127' } | Select-Object -First 1
    if ($null -eq $admire) { $admire = $results | Where-Object { $_.ModelId -like 'monster:*' -and $_.Bindings.Count -gt 0 } | Select-Object -First 1 }
    $uvCount = if ($null -ne $admire) { $admire.UvTriangles.Count } else { 0 }
    Assert ($null -ne $admire -and $uvCount -gt 0) 'Admire model exposes decoded per-triangle UV ranges in texture-pixel coordinates'
    Assert ($admire.PartCount -eq 4 -and $admire.TriangleCount -eq 153 -and $admire.MaterialBindingCount -eq 4 -and $admire.UniqueTextureMemberCount -eq 4) 'Admire z045b reconciles 4 native parts, 153 triangles, 4 material bindings and 4 exact texture members'

    $exportResult = $results | Where-Object { $_.Textures.Count -gt 0 -and $_.Textures[0].Palettes.Count -gt 0 } | Select-Object -First 1
    if ($null -eq $exportResult) { $exportResult = $results | Where-Object { $_.Textures.Count -gt 0 } | Select-Object -First 1 }
    if ($null -eq $exportResult) { throw 'No verified bound texture exists in the eight-model real-ROM sample for export proof.' }
    $texture = $exportResult.Textures[0]
    $palette = if ($texture.Palettes.Count -gt 0) { $texture.Palettes[0] } else { $null }
    $stem = Join-Path $EvidenceDirectory 'first-verified-texture'
    $stored = [DqixTextureInspector]::ExportStoredBytes($texture,$stem)
    $sourceData = [DqixTextureInspector]::ReadSourceSegment($Workspace,$texture.Source,$false)
    $writtenData = [IO.File]::ReadAllBytes($stored.TexelDataPath)
    Assert (Same-Bytes $sourceData $writtenData) 'stored texture texel bytes are byte-equal to the reported source member range'
    if ($texture.Source.ExtraByteLength -gt 0) {
        $sourceExtra = [DqixTextureInspector]::ReadSourceSegment($Workspace,$texture.Source,$true)
        $writtenExtra = [IO.File]::ReadAllBytes($stored.ExtraDataPath)
        Assert (Same-Bytes $sourceExtra $writtenExtra) '4x4 extra selector bytes are byte-equal to the reported source member range'
    } else {
        Assert ((Get-Item -LiteralPath $stored.ExtraDataPath).Length -eq 0) 'non-4x4 stored texture has an empty extra-byte segment'
    }
    $pngPath = Join-Path $EvidenceDirectory 'first-verified-texture.png'
    [DqixTextureInspector]::ExportPng($texture,$palette,$pngPath)
    $expectedRgba = [DqixTextureInspector]::DecodedRgbaSHA256($texture,$palette)
    $bitmap = New-Object Drawing.Bitmap($pngPath)
    try { $actualRgba = [DqixTextureExport]::NativeRgbaHash($bitmap) } finally { $bitmap.Dispose() }
    Assert ($expectedRgba -eq $actualRgba) 'PNG export decodes to the exact native RGBA pixels'

    $tablePath = Join-Path $EvidenceDirectory 'model-counts.csv'
    $table | Export-Csv -LiteralPath $tablePath -NoTypeInformation -Encoding UTF8
    $textureDetails = @()
    foreach ($result in $results) {
        foreach ($textureEntry in $result.Textures) {
            $textureDetails += [ordered]@{
                ModelId=$result.ModelId; Identity=$textureEntry.Identity; Name=$textureEntry.Name; Width=$textureEntry.Width; Height=$textureEntry.Height;
                FormatCode=$textureEntry.FormatCode; FormatName=$textureEntry.FormatName; BitDepth=$textureEntry.BitDepth; StoredTiling=$textureEntry.StoredTiling;
                Source=$textureEntry.Source; UsedByModelIds=$textureEntry.UsedByModelIds.ToArray();
                Palettes=@($textureEntry.Palettes | ForEach-Object { [ordered]@{Identity=$_.Identity;Name=$_.Name;EntryCount=$_.EntryCount;Source=$_.Source} })
            }
        }
    }
    $selectedEvidence = @()
    foreach ($reference in $selected) {
        $selectedEvidence += [ordered]@{ ModelId=$reference.ModelId; ArchiveRelativePath=$reference.ArchiveRelativePath; MemberPath=$reference.MemberPath }
    }
    $paletteIdentity = $null
    if ($null -ne $palette) { $paletteIdentity = $palette.Identity }
    $evidence = [ordered]@{
        SchemaVersion=1; Kind='dqix-texture-inspector-real-rom-evidence'; RomSHA256=$romHash;
        SelectedModels=$selectedEvidence; VerifiedModelInventoryCount=$inventory.Count;
        ModelCounts=$table.ToArray(); BindingDetails=$bindingDetails.ToArray();
        TextureDetails=$textureDetails;
        UVTriangleCount=$uvCount; UVCoordinateSpace='decoded NSBMD texture-pixel coordinates';
        Export=@{TextureIdentity=$texture.Identity; TextureSource=$texture.Source; PaletteIdentity=$paletteIdentity;
            TexelDataSHA256=$stored.TexelDataSHA256; ExtraDataSHA256=$stored.ExtraDataSHA256; ExpectedRgbaSHA256=$expectedRgba;
            ActualPngRgbaSHA256=$actualRgba; PngPath=$pngPath; StoredDataPath=$stored.TexelDataPath; StoredExtraPath=$stored.ExtraDataPath};
        Checks=$checks; Failures=$failures
    }
    $evidence | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'texture-inspector-evidence.json') -Encoding UTF8
    if ($failures -gt 0) { throw "$failures of $checks texture inspector checks failed." }
    Write-Host "PASS: $checks texture inspector assertions passed; selected=$($results.Count); verified rule-chosen bindings=$ruleChosen; UV triangles=$uvCount"
} finally {
    Stop-Transcript | Out-Null
}
