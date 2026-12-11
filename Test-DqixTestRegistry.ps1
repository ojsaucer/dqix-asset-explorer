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
    Assert ($entry.Name -match '^(tests[/\\]v1-01[/\\])?Test-Dqix[A-Za-z0-9]+\.ps1$') "Registry entry is not a test script name: $($entry.Name)"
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
# The v1-01 preparation suites live in their own folder; none of them may stay invisible either.
$v101 = Join-Path $PSScriptRoot 'tests\v1-01'
if (Test-Path -LiteralPath $v101) {
    foreach($file in @(Get-ChildItem -LiteralPath $v101 -Filter 'Test-Dqix*.ps1' -File)){
        $relative = 'tests/v1-01/' + $file.Name
        Assert ($names.Contains($relative)) "Test script is not registered in tests\registry.json: $relative"
    }
}
# The gate and the registry must describe the same suite set.
$gateText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Test-DqixPublicReadiness.ps1'))
$gateSuites=@([regex]::Matches($gateText,"File='(?<name>Test-Dqix[^']+\.ps1)'")|ForEach-Object{$_.Groups['name'].Value})
Assert ($gateSuites.Count -ge 20) "Gate suite list could not be parsed ($($gateSuites.Count) entries)."
$gateSet=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($suite in $gateSuites){ Assert ($gateSet.Add($suite)) "Gate runs $suite twice." }
$registryGate=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach($entry in $entries){ if($entry.Gate){ Assert ($registryGate.Add([string]$entry.Name)) "Registry marks $($entry.Name) as a gate entry twice." } }
foreach($suite in $gateSet){ Assert ($registryGate.Contains($suite)) "Gate runs an unregistered suite: $suite" }
foreach($suite in $registryGate){ Assert ($gateSet.Contains($suite)) "Registry claims gate coverage the gate does not run: $suite" }
Write-Output ("PASS: $checks test registry checks ({0} scripts, {1} gate suites, {2} unverified)." -f $entries.Count,$gateSet.Count,@($entries|Where-Object{$_.Classification -ceq 'unverified'}).Count)
