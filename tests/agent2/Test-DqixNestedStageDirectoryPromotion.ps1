[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot 'NestedStageDirectoryPromotion\NestedStageDirectoryPromotion.csproj'
$service = Get-Content -LiteralPath (Join-Path $repo 'src\DqixDesktop\Preparation\PrepareService.cs') -Raw
if ($service -notmatch 'PreparationTransaction\.PromoteStagedDirectory\(staging,\s*target\)') {
    throw 'PrepareService does not use the tested staged-directory promotion helper.'
}
$dotnet = if (Test-Path -LiteralPath 'J:\.dotnet-sdk10\dotnet.exe') {
    'J:\.dotnet-sdk10\dotnet.exe'
} else {
    (Get-Command dotnet -ErrorAction Stop).Source
}

& $dotnet run --project $project --configuration Release --verbosity quiet
if ($LASTEXITCODE -ne 0) {
    throw "Nested stage directory promotion test failed with exit code $LASTEXITCODE."
}
