param([string]$Census,[string]$RomPath,[string]$Out)
$rows = Import-Csv -LiteralPath $Census
$byPath = @{}; foreach ($r in $rows) { if (-not $byPath.ContainsKey($r.path)) { $byPath[$r.path] = $r } }
$memo = @{}
function AbsOffset([string]$p,[int]$g){ if($memo.ContainsKey($p)){return $memo[$p]}; $r=$byPath[$p]; $o=[long]$r.offset; if([int]$r.depth -gt 0){$o=$o+(AbsOffset ([string]$r.container) ($g-1))}; $memo[$p]=$o; return $o }
$seen=@{}; $list = New-Object System.Collections.Generic.List[object]
$rom=[IO.File]::Open($RomPath,'Open','Read','ReadWrite')
foreach ($r in ($rows | Where-Object { $_.family -eq 'effect-table' })) {
  if ($seen.ContainsKey($r.path)) { continue }; $seen[$r.path]=$true
  $size=[int]$r.size; $b=New-Object byte[] $size; $rom.Position=(AbsOffset $r.path 32); [void]$rom.Read($b,0,$size)
  $fits = New-Object System.Collections.Generic.List[string]
  for ($h=0; $h -le 64; $h += 4) {
    if ($size - $h -lt 16) { break }
    for ($s=4; $s -le 64; $s += 4) {
      $body = $size - $h
      if (($body % $s) -ne 0) { continue }
      $n = $body / $s
      if ($n -lt 2 -or $n -gt 4096) { continue }
      if (($s % 4) -ne 0) { continue }
      $ok = $true; $nonzero = 0
      for ($k=0; $k -lt $n; $k++) {
        for ($f=0; $f -lt ($s/4); $f++) {
          $v = [BitConverter]::ToSingle($b, $h + $k*$s + $f*4)
          if ([single]::IsNaN($v) -or [single]::IsInfinity($v)) { $ok=$false; break }; if ($v -ne 0 -and ([Math]::Abs($v) -lt 0.001 -or [Math]::Abs($v) -gt 100000)) { $ok=$false; break }
          if ($v -ne 0) { $nonzero++ }
        }
        if (-not $ok) { break }
      }
      if ($ok -and $nonzero -ge [Math]::Max(1, [int]($n * 0.1))) { $fits.Add("h$h s$s n$n") }
    }
  }
  $list.Add([pscustomobject]@{ path=$r.path; size=$size; fits=$fits.Count; detail=(($fits | Select-Object -First 3) -join '; ') })
}
$rom.Dispose()
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$list | Export-Csv -LiteralPath (Join-Path $Out 'beff-float-fits.csv') -NoTypeInformation
"effect rows $($list.Count); rows with a float fit " + @($list | Where-Object { $_.fits -gt 0 }).Count
$list | Where-Object { $_.fits -gt 0 } | ForEach-Object { $_.detail -split ';' } | ForEach-Object { $_.Trim() } | Group-Object | Sort-Object Count -Descending | Select-Object -First 8 | ForEach-Object { "  {0,-14} {1,4}" -f $_.Name, $_.Count }
