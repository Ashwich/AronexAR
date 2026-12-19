# Writes guns, arms and zombies as Resources/Rigs/<name>.bytes (read by Scripts/RigModel.cs).
#   python -X utf8 export.py            (system Python: numpy + PIL)
# Blender axes (x right, y forward, z up) become Unity's (x right, y up, z forward): swap y/z, flip the winding.
import numpy as np, pickle, struct, sys, os, shutil
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import anim
from rig import q_of, mat, inv
from gunspec import CI
from meshutil import sub

RES = "E:/AronexAR/Assets/AronexAR/Resources"
S = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], float)
GIDS = ["m4", "scar", "m248", "de", "n9", "p9", "vx9", "ar7", "b12", "ls", "kr", "ch"] + ["sea", "tent", "flame", "rpg", "asmg", "sty", "ak74", "ak74t", "leo", "apo", "sfr", "hpmg", "m12", "blast", "rep", "aby"]


class W:
    def __init__(self): self.b = []
    def i(self, v): self.b.append(struct.pack("<i", int(v)))
    def f(self, *v): self.b.append(struct.pack(f"<{len(v)}f", *[float(x) for x in v]))
    def s(self, t): e = t.encode(); self.b.append(struct.pack("<H", len(e)) + e)
    def a(self, x, t): assert np.isfinite(x).all(), "bad number in mesh data"; self.b.append(np.ascontiguousarray(x, t).tobytes())
    def save(self, n):
        os.makedirs(RES + "/Rigs", exist_ok=True); d = b"".join(self.b); open(f"{RES}/Rigs/{n}.bytes", "wb").write(d); return len(d)


def pq(Ms):
    """(n,4,4) -> int16 (n,7): position in 0.1 mm, quaternion in 1/32767."""
    Ms = np.asarray(Ms, float).reshape(-1, 4, 4); o = np.zeros((len(Ms), 7), np.int16)
    for k, M in enumerate(Ms):
        R = S @ M[:3, :3] @ S; assert abs(np.linalg.det(R) - 1) < 2e-2, np.linalg.det(R)
        u, _, v = np.linalg.svd(R)
        o[k, :3] = np.round(np.clip(S @ M[:3, 3], -3.27, 3.27) * 1e4); o[k, 3:] = np.round(q_of(u @ v) * 32767)
    return o


def boxuv(p, n, k):
    a = np.abs(n); ax = a.argmax(1)
    return np.where((ax == 0)[:, None], p[:, [1, 2]], np.where((ax == 1)[:, None], p[:, [0, 2]], p[:, [0, 1]])) * k


def mesh(w, name, m, pivot, mats, weights=None):
    w.s(name); w.f(*(S @ pivot)); w.i(len(m["p"]))
    w.a((m["p"] - pivot) @ S.T, "<f4"); w.a(np.round(m["n"] @ S.T * 32767), "<i2"); w.a(m["uv"], "<f4"); w.a(m["uv2"], "<f4")
    w.i(0 if weights is None else 1)
    if weights is not None:
        i = np.argsort(-weights, 1)[:, :4]; v = np.take_along_axis(weights, i, 1); v /= v.sum(1, keepdims=True); w.a(i, "u1"); w.a(v, "<f4")
    used = [k for k in range(len(mats)) if (m["mi"] == k).any()]
    w.i(len(used))
    for k in used:
        t = m["tri"][m["mi"] == k][:, [0, 2, 1]]; w.s(mats[k]); w.i(t.size); w.a(t, "<i4")


def write(name, markers, meshes, bones, clips):
    """meshes: (name, mesh, pivot, mats, weights) ; bones: (names, rest) ; clips: name -> dict(dur, move, ev, bones, G, parts)."""
    w = W(); w.b.append(b"ARIG"); w.i(1)
    w.i(len(markers))
    for k, v in markers.items(): w.s(k); w.f(*(S @ np.asarray(v, float)))
    w.i(len(meshes)); piv = {}
    for n, m, pv, mats, wt in meshes: mesh(w, n, m, pv, mats, wt); piv[n] = pv
    names, rest = bones; w.i(len(names))
    for n in names: w.s(n)
    if len(names): w.a(pq(rest), "<i2")
    w.i(len(clips))
    for n, c in clips.items():
        fr = len(c["bones"]); w.s(n); w.f(c["dur"], c.get("move", 0)); w.i(fr); nb = len(c["bones"][0]); w.i(nb)
        w.i(len(c.get("ev", {})))
        for k, t in c.get("ev", {}).items(): w.s(k); w.f(t)
        w.a(pq(c["bones"]), "<i2"); w.a(pq(c.get("G") or [np.eye(4)] * fr), "<i2")
        P = c.get("parts", {}); w.i(len(P))
        for k, Ms in P.items(): w.s(k); w.a(pq([M @ mat(None, piv[k]) for M in Ms]), "<i2")
    return w.save(name)


def gun(gid):
    P, s, C = pickle.load(open(f"{CI}/guns/{gid}_built.pkl", "rb")); ms = []
    for k, m in P.items():
        if m is None or not len(m["tri"]): continue
        lo, hi = m["p"].min(0), m["p"].max(0); pv = (lo + hi) / 2
        if k == "Trigger": pv = np.array([pv[0], pv[1], hi[2]])
        if k == "Round": pv = pv * 0
        m = dict(m); mats = []
        pbr = any(x == "Tex" or x[0] == "T" for x in m["mats"])
        for x in m["mats"]:
            if x == "Tex": mats.append("P:" + gid)
            elif x[0] == "T" and x[1:].isdigit(): mats.append(f"P:{gid}_{x[1:]}")
            else: mats.append(x)
        if pbr: m["uv2"] = boxuv(m["p"], m["n"], 8.0)
        ms.append((k, m, pv, mats, None))
    for c in C.values(): c["parts"] = {k: v for k, v in c["parts"].items() if k in [x[0] for x in ms]}
    import gunspec
    sp = gunspec.SPEC[gid]   # eye points etc. always from the spec (it is the source of truth)
    mk = {k: sp[k] for k in ("hip", "ads", "muzzle", "eject", "trig")}
    mt = gunspec.MOUNTS.get(gid, {})   # attachment points; the rail marker's name carries the part it rides on
    if "rail" in mt: mk["rail@" + mt["rail"][1]] = mt["rail"][0]
    if "under" in mt: mk["under"] = mt["under"]
    if "laser" in mt: mk["laser"], mk["laserdir"] = mt["laser"]
    if "sup" in sp: mk["sup"] = sp["sup"]
    n = write(gid, mk, ms, ([], []), C)
    print("GUN", gid, "tri", sum(len(m["tri"]) for m in P.values() if m), f"{n/1e6:.2f} MB", {k: c["dur"] for k, c in C.items()}, {k: sorted(c["ev"]) for k, c in C.items() if c["ev"]})


def arms():
    lib = anim.Lib(); A = lib.arms; m = A.mesh; wt = m["w"]; side = wt[:, 2:26].sum(1) > wt[:, 26:50].sum(1)
    out = []
    for n, f in (("ArmL", side), ("ArmR", ~side)):
        sel = f[m["tri"]].all(1); t = m["tri"][sel]; u, iv = np.unique(t, return_inverse=True)
        out.append((n, dict(p=m["p"][u], n=m["n"][u], uv=m["uv"][u], uv2=m["uv"][u], tri=iv.reshape(-1, 3), mi=np.zeros(len(t), int)), np.zeros(3), ["P:arms"], wt[u]))
    # Left hand around a grenade at the origin, arm coming from low on the left.
    from gunspec import SPEC
    g = A.moved(lib.rifleMag, mat(None, -np.array(SPEC["m4"]["mag"]))); b = A.blank(); A.solve(b, "L", g, np.array([-0.06, -0.48, -0.06]))
    n = write("arms", {}, out, (A.names, A.rest), dict(gren=dict(dur=0.1, bones=[b, b])))
    print("ARMS", sum(len(o[1]["tri"]) for o in out), f"{n/1e6:.2f} MB")


def zombie(f):
    Z = pickle.load(open(f"{CI}/guns/{f}_z.pkl", "rb")); names, par, rest, m = Z["names"], Z["par"], Z["rest"], Z["mesh"]
    # Bones that never move on their own (fingers, toes) are merged into their parent: fewer bones, same look.
    B = np.concatenate([np.array(c["bones"]) for c in Z["clips"].values()]); own = []
    for i, p in enumerate(par):
        if p < 0: own.append(i == Z["hips"]); continue
        r = np.linalg.inv(B[:, p]) @ B[:, i]; own.append(np.abs(r - np.linalg.inv(rest[p]) @ rest[i]).max() > 1e-4)
    own[Z["hips"]] = own[Z["head"]] = True
    def up(i):
        while not own[i] and par[i] >= 0: i = par[i]
        return i if own[i] else Z["hips"]
    keep = [i for i in range(len(names)) if own[i]]; wt = np.zeros((len(m["p"]), len(keep)))
    for i in range(len(names)): wt[:, keep.index(up(i))] += m["w"][:, i]
    for c in Z["clips"].values(): c["bones"] = [b[keep] for b in c["bones"]]
    idx = {v: k for k, v in enumerate(keep)}
    m = dict(m); m["uv2"] = m["uv"]; bad = ~np.isfinite(m["n"]).all(1); m["n"] = np.where(bad[:, None], [0, 1.0, 0], m["n"])
    up_ = [names[i] for i in keep if i in Z["upper"]]
    H = rest[Z["head"]][:3, 3]; top = m["p"][wt[:, idx[Z["head"]]] > 0.6]
    mk = dict(height=(0, 0, Z["height"]), headlo=top.min(0), headhi=top.max(0))
    nm = [("Hips" if i == Z["hips"] else "Head" if i == Z["head"] else "Spine" if i == Z["spine"] else ("U_" if i in Z["upper"] else "L_") + names[i]) for i in keep]
    n = write(f, mk, [("Body", m, np.zeros(3), ["P:" + x for x in m["mats"]], wt)], (nm, rest[keep]), Z["clips"])
    print("ZOMBIE", f, "tri", len(m["tri"]), "bones", len(keep), f"{n/1e6:.2f} MB", "head", np.round(top.min(0), 2), np.round(top.max(0), 2), np.round(H, 2))


def textures():
    from PIL import Image
    d = RES + "/GunTex"; os.makedirs(d, exist_ok=True); n = 0
    for f in os.listdir(CI + "/tex"):
        if not f.endswith(".png"): continue
        im = Image.open(f"{CI}/tex/{f}"); im.save(f"{d}/{f}", optimize=True); n += os.path.getsize(f"{d}/{f}")
    print("TEX", f"{n/1e6:.1f} MB")


if __name__ == "__main__":
    a = sys.argv[1:] or ["arms", "zombies", "tex"] + GIDS
    if "arms" in a: arms()
    if "zombies" in a: [zombie(f) for f in ("z1", "z2", "gore")]
    if "tex" in a: textures()
    for g in GIDS:
        if g in a: gun(g)
