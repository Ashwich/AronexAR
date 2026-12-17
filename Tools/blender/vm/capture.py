# Step 1: read the source animations (arms + pistol, M4 pack) and store every frame relative to the gun.
# Gun space everywhere: muzzle +Y, up +Z, right +X, metres.
import bpy, sys, math, pickle
import numpy as np
from mathutils import Matrix, Vector as V

SRC, OUT = sys.argv[sys.argv.index("--") + 1:]


def norm(m):
    """Matrix without scale."""
    l, r, s = m.decompose()
    return Matrix.Translation(l) @ r.to_matrix().to_4x4()


def np4(m):
    return np.array([list(r) for r in m])


def load(f):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=f"{SRC}/{f}.glb")
    for o in list(bpy.context.scene.objects):
        if o.name.startswith("Icosphere"):
            bpy.data.objects.remove(o)
    return bpy.context.scene


def mesh_np(o, C):
    """Corner-split mesh in space C: verts, normals, uv, tris."""
    me = o.data
    me.calc_loop_triangles()
    nv, nl = len(me.vertices), len(me.loops)
    co = np.empty(nv * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    cn = np.empty(nl * 3); me.corner_normals.foreach_get("vector", cn); cn = cn.reshape(-1, 3)
    vi = np.empty(nl, int); me.loops.foreach_get("vertex_index", vi)
    uv = np.zeros((nl, 2))
    if me.uv_layers:
        u = np.empty(nl * 2); me.uv_layers[0].data.foreach_get("uv", u); uv = u.reshape(-1, 2)
    t = np.empty(len(me.loop_triangles) * 3, int); me.loop_triangles.foreach_get("loops", t)
    M = np4(C @ o.matrix_world)
    key = np.concatenate([vi[:, None], np.round(cn * 500), np.round(uv * 8192)], 1).astype(np.int64)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inv = inv.ravel()
    p = co[vi[first]] @ M[:3, :3].T + M[:3, 3]
    N = np.linalg.inv(M[:3, :3])
    n = cn[first] @ N
    n /= np.maximum(1e-9, np.linalg.norm(n, axis=1, keepdims=True))
    tri = inv[t].reshape(-1, 3)
    if np.linalg.det(M[:3, :3]) < 0:
        tri = tri[:, ::-1]
    return dict(p=p, n=n, uv=uv[first], tri=tri, vi=vi[first], mat=o.data.materials[0].name if o.data.materials else "")


# ---------------------------------------------------------------- arms + pistol
sc = load("arms")
arm = bpy.data.objects["Object_5"]
base = bpy.data.objects["base_talon_0"]
sc.frame_set(0)
bpy.context.view_layer.update()
pts = [base.matrix_world @ v.co for v in base.data.vertices]
lo = V([min(p[k] for p in pts) for k in range(3)]); hi = V([max(p[k] for p in pts) for k in range(3)])
S = 0.0098
C0 = Matrix.Scale(S, 4) @ Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Translation(-(lo + hi) / 2)
B0 = base.matrix_world.copy()
names = [b.name for b in arm.data.bones]
parents = [names.index(b.parent.name) if b.parent else -1 for b in arm.data.bones]
Cr = Matrix.Scale(S, 4)
rest = np.array([np4(norm(Cr @ arm.matrix_world @ b.matrix_local)) for b in arm.data.bones])
am = bpy.data.objects["Object_72"]
arms_mesh = mesh_np(am, Cr)
W = np.zeros((len(am.data.vertices), len(names)))
for v in am.data.vertices:
    for g in v.groups:
        n = am.vertex_groups[g.group].name
        if n in names:
            W[v.index, names.index(n)] = g.weight
arms_mesh["w"] = W[arms_mesh["vi"]]
parts = ["slide", "hammer", "trigger", "mag", "bullet", "bullet2"]
talon = {n: mesh_np(bpy.data.objects[n + "_talon_0"], C0) for n in ["base"] + parts}
P0 = {n: bpy.data.objects[n + "_talon_0"].matrix_world.copy() for n in parts}
frames = []
for f in range(0, 217):
    sc.frame_set(f)
    bpy.context.view_layer.update()
    M = base.matrix_world @ B0.inverted()
    Gi = C0 @ M.inverted()
    frames.append(dict(
        bones=np.array([np4(norm(Gi @ arm.matrix_world @ arm.pose.bones[n].matrix)) for n in names]),
        parts={n: np4(norm(Gi @ bpy.data.objects[n + "_talon_0"].matrix_world @ P0[n].inverted() @ C0.inverted())) for n in parts},
        G=np4(norm(C0 @ M @ C0.inverted()))))
arms = dict(names=names, parents=parents, rest=rest, mesh=arms_mesh, talon=talon, frames=frames)

# ---------------------------------------------------------------- M4 pack
sc = load("m4")
main = bpy.data.objects["Main_M4_D_0"]
arm = bpy.data.objects["Object_4"]
m4names = [b.name for b in arm.data.bones]


def act(name):
    for o in sc.objects:
        if o.animation_data and o.animation_data.nla_tracks:
            for t in o.animation_data.nla_tracks:
                t.mute = t.name != name
            o.animation_data.action = None


act("Reload"); sc.frame_set(1); bpy.context.view_layer.update()
MI = main.matrix_world.copy()
loc = lambda n: MI.inverted() @ (bpy.data.objects[n].matrix_world @ (sum((v.co for v in bpy.data.objects[n].data.vertices), V()) / len(bpy.data.objects[n].data.vertices)))
fwd = (loc("Mag1_M4_D_0") - loc("Trigger_M4_D_0"))
bb = [V(c) for c in main.bound_box]
size = [max(c[k] for c in bb) - min(c[k] for c in bb) for k in range(3)]
ctr = sum(bb, V()) / 8
print("M4 local size", [round(x, 3) for x in size], "mag-trigger", [round(x, 3) for x in fwd])
ay = max(range(3), key=lambda k: size[k]); az = [k for k in range(3) if k != ay and size[k] > 0.1 * size[ay] + 0][0]
az = max([k for k in range(3) if k != ay], key=lambda k: size[k])
row_y = V([0, 0, 0]); row_y[ay] = 1 if fwd[ay] > 0 else -1
row_z = V([0, 0, 0]); row_z[az] = 1 if fwd[az] < 0 else -1       # magazine hangs below the trigger
row_x = row_y.cross(row_z)
sw = MI.to_scale()[0]
C = (Matrix((row_x, row_y, row_z)).to_4x4() @ Matrix.Translation(-ctr))
C = Matrix.Scale(sw, 4) @ C
m4parts = ["Mag1", "Mag2", "Bolt", "BoltCatch", "Trigger", "Safety"]
CM = C @ MI.inverted()
m4mesh = {"Main": mesh_np(main, CM)}
for n in m4parts:
    m4mesh[n] = mesh_np(bpy.data.objects[n + "_M4_D_0"], CM)
bul = [o for o in sc.objects if o.name.startswith("Bullet5_56x45mm_Bullet")]
m4mesh["BulletA"], m4mesh["BulletB"] = mesh_np(bul[0], CM), mesh_np(bul[1], CM)
PM = {n: bpy.data.objects[n + "_M4_D_0"].matrix_world.copy() for n in m4parts}
clips = {}
for clip, n in (("Reload", 88), ("Reload_Empty", 92), ("Draw", 26), ("Fire", 20), ("Holster", 14)):
    act(clip)
    fr = []
    for f in range(1, n + 1):
        sc.frame_set(f); bpy.context.view_layer.update()
        Gi = C @ main.matrix_world.inverted()
        fr.append(dict(
            bones={n: np4(norm(Gi @ arm.matrix_world @ arm.pose.bones[n].matrix)) for n in m4names},
            parts={n: np4(norm(Gi @ bpy.data.objects[n + "_M4_D_0"].matrix_world @ PM[n].inverted() @ CM.inverted())) for n in m4parts},
            G=np4(norm(CM @ main.matrix_world @ MI.inverted() @ CM.inverted()))))
    clips[clip] = fr
pickle.dump(dict(arms=arms, m4=dict(mesh=m4mesh, clips=clips)), open(OUT, "wb"))
for k, m in m4mesh.items():
    print("M4", k, m["p"].min(0).round(3), m["p"].max(0).round(3), len(m["tri"]))
for k, m in talon.items():
    print("TAL", k, m["p"].min(0).round(3), m["p"].max(0).round(3), len(m["tri"]))
ix = names.index
for f in (0, 36, 102):
    print("AP", f, "Rw", frames[f]["bones"][ix("R_wrist_027")][:3, 3].round(3), "Lw", frames[f]["bones"][ix("L_wrist_04")][:3, 3].round(3), "Rel", frames[f]["bones"][ix("R_elbow_026")][:3, 3].round(3), "tipR", frames[f]["bones"][ix("R_point_035")][:3, 3].round(3), "Rp3", frames[f]["bones"][ix("R_point3_034")][:3, 3].round(3))
for f in (0, 24, 60):
    b = clips["Reload"][f]["bones"]
    print("M4P", f, {k: b[k][:3, 3].round(3).tolist() for k in ("RightForeArm_04", "RightHand_05", "RightHandMiddle1_014", "RightHandMiddle4_017", "LeftForeArm_027", "LeftHand_028", "LeftHandMiddle1_037", "LeftHandThumb4_032")}, "mag", clips["Reload"][f]["parts"]["Mag1"][:3, 3].round(3))
