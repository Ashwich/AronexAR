# Desert Eagle: 460k -> ~17k triangles, with the fine detail baked into textures. Revolvers: 39k -> 18k, same UVs.
import bpy, sys, pickle, math, os
import numpy as np
from mathutils import Matrix
sys.path.insert(0, __file__.replace("\\", "/").rsplit("/", 1)[0])
import guns_load as G
CI = "E:/AronexAR-ci/v2"


def to_obj(m, name):
    me = bpy.data.meshes.new(name)
    me.from_pydata(m["p"].tolist(), [], m["tri"].tolist())
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob


def only(*o):
    bpy.ops.object.select_all(action="DESELECT")
    for x in o: x.select_set(True)
    bpy.context.view_layer.objects.active = o[-1]


for g in ("kr", "ch"):
    objs = G.imp(f"E:/AronexAR-ci/g3/out/{g}.fbx")
    o = next(x for x in objs if x.name.startswith("Body"))
    only(o)
    md = o.modifiers.new("d", "DECIMATE"); md.ratio = 18000 / len(o.data.polygons)
    bpy.ops.object.modifier_apply(modifier="d")
    for p in o.data.polygons: p.use_smooth = True
    m = G.mesh_np(o, Matrix.Identity(4)); pickle.dump(m, open(f"{CI}/guns/{g}_low.pkl", "wb")); print("LOW", g, len(m["tri"]))

objs = G.imp(f"{CI}/src/de.glb")
pts = np.concatenate([G.mesh_np(x, Matrix.Rotation(math.pi, 4, "Z"))["p"] for x in objs]); lo, hi = pts.min(0), pts.max(0); k = 0.30 / (hi[1] - lo[1])
T = Matrix.Scale(k, 4) @ Matrix.Translation((-(lo + hi) / 2).tolist()) @ Matrix.Rotation(math.pi, 4, "Z")
for o in objs:
    mw = T @ o.matrix_world; o.parent = None; o.matrix_world = mw
bpy.context.view_layer.update()
only(*objs); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.ops.object.join(); high = bpy.context.view_layer.objects.active; high.name = "high"
# moving groups by loose part (see the list printed by isl.py)
bpy.ops.object.duplicate(); low = bpy.context.view_layer.objects.active; low.name = "low"
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.remove_doubles(threshold=2e-5)
bpy.ops.mesh.separate(type="LOOSE"); bpy.ops.object.mode_set(mode="OBJECT")
bits = [o for o in bpy.context.selected_objects]
P = {"Body": [], "Slide": [], "Hammer": [], "Trigger": [], "Mag": []}
for o in bits:
    c = np.array([v.co[:] for v in o.data.vertices]); a, b = c.min(0), c.max(0)
    if a[1] < -0.10 and b[1] < -0.10 and b[2] > 0.06 and a[2] > 0.02 and b[0] < 0.007: key = "Hammer"
    elif a[2] > -0.005 and b[2] < 0.03 and a[1] > -0.042 and b[1] < -0.02: key = "Trigger"
    elif b[2] < -0.078: key = "Mag"
    elif a[2] > 0.0295: key = "Slide"
    else: key = "Body"
    P[key].append(o)
    n = len(o.data.polygons)
    tgt = max(12, min(n, int(17000 * (n / 460000) ** 0.75)))
    only(o); md = o.modifiers.new("d", "DECIMATE"); md.ratio = tgt / n; bpy.ops.object.modifier_apply(modifier="d")
lows = []
for k2, v in P.items():
    if not v: continue
    only(*v)
    if len(v) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = k2; lows.append(o)
    for p in o.data.polygons: p.use_smooth = True
    while o.data.uv_layers: o.data.uv_layers.remove(o.data.uv_layers[0])
    o.data.uv_layers.new(name="UVMap")
    o.data.materials.clear()
print("LOW de", {o.name: len(o.data.polygons) for o in lows})
only(*lows)
bpy.ops.object.shade_auto_smooth(angle=math.radians(40)) if hasattr(bpy.ops.object, "shade_auto_smooth") else None
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.003); bpy.ops.uv.select_all(action="SELECT"); bpy.ops.uv.average_islands_scale(); bpy.ops.uv.pack_islands(rotate=True, margin=0.003)
bpy.ops.object.mode_set(mode="OBJECT")
mat = bpy.data.materials.new("T0"); mat.use_nodes = True
for o in lows: o.data.materials.append(mat)
sc = bpy.context.scene; sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 8
res = {}


def bake(kind, size, typ):
    im = bpy.data.images.new(kind, size, size, float_buffer=True); im.colorspace_settings.name = "Non-Color"
    nt = mat.node_tree; n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; nt.nodes.active = n
    for i, o in enumerate(lows):
        only(high, o)
        bpy.ops.object.bake(type=typ, use_selected_to_active=True, cage_extrusion=0.0015, max_ray_distance=0.004, margin=8, use_clear=(i == 0), normal_space="TANGENT")
    a = np.empty(size * size * 4, np.float32); im.pixels.foreach_get(a); res[kind] = a.reshape(size, size, 4)


# emission swap: bake any Principled input as light
def emit(sock):
    for m in high.data.materials:
        nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
        e = nt.nodes.get("EM") or nt.nodes.new("ShaderNodeEmission"); e.name = "EM"
        for l in list(e.inputs[0].links): nt.links.remove(l)
        s = b.inputs[sock]
        if s.is_linked: nt.links.new(s.links[0].from_socket, e.inputs[0])
        else:
            v = s.default_value; e.inputs[0].default_value = tuple(v) if hasattr(v, "__len__") else (v, v, v, 1)
        nt.links.new(e.outputs[0], out.inputs[0])


for m in high.data.materials:
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"); print("DEMAT", m.name, {k: ("tex" if b.inputs[k].is_linked else b.inputs[k].default_value if not hasattr(b.inputs[k].default_value, "__len__") else tuple(round(x, 2) for x in b.inputs[k].default_value)) for k in ("Base Color", "Metallic", "Roughness", "Normal")})
bake("n", 2048, "NORMAL")
emit("Base Color"); bake("c", 2048, "EMIT")
emit("Metallic"); bake("m", 1024, "EMIT")
emit("Roughness"); bake("r", 1024, "EMIT")
bake("ao", 1024, "AO")


def save(a, name):
    h, w = a.shape[:2]; im = bpy.data.images.new(name, w, h); im.colorspace_settings.name = "Non-Color"
    o = np.ones((h, w, 4), np.float32); o[..., :3] = np.clip(a[..., :3], 0, 1); im.pixels.foreach_set(o.ravel()); im.filepath_raw = f"{CI}/tex/{name}.png"; im.file_format = "PNG"; im.save()


c = np.clip(res["c"][..., :3], 0, 1); save(np.where(c <= .0031308, c * 12.92, 1.055 * np.maximum(c, 1e-6) ** (1 / 2.4) - .055), "de_0")
save(res["n"], "de_0_n")
save(np.stack([res["m"][..., 0], 1 - res["r"][..., 0], res["ao"][..., 0]], -1), "de_0_m")
pickle.dump({o.name: {**G.mesh_np(o, Matrix.Identity(4)), "mats": ["T0"]} for o in lows}, open(f"{CI}/guns/de_low.pkl", "wb"))
print("DE done")
