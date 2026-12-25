# Independent Blender validation of Dqix model exports (OBJ/MTL/PNG, glTF + external files, GLB).
# Run with Blender 5.3.1:
#   blender.exe --background --factory-startup --python-exit-code 1 --python tests/workbench/blender/Validate-DqixModelExports.py -- <samples-dir> <report-dir>
import bpy, hashlib, json, math, os, shutil, sys

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if len(argv) < 2:
    print("usage: Validate-DqixModelExports.py -- <samples-dir> <report-dir>")
    sys.exit(2)
samples_dir = os.path.abspath(argv[0])
report_dir = os.path.abspath(argv[1])
os.makedirs(report_dir, exist_ok=True)
samples = json.load(open(os.path.join(samples_dir, "samples.json"), "r", encoding="utf-8"))
report = {"blenderVersion": bpy.app.version_string, "samplesDir": samples_dir, "models": []}
all_ok = True

def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()

def record(checks, name, ok, detail=""):
    checks.append({"name": name, "ok": bool(ok), "detail": str(detail)})
    print("BLENDER_CHECK", "PASS" if ok else "FAIL", name, detail)

def resolve_images():
    images = list(bpy.data.images)
    loaded, unresolved = [], []
    for img in images:
        try:
            w, h = img.size
            if w > 0 and h > 0:
                _ = img.pixels[0]
                loaded.append(img)
            else:
                unresolved.append(img.name)
        except Exception:
            unresolved.append(img.name)
    return images, loaded, unresolved

def scene_stats():
    objects = list(bpy.context.scene.objects)
    # Blender 5.x's glTF importer adds an Icosphere mesh as the custom shape of imported armature
    # bones. It is not part of the exported asset; exclude custom-shape helpers from asset stats.
    custom_shapes = set()
    for o in objects:
        if o.type == "ARMATURE" and o.pose:
            for pb in o.pose.bones:
                if pb.custom_shape is not None:
                    custom_shapes.add(pb.custom_shape.name)
    meshes = [o for o in objects if o.type == "MESH" and o.name not in custom_shapes]
    vertices = sum(len(o.data.vertices) for o in meshes)
    triangles = sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in meshes)
    mn = [1e30, 1e30, 1e30]; mx = [-1e30, -1e30, -1e30]
    finite = True
    for o in meshes:
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            for i in range(3):
                if not math.isfinite(p[i]):
                    finite = False
                if p[i] < mn[i]: mn[i] = p[i]
                if p[i] > mx[i]: mx[i] = p[i]
    empty = not meshes
    if empty:
        mn = mx = [0.0, 0.0, 0.0]
    uv_meshes = 0
    uv_finite = True
    uv_nonzero = False
    uv_count = 0
    textured_meshes = 0
    uv_on_textured = True
    for o in meshes:
        layers = list(o.data.uv_layers)
        if layers:
            uv_meshes += 1
        if any(slot.material and material_has_image(slot.material.name) for slot in o.material_slots):
            textured_meshes += 1
            if not layers:
                uv_on_textured = False
        for layer in layers:
            for item in layer.data:
                uv = item.uv
                uv_count += 1
                if not (math.isfinite(uv[0]) and math.isfinite(uv[1])):
                    uv_finite = False
                elif abs(uv[0]) > 1e-9 or abs(uv[1]) > 1e-9:
                    uv_nonzero = True
    materials = list(bpy.data.materials)
    images, loaded, unresolved = resolve_images()
    return {
        "objects": len(objects), "meshObjects": len(meshes), "armatures": sum(1 for o in objects if o.type == "ARMATURE"),
        "vertices": vertices, "triangles": triangles, "materials": len(materials), "images": len(images),
        "loadedImages": len(loaded), "unresolvedImages": unresolved, "actions": len(bpy.data.actions),
        "finite": finite, "empty": empty, "min": mn, "max": mx,
        "uvMeshes": uv_meshes, "uvCoordinates": uv_count, "uvFinite": uv_finite, "uvNonZero": uv_nonzero,
        "texturedMeshObjects": textured_meshes, "uvOnTexturedMeshes": uv_on_textured
    }

def material_names():
    return [m.name for m in bpy.data.materials]

def has_named(names, expected):
    low = [n.lower() for n in names]
    e = expected.lower()
    return any(n == e or n.startswith(e + ".") for n in low)

def material_has_image(name):
    for m in bpy.data.materials:
        if m.name.lower() == name.lower() or m.name.lower().startswith(name.lower() + "."):
            if not m.node_tree:
                return False
            return any(n.type == "TEX_IMAGE" and getattr(n, "image", None) is not None and n.image.size[0] > 0 for n in m.node_tree.nodes)
    return False

def bounds_close(a, b, tol=1e-4):
    return all(abs(a["min"][i] - b["min"][i]) <= tol and abs(a["max"][i] - b["max"][i]) <= tol for i in range(3))

def nondegenerate(stats):
    if stats["empty"] or not stats["finite"]:
        return False
    return any(stats["max"][i] - stats["min"][i] > 1e-6 for i in range(3))

for sample in samples["models"]:
    stem = sample["name"]
    checks = []
    model_report = {"name": stem, "checks": checks}

    # --- OBJ bundle ---
    obj_dir = os.path.join(samples_dir, stem + "-obj")
    obj_name = next(n for n in os.listdir(obj_dir) if n.lower().endswith(".obj"))
    obj_base = os.path.splitext(obj_name)[0]
    obj_path = os.path.join(obj_dir, obj_name)
    mtl_path = os.path.join(obj_dir, obj_base + ".mtl")
    obj_manifest = json.load(open(os.path.join(obj_dir, obj_base + ".bundle.json"), "r", encoding="utf-8"))
    textured = [m for m in obj_manifest["materials"] if m.get("status") == "textured" and m.get("textureFile")]
    flat = [m for m in obj_manifest["materials"] if m.get("status") == "flat-color"]
    record(checks, "OBJ manifest records source hash, geometry and material states",
           obj_manifest.get("format") == "dqix-obj-bundle/1" and obj_manifest.get("sourceSha256") == sample["sourceSha256"]
           and obj_manifest["geometry"]["triangles"] == sample["gltf"]["triangles"]
           and len(obj_manifest["materials"]) == sample["gltf"]["materials"],
           "triangles=%s materials=%s textured=%d flat=%d" % (obj_manifest["geometry"]["triangles"], len(obj_manifest["materials"]), len(textured), len(flat)))
    textures_ok = True
    for tex in obj_manifest.get("textures", []):
        tex_path = os.path.join(obj_dir, tex["file"])
        textures_ok = textures_ok and os.path.isfile(tex_path) and sha256(tex_path) == tex["sha256"] and os.path.getsize(tex_path) == int(tex["bytes"])
    record(checks, "OBJ PNG textures exist and match manifest hashes", textures_ok and len(set(m["textureFile"] for m in textured)) == len(obj_manifest.get("textures", [])),
           "files=%d textured_materials=%d" % (len(obj_manifest.get("textures", [])), len(textured)))
    usemtl = []
    for line in open(obj_path, "r", encoding="utf-8", errors="replace"):
        if line.startswith("usemtl "):
            usemtl.append(line[7:].strip())
    newmtl = []
    map_files = []
    for line in open(mtl_path, "r", encoding="utf-8", errors="replace"):
        if line.startswith("newmtl "):
            newmtl.append(line[7:].strip())
        elif line.startswith("map_"):
            map_files.append(line.split(None, 1)[1].strip())
    record(checks, "OBJ/MTL link every usemtl to a declared material and every map file exists",
           len(usemtl) > 0 and all(n in newmtl for n in usemtl) and len(newmtl) == len(obj_manifest["materials"])
           and all(os.path.isfile(os.path.join(obj_dir, f)) for f in map_files),
           "usemtl=%d newmtl=%d maps=%d" % (len(usemtl), len(newmtl), len(map_files)))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=obj_path, forward_axis="NEGATIVE_Z", up_axis="Y")
    stats = scene_stats()
    names = material_names()
    expected_textured_ok = all(material_has_image(m["objMaterial"]) for m in textured)
    untextured_no_image = all(not material_has_image(m["objMaterial"]) for m in obj_manifest["materials"] if m.get("status") != "textured")
    record(checks, "Blender imports the OBJ with all model materials",
           stats["meshObjects"] > 0 and all(has_named(names, m["objMaterial"]) for m in obj_manifest["materials"]) and len(names) >= len(obj_manifest["materials"]),
           "mesh_objects=%d materials=%s expected=%s" % (stats["meshObjects"], names, [m["objMaterial"] for m in obj_manifest["materials"]]))
    record(checks, "Blender OBJ geometry matches the manifest triangle count and has finite bounds",
           stats["triangles"] == obj_manifest["geometry"]["triangles"] and nondegenerate(stats),
           "triangles=%d vertices=%d bounds=%s..%s" % (stats["triangles"], stats["vertices"], stats["min"], stats["max"]))
    record(checks, "Blender loads every OBJ texture and binds textured materials to images",
           (len(textured) == 0 or (stats["loadedImages"] >= 1 and stats["loadedImages"] == stats["images"]))
           and len(stats["unresolvedImages"]) == 0 and expected_textured_ok and untextured_no_image,
           "textured_materials=%d textured_bound=%s images=%d loaded=%d unresolved=%s untextured_without_image=%s" % (
               len(textured), expected_textured_ok, stats["images"], stats["loadedImages"], stats["unresolvedImages"], untextured_no_image))
    record(checks, "Blender OBJ preserves UV coordinates on every textured mesh",
           stats["uvFinite"] and stats["uvOnTexturedMeshes"]
           and (stats["texturedMeshObjects"] == 0 or (stats["uvMeshes"] >= stats["texturedMeshObjects"] and stats["uvNonZero"])),
           "textured_meshes=%d uv_meshes=%d uv_coordinates=%d finite=%s nonzero=%s" % (
               stats["texturedMeshObjects"], stats["uvMeshes"], stats["uvCoordinates"], stats["uvFinite"], stats["uvNonZero"]))
    model_report["obj"] = stats

    # --- glTF + external files ---
    gltf_dir = os.path.join(samples_dir, stem + "-gltf")
    gltf_name = next(n for n in os.listdir(gltf_dir) if n.lower().endswith(".gltf"))
    gltf_base = os.path.splitext(gltf_name)[0]
    gltf_path = os.path.join(gltf_dir, gltf_name)
    gltf_manifest = json.load(open(os.path.join(gltf_dir, gltf_base + ".bundle.json"), "r", encoding="utf-8"))
    gltf_json = json.load(open(gltf_path, "r", encoding="utf-8"))
    gltf_images = gltf_json.get("images", [])
    record(checks, "glTF 2.0 JSON references external images/BIN and keeps every material",
           gltf_json.get("asset", {}).get("version") == "2.0"
           and len(gltf_json.get("buffers", [])) == 1 and os.path.isfile(os.path.join(gltf_dir, gltf_json["buffers"][0]["uri"]))
           and len(gltf_json.get("materials", [])) == sample["gltf"]["materials"]
           and all(m.get("material") is not None for mesh in gltf_json.get("meshes", []) for m in mesh.get("primitives", [])),
           "nodes=%d meshes=%d materials=%d images=%d" % (len(gltf_json.get("nodes", [])), len(gltf_json.get("meshes", [])), len(gltf_json.get("materials", [])), len(gltf_images)))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=gltf_path)
    gstats = scene_stats()
    gnames = material_names()
    g_textured_ok = all(material_has_image(m["name"]) for m in gltf_manifest["materials"] if m.get("status") == "textured")
    g_untextured_ok = all(not material_has_image(m["name"]) for m in gltf_manifest["materials"] if m.get("status") != "textured")
    record(checks, "Blender imports glTF with expected geometry, skin and bounds",
           gstats["triangles"] == sample["gltf"]["triangles"] and gstats["meshObjects"] > 0 and nondegenerate(gstats)
           and all(has_named(gnames, m["name"]) for m in gltf_manifest["materials"])
           and (sample["gltf"]["skins"] == 0 or gstats["armatures"] >= 1),
           "triangles=%d vertices=%d mesh_objects=%d armatures=%d actions=%d" % (gstats["triangles"], gstats["vertices"], gstats["meshObjects"], gstats["armatures"], gstats["actions"]))
    record(checks, "Blender resolves every glTF image and preserves textured/untextured materials",
           len(gstats["unresolvedImages"]) == 0 and gstats["images"] == len(gltf_images) and gstats["loadedImages"] == len(gltf_images)
           and len(gnames) == len(gltf_json.get("materials", [])) and g_textured_ok and g_untextured_ok,
           "images=%d loaded=%d unresolved=%s materials=%d textured_bound=%s untextured_without_image=%s" % (
               gstats["images"], gstats["loadedImages"], gstats["unresolvedImages"], len(gnames), g_textured_ok, g_untextured_ok))
    if sample["gltf"]["animations"] > 0:
        record(checks, "Blender imports the glTF animation track", gstats["actions"] >= sample["gltf"]["animations"],
               "actions=%d expected_animations=%d" % (gstats["actions"], sample["gltf"]["animations"]))
    record(checks, "Blender glTF preserves UV coordinates on every textured mesh",
           gstats["uvFinite"] and gstats["uvOnTexturedMeshes"]
           and (gstats["texturedMeshObjects"] == 0 or (gstats["uvMeshes"] >= gstats["texturedMeshObjects"] and gstats["uvNonZero"])),
           "textured_meshes=%d uv_meshes=%d uv_coordinates=%d finite=%s nonzero=%s" % (
               gstats["texturedMeshObjects"], gstats["uvMeshes"], gstats["uvCoordinates"], gstats["uvFinite"], gstats["uvNonZero"]))
    model_report["gltf"] = gstats

    # --- GLB, copied alone to an empty folder to prove it is self-contained ---
    glb_dir = os.path.join(samples_dir, stem + "-glb")
    glb_name = next(n for n in os.listdir(glb_dir) if n.lower().endswith(".glb"))
    glb_src = os.path.join(glb_dir, glb_name)
    isolated = os.path.join(report_dir, "isolated-" + stem)
    shutil.rmtree(isolated, ignore_errors=True)
    os.makedirs(isolated, exist_ok=True)
    glb_path = os.path.join(isolated, glb_name)
    shutil.copy2(glb_src, glb_path)
    glb_manifest = json.load(open(os.path.join(glb_dir, os.path.splitext(glb_name)[0] + ".bundle.json"), "r", encoding="utf-8"))
    record(checks, "GLB manifest records the file hash and embedded images",
           glb_manifest.get("format") == "dqix-glb-bundle/1" and glb_manifest.get("glbSha256") == sha256(glb_src)
           and len(glb_manifest.get("images", [])) == sample["gltf"]["images"]
           and all(i.get("embedded") for i in glb_manifest.get("images", [])),
           "glb=%d bytes images=%d" % (os.path.getsize(glb_src), len(glb_manifest.get("images", []))))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb_path)
    bstats = scene_stats()
    bnames = material_names()
    b_textured_ok = all(material_has_image(m["name"]) for m in glb_manifest["materials"] if m.get("status") == "textured")
    b_untextured_ok = all(not material_has_image(m["name"]) for m in glb_manifest["materials"] if m.get("status") != "textured")
    record(checks, "Blender imports the isolated GLB with expected geometry, skin and finite bounds",
           bstats["triangles"] == sample["gltf"]["triangles"] and bstats["meshObjects"] > 0 and nondegenerate(bstats)
           and all(has_named(bnames, m["name"]) for m in glb_manifest["materials"])
           and (sample["gltf"]["skins"] == 0 or bstats["armatures"] >= 1),
           "triangles=%d vertices=%d mesh_objects=%d armatures=%d actions=%d" % (bstats["triangles"], bstats["vertices"], bstats["meshObjects"], bstats["armatures"], bstats["actions"]))
    record(checks, "Blender resolves every embedded GLB image and preserves textured/untextured materials",
           len(bstats["unresolvedImages"]) == 0 and bstats["images"] == sample["gltf"]["images"] and bstats["loadedImages"] == len(glb_manifest["images"])
           and len(bnames) == len(glb_manifest["materials"]) and b_textured_ok and b_untextured_ok,
           "images=%d loaded=%d unresolved=%s materials=%d textured_bound=%s untextured_without_image=%s" % (
               bstats["images"], bstats["loadedImages"], bstats["unresolvedImages"], len(bnames), b_textured_ok, b_untextured_ok))
    if sample["gltf"]["animations"] > 0:
        record(checks, "Blender imports the GLB animation track", bstats["actions"] >= sample["gltf"]["animations"],
               "actions=%d expected_animations=%d" % (bstats["actions"], sample["gltf"]["animations"]))
    record(checks, "The isolated GLB imports to the same geometry and bounds as the glTF bundle",
           bounds_close(gstats, bstats) and gstats["triangles"] == bstats["triangles"] and gstats["vertices"] == bstats["vertices"]
           and gstats["meshObjects"] == bstats["meshObjects"] and gstats["materials"] == bstats["materials"],
           "gltf triangles=%d vertices=%d bounds=%s..%s | glb triangles=%d vertices=%d bounds=%s..%s" % (
               gstats["triangles"], gstats["vertices"], gstats["min"], gstats["max"], bstats["triangles"], bstats["vertices"], bstats["min"], bstats["max"]))
    record(checks, "Blender isolated GLB preserves UV coordinates on every textured mesh",
           bstats["uvFinite"] and bstats["uvOnTexturedMeshes"]
           and (bstats["texturedMeshObjects"] == 0 or (bstats["uvMeshes"] >= bstats["texturedMeshObjects"] and bstats["uvNonZero"])),
           "textured_meshes=%d uv_meshes=%d uv_coordinates=%d finite=%s nonzero=%s" % (
               bstats["texturedMeshObjects"], bstats["uvMeshes"], bstats["uvCoordinates"], bstats["uvFinite"], bstats["uvNonZero"]))
    model_report["glb"] = bstats

    model_report["ok"] = all(c["ok"] for c in checks)
    all_ok = all_ok and model_report["ok"]
    report["models"].append(model_report)
    print("BLENDER_MODEL", "PASS" if model_report["ok"] else "FAIL", stem, "checks=%d" % len(checks))

report["ok"] = all_ok
out_path = os.path.join(report_dir, "blender-model-exports.json")
with open(out_path, "w", encoding="utf-8") as f:
    json.dump(report, f, indent=2)
print("BLENDER_REPORT", out_path, "PASS" if all_ok else "FAIL", "models=%d checks=%d" % (len(report["models"]), sum(len(m["checks"]) for m in report["models"])))
sys.exit(0 if all_ok else 1)
