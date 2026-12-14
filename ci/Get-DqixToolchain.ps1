<# .SYNOPSIS
Puts the two pinned build inputs in place and proves they are the right bytes.

.DESCRIPTION
A fresh clone carries neither `apicula-latest-windows/apicula.exe` nor
`tools/ffmpeg/ffmpeg.exe`, and a ROM-dependent suite fails about one third of the way
through the gate without them. This script closes that gap without trusting a download:
every file is checked against a SHA-256 that is written into the script, and a mismatch
stops the run.

The two inputs are not the same kind of input.

- Apicula is a fixed file and is never downloaded. Its bytes are pinned below, it must be
  placed at `apicula-latest-windows/apicula.exe` before the run, and this script only
  checks it. The upstream address is the rolling `continuous` release; those bytes move,
  so the link is deliberately unused and no variable points at it. Measured 2026-12-14:
  the file is present on the owner's PC at the pinned hash, but `.gitignore` excludes that
  path and no branch tracks the blob, so a fresh clone or a clean runner folder must be
  given the file.
- FFmpeg is a download from a dated release whose bytes cannot change. It comes from
  `DQIX_FFMPEG_URL`, and the download is checked against the pin below.

Each pin was taken from a real file that was hashed on this PC.

.PARAMETER RepoRoot
The tree to fill. Defaults to the parent of this script's folder.

.PARAMETER ArchivesDirectory
Where downloaded archives are kept. Defaults to the system temp folder.

.EXAMPLE
$env:DQIX_FFMPEG_URL = 'https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-12-08-12-40/ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip'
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
        Url       = ''
        Member    = 'apicula.exe'
        Target    = 'apicula-latest-windows/apicula.exe'
        Sha256    = 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'
        Reference = 'upstream continuous Windows build, https://github.com/scurest/apicula, 0BSD'
        How       = 'Apicula is a fixed file and is never downloaded. Place the pinned binary at apicula-latest-windows/apicula.exe before the run. The upstream continuous release moves, so it is deliberately unused.'
    },
    @{
        Name      = 'FFmpeg'
        Variable  = 'DQIX_FFMPEG_URL'
        Url       = $env:DQIX_FFMPEG_URL
        Member        = 'ffmpeg.exe'
        Target        = 'tools/ffmpeg/ffmpeg.exe'
        ArchiveBytes  = 179597070
        ArchiveSha256 = '358467820200295c208e2c58c42f8abb810b998fd794fc80ac41350bb865d048'
        Sha256        = '6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d'
        Reference = 'N-129650-g2b5f17425f-20261208, LGPL v3, see tools/ffmpeg/README.txt'
        How       = 'Set DQIX_FFMPEG_URL to the dated release autobuild-2026-12-08-12-40, or place the pinned binary at tools/ffmpeg/ffmpeg.exe.'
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
            Fail ($tool.Name + ' is missing or wrong at ' + $tool.Target + '. ' + $tool.How + ' This script will not accept another build.')
        }
        $archive = Join-Path $ArchivesDirectory ('dqix-' + $tool.Name.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N') + '.zip')
        Write-Host ('GET  ' + $tool.Name + ' from ' + $tool.Url)
        $watch = [Diagnostics.Stopwatch]::StartNew()
        try {
            Invoke-WebRequest -Uri $tool.Url -OutFile $archive -UseBasicParsing
        } catch {
            Fail ($tool.Name + ' download did not complete from ' + $tool.Url + ': ' + $_.Exception.Message)
        }
        $watch.Stop()
        if (!(Test-Path -LiteralPath $archive -PathType Leaf)) { Fail ($tool.Name + ' download did not complete: no file at ' + $archive + '.') }
        $archiveFile = Get-Item -LiteralPath $archive
        $archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        Write-Host ('     url             ' + $tool.Url)
        Write-Host ('     archive bytes   ' + $archiveFile.Length)
        Write-Host ('     archive sha256  ' + $archiveHash)
        Write-Host ('     download time   ' + [int]$watch.Elapsed.TotalSeconds + ' s')
        if ($null -ne $tool.ArchiveBytes -and $archiveFile.Length -ne [int64]$tool.ArchiveBytes) {
            Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
            Fail ($tool.Name + ' archive size check failed: the file is ' + $archiveFile.Length + ' bytes, the pin is ' + $tool.ArchiveBytes + ' bytes. Nothing was installed.')
        }
        if ($null -ne $tool.ArchiveSha256 -and $archiveHash -ne [string]$tool.ArchiveSha256) {
            Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
            Fail ($tool.Name + ' archive sha256 check failed: the file is ' + $archiveHash + ', the pin is ' + $tool.ArchiveSha256 + '. Nothing was installed.')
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
        Write-Host ('     exe sha256      ' + $downloaded)
        if ($downloaded -ne $tool.Sha256) {
            Fail ($tool.Name + ' exe sha256 check failed: the extracted file is ' + $downloaded + ', the pin is ' + $tool.Sha256 + '. The file was rejected and not installed.')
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
