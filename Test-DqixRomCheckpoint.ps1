[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$run=Join-Path $env:TEMP ('opencode\dqix-checkpoint-tests-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
Add-Type -AssemblyName System.Drawing
$png=Join-Path $run 'native.png';$bitmap=[Drawing.Bitmap]::new(2,2)
try{$bitmap.SetPixel(0,0,[Drawing.Color]::Red);$bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)}finally{$bitmap.Dispose()}
$candidate=Join-Path $run 'candidates.csv'
[pscustomobject]@{ImagePath=$png;Source='synthetic-native';SourcePath=$png;SourceSHA256=(Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash;SourceTexture='synthetic';Palette='embedded';Evidence='synthetic fixture';Kind='sprite-part';Category='UI';Language='English';OriginalId='fixture:1';Layout='row-major'} |
    Export-Csv -LiteralPath $candidate -NoTypeInformation
$library=Join-Path $run 'library'
& "$PSScriptRoot\Build-DqixTextureLibrary.ps1" -CandidatePath $candidate -OutputDirectory $library | Out-Null
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:checks++}
function Checkpoint {& "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory $library -SourceRoot $run -OutputDirectory (Join-Path $run ('checkpoint-'+[guid]::NewGuid().ToString('N'))) -RomSHA256 ('a'*64)}
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};Assert ($message -match $Pattern) "Expected '$Pattern', got '$message'."}
# Library builder emits review/summary, but checkpoint also requires the candidates receipt.
Copy-Item -LiteralPath $candidate -Destination (Join-Path $library 'candidates.csv')
$valid=Checkpoint
Assert ($valid.Status -ceq 'validated' -and $valid.CanonicalAssets -eq 1 -and $valid.Occurrences -eq 1) 'Singleton catalog did not validate.'
$occurrencePath=Join-Path $library 'occurrences.csv';$assetPath=Join-Path $library 'assets.csv'
$occurrenceBytes=[IO.File]::ReadAllBytes($occurrencePath);$assetBytes=[IO.File]::ReadAllBytes($assetPath)
$row=Import-Csv -LiteralPath $occurrencePath
$row.AssetId='missing';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'no canonical asset'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$row=Import-Csv -LiteralPath $occurrencePath;$row.CanonicalPath='missing.png';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'canonical path differs'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$row=Import-Csv -LiteralPath $occurrencePath;$row.ImagePath=Join-Path $run 'missing.png';$row|Export-Csv -LiteralPath $occurrencePath -NoTypeInformation
Reject {Checkpoint} 'Missing native input'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.OccurrenceCount=2;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'occurrence count differs'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;@($asset,$asset)|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'duplicate canonical'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.Path='..\native.png';$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'escapes manifests'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.PixelHash='0'*64;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'pixel identity'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
$asset=Import-Csv -LiteralPath $assetPath;$asset.SourceSHA256='0'*64;$asset|Export-Csv -LiteralPath $assetPath -NoTypeInformation
Reject {Checkpoint} 'source hash differs'
[IO.File]::WriteAllBytes($assetPath,$assetBytes)
[IO.File]::WriteAllText($occurrencePath,'"AssetId","CanonicalPath"'+"`r`n")
Reject {Checkpoint} 'must contain assets and occurrences'
[IO.File]::WriteAllBytes($occurrencePath,$occurrenceBytes)
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject {& "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory $library -SourceRoot $run -OutputDirectory (Join-Path $run 'cancelled') -CancellationToken $cancel.Token} 'cancel'}finally{$cancel.Dispose()}
$null=Checkpoint
Assert $true 'Valid data did not recover after negative fixtures.'
Write-Output "PASS: $checks checkpoint integrity checks. Synthetic fixtures retained: $run"
