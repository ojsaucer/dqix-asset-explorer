[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'avalonia-opengl-viewport\AvaloniaOpenGlViewport.csproj'
$dotnet = if (Test-Path -LiteralPath 'J:\dotnet-sdk-10\dotnet.exe') { 'J:\dotnet-sdk-10\dotnet.exe' } else { 'dotnet' }
& $dotnet run --configuration Release --project $project
if ($LASTEXITCODE -ne 0) { throw "Avalonia OpenGL viewport test failed with exit code $LASTEXITCODE." }
