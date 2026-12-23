#!/usr/bin/env python3
"""Independent verifier for the sound common-format export proof.

Reads a JSON plan written by Invoke-DqixSoundCommonFormatProof.ps1 and checks every
output with tools outside the app: csv/json in the standard library, wave in the
standard library, and the third-party mido library for Standard MIDI Files. It writes
a JSON result and exits non-zero if any check fails.
"""
import argparse
import csv
import hashlib
import importlib
import importlib.metadata
import json
import os
import sys
import wave


def sha256(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def check_beff(entry, errors):
    where = 'beff ' + entry['id']
    rows_expected = int(entry['rows'])
    try:
        with open(entry['csv'], 'r', encoding='utf-8-sig', newline='') as f:
            rows = list(csv.reader(f))
        header = rows[0] if rows else []
        if header != ['Section', 'Track', 'Index', 'Frame', 'Value', 'Detail']:
            errors.append(where + ': CSV header is ' + repr(header))
        body = rows[1:]
        if len(body) != rows_expected:
            errors.append(where + ': CSV row count %d != %d' % (len(body), rows_expected))
        with open(entry['json'], 'r', encoding='utf-8-sig') as f:
            doc = json.load(f)
        if doc.get('Schema') != 'dqix-beff-table-v1':
            errors.append(where + ': JSON schema is ' + repr(doc.get('Schema')))
        fields = doc.get('Fields') or []
        types = {x.get('Name'): x.get('Type') for x in fields}
        if types.get('Track') != 'integer?' or types.get('Index') != 'integer?' or types.get('Frame') != 'integer?':
            errors.append(where + ': JSON integer field types are wrong: ' + repr(types))
        jrows = doc.get('Rows') or []
        if len(jrows) != rows_expected:
            errors.append(where + ': JSON row count %d != %d' % (len(jrows), rows_expected))
        if len(jrows) == len(body):
            for i, (cr, jr) in enumerate(zip(body, jrows)):
                if len(cr) != 6:
                    errors.append(where + ': CSV row %d has %d cells' % (i, len(cr)))
                    continue
                if not isinstance(jr.get('Section'), str) or not isinstance(jr.get('Value'), str) or not isinstance(jr.get('Detail'), str):
                    errors.append(where + ': JSON row %d text fields are not strings' % i)
                for key, idx, ctype in (('Track', 1, int), ('Index', 2, int), ('Frame', 3, int)):
                    cv = cr[idx]
                    jv = jr.get(key)
                    if cv == '-':
                        if jv is not None:
                            errors.append(where + ': JSON row %d %s is not null' % (i, key))
                    else:
                        try:
                            expected = ctype(cv)
                        except ValueError:
                            errors.append(where + ': CSV row %d %s is not an integer: %r' % (i, key, cv))
                            continue
                        if type(jv) is not int or jv != expected:
                            errors.append(where + ': JSON row %d %s %r != CSV %r' % (i, key, jv, cv))
                if jr.get('Section') != cr[0] or jr.get('Value') != cr[4] or jr.get('Detail') != cr[5]:
                    errors.append(where + ': JSON row %d text differs from CSV' % i)
        raw_sha = sha256(entry['raw'])
        if raw_sha != entry['source_sha256'].lower():
            errors.append(where + ': raw SHA-256 differs from source')
        if os.path.getsize(entry['raw']) != int(entry['source_bytes']):
            errors.append(where + ': raw byte size differs from source')
        return {
            'rows': len(body),
            'csv_bytes': os.path.getsize(entry['csv']),
            'json_bytes': os.path.getsize(entry['json']),
            'raw_bytes': os.path.getsize(entry['raw']),
            'csv_sha256': sha256(entry['csv']),
            'json_sha256': sha256(entry['json']),
            'raw_sha256': raw_sha,
        }
    except Exception as exc:
        errors.append(where + ': ' + str(exc))
        return None


def check_sadl(entry, errors):
    where = 'sadl ' + entry['id']
    try:
        raw_sha = sha256(entry['raw'])
        if raw_sha != entry['source_sha256'].lower():
            errors.append(where + ': raw SHA-256 differs from source')
        if os.path.getsize(entry['raw']) != int(entry['source_bytes']):
            errors.append(where + ': raw byte size differs from source')
        if entry['status'] == 'refused':
            if os.path.exists(entry['csv']) or os.path.exists(entry['json']):
                errors.append(where + ': refused row wrote CSV or JSON')
            return {
                'status': 'refused',
                'reason': entry.get('reason', ''),
                'rows': 0,
                'raw_bytes': os.path.getsize(entry['raw']),
                'raw_sha256': raw_sha,
            }
        rows_expected = int(entry['rows'])
        with open(entry['csv'], 'r', encoding='utf-8-sig', newline='') as f:
            rows = list(csv.reader(f))
        header = rows[0] if rows else []
        if header != ['line', 'name', 'value', 'duplicate', 'occurrences']:
            errors.append(where + ': CSV header is ' + repr(header))
        body = rows[1:]
        if len(body) != rows_expected:
            errors.append(where + ': CSV row count %d != %d' % (len(body), rows_expected))
        with open(entry['json'], 'r', encoding='utf-8-sig') as f:
            doc = json.load(f)
        if doc.get('Schema') != 'dqix-sound-defines-v1':
            errors.append(where + ': JSON schema is ' + repr(doc.get('Schema')))
        jrows = doc.get('Rows') or []
        if len(jrows) != rows_expected:
            errors.append(where + ': JSON row count %d != %d' % (len(jrows), rows_expected))
        if len(jrows) == len(body):
            for i, (cr, jr) in enumerate(zip(body, jrows)):
                if len(cr) != 5:
                    errors.append(where + ': CSV row %d has %d cells' % (i, len(cr)))
                    continue
                try:
                    line = int(cr[0]); occ = int(cr[4])
                except ValueError:
                    errors.append(where + ': CSV row %d has a non-integer typed column: %r' % (i, cr))
                    continue
                if cr[3] not in ('true', 'false'):
                    errors.append(where + ': CSV row %d duplicate is not true/false: %r' % (i, cr[3]))
                dup = cr[3] == 'true'
                if type(jr.get('line')) is not int or jr.get('line') != line:
                    errors.append(where + ': JSON row %d line differs from CSV' % i)
                if type(jr.get('occurrences')) is not int or jr.get('occurrences') != occ:
                    errors.append(where + ': JSON row %d occurrences differs from CSV' % i)
                if type(jr.get('duplicate')) is not bool or jr.get('duplicate') != dup:
                    errors.append(where + ': JSON row %d duplicate differs from CSV' % i)
                if jr.get('name') != cr[1]:
                    errors.append(where + ': JSON row %d name differs from CSV' % i)
                jv = jr.get('value')
                if not (type(jv) is int or isinstance(jv, str)):
                    errors.append(where + ': JSON row %d value is not int or string' % i)
                elif str(jv) != cr[2]:
                    errors.append(where + ': JSON row %d value %r differs from CSV %r' % (i, jv, cr[2]))
                if dup and occ <= 1:
                    errors.append(where + ': CSV row %d duplicate true with occurrences %d' % (i, occ))
        return {
            'status': 'pass',
            'rows': len(body),
            'csv_bytes': os.path.getsize(entry['csv']),
            'json_bytes': os.path.getsize(entry['json']),
            'raw_bytes': os.path.getsize(entry['raw']),
            'csv_sha256': sha256(entry['csv']),
            'json_sha256': sha256(entry['json']),
            'raw_sha256': raw_sha,
        }
    except Exception as exc:
        errors.append(where + ': ' + str(exc))
        return None


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--plan', required=True)
    ap.add_argument('--result', required=True)
    ap.add_argument('--mido-dir', default='')
    args = ap.parse_args()
    if args.mido_dir:
        sys.path.insert(0, args.mido_dir)
    try:
        mido = importlib.import_module('mido')
    except Exception as exc:
        print('mido is required for the independent MIDI check: ' + str(exc), file=sys.stderr)
        return 2
    try:
        mido_version = importlib.metadata.version('mido')
    except Exception:
        mido_version = getattr(mido, '__version__', 'installed')

    with open(args.plan, 'r', encoding='utf-8-sig') as f:
        plan = json.load(f)
    errors = []
    result = {
        'ok': False,
        'mido_version': mido_version,
        'beff': {'checked': 0, 'rows': 0, 'variants': {}},
        'sadl': {'checked': 0, 'passed': 0, 'refused': 0, 'rows': 0},
        'midi': {'checked': 0, 'notes': 0, 'tracks': 0, 'tempos': 0, 'control_messages': 0, 'anchor': None},
        'wav': {'checked': 0, 'frames': 0, 'duration_ms': 0.0, 'rates': [], 'channels': []},
        'raw_anchors': {'checked': 0},
        'errors': errors,
    }

    beff_results = {}
    for entry in plan.get('beff', []):
        r = check_beff(entry, errors)
        beff_results[entry['id']] = r
        if r is not None:
            result['beff']['checked'] += 1
            result['beff']['rows'] += r['rows']
            v = entry.get('variant', '?')
            result['beff']['variants'][v] = result['beff']['variants'].get(v, 0) + 1
    result['beff']['files'] = beff_results

    sadl_results = {}
    for entry in plan.get('sadl', []):
        r = check_sadl(entry, errors)
        sadl_results[entry['id']] = r
        if r is not None:
            result['sadl']['checked'] += 1
            if r['status'] == 'refused':
                result['sadl']['refused'] += 1
            else:
                result['sadl']['passed'] += 1
                result['sadl']['rows'] += r['rows']
    result['sadl']['files'] = sadl_results

    midi_results = {}
    anchor = None
    for entry in plan.get('midi', []):
        where = 'midi ' + entry['id']
        try:
            path = entry['path']
            if os.path.getsize(path) != int(entry['bytes']):
                errors.append(where + ': file byte size %d != %d' % (os.path.getsize(path), int(entry['bytes'])))
            if entry.get('compare_path'):
                if sha256(path) != sha256(entry['compare_path']):
                    errors.append(where + ': browser-row MIDI differs from the direct export')
            mf = mido.MidiFile(path, clip=False)
            if mf.type != 1:
                errors.append(where + ': MIDI type %r != 1' % (mf.type,))
            if mf.ticks_per_beat != 96:
                errors.append(where + ': ticks_per_beat %r != 96' % (mf.ticks_per_beat,))
            tracks = len(mf.tracks)
            notes = 0
            tempos = 0
            controls = 0
            for track in mf.tracks:
                for msg in track:
                    if msg.type == 'note_on' and msg.velocity > 0:
                        notes += 1
                    elif msg.type == 'set_tempo':
                        tempos += 1
                    elif msg.type in ('control_change', 'pitchwheel', 'sysex'):
                        controls += 1
            if tracks != int(entry['tracks']):
                errors.append(where + ': tracks %d != %d' % (tracks, int(entry['tracks'])))
            if notes != int(entry['notes']):
                errors.append(where + ': notes %d != %d' % (notes, int(entry['notes'])))
            if tempos != int(entry['tempos']):
                errors.append(where + ': tempo events %d != %d' % (tempos, int(entry['tempos'])))
            if controls != int(entry['control_messages']):
                errors.append(where + ': control messages %d != %d' % (controls, int(entry['control_messages'])))
            midi_results[entry['id']] = {'tracks': tracks, 'notes': notes, 'tempos': tempos, 'controls': controls}
            if entry['id'] == 'ui-anchor' or entry['id'] == 'bgm-seq-1':
                item = {'id': entry['id'], 'type': mf.type, 'tracks': tracks, 'notes': notes, 'tempos': tempos, 'controls': controls}
                if anchor is None or entry['id'] == 'bgm-seq-1':
                    anchor = item
        except Exception as exc:
            errors.append(where + ': ' + str(exc))
        result['midi']['checked'] += 1
        result['midi']['notes'] += int(entry['notes'])
        result['midi']['tracks'] += int(entry['tracks'])
        result['midi']['tempos'] += int(entry['tempos'])
        result['midi']['control_messages'] += int(entry['control_messages'])
    result['midi']['anchor'] = anchor
    result['midi']['files'] = midi_results

    wav_rates = set()
    wav_channels = set()
    wav_results = {}
    for entry in plan.get('wav', []):
        where = 'wav ' + entry['id']
        try:
            with wave.open(entry['path'], 'rb') as w:
                channels = w.getnchannels()
                width = w.getsampwidth()
                rate = w.getframerate()
                frames = w.getnframes()
                comp = w.getcomptype()
                data = w.readframes(frames)
            if comp != 'NONE':
                errors.append(where + ': compression %r != NONE' % (comp,))
            if width != 2:
                errors.append(where + ': sample width %d != 2 bytes (PCM 16-bit)' % width)
            if channels != int(entry['channels']):
                errors.append(where + ': channels %d != %d' % (channels, int(entry['channels'])))
            if rate != int(entry['rate']):
                errors.append(where + ': rate %d != %d' % (rate, int(entry['rate'])))
            if frames != int(entry['frames']):
                errors.append(where + ': frames %d != %d' % (frames, int(entry['frames'])))
            if len(data) != frames * channels * 2:
                errors.append(where + ': data length %d != frames*channels*2' % len(data))
            duration_ms = frames * 1000.0 / rate if rate else 0.0
            wav_results[entry['id']] = {'channels': channels, 'rate': rate, 'frames': frames, 'duration_ms': duration_ms, 'bytes': os.path.getsize(entry['path'])}
            wav_rates.add(rate)
            wav_channels.add(channels)
            result['wav']['checked'] += 1
            result['wav']['frames'] += frames
            result['wav']['duration_ms'] += duration_ms
        except Exception as exc:
            errors.append(where + ': ' + str(exc))
    result['wav']['rates'] = sorted(wav_rates)
    result['wav']['channels'] = sorted(wav_channels)
    result['wav']['files'] = wav_results

    for entry in plan.get('raw_anchors', []):
        where = 'raw anchor ' + entry['id']
        try:
            if sha256(entry['path']) != entry['expected_sha256'].lower():
                errors.append(where + ': SHA-256 differs from the selected stored bytes')
            if os.path.getsize(entry['path']) != int(entry['bytes']):
                errors.append(where + ': byte size differs from the selected stored bytes')
            result['raw_anchors']['checked'] += 1
        except Exception as exc:
            errors.append(where + ': ' + str(exc))

    result['ok'] = len(errors) == 0
    with open(args.result, 'w', encoding='utf-8') as f:
        json.dump(result, f, indent=2)
    print('independent verifier: ok=%s beff=%d rows=%d midi=%d notes=%d wav=%d frames=%d errors=%d' % (
        result['ok'], result['beff']['checked'], result['beff']['rows'], result['midi']['checked'],
        result['midi']['notes'], result['wav']['checked'], result['wav']['frames'], len(errors)))
    if errors:
        for line in errors[:20]:
            print('FAIL:', line, file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
