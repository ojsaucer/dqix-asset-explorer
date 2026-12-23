[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$UnpackedDirectory,
    [Alias('OutputDirectory')][string]$OutputPath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if($UnpackedDirectory -and !$RomRoot){$RomRoot=$UnpackedDirectory}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputPath) { throw 'Evidence output must be fresh.' }
if (!('DqixContextRefinement20261012' -as [type])) {
    Add-Type -Path @("$PSScriptRoot\..\src\DqixDesktop\Containers\DqixAssetContainers.cs", "$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixContextRefinement20261012.cs")
}
$unpacked = (Resolve-Path -LiteralPath $RomRoot).Path
$records = [Collections.Generic.List[object]]::new()
$archives = [Collections.Generic.List[object]]::new()
foreach ($file in (Get-ChildItem -LiteralPath "$unpacked\data\data\scenario" -Filter '*.npc' -File | Sort-Object Name)) {
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    try { $cast = [DqixContextRefinement20261012]::ReadCast([IO.File]::ReadAllBytes($file.FullName)) }
    catch { throw "Cast archive $($file.Name): $($_.Exception.Message)" }
    $archives.Add([pscustomobject]@{ Source="data\scenario\$($file.Name)"; Path=$file.FullName; SHA256=$hash; NamedRecords=$cast.Count })
    foreach ($record in $cast) {
        $sprite = "$unpacked\data\data\ani\$($record.Name).spr"
        $records.Add([pscustomobject]@{
            Source="data\scenario\$($file.Name)"; SourceSHA256=$hash
            MemberIndex=$record.MemberIndex; RecordOffset=$record.RecordOffset
            CharacterId=$record.CharacterId; Kind=$record.Kind; Name=$record.Name
            SpriteSource=$(if ($record.Kind -eq 0 -and (Test-Path -LiteralPath $sprite -PathType Leaf)) { "data\ani\$($record.Name).spr" } else { '' })
            SpriteSHA256=$(if ($record.Kind -eq 0 -and (Test-Path -LiteralPath $sprite -PathType Leaf)) { (Get-FileHash -LiteralPath $sprite -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' })
        })
    }
    if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() -cne $hash) {
        throw 'Original cast archive changed during extraction.'
    }
}
[IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputPath)) | Out-Null
$records | Export-Csv -LiteralPath "$OutputPath\cast-records.csv" -NoTypeInformation -Encoding UTF8
$archives | Export-Csv -LiteralPath "$OutputPath\cast-archives.csv" -NoTypeInformation -Encoding UTF8
[ordered]@{
    SchemaVersion=1; DecompCommit='cfa6f3853d38bec8283798dde99c1dc13ead5c13'
    WikiCommit='35ff9d3ef01aa51256568e4b4e45460b9ab316d8'
    Archives=$archives.Count; NamedRecords=$records.Count
    VerifiedSpriteSources=@($records | Where-Object SpriteSource | Select-Object -ExpandProperty SpriteSource -Unique).Count
    Evidence='Strict local USA NARC names and authoritative Script instruction framing; cast tag 3, five parameters, parameter 1 kind 0, parameter 3 exact source name and existing SPR source SHA256. No individual character identity inferred.'
    DocumentationCorrection='The wiki old fixed-four-byte framing mistakes the second type byte and padding 0xFFFFFF01 for a parameter. Pinned Script::GetInstructionParamsOffset establishes an eight-byte header for five parameters. RegisterNode02064d48 reads id, kind, unused string, name, flag at parameter indexes 0 through 4.'
    References=@('Area-Cast.md:5-30 (context only; legacy slot framing corrected)','src/Combat/Overlay_17/func_ov017_021a2c14.cpp:72-122','src/Resource/Script.cpp:105-205','src/Combat/Main/RegisterNode02064d48.cpp:30-62')
    PublicationPerformed=$false
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$OutputPath\cast-summary.json" -Encoding UTF8
Write-Host "Extracted $($records.Count) named records from $($archives.Count) unchanged USA cast archives."
