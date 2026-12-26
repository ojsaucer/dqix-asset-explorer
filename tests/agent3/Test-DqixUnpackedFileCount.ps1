<# .SYNOPSIS
Tests tests/agent3/Verify-DqixUnpackedFileCount.ps1 on a matching synthetic workspace, an
incomplete workspace, an extra-file workspace and the real accepted workspace/inventory.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$RealWorkspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$RealInventory = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$verifier = Join-Path $RepoRoot 'tests\agent3\Verify-DqixUnpackedFileCount.ps1'
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$root = Join-Path $env:TEMP ('dqix-filecount-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$script:Checks = 0
function Assert-Proof([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:Checks++
    Write-Host ('PASS ' + $Name)
}
function Invoke-Verifier([string[]]$Arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & $powershell -NoProfile -STA -ExecutionPolicy Bypass -File $verifier @Arguments 2>&1
        return [pscustomobject]@{ Exit = [int]$LASTEXITCODE; Text = (@($out) -join "`n") }
    } finally { $ErrorActionPreference = $previous }
}
try {
    [void][IO.Directory]::CreateDirectory($root)
    # Synthetic workspace with 3 files and its own inventory evidence (different count from 7,521).
    $wsA = Join-Path $root 'wsA'
    $unpackedA = Join-Path $wsA 'UNPACKED'
    [void][IO.Directory]::CreateDirectory((Join-Path $unpackedA 'data'))
    [IO.File]::WriteAllText((Join-Path $unpackedA 'data\a.bin'), 'a')
    [IO.File]::WriteAllText((Join-Path $unpackedA 'data\b.bin'), 'b')
    [IO.File]::WriteAllText((Join-Path $unpackedA 'data\c.bin'), 'c')
    $invA = Join-Path $root 'inventoryA.json'
    $invObj = [ordered]@{
        Kind = 'dqix-universal-resource-inventory'; Entries = @(
            [ordered]@{ ResourceId = 'r1'; ExtractionAvailability = 'workspace'; WorkspacePath = 'UNPACKED/data/a.bin' },
            [ordered]@{ ResourceId = 'r2'; ExtractionAvailability = 'workspace'; WorkspacePath = 'UNPACKED/data/b.bin' },
            [ordered]@{ ResourceId = 'r3'; ExtractionAvailability = 'workspace'; WorkspacePath = 'UNPACKED/data/c.bin' },
            [ordered]@{ ResourceId = 'r4'; ExtractionAvailability = 'on-demand'; WorkspacePath = '' }
        )
    }
    [IO.File]::WriteAllText($invA, ($invObj | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
    $r = Invoke-Verifier @('-Workspace', $wsA, '-InventoryPath', $invA)
    Assert-Proof 'valid synthetic workspace with 3 files passes against its own 3-file inventory' ($r.Exit -eq 0 -and $r.Text -match 'PASS unpacked file count=3' -and $r.Text -match [regex]::Escape($invA))

    # Incomplete workspace: remove one file; must fail and name the inventory evidence source.
    Remove-Item -LiteralPath (Join-Path $unpackedA 'data\c.bin') -Force
    $r = Invoke-Verifier @('-Workspace', $wsA, '-InventoryPath', $invA)
    Assert-Proof 'incomplete workspace fails with expected/actual and evidence source' ($r.Exit -ne 0 -and $r.Text -match 'expected=3 actual=2 missing=1' -and $r.Text -match 'evidence=inventory' -and $r.Text -match [regex]::Escape($invA) -and $r.Text -match 'first_missing=data/c.bin')

    # Extra file: same expected count mismatch fails with extra path.
    [IO.File]::WriteAllText((Join-Path $unpackedA 'data\c.bin'), 'c')
    [IO.File]::WriteAllText((Join-Path $unpackedA 'data\d.bin'), 'd')
    $r = Invoke-Verifier @('-Workspace', $wsA, '-InventoryPath', $invA)
    Assert-Proof 'extra file fails with actual=4 missing=0 extra=1' ($r.Exit -ne 0 -and $r.Text -match 'expected=3 actual=4' -and $r.Text -match 'first_extra=data/d.bin')

    # Different valid workspace with a 2-file manifest evidence source passes.
    $wsB = Join-Path $root 'wsB'
    $unpackedB = Join-Path $wsB 'UNPACKED'
    [void][IO.Directory]::CreateDirectory($unpackedB)
    [IO.File]::WriteAllText((Join-Path $unpackedB 'x.bin'), 'x')
    [IO.File]::WriteAllText((Join-Path $unpackedB 'y.bin'), 'y')
    $manB = Join-Path $root 'manifestB.csv'
    Set-Content -LiteralPath $manB -Encoding ASCII -Value @('resource_id,status,workspace_path', 'm1,pass,UNPACKED/x.bin', 'm2,pass,UNPACKED/y.bin', 'm3,refused,UNPACKED/z.bin')
    $r = Invoke-Verifier @('-Workspace', $wsB, '-ManifestPath', $manB)
    Assert-Proof 'valid workspace with 2 files passes against a 2-pass-row manifest' ($r.Exit -eq 0 -and $r.Text -match 'PASS unpacked file count=2' -and $r.Text -match 'evidence=manifest')

    # Preparation record evidence path.
    $prep = Join-Path $root 'prep.json'
    [IO.File]::WriteAllText($prep, ('{"Files":["UNPACKED/x.bin","UNPACKED/y.bin"]}'), (New-Object System.Text.UTF8Encoding($false)))
    $r = Invoke-Verifier @('-Workspace', $wsB, '-PreparationRecordPath', $prep)
    Assert-Proof 'valid workspace passes against a preparation record file list' ($r.Exit -eq 0 -and $r.Text -match 'PASS unpacked file count=2' -and $r.Text -match 'evidence=preparation record')

    if ((Test-Path -LiteralPath $RealWorkspace -PathType Container) -and (Test-Path -LiteralPath $RealInventory -PathType Leaf)) {
        $r = Invoke-Verifier @('-Workspace', $RealWorkspace, '-InventoryPath', $RealInventory)
        Assert-Proof 'real accepted workspace passes against the real inventory workspace rows' ($r.Exit -eq 0 -and $r.Text -match 'PASS unpacked file count=7521' -and $r.Text -match 'ExtractionAvailability=workspace')
    } else {
        Write-Host 'SKIP real accepted workspace/inventory not present on this machine'
    }
    Write-Host ('PASS unpacked file count proof checks=' + $script:Checks)
}
finally {
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
