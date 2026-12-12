param([string]$Census,[string]$RomPath)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
$names = 'em0200','em0210','em0220'
foreach ($n in $names) {
  $hit = $rows | Where-Object { $_.family -eq 'effect-table' -and ([string]$_.member_name -like "*$n*") } | Select-Object -First 1
  if (-not $hit) { "$n not found"; continue }
  $p=$hit.path; $size=[int]$hit.size
  $rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite'); $b=New-Object byte[] $size; $rom.Position=(AbsOffset $p 32); [void]$rom.Read($b,0,$size); $rom.Dispose()
  "$p  size $size  records " + ($size/16)
  foreach ($rec in 0,1,2,35) {
    $at = $rec*16
    if ($at+16 -gt $size) { continue }
    $u = for ($k=0; $k -lt 8; $k++) { [BitConverter]::ToUInt16($b, $at+2*$k) }
    $f = for ($k=0; $k -lt 4; $k++) { [Math]::Round([BitConverter]::ToSingle($b, $at+4*$k),4) }
    "  rec $rec  u16: " + ($u -join ' ') + "   float: " + ($f -join ' ')
  }
}
