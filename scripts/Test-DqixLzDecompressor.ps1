[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixLzDecompressor.cs"
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Decode([byte[]]$Bytes,[int]$Length){
    $actual=[DqixLzDecompressor]::Decompress($Bytes)
    Assert ($actual.Length -eq $Length -and @($actual | Where-Object {$_ -ne 65}).Count -eq 0) 'Decoded bytes differ from hand-computable fixture.'
}
function Reject([byte[]]$Bytes){$failed=$false;try{[void][DqixLzDecompressor]::Decompress($Bytes)}catch{$failed=$true};Assert $failed 'Malformed LZ input was accepted.'}
Decode ([byte[]]@(0x10,1,0,0,0,65)) 1
Decode ([byte[]]@(0x10,7,0,0,0x40,65,0x30,0)) 7
Decode ([byte[]]@(0x11,4,0,0,0x40,65,0x20,0)) 4
Decode ([byte[]]@(0x11,17,0,0,0x40,65,0xF0,0)) 17
Decode ([byte[]]@(0x11,18,0,0,0x40,65,0,0,0)) 18
Decode ([byte[]]@(0x11,0x12,1,0,0x40,65,0x10,0,0,0)) 274
Decode ([byte[]]@(0x11,0,0,0,4,0,0,0,0x40,65,0x20,0)) 4
foreach($fixture in @(
    [byte[]]@(0x11,4,0,0,0x40,65,0x20,0),
    [byte[]]@(0x11,18,0,0,0x40,65,0,0,0),
    [byte[]]@(0x11,0x12,1,0,0x40,65,0x10,0,0,0),
    [byte[]]@(0x11,0,0,0,4,0,0,0,0x40,65,0x20,0)
)){
    for($i=1;$i -lt $fixture.Length;$i++){Reject ([byte[]]$fixture[0..($i-1)])}
}
Reject ([byte[]]@(0x11,4,0,0,0x80,0x20,0))
Reject ([byte[]]@(0x11,3,0,0,0x40,65,0x20,0))
Reject ([byte[]]@(0x11,0,0,0,1,0,0,1))
Reject ([byte[]]@(0x10,4,0,0,0x80,0,0))
Reject ([byte[]]@(0x12,4,0,0,0,65))
Reject $null
Write-Output "PASS: $checks managed LZ10/LZ11 checks."
