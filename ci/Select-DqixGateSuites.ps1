<# .SYNOPSIS
Selects the gate suites affected by a list of changed paths.
.DESCRIPTION
Reads ci/suite-selection.json and tests/registry.json. Returns an object with Mode
(full or affected), Suites, LedgerVerification, Reasons and ChangedPaths. Any full-gate
pattern, any unmatched path, or an explicit -Full switch returns Mode=full.
.EXAMPLE
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\ci\Select-DqixGateSuites.ps1 -ChangedPathsFile C:\temp\changed.txt -OutFile C:\temp\suites.txt
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string[]]$ChangedPaths = @(),
    [string]$ChangedPathsFile = '',
    [string]$OutFile = '',
    [switch]$Full
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent $PSScriptRoot }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$configPath = Join-Path $PSScriptRoot 'suite-selection.json'
$registryPath = Join-Path $RepoRoot 'tests\registry.json'
if (!(Test-Path -LiteralPath $configPath -PathType Leaf)) { throw ('Missing suite selection config: ' + $configPath) }
if (!(Test-Path -LiteralPath $registryPath -PathType Leaf)) { throw ('Missing test registry: ' + $registryPath) }
$config = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
$registry = Get-Content -LiteralPath $registryPath -Raw -Encoding UTF8 | ConvertFrom-Json

if (![string]::IsNullOrWhiteSpace($ChangedPathsFile)) {
    if (!(Test-Path -LiteralPath $ChangedPathsFile -PathType Leaf)) { throw ('Changed paths file is missing: ' + $ChangedPathsFile) }
    $ChangedPaths = @(Get-Content -LiteralPath $ChangedPathsFile -Encoding UTF8 | ForEach-Object { ([string]$_).Trim() } | Where-Object { $_.Length -gt 0 })
}
$paths = @($ChangedPaths | ForEach-Object { ([string]$_).Replace('\', '/').Trim() } | Where-Object { $_.Length -gt 0 } | Select-Object -Unique)

function Convert-GlobToRegex([string]$Glob) {
    $escaped = [regex]::Escape($Glob.Replace('\', '/'))
    $escaped = $escaped.Replace('\*\*', '.*')
    $escaped = $escaped.Replace('\*', '[^/]*')
    $escaped = $escaped.Replace('\?', '[^/]')
    return ('^' + $escaped + '$')
}
function Test-PathPattern([string]$Path, [string]$Pattern) {
    return [regex]::IsMatch($Path, (Convert-GlobToRegex $Pattern), [Text.RegularExpressions.RegexOptions]::IgnoreCase)
}
function Test-AnyPattern([string]$Path, [object[]]$Patterns) {
    foreach ($pattern in @($Patterns)) {
        if ([string]::IsNullOrWhiteSpace([string]$pattern)) { continue }
        if (Test-PathPattern $Path ([string]$pattern)) { return $true }
    }
    return $false
}

$gateSuites = @($registry.Tests | Where-Object { $_.Gate -eq $true })
$gateByName = @{}
$areaSuites = @{}
foreach ($entry in $gateSuites) {
    $name = [string]$entry.Name
    $gateByName[$name] = $entry
    $area = [string]$entry.Area
    if (!$areaSuites.ContainsKey($area)) { $areaSuites[$area] = New-Object System.Collections.ArrayList }
    [void]$areaSuites[$area].Add($name)
}

if ($Full) {
    $allSuites = @($gateSuites | ForEach-Object { [string]$_.Name })
    $result = [pscustomobject]@{ Mode = 'full'; Suites = $allSuites; LedgerVerification = $true; Reasons = @('full gate requested'); ChangedPaths = $paths }
    if (![string]::IsNullOrWhiteSpace($OutFile)) { Set-Content -LiteralPath $OutFile -Value $allSuites -Encoding ASCII }
    return $result
}

$reasons = New-Object System.Collections.ArrayList
$selected = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
$ledger = $false
$fullGate = $false

foreach ($suite in @($config.AlwaysSuites)) {
    $name = [string]$suite
    if ($gateByName.ContainsKey($name)) { [void]$selected.Add($name) } else { throw ('AlwaysSuites names a suite that is not in the gate: ' + $name) }
}

foreach ($path in $paths) {
    if (Test-AnyPattern $path @($config.LedgerPatterns)) { $ledger = $true }
    if (Test-AnyPattern $path @($config.FullGatePatterns)) {
        $fullGate = $true
        [void]$reasons.Add('full-gate path: ' + $path)
        continue
    }
    # A changed Test-Dqix*.ps1 selects that suite directly when it is a gate suite.
    $leaf = $path.Substring($path.LastIndexOf('/') + 1)
    if ($leaf -match '^Test-Dqix[A-Za-z0-9]+\.ps1$' -and $gateByName.ContainsKey($leaf)) {
        [void]$selected.Add($leaf)
        continue
    }
    if (Test-AnyPattern $path @($config.NonCodePatterns)) { continue }
    $matched = $false
    foreach ($rule in @($config.Rules)) {
        if (!(Test-AnyPattern $path @($rule.Patterns))) { continue }
        $matched = $true
        if ($null -ne $rule.PSObject.Properties['Areas']) {
            foreach ($area in @($rule.Areas)) {
                $areaName = [string]$area
                if ($areaSuites.ContainsKey($areaName)) {
                    foreach ($name in @($areaSuites[$areaName])) { [void]$selected.Add([string]$name) }
                }
            }
        }
        if ($null -ne $rule.PSObject.Properties['Suites']) {
            foreach ($suite in @($rule.Suites)) {
                $name = [string]$suite
                if ($gateByName.ContainsKey($name)) { [void]$selected.Add($name) } else { throw ('Rule names a suite that is not in the gate: ' + $name) }
            }
        }
    }
    if (!$matched) {
        $fullGate = $true
        [void]$reasons.Add('unmatched path: ' + $path)
    }
}

if ($fullGate) {
    $allSuites = @($gateSuites | ForEach-Object { [string]$_.Name })
    if (![string]::IsNullOrWhiteSpace($OutFile)) { Set-Content -LiteralPath $OutFile -Value $allSuites -Encoding ASCII }
    return [pscustomobject]@{ Mode = 'full'; Suites = $allSuites; LedgerVerification = $true; Reasons = @($reasons); ChangedPaths = $paths }
}

$ordered = @($gateSuites | ForEach-Object { [string]$_.Name } | Where-Object { $selected.Contains($_) })
if (![string]::IsNullOrWhiteSpace($OutFile)) { Set-Content -LiteralPath $OutFile -Value $ordered -Encoding ASCII }
if ($paths.Count -eq 0) { [void]$reasons.Add('no changed paths; always suites only') }
return [pscustomobject]@{ Mode = 'affected'; Suites = $ordered; LedgerVerification = $ledger; Reasons = @($reasons); ChangedPaths = $paths }
