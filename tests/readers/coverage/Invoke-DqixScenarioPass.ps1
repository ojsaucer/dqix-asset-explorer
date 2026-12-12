param([string]$Census,[string]$RomPath,[string]$NoneCsv,[string]$Out)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
$none = @(Import-Csv -LiteralPath $NoneCsv | Where-Object { $_.shape -eq 'none' })
$rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite')
$list = New-Object System.Collections.Generic.List[object]
$n=0
foreach ($r in $none) {
  $size=[int]$r.size; if ($size -lt 16) { continue }
  $b=New-Object byte[] $size
  $rom.Position=(AbsOffset $r.path 32); [void]$rom.Read($b,0,$size)
  $n++
  $sb2 = ($b[0] -eq 0x53 -and $b[1] -eq 0x42 -and $b[2] -eq 0x32 -and $b[3] -eq 0x00)
  # head: byte 0 = 1, byte 3 = 0, u16 at 2 = 0 (one 16-bit field in the first four bytes)
  $head = ($b[0] -eq 1 -and $b[3] -eq 0)
  # markup: ASCII '<' followed by an upper-case letter inside the first half of the row
  $markup = $false
  for ($i=0; $i -lt $size-2; $i++) { if ($b[$i] -eq 0x3C -and $b[$i+1] -ge 0x41 -and $b[$i+1] -le 0x5A) { $markup=$true; break } }
  # printable run of 8 or more
  $run=0; $best=0
  for ($i=0; $i -lt $size; $i++) { $c=$b[$i]; if ($c -ge 0x20 -and $c -le 0x7E) { $run++; if ($run -gt $best) { $best=$run } } else { $run=0 } }
  $list.Add([pscustomobject]@{ path=$r.path; size=$size; byte0_is_1=$head; sb2=$sb2; markup=$markup; longest_run=$best })
}
$rom.Dispose()
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$list | Export-Csv -LiteralPath (Join-Path $Out 'scenario-scripts.csv') -NoTypeInformation
"rows tested $n"
"  byte0=1 and byte3=0 : " + @($list | Where-Object { $_.byte0_is_1 }).Count
"  SB2 magic           : " + @($list | Where-Object { $_.sb2 }).Count
"  markup tag          : " + @($list | Where-Object { $_.markup }).Count
"  longest printable run >= 8 : " + @($list | Where-Object { $_.longest_run -ge 8 }).Count
"  longest printable run >= 16: " + @($list | Where-Object { $_.longest_run -ge 16 }).Count
