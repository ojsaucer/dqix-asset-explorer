<#
.SYNOPSIS
Synthetic upstream format parser test (R06).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
if (!('DqixDecompReference' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Core\DqixDecompReference.cs') -ReferencedAssemblies @('System.Core','System.Web.Extensions')
}

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

# Actual symbol format
$symText = "func_ov014_02184700 kind:function(arm,size=0x364) addr:0x02184700`nother_sym kind:function(arm) addr:0x02185000"
$syms = [DqixDecompReference]::ParseSymbolsText($symText, "default")
Assert ($syms.Count -eq 2) 'symbol count'
Assert ($syms[0].Name -eq 'func_ov014_02184700') 'symbol name'
Assert ($syms[0].Address -eq '0x02184700') 'symbol address'

# Actual delink block format
$delText = "src/Menu/Overlay_14/BestiaryUpdate.cpp:`n    complete`n    .text start:0x02184700 end:0x02184a64"
$del = [DqixDecompReference]::ParseDelinksText($delText)
Assert ($del.Count -eq 1) 'delink count'
Assert ($del[0].Path -eq 'src/Menu/Overlay_14/BestiaryUpdate.cpp') 'delink path'
Assert ($del[0].Start -eq 0x02184700) 'delink start'
Assert ($del[0].End -eq 0x02184a64) 'delink end'

# Invented format still works
$syms2 = [DqixDecompReference]::ParseSymbolsText("Foo = 0x1234", "default")
Assert ($syms2.Count -eq 1) 'invented symbol count'

Write-Host "PASS: $checks checks"