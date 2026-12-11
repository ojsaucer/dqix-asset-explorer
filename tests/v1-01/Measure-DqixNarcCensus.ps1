# Census of NARC containers in a prepared workspace.
#
# Layout from the published references (GBATEK "NitroARC", ndspy narc.py/fnt.py, pret/pokediamond
# include/filesystem.h): 0x10 header, then BTAF, BTNF, GMIF. The name table follows ndspy's fnt.py:
# a folder table of 8-byte entries at the FNT start (root folder id 0xF000), and per folder an entries
# table of control byte + Latin-1 name, with a u16 subfolder id after a folder name and a 0x00 end.
# Every offset is bounds checked; a file that does not fit is refused, never repaired.
#
# A member's identity is its index. The name is carried beside it, and is null when the NARC ships none.
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [int]$MaxDepth = 4,
    [string]$DumpBtp0 = '',
    [string]$FindStamps = '',
    [string]$ListArchive = '',
    [string]$ExtractMember = '',
    [switch]$Quiet
)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Text;

public sealed class NarcMember
{
    public int Index;
    public string Name;
    public int Start, Length;
    public byte[] Data;
}

public sealed class NarcFile
{
    public int Count;
    public List<NarcMember> Members = new List<NarcMember>();
    public string Error;
}

public static class NarcReader
{
    static int U16(byte[] b, int p)
    {
        if (p < 0 || p + 2 > b.Length) throw new InvalidOperationException("read past " + b.Length + " at " + p);
        return b[p] | (b[p + 1] << 8);
    }
    static uint U32(byte[] b, int p)
    {
        if (p < 0 || p + 4 > b.Length) throw new InvalidOperationException("read past " + b.Length + " at " + p);
        return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24));
    }
    static string Stamp(byte[] b, int p) { return Encoding.ASCII.GetString(b, p, 4); }
    public static bool IsNarc(byte[] b) { return b != null && b.Length >= 0x20 && Stamp(b, 0) == "NARC"; }

    public static NarcFile Read(byte[] b)
    {
        NarcFile file = new NarcFile();
        try
        {
            if (!IsNarc(b)) throw new InvalidOperationException("no NARC stamp");
            if (U16(b, 4) != 0xFFFE) throw new InvalidOperationException("byte order " + U16(b, 4).ToString("X4"));
            if (U16(b, 6) != 0x0100) throw new InvalidOperationException("version " + U16(b, 6).ToString("X4"));
            if (U32(b, 8) != (uint)b.Length) throw new InvalidOperationException("declared " + U32(b, 8) + " != " + b.Length);
            if (U16(b, 12) != 0x10) throw new InvalidOperationException("header size " + U16(b, 12));
            if (U16(b, 14) != 3) throw new InvalidOperationException("chunk count " + U16(b, 14));

            int btaf = 0x10;
            if (Stamp(b, btaf) != "BTAF") throw new InvalidOperationException("no BTAF");
            int btafSize = (int)U32(b, btaf + 4);
            int count = U16(b, btaf + 8);
            if (count < 0 || count > 65535) throw new InvalidOperationException("file count " + count);
            if (btaf + btafSize > b.Length) throw new InvalidOperationException("BTAF size");

            int fntb = btaf + btafSize;
            if (Stamp(b, fntb) != "BTNF") throw new InvalidOperationException("no BTNF");
            int fntbSize = (int)U32(b, fntb + 4);
            int gmif = fntb + fntbSize;
            if (Stamp(b, gmif) != "GMIF") throw new InvalidOperationException("no GMIF");
            int gmifSize = (int)U32(b, gmif + 4);
            int data = gmif + 8;
            if (data + gmifSize - 8 > b.Length) throw new InvalidOperationException("GMIF size");

            string[] names = Names(b, fntb + 8, fntb + fntbSize, count);
            for (int i = 0; i < count; i++)
            {
                int rec = btaf + 0x0C + i * 8;
                int start = (int)U32(b, rec);
                int end = (int)U32(b, rec + 4);
                if (start < 0 || end < start || data + end > b.Length) throw new InvalidOperationException("FAT entry " + i);
                int length = end - start;
                byte[] copy = new byte[length];
                Array.Copy(b, data + start, copy, 0, length);
                NarcMember member = new NarcMember();
                member.Index = i;
                member.Name = names != null ? names[i] : null;
                member.Start = start;
                member.Length = length;
                member.Data = copy;
                file.Members.Add(member);
            }
            file.Count = count;
        }
        catch (Exception error) { file.Error = error.Message; }
        return file;
    }

    // Names are optional. A table that does not parse cleanly returns null, and the caller keeps the
    // index as the only identity. No name is guessed.
    static string[] Names(byte[] b, int fnt, int limit, int count)
    {
        try
        {
            string[] names = new string[count];
            HashSet<int> seen = new HashSet<int>();
            Load(b, fnt, limit, 0xF000, "", names, seen, 0);
            return names;
        }
        catch { return null; }
    }

    static void Load(byte[] b, int fnt, int limit, int folderId, string prefix, string[] names, HashSet<int> seen, int depth)
    {
        if (depth > 16 || !seen.Add(folderId)) throw new InvalidOperationException("folder loop " + folderId);
        int entry = fnt + 8 * (folderId & 0xFFF);
        if (entry < fnt || entry + 6 > limit) throw new InvalidOperationException("folder table");
        int table = fnt + (int)U32(b, entry);
        int fileId = U16(b, entry + 4);
        if (table < fnt || table >= limit) throw new InvalidOperationException("entries table");
        int p = table;
        while (true)
        {
            if (p >= limit) throw new InvalidOperationException("entries end");
            int control = b[p++];
            if (control == 0) break;
            int length = control & 0x7F;
            if (length == 0 || p + length > limit) throw new InvalidOperationException("name range");
            string name = Encoding.GetEncoding(28591).GetString(b, p, length);
            p += length;
            if ((control & 0x80) != 0)
            {
                if (p + 2 > limit) throw new InvalidOperationException("subfolder id");
                int sub = U16(b, p);
                p += 2;
                Load(b, fnt, limit, sub, prefix + name + "/", names, seen, depth + 1);
            }
            else
            {
                if (fileId >= 0 && fileId < names.Length) names[fileId] = prefix + name;
                fileId++;
            }
        }
    }
}
'@

$script:stats = [ordered]@{
    narcFiles = 0; memberTotal = 0; memberNarc = 0; memberBtp0 = 0; refused = 0
    maxDepthSeen = 0; namedMembers = 0
}
$byKind = @{}
$byKindNarc = @{}
$btp0Hits = New-Object System.Collections.ArrayList
$wanted = @()
if ($FindStamps) { $wanted = $FindStamps.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ } }
$stampHits = @{}

function Add-Kind {
    param([string]$Kind, [int]$Members, [int]$Narcs)
    if (-not $byKind.ContainsKey($Kind)) { $byKind[$Kind] = 0; $byKindNarc[$Kind] = 0 }
    $byKind[$Kind] += $Members
    $byKindNarc[$Kind] += $Narcs
}

function Walk-Narc {
    param([byte[]]$Bytes, [string]$Ancestry, [int]$Level, [string]$Kind)
    if ($Level -gt $script:stats.maxDepthSeen) { $script:stats.maxDepthSeen = $Level }
    $narc = [NarcReader]::Read($Bytes)
    if ($narc.Error) { $script:stats.refused++; return }
    $script:stats.memberTotal += $narc.Count
    Add-Kind -Kind $Kind -Members $narc.Count -Narcs 1
    foreach ($member in $narc.Members) {
        $label = if ($member.Name) { $member.Name } else { "member$($member.Index)" }
        if ($member.Name) { $script:stats.namedMembers++ }
        $path = if ($Ancestry) { "$Ancestry/$label" } else { $label }
        if ($wanted.Count -gt 0 -and $member.Data.Length -ge 16) {
            $stamp = [Text.Encoding]::ASCII.GetString($member.Data, 0, 4)
            if ($wanted -contains $stamp) {
                if (-not $stampHits.ContainsKey($stamp)) { $stampHits[$stamp] = New-Object System.Collections.ArrayList }
                if ($stampHits[$stamp].Count -lt 3) {
                    [void]$stampHits[$stamp].Add([pscustomobject]@{ Path = $path; Length = $member.Length })
                }
            }
        }
        if ($member.Data.Length -ge 24 -and [Text.Encoding]::ASCII.GetString($member.Data, 0, 4) -eq 'BTP0') {
            [void]$btp0Hits.Add([pscustomobject]@{ Path = $path; Length = $member.Length; Data = $member.Data })
        }
        if ([NarcReader]::IsNarc($member.Data)) {
            $script:stats.memberNarc++
            if ($Level -ge $MaxDepth) { continue }
            Walk-Narc -Bytes $member.Data -Ancestry $path -Level ($Level + 1) -Kind $Kind
        }
    }
}

if ($ExtractMember) {
    $parts = $ExtractMember.Split('|')
    $archive = [NarcReader]::Read([IO.File]::ReadAllBytes($parts[0]))
    if ($archive.Error) { Write-Host ("refused: " + $archive.Error); return }
    $found = $archive.Members | Where-Object { $_.Name -eq $parts[1] }
    if (-not $found) { Write-Host ("no member " + $parts[1]); return }
    $bytes = $found[0].Data
    [IO.File]::WriteAllBytes($parts[2], $bytes)
    $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)) -replace '-', ''
    Write-Host ("extracted " + $parts[1] + " " + $bytes.Length + " bytes sha256 " + $hash.ToLowerInvariant())
    $width = [Math]::Min(64, $bytes.Length)
    Write-Host ("head " + (([BitConverter]::ToString($bytes[0..($width-1)]) -replace '-', ' ').ToLowerInvariant()))
    return
}

if ($ListArchive) {
    $listing = [NarcReader]::Read([IO.File]::ReadAllBytes($ListArchive))
    if ($listing.Error) { Write-Host ("refused: " + $listing.Error); return }
    Write-Host ("$ListArchive : $($listing.Count) members")
    foreach ($member in $listing.Members) {
        $stamp = if ($member.Data.Length -ge 4) { [Text.Encoding]::ASCII.GetString($member.Data, 0, 4) } else { '' }
        $clean = ($stamp -replace '[^\x20-\x7E]', '.')
        $label = if ($member.Name) { $member.Name } else { '<none>' }
        Write-Host ("  #{0} {1,-28} {2,7} {3}" -f $member.Index, $label, $member.Length, $clean)
    }
    return
}

$files = [IO.Directory]::EnumerateFiles($Root, '*', [IO.SearchOption]::AllDirectories)
foreach ($file in $files) {
    $info = [IO.FileInfo]::new($file)
    if ($info.Length -lt 32 -or $info.Length -gt 268435456) { continue }
    $head = New-Object byte[] 4
    $stream = [IO.File]::OpenRead($file)
    try { [void]$stream.Read($head, 0, 4) } finally { $stream.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($head) -ne 'NARC') { continue }
    $script:stats.narcFiles++
    $extension = $info.Extension.ToLowerInvariant()
    $kind = switch ($extension) { '.nsarc' { '.nsarc' } '.chr' { '.chr' } '.pac' { '.pac' } default { 'other' } }
    $bytes = [IO.File]::ReadAllBytes($file)
    Walk-Narc -Bytes $bytes -Ancestry $info.Name -Level 1 -Kind $kind
}

Write-Host "NARC files at file level: $($script:stats.narcFiles)"
Write-Host "NARC members holding another NARC: $($script:stats.memberNarc)"
Write-Host "Members across all NARCs: $($script:stats.memberTotal)"
Write-Host "Members with a real name: $($script:stats.namedMembers)"
Write-Host "Nested depth seen: $($script:stats.maxDepthSeen)"
Write-Host "Refused NARCs: $($script:stats.refused)"
Write-Host "BTP0 members reached: $($btp0Hits.Count)"
if ($wanted.Count -gt 0) {
    Write-Host "Stamp hits:"
    foreach ($stamp in $wanted) {
        if (-not $stampHits.ContainsKey($stamp)) { Write-Host ("  $stamp none"); continue }
        foreach ($hit in $stampHits[$stamp]) { Write-Host ("  $stamp $($hit.Path) $($hit.Length)") }
    }
}
Write-Host "By container kind:"
foreach ($kind in @('.nsarc', '.chr', '.pac', 'other')) {
    if ($byKind.ContainsKey($kind)) {
        Write-Host ("  {0,-7} {1,6} members in {2,5} NARC(s)" -f $kind, $byKind[$kind], $byKindNarc[$kind])
    }
}
if (-not $Quiet) {
    foreach ($hit in $btp0Hits) {
        $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($hit.Data)) -replace '-', ''
        Write-Host ("  " + $hit.Path + "  " + $hit.Length + "  " + $hash.ToLowerInvariant())
    }
}
if ($DumpBtp0 -and $btp0Hits.Count -gt 0) {
    $first = $btp0Hits[0]
    [IO.File]::WriteAllBytes($DumpBtp0, $first.Data)
    Write-Host ("dumped " + $first.Path + " -> " + $DumpBtp0)
    $sha = [Security.Cryptography.SHA256]::Create()
    Write-Host ("sha256 " + ([BitConverter]::ToString($sha.ComputeHash($first.Data)) -replace '-', '').ToLowerInvariant())
    Write-Host ("head " + ([BitConverter]::ToString($first.Data[0..31]) -replace '-', ' ').ToLowerInvariant())
}
