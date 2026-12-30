<# .SYNOPSIS
Read-only ROM verification of item prices, one shop stock list and one recipe join.

.DESCRIPTION
Opens the USA Dragon Quest IX ROM read-only under the rom-prep lock. It reads the
item tables directly: sell price is the u16 at record +0x06 and the buy price is
decoded from +0x08 and +0x06. It compares a sample of at least 40 items across
weapons, armour, tools, consumables and key items with the canonical index
data/items-recipes/item-recipes-index.json. It reads shopdata1.bin directly for
one shop's 18 slots and recipe.gp2 directly for one recipe's result and ingredients.
It writes no workspace file. Missing records are marked, not guessed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Index = '',
    [double]$LockTimeoutSeconds = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($Index)) { $Index = Join-Path $repoRoot 'data\items-recipes\item-recipes-index.json' }
. (Join-Path $repoRoot 'ci\Invoke-DqixExclusive.ps1')

function Read-DqixU16 {
    param([byte[]]$Bytes, [int]$Offset, [string]$Part)
    if ($Offset -lt 0 -or ($Offset + 2) -gt $Bytes.Length) { throw ("{0} is truncated at byte {1}." -f $Part, $Offset) }
    return ([int]$Bytes[$Offset] -bor ([int]$Bytes[$Offset + 1] -shl 8))
}

function Read-DqixU32 {
    param([byte[]]$Bytes, [int]$Offset, [string]$Part)
    if ($Offset -lt 0 -or ($Offset + 4) -gt $Bytes.Length) { throw ("{0} is truncated at byte {1}." -f $Part, $Offset) }
    return [int64]([BitConverter]::ToUInt32($Bytes, $Offset))
}

function Get-DqixByteSlice {
    param([byte[]]$Bytes, [int]$Offset, [int]$Length, [string]$Part)
    if ($Offset -lt 0 -or $Length -lt 0 -or ($Offset + $Length) -gt $Bytes.Length) {
        throw ("{0} slice offset {1} length {2} is outside {3} bytes." -f $Part, $Offset, $Length, $Bytes.Length)
    }
    $slice = New-Object byte[] $Length
    if ($Length -gt 0) { [Array]::Copy($Bytes, $Offset, $slice, 0, $Length) }
    return ,$slice
}

function Read-DqixCString {
    param([byte[]]$Bytes, [int]$Offset, [string]$Part)
    if ($Offset -lt 0 -or $Offset -ge $Bytes.Length) { throw ("{0} string offset {1} is outside {2} bytes." -f $Part, $Offset, $Bytes.Length) }
    $end = $Offset
    while ($end -lt $Bytes.Length -and $Bytes[$end] -ne 0) { $end++ }
    if ($end -ge $Bytes.Length) { throw ("{0} string at byte {1} has no terminator." -f $Part, $Offset) }
    return [Text.Encoding]::UTF8.GetString($Bytes, $Offset, $end - $Offset)
}

function Expand-DqixGpc {
    param([byte[]]$Bytes, [string]$Part)
    if ($Bytes.Length -lt 4) { throw ("{0} compressed member is shorter than its 4-byte prefix." -f $Part) }
    $prefix = Read-DqixU32 $Bytes 0 ("$Part prefix")
    $method = [int]($prefix -band 7)
    $length = [int]($prefix -shr 3)
    if ($method -gt 1) { throw ("{0} uses GPC compression method {1}; this reader decodes methods 0 and 1." -f $Part, $method) }
    if ($length -le 0 -or $length -gt (8 * 1024 * 1024)) { throw ("{0} declares invalid decoded length {1}." -f $Part, $length) }
    $output = New-Object byte[] $length
    if ($method -eq 0) {
        if ($length -ne ($Bytes.Length - 4)) { throw ("{0} stored length {1} does not match member size {2}." -f $Part, $length, ($Bytes.Length - 4)) }
        if ($length -gt 0) { [Array]::Copy($Bytes, 4, $output, 0, $length) }
        return ,$output
    }
    $source = 4
    $target = 0
    while ($target -lt $length) {
        if ($source -ge $Bytes.Length) { throw ("{0} compressed stream ends before decoded length {1}." -f $Part, $length) }
        $flags = [int]$Bytes[$source]
        $source++
        for ($bit = 7; $bit -ge 0 -and $target -lt $length; $bit--) {
            if (($flags -band (1 -shl $bit)) -eq 0) {
                if ($source -ge $Bytes.Length) { throw ("{0} literal byte passes compressed member end." -f $Part) }
                $output[$target] = $Bytes[$source]
                $target++
                $source++
            } else {
                if (($source + 1) -ge $Bytes.Length) { throw ("{0} back-reference passes compressed member end." -f $Part) }
                $first = [int]$Bytes[$source]
                $second = [int]$Bytes[$source + 1]
                $source += 2
                $run = ($first -shr 4) + 3
                $distance = ((($first -band 15) -shl 8) -bor $second) + 1
                if ($distance -gt $target -or ($target + $run) -gt $length) {
                    throw ("{0} has an invalid back-reference (distance {1}, run {2}, target {3})." -f $Part, $distance, $run, $target)
                }
                for ($j = 0; $j -lt $run; $j++) {
                    $output[$target] = $output[$target - $distance]
                    $target++
                }
            }
        }
    }
    return ,$output
}

function Read-DqixGpcMembers {
    param([byte[]]$Container, [string]$Part)
    if ($Container.Length -lt 20) { throw ("{0} GPC container is shorter than its 20-byte header." -f $Part) }
    $signature = [Text.Encoding]::ASCII.GetString($Container, 0, 4)
    if ($signature -cne 'GPC1' -and $signature -cne 'GPC2') { throw ("{0} is not a GPC container (signature '{1}')." -f $Part, $signature) }
    $count = (Read-DqixU16 $Container 4 ("$Part header count")) -band 4095
    $tableOffset = (Read-DqixU16 $Container 6 ("$Part table offset")) * 4
    $namesOffset = (Read-DqixU16 $Container 8 ("$Part names offset")) * 4
    $dataOffset = (Read-DqixU16 $Container 10 ("$Part data offset")) * 4
    $flags = Read-DqixU32 $Container 16 ("$Part header flags")
    if ($tableOffset -ne 20 -or $namesOffset -lt $tableOffset -or $dataOffset -lt $namesOffset -or $dataOffset -gt $Container.Length) {
        throw ("{0} has invalid GPC header offsets (table={1}, names={2}, data={3})." -f $Part, $tableOffset, $namesOffset, $dataOffset)
    }
    $tableRaw = Get-DqixByteSlice $Container $tableOffset ($namesOffset - $tableOffset) ("$Part member table")
    $namesRaw = Get-DqixByteSlice $Container $namesOffset ($dataOffset - $namesOffset) ("$Part member names")
    $table = if ($signature -ceq 'GPC2') { Expand-DqixGpc $tableRaw ("$Part member table") } else { $tableRaw }
    $names = if ($signature -ceq 'GPC2') { Expand-DqixGpc $namesRaw ("$Part member names") } else { $namesRaw }
    if ($table.Length -ne ($count * 12)) { throw ("{0} GPC member table has {1} bytes, expected {2}." -f $Part, $table.Length, ($count * 12)) }
    $members = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $count; $i++) {
        $entryAt = $i * 12
        $offset = [int]($dataOffset + ((Read-DqixU32 $table ($entryAt + 4) ("$Part member $i offset")) -band 0xFFFFFF) * 4)
        $storedLength = [int]((Read-DqixU32 $table ($entryAt + 8) ("$Part member $i length")) -band 0xFFFFFF)
        if ($offset -lt 0 -or $storedLength -lt 0 -or ($offset + $storedLength) -gt $Container.Length) {
            throw ("{0} member {1} range offset {2} length {3} is outside the container." -f $Part, $i, $offset, $storedLength)
        }
        [void]$members.Add([pscustomobject]@{ Index = $i; Offset = $offset; StoredLength = $storedLength; Name = ''; Data = $null })
    }
    $physical = @($members | Sort-Object -Property Offset)
    $nameAt = 0
    $previousEnd = $dataOffset
    foreach ($member in $physical) {
        if ($member.Offset -lt $previousEnd) { throw ("{0} has overlapping GPC members." -f $Part) }
        $previousEnd = $member.Offset + $member.StoredLength
        $end = $nameAt
        while ($end -lt $names.Length -and $names[$end] -ne 0) { $end++ }
        if ($end -le $nameAt -or $end -ge $names.Length) { throw ("{0} has a bad GPC member name at name byte {1}." -f $Part, $nameAt) }
        $member.Name = [Text.Encoding]::ASCII.GetString($names, $nameAt, $end - $nameAt)
        $nameAt = $end + 1
    }
    $uncompressed = ($signature -ceq 'GPC1') -or (($flags -band 0x10000000) -ne 0)
    foreach ($member in $members) {
        $stored = Get-DqixByteSlice $Container $member.Offset $member.StoredLength ("$Part member '$($member.Name)'")
        $member.Data = if ($uncompressed) { $stored } else { Expand-DqixGpc $stored ("$Part member '$($member.Name)'") }
    }
    return $members.ToArray()
}

function Read-DqixRomSlice {
    param([IO.FileStream]$Stream, [int64]$Offset, [int]$Size, [string]$Part)
    if ($Offset -lt 0 -or $Size -lt 0 -or ($Offset + $Size) -gt $Stream.Length) {
        throw ("{0} range offset {1} size {2} is outside ROM length {3}." -f $Part, $Offset, $Size, $Stream.Length)
    }
    $buffer = New-Object byte[] $Size
    [void]$Stream.Seek($Offset, [IO.SeekOrigin]::Begin)
    $read = 0
    while ($read -lt $Size) {
        $got = $Stream.Read($buffer, $read, $Size - $read)
        if ($got -le 0) { throw ("{0} short read at byte {1}." -f $Part, $read) }
        $read += $got
    }
    return ,$buffer
}

function Get-DqixGpcMemberData {
    param([IO.FileStream]$Stream, [int64]$ContainerOffset, [int]$ContainerSize, [string]$MemberPart, [string]$Part)
    $container = Read-DqixRomSlice $Stream $ContainerOffset $ContainerSize $Part
    $members = @(Read-DqixGpcMembers $container $Part)
    foreach ($member in $members) {
        if ($member.Name.IndexOf($MemberPart, [StringComparison]::Ordinal) -ge 0) { return ,([byte[]]$member.Data) }
    }
    throw ("{0}: member matching '{1}' was not found." -f $Part, $MemberPart)
}

function Read-DqixTaggedTable {
    param([byte[]]$Data, [string]$Part)
    if ($Data.Length -lt 16) { throw ("{0} tagged table is shorter than its 16-byte header." -f $Part) }
    $stop = [int](Read-DqixU32 $Data 4 ("$Part string pool offset"))
    if ($stop -le 0 -or $stop -gt $Data.Length) { $stop = $Data.Length }
    $records = New-Object System.Collections.ArrayList
    $at = 16
    while (($at + 4) -le $stop) {
        if ((Read-DqixU16 $Data $at ("$Part record tag")) -eq 0xFFFF -and $Data[$at + 3] -eq 0xFF) { $at += 4; continue }
        $tag = Read-DqixU16 $Data $at ("$Part record tag")
        $valueCount = [int]$Data[$at + 2]
        if ($valueCount -gt 64) { throw ("{0} record at {1} declares {2} values." -f $Part, $at, $valueCount) }
        $typeBytes = [int][Math]::Floor(($valueCount + 3) / 4)
        $rawValuesAt = $at + 3 + $typeBytes
        $valuesAt = $rawValuesAt + ((4 - ($rawValuesAt % 4)) % 4)
        if (($valuesAt + $valueCount * 4) -gt $stop) { throw ("{0} record at {1} runs past the string pool at {2}." -f $Part, $at, $stop) }
        $values = New-Object 'long[]' $valueCount
        for ($i = 0; $i -lt $valueCount; $i++) {
            $values[$i] = Read-DqixU32 $Data ($valuesAt + $i * 4) ("$Part record at $at value $i")
        }
        [void]$records.Add([pscustomobject]@{ Tag = $tag; Offset = $at; Values = $values })
        $at = $valuesAt + $valueCount * 4
    }
    if ($at -ne $stop) { throw ("{0} tagged stream ends at byte {1}, string pool starts at {2}." -f $Part, $at, $stop) }
    return $records.ToArray()
}

function Read-DqixItemNames {
    param([byte[]]$Data, [string]$Part)
    $count = Read-DqixU16 $Data 0 ("$Part record count")
    $pool = 4 + ($count * 16)
    if ($pool -gt $Data.Length) { throw ("{0} string pool at {1} is outside {2} bytes." -f $Part, $pool, $Data.Length) }
    $names = @{}
    for ($i = 0; $i -lt $count; $i++) {
        $record = 4 + $i * 16
        $offset = [int](Read-DqixU32 $Data $record ("$Part record $i name offset"))
        $id = Read-DqixU16 $Data ($record + 12) ("$Part record $i id")
        if (($record + 14) -lt $Data.Length -and (Read-DqixU16 $Data ($record + 14) ("$Part record $i id high")) -ne 0) {
            throw ("{0} record {1} id high half is not zero." -f $Part, $i)
        }
        if ($offset -lt 0 -or ($pool + $offset) -ge $Data.Length) { throw ("{0} record {1} name offset {2} is out of range." -f $Part, $i, $offset) }
        $raw = Read-DqixCString $Data ($pool + $offset) ("$Part record $i name")
        if ($raw.Length -eq 0) { throw ("{0} record {1} name is empty." -f $Part, $i) }
        $names[[int]$id] = $raw.Replace('<1>', "'")
    }
    return $names
}

function Read-DqixItemTable {
    param([byte[]]$Data, [string]$Cat, [string]$Part, [hashtable]$Names)
    $declared = (Read-DqixU16 $Data 0 ("$Part header")) -band 0xFFF
    if ((32 + $declared * 32) -gt $Data.Length) { throw ("{0} declares {1} records but member is {2} bytes." -f $Part, $declared, $Data.Length) }
    $rows = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $declared; $i++) {
        $record = 32 + $i * 32
        $id = Read-DqixU16 $Data ($record + 4) ("$Part record $i id")
        $sell = Read-DqixU16 $Data ($record + 6) ("$Part record $i sell word")
        $code = Read-DqixU16 $Data ($record + 8) ("$Part record $i buy code")
        $buy = -1
        switch ($code) {
            0xFFFF { $buy = $sell * 2 }
            0xFFFE { $buy = $sell * 2 + 1 }
            0xFFFD { $buy = $sell * 2 - 1 }
            0xFFFC { $buy = $sell * 10 }
            0 { $buy = -1 }
            default { $buy = $code }
        }
        $name = if ($Names.ContainsKey([int]$id)) { [string]$Names[[int]$id] } else { '' }
        [void]$rows.Add([pscustomobject]@{
            Id = $id; Cat = $Cat; RecordIndex = $i; RecordOffset = $record
            Sell = $sell; Code = $code; Buy = $buy; Name = $name
        })
    }
    return $rows.ToArray()
}

function Get-DqixPriceText {
    param($Item)
    if ($null -eq $Item) { return '?' }
    if ([int]$Item.Buy -lt 0) { return 'none' }
    return [string]$Item.Buy
}

function Test-DqixItemRecordMatch {
    param($RomItem, $IndexItem)
    if ($null -eq $RomItem -or $null -eq $IndexItem) { return $false }
    return ([int]$RomItem.Buy -eq [int]$IndexItem.buy) -and ([int]$RomItem.Sell -eq [int]$IndexItem.sell) -and ([int]$RomItem.Code -eq [int]$IndexItem.code) -and ([string]$RomItem.Cat -ceq [string]$IndexItem.cat)
}

function Format-DqixCell {
    param([string]$Text, [int]$Width)
    if ($null -eq $Text) { $Text = '' }
    if ($Text.Length -gt $Width) { return $Text.Substring(0, $Width) }
    return $Text.PadRight($Width)
}

$romPath = $null
$indexPath = $null
$lockLease = $null
$exitCode = 0

try {
    $romPath = (Resolve-Path -LiteralPath $Rom -ErrorAction Stop).Path
    if (!(Test-Path -LiteralPath $romPath -PathType Leaf)) { throw ("ROM file not found: " + $Rom) }
    $indexPath = (Resolve-Path -LiteralPath $Index -ErrorAction Stop).Path
    $indexData = Get-Content -LiteralPath $indexPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($indexData.schema -cne 'dqix-item-recipes-index-1') { throw ("Canonical index schema is '{0}', expected dqix-item-recipes-index-1." -f $indexData.schema) }

    $lockLease = Enter-DqixExclusive -Name 'rom-prep' -Operation 'Verify item prices from ROM (read-only)' -TimeoutSeconds $LockTimeoutSeconds

    $stream = [IO.File]::Open($romPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hashBytes = $sha.ComputeHash($stream) } finally { $sha.Dispose() }
        $romSha = ([BitConverter]::ToString($hashBytes)).Replace('-', '').ToLowerInvariant()

        Write-Output ('ROM: ' + $romPath)
        Write-Output ('ROM_SHA256: ' + $romSha)
        Write-Output ('INDEX: ' + $indexPath)
        if ($romSha -cne [string]$indexData.rom_sha256) {
            throw ("ROM SHA-256 {0} does not match canonical index rom_sha256 {1}; refusing to guess a comparison." -f $romSha, $indexData.rom_sha256)
        }
        Write-Output 'INDEX_ROM_SHA256_MATCH: yes'

        $nameData = Get-DqixGpcMemberData -Stream $stream -ContainerOffset 227119616 -ContainerSize 129876 -MemberPart 'itemname_en' -Part 'itemname.gp2'
        $names = Read-DqixItemNames -Data $nameData -Part 'itemname_en.nat'
        if ($names.Count -ne 1178) { throw ("itemname_en parsed {0} names, expected 1178." -f $names.Count) }

        $categorySpecs = @(
            @{ Letter = 'w'; Name = 'weapon'; Offset = 226589696; Size = 53640 },
            @{ Letter = 's'; Name = 'shield'; Offset = 226527232; Size = 10244 },
            @{ Letter = 'b'; Name = 'body'; Offset = 226420736; Size = 39784 },
            @{ Letter = 'u'; Name = 'legwear'; Offset = 226570752; Size = 18588 },
            @{ Letter = 'h'; Name = 'head'; Offset = 226476032; Size = 28860 },
            @{ Letter = 'a'; Name = 'gloves'; Offset = 226403328; Size = 17296 },
            @{ Letter = 'l'; Name = 'footwear'; Offset = 226505216; Size = 21596 },
            @{ Letter = 'd'; Name = 'accessory'; Offset = 226460672; Size = 11192 },
            @{ Letter = 't'; Name = 'tools'; Offset = 226537984; Size = 32752 }
        )
        $romItems = @{}
        $romLooksLikeCount = 0
        foreach ($spec in $categorySpecs) {
            $memberData = Get-DqixGpcMemberData -Stream $stream -ContainerOffset ([int64]$spec.Offset) -ContainerSize ([int]$spec.Size) -MemberPart ('itemdt_' + $spec.Letter + '_en') -Part ('itemdt_' + $spec.Letter + '.gp2')
            $rows = @(Read-DqixItemTable -Data $memberData -Cat ([string]$spec.Letter) -Part ('itemdt_' + $spec.Letter + '_en.nat') -Names $names)
            foreach ($row in $rows) {
                if (!$romItems.ContainsKey([int]$row.Id)) { $romItems[[int]$row.Id] = $row }
                $romLooksLikeCount++
            }
        }
        Write-Output ('ROM_ITEMS: itemname_names={0} item_records={1}' -f $names.Count, $romLooksLikeCount)

        $indexItems = @{}
        foreach ($it in @($indexData.items)) { $indexItems[[int]$it.id] = $it }

        $sample = @(
            @{ Group = 'weapons'; Id = 19050 }, @{ Group = 'weapons'; Id = 19051 }, @{ Group = 'weapons'; Id = 19052 },
            @{ Group = 'weapons'; Id = 20003 }, @{ Group = 'weapons'; Id = 20004 }, @{ Group = 'weapons'; Id = 20005 },
            @{ Group = 'weapons'; Id = 20300 }, @{ Group = 'weapons'; Id = 20403 }, @{ Group = 'weapons'; Id = 20407 },
            @{ Group = 'weapons'; Id = 20500 }, @{ Group = 'weapons'; Id = 20512 }, @{ Group = 'weapons'; Id = 20516 },
            @{ Group = 'armour'; Id = 21291 }, @{ Group = 'armour'; Id = 21010 },
            @{ Group = 'armour'; Id = 13101 }, @{ Group = 'armour'; Id = 13005 },
            @{ Group = 'armour'; Id = 16094 }, @{ Group = 'armour'; Id = 16095 },
            @{ Group = 'armour'; Id = 12170 }, @{ Group = 'armour'; Id = 12191 },
            @{ Group = 'armour'; Id = 15003 }, @{ Group = 'armour'; Id = 17100 },
            @{ Group = 'armour'; Id = 18004 }, @{ Group = 'armour'; Id = 18007 },
            @{ Group = 'tools'; Id = 22042 }, @{ Group = 'tools'; Id = 22043 }, @{ Group = 'tools'; Id = 22044 },
            @{ Group = 'tools'; Id = 22129 }, @{ Group = 'tools'; Id = 22131 },
            @{ Group = 'consumables'; Id = 22000 }, @{ Group = 'consumables'; Id = 22001 }, @{ Group = 'consumables'; Id = 22003 },
            @{ Group = 'consumables'; Id = 22004 }, @{ Group = 'consumables'; Id = 22007 }, @{ Group = 'consumables'; Id = 22008 },
            @{ Group = 'consumables'; Id = 22010 }, @{ Group = 'consumables'; Id = 22015 }, @{ Group = 'consumables'; Id = 22018 },
            @{ Group = 'consumables'; Id = 22019 },
            @{ Group = 'key items'; Id = 22132 }, @{ Group = 'key items'; Id = 22158 }, @{ Group = 'key items'; Id = 22160 },
            @{ Group = 'key items'; Id = 22162 }, @{ Group = 'key items'; Id = 22168 }, @{ Group = 'key items'; Id = 22169 },
            @{ Group = 'key items'; Id = 22172 }, @{ Group = 'key items'; Id = 22174 }
        )

        Write-Output ''
        Write-Output 'ITEMS (ROM +0x06 sell word, ROM +0x08 buy code, canonical index sell/buy; rule uses floor(buy/2)):'
        $header = '{0} | {1} | {2} | {3} | {4} | {5} | {6} | {7}' -f (Format-DqixCell 'GROUP' 12), (Format-DqixCell 'ID' 5), (Format-DqixCell 'ITEM' 30), (Format-DqixCell 'BUY' 7), (Format-DqixCell 'ROM_SELL' 8), (Format-DqixCell 'INDEX_SELL' 10), (Format-DqixCell 'MATCH' 5), 'SELL_EQ_BUY_DIV_2'
        Write-Output $header
        $checked = 0; $romMissing = 0; $indexMissing = 0; $matches = 0; $mismatches = 0
        $buyRows = 0; $sellDiffRows = 0; $sellZeroRows = 0; $ruleNotApplicable = 0
        foreach ($pick in $sample) {
            $id = [int]$pick.Id
            $group = [string]$pick.Group
            $romItem = if ($romItems.ContainsKey($id)) { $romItems[$id] } else { $null }
            $indexItem = if ($indexItems.ContainsKey($id)) { $indexItems[$id] } else { $null }
            if ($null -eq $romItem) { $romMissing++ }
            if ($null -eq $indexItem) { $indexMissing++ }
            $name = if ($null -ne $romItem -and ![string]::IsNullOrWhiteSpace($romItem.Name)) { [string]$romItem.Name } elseif ($null -eq $romItem) { '<ROM RECORD NOT FOUND>' } elseif ($null -eq $indexItem) { '<INDEX RECORD NOT FOUND>' } else { '<ROM NAME NOT FOUND>' }
            if ($null -eq $romItem -and $null -ne $indexItem) { $name = '<ROM RECORD NOT FOUND>' }
            $romSellText = if ($null -ne $romItem) { [string]$romItem.Sell } else { 'MISSING' }
            $indexSellText = if ($null -ne $indexItem) { [string]$indexItem.sell } else { 'MISSING' }
            $buyText = if ($null -ne $romItem) { Get-DqixPriceText $romItem } else { 'MISSING' }
            $match = $false
            if ($null -ne $romItem -and $null -ne $indexItem) {
                $checked++
                $match = ([int]$romItem.Buy -eq [int]$indexItem.buy) -and ([int]$romItem.Sell -eq [int]$indexItem.sell) -and ([int]$romItem.Code -eq [int]$indexItem.code) -and ([string]$romItem.Cat -ceq [string]$indexItem.cat)
                if ($match) { $matches++ } else { $mismatches++ }
            }
            $matchText = if ($match) { 'yes' } else { 'no' }
            $ruleText = 'n/a'
            if ($null -ne $romItem) {
                if ($romItem.Sell -eq 0) { $sellZeroRows++ }
                if ([int]$romItem.Buy -ge 0) {
                    $buyRows++
                    $expectedHalf = [int][Math]::Floor(([double]$romItem.Buy / 2.0))
                    if ([int]$romItem.Sell -eq $expectedHalf) { $ruleText = 'yes' } else { $ruleText = 'no'; $sellDiffRows++ }
                } else { $ruleNotApplicable++ }
            }
            Write-Output ('{0} | {1} | {2} | {3} | {4} | {5} | {6} | {7}' -f (Format-DqixCell $group 12), (Format-DqixCell ([string]$id) 5), (Format-DqixCell $name 30), (Format-DqixCell $buyText 7), (Format-DqixCell $romSellText 8), (Format-DqixCell $indexSellText 10), (Format-DqixCell $matchText 5), $ruleText)
        }
        Write-Output ('RULE_NOTE: sell=buy/2 is evaluated on ROM buy and ROM +0x06 only; rows with no shop buy price are n/a.')

        Write-Output ''
        $shopNumber = 32
        $shopData = Read-DqixRomSlice $stream 203433472 3776 'shopdata1.bin'
        $shopRecords = @(Read-DqixTaggedTable -Data $shopData -Part 'shopdata1.bin')
        $romShop = $null
        foreach ($record in $shopRecords) {
            if ($record.Tag -eq 0x67 -and $record.Values.Length -eq 22 -and [int]$record.Values[0] -eq $shopNumber) { $romShop = $record; break }
        }
        $indexShop = @($indexData.shops | Where-Object { [int]$_.number -eq $shopNumber }) | Select-Object -First 1
        $shopSlotMatches = 0; $shopSlotMismatches = 0; $shopMissing = 0; $shopIndexMissing = 0
        if ($null -eq $romShop) {
            $shopMissing++
            Write-Output ("SHOP[{0}]: NOT FOUND in ROM" -f $shopNumber)
        } elseif ($null -eq $indexShop) {
            $shopIndexMissing++
            Write-Output ("SHOP[{0}]: ROM record found, NOT FOUND in canonical index" -f $shopNumber)
        } else {
            $romSlots = New-Object System.Collections.ArrayList
            for ($slot = 0; $slot -lt 18; $slot++) { [void]$romSlots.Add([int]$romShop.Values[2 + $slot]) }
            $indexSlots = @($indexShop.items | ForEach-Object { [int]$_ })
            Write-Output ("SHOP[{0}]: rate={1} kind={2} value1={3} ROM_slots={4} INDEX_slots={5}" -f $shopNumber, [int]$romShop.Values[20], [int]$romShop.Values[21], [int]$romShop.Values[1], @($romSlots | Where-Object { $_ -ne 0 }).Count, $indexSlots.Count)
            for ($slot = 0; $slot -lt 18; $slot++) {
                $romId = [int]$romSlots[$slot]
                $indexId = if ($slot -lt $indexSlots.Count) { [int]$indexSlots[$slot] } else { -1 }
                if ($romId -eq 0) {
                    $slotMatch = ($indexId -eq 0 -or $slot -ge $indexSlots.Count)
                    if ($slotMatch) { $shopSlotMatches++ } else { $shopSlotMismatches++ }
                    Write-Output ("SHOP_SLOT[{0:00}]: item_id=EMPTY match={1}" -f $slot, $(if ($slotMatch) { 'yes' } else { 'no' }))
                } else {
                    $romItem = if ($romItems.ContainsKey($romId)) { $romItems[$romId] } else { $null }
                    $indexItem = if ($indexItems.ContainsKey($romId)) { $indexItems[$romId] } else { $null }
                    $name = if ($null -ne $romItem -and ![string]::IsNullOrWhiteSpace($romItem.Name)) { [string]$romItem.Name } elseif ($null -eq $romItem) { '<ROM RECORD NOT FOUND>' } else { '<INDEX RECORD NOT FOUND>' }
                    $slotIdMatch = ($romId -eq $indexId)
                    $priceMatch = Test-DqixItemRecordMatch $romItem $indexItem
                    $slotMatch = $slotIdMatch -and $priceMatch
                    if ($slotMatch) { $shopSlotMatches++ } else { $shopSlotMismatches++ }
                    Write-Output ("SHOP_SLOT[{0:00}]: item_id={1} name={2} buy={3} rom_sell={4} index_sell={5} match={6}" -f $slot, $romId, $name, (Get-DqixPriceText $romItem), $(if ($null -ne $romItem) { [string]$romItem.Sell } else { 'MISSING' }), $(if ($null -ne $indexItem) { [string]$indexItem.sell } else { 'MISSING' }), $(if ($slotMatch) { 'yes' } else { 'no' }))
                }
            }
        }

        Write-Output ''
        $recipeNumber = 1
        $recipeData = Get-DqixGpcMemberData -Stream $stream -ContainerOffset 78144512 -ContainerSize 58124 -MemberPart 'recipe_en' -Part 'recipe.gp2'
        $recipeRecords = @(Read-DqixTaggedTable -Data $recipeData -Part 'recipe_en.bin')
        $romRecipe = $null
        foreach ($record in $recipeRecords) {
            if ($record.Tag -eq 0x67 -and $record.Values.Length -eq 20 -and [int]$record.Values[0] -eq $recipeNumber) { $romRecipe = $record; break }
        }
        $indexRecipe = @($indexData.recipes | Where-Object { [int]$_.number -eq $recipeNumber }) | Select-Object -First 1
        $recipeMissing = 0; $recipeIndexMissing = 0; $recipeIngredientMatches = 0; $recipeIngredientMismatches = 0; $recipeResultMismatches = 0; $recipeResultMatch = $false
        if ($null -eq $romRecipe) {
            $recipeMissing++
            Write-Output ("RECIPE[{0}]: NOT FOUND in ROM" -f $recipeNumber)
        } elseif ($null -eq $indexRecipe) {
            $recipeIndexMissing++
            Write-Output ("RECIPE[{0}]: ROM record found, NOT FOUND in canonical index" -f $recipeNumber)
        } else {
            $romResult = [int]$romRecipe.Values[1]
            $resultIdMatch = ($romResult -eq [int]$indexRecipe.result)
            $resultItem = if ($romItems.ContainsKey($romResult)) { $romItems[$romResult] } else { $null }
            $resultIndexItem = if ($indexItems.ContainsKey($romResult)) { $indexItems[$romResult] } else { $null }
            $resultPriceMatch = Test-DqixItemRecordMatch $resultItem $resultIndexItem
            $recipeResultMatch = $resultIdMatch -and $resultPriceMatch
            if (!$recipeResultMatch) { $recipeResultMismatches++ }
            $resultName = if ($null -ne $resultItem -and ![string]::IsNullOrWhiteSpace($resultItem.Name)) { [string]$resultItem.Name } elseif ($null -eq $resultItem) { '<ROM RECORD NOT FOUND>' } else { '<NAME NOT FOUND>' }
            Write-Output ("RECIPE[{0}]: result_id={1} name={2} index_result={3} buy={4} rom_sell={5} index_sell={6} result_match={7} price_match={8}" -f $recipeNumber, $romResult, $resultName, [int]$indexRecipe.result, (Get-DqixPriceText $resultItem), $(if ($null -ne $resultItem) { [string]$resultItem.Sell } else { 'MISSING' }), $(if ($null -ne $resultIndexItem) { [string]$resultIndexItem.sell } else { 'MISSING' }), $(if ($resultIdMatch) { 'yes' } else { 'no' }), $(if ($resultPriceMatch) { 'yes' } else { 'no' }))
            $romIngredients = New-Object System.Collections.ArrayList
            for ($j = 0; $j -lt 3; $j++) {
                $ingId = [int]$romRecipe.Values[2 + 2 * $j]
                $ingCount = [int]$romRecipe.Values[3 + 2 * $j]
                if ($ingId -eq 0) { continue }
                [void]$romIngredients.Add([pscustomobject]@{ Id = $ingId; Count = $ingCount })
            }
            $indexIngredients = @($indexRecipe.ingredients)
            Write-Output ("RECIPE_USED: rom_count={0} index_count={1}" -f $romIngredients.Count, $indexIngredients.Count)
            if ($romIngredients.Count -ne $indexIngredients.Count) { $recipeIngredientMismatches += [Math]::Abs($romIngredients.Count - $indexIngredients.Count) }
            for ($j = 0; $j -lt $romIngredients.Count; $j++) {
                $ing = $romIngredients[$j]
                $indexIngId = if ($j -lt $indexIngredients.Count) { [int]$indexIngredients[$j][0] } else { -1 }
                $indexIngCount = if ($j -lt $indexIngredients.Count) { [int]$indexIngredients[$j][1] } else { -1 }
                $ingItem = if ($romItems.ContainsKey([int]$ing.Id)) { $romItems[[int]$ing.Id] } else { $null }
                $ingIndexItem = if ($indexItems.ContainsKey([int]$ing.Id)) { $indexItems[[int]$ing.Id] } else { $null }
                $name = if ($null -ne $ingItem -and ![string]::IsNullOrWhiteSpace($ingItem.Name)) { [string]$ingItem.Name } elseif ($null -eq $ingItem) { '<ROM RECORD NOT FOUND>' } else { '<NAME NOT FOUND>' }
                $ingJoinMatch = ([int]$ing.Id -eq $indexIngId) -and ([int]$ing.Count -eq $indexIngCount)
                $ingPriceMatch = Test-DqixItemRecordMatch $ingItem $ingIndexItem
                $ingMatch = $ingJoinMatch -and $ingPriceMatch
                if ($ingMatch) { $recipeIngredientMatches++ } else { $recipeIngredientMismatches++ }
                Write-Output ("RECIPE_USED[{0}]: item_id={1} name={2} count={3} index_item={4} index_count={5} buy={6} rom_sell={7} index_sell={8} match={9}" -f $j, [int]$ing.Id, $name, [int]$ing.Count, $indexIngId, $indexIngCount, (Get-DqixPriceText $ingItem), $(if ($null -ne $ingItem) { [string]$ingItem.Sell } else { 'MISSING' }), $(if ($null -ne $ingIndexItem) { [string]$ingIndexItem.sell } else { 'MISSING' }), $(if ($ingMatch) { 'yes' } else { 'no' }))
            }
        }

        $sampleCount = $sample.Count
        $indexJoinMismatches = $mismatches + $indexMissing + $romMissing + $shopSlotMismatches + $shopMissing + $shopIndexMissing + $recipeIngredientMismatches + $recipeMissing + $recipeIndexMissing + $recipeResultMismatches
        Write-Output ''
        Write-Output ('TOTALS: items={0} checked={1} index_matches={2} index_mismatches={3} rom_missing={4} index_missing={5} buy_price_rows={6} sell_differs_from_buy_div_2={7} rule_not_applicable={8} sell_word_zero={9} shop_number={10} shop_slots={11} shop_slot_matches={12} shop_slot_mismatches={13} recipe_number={14} recipe_result_match={15} recipe_ingredient_matches={16} recipe_ingredient_mismatches={17}' -f $sampleCount, $checked, $matches, $mismatches, $romMissing, $indexMissing, $buyRows, $sellDiffRows, $ruleNotApplicable, $sellZeroRows, $shopNumber, 18, $shopSlotMatches, $shopSlotMismatches, $recipeNumber, $(if ($recipeResultMatch) { 'yes' } else { 'no' }), $recipeIngredientMatches, $recipeIngredientMismatches)

        if ($sampleCount -lt 40) { throw ("Sample has only {0} items; at least 40 are required." -f $sampleCount) }
        if ($indexJoinMismatches -ne 0) { $exitCode = 1; Write-Output ('FAIL: {0} item, shop or recipe join check(s) did not match.' -f $indexJoinMismatches) }
        else { Write-Output 'PASS: ROM item prices, one shop stock list and one recipe join match the canonical index.' }
    } finally {
        if ($null -ne $stream) { $stream.Dispose() }
    }
} catch {
    Write-Output ('FAIL: ' + $_.Exception.Message)
    $exitCode = 1
} finally {
    if ($null -ne $lockLease) { Exit-DqixExclusive -Lease $lockLease }
}
exit $exitCode
