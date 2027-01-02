[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'avalonia-headless/DqixAvaloniaHeadless.csproj'
$dotnet = if (![string]::IsNullOrWhiteSpace($env:DQIX_DOTNET) -and (Test-Path -LiteralPath $env:DQIX_DOTNET -PathType Leaf)) {
    $env:DQIX_DOTNET
} elseif (![string]::IsNullOrWhiteSpace($env:LOCALAPPDATA) -and (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'dotnet10/dotnet.exe') -PathType Leaf)) {
    Join-Path $env:LOCALAPPDATA 'dotnet10/dotnet.exe'
} else {
    'dotnet'
}
& $dotnet run --configuration Release --project $project
if ($LASTEXITCODE -ne 0) { throw "Avalonia.Headless test failed with exit code $LASTEXITCODE." }
