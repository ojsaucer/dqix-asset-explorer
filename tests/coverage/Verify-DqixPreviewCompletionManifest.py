#!/usr/bin/env python3
"""Verifies the supplemental preview-completion manifest against the real inventory and baseline."""
import csv, hashlib, json, os, sys, collections

INVENTORY_SHA = '8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee'

def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()

def main():
    if len(sys.argv) != 4:
        print('usage: Verify-DqixPreviewCompletionManifest.py <manifest.csv> <inventory.json> <canonical-preview.csv>')
        return 2
    manifest, inv_path, canonical = sys.argv[1:4]
    inv = json.load(open(inv_path, encoding='utf-8-sig'))
    entries = inv['Entries'] if isinstance(inv, dict) else inv
    by_id = {str(r['ResourceId']): r for r in entries}
    canon_targets = {}
    with open(canonical, encoding='utf-8-sig', newline='') as f:
        for r in csv.DictReader(f):
            if r['family'].strip() == 'unreferenced':
                continue
            if r['status'].strip().lower() != 'pass':
                canon_targets[r['resource_id']] = r
    if len(canon_targets) != 13605:
        raise ValueError('canonical preview non-gap non-pass rows = %d, expected 13605' % len(canon_targets))
    base_header = ['resource_id','content_sha256','status','reason','original_path','family','viewer_target','scope','preview_kind','output_count','output_sha256','inventory_sha256','code_commit','exe_sha256','run_id','elapsed_ms']
    new_fields = ['output_path','pixel_state','non_background_pixels','image_width','image_height','preview_state','unit_kind','unit_id','child_resource_ids']
    expected_header = base_header + new_fields
    rows = []
    seen = set()
    with open(manifest, encoding='utf-8-sig', newline='') as f:
        reader = csv.DictReader(f)
        if reader.fieldnames not in (base_header, expected_header):
            raise ValueError('manifest header does not match expected preview manifest columns: %r' % (reader.fieldnames,))
        has_new_fields = reader.fieldnames == expected_header
        for r in reader:
            rid = r['resource_id']
            if rid in seen:
                raise ValueError('duplicate resource_id: ' + rid)
            seen.add(rid)
            if rid not in canon_targets:
                raise ValueError('row was not a canonical preview=no non-gap row: ' + rid)
            if rid not in by_id:
                raise ValueError('resource_id not in inventory: ' + rid)
            e = by_id[rid]
            if r['content_sha256'].lower() != str(e['SHA256']).lower():
                raise ValueError('content_sha256 mismatch for ' + rid)
            if r['original_path'] != str(e['OriginalPath']):
                raise ValueError('original_path mismatch for ' + rid)
            if r['family'] != str(e['ResourceCategory']):
                raise ValueError('family mismatch for ' + rid)
            if r['inventory_sha256'] != INVENTORY_SHA:
                raise ValueError('inventory_sha256 pin mismatch for ' + rid)
            if r['scope'] not in ('full_row', 'visible_geometry', 'partial', 'none'):
                raise ValueError('unknown proof scope %r for %s' % (r['scope'], rid))
            if r['scope'] == 'none' and r['preview_kind'] not in ('', 'model-geometry-intentionally-invisible'):
                raise ValueError('scope=none has unexpected preview_kind %r for %s' % (r['preview_kind'], rid))
            if r['scope'] == 'visible_geometry' and r['preview_kind'] != 'native-nsbmd-geometry-visible-flat-render':
                raise ValueError('scope=visible_geometry needs preview_kind native-nsbmd-geometry-visible-flat-render for ' + rid)
            if r['scope'] == 'partial' and r['preview_kind'] != 'bcfg-clip-name-table-partial':
                raise ValueError('scope=partial needs preview_kind bcfg-clip-name-table-partial for ' + rid)
            if len(r['code_commit']) < 7 or len(r['run_id']) == 0:
                raise ValueError('missing code_commit/run_id for ' + rid)
            st = r['status'].strip().lower()
            if has_new_fields:
                pixel_states = ('rendered','blank_transparent','blank_flat_colour','not_png')
                preview_states = ('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','blank_png','empty_geometry','reader_only','reader_partial','refused_named')
                if r['pixel_state'] not in pixel_states:
                    raise ValueError('unknown pixel_state %r for %s' % (r['pixel_state'], rid))
                if r['preview_state'] not in preview_states:
                    raise ValueError('unknown preview_state %r for %s' % (r['preview_state'], rid))
                for numeric_field in ('non_background_pixels', 'image_width', 'image_height'):
                    try:
                        if int(r[numeric_field]) < 0:
                            raise ValueError()
                    except ValueError:
                        raise ValueError('invalid %s %r for %s' % (numeric_field, r[numeric_field], rid))
                if st == 'pass' and r['preview_state'] in ('blank_png', 'empty_geometry', 'refused_named'):
                    raise ValueError('pass row has non-pass preview_state %r for %s' % (r['preview_state'], rid))
                if st == 'refused' and r['preview_state'] == 'blank_png' and r['pixel_state'] not in ('blank_transparent', 'blank_flat_colour'):
                    raise ValueError('blank_png refusal needs blank pixel_state for ' + rid)
            if st == 'pass':
                if r['scope'] == 'none':
                    raise ValueError('pass row has scope=none: ' + rid)
                if len(r['output_sha256']) != 64 or any(c not in '0123456789abcdef' for c in r['output_sha256'].lower()):
                    raise ValueError('pass row has no 64-hex output_sha256: ' + rid)
                try:
                    if int(r['output_count']) <= 0:
                        raise ValueError('pass row has output_count <= 0: ' + rid)
                except ValueError:
                    raise ValueError('pass row has invalid output_count: ' + rid)
                if r['reason'].strip():
                    raise ValueError('pass row has a refusal reason: ' + rid)
            elif st == 'refused':
                if not r['reason'].strip():
                    raise ValueError('refused row has no reason: ' + rid)
                if r['output_sha256'].strip():
                    raise ValueError('refused row has output_sha256: ' + rid)
            else:
                raise ValueError('unknown status %r for %s' % (st, rid))
            rows.append(r)
    if seen != set(canon_targets):
        missing = sorted(set(canon_targets) - seen)
        raise ValueError('manifest does not cover every target; missing %d, first=%s' % (len(missing), missing[:3]))
    counts = collections.Counter(r['status'] for r in rows)
    by_fam = collections.Counter((r['family'], r['format'] if 'format' in r else '', r['status'], r['preview_kind']) for r in rows)
    print('PASS preview completion manifest rows=%d pass=%d refused=%d' % (len(rows), counts['pass'], counts['refused']))
    print('manifest_sha256=' + sha256_file(manifest))
    for key in sorted(by_fam, key=lambda k: (k[0], k[1], k[2], k[3])):
        print('FAMILY %s|%s|%s|%s=%d' % (key[0], key[1], key[2], key[3], by_fam[key]))
    # Feasible non-model families proved by production readers must have the expected whole-inventory pass counts.
    expected = collections.Counter()
    for r in rows:
        if r['status'] != 'pass':
            continue
        expected[r['family']] += 1
    for fam, want in [('text', 1435), ('texture-member', 1548), ('rom-region', 1), ('package', 2)]:
        if expected[fam] != want:
            raise ValueError('expected %s pass=%d, got %d' % (fam, want, expected[fam]))
    if expected['unknown'] != 79:
        raise ValueError('expected unknown pass=79 (75 tdata + 4 game font), got %d' % expected['unknown'])
    if expected['model'] != 8662:
        raise ValueError('expected model pass=8662 (old 8665 less 3 renders with no visible pixels), got %d' % expected['model'])
    state_counts = collections.Counter(r['preview_state'] for r in rows if has_new_fields)
    if has_new_fields:
        if sum(1 for r in rows if not r['preview_state'].strip() or not r['pixel_state'].strip()):
            raise ValueError('every row needs a preview_state and pixel_state')
        if state_counts['blank_png'] != 7:
            raise ValueError('expected blank_png=7 (6 flat-colour + 1 transparent), got %d' % state_counts['blank_png'])
        if state_counts['rendered_textured'] != 0:
            raise ValueError('expected rendered_textured=0 without material binding evidence, got %d' % state_counts['rendered_textured'])
        if state_counts['empty_geometry'] != 160:
            raise ValueError('expected empty_geometry=160, got %d' % state_counts['empty_geometry'])
        if state_counts['geometry_only_flat_shaded'] != 8662:
            raise ValueError('expected geometry_only_flat_shaded=8662, got %d' % state_counts['geometry_only_flat_shaded'])
        blank_rows = [r for r in rows if r['preview_state'] == 'blank_png']
        if any(r['status'].strip().lower() != 'refused' or not r['reason'].startswith('blank PNG:') for r in blank_rows):
            raise ValueError('every blank_png row must be refused with a named blank PNG reason')
        if sum(1 for r in rows if r['pixel_state'] == 'blank_flat_colour') != 6 or sum(1 for r in rows if r['pixel_state'] == 'blank_transparent') != 1:
            raise ValueError('expected blank pixel states flat_colour=6 transparent=1')
        if sum(1 for r in rows if r['unit_kind'] == 'assembled_area') != 667:
            raise ValueError('expected 667 assembled_area map rows')
    scope_counts = collections.Counter(r['scope'] for r in rows if r['status'].strip().lower() == 'pass')
    if scope_counts['full_row'] != 2939:
        raise ValueError('expected full_row pass=2939, got %d' % scope_counts['full_row'])
    if scope_counts['visible_geometry'] != 8662:
        raise ValueError('expected visible_geometry pass=8662, got %d' % scope_counts['visible_geometry'])
    if scope_counts['partial'] != 126:
        raise ValueError('expected partial pass=126, got %d' % scope_counts['partial'])
    if scope_counts['none'] != 0:
        raise ValueError('expected no pass rows with scope none, got %d' % scope_counts['none'])
    refused_none = sum(1 for r in rows if r['status'].strip().lower() == 'refused' and r['scope'] == 'none')
    if refused_none != 160:
        raise ValueError('expected IntentionallyInvisibleRefused=160 (scope=none refusals), got %d' % refused_none)
    if counts['pass'] != 11727:
        raise ValueError('expected total pass=11727 (11721 - 7 blank PNG + 13 texture-member), got %d' % counts['pass'])
    if len(rows) - counts['pass'] != 1878:
        raise ValueError('expected total refused=1878 (1884 + 7 blank PNG - 13 texture-member), got %d' % (len(rows) - counts['pass']))
    print('COUNTS old pass=8665 refused=1881 -> new pass=%d refused=%d; VisibleGeometryPass=%d IntentionallyInvisibleRefused=%d; full_row_pass=%d partial_pass=%d' % (
        counts['pass'], len(rows) - counts['pass'], scope_counts['visible_geometry'], refused_none, scope_counts['full_row'], scope_counts['partial']))
    if has_new_fields:
        print('STATES preview_state=' + ' '.join('%s=%d' % (k, state_counts[k]) for k in sorted(state_counts)))
    print('PASS feasible family pass counts text=%d texture-member=%d unknown=%d rom-region=%d package=%d model=%d total_pass=%d' % (
        expected['text'], expected['texture-member'], expected['unknown'], expected['rom-region'], expected['package'], expected['model'], counts['pass']))
    return 0

if __name__ == '__main__':
    try:
        sys.exit(main())
    except Exception as exc:
        print('VERIFY FAIL: %s' % exc, file=sys.stderr)
        sys.exit(1)
