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
    Json (Join-Path $run ('stage-'+$spec[0]+'.json')) @{SchemaVersion=1;Stage=$spec[0];RomSHA256=$rom;Fingerprint=$fingerprint;ActionMilliseconds=12.5;TotalMilliseconds=34.5;Files=$files}
}
Json (Join-Path $run 'stage-extraction.json') @{SchemaVersion=1;Stage='extraction';RomSHA256=$rom;Fingerprint=$fingerprint;ActionMilliseconds=56.5;TotalMilliseconds=78.5;Files=@([DqixPreparationFiles]::Capture((Join-Path $run 'UNPACKED'),$run,$none))}
$binding=New-DqixResourcePackageBinding $run $rom
Check ($binding.Packages.Count-eq 2) 'Checkpoint binding includes both source stages'
Confirm-DqixResourcePackages $run $rom $binding
Check $true 'Relative package receipts and sources verify'
# A stage receipt differs between two identical runs only in its timing fields. The checkpoint
# pin must hash the stage inputs and outputs, so the same stage gives the same pin.
$timed=$run+'-timed'
Copy-Item -LiteralPath $run -Destination $timed -Recurse
foreach($name in @('stage-fonts.json','stage-symbols.json','stage-extraction.json')){
    $path=Join-Path $timed $name
    $raw=[IO.File]::ReadAllText($path)
    $raw=[regex]::Replace($raw,'("ActionMilliseconds"\s*:\s*)[0-9.]+','${1}987654.321')
    $raw=[regex]::Replace($raw,'("TotalMilliseconds"\s*:\s*)[0-9.]+','${1}1234567.89')
    [IO.File]::WriteAllText($path,$raw)
}
$timedBinding=New-DqixResourcePackageBinding $timed $rom
Check ($timedBinding.Packages[0].ReceiptSHA256 -ceq $binding.Packages[0].ReceiptSHA256 -and $timedBinding.Packages[1].ReceiptSHA256 -ceq $binding.Packages[1].ReceiptSHA256) 'Timing-only receipt changes keep the same checkpoint receipt pins'
Check ($timedBinding.ExtractionReceiptSHA256 -ceq $binding.ExtractionReceiptSHA256) 'Timing-only extraction receipt changes keep the same checkpoint pin'
Confirm-DqixResourcePackages $timed $rom $timedBinding
Check $true 'A checkpoint bound to timing-different receipts verifies'
$legacy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json
$legacy.Packages[0].ReceiptSHA256=(Get-FileHash -LiteralPath (Join-Path $run 'stage-fonts.json') -Algorithm SHA256).Hash
$legacy.Packages[1].ReceiptSHA256=(Get-FileHash -LiteralPath (Join-Path $run 'stage-symbols.json') -Algorithm SHA256).Hash
$legacy.ExtractionReceiptSHA256=(Get-FileHash -LiteralPath (Join-Path $run 'stage-extraction.json') -Algorithm SHA256).Hash
Confirm-DqixResourcePackages $run $rom $legacy
Check $true 'A checkpoint with the whole-file receipt hash (older record) still verifies'
# Defect 4: a reused extraction receipt can carry the fingerprint from the code that wrote it
# while fonts and symbols were redone under the current data fingerprint. The extraction receipt
# is still bound by its verified stage key: both resource receipts name that extraction stage key.
$reuse=$run+'-reuse';Copy-Item -LiteralPath $run -Destination $reuse -Recurse
$extractionKey='1'*64;$fontKey='2'*64;$symbolKey='3'*64;$olderFingerprint='4'*64
$extractionReuse=Get-Content -LiteralPath (Join-Path $reuse 'stage-extraction.json') -Raw|ConvertFrom-Json
$extractionReuse|Add-Member -NotePropertyName StageKey -NotePropertyValue $extractionKey -Force
$extractionReuse|Add-Member -NotePropertyName UpstreamKeys -NotePropertyValue ([pscustomobject]@{}) -Force
$extractionReuse.Fingerprint=$olderFingerprint
Json (Join-Path $reuse 'stage-extraction.json') $extractionReuse
foreach($spec in @(@('fonts',$fontKey),@('symbols',$symbolKey))){
    $path=Join-Path $reuse ('stage-'+$spec[0]+'.json')
    $receipt=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    $receipt|Add-Member -NotePropertyName StageKey -NotePropertyValue $spec[1] -Force
    $receipt|Add-Member -NotePropertyName UpstreamKeys -NotePropertyValue ([pscustomobject]@{ extraction = $extractionKey }) -Force
    Json $path $receipt
}
$reuseBinding=New-DqixResourcePackageBinding $reuse $rom
Confirm-DqixResourcePackages $reuse $rom $reuseBinding
Check ($reuseBinding.Fingerprint -ceq $fingerprint) 'Reused extraction receipt with an older fingerprint passes by matching stage key'
$wrongKey=$run+'-wrong-key';Copy-Item -LiteralPath $reuse -Destination $wrongKey -Recurse
$wrong=Get-Content -LiteralPath (Join-Path $wrongKey 'stage-extraction.json') -Raw|ConvertFrom-Json;$wrong.StageKey='5'*64
Json (Join-Path $wrongKey 'stage-extraction.json') $wrong
Reject {New-DqixResourcePackageBinding $wrongKey $rom} 'A reused extraction receipt whose stage key changed is refused'
$wrongEqual=$run+'-wrong-key-equal';Copy-Item -LiteralPath $reuse -Destination $wrongEqual -Recurse
$wrong=Get-Content -LiteralPath (Join-Path $wrongEqual 'stage-extraction.json') -Raw|ConvertFrom-Json;$wrong.Fingerprint=$fingerprint;$wrong.StageKey='5'*64
Json (Join-Path $wrongEqual 'stage-extraction.json') $wrong
Reject {New-DqixResourcePackageBinding $wrongEqual $rom} 'A changed extraction stage key is refused even when fingerprints match'
$missingKey=$run+'-missing-key';Copy-Item -LiteralPath $reuse -Destination $missingKey -Recurse
$path=Join-Path $missingKey 'stage-symbols.json';$receipt=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
$receipt|Add-Member -NotePropertyName UpstreamKeys -NotePropertyValue ([pscustomobject]@{}) -Force;Json $path $receipt
Reject {New-DqixResourcePackageBinding $missingKey $rom} 'An older fingerprint without a matching stage key in both resource receipts is refused'
$truncated=$run+'-truncated';Copy-Item -LiteralPath $reuse -Destination $truncated -Recurse
[IO.File]::WriteAllText((Join-Path $truncated 'stage-extraction.json'),'{"Stage":"extraction","corrupt":')
Reject {New-DqixResourcePackageBinding $truncated $rom} 'A truncated extraction receipt is refused'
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
