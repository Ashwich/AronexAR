# Loads every gun into gun space (muzzle +Y, up +Z, right +X, metres) as corner-split numpy meshes.
import bpy, math, sys, pickle
import numpy as np
from mathutils import Matrix, Vector as V
sys.path.insert(0, __file__.replace("\\", "/").rsplit("/", 1)[0])

from meshutil import sub, islands

CI = "E:/AronexAR-ci"


def np4(m):
    return np.array([list(r) for r in m])


def mesh_np(o, C, evald=False):
    me = o.data
    me.calc_loop_triangles()
    nv, nl = len(me.vertices), len(me.loops)
    co = np.empty(nv * 3); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
    cn = np.empty(nl * 3); me.corner_normals.foreach_get("vector", cn); cn = cn.reshape(-1, 3)
    vi = np.empty(nl, int); me.loops.foreach_get("vertex_index", vi)
    uvs = []
    for k in range(2):
        u = np.zeros(nl * 2)
        if k < len(me.uv_layers):
            me.uv_layers[k].data.foreach_get("uv", u)
        uvs.append(u.reshape(-1, 2))
    nt = len(me.loop_triangles)
    t = np.empty(nt * 3, int); me.loop_triangles.foreach_get("loops", t)
    mi = np.empty(nt, int); me.loop_triangles.foreach_get("material_index", mi)
    M = np4(C @ o.matrix_world)
    key = np.concatenate([vi[:, None], np.round(cn * 300), np.round(uvs[0] * 8192), np.round(uvs[1] * 8192)], 1).astype(np.int64)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inv = inv.ravel()
    p = co[vi[first]] @ M[:3, :3].T + M[:3, 3]
    n = cn[first] @ np.linalg.inv(M[:3, :3])
    n /= np.maximum(1e-9, np.linalg.norm(n, axis=1, keepdims=True))
    tri = inv[t].reshape(-1, 3)
    if np.linalg.det(M[:3, :3]) < 0:
        tri = tri[:, ::-1]
    mats = [m.name.split(".")[0] if m else "Metal" for m in o.data.materials] or ["Metal"]
    return dict(name=o.name, p=p, n=n, uv=uvs[0][first], uv2=uvs[1][first], tri=tri, mi=mi, mats=mats, vi=vi[first])


def imp(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if path.endswith("fbx"):
        bpy.ops.import_scene.fbx(filepath=path)
    else:
        bpy.ops.import_scene.gltf(filepath=path)
    bpy.context.scene.frame_set(0)
    bpy.context.view_layer.update()
    return [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.name.startswith("Icosphere")]


def fit(meshes, length, top=None):
    """Scales to length; origin at the box centre."""
    p = np.concatenate([m["p"] for m in meshes]); lo, hi = p.min(0), p.max(0)
    k = length / (hi[1] - lo[1])
    for m in meshes:
        m["p"] = (m["p"] - (lo + hi) / 2) * k
    return meshes


def load(g):
    if g == "m4":
        d = pickle.load(open(CI + "/v2/capture.pkl", "rb"))["m4"]["mesh"]
        out = []
        for k, m in d.items():
            if k in ("Mag2", "BulletB"):
                continue
            out.append(dict(name=k, p=m["p"], n=m["n"], uv=m["uv"], uv2=m["uv"] * 0, tri=m["tri"], mi=np.zeros(len(m["tri"]), int), mats=["T1" if "Bullet" in k else "T0"]))
        return out
    if g == "m248":
        o = imp(CI + "/v2/src/m248.glb")
        ms = fit([mesh_np(x, Matrix.Rotation(math.pi, 4, "Z")) for x in o], 1.04)
        ms[0]["mats"] = ["T0"]
        return ms
    if g == "scar":
        o = imp(CI + "/v2/src/scar.glb")
        I = o[0].matrix_world.inverted()
        # local axes: +Z barrel or stock, +Y up
        ms = [mesh_np(x, Matrix(((-1, 0, 0, 0), (0, 0, 1, 0), (0, 1, 0, 0), (0, 0, 0, 1))) @ I) for x in o]
        T = {"Material__183": "T0", "Material__180": "T1", "Material__184": "T2"}
        for m in ms: m["mats"] = [T[x] for x in m["mats"]]
        return fit(ms, 0.93)
    if g == "n9":
        o = [x for x in imp(CI + "/v2/src/n9.glb") if "Plane001" not in x.name]
        fr = next(x for x in o if x.name.startswith("Frame"))
        I = fr.matrix_world.inverted()
        ms = [mesh_np(x, (x.matrix_world.inverted() if x.name.startswith("Clip") else I)) for x in o]
        for m in ms: m["mats"] = ["T0"]
        return ms
    if g == "de":
        o = imp(CI + "/v2/src/de.glb")
        return fit([mesh_np(x, Matrix.Rotation(math.pi, 4, "Z")) for x in o], 0.30)
    o = [x for x in imp(f"{CI}/g3/out/{g}.fbx")]
    out = []
    for x in o:
        q, skip = x, False
        while q is not None:
            nm = q.name.split("@")
            skip |= any(k in ("HandL", "HandR") for k in nm) or q.name.startswith(("HandL", "HandR", "Sleeve"))
            q = q.parent
        if not skip:
            m = mesh_np(x, Matrix.Identity(4))
            if len(m["tri"]): out.append(m)
    out.append({"empties": {x.name: tuple(x.matrix_world.translation) for x in bpy.context.scene.objects if x.type == "EMPTY"}})
    return out


if __name__ == "__main__":
    import os
    os.makedirs(CI + "/v2/guns", exist_ok=True)
    for g in sys.argv[sys.argv.index("--") + 1:]:
        pickle.dump(load(g), open(f"{CI}/v2/guns/{g}.pkl", "wb"))
        print("loaded", g)
