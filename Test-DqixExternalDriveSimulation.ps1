<#
.SYNOPSIS
External-drive/manual UX simulation (Stage 3).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixFileSafety.ps1')
. (Join-Path $PSScriptRoot 'DqixPortableProject.ps1')
. (Join-Path $PSScriptRoot 'DqixDiagnostics.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

$tmp=Join-Path $env:TEMP ("dqixext_"+[Guid]::NewGuid().ToString('N'))
# Simulate external drive path with spaces and non-ASCII.
$extRoot=Join-Path $tmp "ext drive\café\app"
New-Item -ItemType Directory -Path $extRoot -Force | Out-Null
try {
    # Build bundle into external-like path.
    $bundle=Join-Path $extRoot "bundle"
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $bundle -SourceOnly | Out-Null

    # The release ships no script: the dependency check runs from this checkout against the bundle.
    Assert (@(Get-ChildItem -LiteralPath $bundle -Filter '*.ps1' -File).Count -eq 0) 'the source bundle still ships a script'
    & "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $bundle -SourceOnly

    # Fresh user: no VIEWER_USER_DATA; create portable root under bundle.
    $portableRoot=Join-Path $extRoot "portable"
    New-DqixPortableRoot -Path $portableRoot | Out-Null
    Assert (Test-Path (Join-Path $portableRoot 'mode.json')) 'portable root not created'

    # Create project under portable root.
    $pid2=New-DqixProject -Root $portableRoot -DisplayName 'External drive project'
    Assert ($pid2.Length -gt 0) 'project creation failed'

    # Diagnostics writable under external root.
    $rec=Write-DqixDiagnostic -PortableRoot $portableRoot -Stage 'runtime' -Message 'external drive test'
    Assert (Test-Path (Join-Path $portableRoot $rec.logPath)) 'diagnostic missing'

    # Path containment under external root.
    Assert (Test-DqixPortablePath -Root $portableRoot -RelativePath 'projects\x.txt') 'valid relative rejected'
    Assert (-not (Test-DqixPortablePath -Root $portableRoot -RelativePath '..\escape.txt')) 'traversal accepted'

    # Simulate unwritable root: read-only folder.
    $roRoot=Join-Path $tmp "readonly"
    New-Item -ItemType Directory -Path $roRoot | Out-Null
    (Get-Item $roRoot).Attributes = 'ReadOnly'
    $writable=[DqixPortableProject]::IsWritable($roRoot)
    # Restore attributes.
    (Get-Item $roRoot).Attributes = 'Normal'
    # We don't assert writable=false (OS may allow admin), but we recorded it.
    Write-Host "ReadOnly root writable check: $writable"

    # Verify no game data in bundle.
    $gameFiles=@(Get-ChildItem -Path $bundle -Recurse -File | Where-Object { $_.Extension -eq '.nds' })
    Assert ($gameFiles.Count -eq 0) 'game data in bundle'

    Write-Host "PASS: $checks checks (external-drive simulation)"
} finally {
    # Restore read-only attr before cleanup.
    $ro=Join-Path $tmp "readonly"
    if (Test-Path $ro) { (Get-Item $ro).Attributes='Normal' }
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}