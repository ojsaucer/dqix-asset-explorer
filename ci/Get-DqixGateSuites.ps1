# Canonical gate suite derivation from tests/registry.json.
#
# Dot-source this file and call Get-DqixGateSuitePlan -RepoRoot <path>. The expected
# gate suite list and count come from registry entries with Gate=true and Classification
# rom-free. Every such script file must exist, so a deleted gate test fails closed.
# Two suites keep their gate-runner flags here; membership and count stay registry-only.

function Get-DqixGateSuitePlan {
    [CmdletBinding()]
    param([Parameter(Mandatory = $true)][string]$RepoRoot)
    $repo = (Resolve-Path -LiteralPath $RepoRoot).Path
    $registryPath = Join-Path $repo 'tests\registry.json'
    if (!(Test-Path -LiteralPath $registryPath -PathType Leaf)) { throw ('Gate suite registry is missing: ' + $registryPath) }
    try {
        $registry = Get-Content -LiteralPath $registryPath -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        throw ('Gate suite registry is unreadable: ' + $registryPath + ' (' + $_.Exception.Message + ')')
    }
    if ($registry.SchemaVersion -ne 1 -or [string]$registry.Kind -cne 'dqix-test-registry') {
        throw ('Gate suite registry header is not schema 1 dqix-test-registry: ' + $registryPath)
    }
    $argOverrides = @{
        'Test-DqixTextureRoundTrip.ps1' = @('-SyntheticOnly')
        'Test-DqixAreaScenes.ps1' = @('-SkipRealAreas', '-SkipUI')
    }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    $specs = New-Object System.Collections.ArrayList
    foreach ($entry in @($registry.Tests)) {
        if ($entry.Gate -ne $true) { continue }
        $name = [string]$entry.Name
        if ([string]::IsNullOrWhiteSpace($name)) { throw ('Gate suite registry has an entry with no Name: ' + $registryPath) }
        if (!$seen.Add($name)) { throw ('Gate suite is registered twice: ' + $name) }
        if ([string]$entry.Classification -cne 'rom-free') {
            throw ('Gate suite is not classified rom-free: ' + $name + ' (' + [string]$entry.Classification + ')')
        }
        $relative = $name.Replace('/', '\')
        $path = $null
        if ($name -match '^tests/') {
            $candidate = Join-Path $repo $relative
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $path = $candidate }
        } else {
            $candidate = Join-Path $repo ('scripts\' + $relative)
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $path = $candidate }
            else {
                $candidate = Join-Path $repo $relative
                if (Test-Path -LiteralPath $candidate -PathType Leaf) { $path = $candidate }
            }
        }
        if ($null -eq $path) { throw ('Gate suite script is missing: ' + $name) }
        $gateArgs = @()
        if ($argOverrides.ContainsKey($name)) { $gateArgs = @($argOverrides[$name]) }
        if ($name -ceq 'Test-DqixPreviewBackground.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        if ($name -ceq 'Test-DqixSymbolNativeAudit.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_ROM_PATH)) {
            $gateArgs = @('-RomPath', [string]$env:DQIX_ROM_PATH)
        }
        if ($name -ceq 'Test-DqixOptionalFonts.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        if ($name -ceq 'Test-DqixFontSealedExport.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        if ($name -ceq 'Test-DqixMapGeometryContract.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
            if(-not [string]::IsNullOrWhiteSpace([string]$env:DQIX_APP_EXE)){$gateArgs += @('-Exe',[string]$env:DQIX_APP_EXE)}
        }
        if ($name -ceq 'Test-DqixTextureCoverage.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        if ($name -ceq 'Test-DqixOverlayEvidence.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        if ($name -ceq 'Test-DqixPlayerPreviewWorkspaceInventory.ps1' -and
            -not [string]::IsNullOrWhiteSpace([string]$env:DQIX_PREPARED_WORKSPACE)) {
            $gateArgs = @('-Workspace', [string]$env:DQIX_PREPARED_WORKSPACE)
        }
        [void]$specs.Add([pscustomobject]@{
            File = $name
            Path = $path
            Args = $gateArgs
        })
    }
    if ($specs.Count -eq 0) { throw ('Gate suite registry has no Gate=true ROM-free suites: ' + $registryPath) }
    return [pscustomobject]@{
        RegistryPath = $registryPath
        Suites = @($specs.ToArray())
        ExpectedTotal = $specs.Count
    }
}
