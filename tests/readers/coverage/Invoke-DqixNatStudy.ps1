param([string]$Census,[string]$RomPath,[string]$Names)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
function TextStart([byte[]]$b){ $i=$b.Length-1; while($i -ge 0 -and ($b[$i] -eq 0 -or ($b[$i] -ge 0x20 -and $b[$i] -le 0x7E))){$i--}; return $i+1 }
foreach ($n in ($Names -split ',')) {
  $hit = $rows | Where-Object { $_.family -eq 'data-table' -and [IO.Path]::GetFileName($_.member_name) -eq $n } | Select-Object -First 1
  if (-not $hit) { "$n : not found"; continue }
  $p=$hit.path; $size=[int]$hit.size
  $rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite'); $b=New-Object byte[] $size; $rom.Position=(AbsOffset $p 32); [void]$rom.Read($b,0,$size); $rom.Dispose()
  $u24 = [long]$b[0] + ([long]$b[1] -shl 8) + ([long]$b[2] -shl 16)
  $flag = $b[3]
  $t = TextStart $b
  $body = $t - 4
  "$n  size $size  u24 $u24  flag $flag  textstart $t  body $body  body/u24 " + [Math]::Round($body/[double]$u24,3)
  "  hex0-31: " + (($b[0..31] | ForEach-Object { $_.ToString('x2') }) -join ' ')
  "  hex32-63: " + (($b[32..63] | ForEach-Object { $_.ToString('x2') }) -join ' ')
  "  u16 first 8: " + (($b[0..15] | ForEach-Object { $_ }) -join ',')
  "  text tail first 96: " + ([Text.Encoding]::ASCII.GetString($b, $t, [Math]::Min(96, $size-$t)) -replace '[^\x20-\x7E]','.')
}
