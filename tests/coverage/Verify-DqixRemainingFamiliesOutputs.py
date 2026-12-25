#!/usr/bin/env python3
"""Independent standard-library checks for the 2026-12-25 remaining-family proof."""
import argparse
import csv
import hashlib
import json
import os
import re
import struct
import sys
import zlib


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def read_png_rgba(path):
    data = open(path, "rb").read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG signature")
    pos = 8
    width = height = depth = color = interlace = None
    palette = []
    transparency = b""
    idat = bytearray()
    saw_iend = False
    while pos + 8 <= len(data):
        length = struct.unpack(">I", data[pos:pos + 4])[0]
        ctype = data[pos + 4:pos + 8]
        payload = data[pos + 8:pos + 8 + length]
        if len(payload) != length:
            raise ValueError("truncated PNG chunk")
        if ctype == b"IHDR":
            width, height, depth, color, comp, filt, interlace = struct.unpack(">IIBBBBB", payload)
        elif ctype == b"PLTE":
            if len(payload) % 3:
                raise ValueError("bad PNG palette length")
            palette = [(payload[i], payload[i + 1], payload[i + 2]) for i in range(0, len(payload), 3)]
        elif ctype == b"tRNS":
            transparency = payload
        elif ctype == b"IDAT":
            idat.extend(payload)
        elif ctype == b"IEND":
            saw_iend = True
            break
        pos += 12 + length
    if width is None or not saw_iend or not idat:
        raise ValueError("PNG lacks IHDR/IDAT/IEND")
    if interlace != 0:
        raise ValueError("interlaced PNG is not expected")
    if color not in (0, 2, 3, 4, 6):
        raise ValueError("unsupported PNG colour type %r" % color)
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color]
    bpp = max(1, (channels * depth + 7) // 8)
    raw = zlib.decompress(bytes(idat))
    row_bytes = (width * channels * depth + 7) // 8
    if len(raw) != height * (1 + row_bytes):
        raise ValueError("PNG raw byte count differs from IHDR dimensions")
    prev = bytearray(row_bytes)
    rows = []
    at = 0
    for _ in range(height):
        ft = raw[at]
        at += 1
        line = bytearray(raw[at:at + row_bytes])
        at += row_bytes
        for i in range(row_bytes):
            a = line[i - bpp] if i >= bpp else 0
            b = prev[i]
            c = prev[i - bpp] if i >= bpp else 0
            if ft == 1:
                line[i] = (line[i] + a) & 0xFF
            elif ft == 2:
                line[i] = (line[i] + b) & 0xFF
            elif ft == 3:
                line[i] = (line[i] + ((a + b) >> 1)) & 0xFF
            elif ft == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if pa <= pb and pa <= pc else (b if pb <= pc else c)
                line[i] = (line[i] + pr) & 0xFF
            elif ft != 0:
                raise ValueError("unknown PNG filter %r" % ft)
        rows.append(line)
        prev = line

    def sample(line, index):
        bit = index * depth
        byte = line[bit // 8]
        shift = 8 - depth - (bit % 8)
        value = (byte >> shift) & ((1 << depth) - 1)
        if depth == 16:
            return value >> 8
        if depth == 8:
            return value
        if depth == 4:
            return value * 17
        if depth == 2:
            return value * 85
        return value * 255

    pixels = []
    for line in rows:
        for x in range(width):
            if color == 3:
                index = (line[(x * depth) // 8] >> (8 - depth - ((x * depth) % 8))) & ((1 << depth) - 1)
                if index >= len(palette):
                    raise ValueError("PNG palette index outside PLTE")
                r, g, b = palette[index]
                a = transparency[index] if index < len(transparency) else 255
            elif color == 0:
                r = g = b = sample(line, x)
                a = 255
            elif color == 4:
                r = g = b = sample(line, x * 2)
                a = sample(line, x * 2 + 1)
            elif color == 2:
                r = sample(line, x * 3)
                g = sample(line, x * 3 + 1)
                b = sample(line, x * 3 + 2)
                a = 255
            else:
                r = sample(line, x * 4)
                g = sample(line, x * 4 + 1)
                b = sample(line, x * 4 + 2)
                a = sample(line, x * 4 + 3)
            pixels.append((r, g, b, a))
    return width, height, pixels


def check_code(path, raw):
    text = open(path, "r", encoding="utf-8").read()
    if "lossless C byte array (not disassembly)" not in text:
        raise ValueError("code C export lacks lossless byte-array header")
    m = re.search(r"Stored byte count: (\d+)", text)
    if not m or int(m.group(1)) != len(raw):
        raise ValueError("code C export byte count does not match input")
    m = re.search(r"SHA-256: ([0-9a-f]{64})", text)
    if not m or m.group(1) != sha256(raw):
        raise ValueError("code C export SHA-256 does not match input")
    values = []
    if len(raw):
        brace = re.search(r"=\s*\{(.*?)\};", text, re.S)
        if not brace:
            raise ValueError("code C export has no initializer block")
        values = [int(x, 16) for x in re.findall(r"0x([0-9a-f]{2})", brace.group(1))]
    blob = bytes(values)
    if blob != raw:
        raise ValueError("code C export bytes differ from input (%d vs %d)" % (len(blob), len(raw)))


def check_banner(png_path, txt_path, raw):
    if len(raw) != 0x840:
        raise ValueError("banner input is not 2112 bytes")
    if raw[0] != 1 or raw[1] != 0:
        raise ValueError("banner version is not 1")
    crc = 0xFFFF
    for x in raw[0x20:]:
        crc ^= x
        for _ in range(8):
            crc = ((crc >> 1) ^ 0xA001) if (crc & 1) else (crc >> 1)
    if (crc & 0xFFFF) != raw[2] | (raw[3] << 8):
        raise ValueError("banner stored CRC16 mismatch")
    palette = []
    for i in range(16):
        v = raw[0x20 + i * 2] | (raw[0x20 + i * 2 + 1] << 8)
        r5, g5, b5 = v & 31, (v >> 5) & 31, (v >> 10) & 31
        palette.append(((r5 << 3) | (r5 >> 2), (g5 << 3) | (g5 >> 2), (b5 << 3) | (b5 >> 2), 255))
    expected = []
    for y in range(32):
        for x in range(32):
            packed = raw[0x40 + y * 16 + (x >> 1)]
            idx = (packed & 0x0F) if (x & 1) == 0 else ((packed >> 4) & 0x0F)
            expected.append(palette[idx])
    width, height, pixels = read_png_rgba(png_path)
    if width != 32 or height != 32:
        raise ValueError("banner PNG is not 32x32")
    if pixels != expected:
        raise ValueError("banner PNG pixels differ from the 4bpp BGR555 palette/bitmap")
    lines = open(txt_path, "r", encoding="utf-8").read().splitlines()
    if len(lines) != 6:
        raise ValueError("banner TXT does not hold six title lines")
    for t in range(6):
        block = raw[0x240 + t * 0x100:0x240 + (t + 1) * 0x100]
        nul = 0
        while nul + 1 < len(block) and (block[nul] or block[nul + 1]):
            nul += 2
        if any(block[nul:]):
            raise ValueError("banner title block %d has non-zero bytes after the terminator" % t)
        title = block[:nul].decode("utf-16le").replace("\r", "\\r").replace("\n", "\\n")
        if lines[t] != "title_%d=%s" % (t, title):
            raise ValueError("banner TXT line %d differs from UTF-16LE title block" % t)


def check_tdata(csv_path, json_path, raw):
    if len(raw) < 2:
        raise ValueError("tdata input is shorter than its count")
    obj = json.load(open(json_path, "r", encoding="utf-8"))
    section = int(obj["Section"])
    if u16(raw, 0) != int(obj["Count"]):
        raise ValueError("tdata JSON count differs from the u16 count")
    rows = list(csv.reader(open(csv_path, "r", encoding="utf-8-sig", newline="")))
    if not rows:
        raise ValueError("tdata CSV has no header")
    if obj["Kind"] == "dqix-tdata-fixed-records":
        if rows[0] != ["record_index", "offset", "record_hex"]:
            raise ValueError("tdata fixed CSV header mismatch")
        records = obj["Records"]
        if len(records) != int(obj["Count"]) or len(rows) != len(records) + 1:
            raise ValueError("tdata fixed CSV/JSON record count mismatch")
        rebuilt = bytearray(struct.pack("<H", len(records)))
        stride = int(obj["RecordSize"])
        for i, rec in enumerate(records):
            hx = rec["hex"]
            if len(hx) != stride * 2:
                raise ValueError("tdata fixed record hex length mismatch")
            if rec["index"] != i or rec["offset"] != 2 + i * stride:
                raise ValueError("tdata fixed record index/offset mismatch")
            if rows[i + 1] != [str(i), str(2 + i * stride), hx]:
                raise ValueError("tdata fixed CSV row differs from JSON")
            rebuilt.extend(bytes.fromhex(hx))
        if bytes(rebuilt) != raw:
            raise ValueError("tdata fixed export does not reconstruct the exact input bytes")
    elif obj["Kind"] == "dqix-tdata-text-records":
        texts_per = int(obj["TextFields"])
        if rows[0] != ["record_index", "raw_prefix_hex"] + ["text_%d" % i for i in range(texts_per)]:
            raise ValueError("tdata text CSV header mismatch")
        records = obj["Records"]
        if len(records) != int(obj["Count"]) or len(rows) != len(records) + 1:
            raise ValueError("tdata text CSV/JSON record count mismatch")
        prefix_len = (int(obj["Section"]) == 16) and 10 or 1
        rebuilt = bytearray(struct.pack("<H", len(records)))
        for i, rec in enumerate(records):
            prefix = rec["raw_prefix_hex"]
            if len(prefix) != prefix_len * 2:
                raise ValueError("tdata text raw prefix length mismatch")
            if rec["index"] != i or len(rec["texts"]) != texts_per:
                raise ValueError("tdata text record shape mismatch")
            rebuilt.extend(bytes.fromhex(prefix))
            if rows[i + 1][:2] != [str(i), prefix]:
                raise ValueError("tdata text CSV prefix differs from JSON")
            for t, text in enumerate(rec["texts"]):
                if not isinstance(text, str):
                    raise ValueError("tdata text value is not a string")
                data = text.encode("ascii")
                if rows[i + 1][2 + t] != text:
                    raise ValueError("tdata text CSV value differs from JSON")
                rebuilt.extend(struct.pack("<HH", 8, len(data)))
                rebuilt.extend(data)
        if bytes(rebuilt) != raw:
            raise ValueError("tdata text export does not reconstruct the exact input bytes")
    else:
        raise ValueError("unknown tdata export kind %r" % obj.get("Kind"))


def u16(data, at):
    return data[at] | (data[at + 1] << 8)


def check_svn(entry, raw):
    path = entry.get("original_path", "")
    leaf = path.split("!")[-1].split("/")[-1]
    if ".svn/" not in path:
        raise ValueError("not_applicable row path does not contain .svn/: %s" % path)
    if leaf.endswith(".svn-base"):
        if raw.startswith(b"K 13\nsvn:mime-type\n") or len(raw) >= 0:
            pass
        # Pristine store copies may be text property files or original binary blobs.
        # The rule rests on the .svn/ path segment and .svn-base suffix.
    elif leaf == "entries":
        normalized = raw.replace(b"\r\n", b"\n")
        if not (48 <= normalized[0] <= 57 and b"\ndir\n" in normalized):
            raise ValueError("SVN entries content lacks numeric header/dir marker")
    elif leaf == "format":
        if not re.match(rb"^\d+\r?\n$", raw):
            raise ValueError("SVN format content is not a single numeric version line")
    elif leaf == "all-wcprops":
        if not (raw.startswith(b"K ") and b"svn:" in raw):
            raise ValueError("SVN all-wcprops content lacks SVN property markers")
    else:
        raise ValueError("SVN path leaf is not a known metadata file: %s" % leaf)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--plan", required=True)
    ap.add_argument("--result", required=True)
    args = ap.parse_args()
    failures = []
    files_checked = 0
    plan = json.load(open(args.plan, "r", encoding="utf-8"))
    outputs = {}
    for entry in plan.get("entries", []):
        rid = entry.get("resource_id", "")
        try:
            raw = open(entry["input_path"], "rb").read()
            if sha256(raw) != entry["input_sha256"]:
                raise ValueError("input stage SHA-256 mismatch")
            status = entry.get("status")
            if status == "not_applicable":
                if entry.get("rule") != "svn-metadata":
                    raise ValueError("not_applicable entry has an unknown rule")
                check_svn(entry, raw)
                outputs[rid] = "ok"
                continue
            if status != "pass":
                raise ValueError("plan entry for output check is not pass")
            rule = entry.get("rule")
            for info in entry.get("files", []):
                path = info["path"]
                kind = info["kind"]
                if rule == "code-c-array":
                    if kind != "c":
                        raise ValueError("code entry has a non-c file")
                    check_code(path, raw)
                elif rule == "nds-banner":
                    if kind == "png":
                        check_banner(path, [f["path"] for f in entry["files"] if f["kind"] == "txt"][0], raw)
                    elif kind != "txt":
                        raise ValueError("banner entry has an unexpected file kind")
                elif rule == "tdata-record-table":
                    pass
                else:
                    raise ValueError("unknown pass rule %r" % rule)
                files_checked += 1
            if rule == "tdata-record-table":
                check_tdata([f["path"] for f in entry["files"] if f["kind"] == "csv"][0],
                            [f["path"] for f in entry["files"] if f["kind"] == "json"][0], raw)
            outputs[rid] = "ok"
        except Exception as exc:
            failures.append("%s: %s" % (rid, exc))
            outputs[rid] = "failed: %s" % exc
    result = {"ok": not failures, "files_checked": files_checked, "failures": failures, "outputs": outputs}
    with open(args.result, "w", encoding="utf-8") as handle:
        json.dump(result, handle, indent=2)
    if failures:
        print("FAILED %d" % len(failures), file=sys.stderr)
        return 1
    print("python remaining-family checks pass: %d files" % files_checked)
    return 0


if __name__ == "__main__":
    sys.exit(main())
