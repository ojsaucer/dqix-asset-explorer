<#
.SYNOPSIS
Tests the second block of mons_dmy.bin: an index into the first block, or a value per second monster.

.DESCRIPTION
Block 1 is v[1..438], 438 distinct values. Block 2 is v[439..657], 219 values.
Three tests:
  1. Can a block-2 value index block 1 (0-based or 1-based)?
  2. Does block 2 share the value range of block 1 (same kind of number)?
  3. Does block 2 pair with every second monster? Measured as: how many block-1 values
     are even, and whether neighbouring block-2 values are equal in pairs.
#>
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'
)
$ErrorActionPreference = 'Stop'
$path = Join-Path $Root 'data\data\prm\mons_dmy.bin'
$b = [IO.File]::ReadAllBytes($path)
$v = New-Object int[] ($b.Length / 2)
for ($i = 0; $i -lt $v.Length; $i++) { $v[$i] = $b[2 * $i] -bor (([int]$b[2 * $i + 1]) -shl 8) }

$count = $v[0]
$block1 = $v[1..438]
$block2 = $v[439..657]
"count word: {0}; block 1: {1} values; block 2: {2} values" -f $count, $block1.Count, $block2.Count

$min1 = ($block1 | Measure-Object -Minimum).Minimum; $max1 = ($block1 | Measure-Object -Maximum).Maximum
$min2 = ($block2 | Measure-Object -Minimum).Minimum; $max2 = ($block2 | Measure-Object -Maximum).Maximum
"block 1 range: {0}..{1}; distinct {2}" -f $min1, $max1, ($block1 | Sort-Object -Unique).Count
"block 2 range: {0}..{1}; distinct {2}" -f $min2, $max2, ($block2 | Sort-Object -Unique).Count
""

# 1. index test
$inRange = @($block2 | Where-Object { $_ -ge 0 -and $_ -lt $block1.Count }).Count
$inRangeOneBased = @($block2 | Where-Object { $_ -ge 1 -and $_ -le $block1.Count }).Count
"block-2 values that could index block 1 (0-based): {0} of {1}" -f $inRange, $block2.Count
"block-2 values that could index block 1 (1-based): {0} of {1}" -f $inRangeOneBased, $block2.Count
""

# 2. same range test
$overlap = @($block2 | Where-Object { $_ -ge $min1 -and $_ -le $max1 }).Count
"block-2 values inside the block-1 range {0}..{1}: {2}" -f $min1, $max1, $overlap
""

# 3. every second monster
$even = @($block1 | Where-Object { ($_ % 2) -eq 0 }).Count
$odd = $block1.Count - $even
"block-1 values even: {0}; odd: {1}" -f $even, $odd
$equalPairs = 0
for ($i = 1; $i -lt $block2.Count; $i += 2) { if ($block2[$i] -eq $block2[$i - 1]) { $equalPairs++ } }
"neighbouring block-2 values equal in pairs: {0} of {1} pairs" -f $equalPairs, [Math]::Floor($block2.Count / 2)
$sorted = $true
for ($i = 1; $i -lt $block2.Count; $i++) { if ($block2[$i] -lt $block2[$i - 1]) { $sorted = $false; break } }
"block 2 sorted: {0}" -f $sorted
""
"first 12 block-2 values: {0}" -f (($block2[0..11]) -join ', ')
"distinct block-2 values: {0}" -f (($block2 | Sort-Object -Unique) -join ', ')
