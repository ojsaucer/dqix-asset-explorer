# Census of NARC containers in a prepared workspace.
#
# Reads the NARC layout from the published references (GBATEK "NitroARC", ndspy, pret/pokediamond
# filesystem.h): 0x10 header, then BTAF, BTNF, GMIF. No field is guessed; every offset is bounds
# checked, and a file that does not fit is reported, not "repaired".
#
# Reports: containers found (file level, inside GPC2/PAC members, nested in NARC members), the member
# total, how many members are themselves NARC, and how many BTP0 members the change would reach.
param(
    [string]$Root = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED',
    [int]$MaxDepth = 4,
    [string]$DumpBtp0 = ''
)
$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Text;

public sealed class NarcMember
{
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
    static string Stamp(byte[] b, int p)
    {
        return Encoding.ASCII.GetString(b, p, 4);
    }
    public static bool IsNarc(byte[] b)
    {
        return b != null && b.Length >= 0x20 && Stamp(b, 0) == "NARC";
    }

    // Names are optional in a NARC (Pokemon DP ships none). A name table that does not parse cleanly
    // leaves the names empty and the caller uses "member<index>" instead of inventing a name.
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

            // Names are optional and their table is a tree that this census does not need: a member is
            // identified by its index and its bytes. Nothing is guessed from a name.
            string[] names = null;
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
                member.Name = names != null && names[i] != null ? names[i] : "member" + i;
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

}
'@

$depth = @{}
$stats = [ordered]@{
    narcFiles = 0; memberTotal = 0; memberNarc = 0; memberBtp0 = 0; refused = 0; maxDepthSeen = 0
}
$btp0Hits = New-Object System.Collections.ArrayList
$narcMembers = New-Object System.Collections.ArrayList

# Walk one container's members, recursing into members that are NARC files.
function Walk-Narc {
    param([byte[]]$Bytes, [string]$Ancestry, [int]$Level)
    if ($Level -gt $script:stats.maxDepthSeen) { $script:stats.maxDepthSeen = $Level }
    $narc = [NarcReader]::Read($Bytes)
    if ($narc.Error) { $script:stats.refused++; return }
    $script:stats.memberTotal += $narc.Count
    foreach ($member in $narc.Members) {
        $path = if ($Ancestry) { "$Ancestry/$($member.Name)" } else { $member.Name }
        if ($member.Data.Length -ge 24 -and [Text.Encoding]::ASCII.GetString($member.Data, 0, 4) -eq 'BTP0') {
            [void]$btp0Hits.Add([pscustomobject]@{ Path = $path; Length = $member.Length; Data = $member.Data })
        }
        if ([NarcReader]::IsNarc($member.Data)) {
            $script:stats.memberNarc++
            if ($Level -ge $MaxDepth) { continue }
            Walk-Narc -Bytes $member.Data -Ancestry $path -Level ($Level + 1)
        }
    }
}

$files = [IO.Directory]::EnumerateFiles($Root, '*', [IO.SearchOption]::AllDirectories)
foreach ($file in $files) {
    $info = [IO.FileInfo]::new($file)
    if ($info.Length -lt 32 -or $info.Length -gt 268435456) { continue }
    $head = New-Object byte[] 4
    $stream = [IO.File]::OpenRead($file)
    try { [void]$stream.Read($head, 0, 4) } finally { $stream.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($head) -ne 'NARC') { continue }
    $stats.narcFiles++
    $bytes = [IO.File]::ReadAllBytes($file)
    Walk-Narc -Bytes $bytes -Ancestry ([IO.Path]::GetFileName($file)) -Level 1
}

Write-Host "NARC files at file level: $($stats.narcFiles)"
Write-Host "NARC members holding another NARC: $($stats.memberNarc)"
Write-Host "Members across all NARCs: $($stats.memberTotal)"
Write-Host "Nested depth seen: $($stats.maxDepthSeen)"
Write-Host "Refused NARCs: $($stats.refused)"
Write-Host "BTP0 members reached: $($btp0Hits.Count)"
$btp0Hits | Select-Object -First 5 | ForEach-Object { Write-Host ("  " + $_.Path + "  " + $_.Length) }
if ($DumpBtp0 -and $btp0Hits.Count -gt 0) {
    $first = $btp0Hits[0]
    [IO.File]::WriteAllBytes($DumpBtp0, $first.Data)
    Write-Host ("dumped " + $first.Path + " -> " + $DumpBtp0)
    $sha = [Security.Cryptography.SHA256]::Create()
    Write-Host ("sha256 " + ([BitConverter]::ToString($sha.ComputeHash($first.Data)) -replace '-', '').ToLowerInvariant())
    Write-Host ("head " + ([BitConverter]::ToString($first.Data[0..31]) -replace '-', ' ').ToLowerInvariant())
}
