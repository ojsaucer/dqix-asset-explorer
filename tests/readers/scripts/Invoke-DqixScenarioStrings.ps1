param(
    [Parameter(Mandatory)][string]$Census,
    [Parameter(Mandatory)][string]$RomPath,
    [Parameter(Mandatory)][string]$TextBankCsv,
    [Parameter(Mandatory)][string]$Out
)
# Read-only run of DqixScenarioStrings over the `scenario-script` rows (the `text` rows that no text
# framing fits). Writes scenario-strings.csv, scenario-strings-sample.txt, opcode-first-bytes.csv and
# scenario-strings-summary.txt to -Out and prints the summary.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Add-Type -Path (Join-Path $here 'DqixScenarioStrings.cs') -ReferencedAssemblies System.dll, System.Core.dll
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$rc = [DqixScenarioStrings]::Main(@($RomPath, $Census, $TextBankCsv, $Out, '4'))
if ($rc -ne 0) { throw "DqixScenarioStrings returned $rc" }
