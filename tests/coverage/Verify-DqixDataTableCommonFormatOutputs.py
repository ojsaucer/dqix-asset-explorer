#!/usr/bin/env python3
"""Independent verifier for the data-table common-format export proof.

Reads the JSON plan written by Invoke-DqixDataTableCommonFormatProof.ps1 and checks
every CSV and JSON output with Python's standard csv and json readers. Refused rows
must have written no CSV or JSON and must carry a non-empty exact reason.
Writes a JSON result and exits non-zero if any check fails.
"""
import argparse
import csv
import hashlib
import json
import os
import sys


def sha256(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


REFUSAL_PATTERNS = {
    'itemdt': 'references disagree',
    'itemdt_def': 'itemdt_def layout raw',
    'itemdt_b': 'holds 180 names for 183 entries',
    'enchab': 'no stride 2..64 closes',
    'mons_info2': 'text starts 32,301',
    'verinfo': 'count 27/text size 0',
}


def check_pass(entry, errors):
    where = 'data-table ' + entry['id'] + ' (' + entry['original_path'] + ')'
    rows_expected = int(entry['rows'])
    columns_expected = int(entry['columns'])
    names = list(entry.get('column_names') or [])
    result = {
        'rows': 0, 'columns': 0, 'csv_bytes': 0, 'csv_sha256': '',
        'json_bytes': 0, 'json_sha256': '', 'sample_cell': '', 'check': 'fail',
    }
    try:
        if not os.path.isfile(entry['csv']):
            errors.append(where + ': CSV file is missing')
            return result
        if not os.path.isfile(entry['json']):
            errors.append(where + ': JSON file is missing')
            return result
        with open(entry['csv'], 'rb') as f:
            head = f.read(3)
        if head == b'\xef\xbb\xbf':
            errors.append(where + ': CSV starts with a UTF-8 BOM')
        with open(entry['csv'], 'r', encoding='utf-8', newline='') as f:
            csv_rows = list(csv.reader(f))
        header = csv_rows[0] if csv_rows else []
        body = csv_rows[1:]
        if len(header) != columns_expected:
            errors.append(where + ': CSV header has %d column(s), expected %d' % (len(header), columns_expected))
        if names and header != names:
            errors.append(where + ': CSV header differs from the reader columns: %r' % (header,))
        if len(body) != rows_expected:
            errors.append(where + ': CSV has %d data row(s), expected %d' % (len(body), rows_expected))
        for i, row in enumerate(body):
            if len(row) != len(header):
                errors.append(where + ': CSV row %d has %d cell(s), header has %d' % (i, len(row), len(header)))
                if i > 3:
                    break
        with open(entry['json'], 'r', encoding='utf-8-sig') as f:
            doc = json.load(f)
        if doc.get('Schema') != 'dqix-nat-data-table-v1':
            errors.append(where + ': JSON schema is ' + repr(doc.get('Schema')))
        if doc.get('Family') != entry['family']:
            errors.append(where + ': JSON family is %r, expected %r' % (doc.get('Family'), entry['family']))
        if str(doc.get('SourceSHA256', '')).lower() != entry['source_sha256'].lower():
            errors.append(where + ': JSON SourceSHA256 differs from the decoded member SHA-256')
        jcols = list(doc.get('Columns') or [])
        if jcols != names:
            errors.append(where + ': JSON Columns differ from the reader columns')
        jrows = list(doc.get('Rows') or [])
        if len(jrows) != rows_expected:
            errors.append(where + ': JSON has %d row(s), expected %d' % (len(jrows), rows_expected))
        if len(jrows) == len(body):
            for i, (crow, jrow) in enumerate(zip(body, jrows)):
                if not isinstance(jrow, dict):
                    errors.append(where + ': JSON row %d is not an object' % i)
                    break
                if len(jrow) != len(names):
                    errors.append(where + ': JSON row %d has %d field(s), expected %d' % (i, len(jrow), len(names)))
                for c, name in enumerate(names):
                    if c >= len(crow):
                        continue
                    value = jrow.get(name)
                    if not isinstance(value, str):
                        errors.append(where + ': JSON row %d field %s is not a string' % (i, name))
                        break
                    if value != crow[c]:
                        errors.append(where + ': JSON row %d field %s %r != CSV %r' % (i, name, value, crow[c]))
                        break
                if len(errors) > 40:
                    break
        if body and len(header) > 1:
            result['sample_cell'] = body[0][1]
        result['rows'] = len(body)
        result['columns'] = len(header)
        result['csv_bytes'] = os.path.getsize(entry['csv'])
        result['csv_sha256'] = sha256(entry['csv'])
        result['json_bytes'] = os.path.getsize(entry['json'])
        result['json_sha256'] = sha256(entry['json'])
        result['check'] = 'pass'
    except Exception as exc:
        errors.append(where + ': ' + str(exc))
    return result


def check_refused(entry, errors):
    where = 'data-table ' + entry['id'] + ' (' + entry['original_path'] + ')'
    reason = entry.get('reason') or ''
    if not reason.strip():
        errors.append(where + ': refused row has no exact reason')
    pattern = REFUSAL_PATTERNS.get(entry['family'])
    if pattern and pattern not in reason:
        errors.append(where + ': refusal reason lacks %r: %r' % (pattern, reason))
    if entry.get('csv') and os.path.exists(entry['csv']):
        errors.append(where + ': refused row wrote a CSV file')
    if entry.get('json') and os.path.exists(entry['json']):
        errors.append(where + ': refused row wrote a JSON file')
    return {'status': 'refused', 'rows': 0, 'reason': reason, 'check': 'pass' if not errors else 'see-errors'}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--plan', required=True)
    parser.add_argument('--result', required=True)
    args = parser.parse_args()
    with open(args.plan, 'r', encoding='utf-8-sig') as f:
        plan = json.load(f)
    entries = list(plan.get('entries') or [])
    errors = []
    files = {}
    passed = 0
    refused = 0
    for entry in entries:
        if entry.get('status') == 'pass':
            r = check_pass(entry, errors)
            files[entry['id']] = r
            if r['check'] == 'pass':
                passed += 1
        else:
            before = len(errors)
            r = check_refused(entry, errors)
            files[entry['id']] = r
            if len(errors) == before:
                refused += 1
    if len(entries) != 60:
        errors.append('plan has %d entries, expected 60 open data-table rows' % len(entries))
    if passed != 46:
        errors.append('verified %d CSV/JSON passes, expected 46' % passed)
    if refused != 14:
        errors.append('verified %d named refusals, expected 14' % refused)
    result = {
        'ok': len(errors) == 0,
        'python_version': sys.version.split()[0],
        'entries': len(entries),
        'passed': passed,
        'refused': refused,
        'files': files,
        'errors': errors,
    }
    with open(args.result, 'w', encoding='utf-8') as f:
        json.dump(result, f, indent=1)
    print('python csv/json verifier: %d pass, %d refused, %d error(s)' % (passed, refused, len(errors)))
    for e in errors[:20]:
        print('  ' + e)
    return 0 if result['ok'] else 1


if __name__ == '__main__':
    sys.exit(main())
