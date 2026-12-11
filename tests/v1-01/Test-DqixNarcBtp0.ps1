# NARC read path, checked on retail files: a .chr archive and a NARC inside a NARC.
#
# This is the first suite that reads a BTP0 member the way the app will read it: through a NARC, with
# the member's own name, and with the ancestry kept. It needs a prepared workspace.
#
# Registry: master-owned. Suggested classification: real-checkpoint, Gate: false.
param(
    [string]$Unpacked = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658\UNPACKED'
)
$ErrorActionPreference = 'Stop'
$checks = 0; $failed = 0
function Check {
    param([bool]$Ok, [string]$What)
    $script:checks++
    if ($Ok) { Write-Host "PASS $What" } else { $script:failed++; Write-Host "FAIL $What" }
}

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public sealed class TestNarcMember
{
    public int Index;
    public string Name;
    public byte[] Data;
}

public static class TestNarc
{
    static int U16(byte[] b, int p) { if (p + 2 > b.Length) throw new InvalidOperationException("range"); return b[p] | (b[p + 1] << 8); }
    static uint U32(byte[] b, int p) { if (p + 4 > b.Length) throw new InvalidOperationException("range"); return (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)); }
    static string Stamp(byte[] b, int p) { return Encoding.ASCII.GetString(b, p, 4); }

    public static List<TestNarcMember> Read(byte[] b)
    {
        if (Stamp(b, 0) != "NARC" || U16(b, 4) != 0xFFFE || U16(b, 6) != 0x0100) throw new InvalidDataException("not a NARC");
        if (U32(b, 8) != (uint)b.Length) throw new InvalidDataException("size");
        int btaf = 0x10;
        if (Stamp(b, btaf) != "BTAF") throw new InvalidDataException("BTAF");
        int count = U16(b, btaf + 8);
        int fntb = btaf + (int)U32(b, btaf + 4);
        if (Stamp(b, fntb) != "BTNF") throw new InvalidDataException("BTNF");
        int gmif = fntb + (int)U32(b, fntb + 4);
        if (Stamp(b, gmif) != "GMIF") throw new InvalidDataException("GMIF");
        int data = gmif + 8;
        string[] names = Names(b, fntb + 8, fntb + (int)U32(b, fntb + 4), count);
        List<TestNarcMember> members = new List<TestNarcMember>();
        for (int i = 0; i < count; i++)
        {
            int rec = btaf + 0x0C + i * 8;
            int start = (int)U32(b, rec), end = (int)U32(b, rec + 4);
            if (end < start || data + end > b.Length) throw new InvalidDataException("FAT " + i);
            byte[] copy = new byte[end - start];
            Array.Copy(b, data + start, copy, 0, copy.Length);
            members.Add(new TestNarcMember { Index = i, Name = names == null ? null : names[i], Data = copy });
        }
        return members;
    }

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
    static void Load(byte[] b, int fnt, int limit, int id, string prefix, string[] names, HashSet<int> seen, int depth)
    {
        if (depth > 16 || !seen.Add(id)) throw new InvalidOperationException("loop");
        int entry = fnt + 8 * (id & 0xFFF);
        int table = fnt + (int)U32(b, entry);
        int fileId = U16(b, entry + 4);
        int p = table;
        while (true)
        {
            int control = b[p++];
            if (control == 0) break;
            int length = control & 0x7F;
            string name = Encoding.GetEncoding(28591).GetString(b, p, length);
            p += length;
            if ((control & 0x80) != 0) { int sub = U16(b, p); p += 2; Load(b, fnt, limit, sub, prefix + name + "/", names, seen, depth + 1); }
            else { if (fileId < names.Length) names[fileId] = prefix + name; fileId++; }
        }
    }
}
'@

function Member {
    param([System.Collections.Generic.List[TestNarcMember]]$Members, [string]$Name)
    $match = $Members | Where-Object { $_.Name -eq $Name }
    if (-not $match) { throw "member $Name not found" }
    return $match[0]
}
function Sha {
    param([byte[]]$Bytes)
    return ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant()
}

$charPath = Join-Path $Unpacked 'data\data\chara_sub\s224a.chr'
Check (Test-Path $charPath) "s224a.chr is present"
if (-not (Test-Path $charPath)) { Write-Host "checks $checks failed $failed"; exit 1 }

$charBytes = [IO.File]::ReadAllBytes($charPath)
$char = [TestNarc]::Read($charBytes)
Check ($char.Count -gt 0) "s224a.chr lists $($char.Count) members"

$stand = Member $char 'stand.nsbtp'
Check ($stand.Data.Length -eq 292) "stand.nsbtp is 292 bytes"
Check ((Sha $stand.Data) -eq 'a5f39676bf49021615ba95aa6893ab4f46c928fc35f5d962b4d579e9ee2ecfb9') "stand.nsbtp hash matches the census"
Check ([Text.Encoding]::ASCII.GetString($stand.Data, 0, 4) -eq 'BTP0') "stand.nsbtp carries the BTP0 stamp"
Check ([BitConverter]::ToUInt32($stand.Data, 8) -eq 292) "stand.nsbtp declares its own size"
Check ([Text.Encoding]::ASCII.GetString($stand.Data, 20, 4) -eq 'PAT0') "stand.nsbtp has a PAT0 section"

# A NARC inside a NARC: btarc.nsarc -> eb0420.chr -> eb0420.nsbtp.
$binPath = Join-Path $Unpacked 'data\data\bin\btarc.nsarc'
$outer = [TestNarc]::Read([IO.File]::ReadAllBytes($binPath))
$inner = Member $outer 'eb0420.chr'
Check ($inner.Data.Length -gt 0) "btarc.nsarc holds eb0420.chr"
Check ([Text.Encoding]::ASCII.GetString($inner.Data, 0, 4) -eq 'NARC') "eb0420.chr is itself a NARC"
$btp = Member ([TestNarc]::Read($inner.Data)) 'eb0420.nsbtp'
Check ($btp.Data.Length -eq 220) "eb0420.nsbtp is 220 bytes"
Check ((Sha $btp.Data) -eq '230134b5ee8f015d3b6a4d5667e871eb545ad425ab5ec47c94519ba38a4b4913') "eb0420.nsbtp hash matches the spec"
Check ([Text.Encoding]::ASCII.GetString($btp.Data, 0, 4) -eq 'BTP0') "eb0420.nsbtp carries the BTP0 stamp"

Write-Host "checks $checks failed $failed"
if ($failed -gt 0) { exit 1 }
