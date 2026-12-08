[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResourcePackages.ps1"
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\rp-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory((Join-Path $run 'UNPACKED'))
$rom='a'*64;$fingerprint='b'*64;$none=[Threading.CancellationToken]::None;$script:checks=0
function Check([bool]$ok,[string]$why){if(!$ok){throw "FAIL: $why"};$script:checks++;Write-Host "PASS: $why"}
function Reject([scriptblock]$action,[string]$why){$rejected=$false;try{& $action}catch{$rejected=$true};Check $rejected $why}
function Json([string]$path,$value){$value|ConvertTo-Json -Depth 12|Set-Content -LiteralPath $path -Encoding UTF8}
foreach($spec in @(@('fonts','FONT_MASK_LIBRARY'),@('symbols','SYMBOL_LIBRARY_ROM'))){
    $target=Join-Path $run $spec[1];[void][IO.Directory]::CreateDirectory($target)
    $native=Join-Path $run ('UNPACKED\'+$spec[0]+'.bin');[IO.File]::WriteAllText($native,'native-'+$spec[0])
    Json (Join-Path $target 'manifest.json') @{Sources=@(@{Path='UNPACKED\'+$spec[0]+'.bin';SHA256=(Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash})}
    [IO.File]::WriteAllText((Join-Path $target 'image.fixture'),'synthetic; not game pixels')
    $files=@([DqixPreparationFiles]::Capture($target,$run,$none))
    Json (Join-Path $run ('stage-'+$spec[0]+'.json')) @{SchemaVersion=1;Stage=$spec[0];RomSHA256=$rom;Fingerprint=$fingerprint;Files=$files}
}
Json (Join-Path $run 'stage-extraction.json') @{SchemaVersion=1;Stage='extraction';RomSHA256=$rom;Fingerprint=$fingerprint;Files=@([DqixPreparationFiles]::Capture((Join-Path $run 'UNPACKED'),$run,$none))}
$binding=New-DqixResourcePackageBinding $run $rom
Check ($binding.Packages.Count-eq 2) 'Checkpoint binding includes both source stages'
Confirm-DqixResourcePackages $run $rom $binding
Check $true 'Relative package receipts and sources verify'
Reject {Confirm-DqixResourcePackages $run ('c'*64) $binding} 'Different ROM identity refused'
$copy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json;$copy.ExtractionReceiptSHA256='0'*64
Reject {Confirm-DqixResourcePackages $run $rom $copy} 'Original extraction receipt substitution refused'
$copy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json;$copy.Packages[0].Directory='..\FONT_MASK_LIBRARY'
Reject {Confirm-DqixResourcePackages $run $rom $copy} 'Package path substitution refused'
$copy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json;$copy.Packages[1]=$copy.Packages[0]
Reject {Confirm-DqixResourcePackages $run $rom $copy} 'Duplicate package kind refused'
$copy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json;$copy.Packages[0].ManifestSHA256='0'*64
Reject {Confirm-DqixResourcePackages $run $rom $copy} 'Different manifest pin refused'
$receipt=Join-Path $run 'stage-fonts.json';$saved=[IO.File]::ReadAllBytes($receipt)
[IO.File]::AppendAllText($receipt,' ')
Reject {Confirm-DqixResourcePackages $run $rom $binding} 'Receipt edits invalidate the checkpoint binding'
[IO.File]::WriteAllBytes($receipt,$saved)
$native=Join-Path $run 'UNPACKED\fonts.bin';$saved=[IO.File]::ReadAllBytes($native);[IO.File]::AppendAllText($native,'x')
Reject {Confirm-DqixResourcePackages $run $rom $binding} 'Changed native font source refused'
[IO.File]::WriteAllBytes($native,$saved)
$manifestPath=Join-Path $run 'FONT_MASK_LIBRARY\manifest.json';$stagePath=Join-Path $run 'stage-fonts.json'
$manifestBytes=[IO.File]::ReadAllBytes($manifestPath);$stageBytes=[IO.File]::ReadAllBytes($stagePath)
[IO.File]::AppendAllText($native,'changed after extraction')
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json;$manifest.Sources[0].SHA256=(Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash;Json $manifestPath $manifest
$stage=Get-Content -LiteralPath $stagePath -Raw|ConvertFrom-Json;$stage.Files=@([DqixPreparationFiles]::Capture((Join-Path $run 'FONT_MASK_LIBRARY'),$run,$none));Json $stagePath $stage
Reject {New-DqixResourcePackageBinding $run $rom} 'Self-consistent regenerated package cannot replace original extraction identity'
[IO.File]::WriteAllBytes($native,$saved);[IO.File]::WriteAllBytes($manifestPath,$manifestBytes);[IO.File]::WriteAllBytes($stagePath,$stageBytes)
$extra=Join-Path $run 'FONT_MASK_LIBRARY\extra.txt';[IO.File]::WriteAllText($extra,'unexpected')
Reject {Confirm-DqixResourcePackages $run $rom $binding} 'Unreceipted package file refused'
Remove-Item -LiteralPath $extra
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject {Confirm-DqixResourcePackages $run $rom $binding $cancel.Token} 'Verification observes cancellation'}finally{$cancel.Dispose()}
$moved=$run+'-moved';[IO.Directory]::Move($run,$moved)
Confirm-DqixResourcePackages $moved $rom $binding
Check $true 'Resource binding survives relocation without rewriting hashes'
Write-Host "PASS: $script:checks resource binding checks. Evidence: $moved"
