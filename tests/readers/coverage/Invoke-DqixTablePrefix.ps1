param([string]$Census,[string]$RomPath,[string]$Family,[string]$Out)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
function Printable([byte[]]$b,[int]$at){ if($at -lt 0 -or $at -ge $b.Length){return $false}; $c=$b[$at]; if($c -lt 0x20 -or $c -gt 0x7E){return $false}; return $true }
$rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite')
$list = New-Object System.Collections.Generic.List[object]
$seen=@{}
foreach ($r in ($rows | Where-Object { $_.family -eq $Family })) {
  if ($seen.ContainsKey($r.path)) { continue }; $seen[$r.path]=$true
  $size=[int]$r.size; $b=New-Object byte[] $size
  $rom.Position=(AbsOffset $r.path 32); [void]$rom.Read($b,0,$size)
  $k=0; $prev=-1
  while (4*($k+1) -le $size) {
    $v=[long][BitConverter]::ToUInt32($b,$k*4)
    if ($v -le $prev -or $v -ge $size) { break }
    if (-not (Printable $b ([int]$v))) { break }
    $prev=$v; $k++
  }
  $shape = 'none'
  if ($k -ge 4) { $shape = "offset-header($k)" } elseif ($k -ge 1) { $shape = "short-header($k)" }
  $list.Add([pscustomobject]@{ path=$r.path; size=$r.size; rising_offsets=$k; shape=$shape })
}
$rom.Dispose()
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$list | Export-Csv -LiteralPath (Join-Path $Out 'prefix-rows.csv') -NoTypeInformation
"family $Family distinct rows " + $list.Count
$list | Group-Object shape | Sort-Object Count -Descending | Select-Object -First 8 | ForEach-Object { "  {0,-20} {1,5}" -f $_.Name, $_.Count }
