# Send one already-built exe to the GitLab package registry in 1 MiB pieces, then download the
# pieces back and prove the rebuilt file is identical.
#
# This PC drops large TLS sends, and every failure was on a file of 2.5 MB or more, while small
# files go through. This probe tests one idea only: a 300 MB file may survive if it travels in
# small pieces. It does not build anything and does not publish a release.
#
# It splits the exe into 1 MiB pieces, writes an index that lists every piece with its byte size
# and sha256 plus the whole-file size and sha256, uploads the index and every piece to the Generic
# Package Registry under one package and version, and records the HTTP status and the byte count
# of each upload. A piece that fails gets one retry; a piece that fails twice stops the run with
# its name and the error.
#
# Then it downloads every piece back, hashes each one, and joins them in order. The rebuilt file
# must match the original sha256. Any piece that comes back different is named.
#
# The help is plain comments on purpose. A comment-based help block at the top of this file made
# powershell.exe -File hang on the Windows runner before it ran one line.
#
# ExePath      the built file to send; it is never rebuilt here
# PackageName  the package name in the registry
# Version      the package version
# PieceBytes   the size of one piece, 1 MiB by default
#
# Example: powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Send-DqixChunkedProbe.ps1
[CmdletBinding()]
param(
    [string]$ExePath = 'C:\ci\artifacts\DQIXAssetExplorer-156d26d4b4d5.exe',
    [string]$PackageName = 'dqix-probe-chunked',
    [string]$Version = '156d26d4b4d5',
    [int]$PieceBytes = 1048576
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ExpectedBytes = 299623254
$ExpectedSha256 = '6f9d2957fafd317b48f2dff73e0b5178b8022702d28508b531ab69e22f069d8c'

function Fail([string]$Text) { throw ('CHUNKED PROBE FAILED: ' + $Text) }

function Invoke-Curl([string[]]$Arguments) {
    # Windows PowerShell 5.1 turns curl's stderr into an error record, and a stop preference would
    # throw before the numbers are printed. Keep the text instead.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & curl.exe @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    $lines = @($output | ForEach-Object { [string]$_ })
    $last = ''
    if ($lines.Count -gt 0) { $last = $lines[$lines.Count - 1].Trim() }
    $parts = @($last -split '\|')
    $result = [pscustomobject]@{
        Exit    = $code
        Http    = ''
        Bytes   = ''
        Seconds = ''
        Said    = ''
    }
    if ($parts.Count -eq 3) {
        $result.Http = $parts[0]
        $result.Bytes = $parts[1]
        $result.Seconds = $parts[2]
        if ($lines.Count -gt 1) { $result.Said = (($lines[0..($lines.Count - 2)]) -join ' / ').Trim() }
    } else {
        $result.Said = ($lines -join ' / ').Trim()
    }
    return $result
}

function Start-Upload([string]$Path, [string]$Url, [string]$Token) {
    $body = Join-Path $env:TEMP ('chunk-body-' + [guid]::NewGuid().ToString('N') + '.txt')
    $result = Invoke-Curl @('-sS', '--upload-file', $Path, '-H', ('JOB-TOKEN: ' + $Token),
        '-H', 'Content-Type: application/octet-stream', '-o', $body, '-w', '%{http_code}|%{size_upload}|%{time_total}', $Url)
    if (Test-Path -LiteralPath $body) {
        $text = [string](Get-Content -LiteralPath $body -Raw)
        Remove-Item -LiteralPath $body -Force -ErrorAction SilentlyContinue
        if (![string]::IsNullOrWhiteSpace($text)) { $result.Said = (($result.Said, $text.Trim()) -join ' | ').Trim(' ', '|') }
    }
    return $result
}

function Start-Download([string]$Url, [string]$Target, [string]$Token) {
    $result = Invoke-Curl @('-sS', '-H', ('JOB-TOKEN: ' + $Token), '-o', $Target,
        '-w', '%{http_code}|%{size_download}|%{time_total}', $Url)
    return $result
}

try {
    $token = [string]$env:CI_JOB_TOKEN
    $api = [string]$env:CI_API_V4_URL
    $project = [string]$env:CI_PROJECT_ID
    if ([string]::IsNullOrWhiteSpace($token)) { Fail 'CI_JOB_TOKEN is empty, so this job must run inside the pipeline.' }
    if ([string]::IsNullOrWhiteSpace($api) -or [string]::IsNullOrWhiteSpace($project)) { Fail 'CI_API_V4_URL or CI_PROJECT_ID is empty.' }
    if ($null -eq (Get-Command 'curl.exe' -ErrorAction SilentlyContinue)) { Fail 'curl.exe is not on PATH.' }

    if (!(Test-Path -LiteralPath $ExePath -PathType Leaf)) { Fail ('no file at ' + $ExePath + '.') }
    $source = Get-Item -LiteralPath $ExePath
    $sourceHash = (Get-FileHash -LiteralPath $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host 'CHUNKED PROBE'
    Write-Host ('   file           ' + $source.FullName)
    Write-Host ('   bytes          ' + $source.Length + '  (expected ' + $ExpectedBytes + ')')
    Write-Host ('   sha256         ' + $sourceHash)
    Write-Host ('   expected       ' + $ExpectedSha256)
    if ($source.Length -ne $ExpectedBytes) { Fail ('the file is ' + $source.Length + ' bytes, the expected size is ' + $ExpectedBytes + '.') }
    if ($sourceHash -ne $ExpectedSha256) { Fail ('the file sha256 is ' + $sourceHash + ', the expected sha256 is ' + $ExpectedSha256 + '.') }

    $work = Join-Path ([IO.Path]::GetTempPath()) ('dqix-chunks-' + [guid]::NewGuid().ToString('N'))
    $sendDir = Join-Path $work 'send'
    $backDir = Join-Path $work 'back'
    New-Item -ItemType Directory -Path $sendDir -Force | Out-Null
    New-Item -ItemType Directory -Path $backDir -Force | Out-Null

    Write-Host ''
    Write-Host ('splitting into ' + $PieceBytes + '-byte pieces')
    $pieces = New-Object System.Collections.Generic.List[object]
    $reader = [IO.File]::OpenRead($ExePath)
    try {
        $buffer = New-Object byte[] $PieceBytes
        $index = 0
        while ($true) {
            $read = 0
            while ($read -lt $PieceBytes) {
                $n = $reader.Read($buffer, $read, $PieceBytes - $read)
                if ($n -le 0) { break }
                $read += $n
            }
            if ($read -le 0) { break }
            $name = ('piece-{0:D4}.bin' -f $index)
            $path = Join-Path $sendDir $name
            $out = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try { $out.Write($buffer, 0, $read) } finally { $out.Dispose() }
            $pieces.Add([pscustomobject]@{
                Name   = $name
                Bytes  = $read
                Sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
            })
            $index++
            if ($read -lt $PieceBytes) { break }
        }
    } finally { $reader.Dispose() }
    if ($pieces.Count -eq 0) { Fail 'the file split into no pieces.' }
    $totalBytes = 0
    foreach ($piece in $pieces) { $totalBytes += $piece.Bytes }
    Write-Host ('   pieces         ' + $pieces.Count)
    Write-Host ('   bytes covered  ' + $totalBytes)
    if ($totalBytes -ne $source.Length) { Fail ('the pieces cover ' + $totalBytes + ' bytes, the file is ' + $source.Length + '.') }

    $indexPath = Join-Path $sendDir 'index.json'
    $indexDocument = [ordered]@{
        SchemaVersion = 1
        Package       = $PackageName
        Version       = $Version
        File          = [ordered]@{ Name = $source.Name; Bytes = $source.Length; Sha256 = $sourceHash }
        PieceBytes    = $PieceBytes
        PieceCount    = $pieces.Count
        Pieces        = @($pieces | ForEach-Object { [ordered]@{ Name = $_.Name; Bytes = $_.Bytes; Sha256 = $_.Sha256 } })
        CreatedAtUtc  = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
        Commit        = [string]$env:CI_COMMIT_SHA
    }
    ($indexDocument | ConvertTo-Json -Depth 5) | Set-Content -LiteralPath $indexPath -Encoding ASCII
    Write-Host ('   index          ' + $indexPath + ' (' + (Get-Item -LiteralPath $indexPath).Length + ' bytes)')

    $base = $api.TrimEnd('/') + '/projects/' + $project + '/packages/generic/' + $PackageName + '/' + $Version + '/'
    Write-Host ''
    Write-Host ('uploading to ' + $base)

    $uploadOrder = @()
    $uploadOrder += [pscustomobject]@{ Name = 'index.json'; Path = $indexPath }
    foreach ($piece in $pieces) { $uploadOrder += [pscustomobject]@{ Name = $piece.Name; Path = (Join-Path $sendDir $piece.Name) } }

    $firstTry = 0
    $retried = 0
    $failedTwice = @()
    $number = 0
    foreach ($item in $uploadOrder) {
        $number++
        $url = $base + $item.Name
        $bytes = (Get-Item -LiteralPath $item.Path).Length
        $result = Start-Upload $item.Path $url $token
        if ($result.Exit -eq 0 -and $result.Http -eq '201') {
            $firstTry++
            Write-Host ('   ' + $item.Name + '  ' + $bytes + ' B  201  ' + $result.Bytes + ' B sent  ' + $result.Seconds + ' s  first try')
            continue
        }
        Write-Host ('   ' + $item.Name + '  ' + $bytes + ' B  http ' + $result.Http + '  curl ' + $result.Exit + '  failed on the first try')
        if (![string]::IsNullOrWhiteSpace($result.Said)) { Write-Host ('      said: ' + $result.Said) }
        Write-Host ('      retrying ' + $item.Name + ' once')
        $retry = Start-Upload $item.Path $url $token
        if ($retry.Exit -eq 0 -and $retry.Http -eq '201') {
            $retried++
            Write-Host ('   ' + $item.Name + '  ' + $bytes + ' B  201  ' + $retry.Bytes + ' B sent  ' + $retry.Seconds + ' s  on the retry')
            continue
        }
        $failedTwice += $item.Name
        $detail = $item.Name + ' failed twice. First try: http ' + $result.Http + ', curl exit ' + $result.Exit + '. Retry: http ' + $retry.Http + ', curl exit ' + $retry.Exit + '.'
        if (![string]::IsNullOrWhiteSpace($result.Said)) { $detail += ' First try said: ' + $result.Said }
        if (![string]::IsNullOrWhiteSpace($retry.Said)) { $detail += ' Retry said: ' + $retry.Said }
        Fail $detail
    }

    Write-Host ''
    Write-Host ('uploaded ' + $uploadOrder.Count + ' file(s): ' + $firstTry + ' first try, ' + $retried + ' on a retry, ' + $failedTwice.Count + ' failed twice')

    Write-Host ''
    Write-Host 'downloading every file back and comparing'
    $different = @()
    $missing = @()
    foreach ($item in $uploadOrder) {
        $target = Join-Path $backDir $item.Name
        $result = Start-Download ($base + $item.Name) $target $token
        if ($result.Exit -ne 0 -or $result.Http -ne '200' -or !(Test-Path -LiteralPath $target)) {
            $missing += ($item.Name + ' (http ' + $result.Http + ', curl ' + $result.Exit + ')')
            continue
        }
        $localHash = (Get-FileHash -LiteralPath $item.Path -Algorithm SHA256).Hash.ToLowerInvariant()
        $backHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($localHash -ne $backHash) { $different += ($item.Name + ' (' + $localHash + ' sent, ' + $backHash + ' back)') }
    }
    Write-Host ('   missing on the way back: ' + $missing.Count)
    foreach ($line in $missing) { Write-Host ('      ' + $line) }
    Write-Host ('   different on the way back: ' + $different.Count)
    foreach ($line in $different) { Write-Host ('      ' + $line) }

    $rebuilt = Join-Path $work 'rebuilt.bin'
    $stream = [IO.File]::Open($rebuilt, [IO.FileMode]::Create, [IO.FileAccess]::Write)
    try {
        foreach ($piece in $pieces) {
            $part = Join-Path $backDir $piece.Name
            if (!(Test-Path -LiteralPath $part)) { Fail ('the rebuilt file is missing ' + $piece.Name + '.') }
            $bytes = [IO.File]::ReadAllBytes($part)
            $stream.Write($bytes, 0, $bytes.Length)
        }
    } finally { $stream.Dispose() }

    $rebuiltItem = Get-Item -LiteralPath $rebuilt
    $rebuiltHash = (Get-FileHash -LiteralPath $rebuilt -Algorithm SHA256).Hash.ToLowerInvariant()
    $match = ($rebuiltItem.Length -eq $ExpectedBytes -and $rebuiltHash -eq $ExpectedSha256)

    $packagePage = ''
    try {
        $listUrl = $api.TrimEnd('/') + '/projects/' + $project + '/packages?package_name=' + $PackageName + '&package_version=' + $Version
        $previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try { $json = (& curl.exe -sS -H ('JOB-TOKEN: ' + $token) $listUrl 2>&1 | ForEach-Object { [string]$_ }) -join "`n" }
        finally { $ErrorActionPreference = $previous }
        $parsed = @($json | ConvertFrom-Json)
        $projectUrl = [string]$env:CI_PROJECT_URL
        if ($parsed.Count -gt 0 -and ![string]::IsNullOrWhiteSpace($projectUrl)) {
            $packagePage = $projectUrl.TrimEnd('/') + '/-/packages/' + $parsed[0].id
        }
    } catch {
        $packagePage = ''
    }

    Write-Host ''
    Write-Host 'RESULT'
    Write-Host ('   pieces           ' + $pieces.Count + ' pieces plus the index')
    Write-Host ('   first try        ' + $firstTry)
    Write-Host ('   on the retry     ' + $retried)
    Write-Host ('   failed twice     ' + $failedTwice.Count)
    Write-Host ('   different back   ' + $different.Count)
    Write-Host ('   rebuilt bytes    ' + $rebuiltItem.Length)
    Write-Host ('   rebuilt sha256   ' + $rebuiltHash)
    Write-Host ('   expected sha256  ' + $ExpectedSha256)
    Write-Host ('   match            ' + $(if ($match) { 'yes' } else { 'no' }))
    Write-Host ('   package files    ' + $base)
    if ($packagePage) { Write-Host ('   package page     ' + $packagePage) }

    if ($different.Count -gt 0) { Fail ('these files came back different: ' + ($different -join '; ')) }
    if ($missing.Count -gt 0) { Fail ('these files did not come back: ' + ($missing -join '; ')) }
    if (!$match) { Fail ('the rebuilt file is ' + $rebuiltItem.Length + ' bytes with sha256 ' + $rebuiltHash + ', which is not the original.') }

    Write-Host ''
    Write-Host 'CHUNKED PROBE: PASS'
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
} catch {
    Write-Host ''
    Write-Host 'CHUNKED PROBE: FAIL'
    Write-Host $_.Exception.Message
    # A thrown error would print a second, confusing dump; set the exit code instead so CI fails
    # the job while the message above stays readable.
    $null = $host.SetShouldExit(1)
}
