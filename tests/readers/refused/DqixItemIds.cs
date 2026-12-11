// The item-name id column, read as a set per language. The English member carries a u16 count at
// +0 (the proved layout in docs/specs/items-table.md). The other language members do not: their
// u16 at +0 reads 50,330 or 17,562, so the count there is found by walking the id column from the
// proved record offset while every id stays inside the proved item id range. The walk stops at a
// repeat or at an id outside the range, the tail must hold at least one name per id, and the walk
// must land on the same count in every language; otherwise the member is refused, so no id column
// is used that the bytes do not back.
using System;
using System.Collections.Generic;
using System.Text;

public static class DqixItemIds
{
    public const int FirstItemId = 0x2F8A;
    public const int LastItemId = 0x5712;

    static int U16(byte[] d, int at) { return d[at] | (d[at + 1] << 8); }

    // Returns the id set, or an empty set when the member does not back its own count.
    public static HashSet<int> Read(byte[] d, out string note)
    {
        HashSet<int> set = new HashSet<int>();
        note = "";
        if (d == null || d.Length < 4 + 16) { note = "too short"; return set; }
        int headCount = U16(d, 0);
        int walked = 0;
        while (4 + 16 * (walked + 1) <= d.Length)
        {
            int id = U16(d, 4 + 16 * walked + 0x0C);
            if (id < FirstItemId || id > LastItemId) break;
            if (!set.Add(id)) break;
            walked++;
            if (walked > 8192) break;
        }
        int tail = 4 + 16 * walked;
        int strings = 0, at = tail;
        bool closed = true;
        while (at < d.Length)
        {
            int end = at;
            while (end < d.Length && d[end] != 0) end++;
            if (end >= d.Length) { closed = false; break; }
            if (end > at) strings++;
            at = end + 1;
        }
        if (walked <= 0) { set.Clear(); note = "no id in the item range; head u16 " + headCount; return set; }
        if (!closed) { set.Clear(); note = "text tail not NUL-terminated to the end; head u16 " + headCount; return set; }
        // The tail holds a singular and a plural name per record, so it holds more names than
        // records. Fewer names than ids would mean the walk ran past the record area.
        if (strings < walked) { set.Clear(); note = "id walk " + walked + "; tail names " + strings + "; head u16 " + headCount; return set; }
        if (headCount != walked) note = "head u16 " + headCount + " is not the count; id walk " + walked + ", tail names " + strings;
        else note = "head u16 " + headCount + " equals the id walk; tail names " + strings;
        return set;
    }
}
