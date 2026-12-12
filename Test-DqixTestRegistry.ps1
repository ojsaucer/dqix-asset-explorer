[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
# Never block on an interactive confirmation when this suite runs from a console.
$ConfirmPreference='None'
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw "FAIL: $Message"};$script:checks++}
# The registry is the authoritative classification of every Test-Dqix*.ps1. This
# suite makes drift fail closed: an unregistered test, a gate suite missing from
# the registry, a gate entry that is not ROM-free, or a gate claim without PASS
# evidence all break the gate instead of quietly widening the "safe" set.
$registryPath=Join-Path $PSScriptRoot 'tests\registry.json'
Assert (Test-Path -LiteralPath $registryPath -PathType Leaf) 'Test registry is missing at tests\registry.json.'
$registry=Get-Content -LiteralPath $registryPath -Raw -Encoding UTF8 | ConvertFrom-Json
Assert ($registry.SchemaVersion -eq 1 -and $registry.Kind -ceq 'dqix-test-registry') 'Test registry header is not schema 1 dqix-test-registry.'
$allowedClassification=@('rom-free','fixture-only','real-checkpoint','fresh-rom','ui-manual','dependency-blocked','retired','unverified')
$allowedArea=@('archive','audio','coverage','export','fonts','general','graphics','maps','model','player','release','research','shell','symbols','text','validation','video','workspace')
$entries=@($registry.Tests)
Assert ($entries.Count -ge 150) "Registry covers only $($entries.Count) scripts."
$names=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($entry in $entries){
    Assert ($names.Add([string]$entry.Name)) "Duplicate registry entry: $($entry.Name)"
    # A suite may live under tests\v1-01\ as well as at the root; the name carries its folder so the
    # path in the registry is the path that is checked.
    Assert ((($entry.Name -replace '\\','/') -match '^(tests/[A-Za-z0-9_.-]+/)?Test-Dqix[A-Za-z0-9]+\.ps1$')) "Registry entry is not a test script name: $($entry.Name)"
    Assert (Test-Path -LiteralPath (Join-Path $PSScriptRoot $entry.Name) -PathType Leaf) "Registered test does not exist: $($entry.Name)"
    Assert ($allowedClassification -ccontains $entry.Classification) "Unknown classification for $($entry.Name): $($entry.Classification)"
    Assert ($allowedArea -ccontains $entry.Area) "Unknown area for $($entry.Name): $($entry.Area)"
    # A blocker is a reason the suite cannot be trusted unattended; a rom-free
    # entry must not carry one. Free-form notes are allowed anywhere.
    if($entry.PSObject.Properties['Blocker'] -and ![string]::IsNullOrWhiteSpace($entry.Blocker)){
        Assert ($entry.Classification -cne 'rom-free') "ROM-free entry $($entry.Name) carries a blocker; classify it honestly."
        Assert ($entry.Gate -eq $false) "Gate entry $($entry.Name) carries a blocker."
    }
    if($entry.Gate){
        Assert ($entry.Classification -ceq 'rom-free') "Gate entry $($entry.Name) is classified $($entry.Classification), not rom-free."
        Assert ($null -ne $entry.PSObject.Properties['Evidence'] -and $null -ne $entry.Evidence) "Gate entry $($entry.Name) has no evidence record."
        # Evidence is an object with a Result. A string here is a malformed row, and it must fail with a
        # clear message instead of a strict-mode property error that hides which row is wrong.
        $evidenceResult = if ($null -ne $entry.PSObject.Properties['Evidence'] -and $entry.Evidence -isnot [string] -and $null -ne $entry.Evidence.PSObject.Properties['Result']) { $entry.Evidence.Result } else { $null }
        Assert ($evidenceResult -ceq 'PASS') "Gate entry $($entry.Name) claims no PASS result; its Evidence must be an object with Result = PASS."
        Assert (![string]::IsNullOrWhiteSpace($entry.Evidence.Command) -and ![string]::IsNullOrWhiteSpace($entry.Evidence.Date)) "Gate entry $($entry.Name) has incomplete evidence."
        # Re-derive ROM-freedom from the script itself so a registry claim cannot
        # override what the file actually requires.
        $text=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $entry.Name))
        $paramIndex=$text.IndexOf('param(')
        $block=if($paramIndex -ge 0){$text.Substring($paramIndex,[Math]::Min(1500,$text.Length-$paramIndex))}else{''}
        # A gate suite must run without a ROM or checkpoint. An optional input is
        # allowed only when the registry says so explicitly, so the exception is a
        # reviewed declaration rather than an accident of a param block.
        Assert (!($block -match '(?is)\[\s*Parameter\s*\([^)]*Mandatory[^)]*\)[^\]]*\]\s*(?:\[[^\]]*\]\s*)*\$(?:RomPath|CheckpointPath)')) "Gate entry $($entry.Name) requires a ROM or checkpoint parameter, so it is not ROM-free."
        if($block -match '(?i)\$RomPath|\$CheckpointPath'){
            Assert ($entry.PSObject.Properties['OptionalInputs'] -and $entry.OptionalInputs -eq $true) "Gate entry $($entry.Name) names a ROM or checkpoint parameter but does not declare OptionalInputs."
        }
    }
}
foreach($file in @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'Test-Dqix*.ps1' -File)){
    Assert ($names.Contains($file.Name)) "Test script is not registered in tests\registry.json: $($file.Name)"
}
# Suites that live in a tests\ subfolder (v1-01 preparation, audio, and later passes) must all be
# registered too, so a suite cannot go invisible by moving out of the root.
foreach($folder in @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'tests') -Directory -ErrorAction SilentlyContinue)){
    foreach($file in @(Get-ChildItem -LiteralPath $folder.FullName -Filter 'Test-Dqix*.ps1' -File -ErrorAction SilentlyContinue)){
        $relative = 'tests/' + $folder.Name + '/' + $file.Name
        Assert ($names.Contains($relative)) "Test script is not registered in tests\registry.json: $relative"
    }
}
# A driver is not a suite: it reads a ROM and cannot run in the ROM-free gate. It is still listed once,
# with its path, so the tools that read the ROM in place have a name and a classification.
$drivers=@($registry.Drivers)
if($null -ne $registry.PSObject.Properties['Drivers']){
    $driverNames=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach($driver in $drivers){
        Assert ($driverNames.Add([string]$driver.Name)) "Duplicate registry driver: $($driver.Name)"
        Assert (-not $names.Contains([string]$driver.Name)) "$($driver.Name) is listed as both a suite and a driver."
        Assert ((($driver.Name -replace '\\','/') -match '^tests(/[A-Za-z0-9_.-]+)+/[A-Za-z0-9_.-]+\.ps1$')) "Registry driver is not a script under tests: $($driver.Name)"
        Assert (Test-Path -LiteralPath (Join-Path $PSScriptRoot $driver.Name) -PathType Leaf) "Registered driver does not exist: $($driver.Name)"
        Assert ($allowedClassification -ccontains $driver.Classification) "Unknown classification for $($driver.Name): $($driver.Classification)"
        Assert ($allowedArea -ccontains $driver.Area) "Unknown area for $($driver.Name): $($driver.Area)"
        Assert ($driver.Classification -cne 'rom-free') "Driver $($driver.Name) is classified rom-free; it reads a ROM."
        Assert ($null -eq $driver.PSObject.Properties['Gate'] -or $driver.Gate -eq $false) "Driver $($driver.Name) claims gate coverage."
    }
}
# The gate and the registry must describe the same suite set.
$gateText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Test-DqixPublicReadiness.ps1'))
$gateSuites=@([regex]::Matches($gateText,"File='(?<name>(?:tests/[A-Za-z0-9_.-]+/)?Test-Dqix[^']+\.ps1)'")|ForEach-Object{$_.Groups['name'].Value})
Assert ($gateSuites.Count -ge 20) "Gate suite list could not be parsed ($($gateSuites.Count) entries)."
$gateSet=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($suite in $gateSuites){ Assert ($gateSet.Add($suite)) "Gate runs $suite twice." }
$registryGate=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($entry in $entries){ if($entry.Gate){ Assert ($registryGate.Add([string]$entry.Name)) "Registry marks $($entry.Name) as a gate entry twice." } }
foreach($suite in $gateSet){ Assert ($registryGate.Contains($suite)) "Gate runs an unregistered suite: $suite" }
foreach($suite in $registryGate){ Assert ($gateSet.Contains($suite)) "Registry claims gate coverage the gate does not run: $suite" }
# The data-bound gate is the second half of the split: its suites need ROM-derived input, so they
# must not run in the ROM-free gate and they must name the input they need.
$dataBoundText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Test-DqixDataBoundReadiness.ps1'))
$dataBoundSuites=@([regex]::Matches($dataBoundText,"File\s*=\s*'(?<name>Test-Dqix[^']+\.ps1)'")|ForEach-Object{$_.Groups['name'].Value})
Assert ($dataBoundSuites.Count -eq 12) "Data-bound gate lists $($dataBoundSuites.Count) suites, expected 12."
$dataBoundSet=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($suite in $dataBoundSuites){ Assert ($dataBoundSet.Add($suite)) "Data-bound gate runs $suite twice." }
foreach($suite in $dataBoundSet){ Assert (!$gateSet.Contains($suite)) "Data-bound suite $suite also runs in the ROM-free gate." }
$registryDataBound=@($entries|Where-Object{$_.PSObject.Properties['DataBound'] -and $_.DataBound})
Assert ($registryDataBound.Count -eq $dataBoundSuites.Count) "Registry marks $($registryDataBound.Count) data-bound suites, gate runs $($dataBoundSuites.Count)."
foreach($entry in $registryDataBound){
    Assert ($dataBoundSet.Contains([string]$entry.Name)) "Registry marks $($entry.Name) data-bound, but the data-bound gate does not run it."
    Assert (!$entry.Gate) "Data-bound entry $($entry.Name) is also a ROM-free gate entry."
    Assert ($null -ne $entry.PSObject.Properties['RequiredInput']) "Data-bound entry $($entry.Name) has no required-input record."
}
foreach($suite in $dataBoundSet){ Assert (@($registryDataBound|Where-Object{$_.Name -ceq $suite}).Count -eq 1) "Data-bound gate runs a suite the registry does not mark data-bound: $suite" }
Write-Output ("PASS: $checks test registry checks ({0} scripts, {1} drivers, {2} ROM-free gate suites, {3} data-bound gate suites, {4} unverified)." -f $entries.Count,$drivers.Count,$gateSet.Count,$dataBoundSet.Count,@($entries|Where-Object{$_.Classification -ceq 'unverified'}).Count)
