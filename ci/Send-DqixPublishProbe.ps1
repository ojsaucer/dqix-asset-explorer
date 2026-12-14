<# .SYNOPSIS
Sends one exe that is already on this PC to the GitLab package registry, and records what
the upload did.

.DESCRIPTION
This job does not build and runs no suite. It takes the newest `DQIXAssetExplorer-*.exe`
in `C:\ci\artifacts`, which a package job put there earlier, and sends it to the Generic
Package Registry with one `curl.exe` request. The point is to measure this link's upload
behaviour against a real 300 MB file, without a build in the way.

The answer is printed, not interpreted: the HTTP code, the bytes sent, the wall time, the
URL and the curl exit code. A body that GitLab returns is printed too, because that is
where a refusal explains itself.

A job that does not answer 201 fails. `curl --retry` is allowed to retry a broken
connection three times, so one request here can be three attempts underneath; the printed
numbers still describe the whole call.

.PARAMETER ArtifactsDirectory
Where the exe is looked for. Defaults to `C:\ci\artifacts`.

.PARAMETER PackageName
The package name in the registry. Defaults to `dqix-asset-explorer`.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Send-DqixPublishProbe.ps1
#>
[CmdletBinding()]
param(
    [string]$ArtifactsDirectory = 'C:\ci\artifacts',
    [string]$PackageName = 'dqix-asset-explorer'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Fail([string]$Text) { throw ('PUBLISH PROBE FAILED: ' + $Text) }

try {
    $token = [string]$env:CI_JOB_TOKEN
    $api = [string]$env:CI_API_V4_URL
    $project = [string]$env:CI_PROJECT_ID
    if ([string]::IsNullOrWhiteSpace($token)) { Fail 'CI_JOB_TOKEN is empty, so this job must run inside the pipeline.' }
    if ([string]::IsNullOrWhiteSpace($api) -or [string]::IsNullOrWhiteSpace($project)) { Fail 'CI_API_V4_URL or CI_PROJECT_ID is empty, so the upload address cannot be built.' }

    $curl = (Get-Command 'curl.exe' -ErrorAction SilentlyContinue)
    if ($null -eq $curl) { Fail 'curl.exe is not on PATH, so this probe cannot send anything.' }
    $curlVersion = (& curl.exe --version | Select-Object -First 1)

    if (!(Test-Path -LiteralPath $ArtifactsDirectory)) { Fail ('no artifact folder at ' + $ArtifactsDirectory + '.') }
    $exe = Get-ChildItem -LiteralPath $ArtifactsDirectory -File -Filter 'DQIXAssetExplorer-*.exe' |
        Sort-Object -Property LastWriteTime -Descending |
        Select-Object -First 1
    if ($null -eq $exe) { Fail ('no exe matching DQIXAssetExplorer-*.exe in ' + $ArtifactsDirectory + '.') }
    $prefix = 'DQIXAssetExplorer-'
    if (!$exe.BaseName.StartsWith($prefix)) { Fail ('the file name ' + $exe.Name + ' does not start with ' + $prefix + '.') }
    $short = $exe.BaseName.Substring($prefix.Length)
    $version = 'probe+' + $short
    $url = $api.TrimEnd('/') + '/projects/' + $project + '/packages/generic/' + $PackageName + '/' + $version + '/' + $exe.Name

    $localHash = (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host 'PUBLISH PROBE'
    Write-Host ('   curl           ' + $curlVersion)
    Write-Host ('   exe            ' + $exe.FullName)
    Write-Host ('   exe bytes      ' + $exe.Length)
    Write-Host ('   exe sha256     ' + $localHash)
    Write-Host ('   url            ' + $url)
    Write-Host '   sending one request with --retry 3 --retry-delay 5 --retry-all-errors'

    $bodyFile = Join-Path ([IO.Path]::GetTempPath()) ('dqix-probe-body-' + [guid]::NewGuid().ToString('N') + '.txt')
    $format = '%{http_code} %{size_upload} %{time_total}'
    # Windows PowerShell 5.1 turns a native command's stderr into an error record, and a stop
    # preference would throw before the numbers below are printed. The text is kept instead.
    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $output = & curl.exe -sS --retry 3 --retry-delay 5 --retry-all-errors `
            -o $bodyFile `
            -w $format `
            --upload-file $exe.FullName `
            -H ('JOB-TOKEN: ' + $token) `
            -H 'Content-Type: application/octet-stream' `
            $url 2>&1
        $curlExit = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previousPreference
    }
    $watch.Stop()

    $lines = @($output | ForEach-Object { [string]$_ })
    $last = ''
    if ($lines.Count -gt 0) { $last = $lines[$lines.Count - 1].Trim() }
    $parts = @($last -split '\s+')
    $httpCode = ''
    $bytesSent = ''
    $curlSeconds = ''
    if ($parts.Count -ge 3) {
        $httpCode = $parts[0]
        $bytesSent = $parts[1]
        $curlSeconds = $parts[2]
    }
    $body = ''
    if (Test-Path -LiteralPath $bodyFile) {
        $body = [string](Get-Content -LiteralPath $bodyFile -Raw)
        Remove-Item -LiteralPath $bodyFile -Force -ErrorAction SilentlyContinue
    }

    Write-Host ('   http code      ' + $httpCode)
    Write-Host ('   bytes sent     ' + $bytesSent)
    Write-Host ('   curl time      ' + $curlSeconds + ' s')
    Write-Host ('   total wall     ' + [math]::Round($watch.Elapsed.TotalSeconds, 1) + ' s')
    Write-Host ('   curl exit      ' + $curlExit)
    if ($lines.Count -gt 1) {
        Write-Host '   curl said:'
        foreach ($line in ($lines[0..($lines.Count - 2)])) { if (![string]::IsNullOrWhiteSpace($line)) { Write-Host ('      ' + $line) } }
    }
    if (![string]::IsNullOrWhiteSpace($body)) {
        Write-Host '   body:'
        foreach ($line in ($body -split "`r?`n")) { if (![string]::IsNullOrWhiteSpace($line)) { Write-Host ('      ' + $line) } }
    }

    if ($curlExit -ne 0) { Fail ('curl exited ' + $curlExit + ' after ' + [math]::Round($watch.Elapsed.TotalSeconds, 1) + ' s. http code ' + $httpCode + '. The upload did not complete.') }
    if ($httpCode -ne '201') { Fail ('the registry answered ' + $httpCode + ' and not 201, so the exe is not stored. The body above is the reason it gave.') }
    Write-Host ''
    Write-Host 'PUBLISH PROBE: PASS'
    exit 0
} catch {
    Write-Host 'PUBLISH PROBE: FAIL'
    Write-Host $_.Exception.Message
    exit 1
}
