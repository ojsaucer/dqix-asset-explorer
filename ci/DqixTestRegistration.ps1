# Automated test-registration protection.
#
# Dot-source this file and call:
#   Test-DqixRegisteredSuiteProtection -RepoRoot <repo>
#   Get-DqixGateSkipAllowlist -RepoRoot <repo>
#   Test-DqixSkippedSuiteAllowlist -SuiteResults <objects> -AllowedSkips <hashtable>
#
# Baseline suites live in tests/registry-baseline.json. Removing or renaming one listed
# suite fails unless AllowRemovedOrRenamed names it with a non-empty reason. The gate's
# explicit $script:AllowedSkips table is the only skip allowlist; any skipped suite not
# on it fails, and a skipped suite is counted as skipped, never passed.

function Get-DqixGateSkipAllowlist {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepoRoot)
    $repo = (Resolve-Path -LiteralPath $RepoRoot).Path
    $gatePath = Join-Path $repo 'scripts\Test-DqixPublicReadiness.ps1'
    if (!(Test-Path -LiteralPath $gatePath -PathType Leaf)) { throw ('Gate script is missing: ' + $gatePath) }
    $text = [IO.File]::ReadAllText($gatePath)
    $block = [regex]::Match($text, '(?s)\$script:AllowedSkips\s*=\s*\[ordered\]@\{(.*?)\}')
    if (!$block.Success) { throw ('Gate script has no $script:AllowedSkips block: ' + $gatePath) }
    $result = [ordered]@{}
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($line in ($block.Groups[1].Value -split "`r?`n")) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        $entry = [regex]::Match($line, "^\s*'([^']+)'\s*=\s*'((?:[^']|'')*)'\s*$")
        if (!$entry.Success) { throw ('Unrecognized gate skip allowlist line: ' + $line.Trim()) }
        $name = $entry.Groups[1].Value
        $reason = $entry.Groups[2].Value.Replace("''", "'")
        if (!$seen.Add($name)) { throw ('Duplicate gate skip allowlist entry: ' + $name) }
        $result[$name] = $reason
    }
    return $result
}

function Test-DqixRegisteredSuiteProtection {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepoRoot)
    $repo = (Resolve-Path -LiteralPath $RepoRoot).Path
    $failures = New-Object 'System.Collections.Generic.List[string]'
    $messages = New-Object 'System.Collections.Generic.List[string]'
    $registryPath = Join-Path $repo 'tests\registry.json'
    $baselinePath = Join-Path $repo 'tests\registry-baseline.json'
    $registry = $null
    $baseline = $null
    if (!(Test-Path -LiteralPath $registryPath -PathType Leaf)) {
        $failures.Add('Test registry is missing: ' + $registryPath)
    } else {
        try { $registry = Get-Content -LiteralPath $registryPath -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { $failures.Add('Test registry is unreadable: ' + $_.Exception.Message) }
    }
    if (!(Test-Path -LiteralPath $baselinePath -PathType Leaf)) {
        $failures.Add('Test registry baseline is missing: ' + $baselinePath)
    } else {
        try { $baseline = Get-Content -LiteralPath $baselinePath -Raw -Encoding UTF8 | ConvertFrom-Json }
        catch { $failures.Add('Test registry baseline is unreadable: ' + $_.Exception.Message) }
    }
    if ($null -ne $registry -and ($registry.SchemaVersion -ne 1 -or [string]$registry.Kind -cne 'dqix-test-registry')) {
        $failures.Add('Test registry header is not schema 1 dqix-test-registry.')
    }
    if ($null -ne $baseline -and ($baseline.SchemaVersion -ne 1 -or [string]$baseline.Kind -cne 'dqix-test-registry-baseline')) {
        $failures.Add('Test registry baseline header is not schema 1 dqix-test-registry-baseline.')
    }
    $currentNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $gateNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    if ($null -ne $registry) {
        foreach ($entry in @($registry.Tests)) {
            if ($null -eq $entry -or $null -eq $entry.PSObject.Properties['Name']) { continue }
            $name = [string]$entry.Name
            if ([string]::IsNullOrWhiteSpace($name)) { continue }
            [void]$currentNames.Add($name)
            if ($entry.PSObject.Properties['Gate'] -and $entry.Gate -eq $true) { [void]$gateNames.Add($name) }
        }
    }
    $expected = @()
    $allowRemoved = @{}
    if ($null -ne $baseline) {
        $expected = @($baseline.ExpectedSuites | ForEach-Object { [string]$_ })
        if ($baseline.PSObject.Properties['AllowRemovedOrRenamed'] -and $null -ne $baseline.AllowRemovedOrRenamed) {
            foreach ($property in $baseline.AllowRemovedOrRenamed.PSObject.Properties) {
                $allowRemoved[[string]$property.Name] = [string]$property.Value
                if ([string]::IsNullOrWhiteSpace([string]$property.Value)) {
                    $failures.Add('AllowRemovedOrRenamed entry has no reason: ' + [string]$property.Name)
                }
            }
        }
        if ($expected.Count -lt 1) { $failures.Add('Test registry baseline lists no suites.') }
        $expectedSeen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
        foreach ($name in $expected) {
            if ([string]::IsNullOrWhiteSpace($name)) { $failures.Add('Test registry baseline has an empty suite name.'); continue }
            if (!$expectedSeen.Add($name)) { $failures.Add('Test registry baseline lists a suite twice: ' + $name) }
            if ($null -ne $registry -and -not $currentNames.Contains($name)) {
                if ($allowRemoved.ContainsKey($name)) {
                    $reason = [string]$allowRemoved[$name]
                    if ([string]::IsNullOrWhiteSpace($reason)) { $failures.Add('AllowRemovedOrRenamed entry has no reason: ' + $name) }
                    else { $messages.Add(('ALLOWED REMOVAL: {0}: {1}' -f $name, $reason)) }
                } else {
                    $failures.Add(('Registered suite removed or renamed without an allowlist entry: ' + $name))
                }
            }
        }
    }
    $allowedSkips = [ordered]@{}
    try {
        $allowedSkips = Get-DqixGateSkipAllowlist -RepoRoot $repo
    } catch {
        $failures.Add('Gate skip allowlist is unreadable: ' + $_.Exception.Message)
    }
    if ($null -ne $registry) {
        foreach ($skipName in @($allowedSkips.Keys)) {
            if (!$gateNames.Contains([string]$skipName)) {
                $failures.Add('Gate skip allowlist names a suite that is not Gate=true in tests/registry.json: ' + [string]$skipName)
            }
            if ([string]::IsNullOrWhiteSpace([string]$allowedSkips[$skipName])) {
                $failures.Add('Gate skip allowlist entry has no reason: ' + [string]$skipName)
            }
        }
    }
    return [pscustomobject]@{
        Ok                = ($failures.Count -eq 0)
        Failures          = @($failures.ToArray())
        Messages          = @($messages.ToArray())
        ExpectedSuiteCount = $expected.Count
        CurrentSuiteCount = $currentNames.Count
        AllowedSkipCount  = $allowedSkips.Count
        AllowedSkips      = $allowedSkips
    }
}

function Test-DqixSkippedSuiteAllowlist {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][object[]]$SuiteResults,
        [Parameter(Mandatory = $true)][System.Collections.IDictionary]$AllowedSkips
    )
    $failures = New-Object 'System.Collections.Generic.List[string]'
    $messages = New-Object 'System.Collections.Generic.List[string]'
    $passed = 0
    $skipped = 0
    $failed = 0
    foreach ($result in @($SuiteResults)) {
        $file = ''
        if ($null -ne $result -and $result.PSObject.Properties['File']) { $file = [string]$result.File }
        $status = ''
        if ($null -ne $result -and $result.PSObject.Properties['Status']) { $status = [string]$result.Status }
        $exitCode = 0
        if ($null -ne $result -and $result.PSObject.Properties['ExitCode']) { $exitCode = [int]$result.ExitCode }
        if ($exitCode -ne 0) {
            $failed++
            $failures.Add(('Suite failed: {0} (exit {1})' -f $file, $exitCode))
            continue
        }
        if ($status -eq 'skipped') {
            $skipped++
            if (!$AllowedSkips.Contains($file)) {
                $failures.Add(('Skipped suite is not on the explicit allowlist: ' + $file))
            } else {
                $reason = [string]$AllowedSkips[$file]
                if ([string]::IsNullOrWhiteSpace($reason)) {
                    $failures.Add(('Skip allowlist entry has no reason: ' + $file))
                } else {
                    $messages.Add(('ALLOWLISTED SKIP: {0}: {1}' -f $file, $reason))
                }
            }
        } else {
            $passed++
        }
    }
    return [pscustomobject]@{
        Ok       = ($failures.Count -eq 0)
        Passed   = $passed
        Skipped  = $skipped
        Failed   = $failed
        Failures = @($failures.ToArray())
        Messages = @($messages.ToArray())
    }
}
