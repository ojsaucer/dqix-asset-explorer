"""Agent 4 independent check of Agent 1's equipment and item semantic index (generator 1.2).

Reads the release-generated index (1.2), the raw itemname/archive data on the prepared
workspace, and the universal inventory. It does not read Agent 1's code or docs for the
expected values: every count is recomputed from the index and raw tables.

Usage: py tests/agent4/Verify-Agent4EquipmentItemIndex.py <indexDir> <workspace> <inventory.json>
"""
import hashlib
import json
import os
import stat
import struct
import sys

checks = 0
passes = 0
fails = []


def check(ok, name, detail=""):
    global checks, passes
    checks += 1
    if ok:
        passes += 1
        print("PASS %s%s" % (name, (" | " + detail) if detail else ""))
    else:
        fails.append(name + (" | " + detail if detail else ""))
        print("FAIL %s%s" % (name, (" | " + detail) if detail else ""))
    return ok


def u16(b, o):
    return struct.unpack_from("<H", b, o)[0]


def u32(b, o):
    return struct.unpack_from("<I", b, o)[0]


def decode(buf):
    prefix = u32(buf, 0)
    method = prefix & 7
    length = prefix >> 3
    out = bytearray(length)
    src = 4
    tgt = 0
    if method == 0:
        out[:] = buf[src:src + length]
    elif method == 1:
        while tgt < length:
            flags = buf[src]
            src += 1
            for bit in range(7, -1, -1):
                if tgt >= length:
                    break
                if (flags & (1 << bit)) == 0:
                    out[tgt] = buf[src]
                    src += 1
                    tgt += 1
                else:
                    first = buf[src]
                    second = buf[src + 1]
                    src += 2
                    count = (first >> 4) + 3
                    dist = ((first & 15) << 8 | second) + 1
                    for _ in range(count):
                        out[tgt] = out[tgt - dist]
                        tgt += 1
    elif method in (2, 3):
        tree_start = src
        tree_len = (buf[src] + 1) * 2
        src += tree_len
        node = 1
        avail = 0
        bits = 0
        nibble = 0
        while tgt < length:
            if avail == 0:
                bits = u32(buf, src)
                src += 4
                avail = 32
            branch = bits >> 31
            bits = (bits << 1) & 0xFFFFFFFF
            avail -= 1
            desc = buf[tree_start + node]
            child = (node & ~1) + ((desc & 63) + 1) * 2 + branch
            if (desc & (128 if branch == 0 else 64)) == 0:
                node = child
                continue
            value = buf[tree_start + child]
            node = 1
            if method == 3:
                out[tgt] = value
                tgt += 1
            else:
                if nibble == 0:
                    out[tgt] = value
                    nibble = 1
                else:
                    out[tgt] |= value << 4
                    tgt += 1
                    nibble = 0
    else:
        while tgt < length:
            control = buf[src]
            src += 1
            count = (control & 127) + (1 if (control & 128) == 0 else 3)
            if (control & 128) == 0:
                out[tgt:tgt + count] = buf[src:src + count]
                src += count
                tgt += count
            else:
                value = buf[src]
                src += 1
                for _ in range(count):
                    out[tgt] = value
                    tgt += 1
    return bytes(out)


def gpc_read(path):
    b = open(path, "rb").read()
    sig = b[:4].decode("ascii")
    assert sig in ("GPC1", "GPC2"), sig
    count = u16(b, 4) & 4095
    table_off = u16(b, 6) * 4
    names_off = u16(b, 8) * 4
    data_off = u16(b, 10) * 4
    flags = u32(b, 16)
    if sig == "GPC2":
        table = decode(b[table_off:names_off])
        names = decode(b[names_off:data_off])
    else:
        table = b[table_off:names_off]
        names = b[names_off:data_off]
    assert len(table) == count * 12, (len(table), count)
    members = []
    for i in range(count):
        crc = u32(table, i * 12)
        off = data_off + (u32(table, i * 12 + 4) & 0xFFFFFF) * 4
        slen = u32(table, i * 12 + 8) & 0xFFFFFF
        members.append({"index": i, "crc": crc, "offset": off, "stored": slen})
    members.sort(key=lambda m: m["offset"])
    pos = 0
    for m in members:
        end = names.index(0, pos)
        m["name"] = names[pos:end].decode("cp932")
        pos = end + 1
    members.sort(key=lambda m: m["index"])
    uncompressed = sig == "GPC1" or (flags & 0x10000000) != 0
    by_name = {m["name"]: m for m in members}
    return b, data_off, uncompressed, by_name


def gpc_member(path, member_name):
    b, data_off, uncompressed, by_name = gpc_read(path)
    m = by_name[member_name]
    raw = b[m["offset"]:m["offset"] + m["stored"]]
    data = raw if uncompressed else decode(raw)
    return m["index"], data


def read_itemname(nat):
    n = u16(nat, 0) & 0xFFF
    walked = 0
    seen = set()
    while 4 + 16 * (walked + 1) <= len(nat):
        item_id = u16(nat, 4 + 16 * walked + 0x0C)
        if item_id < 0x2F8A or item_id > 0x5712 or item_id in seen:
            break
        seen.add(item_id)
        walked += 1
    base = 4 + 16 * walked
    rows = {}
    for i in range(walked):
        rec = 4 + 16 * i
        item_id = u16(nat, rec + 0x0C)
        off = u32(nat, rec)
        end = nat.index(0, base + off)
        raw = nat[base + off:end].decode("utf-8")
        rows[item_id] = raw
    return n, walked, rows


def main():
    index_dir, ws, inv_path = sys.argv[1], sys.argv[2], sys.argv[3]
    idx_path = os.path.join(index_dir, "semantic-index.json")
    man_path = os.path.join(index_dir, "semantic-index.manifest.json")
    idx_bytes = open(idx_path, "rb").read()
    idx = json.loads(idx_bytes.decode("utf-8"))
    man = json.load(open(man_path, encoding="utf-8"))
    state = json.load(open(os.path.join(index_dir, "state.json"), encoding="utf-8"))

    print("== index identity ==")
    check(idx["Generator"] == "DqixSemanticIndexGenerator/1.2", "generator is 1.2", idx["Generator"])
    check(idx["SchemaVersion"] == 1 and state["SchemaVersion"] == 1, "SchemaVersion stays 1")
    check(idx["Kind"] == "dqix-semantic-index", "kind is dqix-semantic-index")
    check(idx["RomSHA256"] == "a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32", "RomSHA256 matches workspace", idx["RomSHA256"][:16])
    sha = hashlib.sha256(idx_bytes).hexdigest()
    print("INFO index bytes=%d sha256=%s manifest_bytes=%d manifest_sha256=%s source_fingerprint=%s" % (
        len(idx_bytes), sha, os.path.getsize(man_path), hashlib.sha256(open(man_path, "rb").read()).hexdigest(), state["SourceFingerprint"]))
    check(len(idx_bytes) == 40690029, "index byte size 40,690,029", str(len(idx_bytes)))
    check(state["SourceFingerprint"].startswith("90c42a7c"), "SourceFingerprint starts 90c42a7c", state["SourceFingerprint"][:16])
    check(os.path.getsize(man_path) == 162741, "manifest byte size 162,741", str(os.path.getsize(man_path)))

    print("== entity counts ==")
    ents = idx["Entities"]
    eq = [e for e in ents if e["EntityType"] == "equipment"]
    it = [e for e in ents if e["EntityType"] == "item"]
    mon = [e for e in ents if e["EntityType"] == "monster"]
    check(len(eq) == 944, "equipment entities 944", str(len(eq)))
    check(len(it) == 1178, "item entities 1,178", str(len(it)))
    check(len(mon) == 438, "monster entities 438 (unchanged)", str(len(mon)))
    check(len(ents) == 2560, "total entities 2,560", str(len(ents)))
    check(all(e["EntityId"].startswith("equipment:") for e in eq) and all(e["EntityId"].startswith("item:") for e in it), "entity id prefixes match entity types")
    ids = [e["EntityId"] for e in ents]
    check(ids == sorted(ids) and len(set(ids)) == len(ids), "entity ids sorted and unique")

    print("== names: recompute from raw itemname.gp2 ==")
    raw_names = {}
    for lang in ("de", "en", "es", "fr", "it"):
        path = os.path.join(ws, "UNPACKED", "data", "data", "prm", "itemname.gp2")
        mi, data = gpc_member(path, "itemname_%s.nat" % lang)
        n, walked, rows = read_itemname(data)
        raw_names[lang] = rows
        print("INFO itemname_%s.nat gpcIndex=%d head_count=%d walked=%d rows=%d member_sha256=%s" % (lang, mi, n, walked, len(rows), hashlib.sha256(data).hexdigest()))
        check(walked == 1178 and len(rows) == 1178 and n == 1178, "itemname_%s.nat: 1,178 records by id walk" % lang)
    lang_ok = {l: 0 for l in raw_names}
    name_ok = 0
    bad_names = []
    tag_like = []
    stored_mismatch = []
    for e in eq + it:
        item_id = e["Internal"]["ItemId"]
        for lang, rows in raw_names.items():
            got = [n for n in e["Names"] if n["Language"] == lang]
            if len(got) != 1:
                bad_names.append((e["EntityId"], lang, "count=%d" % len(got)))
                continue
            g = got[0]
            if g["Name"]:
                lang_ok[lang] += 1
            raw = rows.get(item_id)
            if raw is None:
                bad_names.append((e["EntityId"], lang, "item id not in raw itemname"))
                continue
            note = g["Evidence"].get("Note", "")
            if ('stored="' + raw + '"') not in note:
                stored_mismatch.append((e["EntityId"], lang, raw, note[:80]))
            if g["Kind"] != "in-game" or g["Confidence"] != "verified":
                bad_names.append((e["EntityId"], lang, "kind/confidence"))
            if not g["Name"]:
                bad_names.append((e["EntityId"], lang, "empty display name"))
            if "<" in g["Name"] and ">" in g["Name"]:
                tag_like.append((e["EntityId"], lang, g["Name"]))
            if g["Name"]:
                name_ok += 1
    for lang in raw_names:
        check(lang_ok[lang] == 944 + 1178, "every equipment and item has a %s name (2,122)" % lang, str(lang_ok[lang]))
    check(not bad_names, "all 10,610 names are verified in-game, non-empty, present in raw itemname", str(bad_names[:3]))
    check(not stored_mismatch, "every name evidence stored= matches raw itemname string (no invented name)", str(stored_mismatch[:3]))
    check(not tag_like, "no display name keeps angle-bracket markup", str(tag_like[:3]))
    mon_names = sum(len(m["Names"]) for m in mon)
    print("INFO monster verified names=%d" % mon_names)
    check(mon_names == 2185, "monster names unchanged (2,185)", str(mon_names))

    print("== relationship counts ==")
    rel_inf = rel_amb = rel_ver = 0
    for e in ents:
        for r in e["Relationships"]:
            c = r["Confidence"]
            if c == "inferred":
                rel_inf += 1
            elif c == "ambiguous":
                rel_amb += 1
            elif c == "verified":
                rel_ver += 1
    print("INFO relationships verified=%d inferred=%d ambiguous=%d" % (rel_ver, rel_inf, rel_amb))
    check(idx["Counts"]["Entities"] == len(ents) and idx["Counts"]["VerifiedNames"] == sum(1 for e in ents for n in e["Names"] if n["Confidence"] == "verified"), "Counts.VerifiedNames recount", str(idx["Counts"]["VerifiedNames"]))
    check(idx["Counts"]["Inferred"] == rel_inf, "Counts.Inferred equals relationship rows", str(rel_inf))
    check(idx["Counts"]["Ambiguous"] == rel_amb == 6, "Counts.Ambiguous equals 6 relationship rows", str(rel_amb))
    check(idx["Counts"]["VerifiedNames"] == 12795, "verified names 12,795", str(idx["Counts"]["VerifiedNames"]))
    mon_unres = sum(len((m.get("Metadata") or {}).get("UnresolvedRelationships") or []) for m in mon)
    mon_unres_ent = sum(1 for m in mon if (m.get("Metadata") or {}).get("UnresolvedRelationships"))
    eq_unres = [e for e in eq if (e.get("Metadata") or {}).get("UnresolvedRelationships")]
    it_unres = [e for e in it if (e.get("Metadata") or {}).get("UnresolvedRelationships")]
    check(mon_unres == 5 and mon_unres_ent == 1 and man.get("UnresolvedCount") == 5 and len(man.get("Unresolved", [])) == 5, "monster unresolved rows stay 5 (all on monster:0900), manifest agrees", "rows=%d entities=%d" % (mon_unres, mon_unres_ent))
    check(len(eq_unres) == 244, "244 equipment entities have unresolved relations", str(len(eq_unres)))
    check(len(it_unres) == 478, "478 item entities have unresolved relations", str(len(it_unres)))
    cov = man.get("EquipmentItemCoverage", {})
    check(len(cov.get("Unresolved", [])) == 478, "manifest EquipmentItemCoverage.Unresolved 478 entries", str(len(cov.get("Unresolved", []))))

    print("== model availability and model links ==")
    def classes(rows):
        d = {}
        for e in rows:
            k = (e.get("Metadata") or {}).get("ModelAvailability", "")
            d[k] = d.get(k, 0) + 1
        return d
    ce, ci = classes(eq), classes(it)
    print("INFO equipment classes", ce)
    print("INFO item classes", ci)
    check(ce.get("verified") == 5 and ce.get("inferred") == 706 and ce.get("no-dedicated-model") == 233 and len(ce) == 3, "equipment model classes 5/706/233, no ambiguous", str(ce))
    check(ci.get("verified") == 5 and ci.get("inferred") == 706 and ci.get("no-dedicated-model") == 467 and len(ci) == 3, "item model classes 5/706/467, no ambiguous", str(ci))

    inv = json.load(open(inv_path, encoding="utf-8"))
    inv_by_id = {}
    for entry in inv["Entries"]:
        inv_by_id[entry["ResourceId"]] = entry

    pc_path = os.path.join(ws, "UNPACKED", "data", "data", "pack_lv5", "chara_pc.gp2")
    pd_path = os.path.join(ws, "UNPACKED", "data", "data", "pack_lv5", "chara_pd.gp2")
    pc_names = set(gpc_read(pc_path)[3].keys())
    pd_names = set(gpc_read(pd_path)[3].keys())
    print("INFO chara_pc.gp2 members=%d chara_pd.gp2 members=%d" % (len(pc_names), len(pd_names)))

    def model_rels(rows):
        out = []
        for e in rows:
            for r in e["Relationships"]:
                if r["Type"] == "model":
                    out.append((e, r))
        return out

    me, mi = model_rels(eq), model_rels(it)
    for label, rows in (("equipment", me), ("item", mi)):
        d = {}
        for _, r in rows:
            d[r["Confidence"]] = d.get(r["Confidence"], 0) + 1
        print("INFO %s model relationship rows by confidence" % label, d)
        ents_v = set(e["EntityId"] for e, r in rows if r["Confidence"] == "verified")
        ents_i = set(e["EntityId"] for e, r in rows if r["Confidence"] == "inferred")
        ents_a = set(e["EntityId"] for e, r in rows if r["Confidence"] == "ambiguous")
        # ModelAvailability classes: 5 verified / 706 inferred / 233 or 467 none. The 5 verified
        # entities also carry an inferred menu (d_) model, so 711 = 5 + 706 have an inferred model link.
        check(len(ents_v) == 5 and len(ents_a) == 0 and len(ents_i) == 711 and len(ents_i - ents_v) == 706 and len(ents_v - ents_i) == 0,
              "%s model links: 5 entities verified, 706 more entities inferred only, 0 ambiguous" % label,
              "v=%d i=%d both=%d i_only=%d a=%d rows_v=%d rows_i=%d" % (len(ents_v), len(ents_i), len(ents_v & ents_i), len(ents_i - ents_v), len(ents_a), sum(1 for e, r in rows if r["Confidence"] == "verified"), sum(1 for e, r in rows if r["Confidence"] == "inferred")))
        check(all(r["Confidence"] != "ambiguous" for _, r in rows), "%s has no ambiguous model link" % label)

    print("== verified model links end to end ==")
    for e, r in me:
        if r["Confidence"] != "verified":
            continue
        target = r["TargetResourceId"]
        res = [x for x in e["Resources"] if x["ResourceId"] == target and x["Role"] == "model"]
        ev = r["Evidence"]
        rec = ev.get("Record", "")
        member = ""
        for tok in rec.replace(";", " ").split():
            if tok.startswith("member="):
                member = tok.split("=", 1)[1]
        inv_e = inv_by_id.get(target)
        ok = len(res) == 1 and res[0]["Confidence"] == "verified" and inv_e is not None and member != ""
        in_arch = member in pc_names or member in pd_names
        inv_member_match = inv_e is not None and inv_e["OriginalPath"].endswith("!" + member)
        actual_sha = ""
        if member in pc_names:
            _, data = gpc_member(pc_path, member)
            actual_sha = hashlib.sha256(data).hexdigest()
        elif member in pd_names:
            _, data = gpc_member(pd_path, member)
            actual_sha = hashlib.sha256(data).hexdigest()
        sha_in_evidence = ("sha256=" + actual_sha) in rec if actual_sha else False
        print("INFO verified %s %s -> %s member=%s inv=%s actual_sha256=%s sha_in_record=%s src=%s" % (
            e["EntityId"], e["Internal"]["ItemId"], target, member, inv_e["OriginalPath"] if inv_e else None, actual_sha[:16], sha_in_evidence, ev.get("Source")))
        check(ok and in_arch and inv_member_match and actual_sha != "", "verified model link %s -> %s: index resource, inventory and archive member agree" % (e["EntityId"], member))
        if e["EntityId"] in ("equipment:20024", "equipment:21009"):
            check(sha_in_evidence, "verified %s evidence keeps member sha256 of %s" % (e["EntityId"], member), actual_sha)
        check(ev.get("Source", "") != "", "verified model link %s cites a Source" % e["EntityId"], ev.get("Source", ""))

    print("== inferred model links: archive presence and naming rule ==")
    missing_members = []
    mismatched_rule = []
    inv_missing = []
    sample = []
    all_inferred = [(e, r) for e, r in me + mi if r["Confidence"] == "inferred"]
    for e, r in all_inferred:
        rec = r["Evidence"].get("Record", "")
        member = ""
        for tok in rec.replace(";", " ").split():
            if tok.startswith("member="):
                member = tok.split("=", 1)[1]
        inv_e = inv_by_id.get(r["TargetResourceId"])
        if inv_e is None:
            inv_missing.append((e["EntityId"], r["TargetResourceId"]))
        if not member:
            missing_members.append((e["EntityId"], "no member token", rec[:60]))
            continue
        if member not in pc_names and member not in pd_names:
            missing_members.append((e["EntityId"], member))
        digits = ""
        for ch in reversed(member.split(".")[0].split("_")[-1]):
            if ch.isdigit():
                digits = ch + digits
            else:
                break
        item_id = e["Internal"]["ItemId"]
        if digits and int(digits) != item_id % 1000:
            mismatched_rule.append((e["EntityId"], member))
        if inv_e is not None and not inv_e["OriginalPath"].endswith("!" + member):
            inv_missing.append((e["EntityId"], r["TargetResourceId"], member, inv_e["OriginalPath"]))
    check(not missing_members, "every inferred model member exists in chara_pc.gp2 or chara_pd.gp2", str(missing_members[:3]))
    check(not inv_missing, "every inferred model resource id resolves to an inventory entry naming the same member", str(inv_missing[:3]))
    check(not mismatched_rule, "every own-number inferred model member's number equals itemId % 1000", str(mismatched_rule[:5]))
    # sample of 3 field/menu inferred links, decoded and hashed against the inventory SHA256
    for e in eq:
        if len(sample) >= 3:
            break
        m = (e.get("Metadata") or {}).get("ModelLinks")
        rs = [r for r in e["Relationships"] if r["Type"] == "model" and r["Confidence"] == "inferred"]
        if not rs:
            continue
        r = rs[0]
        inv_e = inv_by_id.get(r["TargetResourceId"])
        rec = r["Evidence"].get("Record", "")
        member = ""
        for tok in rec.replace(";", " ").split():
            if tok.startswith("member="):
                member = tok.split("=", 1)[1]
        if member in pc_names:
            _, data = gpc_member(pc_path, member)
        elif member in pd_names:
            _, data = gpc_member(pd_path, member)
        else:
            continue
        actual = hashlib.sha256(data).hexdigest()
        ok = inv_e is not None and actual == inv_e["SHA256"]
        sample.append(e["EntityId"])
        print("INFO inferred sample %s -> %s member=%s inventory_sha=%s actual_sha=%s match=%s label=%s" % (
            e["EntityId"], r["TargetResourceId"], member, inv_e["SHA256"][:16] if inv_e else None, actual[:16], ok, rec[:120]))
        check(ok, "inferred sample %s: decoded archive member sha256 equals inventory sha256" % e["EntityId"], member)

    print("== verified links are never overwritten ==")
    overwritten = []
    for e in ents:
        vmap = {}
        for r in e["Relationships"]:
            key = (r["Type"], r["TargetResourceId"], r["TargetEntityId"])
            if r["Confidence"] == "verified":
                vmap[key] = r
        for r in e["Relationships"]:
            if r["Confidence"] != "verified":
                key = (r["Type"], r["TargetResourceId"], r["TargetEntityId"])
                if key in vmap:
                    overwritten.append((e["EntityId"], key, r["Confidence"]))
        rmap = {}
        for x in e["Resources"]:
            if x["Role"] == "model" and x["ResourceId"] in rmap and rmap[x["ResourceId"]] != x["Confidence"]:
                overwritten.append((e["EntityId"], "resource-conflict", x["ResourceId"]))
            rmap[x["ResourceId"]] = x["Confidence"]
    check(not overwritten, "no non-verified link shares a target with a verified link on the same entity", str(overwritten[:3]))
    # Verified model rows: each maps to exactly one verified model resource and no inferred duplicate resource on that entity.
    vdup = []
    for e, r in me + mi:
        if r["Confidence"] != "verified":
            continue
        xs = [x for x in e["Resources"] if x["ResourceId"] == r["TargetResourceId"] and x["Role"] == "model"]
        if len(xs) != 1 or xs[0]["Confidence"] != "verified":
            vdup.append((e["EntityId"], r["TargetResourceId"], [x["Confidence"] for x in xs]))
    check(not vdup, "each verified model relationship has exactly one verified model resource", str(vdup[:3]))

    print("== icons ==")
    def icons(rows):
        linked = 0
        missing_inv = 0
        for e in rows:
            ic = [x for x in e["Resources"] if x["Role"] == "icon"]
            if ic:
                linked += 1
                for x in ic:
                    if x["ResourceId"] not in inv_by_id:
                        missing_inv += 1
                meta_icon = (e.get("Metadata") or {}).get("ItemIcon")
                if not meta_icon:
                    missing_inv += 1
        return linked, missing_inv
    l_e, bad_e = icons(eq)
    l_i, bad_i = icons(it)
    check(l_e == 753 and 944 - l_e == 191 and bad_e == 0, "equipment icons 753 linked / 191 missing, all linked resources in inventory", "linked=%d bad=%d" % (l_e, bad_e))
    check(l_i == 985 and 1178 - l_i == 193 and bad_i == 0, "item icons 985 linked / 193 missing, all linked resources in inventory", "linked=%d bad=%d" % (l_i, bad_i))
    check(cov.get("Equipment", {}).get("IconLinked") == 753 and cov.get("Equipment", {}).get("IconMissing") == 191 and cov.get("Items", {}).get("IconLinked") == 985 and cov.get("Items", {}).get("IconMissing") == 193, "manifest icon counts agree with recount")

    print("== categories with no dedicated model ==")
    def no_model_by_cat(rows):
        d = {}
        for e in rows:
            md = e.get("Metadata") or {}
            if md.get("ModelAvailability") == "no-dedicated-model":
                c = md.get("Category", "")
                d[c] = d.get(c, 0) + 1
        return d
    ne, ni = no_model_by_cat(eq), no_model_by_cat(it)
    print("INFO equipment no-model by category", ne)
    print("INFO item no-model by category", ni)
    expected_eq = {"accessory": 52, "body": 27, "footwear": 14, "gloves": 16, "head": 13, "legwear": 8, "shield": 10, "weapon": 93}
    check(ne == expected_eq, "equipment no-dedicated-model categories match the doc", str(ne))
    it_expected = {"accessory": 52, "body": 27, "footwear": 14, "gloves": 16, "head": 13, "legwear": 8, "shield": 10, "weapon": 93, "tool": 234}
    check(ni == it_expected, "item no-dedicated-model categories match the doc (adds tool 234)", str(ni))

    print("== many-to-many, shared assets, ambiguous rows ==")
    multi = sum(1 for e in eq if len([r for r in e["Relationships"] if r["Type"] == "model"]) >= 2)
    check(multi == 562, "562 equipment entities have both field and menu model links", str(multi))
    shared_e = sum(len((e.get("Metadata") or {}).get("SharedVisualAssets", []) or []) for e in eq)
    shared_i = sum(len((e.get("Metadata") or {}).get("SharedVisualAssets", []) or []) for e in it)
    check(shared_e == 152 and shared_i == 152, "shared visual asset links 152 per set", "eq=%d item=%d" % (shared_e, shared_i))
    amb = [(e["EntityId"], r["Type"], r["TargetResourceId"], r["Confidence"]) for e in eq + it for r in e["Relationships"] if r["Confidence"] == "ambiguous"]
    print("INFO ambiguous rows", amb)
    check(len(amb) == 6 and all(a[3] == "ambiguous" for a in amb), "6 ambiguous rows, all labelled ambiguous", str(len(amb)))
    amb_e = [a[0] for a in amb if a[0].startswith("equipment:")]
    check(len(amb_e) == 3 and all(x in ("equipment:12193", "equipment:16256") for x in amb_e), "ambiguous candidates attach to 12193 (2) and 16256 (1)", str(amb_e))
    # item entity links to equipment entity
    by_id = {e["EntityId"]: e for e in ents}
    eq_links = 0
    eq_links_bad = 0
    for e in it:
        for r in e["Relationships"]:
            if r["Type"] == "equipment":
                eq_links += 1
                if r["TargetEntityId"] != "equipment:%05d" % e["Internal"]["ItemId"] or r["Confidence"] != "verified":
                    eq_links_bad += 1
    check(eq_links == 944 and eq_links_bad == 0, "944 item entities carry a verified link to their equipment entity", str(eq_links))
    # preserved mappings in manifest
    pres = cov.get("PreservedMappings", [])
    print("INFO preserved mappings", [(p.get("ItemId"), p.get("Member")) for p in pres])
    check(any(p.get("ItemId") == 20024 and p.get("Member") == "p_w024.nsbmd" for p in pres) and any(p.get("ItemId") == 21009 and p.get("Member") == "p_s009.nsbmd" for p in pres), "manifest preserves Rusty Sword and Rusty Shield mappings")

    print("== unresolved records sanity ==")
    no_model_unres = [e for e in eq if (e.get("Metadata") or {}).get("ModelAvailability") == "no-dedicated-model" and not any("model: no own-number model member" in u or "no model family" in u or "no 3D model family" in u for u in e["Metadata"].get("UnresolvedRelationships", []))]
    check(not no_model_unres, "every no-dedicated-model equipment records an explicit model unresolved note", str([e["EntityId"] for e in no_model_unres[:3]]))
    # names are not invented for the 233 + 467 no-model records either: verified by the raw-name loop above.

    print("== RESULT total=%d pass=%d fail=%d ==" % (checks, passes, len(fails)))
    for f in fails:
        print("FAILED: " + f)
    return 0 if not fails else 1


if __name__ == "__main__":
    sys.exit(main())
