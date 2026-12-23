<#
.SYNOPSIS
Synthetic diagnostics test (Wave 1 R1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixDiagnostics.cs'
Add-Type -Path $src -ReferencedAssemblies @('System.Web.Extensions','System.Core')
$tmp=Join-Path $env:TEMP ("dqixdiag_"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $root=Join-Path $tmp 'portable'
    New-Item -ItemType Directory -Path $root | Out-Null
    $secretFile = Join-Path $env:TEMP 'secret\file.txt'
    $err=[DqixDiagnostics]::NewError('startup-script',('Failed at ' + $secretFile))
    [DqixDiagnostics]::AddNested($err,'dependency-check','missing tool','C:\tools\apicula.exe')
    $log=[DqixDiagnostics]::WriteLog($root,$err)
    if (-not (Test-Path (Join-Path $root $log))) { throw 'log not written' }
    $raw=Get-Content (Join-Path $root $log) -Raw
    $obj=$raw | ConvertFrom-Json
    if ($obj.redactedSummary -match 'secret|johnn|C:\\\\') { throw 'redactedSummary not redacted' }
    $report=[DqixDiagnostics]::ExportReport($err)
    if ($report -match 'secret|johnn') { throw 'export not redacted' }
    Write-Host "Diagnostics test passed. Log: $log"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}