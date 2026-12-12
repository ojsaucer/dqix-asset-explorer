param([string]$Census,[string]$RomPath)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
$g = @($rows | Where-Object { $_.family -eq 'effect-table' -and $_.size -eq 456 })
"456-byte rows: " + $g.Count
$strides = 4,8,12,16,20,24,28,32,40,48,56,64
$fits = @{}
foreach ($r in $g) {
  $size=[int]$r.size
  $rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite'); $b=New-Object byte[] $size; $rom.Position=(AbsOffset $r.path 32); [void]$rom.Read($b,0,$size); $rom.Dispose()
  $found = @()
  for ($h=0; $h -le 32; $h += 4) {
    foreach ($s in $strides) {
      $body = $size - $h
      if ($body -le 0) { continue }
      if (($body % $s) -eq 0) { $n = $body / $s; if ($n -ge 2 -and $n -le 512) { $found += "h$h s$s n$n" } }
    }
  }
  foreach ($f in $found) { if (-not $fits.ContainsKey($f)) { $fits[$f]=0 }; $fits[$f]++ }
  if ($fits.Count -le 14) { "  $($r.path): " + (($found | Select-Object -First 3) -join ';') }
}
"--- shape counts over the 79 rows ---"
$fits.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 8 | ForEach-Object { "  {0,-16} {1,3}" -f $_.Key, $_.Value }
