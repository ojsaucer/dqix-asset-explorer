[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixResourcePackages.ps1"
$run=Join-Path $env:LOCALAPPDATA ('Temp\opencode\rp-'+[guid]::NewGuid().ToString('N').Substring(0,8))
[void][IO.Directory]::CreateDirectory((Join-Path $run 'UNPACKED'))
$rom='a'*64;$fingerprint='b'*64;$extractionKey='1'*64;$fontKey='2'*64;$symbolKey='3'*64;$none=[Threading.CancellationToken]::None;$script:checks=0
function Check([bool]$ok,[string]$why){if(!$ok){throw "FAIL: $why"};$script:checks++;Write-Host "PASS: $why"}
function Reject([scriptblock]$action,[string]$why){$rejected=$false;try{& $action}catch{$rejected=$true};Check $rejected $why}
function Json([string]$path,$value){$value|ConvertTo-Json -Depth 12|Set-Content -LiteralPath $path -Encoding UTF8}
foreach($spec in @(@('fonts','FONT_MASK_LIBRARY'),@('symbols','SYMBOL_LIBRARY_ROM'))){
    $target=Join-Path $run $spec[1];[void][IO.Directory]::CreateDirectory($target)
    $native=Join-Path $run ('UNPACKED\'+$spec[0]+'.bin');[IO.File]::WriteAllText($native,'native-'+$spec[0])
    Json (Join-Path $target 'manifest.json') @{Sources=@(@{Path='UNPACKED\'+$spec[0]+'.bin';SHA256=(Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash})}
    [IO.File]::WriteAllText((Join-Path $target 'image.fixture'),'synthetic; not game pixels')
    $files=@([DqixPreparationFiles]::Capture($target,$run,$none))
    $ownKey=if($spec[0]-ceq 'fonts'){$fontKey}else{$symbolKey}
    Json (Join-Path $run ('stage-'+$spec[0]+'.json')) @{SchemaVersion=1;Stage=$spec[0];RomSHA256=$rom;PreparationVersion='1.0.0+fixture';Fingerprint=$fingerprint;ApplicationFingerprint=('d'*64);StageKey=$ownKey;UpstreamKeys=@{extraction=$extractionKey};ActionMilliseconds=12.5;TotalMilliseconds=34.5;Files=$files}
}
Json (Join-Path $run 'stage-extraction.json') @{SchemaVersion=1;Stage='extraction';RomSHA256=$rom;PreparationVersion='1.0.0+fixture';Fingerprint=$fingerprint;ApplicationFingerprint=('d'*64);StageKey=$extractionKey;UpstreamKeys=@{};ActionMilliseconds=56.5;TotalMilliseconds=78.5;Files=@([DqixPreparationFiles]::Capture((Join-Path $run 'UNPACKED'),$run,$none))}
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
# A creation-version change alone must not change the checkpoint binding or its receipt pins.
$versioned=$run+'-versioned'
Copy-Item -LiteralPath $run -Destination $versioned -Recurse
foreach($name in @('stage-fonts.json','stage-symbols.json','stage-extraction.json')){
    $path=Join-Path $versioned $name
    $raw=[IO.File]::ReadAllText($path)
    $raw=[regex]::Replace($raw,'("PreparationVersion"\s*:\s*)"[^"]*"','${1}"9.9.9+another-version"')
    [IO.File]::WriteAllText($path,$raw)
}
$versionedBinding=New-DqixResourcePackageBinding $versioned $rom
Check ($versionedBinding.Packages[0].ReceiptSHA256 -ceq $binding.Packages[0].ReceiptSHA256 -and $versionedBinding.Packages[1].ReceiptSHA256 -ceq $binding.Packages[1].ReceiptSHA256) 'Version-only receipt changes keep the same checkpoint receipt pins'
Check ($versionedBinding.ExtractionReceiptSHA256 -ceq $binding.ExtractionReceiptSHA256) 'Version-only extraction receipt change keeps the same checkpoint pin'
Check (($versionedBinding|ConvertTo-Json -Depth 12 -Compress) -ceq ($binding|ConvertTo-Json -Depth 12 -Compress)) 'Version-only receipt changes keep identical checkpoint binding bytes'
Confirm-DqixResourcePackages $versioned $rom $versionedBinding
Check $true 'A checkpoint bound to a version-different receipt verifies'
# Global build labels on reused receipts may differ from fresh receipts; outputs still bind.
$global=$run+'-global'
Copy-Item -LiteralPath $run -Destination $global -Recurse
$labels=@{
    'stage-fonts.json'=@(('6'*64),('a'*64))
    'stage-symbols.json'=@(('7'*64),('b'*64))
    'stage-extraction.json'=@(('8'*64),('c'*64))
}
foreach($name in $labels.Keys){
    $path=Join-Path $global $name
    $raw=[IO.File]::ReadAllText($path)
    $raw=[regex]::Replace($raw,'("Fingerprint"\s*:\s*)"[^"]*"',('${1}"'+$labels[$name][0]+'"'))
    $raw=[regex]::Replace($raw,'("ApplicationFingerprint"\s*:\s*)"[^"]*"',('${1}"'+$labels[$name][1]+'"'))
    [IO.File]::WriteAllText($path,$raw)
}
$globalBinding=New-DqixResourcePackageBinding $global $rom
Check ($globalBinding.Packages[0].ReceiptSHA256 -ceq $binding.Packages[0].ReceiptSHA256 -and $globalBinding.Packages[1].ReceiptSHA256 -ceq $binding.Packages[1].ReceiptSHA256) 'Global-fingerprint-only receipt changes keep the same checkpoint receipt pins'
Check ($globalBinding.ExtractionReceiptSHA256 -ceq $binding.ExtractionReceiptSHA256) 'Global-fingerprint-only extraction receipt change keeps the same checkpoint pin'
Check (($globalBinding|ConvertTo-Json -Depth 12 -Compress) -ceq ($binding|ConvertTo-Json -Depth 12 -Compress)) 'Global-fingerprint-only receipt changes keep identical checkpoint binding bytes'
Check ($globalBinding.Fingerprint -cne $fingerprint) 'The checkpoint binding fingerprint is derived from outputs, not the receipt global label'
Confirm-DqixResourcePackages $global $rom $globalBinding
Check $true 'Reused receipts with old global fingerprints pass when outputs are unchanged'
# Pins written by the previous release masked only timings; they must stay readable.
$oldPin={param([string]$path)
    $raw=[IO.File]::ReadAllText($path)
    $raw=[regex]::Replace($raw,'"ActionMilliseconds"\s*:\s*[^,\r\n}]*','"ActionMilliseconds":0')
    $raw=[regex]::Replace($raw,'"TotalMilliseconds"\s*:\s*[^,\r\n}]*','"TotalMilliseconds":0')
    $raw=[regex]::Replace($raw,'"InventoryGenerationMilliseconds"\s*:\s*[^,\r\n}]*','"InventoryGenerationMilliseconds":0')
    $sha=[Security.Cryptography.SHA256]::Create()
    try { ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($raw)))).Replace('-','') } finally { $sha.Dispose() }
}
$legacyTiming=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json
$legacyTiming.Packages[0].ReceiptSHA256=& $oldPin (Join-Path $run 'stage-fonts.json')
$legacyTiming.Packages[1].ReceiptSHA256=& $oldPin (Join-Path $run 'stage-symbols.json')
$legacyTiming.ExtractionReceiptSHA256=& $oldPin (Join-Path $run 'stage-extraction.json')
Confirm-DqixResourcePackages $run $rom $legacyTiming
Check $true 'A checkpoint with timing-only receipt pins from the previous release still verifies'
Check ($legacyTiming.Packages[0].ReceiptSHA256 -cne $binding.Packages[0].ReceiptSHA256) 'The previous timing-only pin differs from the version-masked pin'
# Changing one stage output must change the receipt pin and the binding bytes.
$changed=$run+'-output'
Copy-Item -LiteralPath $run -Destination $changed -Recurse
$changedFixture=Join-Path $changed 'FONT_MASK_LIBRARY\image.fixture'
[IO.File]::AppendAllText($changedFixture,'changed')
$changedReceiptPath=Join-Path $changed 'stage-fonts.json'
$changedReceipt=Get-Content -LiteralPath $changedReceiptPath -Raw | ConvertFrom-Json
$changedEntry=@($changedReceipt.Files | Where-Object { $_.Path -eq 'FONT_MASK_LIBRARY\image.fixture' })[0]
if($null -eq $changedEntry){throw 'FAIL: fixture receipt has no image.fixture record'}
$changedEntry.SHA256=(Get-FileHash -LiteralPath $changedFixture -Algorithm SHA256).Hash.ToUpperInvariant()
$changedEntry.Bytes=(Get-Item -LiteralPath $changedFixture).Length
Json $changedReceiptPath $changedReceipt
$changedBinding=New-DqixResourcePackageBinding $changed $rom
Confirm-DqixResourcePackages $changed $rom $changedBinding
Check ($changedBinding.Packages[0].ReceiptSHA256 -cne $binding.Packages[0].ReceiptSHA256) 'One changed stage output changes the checkpoint receipt pin'
Check (($changedBinding|ConvertTo-Json -Depth 12 -Compress) -cne ($binding|ConvertTo-Json -Depth 12 -Compress)) 'One changed stage output changes the checkpoint binding bytes'
$stale=$run+'-stale-output';Copy-Item -LiteralPath $run -Destination $stale -Recurse
[IO.File]::AppendAllText((Join-Path $stale 'FONT_MASK_LIBRARY\image.fixture'),'changed without receipt')
Reject {New-DqixResourcePackageBinding $stale $rom} 'One changed stage output with a stale receipt is refused'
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
$extractionReusePath=Join-Path $reuse 'stage-extraction.json'
$extractionReuseRaw=[IO.File]::ReadAllText($extractionReusePath)
$extractionReuseRaw=[regex]::Replace($extractionReuseRaw,'("Fingerprint"\s*:\s*)"[^"]*"',('${1}"'+$olderFingerprint+'"'))
[IO.File]::WriteAllText($extractionReusePath,$extractionReuseRaw)
$reuseBinding=New-DqixResourcePackageBinding $reuse $rom
Confirm-DqixResourcePackages $reuse $rom $reuseBinding
Check ($reuseBinding.Fingerprint -ceq $binding.Fingerprint -and $reuseBinding.Fingerprint -cne $fingerprint) 'Reused extraction receipt with an older fingerprint passes by matching stage key'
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
$missingStage=$run+'-missing-stage';Copy-Item -LiteralPath $run -Destination $missingStage -Recurse
Remove-Item -LiteralPath (Join-Path $missingStage 'stage-symbols.json') -Force
Reject {New-DqixResourcePackageBinding $missingStage $rom} 'A missing stage receipt is refused'
Reject {Confirm-DqixResourcePackages $run ('c'*64) $binding} 'Different ROM identity refused'
$copy=$binding|ConvertTo-Json -Depth 12|ConvertFrom-Json;$copy.Fingerprint='f'*64
Reject {Confirm-DqixResourcePackages $run $rom $copy} 'Changed binding fingerprint refused'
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
