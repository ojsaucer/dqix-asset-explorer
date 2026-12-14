<# .SYNOPSIS
Puts the two pinned build inputs in place and proves they are the right bytes.

.DESCRIPTION
The repository does not commit `apicula-latest-windows/apicula.exe` or
`tools/ffmpeg/ffmpeg.exe`: one is a third-party binary and the other is 139 MB. A fresh
clone therefore has neither, and a ROM-dependent suite fails about one third of the way
through the gate. This script closes that gap without trusting a download: every file is
checked against a SHA-256 that is written into the script, and a mismatch stops the run.

The download addresses are not guessed. Apicula ships as the upstream continuous Windows
build from https://github.com/scurest/apicula; FFmpeg is the LGPL build recorded in
tools/ffmpeg/README.txt. Because neither address is recorded in this repository yet, the
script takes them from the environment and stops with a clear message when they are
missing. Fill them once, on the runner or in the pipeline variables, and the check is
then permanent and automatable.

.PARAMETER RepoRoot
The tree to fill. Defaults to the parent of this script's folder.

.PARAMETER ArchivesDirectory
Where downloaded archives are kept. Defaults to the system temp folder.

.EXAMPLE
$env:DQIX_APICULA_URL = 'https://.../apicula-latest-windows.zip'
$env:DQIX_FFMPEG_URL   = 'https://.../ffmpeg-lgpl.zip'
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Get-DqixToolchain.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$ArchivesDirectory = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
if ([string]::IsNullOrWhiteSpace($ArchivesDirectory)) { $ArchivesDirectory = [IO.Path]::GetTempPath() }

$tools = @(
    @{
        Name      = 'Apicula'
        Variable  = 'DQIX_APICULA_URL'
        Url       = $env:DQIX_APICULA_URL
        Member    = 'apicula.exe'
        Target    = 'apicula-latest-windows/apicula.exe'
        Sha256    = 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'
        Reference = 'upstream continuous Windows build, https://github.com/scurest/apicula, 0BSD'
    },
    @{
        Name      = 'FFmpeg'
        Variable  = 'DQIX_FFMPEG_URL'
        Url       = $env:DQIX_FFMPEG_URL
        Member    = 'ffmpeg.exe'
        Target    = 'tools/ffmpeg/ffmpeg.exe'
        Sha256    = '6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d'
        Reference = 'N-129650-g2b5f17425f-20261208, LGPL v3, see tools/ffmpeg/README.txt'
    }
)

function Fail([string]$Text) { throw ('TOOLCHAIN FAILED: ' + $Text) }

try {
    foreach ($tool in $tools) {
        $target = Join-Path $RepoRoot $tool.Target
        $present = $false
        $hash = ''
        if (Test-Path -LiteralPath $target -PathType Leaf) {
            $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
            $present = $true
        }
        if ($present -and $hash -eq $tool.Sha256) {
            Write-Host ('OK   ' + $tool.Name + ' already present and pinned at ' + $tool.Target)
            continue
        }
        if ($present) {
            Write-Host ('WARN ' + $tool.Name + ' is present with hash ' + $hash + '; it will be replaced')
        }
        if ([string]::IsNullOrWhiteSpace([string]$tool.Url)) {
            Fail ($tool.Name + ' is missing or wrong and ' + $tool.Variable + ' is not set. Set ' + $tool.Variable + ' to a download address for ' + $tool.Reference + ', or place the exact binary at ' + $tool.Target + '. This script will not invent an address and will not accept another build.')
        }
        $archive = Join-Path $ArchivesDirectory ('dqix-' + $tool.Name.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N') + '.zip')
        Write-Host ('GET  ' + $tool.Name + ' from ' + $tool.Url)
        try {
            Invoke-WebRequest -Uri $tool.Url -OutFile $archive -UseBasicParsing
        } catch {
            Fail ($tool.Name + ' download failed: ' + $_.Exception.Message)
        }
        $extract = Join-Path $ArchivesDirectory ('dqix-' + $tool.Name.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $extract | Out-Null
        try {
            Expand-Archive -LiteralPath $archive -DestinationPath $extract -Force
        } catch {
            Fail ($tool.Name + ' archive could not be unpacked: ' + $_.Exception.Message)
        }
        $found = @(Get-ChildItem -LiteralPath $extract -Recurse -File -Filter $tool.Member | Select-Object -First 1)
        if ($found.Count -eq 0) { Fail ($tool.Name + ' archive holds no ' + $tool.Member + '.') }
        $downloaded = (Get-FileHash -LiteralPath $found[0].FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($downloaded -ne $tool.Sha256) {
            Fail ($tool.Name + ' download has hash ' + $downloaded + ', the pinned value is ' + $tool.Sha256 + '. The file was rejected and not installed.')
        }
        $folder = Split-Path -Parent $target
        if (!(Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
        Copy-Item -LiteralPath $found[0].FullName -Destination $target -Force
        Remove-Item -LiteralPath $extract -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
        Write-Host ('OK   ' + $tool.Name + ' installed at ' + $tool.Target + ' (sha256 ' + $tool.Sha256.Substring(0, 12) + '...)')
    }
    Write-Host 'TOOLCHAIN: PASS'
    exit 0
} catch {
    Write-Host 'TOOLCHAIN: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
