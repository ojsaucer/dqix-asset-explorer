<# .SYNOPSIS
Runs the DQIX pipeline stages on this machine, the same way .gitlab-ci.yml runs them on GitLab.

.DESCRIPTION
There is one implementation of each stage and GitLab calls it, so the local run and the
pipeline run cannot drift apart. Every stage fails loudly with exit 1 and a line that names
the stage and the reason. No stage uploads, publishes, or opens a window.

.PARAMETER Stage
docs, validate, build, test, package, verify, accept, or all. `all` runs validate, build,
test, package and verify in that order. `accept` never runs as part of `all`.

.PARAMETER RepoRoot
The tree to check. Defaults to the parent of this script's folder.

.PARAMETER DistDirectory
Where the published executable and its receipt go. Relative to RepoRoot. Defaults to `dist`,
which .gitignore keeps out of version control.

.PARAMETER ArtifactsDirectory
Where ci/Save-DqixArtifact.ps1 keeps the packaged exe outside the runner folder. Defaults to
`C:\ci\artifacts`. The accept stage checks the saved copy there first and proves size,
SHA-256 and ProductVersion against the receipt before accepting.

.PARAMETER ConfirmAcceptance
Required by the `accept` stage. Release acceptance is a human decision, not a step.

.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Run-DqixPipeline.ps1 -Stage validate
#>
[CmdletBinding()]
param(
    [ValidateSet('docs', 'validate', 'build', 'test', 'package', 'verify', 'accept', 'all')]
    [string]$Stage = 'validate',
    [string]$RepoRoot = '',
    [string]$DistDirectory = 'dist',
    [string]$ArtifactsDirectory = 'C:\ci\artifacts',
    # Optional newline-separated suite list for a path-scoped branch or merge-request gate.
    # Empty means the full gate, which enforces the registry-derived suite counts and skip allowlist.
    [string]$SuiteSelectionFile = '',
    [switch]$ConfirmAcceptance
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path

# Pinned facts. A change here is a decision, not a tweak: the pipeline must fetch exactly
# these tools and build with exactly this SDK, or stop.
$script:Pin = @{
    DotnetSdk          = '10.0.405'
    GitMinimum         = [version]'2.30.0'
    ApiculaPath        = 'apicula-latest-windows/apicula.exe'
    ApiculaSha256      = 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'
    FfmpegPath         = 'tools/ffmpeg/ffmpeg.exe'
    FfmpegSha256       = '6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d'
    # Full-gate suite counts are derived from tests/registry.json (Gate=true, rom-free)
    # minus the explicit skip allowlist. No manual total/passed/skipped pin lives here.
    # The reviewed 48-column coverage ledger is 60,116,097 bytes (104,031 rows), so the
    # tracked metadata guard is 64 MiB. ROMs, extracted assets and third-party binaries
    # remain forbidden by the earlier checks.
    MaxTrackedBytes    = 67108864
}
$script:CurrentStage = $Stage
$script:Checks = 0
# Copy of the gate skip allowlist, names only, so the test stage can classify GATE-SUITE skip
# lines. The validate stage compares it with scripts/Test-DqixPublicReadiness.ps1 and fails when
# the two lists differ, so the copies cannot drift apart silently.
$allowedSkipNames = @(
    'Test-DqixPreviewBackground.ps1', 'Test-DqixSymbolNativeAudit.ps1', 'Test-DqixOptionalFonts.ps1',
    'Test-DqixFontSealedExport.ps1', 'Test-DqixMapGeometryContract.ps1', 'Test-DqixGpcVerifier.ps1',
    'Test-DqixObg.ps1', 'Test-DqixOverlayEvidence.ps1', 'Test-DqixPlayerPreviewRealSample.ps1',
    'Test-DqixPlayerPreviewWorkspaceInventory.ps1', 'Test-DqixTextureCoverage.ps1', 'Test-DqixTextureEvidence.ps1'
)

function Write-Step([string]$Text) { Write-Host ('-- ' + $Text) }
function Fail([string]$Text) { throw ('PIPELINE FAILED [' + $script:CurrentStage + ']: ' + $Text) }
function Passed([string]$Text) { $script:Checks++; Write-Host ('PASS ' + $Text) }

function Invoke-Native([string]$FilePath, [string[]]$Arguments, [string]$WorkingDirectory) {
    $previous = (Get-Location).Path
    try {
        if ($WorkingDirectory) { Set-Location -LiteralPath $WorkingDirectory }
        # Capture the child's output so this function returns one integer, never a mix of
        # its output and its exit code.
        $output = & $FilePath @Arguments 2>&1
        $code = $LASTEXITCODE
        foreach ($line in @($output)) { if ($null -ne $line) { Write-Host ([string]$line) } }
        return [int]$code
    } finally { Set-Location -LiteralPath $previous }
}

function Get-NativeText([string]$FilePath, [string[]]$Arguments) {
    $output = & $FilePath @Arguments 2>&1
    $code = $LASTEXITCODE
    return [pscustomobject]@{ ExitCode = $code; Text = (@($output) -join "`n") }
}

function Get-HeadCommit {
    $text = Get-NativeText 'git' @('-C', $RepoRoot, 'rev-parse', 'HEAD')
    if ($text.ExitCode -ne 0) { Fail 'git rev-parse HEAD failed; this is not a git checkout.' }
    return $text.Text.Trim()
}

function Get-DqixExpectedGateCounts {
    $registryPath = Join-Path $RepoRoot 'tests\registry.json'
    if (!(Test-Path -LiteralPath $registryPath -PathType Leaf)) { Fail 'tests/registry.json is missing.' }
    try { $registry = Get-Content -LiteralPath $registryPath -Raw -Encoding UTF8 | ConvertFrom-Json }
    catch { Fail ('tests/registry.json is unreadable: ' + $_.Exception.Message) }
    if ($registry.SchemaVersion -ne 1 -or [string]$registry.Kind -cne 'dqix-test-registry') { Fail 'tests/registry.json header is not schema 1 dqix-test-registry.' }
    $gateEntries = @($registry.Tests | Where-Object { $_.Gate -eq $true })
    if ($gateEntries.Count -eq 0) { Fail 'tests/registry.json has no Gate=true suites.' }
    foreach ($entry in $gateEntries) {
        if ([string]$entry.Classification -cne 'rom-free') { Fail ('tests/registry.json marks a non-rom-free suite as Gate=true: ' + [string]$entry.Name) }
    }
    $skipCount = @($allowedSkipNames).Count
    $passed = $gateEntries.Count - $skipCount
    if ($passed -lt 0) { Fail 'the skip allowlist is larger than the Gate=true suite count in tests/registry.json.' }
    return [pscustomobject]@{ Total = $gateEntries.Count; Skipped = $skipCount; Passed = $passed }
}

function Assert-CleanTrackedTree {
    $text = Get-NativeText 'git' @('-C', $RepoRoot, 'status', '--porcelain', '--untracked-files=no')
    if ($text.ExitCode -ne 0) { Fail 'git status failed.' }
    if ($text.Text.Trim().Length -gt 0) {
        Fail ('the tracked tree has uncommitted changes, so no artifact can name its commit:' + "`n" + $text.Text.Trim())
    }
    Passed 'tracked tree is clean, so a build here can name its commit'
}

function Assert-Sha256([string]$RelativePath, [string]$Expected, [string]$ToolName) {
    $path = Join-Path $RepoRoot $RelativePath
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        Fail ($ToolName + ' is missing at ' + $RelativePath + '. Run ci/Get-DqixToolchain.ps1 with the tool URL set; the pipeline never assumes a tool is present.')
    }
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne $Expected) { Fail ($ToolName + ' hash is ' + $hash + ', expected ' + $Expected + '. A different binary is not accepted.') }
    Passed ($ToolName + ' matches its pinned SHA-256 (' + $hash.Substring(0, 12) + '...)')
}

function Get-DistPath {
    # Join-Path glues a rooted child onto the repo root, so an absolute -DistDirectory must
    # be taken as it is.
    if ([IO.Path]::IsPathRooted($DistDirectory)) { return $DistDirectory }
    return (Join-Path $RepoRoot $DistDirectory)
}

function Get-DotnetPath {
    $local = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
    if (Test-Path -LiteralPath $local) { return $local }
    $command = Get-Command 'dotnet' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    Fail ('no dotnet found. Install .NET SDK ' + $script:Pin.DotnetSdk + ', or set it at ' + $local + '.')
}

# ---------------------------------------------------------------- stage: docs

function Invoke-DocsStage {
    Write-Step 'docs: every tracked markdown file has a first heading and is not empty'
    $files = @((Get-NativeText 'git' @('-C', $RepoRoot, 'ls-files', '--', '*.md')).Text -split "`n")
    $files = @($files | Where-Object { $_.Trim().Length -gt 0 })
    if ($files.Count -eq 0) { Fail 'no tracked markdown file was found.' }
    # An empty file is a defect. A missing first heading is the author's choice, so it is
    # reported and counted, not treated as a failure of the pipeline.
    $bad = @()
    $noHeading = @()
    foreach ($relative in $files) {
        $path = Join-Path $RepoRoot $relative.Trim()
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { $bad += ($relative.Trim() + ' (listed by git, not on disk)'); continue }
        if ((Get-Item -LiteralPath $path).Length -eq 0) { $bad += ($relative.Trim() + ' (0 bytes)'); continue }
        $lines = @(Get-Content -LiteralPath $path -TotalCount 20 -Encoding UTF8)
        $heading = @($lines | Where-Object { $_ -match '^#\s+\S' })
        if ($heading.Count -eq 0) { $noHeading += $relative.Trim() }
    }
    if ($bad.Count -gt 0) { Fail ('markdown files that are missing or empty:' + "`n  " + ($bad -join "`n  ")) }
    Passed ($files.Count.ToString() + ' tracked markdown files are present and not empty; this is the docs-only light check')
    if ($noHeading.Count -gt 0) {
        Write-Host ('   note: ' + $noHeading.Count + ' file(s) have no "# " heading in the first 20 lines; this does not fail the stage:')
        foreach ($relative in ($noHeading | Select-Object -First 10)) { Write-Host ('     ' + $relative) }
    }
}

# ------------------------------------------------------------ stage: validate

function Invoke-ValidateStage {
    Write-Step 'validate: tool versions'
    $git = Get-NativeText 'git' @('--version')
    if ($git.ExitCode -ne 0) { Fail 'git is not available.' }
    $gitText = $git.Text.Trim()
    if ($gitText -notmatch '(\d+\.\d+\.\d+)') { Fail ('cannot read a version from: ' + $gitText) }
    $gitVersion = [version]$Matches[1]
    if ($gitVersion -lt $script:Pin.GitMinimum) { Fail ('git ' + $gitVersion + ' is older than the required ' + $script:Pin.GitMinimum + '.') }
    Passed ('git ' + $gitVersion + ' (minimum ' + $script:Pin.GitMinimum + ')')
    Write-Host ('   ' + $gitText)

    Write-Step 'validate: .NET SDK is the pinned version'
    $dotnet = Get-DotnetPath
    $sdk = Get-NativeText $dotnet @('--version')
    if ($sdk.ExitCode -ne 0) { Fail ('dotnet --version failed with exit ' + $sdk.ExitCode + '.') }
    if ($sdk.Text.Trim() -ne $script:Pin.DotnetSdk) {
        Fail ('the SDK is ' + $sdk.Text.Trim() + ', the pipeline pins ' + $script:Pin.DotnetSdk + '. Set DQIX_DOTNET_SDK_VERSION and install that SDK; do not build with another one.')
    }
    Passed ('dotnet ' + $script:Pin.DotnetSdk + ' is the pinned SDK')

    Write-Step 'validate: commit and tree state'
    $commit = Get-HeadCommit
    Passed ('HEAD is ' + $commit.Substring(0, 12) + ' (' + $commit + ')')
    Assert-CleanTrackedTree
    $short = (Get-NativeText 'git' @('-C', $RepoRoot, 'rev-parse', '--short=12', 'HEAD')).Text.Trim()
    Passed ('the build will cite ' + $short)

    Write-Step 'validate: required files'
    $required = @(
        'AGENTS.md', 'LICENSE', 'THIRD-PARTY-NOTICES.txt', 'data/dqix-release-files.json',
        'tests/registry.json', 'scripts/Test-DqixPublicReadiness.ps1', 'scripts/Test-DqixTestRegistry.ps1',
        'scripts/Publish-DqixSingleFile.ps1', 'scripts/Verify-DqixDependencies.ps1', '.gitattributes'
    )
    $missing = @()
    foreach ($relative in $required) {
        if (!(Test-Path -LiteralPath (Join-Path $RepoRoot $relative) -PathType Leaf)) { $missing += $relative }
    }
    if ($missing.Count -gt 0) { Fail ('required files are missing: ' + ($missing -join ', ')) }
    Passed ($required.Count.ToString() + ' required files are present')

    Write-Step 'validate: no game data, no third-party binary, no LFS pointer is tracked'
    $tracked = @((Get-NativeText 'git' @('-C', $RepoRoot, 'ls-files')).Text -split "`n" | Where-Object { $_.Trim().Length -gt 0 })
    if ($tracked.Count -eq 0) { Fail 'git ls-files returned nothing.' }
    # Owner-approved exception to the tracked-binary rule, dated 2026-12-14. Exactly these two
    # files may be tracked, and a new entry needs a new owner approval. Each entry is compared
    # with the whole tracked path, case for case, so a lookalike path, a copy under another name
    # and every other binary path still fail below.
    $trackedBinaryAllow = @(
        # Apicula: the Nitro metadata tool. 0BSD, 1,874,944 bytes, SHA-256
        # b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8. The toolchain check
        # requires it, no variable fetches it, and its upstream release rolls, so the file travels
        # in the repository instead of being downloaded.
        'apicula-latest-windows/apicula.exe',
        # FFmpeg: downloaded from the dated DQIX_FFMPEG_URL release and pinned to SHA-256
        # 6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d. A tracked copy is
        # accepted only at this exact path.
        'tools/ffmpeg/ffmpeg.exe'
    )
    # The two approved folders are listed by their permitted text files. Any other tracked file in
    # them is treated as an unapproved binary, so the exception covers the two named paths and
    # nothing beside them. Measured before this rule existed: a 1 KB dummy at
    # apicula-latest-windows/other.exe passed the old rule and failed later for another reason, so
    # the old rule did not enforce what its name says.
    $trackedTextAllow = @(
        'apicula-latest-windows/LICENSE.txt',
        'apicula-latest-windows/SOURCE.txt',
        'tools/ffmpeg/LICENSE.txt',
        'tools/ffmpeg/README.txt'
    )
    $forbidden = @()
    foreach ($relative in $tracked) {
        $name = $relative.Trim()
        # The licence and source note under apicula-latest-windows/ are authored text and
        # are tracked on purpose. The two binaries above are the only tracked binaries.
        if ($trackedBinaryAllow -ccontains $name) { continue }
        if ($name -match '^apicula-latest-windows/' -or $name -match '^tools/ffmpeg/') {
            if ($trackedTextAllow -ccontains $name) { continue }
            $forbidden += $name
            continue
        }
        if ($name -match '\.nds$' -or $name -match '^tools/dotnet/.*\.(exe|dll)$' -or $name -match '^UNPACKED/' -or
            $name -match '^TEXTURE_LIBRARY' -or $name -match '^FONT_MASK_LIBRARY/' -or
            $name -match '^SYMBOL_LIBRARY') { $forbidden += $name }
    }
    if ($forbidden.Count -gt 0) { Fail ('game-derived or third-party binary files are tracked:' + "`n  " + (($forbidden | Select-Object -First 20) -join "`n  ")) }
    Passed ($tracked.Count.ToString() + ' tracked files hold no ROM, no extracted asset and no unapproved third-party binary')

    # A Git LFS pointer is a short text file whose first line is exactly this string. The
    # bare URL also appears inside this script, because this script is what looks for it, so
    # matching the bare URL made the guard flag itself and fail every tree that carried it.
    # Anchor on the line a real pointer starts with; that is stricter, not weaker.
    $pointers = Get-NativeText 'git' @('-C', $RepoRoot, 'grep', '-l', '-I', '-E', '^version https://git-lfs\.github\.com/spec/v1$')
    if ($pointers.ExitCode -eq 0 -and $pointers.Text.Trim().Length -gt 0) { Fail ('LFS pointer files are tracked:' + "`n" + $pointers.Text) }
    Passed 'no Git LFS pointer file is tracked'

    $big = @()
    foreach ($relative in $tracked) {
        $path = Join-Path $RepoRoot $relative.Trim()
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $length = (Get-Item -LiteralPath $path).Length
            if ($length -gt $script:Pin.MaxTrackedBytes) { $big += ($relative.Trim() + ' (' + $length + ' bytes)') }
        }
    }
    if ($big.Count -gt 0) { Fail ('tracked files above ' + $script:Pin.MaxTrackedBytes + ' bytes:' + "`n  " + ($big -join "`n  ")) }
    Passed ('no tracked file is above ' + $script:Pin.MaxTrackedBytes + ' bytes')

    Write-Step 'validate: the pinned tools are present and unmodified'
    Assert-Sha256 $script:Pin.ApiculaPath $script:Pin.ApiculaSha256 'Apicula'
    Assert-Sha256 $script:Pin.FfmpegPath $script:Pin.FfmpegSha256 'FFmpeg'

    Write-Step 'validate: gate skip allowlist matches the pipeline copy'
    $gateScript = Join-Path $RepoRoot 'scripts\Test-DqixPublicReadiness.ps1'
    if (!(Test-Path -LiteralPath $gateScript -PathType Leaf)) { Fail 'scripts/Test-DqixPublicReadiness.ps1 is missing.' }
    $gateSource = Get-Content -LiteralPath $gateScript -Raw -Encoding UTF8
    $allowBlock = [regex]::Match($gateSource, '(?s)\$script:AllowedSkips\s*=\s*\[ordered\]@\{(.*?)\}')
    if (!$allowBlock.Success) { Fail 'cannot read the skip allowlist from scripts/Test-DqixPublicReadiness.ps1.' }
    $gateAllowNames = @([regex]::Matches($allowBlock.Groups[1].Value, "'([^']+\.ps1)'\s*=\s*'") | ForEach-Object { $_.Groups[1].Value })
    if ($gateAllowNames.Count -eq 0) { Fail 'the skip allowlist in scripts/Test-DqixPublicReadiness.ps1 is empty or unreadable.' }
    $onlyGate = @($gateAllowNames | Where-Object { $allowedSkipNames -notcontains $_ })
    $onlyPipeline = @($allowedSkipNames | Where-Object { $gateAllowNames -notcontains $_ })
    if ($onlyGate.Count -gt 0 -or $onlyPipeline.Count -gt 0) {
        Fail ('the gate skip allowlist and the pipeline copy differ: only in gate=[' + ($onlyGate -join ', ') + ']; only in pipeline=[' + ($onlyPipeline -join ', ') + '].')
    }
    Passed ('the gate skip allowlist and the pipeline copy match (' + $gateAllowNames.Count + ' suites)')

    # The test registry check (Test-DqixTestRegistry.ps1) runs once, as a gate suite. Running it
    # here as well duplicated the same work in validate:repository and test:rom-free-gate.
}

# --------------------------------------------------------------- stage: build

function Invoke-BuildStage {
    Write-Step 'build: compile the desktop project'
    $dotnet = Get-DotnetPath
    $sdk = Get-NativeText $dotnet @('--version')
    if ($sdk.ExitCode -ne 0 -or $sdk.Text.Trim() -ne $script:Pin.DotnetSdk) {
        Fail ('the SDK is not the pinned ' + $script:Pin.DotnetSdk + '; run the validate stage first.')
    }
    $project = Join-Path $RepoRoot 'src/DqixDesktop/DqixDesktop.csproj'
    if (!(Test-Path -LiteralPath $project)) { Fail 'src/DqixDesktop/DqixDesktop.csproj is missing.' }
    $result = Get-NativeText $dotnet @('build', $project, '-c', 'Release', '-r', 'win-x64')
    Write-Host $result.Text
    if ($result.ExitCode -ne 0) { Fail ('dotnet build exited ' + $result.ExitCode + '.') }
    if ($result.Text -notmatch '(\d+) Error\(s\)') { Fail 'the build output did not report an error count; cannot prove 0 errors.' }
    $errors = [int]$Matches[1]
    $warnings = 0
    if ($result.Text -match '(\d+) Warning\(s\)') { $warnings = [int]$Matches[1] }
    if ($errors -ne 0) { Fail ('dotnet build reported ' + $errors + ' error(s).') }
    Passed ('dotnet build reported 0 errors and ' + $warnings + ' warning(s)')
    return [pscustomobject]@{ Warnings = $warnings }
}

# ---------------------------------------------------------------- stage: test

function Write-GateSummaryFile([string]$Path, [string[]]$Lines) {
    $folder = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Path))
    if ($folder -and !(Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    Set-Content -LiteralPath $Path -Value $Lines -Encoding ASCII
}
function Write-GateFallbackJunit([string]$Path, [string]$Failure, [string]$LogPath, [double]$WallMilliseconds = 0) {
    $full = [IO.Path]::GetFullPath($Path)
    $folder = [IO.Path]::GetDirectoryName($full)
    if ($folder) { [void][IO.Directory]::CreateDirectory($folder) }
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $settings = New-Object System.Xml.XmlWriterSettings
    $settings.Encoding = New-Object System.Text.UTF8Encoding($false)
    $settings.Indent = $true
    $settings.NewLineChars = "`r`n"
    $writer = [System.Xml.XmlWriter]::Create($full, $settings)
    try {
        $writer.WriteStartDocument()
        $writer.WriteStartElement('testsuites')
        $writer.WriteStartElement('testsuite')
        $writer.WriteAttributeString('name', 'DQIX ROM-free readiness gate')
        $writer.WriteAttributeString('tests', '1')
        $writer.WriteAttributeString('failures', '1')
        $writer.WriteAttributeString('errors', '0')
        $writer.WriteAttributeString('skipped', '0')
        $writer.WriteAttributeString('time', '0.000')
        $writer.WriteStartElement('properties')
        $writer.WriteStartElement('property'); $writer.WriteAttributeString('name', 'suite_sum_ms'); $writer.WriteAttributeString('value', '0'); $writer.WriteEndElement()
        $writer.WriteStartElement('property'); $writer.WriteAttributeString('name', 'gate_wall_ms'); $writer.WriteAttributeString('value', ([int][Math]::Round($WallMilliseconds)).ToString($culture)); $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteStartElement('testcase')
        $writer.WriteAttributeString('classname', 'DQIX ROM-free readiness gate')
        $writer.WriteAttributeString('name', 'Test-DqixPublicReadiness.ps1')
        $writer.WriteAttributeString('time', '0.000')
        $writer.WriteStartElement('failure')
        $writer.WriteAttributeString('message', $Failure)
        $detail = $Failure
        if ($LogPath -and (Test-Path -LiteralPath $LogPath -PathType Leaf)) {
            try {
                $logText = Get-Content -LiteralPath $LogPath -Raw -ErrorAction Stop
                if ($logText.Length -gt 4000) { $logText = $logText.Substring($logText.Length - 4000) }
                $detail = $detail + "`n" + $logText
            } catch { }
        }
        $writer.WriteString($detail)
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteEndElement()
        $writer.WriteEndDocument()
    } finally { $writer.Dispose() }
}
function Get-FailedSuiteList([string[]]$SuiteLines) {
    if ($null -eq $SuiteLines) { return @() }
    $failed = @()
    foreach ($line in $SuiteLines) {
        $fields = $line -split '\|'
        if ($fields.Count -lt 6) { continue }
        $suiteExit = 0
        if ([int]::TryParse($fields[5], [ref]$suiteExit) -and $suiteExit -ne 0) {
            $failed += [pscustomobject]@{ File = $fields[1]; ExitCode = $suiteExit }
        }
    }
    return $failed
}
function Get-FailedSuiteOutputLine([string[]]$TextLines, [string]$SuiteFile) {
    $endIndex = -1
    for ($i = $TextLines.Count - 1; $i -ge 0; $i--) {
        if ($TextLines[$i] -like ('GATE-SUITE|' + $SuiteFile + '|*')) { $endIndex = $i; break }
    }
    if ($endIndex -lt 0) { return '' }
    $startIndex = -1
    for ($i = $endIndex - 1; $i -ge 0; $i--) {
        if ($TextLines[$i].Trim() -eq ('Running ' + $SuiteFile)) { $startIndex = $i; break }
    }
    if ($startIndex -lt 0) { return '' }
    $block = @()
    for ($i = $startIndex + 1; $i -lt $endIndex; $i++) {
        $trimmed = $TextLines[$i].Trim()
        if ($trimmed.Length -gt 0) { $block += $trimmed }
    }
    if ($block.Count -eq 0) { return '' }
    $at = $null
    foreach ($line in $block) {
        if ($line -match '^\s*At\s+(.+?):(\d+)\s+char:(\d+)\s*$') {
            $at = [pscustomobject]@{ File = [IO.Path]::GetFileName($Matches[1]); Line = $Matches[2] }
        }
    }
    $message = ''
    # Prefer the suite's own message line: it carries the full text without PowerShell's
    # CategoryInfo wrapper. The wrapper message is the fallback when no message line exists.
    foreach ($pattern in @('^\s*(FAIL|FAILED)\b', 'did not finish within', 'ROM-free release gate failed', '^\s*ERROR\b')) {
        $hit = @($block | Where-Object { $_ -match $pattern } | Select-Object -First 1)
        if ($hit.Count -gt 0) { $message = ($hit[0] -replace '\s+', ' ').Trim(); break }
    }
    if ($message.Length -eq 0) {
        foreach ($line in $block) {
            if ($line -match 'CategoryInfo\s*:\s*[^:]+:\s*\((.*):[A-Za-z_][\w.\[\]]*\)\s*\[') { $message = ($Matches[1] -replace '\s+', ' ').Trim(); break }
        }
    }
    if ($message.Length -eq 0) {
        $hit = @($block | Where-Object { $_ -match '(?i)Exception' -and $_ -notmatch '^\s*\+' -and $_ -notmatch '^CategoryInfo' } | Select-Object -First 1)
        if ($hit.Count -gt 0) { $message = (($hit[0] -replace '^\s*Exception:\s*', '') -replace '\s+', ' ').Trim() }
    }
    if ($message.Length -eq 0) {
        $hit = @($block | Where-Object { $_ -notmatch '^\s*\+' -and $_ -notmatch '^\s*At\s' -and $_ -notmatch '^CategoryInfo' -and $_ -notmatch '^FullyQualifiedErrorId' })
        if ($hit.Count -gt 0) { $message = ($hit[$hit.Count - 1] -replace '\s+', ' ').Trim() }
    }
    if ($message.Length -eq 0) { $message = ($block[$block.Count - 1] -replace '\s+', ' ').Trim() }
    if ($null -ne $at) { $message += ' (at ' + $at.File + ':' + $at.Line + ')' }
    return $message
}
function Invoke-TestStage {
    Write-Step 'test: the full ROM-free readiness gate'
    $gate = Join-Path $RepoRoot 'scripts\Test-DqixPublicReadiness.ps1'
    if (!(Test-Path -LiteralPath $gate)) { Fail 'Test-DqixPublicReadiness.ps1 is missing.' }
    $log = Join-Path ([IO.Path]::GetTempPath()) ('dqix-pipeline-gate-' + [guid]::NewGuid().ToString('N') + '.log')
    $errLog = $log + '.err'
    # The gate prints its own skip lines; keep the whole log so a failure names its failed suite.
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $dist = Join-Path $RepoRoot 'dist'
    if (!(Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
    $junitPath = Join-Path $dist 'gate-junit.xml'
    $summaryPath = Join-Path $dist 'gate-summary.txt'
    foreach ($stale in @($junitPath, $summaryPath)) { if (Test-Path -LiteralPath $stale) { Remove-Item -LiteralPath $stale -Force } }
    $arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $gate + '" -JunitPath "' + $junitPath + '"'
    if (![string]::IsNullOrWhiteSpace($SuiteSelectionFile)) { $arguments += ' -SuiteSelectionFile "' + $SuiteSelectionFile + '"' }
    $process = Start-Process -FilePath $powershell -ArgumentList $arguments -WorkingDirectory $RepoRoot -NoNewWindow -Wait -PassThru -RedirectStandardOutput $log -RedirectStandardError $errLog
    $code = $process.ExitCode
    $text = ''
    if (Test-Path -LiteralPath $log) { $text += (Get-Content -LiteralPath $log -Raw) }
    if (Test-Path -LiteralPath $errLog) { $text += (Get-Content -LiteralPath $errLog -Raw) }
    $textLines = @(($text -split "`r?`n"))
    $gateWall = 0.0
    if ($text -match '(?m)^GATE-END\|[^|\r\n]*\|(\d+)\|') { $gateWall = [double]$Matches[1] }
    # The gate prints one machine-readable count line. Passed, skipped and failed are separate;
    # a skipped suite is never added to the passed count.
    $passSummary = $text -match 'GATE-COUNTS\|passed=(\d+)\|skipped=(\d+)\|failed=(\d+)\|total=(\d+)\|full=(\d+)\|policy=(\w+)'
    if ($passSummary) {
        $passSuites = [int]$Matches[1]; $passSkips = [int]$Matches[2]; $failedGateSuites = [int]$Matches[3]
        $totalGateSuites = [int]$Matches[4]; $fullGateFlag = [int]$Matches[5]; $policyFlag = [string]$Matches[6]
    } else {
        $passSuites = 0; $passSkips = 0; $failedGateSuites = 0; $totalGateSuites = 0; $fullGateFlag = 0; $policyFlag = ''
    }
    $suiteLines = @($textLines | Where-Object { $_ -match '^GATE-SUITE\|' })
    $failedSuiteCount = 0
    $skipCount = 0
    $skippedSuiteNames = @()
    if ($text -match 'SKIPS:\s*(\d+)\s+skip report') { $skipCount = [int]$Matches[1] }
    foreach ($line in $suiteLines) {
        $fields = $line -split '\|'
        if ($fields.Count -ge 6) {
            $suiteExit = 0
            if ([int]::TryParse($fields[5], [ref]$suiteExit) -and $suiteExit -ne 0) { $failedSuiteCount++ }
            if ($fields[2] -eq 'skipped' -and [int]::TryParse($fields[5], [ref]$suiteExit) -and $suiteExit -eq 0) { $skippedSuiteNames += [string]$fields[1] }
            if ($text -notmatch 'SKIPS:\s*\d+\s+skip report') { [void][int]::TryParse($fields[4], [ref]$suiteExit); $skipCount += $suiteExit }
        }
    }
    $unexpectedSkips = @($skippedSuiteNames | Where-Object { $allowedSkipNames -notcontains $_ } | Select-Object -Unique)
    $failedSuites = @(Get-FailedSuiteList -SuiteLines $suiteLines)
    $failureMessage = $null
    if ($code -ne 0) {
        if ($failedSuites.Count -gt 0) {
            $failedNames = @($failedSuites | ForEach-Object { $_.File + ' (exit code ' + $_.ExitCode + ')' })
            $failedLabel = if ($failedSuites.Count -eq 1) { 'Failed suite: ' } else { 'Failed suites: ' }
            $failureMessage = 'the gate exited ' + $code + '. ' + $failedLabel + ($failedNames -join ', ') + '.'
            $suiteOutput = Get-FailedSuiteOutputLine -TextLines $textLines -SuiteFile $failedSuites[0].File
            if ($suiteOutput) { $failureMessage += ' Suite output: ' + $suiteOutput }
        } else {
            $gateFailure = @($textLines | Where-Object { $_ -match 'did not finish within|ROM-free release gate failed|gate failed|FAILED' } | Select-Object -First 1)
            $firstLine = if ($gateFailure.Count -gt 0) { $gateFailure[0].Trim() } else { '(none matched)' }
            $failureMessage = 'the gate exited ' + $code + '. No failed suite line was found. First failing line: ' + $firstLine
        }
    } elseif (!$passSummary) {
        $failureMessage = 'the gate exited 0 but did not print its GATE-COUNTS line; a green run must say how many suites passed, skipped and failed.'
    } elseif ($policyFlag -ne 'PASS') {
        $failureMessage = 'the gate reported policy=' + $policyFlag + '; a skipped suite is not a pass and every skip must be on the explicit allowlist.'
    } elseif ($unexpectedSkips.Count -gt 0) {
        $failureMessage = 'the gate skipped suites that are not on the explicit allowlist: ' + ($unexpectedSkips -join ', ')
    } elseif ($failedGateSuites -ne 0 -or $failedSuiteCount -ne 0) {
        $failureMessage = 'the gate reported ' + $failedGateSuites + ' failed suite(s); failures are never a pass.'
    } elseif ($fullGateFlag -eq 1) {
        $expectedGate = Get-DqixExpectedGateCounts
        if ($totalGateSuites -ne $expectedGate.Total) {
            $failureMessage = 'the full gate ran ' + $totalGateSuites + ' suites, tests/registry.json lists ' + $expectedGate.Total + ' Gate=true suites. A suite left the gate without the registry changing; restore it or change the registry on purpose.'
        } elseif ($passSuites -ne $expectedGate.Passed) {
            $failureMessage = 'the full gate passed ' + $passSuites + ' suites; tests/registry.json lists ' + $expectedGate.Total + ' Gate=true suites and the skip allowlist has ' + $expectedGate.Skipped + ' entries, so ' + $expectedGate.Passed + ' suites must pass. A skipped suite never counts as passed; restore the passed count or change the registry on purpose.'
        } elseif ($passSkips -ne $expectedGate.Skipped) {
            $failureMessage = 'the full gate skipped ' + $passSkips + ' suites; the skip allowlist has ' + $expectedGate.Skipped + ' entries and every allowlisted suite must stay skipped.'
        }
    } elseif (![string]::IsNullOrWhiteSpace($SuiteSelectionFile)) {
        $selectedExpected = @()
        if (Test-Path -LiteralPath $SuiteSelectionFile -PathType Leaf) { $selectedExpected = @(Get-Content -LiteralPath $SuiteSelectionFile -Encoding UTF8 | Where-Object { ([string]$_).Trim().Length -gt 0 }) }
        if ($totalGateSuites -ne $selectedExpected.Count) {
            $failureMessage = 'the scoped gate ran ' + $totalGateSuites + ' suites, the selection file names ' + $selectedExpected.Count + '.'
        }
    } elseif (!(Test-Path -LiteralPath $junitPath -PathType Leaf)) {
        $failureMessage = 'the gate wrote no JUnit report at ' + $junitPath
    } else {
        $failureMessage = 'the gate did not report a full-gate run; the registry-derived full-gate count can only be checked on a full gate.'
    }
    if ($null -eq $failureMessage -and !(Test-Path -LiteralPath $junitPath -PathType Leaf)) {
        $failureMessage = 'the gate wrote no JUnit report at ' + $junitPath
    }
    $failed = $null -ne $failureMessage
    $junitReportsFailure = $false
    if (Test-Path -LiteralPath $junitPath -PathType Leaf) {
        try {
            [xml]$junitXml = Get-Content -LiteralPath $junitPath -Raw -ErrorAction Stop
            foreach ($node in @($junitXml.SelectNodes('//testsuite'))) {
                $failureCount = 0
                $errorCount = 0
                if ([int]::TryParse([string]$node.GetAttribute('failures'), [ref]$failureCount) -and $failureCount -gt 0) { $junitReportsFailure = $true }
                if ([int]::TryParse([string]$node.GetAttribute('errors'), [ref]$errorCount) -and $errorCount -gt 0) { $junitReportsFailure = $true }
            }
        } catch { $junitReportsFailure = $false }
    }
    $needFallback = !(Test-Path -LiteralPath $junitPath -PathType Leaf)
    if ($failed -and ($code -eq 0 -or !$junitReportsFailure)) { $needFallback = $true }
    if ($needFallback) {
        $fallback = if ($failureMessage) { $failureMessage } else { 'gate failed without a JUnit report' }
        Write-GateFallbackJunit $junitPath $fallback $log $gateWall
    }
    $commit = 'unknown'
    try { $commit = Get-HeadCommit } catch { }
    $skipLines = @($textLines | Where-Object { $_ -match '^SKIPS:|^\s+\S+\.ps1:\s' })
    $summary = @()
    if (!$failed) {
        $summary += ('gate ' + $passSuites + ' passed, ' + $passSkips + ' skipped, 0 failed, ' + $totalGateSuites + ' total suite(s), ' + $skipCount + ' skip report(s), exit 0, policy PASS')
    } else {
        $summary += ('gate FAIL: exit ' + $code + ', ' + $suiteLines.Count + ' suite result(s), ' + $failedSuiteCount + ' failed suite(s), ' + $skipCount + ' skip report(s)')
        $summary += ('counts pass=' + $passSuites + ' skipped=' + $passSkips + ' failed=' + $failedGateSuites + ' total=' + $totalGateSuites)
        $summary += ('error ' + $failureMessage)
    }
    $summary += ('commit ' + $commit)
    $summary += ('log ' + $log)
    foreach ($line in $skipLines) { $summary += ('skip ' + $line.Trim()) }
    Write-GateSummaryFile $summaryPath $summary
    if ($failed) { Fail $failureMessage }
    Passed ('gate passed ' + $passSuites + ' suites, skipped ' + $passSkips + ' allowlisted suite(s), failed 0, total ' + $totalGateSuites + '; a skip is not a pass')
    Passed ('the gate wrote its JUnit test report from the same suite results: ' + $junitPath)
    foreach ($line in $skipLines) { Write-Host ('   skip: ' + $line.Trim()) }
    return [pscustomobject]@{ Suites = $passSuites; Skips = $passSkips; Failed = $failedGateSuites; Total = $totalGateSuites; Log = $log }
}

# ------------------------------------------------------------- stage: package

function Invoke-PackageStage {
    Write-Step 'package: one self-contained executable'
    Assert-CleanTrackedTree
    $publish = Join-Path $RepoRoot 'scripts\Publish-DqixSingleFile.ps1'
    if (!(Test-Path -LiteralPath $publish)) { Fail 'Publish-DqixSingleFile.ps1 is missing.' }
    $out = Get-DistPath
    if (!(Test-Path -LiteralPath $out)) { New-Item -ItemType Directory -Path $out -Force | Out-Null }
    # A child PowerShell keeps Write-Host off this job's pipe, so dotnet's own words were lost when
    # the publish failed. Send them to two files and echo the tail here, before the same Fail runs.
    $publishOut = Join-Path $RepoRoot 'publish-output.log'
    $publishErr = Join-Path $RepoRoot 'publish-error.log'
    $psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $q = [string][char]34
    $publishRun = Join-Path $RepoRoot 'publish-run.cmd'
    $publishLines = @('@echo off')
    $publishLines += ($q + $psExe + $q + ' -NoProfile -STA -ExecutionPolicy Bypass -File ' + $q + $publish + $q + ' -Output ' + $q + $out + $q + ' > ' + $q + $publishOut + $q + ' 2> ' + $q + $publishErr + $q)
    Set-Content -LiteralPath $publishRun -Value ($publishLines -join "`r`n") -Encoding ASCII
    # cmd writes the child's output straight to the two files. A pipe here would stay open while any
    # child of the child keeps a copy of it, and the wait would never end.
    $code = Invoke-Native $publishRun @() $RepoRoot
    $text = ''
    foreach ($p in @($publishOut, $publishErr)) {
        if (Test-Path -LiteralPath $p) {
            # A process the publish leaves behind can still hold the file, so read it with sharing.
            $reader = $null
            $stream = [IO.File]::Open($p, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
            try { $reader = New-Object IO.StreamReader($stream); $text += ($reader.ReadToEnd() + [string][char]10) }
            finally { if ($reader) { $reader.Dispose() }; $stream.Dispose() }
        }
    }
    if ($code -ne 0) {
        $lines = @(($text -split '\r?\n') | Where-Object { $_.Trim().Length -gt 0 })
        $tail = @($lines | Select-Object -Last 40)
        Write-Host ('--- publish output, last ' + $tail.Count + ' of ' + $lines.Count + ' line(s); full text in ' + $publishOut + ' and ' + $publishErr + ' ---')
        foreach ($line in $tail) { Write-Host ('   ' + $line) }
        Fail ('Publish-DqixSingleFile.ps1 exited ' + $code + '.')
    }
    Write-Host ('publish output kept in ' + $publishOut + ' and ' + $publishErr)
    $exe = Join-Path $out 'DQIXAssetExplorer.exe'
    if (!(Test-Path -LiteralPath $exe)) { Fail ('no DQIXAssetExplorer.exe in ' + $out) }
    $item = Get-Item -LiteralPath $exe
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    $commit = Get-HeadCommit
    $version = Get-NativeText $exe @('-Version')
    if ($version.ExitCode -ne 0) { Fail ('the published exe answered -Version with exit ' + $version.ExitCode + '.') }
    # This is a GUI-subsystem exe, so PowerShell does not capture its console output. The
    # file metadata carries the same ProductVersion and is what the receipt records.
    $productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($productVersion)) { Fail 'the published exe has no ProductVersion in its file metadata.' }
    if (![string]::IsNullOrWhiteSpace($version.Text.Trim())) { Write-Host ('   -Version said  ' + $version.Text.Trim()) }
    $dotnet = Get-DotnetPath
    $receipt = [ordered]@{
        SchemaVersion = 1
        Commit        = $commit
        Path          = $exe
        Bytes         = $item.Length
        Sha256        = $hash
        VersionReport = $productVersion
        DotnetSdk     = (Get-NativeText $dotnet @('--version')).Text.Trim()
        BuiltAtUtc    = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    }
    $receiptPath = Join-Path $out 'artifact.json'
    ($receipt | ConvertTo-Json) | Set-Content -LiteralPath $receiptPath -Encoding ASCII
    Passed ('published ' + $exe)
    Write-Host ('   bytes         ' + $item.Length)
    Write-Host ('   sha256        ' + $hash)
    Write-Host ('   version       ' + $productVersion)
    Write-Host ('   commit        ' + $commit)
    Write-Host ('   receipt       ' + $receiptPath)
    return $receipt
}

# -------------------------------------------------------------- stage: verify

function Invoke-VerifyStage {
    Write-Step 'verify: the artifact matches its receipt and runs alone'
    $out = Get-DistPath
    $receiptPath = Join-Path $out 'artifact.json'
    if (!(Test-Path -LiteralPath $receiptPath)) { Fail ('no receipt at ' + $receiptPath + '. Run the package stage first.') }
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    $exe = [string]$receipt.Path
    if (!(Test-Path -LiteralPath $exe)) {
        # In the pipeline the package and verify stages can land on different runners, so the
        # absolute path in the receipt may not exist here. The artifact itself is the receipt's
        # sibling, and its hash still has to match.
        $fallback = Join-Path $out 'DQIXAssetExplorer.exe'
        if (!(Test-Path -LiteralPath $fallback)) { Fail ('the receipt names ' + $exe + ', which is not there, and no copy sits beside the receipt.') }
        Write-Host ('   note: the receipt path does not exist here; verifying ' + $fallback + ' instead, against the recorded hash')
        $exe = $fallback
    }
    $item = Get-Item -LiteralPath $exe
    if ($item.Length -ne [int64]$receipt.Bytes) { Fail ('size is ' + $item.Length + ', the receipt says ' + $receipt.Bytes + '.') }
    Passed ('size matches the receipt: ' + $item.Length + ' bytes')
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne [string]$receipt.Sha256) { Fail ('sha256 is ' + $hash + ', the receipt says ' + $receipt.Sha256 + '.') }
    Passed ('sha256 matches the receipt: ' + $hash)
    $head = Get-HeadCommit
    if ($head -ne [string]$receipt.Commit) { Fail ('the receipt names commit ' + $receipt.Commit + ', HEAD is ' + $head + '.') }
    Passed ('the receipt names HEAD ' + $head.Substring(0, 12))
    $short = $head.Substring(0, 12)
    $productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ($productVersion -ne [string]$receipt.VersionReport) { Fail ('ProductVersion is ' + $productVersion + ', the receipt says ' + $receipt.VersionReport + '.') }
    if ($productVersion -notmatch [regex]::Escape($short)) { Fail ('ProductVersion does not cite ' + $short + ': ' + $productVersion) }
    Passed ('the exe cites its own commit in ProductVersion: ' + $productVersion)

    Write-Step 'verify: the exe runs with nothing beside it'
    $alone = Join-Path ([IO.Path]::GetTempPath()) ('dqix-alone-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $alone | Out-Null
    $copy = Join-Path $alone 'DQIXAssetExplorer.exe'
    try {
        Copy-Item -LiteralPath $exe -Destination $copy
        $aloneVersion = Get-NativeText $copy @('-Version')
        if ($aloneVersion.ExitCode -ne 0) { Fail ('the exe alone in an empty folder answered -Version with exit ' + $aloneVersion.ExitCode + '.') }
        $aloneProduct = (Get-Item -LiteralPath $copy).VersionInfo.ProductVersion
        if ($aloneProduct -ne $productVersion) { Fail ('the exe alone reports ProductVersion ' + $aloneProduct + ', not ' + $productVersion + '.') }
        Passed ('the exe runs alone in an empty folder, exit 0, ProductVersion ' + $aloneProduct)
        $extra = @(Get-ChildItem -LiteralPath $alone -File | Where-Object { $_.Name -ne 'DQIXAssetExplorer.exe' })
        if ($extra.Count -gt 0) { Fail ('the exe wrote ' + $extra.Count + ' file(s) next to itself on -Version: ' + ($extra.Name -join ', ')) }
        Passed 'the exe writes nothing beside itself'
    } finally {
        Remove-Item -LiteralPath $alone -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host '   this stage only calls -Version, which needs no window and no workspace'
}

# -------------------------------------------------------------- stage: accept

function Invoke-AcceptStage {
    Write-Step 'accept: release acceptance is a human decision'
    if (!$ConfirmAcceptance) {
        Fail 'release acceptance is manual. Run it with -ConfirmAcceptance only after the artifact passed verify and a person accepted it.'
    }
    $out = Get-DistPath
    $receiptPath = Join-Path $out 'artifact.json'
    if (!(Test-Path -LiteralPath $receiptPath -PathType Leaf)) { Fail 'no receipt to accept.' }
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    if ([int]$receipt.SchemaVersion -ne 1) { Fail ('the receipt schema version is ' + [string]$receipt.SchemaVersion + ', expected 1.') }
    $commit = [string]$receipt.Commit
    if ([string]::IsNullOrWhiteSpace($commit) -or $commit.Length -lt 12) { Fail 'the receipt has no commit to name the packaged artifact.' }
    $head = Get-HeadCommit
    if ($head -ne $commit) {
        Fail ('the receipt names commit ' + $commit + ', HEAD is ' + $head + '. This receipt does not belong to this pipeline commit.')
    }
    Passed ('the receipt names HEAD ' + $commit.Substring(0, 12))

    # The packaged 300 MB exe is not a GitLab artifact. It is saved outside the runner
    # folder by ci/Save-DqixArtifact.ps1 for this commit; accept it only after proving the
    # file is exactly the one named by the downloaded receipt.
    $short = $commit.Substring(0, 12)
    $saved = Join-Path $ArtifactsDirectory ('DQIXAssetExplorer-' + $short + '.exe')
    $receiptExe = [string]$receipt.Path
    $sibling = Join-Path $out 'DQIXAssetExplorer.exe'
    $candidates = @($saved, $receiptExe, $sibling)
    $exe = $null
    foreach ($candidate in $candidates) {
        if (![string]::IsNullOrWhiteSpace($candidate) -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { $exe = $candidate; break }
    }
    if ($null -eq $exe) {
        Fail ('no packaged exe found to accept. Checked: ' + (($candidates | Where-Object { $_ }) -join '; ') + '. The package job saves the exe on the Windows runner under ' + $ArtifactsDirectory + '; the GitLab artifact carries only dist/artifact.json.')
    }
    if ($exe -ne $saved) { Write-Host ('   note: saved copy ' + $saved + ' is not present here; verifying ' + $exe + ' against the receipt') }
    $item = Get-Item -LiteralPath $exe
    if ($item.Length -ne [int64]$receipt.Bytes) {
        Fail ('the file to accept is ' + $item.Length + ' bytes, the receipt says ' + $receipt.Bytes + ': ' + $exe + '. A different file is not accepted.')
    }
    Passed ('size matches the receipt: ' + $item.Length + ' bytes')
    $hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne ([string]$receipt.Sha256).ToLowerInvariant()) {
        Fail ('the file to accept has sha256 ' + $hash + ', the receipt says ' + $receipt.Sha256 + ': ' + $exe + '. A different file is not accepted.')
    }
    Passed ('sha256 matches the receipt: ' + $hash)
    $productVersion = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($productVersion) -or $productVersion -ne [string]$receipt.VersionReport) {
        Fail ('the file to accept has ProductVersion ' + $productVersion + ', the receipt says ' + $receipt.VersionReport + ': ' + $exe + '. A different file is not accepted.')
    }
    Passed ('ProductVersion matches the receipt: ' + $productVersion)
    Passed ('accepted artifact ' + $exe)
    Write-Host ('   bytes   ' + $item.Length)
    Write-Host ('   sha256  ' + $hash)
    Write-Host ('   commit  ' + $commit)
    Write-Host '   Nothing was uploaded or published. Publishing needs the owner''s word.'
}

# -------------------------------------------------------------------- runner

try {
    Write-Host ('stage ' + $Stage + ' | ' + $RepoRoot)
    if ($Stage -eq 'docs') { Invoke-DocsStage }
    elseif ($Stage -eq 'validate') { Invoke-ValidateStage }
    elseif ($Stage -eq 'build') { $null = Invoke-BuildStage }
    elseif ($Stage -eq 'test') { $null = Invoke-TestStage }
    # The package stage runs its own verification, so no job can skip it. The exe that was just
    # published is checked against its receipt right here, on the same disk.
    elseif ($Stage -eq 'package') { $null = Invoke-PackageStage; Invoke-VerifyStage }
    elseif ($Stage -eq 'verify') { Invoke-VerifyStage }
    elseif ($Stage -eq 'accept') { Invoke-AcceptStage }
    elseif ($Stage -eq 'all') {
        Invoke-ValidateStage
        $build = Invoke-BuildStage
        $test = Invoke-TestStage
        $null = Invoke-PackageStage
        Invoke-VerifyStage
        Write-Host ('build warnings ' + $build.Warnings + ', gate suites ' + $test.Suites + ', skip reports ' + $test.Skips + ', gate log ' + $test.Log)
    }
    Write-Host ('STAGE ' + $Stage + ': PASS (' + $script:Checks + ' check(s))')
    exit 0
} catch {
    Write-Host ('STAGE ' + $Stage + ': FAIL')
    Write-Host $_.Exception.Message
    exit 1
}
