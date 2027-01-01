[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$sdk10 = 'J:\dotnet-sdk-10\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $sdk10) { $sdk10 } else { (Get-Command dotnet -ErrorAction Stop).Source }
$evidence = 'J:\dqix-export-package-2027-01-01\evidence'
New-Item -ItemType Directory -Force -Path $evidence | Out-Null
& $dotnet run --project (Join-Path $PSScriptRoot 'DqixMonsterPackageProof\DqixMonsterPackageProof.csproj') -c Release -- $evidence
if ($LASTEXITCODE -ne 0) { throw "Monster export package proof failed with exit code $LASTEXITCODE" }
