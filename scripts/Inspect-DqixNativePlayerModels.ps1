[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ModelPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$ApiculaPath = ''
)
$ErrorActionPreference='Continue'
if([String]::IsNullOrEmpty($ApiculaPath)){$ApiculaPath=Join-Path $PSScriptRoot '..\apicula-latest-windows\apicula.exe'}
if(!(Test-Path $ApiculaPath)){throw "Apicula not found."};New-Item $OutputDirectory -ItemType Directory -Force|Out-Null
$paths=@();foreach($v in $ModelPath){$paths+=($v -split ',')|?{$_ -and (Test-Path $_)}}
foreach($path in $paths){$name=[IO.Path]::GetFileNameWithoutExtension($path);$out=Join-Path $OutputDirectory ($name+'.info.txt');& $ApiculaPath info $path 1>$out 2>&1}
Write-Host "Wrote $($paths.Count) native model info reports."
