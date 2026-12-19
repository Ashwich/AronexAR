# Builds guns + clips and renders them from the player's eye and from the side.
import bpy, sys, math, pickle, os
import numpy as np
from mathutils import Vector as V, Matrix
from mathutils.bvhtree import BVHTree
sys.path.insert(0, __file__.replace("\\", "/").rsplit("/", 1)[0])
import anim, gunspec
from gunspec import SPEC, CI
from rig import inv

args = sys.argv[sys.argv.index("--") + 1:]
mode, gids = args[0], args[1:]
lib = anim.Lib()


def make_dist(P):
    ms = [m for k, m in P.items() if m is not None and k != "Stock"]
    vs, ts, o = [], [], 0
    for m in ms:
        vs.append(m["p"]); ts.append(m["tri"] + o); o += len(m["p"])
    vs, ts = np.concatenate(vs), np.concatenate(ts)
    b = BVHTree.FromPolygons(vs.tolist(), ts.tolist())

    def dist(p):
        q = V(p); loc, n, i, d = b.find_nearest(q)
        # inside test by parity of ray hits (robust on messy game meshes)
        c, org, dr = 0, q.copy(), V((1, 0.013, 0.021)).normalized()
        for _ in range(24):
            h, _, _, dd = b.ray_cast(org, dr)
            if h is None: break
            c += 1; org = h + dr * 1e-5
        return -d if c % 2 else d
    return dist


def scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; s = sc.display.shading; s.light = "STUDIO"; s.color_type = "TEXTURE"; s.show_backface_culling = False
    sc.world = bpy.data.worlds.new("W"); sc.world.color = (.62, .66, .72); s.background_type = "WORLD"; s.show_cavity = True
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.clip_start = .02
    return sc, cam


mats = {}


def material(n, gid):
    f = {"T": f"{gid}_{n[1:]}", "a": "arms"}.get(n[0], gid) if n != "Tex" else gid
    if n in ("Metal", "Polymer", "Accent", "Brass"): f = gid
    k = (n, gid)
    if k in mats: return mats[k]
    m = bpy.data.materials.new(n); m.use_nodes = True
    for p in (f"{CI}/tex/{f}.png", f"E:/AronexAR/Assets/AronexAR/Resources/GunTex/{f}.png"):
        if os.path.exists(p) and n not in ("Bore", "Glass", "Emit"):
            t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(p, check_existing=True); t.image.alpha_mode = "NONE"; m.node_tree.nodes.active = t; break
    if n == "Glass": m.diffuse_color = (.6, .8, .9, .15)
    if n[0] == "R": m.node_tree.nodes.active = None
    mats[k] = m
    return m


def obj(sc, name, m, gid):
    me = bpy.data.meshes.new(name); me.from_pydata(m["p"].tolist(), [], m["tri"].tolist())
    uv = me.uv_layers.new(name="u")
    if "Glass" in m["mats"]: m = dict(m); k = m["mi"] != m["mats"].index("Glass"); m["tri"], m["mi"] = m["tri"][k], m["mi"][k]; me.clear_geometry(); me.from_pydata(m["p"].tolist(), [], m["tri"].tolist()); uv = me.uv_layers.get("u") or me.uv_layers.new(name="u")
    for i, x in enumerate(m["mats"]): me.materials.append(material(x, gid))
    me.polygons.foreach_set("material_index", m["mi"])
    painted = np.array([x in ("Metal", "Polymer", "Accent", "Brass") for x in m["mats"]])[m["mi"]]
    l = m["tri"].ravel(); u = np.where(np.repeat(painted, 3)[:, None], m["uv2"][l], m["uv"][l])
    uv.data.foreach_set("uv", u.ravel()); me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    return o


def cyl_round(gid):
    """Loose rounds carried by the hand: a shotgun shell, or six rounds in a loader."""
    def c(r, y0, y1, x=0, z=0, k=14):
        a = np.linspace(0, 2 * np.pi, k, endpoint=False); P, Tt = [], []
        for y in (y0, y1): P += [(x + r * np.cos(t), y, z + r * np.sin(t)) for t in a]
        P += [(x, y0, z), (x, y1, z)]
        for i in range(k):
            j = (i + 1) % k; Tt += [(i, j, k + j), (i, k + j, k + i), (2 * k, j, i), (2 * k + 1, k + i, k + j)]
        return np.array(P, float), np.array(Tt)[:, ::-1]
    L = []
    if gid == "b12":
        L = [(c(0.0100, -0.030, -0.014), "Brass"), (c(0.0095, -0.014, 0.034), "ShellRed")]; L = [((p + np.array([0, 0.10, -0.062]), t), m) for (p, t), m in L]
    else:
        for i in range(6):
            a = i * np.pi / 3; L += [(c(0.0056, -0.018, 0.012, 0.0165 * np.cos(a), 0.0165 * np.sin(a), 10), "Brass"), (c(0.0048, 0.012, 0.020, 0.0165 * np.cos(a), 0.0165 * np.sin(a), 10), "Metal")]
        L += [(c(0.020, -0.030, -0.018, 0, 0, 18), "Polymer")]
    ms = []
    for (p, t), m in L:
        v = p[t].reshape(-1, 3); n = np.repeat(np.cross(p[t][:, 1] - p[t][:, 0], p[t][:, 2] - p[t][:, 0]), 3, 0); n /= np.maximum(1e-12, np.linalg.norm(n, axis=1, keepdims=True))
        ms.append(dict(p=v, n=n, uv=v[:, :2] * 8, uv2=v[:, :2] * 0, tri=np.arange(len(v)).reshape(-1, 3), mi=np.zeros(len(t), int), mats=["R" + m]))
    return gunspec.join(ms)


HIPYAW = dict(p9=-5, kr=-5, ch=-5, de=-5, n9=-5, tent=-5, leo=-5, sea=-5, apo=-5)


def build(gid):
    P, e = gunspec.parts(gid); P = {k: v for k, v in P.items() if v is not None and len(v["tri"])}
    sty = SPEC[gid].get("style", gid)
    if sty in ("b12", "kr", "ch"):
        P["Round"] = cyl_round(sty)
        if sty == "b12" and gid != "b12":     # the shell sits at this gun's loading port
            P["Round"] = dict(P["Round"]); P["Round"]["p"] = P["Round"]["p"] + np.array(SPEC[gid]["port"]) - np.array(SPEC["b12"]["port"])
    g = anim.Gun(lib, gid, make_dist({k: v for k, v in P.items() if k != "Round"}))
    return P, g, anim.clips(g)


def show(gid, P, g, C, shots, views, size=(480, 270)):
    sc, cam = scene(); mats.clear(); sc.render.resolution_x, sc.render.resolution_y = size
    ob = {k: obj(sc, k, m, gid) for k, m in P.items()}
    am = lib.arms.mesh; amm = dict(p=am["p"], tri=am["tri"], uv=am["uv"], uv2=am["uv"], mi=np.zeros(len(am["tri"]), int), mats=["arms"])
    ao = obj(sc, "arms", amm, gid)
    if "Round" in ob and "idle" in C: ob["Round"].hide_render = True
    s = SPEC[gid]; files = []
    for cn, t in shots:
        c = C[cn]; i = int(round(t * (len(c["G"]) - 1))); G = c["G"][i]
        v = lib.arms.skin(c["bones"][i]); v = v @ G[:3, :3].T + G[:3, 3]; ao.data.vertices.foreach_set("co", v.ravel()); ao.data.update()
        for k, o in ob.items():
            M = G @ (c["parts"][k][i] if k in c["parts"] else np.eye(4)); o.matrix_world = Matrix(M.tolist())
            o.hide_render = (k == "Stock") or (k == "Round" and k not in c["parts"])
        for vw in views:
            if vw == "fps":
                cam.data.type = "PERSP"; cam.data.sensor_fit = "VERTICAL"; cam.data.angle_y = math.radians(50); cam.location = s["hip"]; cam.rotation_euler = (math.radians(90), 0, math.radians(HIPYAW.get(gid, -9)))
            elif vw == "ads":
                cam.data.type = "PERSP"; cam.data.sensor_fit = "VERTICAL"; cam.data.angle_y = math.radians(50); cam.location = s["ads"]; cam.rotation_euler = (math.radians(90), 0, 0)
            else:
                cam.data.type = "ORTHO"; cam.data.ortho_scale = 0.30 if mode == "grip" else 0.75; d = {"L": V((-1, 0, 0)), "R": V((1, 0, 0)), "Q": V((-1, 0.7, 0.35)), "U": V((-.5, .3, -1))}[vw].normalized(); c0 = V(s["trig"]) + V((0, -0.02, -0.02)); cam.location = c0 + d * 2; cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
            f = f"{CI}/prev/p_{gid}_{cn}_{int(t*100):03d}_{vw}.png"; sc.render.filepath = f; bpy.ops.render.render(write_still=True); files.append(f)
    return files


if __name__ == "__main__":
    for gid in gids:
        P, g, C = build(gid)
        print("BUILT", gid, {k: len(m["tri"]) for k, m in P.items()}, "fit R", g.fitR, "L", g.fitL, "clips", {k: c["dur"] for k, c in C.items()})
        if mode == "grip": show(gid, P, g, C, [("idle", 0)], ["L", "R", "U"], (760, 430))
        elif mode == "idle": show(gid, P, g, C, [("idle", 0)], ["fps", "ads", "L", "R"])
        elif mode == "reload":
            cn = "empty" if "empty" in C else "shell"
            show(gid, P, g, C, [(cn, x / 11) for x in range(12)], ["fps"])
        elif mode == "save": pickle.dump((P, {k: SPEC[gid][k] for k in SPEC[gid]}, C), open(f"{CI}/guns/{gid}_built.pkl", "wb"))
