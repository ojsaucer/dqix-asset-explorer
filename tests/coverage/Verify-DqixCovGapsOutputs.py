#!/usr/bin/env python3
"""Independent standard-library reader checks for the 2026-12-25 coverage-gap exports."""
import argparse
import csv
import json
import struct
import sys
import zlib


def check_png(path):
    data = open(path, "rb").read()
    if len(data) < 33 or data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError("not a PNG signature")
    pos = 8
    width = height = None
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
            if width <= 0 or height <= 0:
                raise ValueError("PNG has zero dimension")
            if depth not in (1, 2, 4, 8, 16) or color > 6:
                raise ValueError("bad PNG IHDR fields")
        elif ctype == b"IDAT":
            idat.extend(payload)
        elif ctype == b"IEND":
            saw_iend = True
            break
        pos += 12 + length
    if width is None or not saw_iend or not idat:
        raise ValueError("PNG lacks IHDR/IDAT/IEND")
    raw = zlib.decompress(bytes(idat))
    if not raw:
        raise ValueError("PNG IDAT decompresses to zero bytes")
    return {"width": width, "height": height, "idat_bytes": len(idat), "raw_bytes": len(raw)}


def check_csv(path, min_rows):
    with open(path, "r", encoding="utf-8-sig", newline="") as handle:
        rows = list(csv.reader(handle))
    if len(rows) < min_rows:
        raise ValueError("CSV has %d rows, expected at least %d" % (len(rows), min_rows))
    if not rows or not rows[0]:
        raise ValueError("CSV has no header")
    return {"rows": len(rows), "columns": len(rows[0])}


def check_json(path, info):
    with open(path, "r", encoding="utf-8") as handle:
        obj = json.load(handle)
    if not isinstance(obj, dict):
        raise ValueError("JSON root is not an object")
    expect = info.get("expect")
    if expect == "text":
        if "strings" not in obj or not isinstance(obj["strings"], list):
            raise ValueError("text JSON lacks strings array")
        if not obj["strings"]:
            raise ValueError("text JSON has zero strings")
    elif expect == "nat":
        if obj.get("Kind") != "dqix-nat-string-table" or obj.get("Count") != info.get("count"):
            raise ValueError("NAT JSON count/kind mismatch")
        if len(obj.get("Strings", [])) != info.get("count"):
            raise ValueError("NAT JSON string count mismatch")
    elif expect == "mes":
        if obj.get("GlyphCount") != info.get("glyphs"):
            raise ValueError("MES JSON glyph count mismatch")
        if obj.get("GlyphCount", 0) <= 0:
            raise ValueError("MES JSON has zero glyphs")
    elif expect == "animation":
        if obj.get("kind") not in ("nsbta", "nsbtp", "nsbma", "nsbca"):
            raise ValueError("animation JSON kind is not native")
        if not isinstance(obj.get("channels"), list) or not obj["channels"]:
            raise ValueError("animation JSON has zero channels")
        frames = int(obj.get("frames", 0))
        if frames <= 0:
            raise ValueError("animation JSON has zero frames")
        if info.get("frames") is not None and frames != int(info["frames"]):
            raise ValueError("animation JSON frame count mismatch")
        if info.get("channels") is not None and len(obj["channels"]) != int(info["channels"]):
            raise ValueError("animation JSON channel count mismatch")
        for channel in obj["channels"]:
            values = channel.get("values")
            if not isinstance(values, list) or len(values) != frames:
                raise ValueError("animation channel does not hold one value per stored frame")
            if channel.get("unsupported") is True:
                raise ValueError("animation exported an undecoded channel as pass")
    elif expect == "screen-layer":
        if obj.get("LayerCount") != info.get("layers") or obj.get("MiddleCount") != info.get("middle"):
            raise ValueError("screen-layer JSON layer/middle counts mismatch")
        if len(obj.get("Layers", [])) != info.get("layers"):
            raise ValueError("screen-layer JSON Layers length mismatch")
        if len(obj.get("MiddleRecords", [])) != info.get("middle"):
            raise ValueError("screen-layer JSON MiddleRecords length mismatch")
    elif expect == "bcfg":
        if int(obj.get("ClipCount", 0)) != info.get("clips"):
            raise ValueError("BCFG JSON clip count mismatch")
        if not obj.get("Clips"):
            raise ValueError("BCFG JSON has zero clips")
    return {"kind": expect or "generic"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--plan", required=True)
    ap.add_argument("--result", required=True)
    args = ap.parse_args()
    failures = []
    files_checked = 0
    with open(args.plan, "r", encoding="utf-8") as handle:
        plan = json.load(handle)
    outputs = {}
    for entry in plan.get("entries", []):
        rid = entry.get("resource_id", "")
        try:
            for info in entry.get("files", []):
                path = info["path"]
                kind = info["kind"]
                if kind == "csv":
                    check_csv(path, int(info.get("min_rows", 1)))
                elif kind == "json":
                    check_json(path, info)
                elif kind == "txt":
                    lines = open(path, "r", encoding="utf-8-sig", errors="strict").read().splitlines()
                    if len(lines) < int(info.get("min_rows", 1)):
                        raise ValueError("TXT has %d lines, expected at least %d" % (len(lines), int(info.get("min_rows", 1))))
                elif kind == "png":
                    check_png(path)
                else:
                    raise ValueError("unknown output kind %r" % kind)
                files_checked += 1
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
    print("python csv/json/png/struct checks pass: %d files" % files_checked)
    return 0


if __name__ == "__main__":
    sys.exit(main())
