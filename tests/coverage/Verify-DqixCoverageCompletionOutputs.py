#!/usr/bin/env python3
"""Independent verifier for the coverage-completion common-format exports.

Reads a TSV job list written by Invoke-DqixCoverageCompletionProof.ps1 and checks
every exported CSV, JSON, TXT, OBJ, PNG, font sheet and glTF scene with Python's
standard library (csv, json, struct, zlib, math, hashlib). Writes a TSV result
(id, status, detail) and exits non-zero if any job failed.
"""
import csv
import hashlib
import json
import math
import os
import struct
import sys
import zlib
import re

PNG_SIG = b'\x89PNG\r\n\x1a\n'


def sha256(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def check_png(path, want_w=None, want_h=None):
    with open(path, 'rb') as f:
        data = f.read()
    if len(data) < 33 or data[:8] != PNG_SIG:
        raise ValueError('bad PNG signature')
    pos = 8
    width = height = None
    bit_depth = color_type = None
    idat = []
    seen_iend = False
    while pos + 8 <= len(data):
        length = struct.unpack('>I', data[pos:pos + 4])[0]
        ctype = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + length]
        crc = struct.unpack('>I', data[pos + 8 + length:pos + 12 + length])[0]
        if zlib.crc32(ctype + body) & 0xffffffff != crc:
            raise ValueError('bad PNG chunk CRC for ' + ctype.decode('latin1'))
        if ctype == b'IHDR':
            width, height, bit_depth, color_type = struct.unpack('>IIBB', body[:10])
        elif ctype == b'IDAT':
            idat.append(body)
        elif ctype == b'IEND':
            seen_iend = True
            break
        pos += 12 + length
    if not seen_iend or width is None or height is None or not idat:
        raise ValueError('PNG lacks IHDR/IDAT/IEND')
    if bit_depth != 8 or color_type not in (2, 6):
        raise ValueError('unexpected PNG depth/color type %s/%s' % (bit_depth, color_type))
    if want_w is not None and width != want_w:
        raise ValueError('PNG width %d, expected %d' % (width, want_w))
    if want_h is not None and height != want_h:
        raise ValueError('PNG height %d, expected %d' % (height, want_h))
    channels = 4 if color_type == 6 else 3
    raw = zlib.decompress(b''.join(idat))
    if len(raw) != height * (1 + width * channels):
        raise ValueError('PNG decompressed length %d, expected %d' % (len(raw), height * (1 + width * channels)))
    return {'width': width, 'height': height, 'bytes': len(data), 'sha256': hashlib.sha256(data).hexdigest()}


def check_csv(path, expected_rows, expected_cols):
    with open(path, 'r', encoding='utf-8-sig', newline='') as f:
        reader = csv.reader(f)
        rows = list(reader)
    if not rows:
        raise ValueError('CSV is empty')
    header = rows[0]
    if expected_cols and len(header) != expected_cols:
        raise ValueError('CSV columns %d, expected %d' % (len(header), expected_cols))
    data = rows[1:]
    if expected_rows is not None and len(data) != expected_rows:
        raise ValueError('CSV rows %d, expected %d' % (len(data), expected_rows))
    for i, row in enumerate(data):
        if len(row) != len(header):
            raise ValueError('CSV row %d has %d cells, expected %d' % (i, len(row), len(header)))
    return {'rows': len(data), 'columns': len(header), 'bytes': os.path.getsize(path), 'sha256': sha256(path)}


def check_json(path, kind, expected_rows):
    with open(path, 'r', encoding='utf-8-sig') as f:
        doc = json.load(f)
    if kind == 'event':
        if doc.get('Schema') != 'dqix-event-script-v1':
            raise ValueError('event JSON Schema ' + str(doc.get('Schema')))
        items = doc.get('Code')
    elif kind == 'script':
        if doc.get('Schema') != 'dqix-script-table-v1':
            raise ValueError('script JSON Schema ' + str(doc.get('Schema')))
        items = doc.get('Instructions')
    elif kind == 'bact':
        if doc.get('Schema') != 'dqix-battle-action-v1':
            raise ValueError('battle-action JSON Schema ' + str(doc.get('Schema')))
        items = doc.get('Records')
    elif kind == 'dat':
        if doc.get('Schema') != 'dqix-script-dat-v1':
            raise ValueError('script DAT JSON Schema ' + str(doc.get('Schema')))
        items = doc.get('Rows')
    elif kind == 'bin':
        if doc.get('Schema') != 'dqix-loose-bin-v1':
            raise ValueError('loose BIN JSON Schema ' + str(doc.get('Schema')))
        items = doc.get('Rows')
    else:
        raise ValueError('unknown JSON kind ' + kind)
    if not isinstance(items, list):
        raise ValueError('JSON items are not a list')
    if expected_rows is not None and len(items) != expected_rows:
        raise ValueError('JSON items %d, expected %d' % (len(items), expected_rows))
    return {'rows': len(items), 'bytes': os.path.getsize(path), 'sha256': sha256(path)}


def check_text(path, kind, expected_rows):
    with open(path, 'r', encoding='utf-8-sig') as f:
        text = f.read()
    if not text.startswith('# DQIX'):
        raise ValueError('text file lacks the DQIX header line')
    count = len(re.findall(r'(?m)^#\d+ ', text))
    if expected_rows is not None and count != expected_rows:
        raise ValueError('text instruction lines %d, expected %d' % (count, expected_rows))
    return {'rows': count, 'bytes': os.path.getsize(path), 'sha256': sha256(path)}


def check_obj(path, expected_triangles):
    vertices = []
    faces = []
    with open(path, 'r', encoding='utf-8-sig') as f:
        for line in f:
            if line.startswith('v '):
                p = line.split()
                if len(p) != 4:
                    raise ValueError('OBJ vertex line malformed: ' + line.strip())
                vals = [float(p[1]), float(p[2]), float(p[3])]
                if not all(math.isfinite(v) for v in vals):
                    raise ValueError('OBJ vertex is not finite')
                vertices.append(vals)
            elif line.startswith('f '):
                p = line.split()
                if len(p) != 4:
                    raise ValueError('OBJ face is not a triangle: ' + line.strip())
                faces.append([int(p[1]), int(p[2]), int(p[3])])
    if expected_triangles is not None:
        if len(vertices) != expected_triangles * 3:
            raise ValueError('OBJ vertices %d, expected %d' % (len(vertices), expected_triangles * 3))
        if len(faces) != expected_triangles:
            raise ValueError('OBJ faces %d, expected %d' % (len(faces), expected_triangles))
    for face in faces:
        for idx in face:
            if idx < 1 or idx > len(vertices):
                raise ValueError('OBJ face index %d outside 1..%d' % (idx, len(vertices)))
    return {'rows': len(faces), 'vertices': len(vertices), 'bytes': os.path.getsize(path), 'sha256': sha256(path)}


def check_gltf(path):
    base = os.path.dirname(path)
    with open(path, 'r', encoding='utf-8-sig') as f:
        doc = json.load(f)
    asset = doc.get('asset') or {}
    version = str(asset.get('version', ''))
    if not version.startswith('2.'):
        raise ValueError('glTF asset.version ' + version)
    buffers = doc.get('buffers') or []
    if not buffers:
        raise ValueError('glTF has no buffers')
    for buf in buffers:
        uri = buf.get('uri', '')
        if not uri or uri.startswith('data:') or '://' in uri:
            raise ValueError('glTF buffer uri is not a local file: ' + uri)
        target = os.path.normpath(os.path.join(base, uri.replace('/', os.sep)))
        if not target.startswith(os.path.normpath(base) + os.sep) or not os.path.isfile(target):
            raise ValueError('glTF buffer file missing: ' + uri)
        if os.path.getsize(target) != int(buf.get('byteLength', -1)):
            raise ValueError('glTF buffer byteLength differs from file size: ' + uri)
    for img in (doc.get('images') or []):
        uri = img.get('uri', '')
        if not uri or uri.startswith('data:') or '://' in uri:
            raise ValueError('glTF image uri is not a local file: ' + uri)
        target = os.path.normpath(os.path.join(base, uri.replace('/', os.sep)))
        if not target.startswith(os.path.normpath(base) + os.sep) or not os.path.isfile(target):
            raise ValueError('glTF image file missing: ' + uri)
    nodes = doc.get('nodes') or []
    if not nodes:
        raise ValueError('glTF has no nodes')
    return {
        'nodes': len(nodes), 'meshes': len(doc.get('meshes') or []),
        'materials': len(doc.get('materials') or []), 'images': len(doc.get('images') or []),
        'bytes': os.path.getsize(path), 'sha256': sha256(path)
    }


def check_fontbank(folder, bank, expected_glyphs):
    receipt_path = os.path.join(folder, 'verification.json')
    sheet_path = os.path.join(folder, 'sheet-' + bank + '.png')
    glyphs_path = os.path.join(folder, 'glyphs.json')
    for p in (receipt_path, sheet_path, glyphs_path):
        if not os.path.isfile(p):
            raise ValueError('font sheet file missing: ' + os.path.basename(p))
    with open(receipt_path, 'r', encoding='utf-8-sig') as f:
        receipt = json.load(f)
    if receipt.get('Status') != 'verified-native-bitmap-glyphs':
        raise ValueError('font receipt status ' + str(receipt.get('Status')))
    pngs = int(receipt.get('GlyphPngs', 0))
    if pngs <= 0 or pngs > expected_glyphs:
        raise ValueError('font glyph PNG count %d outside 1..%d' % (pngs, expected_glyphs))
    with open(glyphs_path, 'r', encoding='utf-8-sig') as f:
        glyph_doc = json.load(f)
    if not isinstance(glyph_doc, dict):
        raise ValueError('glyphs.json is not an object')
    sheet = check_png(sheet_path, int(receipt.get('SheetWidthBits', 0)), int(receipt.get('CellHeight', 0)))
    glyph_files = sorted(n for n in os.listdir(folder) if n.startswith(bank + '-') and n.lower().endswith('.png'))
    if len(glyph_files) != pngs:
        raise ValueError('font glyph PNG files %d, receipt says %d' % (len(glyph_files), pngs))
    for name in glyph_files:
        check_png(os.path.join(folder, name))
    return {'rows': pngs, 'width': sheet['width'], 'height': sheet['height'],
            'bytes': sheet['bytes'], 'sha256': sha256(sheet_path)}


def check_png_mes(path, want_w, want_h, expected_glyphs):
    info = check_png(path, want_w, want_h)
    if expected_glyphs <= 0:
        raise ValueError('MES sheet with no glyphs cannot pass')
    return info


def main():
    if len(sys.argv) != 3:
        print('usage: Verify-DqixCoverageCompletionOutputs.py <jobs.tsv> <results.tsv>')
        return 2
    jobs_path, results_path = sys.argv[1], sys.argv[2]
    results = []
    errors = []
    total = 0
    passed = 0
    with open(jobs_path, 'r', encoding='utf-8-sig', newline='') as f:
        reader = csv.DictReader(f, delimiter='\t')
        for job in reader:
            total += 1
            jid = job['id']
            kind = job['kind']
            path = job['path']
            expected = job.get('expected', '')
            extra = job.get('extra', '')
            status = 'fail'
            detail = {}
            try:
                if not path or not os.path.exists(path):
                    raise ValueError('output missing: ' + path)
                if kind == 'csv':
                    detail = check_csv(path, int(expected), int(extra) if extra else 0)
                elif kind.startswith('json:'):
                    detail = check_json(path, kind.split(':', 1)[1], int(expected))
                elif kind.startswith('text:'):
                    detail = check_text(path, kind.split(':', 1)[1], int(expected))
                elif kind == 'obj':
                    detail = check_obj(path, int(expected))
                elif kind == 'gltf':
                    detail = check_gltf(path)
                elif kind == 'png:mes':
                    parts = dict(p.split('=') for p in extra.split(';') if '=' in p)
                    detail = check_png_mes(path, int(parts['w']), int(parts['h']), int(parts.get('glyphs', expected)))
                elif kind == 'fontbank':
                    parts = dict(p.split('=') for p in extra.split(';') if '=' in p)
                    detail = check_fontbank(path, parts['bank'], int(expected))
                else:
                    raise ValueError('unknown job kind ' + kind)
                status = 'pass'
                passed += 1
            except Exception as exc:  # noqa: BLE001 - report every failure in the result table
                errors.append('%s (%s): %s' % (jid, kind, exc))
            results.append((jid, status, json.dumps(detail, sort_keys=True)))
    with open(results_path, 'w', encoding='utf-8', newline='') as f:
        for row in results:
            f.write('\t'.join(row) + '\n')
    print('python common-format verifier: %d pass, %d fail of %d' % (passed, len(errors), total))
    for err in errors[:40]:
        print('VERIFY FAIL ' + err, file=sys.stderr)
    return 1 if errors else 0


if __name__ == '__main__':
    sys.exit(main())
