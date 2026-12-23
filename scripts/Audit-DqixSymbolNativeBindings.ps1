<# .SYNOPSIS
Read-only original-ROM replay of bounded static symbol palette-chain anchors.
Does not activate/admit contexts, modify packages, require private proof inputs or
claim live runtime verification. Output is local metadata, never ROM/code dumps.
#>
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$RomPath,[Parameter(Mandatory=$true)][string]$OutputRoot,[string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$rom=Get-DqixLocalPath $RomPath
$output=Assert-DqixFreshOutput $OutputRoot @($PSScriptRoot,(Split-Path $rom -Parent))
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths @("$PSScriptRoot\..\src\DqixDesktop\Symbols\DqixRomSymbolExtractor.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixSymbolNativeAudit.cs")
$report=[DqixSymbolNativeAudit]::Audit($rom)
$matches=@()
if($CheckpointPath){
    . "$PSScriptRoot\DqixResourcePackages.ps1"
    $checkpoint=Get-DqixLocalPath $CheckpointPath;$checkpointHash=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash
    $c=Get-Content -LiteralPath $checkpoint -Raw -Encoding UTF8|ConvertFrom-Json
    $null=Assert-DqixFreshOutput $output @($c.DataWorkspace)
    if($c.RomSHA256-cne $report.RomSHA256){throw 'Audited ROM differs from selected checkpoint.'}
    Confirm-DqixResourcePackages $c.DataWorkspace $c.RomSHA256 $c.ResourcePackages
    $symbol=@($c.ResourcePackages.Packages|Where-Object Kind -CEQ 'symbols')[0]
    $library=[DqixSymbolLibrary]::new($c.DataWorkspace,$symbol.Directory,$symbol.ManifestSHA256,$null)
    foreach($context in $report.Contexts){
        if(!$library.ById.ContainsKey($context.EntryId)){throw 'Audited static identity is absent from the generated package.'}
        $entry=$library.ById[$context.EntryId]
        $same=@($entry.Contexts|Where-Object {$_.Status-ceq 'candidate-palette-unverified' -and $_.Bank-eq $context.Bank -and $_.PaletteFingerprint-ieq $context.PaletteSHA256})
        if($same.Count-ne 1){throw 'Generated candidate palette differs from the original-ROM audit.'}
        $matches+=[pscustomobject]@{EntryId=$context.EntryId;ContextId=$same[0].Id;Bank=$context.Bank;PaletteSHA256=$context.PaletteSHA256;StatusUnchanged=$same[0].Status}
    }
    if((Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash-cne $checkpointHash){throw 'Checkpoint changed during native audit.'}
    $report|Add-Member -NotePropertyName CandidatePackageComparison -NotePropertyValue ([pscustomobject]@{CheckpointSHA256=$checkpointHash;SymbolManifestSHA256=$symbol.ManifestSHA256;MatchedContexts=$matches.Count;Matches=$matches})
}
[void][IO.Directory]::CreateDirectory($output)
$report|ConvertTo-Json -Depth 12|Set-Content -LiteralPath (Join-Path $output 'native-palette-audit.json') -Encoding UTF8
[pscustomobject]@{Status=$report.Status;Contexts=$report.Contexts.Length;NativeChecks=$report.NativeChecks.Length;MatchedCandidateContexts=$matches.Count;ReleaseGateStatus=$report.ReleaseGateStatus;GameColorAdmissionAuthorized=$false;Report=(Join-Path $output 'native-palette-audit.json')}
