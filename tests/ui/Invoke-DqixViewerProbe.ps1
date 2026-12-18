[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Mode,
    [Parameter(Mandatory = $true)][string]$WorkspaceRoot,
    [string]$App = '',
    [string]$Dotnet = '',
    [string]$Repo = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($Repo)) { $Repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
if ([string]::IsNullOrWhiteSpace($App)) {
    $winX64 = Join-Path $Repo 'src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'
    $plain = Join-Path $Repo 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
    if (Test-Path -LiteralPath $winX64 -PathType Leaf) { $App = $winX64 }
    elseif (Test-Path -LiteralPath $plain -PathType Leaf) { $App = $plain }
    else { $App = $winX64 }
}
if (-not (Test-Path -LiteralPath $App -PathType Leaf)) {
    throw "Build the desktop project first: $App is missing (dotnet build src/DqixDesktop/DqixDesktop.csproj -c Release -r win-x64)."
}
if ([string]::IsNullOrWhiteSpace($Dotnet)) {
    $local = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
    if (Test-Path -LiteralPath $local -PathType Leaf) { $Dotnet = $local } else { $Dotnet = 'dotnet' }
}
$probeSource = Join-Path $PSScriptRoot 'DqixViewerFixProbe.cs'
if (-not (Test-Path -LiteralPath $probeSource -PathType Leaf)) { throw "Probe source is missing: $probeSource" }
$harness = Join-Path $WorkspaceRoot 'harness'
if (Test-Path -LiteralPath $harness) { Remove-Item -LiteralPath $harness -Recurse -Force }
[void][IO.Directory]::CreateDirectory($harness)
$project = Join-Path $harness 'DqixViewerFixProbe.csproj'
$appXml = [Security.SecurityElement]::Escape($App)
$sourceXml = [Security.SecurityElement]::Escape($probeSource)
$projectText = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>
    <UseWPF>true</UseWPF>
    <PlatformTarget>x64</PlatformTarget>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>DqixViewerFixProbe</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$sourceXml" Link="Program.cs" />
    <Reference Include="DQIXAssetExplorer">
      <HintPath>$appXml</HintPath>
    </Reference>
  </ItemGroup>
</Project>
"@
[IO.File]::WriteAllText($project, $projectText, [Text.UTF8Encoding]::new($false))
$buildOutput = & $Dotnet build $project -c Release --nologo -v:q 2>&1
if ($LASTEXITCODE -ne 0) {
    throw ("Probe harness build failed (exit $LASTEXITCODE): " + (($buildOutput | ForEach-Object { [string]$_ }) -join ' '))
}
$probeDll = Join-Path $harness 'bin\Release\net10.0-windows\DqixViewerFixProbe.dll'
$output = & $Dotnet $probeDll $Mode $WorkspaceRoot 2>&1
$code = $LASTEXITCODE
return [pscustomobject]@{
    ExitCode = $code
    Lines = @($output | ForEach-Object { [string]$_ })
    HarnessDirectory = $harness
    App = $App
}
