<#
.SYNOPSIS
Writes the readable script text of the prepared workspace to SCRIPT_STRINGS.

.DESCRIPTION
Read-only over UNPACKED. Reads the scenario and event script sources (the .gp2 packages and loose
.bin files under scenario, event, evspt_lv5, pack, bin and pack_lv5) and writes:

  cells.csv         source_path, member, row, cell_index, text   (measured: a cell run ends at a pad)
  joined-lines.csv  source_path, member, row, start_cell, end_cell, text
                                                                  (not proved: a line runs across pads)
  refusals.csv      the sources this pass could not open
  summary.json      the counts and the basis of each output

Markup (<ADD>, <SHOP=15>, <:u>, <^e>, \n) is kept as written. No character is invented from a tag and
no opcode is named, because no lead byte has a layout on 90 percent of the rows.
#>
param(
    [Parameter(Mandatory = $true)][string]$UnpackedRoot,
    [Parameter(Mandatory = $true)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
# This script runs in its own process (the preparation starts it as a child), so no type from another
# stage is loaded here. Compiling a subset would break the shared types: an Add-Type assembly cannot see
# the types of an earlier Add-Type assembly.
Add-Type -Path @(
    (Join-Path $here 'DqixExportRules.cs'),
    (Join-Path $here 'DqixGpcVerifier.cs'),
    (Join-Path $here 'DqixLzDecompressor.cs'),
    (Join-Path $here 'DqixScriptStrings.cs')
) -ReferencedAssemblies @('System.dll', 'System.Core.dll') -ErrorAction Stop

$summary = [DqixScriptStrings]::Write($UnpackedRoot, $OutputPath)
Write-Host $summary
