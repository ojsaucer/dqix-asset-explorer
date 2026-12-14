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
- FFmpeg is a 179 MB download from a dated release whose bytes cannot change. It comes
  from `DQIX_FFMPEG_URL`, and the download is checked against the pins below.

FFmpeg is looked up in a tool cache first. Pinned tools live on the runner, in a folder the
build cleanup never touches, and this line drops long transfers at random points, so a
download is the last resort and not the first step:

- `TOOLCHAIN: cache hit` means a cached exe matched the pinned size and sha256 and was
  copied into place. Nothing was downloaded.
- `TOOLCHAIN: downloaded` means no usable cached exe existed, the pinned URL was fetched,
  the archive passed its size and sha256 check, the extracted exe passed its own check, and
  both files were written into the cache for the next run.
- `TOOLCHAIN: already present` means the workspace file was already the pinned bytes.

A download gets two retries at most, and every attempt starts a fresh request. Every
attempt is checked before it is accepted; a partial or altered file is deleted and named
in the log. The pinned URL is the only source, so a retry never switches host and a
failure never falls back.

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
    [string]$ArchivesDirectory = '',
    [string]$ToolCacheDirectory = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
if ([string]::IsNullOrWhiteSpace($ArchivesDirectory)) { $ArchivesDirectory = [IO.Path]::GetTempPath() }
if ([string]::IsNullOrWhiteSpace($ToolCacheDirectory)) { $ToolCacheDirectory = 'C:\ci\toolcache' }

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
        CacheExe      = 'ffmpeg.exe'
        CacheArchive  = 'ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip'
        CachePins     = 'pins.txt'
        Reference = 'N-129650-g2b5f17425f-20261208, LGPL v3, see tools/ffmpeg/README.txt'
        How       = 'Set DQIX_FFMPEG_URL to the dated release autobuild-2026-12-08-12-40, place the pinned binary at tools/ffmpeg/ffmpeg.exe, or seed the tool cache at C:\ci\toolcache.'
    }
)

function Fail([string]$Text) { throw ('TOOLCHAIN FAILED: ' + $Text) }

function Get-HashedFile([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    return @{
        Bytes  = [int64]$item.Length
        Sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

# Keeps the two files and their hashes on this PC so the next run does not depend on the line.
function Save-ToCache($Tool, [string]$SourceArchive, [string]$SourceExe) {
    try {
        if (!(Test-Path -LiteralPath $ToolCacheDirectory)) {
            New-Item -ItemType Directory -Path $ToolCacheDirectory -Force | Out-Null
        }
        $cachedArchive = Join-Path $ToolCacheDirectory $Tool.CacheArchive
        $cachedExe = Join-Path $ToolCacheDirectory $Tool.CacheExe
        Copy-Item -LiteralPath $SourceArchive -Destination $cachedArchive -Force
        Copy-Item -LiteralPath $SourceExe -Destination $cachedExe -Force
        $lines = @(
            '# DQIX tool cache. Written by ci/Get-DqixToolchain.ps1 and by hand when seeding.',
            ('# Source: ' + $Tool.Url),
            ('archive=' + $Tool.ArchiveSha256),
            ('archive-bytes=' + $Tool.ArchiveBytes),
            ('exe=' + $Tool.Sha256),
            ('exe-bytes=' + (Get-Item -LiteralPath $cachedExe).Length)
        )
        Set-Content -LiteralPath (Join-Path $ToolCacheDirectory $Tool.CachePins) -Value $lines -Encoding ASCII
        Write-Host ('CACHE filled ' + $ToolCacheDirectory + ' with the archive, the exe and ' + $Tool.CachePins)
    } catch {
        Write-Host ('WARN the tool cache could not be written at ' + $ToolCacheDirectory + ': ' + $_.Exception.Message)
    }
}

try {
    foreach ($tool in $tools) {
        $target = Join-Path $RepoRoot $tool.Target
        if ($tool.ContainsKey('CacheExe')) {
            $cachedExe = Join-Path $ToolCacheDirectory $tool.CacheExe
            if (Test-Path -LiteralPath $cachedExe -PathType Leaf) {
                $cached = Get-HashedFile $cachedExe
                if ($cached.Sha256 -eq $tool.Sha256) {
                    $folder = Split-Path -Parent $target
                    if (!(Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
                    Copy-Item -LiteralPath $cachedExe -Destination $target -Force
                    Write-Host 'TOOLCHAIN: cache hit'
                    Write-Host ('     cache exe       ' + $cachedExe)
                    Write-Host ('     exe bytes       ' + $cached.Bytes)
                    Write-Host ('     exe sha256      ' + $cached.Sha256)
                    Write-Host ('OK   ' + $tool.Name + ' installed at ' + $tool.Target + ' from the cache; nothing was downloaded')
                    continue
                }
                Write-Host ('WARN the cached ' + $tool.Name + ' exe is ' + $cached.Bytes + ' bytes, sha256 ' + $cached.Sha256 + '; it does not match the pin and will be replaced')
            } else {
                Write-Host ('NOTE no cached ' + $tool.Name + ' exe at ' + $cachedExe)
            }
        }
        $present = $false
        $hash = ''
        if (Test-Path -LiteralPath $target -PathType Leaf) {
            $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
            $present = $true
        }
        if ($present -and $hash -eq $tool.Sha256) {
            Write-Host ('OK   ' + $tool.Name + ' already present and pinned at ' + $tool.Target)
            if ($tool.ContainsKey('CacheExe')) {
                Write-Host 'TOOLCHAIN: already present'
                Write-Host ('     exe path        ' + $target)
                Write-Host ('     exe bytes       ' + (Get-Item -LiteralPath $target).Length)
                Write-Host ('     exe sha256      ' + $hash)
            }
            continue
        }
        if ($present) {
            Write-Host ('WARN ' + $tool.Name + ' is present with hash ' + $hash + '; it will be replaced')
        }
        if ([string]::IsNullOrWhiteSpace([string]$tool.Url)) {
            Fail ($tool.Name + ' is missing or wrong at ' + $tool.Target + '. ' + $tool.How + ' This script will not accept another build.')
        }
        # Two retries at most. Each attempt is a fresh request to the same pinned URL, and each
        # attempt is checked before it is accepted, so an unverified file is never installed.
        $maxAttempts = 3
        $attempt = 0
        $archive = ''
        while ($true) {
            $attempt++
            $archive = Join-Path $ArchivesDirectory ('dqix-' + $tool.Name.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N') + '.zip')
            Write-Host ('GET  ' + $tool.Name + ' from ' + $tool.Url + ' (attempt ' + $attempt + ' of ' + $maxAttempts + ')')
            $watch = [Diagnostics.Stopwatch]::StartNew()
            $reason = ''
            try {
                Invoke-WebRequest -Uri $tool.Url -OutFile $archive -UseBasicParsing
            } catch {
                $reason = 'the transfer did not complete: ' + $_.Exception.Message
            }
            $watch.Stop()
            if ($reason -eq '' -and !(Test-Path -LiteralPath $archive -PathType Leaf)) {
                $reason = 'the transfer wrote no file at ' + $archive
            }
            if ($reason -eq '') {
                $archiveFile = Get-Item -LiteralPath $archive
                $archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
                Write-Host ('     url             ' + $tool.Url)
                Write-Host ('     archive bytes   ' + $archiveFile.Length)
                Write-Host ('     archive sha256  ' + $archiveHash)
                Write-Host ('     download time   ' + [int]$watch.Elapsed.TotalSeconds + ' s')
                if ($null -ne $tool.ArchiveBytes -and $archiveFile.Length -ne [int64]$tool.ArchiveBytes) {
                    $reason = 'the archive is ' + $archiveFile.Length + ' bytes, the pin is ' + $tool.ArchiveBytes + ' bytes'
                } elseif ($null -ne $tool.ArchiveSha256 -and $archiveHash -ne [string]$tool.ArchiveSha256) {
                    $reason = 'the archive sha256 is ' + $archiveHash + ', the pin is ' + $tool.ArchiveSha256
                }
            }
            if ($reason -eq '') { break }
            Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
            if ($attempt -ge $maxAttempts) {
                Fail ($tool.Name + ' download failed on all ' + $maxAttempts + ' attempts from ' + $tool.Url + '. Last reason: ' + $reason + '. Nothing was installed and no other source was tried.')
            }
            Write-Host ('RETRY ' + $tool.Name + ' attempt ' + $attempt + ' was rejected: ' + $reason + '. A fresh request starts now.')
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
        if ($tool.ContainsKey('CacheExe')) { Save-ToCache $tool $archive $found[0].FullName }
        Remove-Item -LiteralPath $extract -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue
        Write-Host 'TOOLCHAIN: downloaded'
        Write-Host ('     exe path        ' + $target)
        Write-Host ('     exe bytes       ' + (Get-Item -LiteralPath $target).Length)
        Write-Host ('     exe sha256      ' + $downloaded)
        Write-Host ('OK   ' + $tool.Name + ' installed at ' + $tool.Target + ' after ' + $attempt + ' download attempt(s)')
    }
    Write-Host 'TOOLCHAIN: PASS'
    exit 0
} catch {
    Write-Host 'TOOLCHAIN: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
