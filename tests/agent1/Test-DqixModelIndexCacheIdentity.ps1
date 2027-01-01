[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot 'DqixModelIndexCacheIdentity\DqixModelIndexCacheIdentity.csproj'
$dotnet = if (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' } else { 'dotnet' }
& $dotnet run --configuration Release --project $project
if ($LASTEXITCODE -ne 0) { throw "Model index cache identity test failed with exit code $LASTEXITCODE." }
