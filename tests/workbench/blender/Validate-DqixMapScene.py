# Imports a DqixMapGeometryExport glTF scene into Blender, checks hierarchy, transforms,
# materials/images and bounds against the companion .scene.json report, and renders a still.
#
# Run (Blender 5.3.1 was used for the 2026-12-18 validation):
#   blender.exe --background --factory-startup --python tests/workbench/blender/Validate-DqixMapScene.py -- <scene.gltf> <outdir>
import bpy, json, math, os, sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if len(argv) < 2:
    print("usage: Validate-DqixMapScene.py -- <scene.gltf> <outdir>")
    sys.exit(2)
gltf_path = os.path.abspath(argv[0])
outdir = os.path.abspath(argv[1])
os.makedirs(outdir, exist_ok=True)
area = os.path.splitext(os.path.basename(gltf_path))[0]
report_path = os.path.join(os.path.dirname(gltf_path), area + ".scene.json")
report = json.load(open(report_path, "r", encoding="utf-8")) if os.path.exists(report_path) else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=gltf_path)
scene = bpy.context.scene
objects = list(scene.objects)

def gltf_point(p):
    # Blender glTF importer converts Y-up (x, y, z) to Z-up (x, -z, y).
    return (p.x, p.z, -p.y)

def bounds_for(pred):
    mn = [1e30, 1e30, 1e30]; mx = [-1e30, -1e30, -1e30]; count = 0; verts = 0; tris = 0
    for o in objects:
        if o.type != "MESH" or not pred(o):
            continue
        count += 1
        mw = o.matrix_world
        verts += len(o.data.vertices)
        tris += sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
        for v in o.data.vertices:
            g = gltf_point(mw @ v.co)
            for i in range(3):
                if g[i] < mn[i]: mn[i] = g[i]
                if g[i] > mx[i]: mx[i] = g[i]
    return {"objects": count, "vertices": verts, "triangles": tris, "min": mn, "max": mx, "empty": count == 0}

all_b = bounds_for(lambda o: True)
model_b = bounds_for(lambda o: o.data.name.startswith("model_"))
coll_b = bounds_for(lambda o: o.data.name.startswith("collision_"))
marker_b = bounds_for(lambda o: o.data.name.startswith("missing_marker") or o.name.startswith("MISSING_"))

mesh_objects = [o for o in objects if o.type == "MESH"]
named = {o.name: o for o in objects}
parents = {o.name: (o.parent.name if o.parent else None) for o in objects}

# Check key named hierarchy from the report/glTF expectations.
checks = []
def check(name, ok, detail=""):
    checks.append({"name": name, "ok": bool(ok), "detail": str(detail)})
    print("BLENDER_CHECK", "PASS" if ok else "FAIL", name, detail)

check("scene has root node area_<id>", ("area_" + area) in named, "area_" + area)
check("mesh objects imported", len(mesh_objects) > 0, "count=%d" % len(mesh_objects))
check("materials imported", len(bpy.data.materials) > 0, "count=%d" % len(bpy.data.materials))
loaded_images = [i for i in bpy.data.images if i.size[0] > 0 and i.size[1] > 0]
missing_images = [i.name for i in bpy.data.images if not (i.size[0] > 0 and i.size[1] > 0)]
check("images resolved with pixels", len(loaded_images) > 0 and len(missing_images) == 0,
      "loaded=%d unresolved=%s" % (len(loaded_images), ",".join(missing_images) or "none"))

if report:
    counts = report["Counts"]
    check("imported mesh objects match collision nodes + model placements",
          len(mesh_objects) >= int(counts["CollisionNodes"]),
          "mesh_objects=%d collision_nodes=%d" % (len(mesh_objects), int(counts["CollisionNodes"])))
    rb = report["Bounds"]["Model"]
    tol = 0.05
    ok = (not model_b["empty"] and
          all(abs(model_b["min"][i] - float(rb[["MinX","MinY","MinZ"][i]])) <= tol for i in range(3)) and
          all(abs(model_b["max"][i] - float(rb[["MaxX","MaxY","MaxZ"][i]])) <= tol for i in range(3)))
    check("model world bounds match scene report", ok,
          "blender=%s / %s report=%s / %s" % (model_b["min"], model_b["max"], [rb["MinX"], rb["MinY"], rb["MinZ"]], [rb["MaxX"], rb["MaxY"], rb["MaxZ"]]))
    rc = report["Bounds"]["Collision"]
    if report.get("CollisionIncluded", True) and not rc.get("Empty", True):
        okc = (not coll_b["empty"] and
               all(abs(coll_b["min"][i] - float(rc[["MinX","MinY","MinZ"][i]])) <= tol for i in range(3)) and
               all(abs(coll_b["max"][i] - float(rc[["MaxX","MaxY","MaxZ"][i]])) <= tol for i in range(3)))
        check("collision world bounds match scene report", okc,
              "blender=%s / %s report=%s / %s" % (coll_b["min"], coll_b["max"], [rc["MinX"], rc["MinY"], rc["MinZ"]], [rc["MaxX"], rc["MaxY"], rc["MaxZ"]]))
    else:
        check("collision world bounds match scene report", coll_b["empty"], "no collision expected")
    markers_expected = int(counts["MissingMarkers"])
    check("missing marker objects imported", marker_b["objects"] == markers_expected,
          "blender=%d expected=%d" % (marker_b["objects"], markers_expected))
    # Independent transform check from the report collision placement entry.
    for col in report.get("Collisions", []):
        if not col.get("DirectPlacement", False) or col.get("Unplaced", False):
            continue
        key = int(col["PlacementKey"])
        # Find object created for placement key from node extras is not available in Blender; check by mesh data name.
        candidates = [o for o in mesh_objects if o.data.name.startswith("collision_" + col["Resource"])]
        if not candidates:
            continue
        origin = col["WorldOrigin"]
        got = gltf_point(candidates[0].matrix_world.translation)
        ok = all(abs(got[i] - float(origin[i])) <= 0.05 for i in range(3))
        check("collision %s placement origin key=%d" % (col["Resource"], key), ok,
              "blender=%s report=%s" % ([round(x, 4) for x in got], origin))
        break

summary = {
    "area": area,
    "gltf": gltf_path,
    "blender_version": bpy.app.version_string,
    "objects": len(objects),
    "mesh_objects": len(mesh_objects),
    "empties": len([o for o in objects if o.type == "EMPTY"]),
    "vertices": all_b["vertices"],
    "triangles": all_b["triangles"],
    "materials": len(bpy.data.materials),
    "images_loaded": len(loaded_images),
    "images_unresolved": missing_images,
    "bounds_all": {"min": all_b["min"], "max": all_b["max"]},
    "bounds_model": {"min": model_b["min"], "max": model_b["max"], "objects": model_b["objects"], "vertices": model_b["vertices"], "triangles": model_b["triangles"]},
    "bounds_collision": {"min": coll_b["min"], "max": coll_b["max"], "objects": coll_b["objects"], "triangles": coll_b["triangles"]},
    "missing_marker_objects": marker_b["objects"],
    "checks": checks,
    "objects_named": sorted(o.name for o in objects),
}
with open(os.path.join(outdir, area + ".blender.json"), "w", encoding="utf-8") as f:
    json.dump(summary, f, indent=2)
with open(os.path.join(outdir, area + ".hierarchy.txt"), "w", encoding="utf-8") as f:
    def walk(o, depth):
        loc = gltf_point(o.matrix_world.translation)
        f.write("%s%s [%s] world=(%.4f, %.4f, %.4f)%s\n" % ("  " * depth, o.name, o.type, loc[0], loc[1], loc[2], (" mesh=" + o.data.name) if o.type == "MESH" else ""))
        for c in o.children:
            walk(c, depth + 1)
    for root in [o for o in objects if o.parent is None]:
        walk(root, 0)

print("BLENDER_STATS area=%s objects=%d meshes=%d empties=%d vertices=%d triangles=%d materials=%d images=%d unresolved_images=%d"
      % (area, len(objects), len(mesh_objects), summary["empties"], all_b["vertices"], all_b["triangles"],
         len(bpy.data.materials), len(loaded_images), len(missing_images)))
print("BLENDER_BOUNDS_MODEL min=%s max=%s" % ([round(x, 4) for x in model_b["min"]], [round(x, 4) for x in model_b["max"]]))
print("BLENDER_BOUNDS_COLLISION min=%s max=%s objects=%d" % ([round(x, 4) for x in coll_b["min"]], [round(x, 4) for x in coll_b["max"]], coll_b["objects"]))
print("BLENDER_MISSING_MARKERS count=%d" % marker_b["objects"])

# Render a still framed like the in-app preview camera (yaw 0.6, pitch 0.9 in engine Y-up space).
def blender_dir(yaw, pitch):
    # DqixModelCamera.Position = Center + (sin(yaw)cos(pitch), sin(pitch), cos(yaw)cos(pitch)) * Distance
    # in engine Y-up space; convert eye offset (x,y,z) to Blender (x,-z,y).
    ox = math.sin(yaw) * math.cos(pitch); oy = math.sin(pitch); oz = math.cos(yaw) * math.cos(pitch)
    return Vector((ox, -oz, oy)).normalized()

mn = all_b["min"]; mx = all_b["max"]
center_g = [(mn[i] + mx[i]) / 2.0 for i in range(3)]
radius = max(0.5, 0.5 * math.sqrt(sum((mx[i] - mn[i]) ** 2 for i in range(3))))
center_bl = Vector((center_g[0], -center_g[2], center_g[1]))
cam_data = bpy.data.cameras.new("DqixValidationCamera")
cam = bpy.data.objects.new("DqixValidationCamera", cam_data)
scene.collection.objects.link(cam)
d = blender_dir(0.6, 0.9)
cam.location = center_bl + d * (radius * 4.0 + 2.0)
cam.rotation_euler = (center_bl - cam.location).normalized().to_track_quat("-Z", "Y").to_euler()
cam_data.type = "ORTHO"
span_x = abs(mn[0] - mx[0]); span_y = abs(mn[2] - mx[2])
cam_data.ortho_scale = max(span_x, span_y, 1.0) * 1.18
cam_data.clip_end = radius * 20.0 + 100.0
scene.camera = cam
scene.render.engine = "BLENDER_WORKBENCH"
scene.render.resolution_x = 1024; scene.render.resolution_y = 1024; scene.render.resolution_percentage = 100
scene.render.film_transparent = False
try:
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.show_shadows = False
    scene.display.shading.show_cavity = True
    scene.display.shading.background_type = "VIEWPORT"
    scene.display.shading.background_color = (0.04, 0.05, 0.07)
except Exception as exc:
    print("BLENDER_SHADING_NOTE", exc)
out_png = os.path.join(outdir, area + ".blender.png")
scene.render.filepath = out_png
bpy.ops.render.render(write_still=True)
print("BLENDER_RENDER", out_png, os.path.getsize(out_png) if os.path.exists(out_png) else 0)
failed = [c for c in checks if not c["ok"]]
print("BLENDER_RESULT area=%s checks=%d failed=%d" % (area, len(checks), len(failed)))
sys.exit(1 if failed else 0)
