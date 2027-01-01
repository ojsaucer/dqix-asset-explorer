[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } elseif (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')) { Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe' } elseif (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' } else { 'dotnet' }
$project = Join-Path $PSScriptRoot 'DqixPartInspectionProof\DqixPartInspectionProof.csproj'
$artifacts = 'J:\dqix-part-inspection-2027-01-01\artifacts'
& $dotnet build $project -c Release -p:UseAppHost=false --artifacts-path $artifacts
if ($LASTEXITCODE -ne 0) { throw "Part inspection proof build failed: $LASTEXITCODE" }
$assembly = Get-ChildItem -LiteralPath (Join-Path $artifacts 'bin') -Recurse -File -Filter 'DqixPartInspectionProof.dll' | Select-Object -First 1 -ExpandProperty FullName
if (!$assembly) { throw 'Part inspection proof assembly was not produced.' }
& $dotnet $assembly
if ($LASTEXITCODE -ne 0) { throw "Part inspection proof failed: $LASTEXITCODE" }
