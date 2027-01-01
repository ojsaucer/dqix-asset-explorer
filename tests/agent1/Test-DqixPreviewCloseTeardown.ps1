[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$Workspace)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$project = Join-Path $PSScriptRoot 'DqixPreviewCloseTeardown\DqixPreviewCloseTeardown.csproj'
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Prepared workspace is missing: $Workspace" }
$dotnet = if ($env:DOTNET_EXE) { $env:DOTNET_EXE } elseif (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' } else { 'dotnet' }
$run = Join-Path $env:LOCALAPPDATA ('Temp\dqix-preview-close-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
[IO.Directory]::CreateDirectory($run) | Out-Null
& $dotnet run --configuration Release --project $project -- $Workspace $run
if ($LASTEXITCODE -ne 0) { throw "Preview close teardown regression failed with exit code $LASTEXITCODE." }
