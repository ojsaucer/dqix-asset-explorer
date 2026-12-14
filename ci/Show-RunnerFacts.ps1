<# .SYNOPSIS
Prints the facts a GitLab Windows runner must have, and stops when one is wrong.

.DESCRIPTION
This runs before every job. It records the PowerShell version, the git version, the .NET
SDK, the free disk space and the commit, so a failed pipeline says which runner it ran on.
It asserts only what the pipeline truly depends on: Windows PowerShell 5.1, git 2.30 or
newer, the pinned .NET SDK, and enough free disk to write a 300 MB executable.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }

$script:PinnedSdk = '10.0.405'
$script:MinimumGit = [version]'2.30.0'
$script:MinimumFreeGb = 2

function Fail([string]$Text) { throw ('RUNNER FACTS FAILED: ' + $Text) }

try {
    Write-Host ('powershell   ' + $PSVersionTable.PSVersion.ToString())
    if ($PSVersionTable.PSVersion.Major -ne 5) {
        Fail ('this project runs on Windows PowerShell 5.1, not ' + $PSVersionTable.PSVersion.ToString() + '. Use powershell.exe, not pwsh.')
    }

    $git = (& git --version 2>&1) -join ' '
    if ($LASTEXITCODE -ne 0) { Fail 'git is not on PATH.' }
    if ($git -notmatch '(\d+\.\d+\.\d+)') { Fail ('cannot read the git version from: ' + $git) }
    $gitVersion = [version]$Matches[1]
    if ($gitVersion -lt $script:MinimumGit) { Fail ('git ' + $gitVersion + ' is older than ' + $script:MinimumGit + '.') }
    Write-Host ('git          ' + $git)

    $dotnet = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
    if (!(Test-Path -LiteralPath $dotnet)) {
        $command = Get-Command 'dotnet' -ErrorAction SilentlyContinue
        if (!$command) { Fail ('no dotnet found. Install .NET SDK ' + $script:PinnedSdk + '.') }
        $dotnet = $command.Source
    }
    $sdk = (& $dotnet --version 2>&1) -join ' '
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet --version failed.' }
    if ($sdk.Trim() -ne $script:PinnedSdk) { Fail ('the SDK is ' + $sdk.Trim() + ', the pipeline pins ' + $script:PinnedSdk + '.') }
    Write-Host ('dotnet       ' + $sdk.Trim() + '  (' + $dotnet + ')')

    $drive = (Get-Item -LiteralPath $RepoRoot).PSDrive
    $freeGb = [math]::Round(($drive.Free / 1GB), 2)
    Write-Host ('free space   ' + $freeGb + ' GB on ' + $drive.Name + ':')
    if ($freeGb -lt $script:MinimumFreeGb) { Fail ('only ' + $freeGb + ' GB free; the package stage needs about ' + $script:MinimumFreeGb + ' GB.') }

    $commit = (& git -C $RepoRoot rev-parse HEAD 2>&1) -join ' '
    if ($LASTEXITCODE -ne 0) { Fail 'this job is not running in a git checkout, so no artifact could name its commit.' }
    Write-Host ('commit       ' + $commit.Trim())
    if (Test-Path env:CI_JOB_ID) { Write-Host ('gitlab job   ' + $env:CI_JOB_ID + ' on ' + $env:CI_RUNNER_DESCRIPTION) }
    Write-Host 'RUNNER FACTS: PASS'
    exit 0
} catch {
    Write-Host 'RUNNER FACTS: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
