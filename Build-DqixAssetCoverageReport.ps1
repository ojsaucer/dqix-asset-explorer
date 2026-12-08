[CmdletBinding()]
param(
  [Alias('InputPath','Input','InputObject','Capabilities','CapabilitiesPath','InputJson','Path')][object]$InputFile,
  [Alias('OutputPath','Output','Destination','OutPath','DestinationPath')][object]$OutputFile,
  [Alias('Id')][string]$ReportId
)
$ErrorActionPreference='Stop'
function StatusName($v){
  if ($null -eq $v) { return 'Unknown' }
  if ($v -is [int] -or $v -is [long] -or $v -is [double] -or $v -is [decimal]) {
    $n=@('Unknown','Viewable','MetadataOnly','Unsupported','Corrupted','AssemblyRequired')
    $i=[int]$v
    if ($i -ge 0 -and $i -lt $n.Count) { return $n[$i] }
  }
  $s=[string]$v
  if ($s -match '^(?i)viewable$') { return 'Viewable' }
  if ($s -match '^(?i)metadata[-_ ]?only$') { return 'MetadataOnly' }
  if ($s -match '^(?i)unsupported$') { return 'Unsupported' }
  if ($s -match '^(?i)corrupt(ed)?$') { return 'Corrupted' }
  if ($s -match '^(?i)assembly[-_ ]?required$') { return 'AssemblyRequired' }
  if ($s -match '^(?i)unknown$') { return 'Unknown' }
  return $s
}
$caps=@()
$rid=$ReportId
$raw=''
if ($InputFile -is [string]) {
  if (Test-Path -LiteralPath $InputFile) { $raw = Get-Content -LiteralPath $InputFile -Raw }
  else { $raw = $InputFile }
  if ($raw.Trim()) {
    $parsed = $raw | ConvertFrom-Json
    if ($parsed -is [System.Array]) { $caps = @($parsed) }
    elseif ($parsed.PSObject.Properties['capabilities']) {
      if ($null -ne $parsed.capabilities) { $caps = @($parsed.capabilities) }
      if (-not $rid -and $parsed.PSObject.Properties['reportId'] -and $parsed.reportId) { $rid = [string]$parsed.reportId }
    } else { $caps = @($parsed) }
  }
} elseif ($null -ne $InputFile) {
  if ($InputFile -is [System.Collections.IEnumerable] -and -not ($InputFile -is [string])) { $caps = @($InputFile) }
  else { $caps = @($InputFile) }
} else {
  $raw = [Console]::In.ReadToEnd()
  if ($raw.Trim()) {
    $parsed = $raw | ConvertFrom-Json
    if ($parsed -is [System.Array]) { $caps = @($parsed) }
    elseif ($parsed.PSObject.Properties['capabilities']) {
      if ($null -ne $parsed.capabilities) { $caps = @($parsed.capabilities) }
      if (-not $rid -and $parsed.PSObject.Properties['reportId'] -and $parsed.reportId) { $rid = [string]$parsed.reportId }
    } else { $caps = @($parsed) }
  }
}
$rows=[ordered]@{}
$counts=[ordered]@{schemaVersion=1;viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0;total=0}
foreach ($cap in $caps) {
  if ($null -eq $cap) { continue }
  $family = $cap.assetFamily; if ($null -eq $family) { $family = $cap.AssetFamily }; if ($null -eq $family) { $family = '' }
  $sig = $cap.nativeSignature; if ($null -eq $sig) { $sig = $cap.NativeSignature }; if ($null -eq $sig) { $sig = '' }
  $status = StatusName $cap.previewStatus
  if ($status -eq '') { $status = StatusName $cap.PreviewStatus }
  $reason = $cap.reasonCode; if ($null -eq $reason) { $reason = $cap.ReasonCode }; if ($null -eq $reason) { $reason = 'none' }
  $key = "$family`n$sig`n$status`n$reason"
  if (-not $rows.Contains($key)) {
    $rows[$key] = [ordered]@{schemaVersion=1;assetFamily=[string]$family;nativeSignature=[string]$sig;previewStatus=[string]$status;reasonCode=[string]$reason;count=0}
  }
  $rows[$key].count++
  $counts.total++
  switch ($status) {
    'Viewable' { $counts.viewable++ }
    'MetadataOnly' { $counts.metadataOnly++ }
    'Corrupted' { $counts.corrupted++ }
    'AssemblyRequired' { $counts.assemblyRequired++ }
    default { $counts.unsupported++ }
  }
}
$counts['accounted'] = $counts.viewable + $counts.metadataOnly + $counts.unsupported + $counts.corrupted + $counts.assemblyRequired
$report = [ordered]@{
  schemaVersion = 1
  reportId = if ($rid) { $rid } else { '' }
  rows = @($rows.Values)
  counts = $counts
  generatedAt = [DateTime]::UtcNow.ToString('o')
  provenance = 'measured'
}
$json = $report | ConvertTo-Json -Depth 10
$outPath = if ($OutputFile) { [string]$OutputFile } else { '' }
if ($outPath) {
  $dir = Split-Path -Parent $outPath
  if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
  Set-Content -LiteralPath $outPath -Value $json -Encoding UTF8
}
$json