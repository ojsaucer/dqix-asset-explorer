[CmdletBinding()]
param(
    [string]$TestRoot
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$TestRoot){$TestRoot=(Join-Path (Split-Path -Parent $PSScriptRoot) 'TEST_PRIVATE_VALIDATION')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$run = Join-Path $TestRoot ([Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$results = [Collections.Generic.List[object]]::new()
function Assert([string]$name, [bool]$condition) {
    if (!$condition) { throw "FAIL: $name (artifacts: $run)" }
    $results.Add([pscustomobject]@{ Test = $name; Passed = $true })
}
function Rejected([string]$message) {
    $rejected = $false
    try { & "$PSScriptRoot\Continue-DqixPrivateValidation.ps1" -WorkDirectory $run -ValidationOnly }
    catch { $rejected = $_.Exception.Message -like $message }
    Assert $message $rejected
    $state = Get-Content -LiteralPath "$run\private-validation.json" -Raw | ConvertFrom-Json
    Assert 'Failed run replaces any prior success status' ($state.Status -eq 'failed' -and !$state.PublicationPerformed)
}
& "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" `
    -CandidateDirectory "$PSScriptRoot\..\TEXTURE_CANDIDATES_SAMPLE2" -OutputDirectory "$run\metadata"
& "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" `
    -CandidatePath "$run\metadata\candidates.csv" -ReviewPath "$run\metadata\review.csv" -OutputDirectory "$run\library"
$inputs = @()
foreach ($path in @("$run\metadata\candidates.csv", "$run\metadata\review.csv",
    "$PSScriptRoot\Test-CuratedDqixLibrary.ps1", "$PSScriptRoot\..\src\DqixDesktop\DqixTextureCatalog.cs")) {
    $inputs += @{ Path = $path; Hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
@{ Inputs = $inputs; Recovery = '' } | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath "$run\fingerprint.json" -Encoding UTF8
foreach ($stage in @('combined', 'context', 'metadata')) {
    @{ Stage = $stage; Artifacts = @($inputs[0], $inputs[1]) } | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath "$run\$stage.complete.json" -Encoding UTF8
}
$manifest = "$run\metadata\candidates.csv"
$original = [IO.File]::ReadAllBytes($manifest)
try {
    [IO.File]::AppendAllText($manifest, 'changed input')
    Rejected '*Original pipeline input changed or missing*'
}
finally { [IO.File]::WriteAllBytes($manifest, $original) }
$marker = "$run\context.complete.json"
$originalMarker = [IO.File]::ReadAllBytes($marker)
try {
    $checkpoint = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    $checkpoint.Artifacts[0].Hash = 'invalid hash'
    $checkpoint | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $marker -Encoding UTF8
    Rejected '*Preparation checkpoint artifact changed or missing*'
}
finally { [IO.File]::WriteAllBytes($marker, $originalMarker) }
$summaryPath = "$run\library\summary.json"
$originalSummary = [IO.File]::ReadAllBytes($summaryPath)
try {
    $summary = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
    $summary.CopyFailures = 1
    $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
    Rejected '*construction summary is not eligible*'
}
finally { [IO.File]::WriteAllBytes($summaryPath, $originalSummary) }
$before = (Get-FileHash -LiteralPath "$run\library\assets.csv" -Algorithm SHA256).Hash
& "$PSScriptRoot\Continue-DqixPrivateValidation.ps1" -WorkDirectory $run -ValidationOnly
$state = Get-Content -LiteralPath "$run\private-validation.json" -Raw | ConvertFrom-Json
Assert 'Existing PNG construction is reused without rebuilding manifests' `
    ((Get-FileHash -LiteralPath "$run\library\assets.csv" -Algorithm SHA256).Hash -ceq $before)
Assert 'Private validation explicitly distinguishes artifact and coverage results' `
    ($state.Status -eq 'artifact-validated' -and $state.ArtifactValidated -and !$state.CoverageAudited)
Assert 'Validation cannot authorize or perform public publication' `
    (!$state.PublicPublicationAuthorized -and !$state.PublicationPerformed -and !$state.FullyExported)
Assert 'Validation-only mode does not create coverage output' (!(Test-Path -LiteralPath "$run\coverage"))
$asset = Import-Csv -LiteralPath "$run\library\assets.csv" | Select-Object -First 1
$canonical = Join-Path "$run\library" $asset.Path.Replace('/', '\')
[IO.File]::WriteAllText($canonical, 'deliberately invalid PNG')
Rejected '*Curated library validation failed*'
$validation = Get-Content -LiteralPath "$run\library\validation.json" -Raw | ConvertFrom-Json
Assert 'Changed canonical bytes are rejected rather than trusting earlier validation' (!$validation.Passed)
$lock = [IO.File]::Open("$run\run.lock", 'Open', 'ReadWrite', 'None')
$lock.Dispose()
Assert 'Exclusive pipeline lock is released after failure' $true
$results | Export-Csv -LiteralPath "$run\assertions.csv" -NoTypeInformation -Encoding UTF8
Write-Host "$($results.Count) private-validation assertions passed. Artifacts: $run"
