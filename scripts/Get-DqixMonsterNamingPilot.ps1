<#
.SYNOPSIS
Read-only numeric-monster naming investigation. No extraction/preparation or viewer startup.
.DESCRIPTION
Optional reports contain private ROM-derived names/hashes. Keep them outside public bundles.
Dot-source to load the isolated helpers without investigating anything.
#>
[CmdletBinding()]
param(
    [string]$DataWorkspace,
    [string]$UnpackedRoot,
    [string]$SourceIndexPath,
    [string]$OccurrencesPath,
    [int16]$MonsterId = 2,
    [string]$Region = 'USA',
    [string]$Language = 'en',
    [string]$ValidateSourceCheckout,
    [string]$PrivateReportPath
)
$ErrorActionPreference = 'Stop'
if (-not ('DqixMonsterNamingPilot' -as [type])) {
    $helpers = @('DqixGpcVerifier.cs','DqixExportRules.cs','DqixGp2Extractor.cs','DqixAssetContainers.cs',
        'DqixTextureEvidence.cs','DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs')
    # Isolated compile list only. Existing hosts must include these in their own single compilation.
    Add-Type -Path @($helpers | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) }) `
        -ReferencedAssemblies @('System.Drawing','System.Web.Extensions')
}

function Resolve-DqixMonsterPilotCsv {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$Result,
        [Parameter(Mandatory)][string]$Path,
        [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
    )
    $leaf = $Result.NativeLeafSHA256
    $rows = [Collections.Generic.List[Collections.Generic.Dictionary[string,string]]]::new()
    # Import-Csv streams records. This is only a bounded-candidate prefilter, never evidence:
    # ResolveAssets still parses the exact decoded hash and verifies all native proof fields.
    Import-Csv -LiteralPath $Path | ForEach-Object {
        $CancellationToken.ThrowIfCancellationRequested()
        if ($_.ReplacementMetadata -and $_.ReplacementMetadata.IndexOf($leaf,[StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $row = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            foreach ($key in @('AssetId','ReplacementMetadata','SourceSHA256')) { $row.Add($key,[string]$_.$key) }
            $rows.Add($row)
        }
    }
    $get = [Func[Collections.Generic.Dictionary[string,string],string,string]] { param($row,$key) $row[$key] }
    # Windows PowerShell cannot invoke generic static methods directly; infer through reflection.
    $method = [DqixMonsterNamingPilot].GetMethod('ResolveAssets').MakeGenericMethod([Collections.Generic.Dictionary[string,string]])
    return $method.Invoke($null,[object[]]@($Result,$rows,$get,$CancellationToken))
}

if ($MyInvocation.InvocationName -eq '.') { return }
if (-not $DataWorkspace) { throw 'Specify -DataWorkspace explicitly. No preparation is started.' }
if (-not $SourceIndexPath) { $SourceIndexPath = Join-Path $PSScriptRoot '..\data\dqix-monster-naming-pilot-sources.json' }
$token = [Threading.CancellationToken]::None
if ($ValidateSourceCheckout) { [DqixMonsterNamingPilot]::ValidateSourceFiles($SourceIndexPath,$ValidateSourceCheckout,$token) }
$inputs = [DqixMonsterNamingPilot+Inputs]::new()
$inputs.DataWorkspace=$DataWorkspace; $inputs.UnpackedRoot=$UnpackedRoot; $inputs.SourceIndexPath=$SourceIndexPath
$inputs.MonsterId=$MonsterId; $inputs.Region=$Region; $inputs.Language=$Language
$result = [DqixMonsterNamingPilot]::Investigate($inputs,$token)
if ($OccurrencesPath) { $null = Resolve-DqixMonsterPilotCsv -Result $result -Path $OccurrencesPath }
if ($PrivateReportPath) {
    $output = [IO.Path]::GetFullPath($PrivateReportPath)
    $protectedWorkspace = [IO.Path]::GetFullPath($DataWorkspace).TrimEnd('\')+'\'
    $protectedUnpacked = if ($UnpackedRoot) { [IO.Path]::GetFullPath($UnpackedRoot).TrimEnd('\')+'\' } else { Join-Path $protectedWorkspace 'UNPACKED\' }
    if ($output.StartsWith($protectedWorkspace,[StringComparison]::OrdinalIgnoreCase) -or $output.StartsWith($protectedUnpacked,[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Private report must be outside the data workspace and original unpacked inputs.'
    }
    if (-not [IO.Directory]::Exists([IO.Path]::GetDirectoryName($output))) { throw 'Private report parent directory must already exist.' }
    $json = $result | ConvertTo-Json -Depth 20
    # Never overwrite. Original inputs are only opened for reading by the provider.
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json)
    $stream = [IO.FileStream]::new($output,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try { $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
}
$result
