# What each gun is made of, where the hands go, and how it reloads.
# All numbers are in gun space (muzzle +Y, up +Z, right +X, metres), read off the side views made by grid.py.
import numpy as np
import pickle
from meshutil import sub, islands
from rig import mat, euler, inv, axis_rot

CI = "E:/AronexAR-ci/v2"


def join(ms):
    """Joins meshes; keeps one submesh per material."""
    mats = []
    P, N, U, U2, T, MI = [], [], [], [], [], []
    off = 0
    for m in ms:
        if not len(m["tri"]):
            continue
        mp = []
        for x in m["mats"]:
            if x not in mats: mats.append(x)
            mp.append(mats.index(x))
        P.append(m["p"]); N.append(m["n"]); U.append(m["uv"]); U2.append(m["uv2"]); T.append(m["tri"] + off)
        MI.append(np.array(mp)[np.minimum(m["mi"], len(mp) - 1)]); off += len(m["p"])
    return dict(p=np.concatenate(P), n=np.concatenate(N), uv=np.concatenate(U), uv2=np.concatenate(U2), tri=np.concatenate(T), mi=np.concatenate(MI), mats=mats)


def xf(m, M):
    q = dict(m); q["p"] = m["p"] @ M[:3, :3].T + M[:3, 3]; q["n"] = m["n"] @ M[:3, :3].T
    return q


def pick(m, f):
    """Splits a mesh: islands where f(lo, hi, n) is true, and the rest."""
    lab, cnt, lo, hi = islands(m)
    s = np.array([bool(f(lo[i], hi[i], cnt[i])) for i in range(len(cnt))])[lab]
    return sub(m, s), sub(m, ~s)


def raw(g):
    ms = pickle.load(open(f"{CI}/guns/{g}.pkl", "rb"))
    e = {}
    for m in ms:
        if "empties" in m: e = m["empties"]
    return [m for m in ms if "empties" not in m], e


def within(lo, hi, x=None, y=None, z=None):
    return all(r is None or (lo[k] >= r[0] and hi[k] <= r[1]) for k, r in enumerate((x, y, z)))


def glass(m, ring, drop=None):
    """Flat end faces inside a scope tube become see-through glass. ring = (z0, z1, half width, y ranges)."""
    t = m["p"][m["tri"]]; n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]); n /= np.maximum(1e-12, np.linalg.norm(n, axis=1, keepdims=True))
    c = t.mean(1); z0, z1, hw, ys = ring
    s = (np.abs(n[:, 1]) > 0.9) & (t[:, :, 2].min(1) > z0) & (t[:, :, 2].max(1) < z1) & (np.abs(t[:, :, 0] - hw[0]).max(1) < hw[1])
    s &= np.any([(c[:, 1] > a) & (c[:, 1] < b) for a, b in ys], axis=0)
    # only big faces: the rim's bevels stay metal
    m = dict(m); m["mats"] = list(m["mats"]) + ["Glass"]; m["mi"] = np.where(s, len(m["mats"]) - 1, m["mi"])
    if drop:      # inner walls across the tube would block the view through it
        xc, zc, r = drop
        d = (np.abs(n[:, 1]) > 0.5) & (np.hypot(t[:, :, 0] - xc, t[:, :, 2] - zc).max(1) < r) & (c[:, 1] > ys[0][0]) & ~s
        m["tri"], m["mi"] = m["tri"][~d], m["mi"][~d]
    return m


# Scopes, grips and the like taken off the guns: they become attachments (attach.py).  {gid: {name: mesh}}
REMOVED = {}


def tri_pick(m, f):
    """Splits a mesh by triangle centroids: f(c) -> bool per triangle."""
    c = m["p"][m["tri"]].mean(1); s = f(c)
    return sub(m, s), sub(m, ~s)


def _parts(g):
    """-> {part: mesh}. 'Stock' is left out of first person (it sits behind the eye)."""
    import gunspec3
    if g in gunspec3.GUNS:
        return {k: v for k, v in gunspec3.parts(g).items() if v is not None and len(v["tri"])}, {}
    ms, e = raw(g)
    by = {m["name"]: m for m in ms}
    if g == "m4":
        stock, main = pick(by["Main"], lambda lo, hi, n: hi[1] < -0.20)
        irons, main = pick(main, lambda lo, hi, n: lo[2] > 0.072 and lo[1] > -0.2 and hi[1] < -0.1)   # flip-up rear sight
        return dict(Body=join([main, by["BoltCatch"], by["Safety"]]), Irons=join([irons]), Stock=join([stock]), Mag=join([by["Mag1"], by["BulletA"]]), Bolt=join([by["Bolt"]]), Trigger=join([by["Trigger"]])), {}
    if g == "scar":
        R = mat(euler(x=180))
        ms = [xf(m, R) for m in ms]
        # drop the key-ring strap hanging off the stock
        P = dict(Body=[], Stock=[], Mag=[], Trigger=[])
        for m in ms:
            _, m = pick(m, lambda lo, hi, n: lo[1] < -0.38 and lo[2] < -0.09 and hi[1] < -0.37 and hi[2] - lo[2] < 0.16 and hi[0] - lo[0] < 0.03)
            a, m = pick(m, lambda lo, hi, n: hi[1] < -0.26 and hi[2] < 0.07)
            P["Stock"].append(a)
            a, m = pick(m, lambda lo, hi, n: within(lo, hi, None, (-0.10, 0.02), (-0.20, -0.02)) and lo[2] < -0.05)
            P["Mag"].append(a)
            a, m = pick(m, lambda lo, hi, n: within(lo, hi, None, (-0.142, -0.122), (-0.06, 0.0)))
            P["Trigger"].append(a)
            P["Body"].append(m)
        P = {k: join(v) for k, v in P.items()}
        P["Body"] = glass(P["Body"], (0.108, 0.140, (-0.0205, 0.0145), ((-0.222, -0.205), (0.045, 0.06))), (-0.0205, 0.1235, 0.0155))
        # The scope with its mount, and the angled fore-grip, come off: they are attachments now.
        scope, P["Body"] = pick(P["Body"], lambda lo, hi, n: lo[2] > 0.072 and lo[1] > -0.235 and hi[1] < 0.1)
        grip, P["Body"] = pick(P["Body"], lambda lo, hi, n: lo[1] > 0.09 and hi[1] < 0.235 and lo[2] < -0.012 and hi[2] < 0.0)
        REMOVED[g] = dict(scope=scope, grip=grip)
        return P, {}
    if g == "m248":
        m = ms[0]
        legs, m = pick(m, lambda lo, hi, n: lo[1] > 0.30 and hi[1] < 0.36 and hi[2] < 0.06)     # folded-down bipod legs hide the view
        stock, m = pick(m, lambda lo, hi, n: hi[1] < -0.32)
        box, m = pick(m, lambda lo, hi, n: within(lo, hi, None, (-0.08, 0.02), (-0.10, 0.065)) and lo[2] < 0.05)
        cover, m = pick(m, lambda lo, hi, n: lo[2] > 0.128 and hi[1] < 0.022 and lo[1] > -0.32 and not (lo[1] < -0.28 and hi[2] < 0.16))
        bolt, m = pick(m, lambda lo, hi, n: within(lo, hi, None, (-0.25, 0.02), (0.085, 0.135)) and lo[0] > 0.012 and hi[1] - lo[1] < 0.15)
        cover = glass(cover, (0.199, 0.253, (0, 0.027), ((-0.28, -0.27), (-0.058, -0.053))))
        # the scope and its mount sit on the cover's rail (rail teeth end at z 0.181)
        scope, cover = tri_pick(cover, lambda c: (((c[:, 2] > 0.1815) & (c[:, 1] > -0.215)) | ((c[:, 2] > 0.2) & (c[:, 1] > -0.295))) & (c[:, 1] < -0.04) & (np.abs(c[:, 0]) < 0.035))
        REMOVED[g] = dict(scope=scope)
        trig, m = pick(m, lambda lo, hi, n: within(lo, hi, (-0.006, 0.006), (-0.16, -0.10), (-0.012, 0.04)))
        return dict(Body=join([m]), Stock=join([stock]), Mag=join([box]), Cover=join([cover]), Bolt=join([bolt]) if len(bolt["tri"]) else None, Trigger=join([trig])), {}
    if g == "n9":
        S = 0.112
        c = np.array([0.444, 0, 0])
        for m in ms:
            m["p"] = (m["p"] + (c if not m["name"].startswith("Clip") else np.array([-0.5105 , 0, 0]))) * S
        by = {m["name"].split("_low")[0]: m for m in ms}
        return dict(Body=join([by["Frame"], by["Slide Stop"]]), Slide=join([by["Slide"], by["Ejector"]]), Hammer=join([by["Hammer"]]), Trigger=join([by["Trigger"]]), Mag=join([by["Clip"]])), {}
    if g == "de":
        d = pickle.load(open(f"{CI}/guns/de_low.pkl", "rb"))
        return d, {}
    if g in ("kr", "ch"):
        m = pickle.load(open(f"{CI}/guns/{g}_low.pkl", "rb"))
        y, z, r = ((-0.0035, 0.0515), -0.0275, 0.0305) if g == "kr" else ((-0.0605, 0.0055), -0.0175, 0.0275)
        c = m["p"][m["tri"]]
        rr = np.hypot(c[:, :, 0], c[:, :, 2] - z).max(1)
        s = (c[:, :, 1].min(1) > y[0]) & (c[:, :, 1].max(1) < y[1]) & (rr < r)
        m["mats"] = ["Tex"]

        def disc(x, yy, zz, rad, mat_, face):
            a = np.linspace(0, 2 * np.pi, 24, endpoint=False); q = np.stack([x + rad * np.cos(a), 0 * a + yy, zz + rad * np.sin(a)], 1)
            q = np.concatenate([q, [[x, yy, zz]]]); i = np.arange(24); tt = np.stack([i, (i + 1) % 24, 0 * i + 24], 1)
            if face < 0: tt = tt[:, ::-1]
            tt = tt[:, ::-1]
            return dict(name="d", p=q, n=np.tile([0.0, face, 0], (25, 1)), uv=q[:, ::2] * 8, uv2=q[:, ::2] * 0, tri=tt, mi=np.zeros(24, int), mats=[mat_])
        # The cut-out cylinder gets a back plate with six cartridge heads, and a front plate with bores.
        cap = [disc(0, y[0] + 0.0035, z, r * 0.86, "RMetal", -1), disc(0, y[1] - 0.0015, z, r * 0.80, "RMetal", 1)]
        for k in range(6):
            a = k * np.pi / 3 + 0.3; cx, cz = r * 0.55 * np.cos(a), z + r * 0.55 * np.sin(a)
            cap += [disc(cx, y[0] + 0.0028, cz, r * 0.19, "RBrass", -1), disc(cx, y[1] - 0.0009, cz, r * 0.17, "Bore", 1)]
        return dict(Body=join([sub(m, ~s)]), Cylinder=join([sub(m, s)] + cap)), e
    # The Blender-made guns: "Part@Parent" names give the moving groups.
    P = {}
    # Optics come off (attachments now); the SMG's fore-grip and suppressor stay but are copied for other guns.
    take = {"ls": dict(scope=("Scope", "ScopeLensF", "ScopeLensR", "ScopeRings")),
            "ar7": dict(dot=("Optic", "OpticDot", "OpticHood", "OpticKnob", "OpticLens", "OpticMount")),
            "vx9": dict(holo=("Optic", "OpticDot", "OpticLens"))}.get(g, {})
    copy = {"vx9": dict(vgrip=("Foregrip",), sup=("Suppressor", "SupRing"))}.get(g, {})
    REMOVED[g] = {k: join([m for m in ms if m["name"] in v]) for k, v in list(take.items()) + list(copy.items())}
    drop = {n for v in take.values() for n in v}
    ms = [m for m in ms if m["name"] not in drop]
    for m in ms:
        nm, _, par = m["name"].partition("@")
        k = par or nm
        k = k if k in ("Slide", "Mag", "Bolt", "Pump", "Trigger") else "Stock" if k in ("Stock", "BufferTube", "ButtPad") else "Body"
        P.setdefault(k, []).append(m)
    return {k: join(v) for k, v in P.items()}, e


def parts(g):
    """The gun's parts, plus fold-up iron sights ("Irons", hidden when an optic is fitted) where the gun has none."""
    P, e = _parts(g)
    ir = MOUNTS.get(g, {}).get("buis")
    if ir:
        import prims
        P["Irons"] = prims.buis(ir[1], ir[2], ir[0])
    return P, e


# Where attachments go.  rail: optic mount (x, y, top of rail) and the part it rides on; under: bottom of the fore-end at the
# support hand (grips); laser: mount point and the way the module faces; buis: (x, rear (y, z), front (y, z)) added iron sights.
MOUNTS = {
    "m4":   dict(rail=((-0.0034, -0.06, 0.0778), "Body"), under=(-0.0035, 0.14, 0.015), laser=((0.027, 0.17, 0.046), (1, 0, 0))),
    "scar": dict(rail=((-0.0171, -0.08, 0.0812), "Body"), under=(-0.020, 0.13, 0.0), laser=((0.007, 0.17, 0.036), (1, 0, 0)),
                 buis=(-0.0171, (-0.17, 0.0812), (0.20, 0.072))),
    "m248": dict(rail=((0.0, -0.16, 0.1806), "Cover"), under=(0.0, 0.13, 0.037), laser=((0.038, 0.17, 0.08), (1, 0, 0))),
    "ar7":  dict(rail=((0.0, 0.10, 0.0364), "Body"), under=(0.0, 0.32, -0.017), laser=((0.023, 0.36, 0.01), (1, 0, 0)),
                 buis=(0.0, (0.01, 0.0364), (0.46, 0.037))),
    "vx9":  dict(rail=((0.0, 0.07, 0.0364), "Body"), laser=((0.017, 0.12, 0.0), (1, 0, 0)),
                 buis=(0.0, (0.0, 0.0364), (0.16, 0.0364))),
    "ls":   dict(rail=((0.0, 0.09, 0.017), "Body")),
    "b12":  dict(laser=((0.012, 0.55, 0.012), (1, 0, 0))),
    "p9":   dict(rail=((0.0, 0.05, 0.018), "Slide"), laser=((0.0, 0.15, -0.007), (0, 0, -1))),
    "n9":   dict(rail=((0.0, -0.06, 0.030), "Slide"), laser=((0.0, 0.07, -0.011), (0, 0, -1))),
    "de":   dict(rail=((0.0, -0.05, 0.0798), "Slide"), laser=((0.0, 0.07, 0.021), (0, 0, -1))),
    "kr":   dict(rail=((0.0, -0.03, 0.037), "Body"), laser=((0.0, 0.15, -0.037), (0, 0, -1))),
    "ch":   dict(rail=((0.0, -0.06, 0.0253), "Body"), laser=((0.0, 0.15, -0.030), (0, 0, -1))),
}


# trig: trigger centre; grip: angle the grip leans back (deg); sup: where the support hand holds (underside of the fore-end)
# hip / ads: eye positions; muzzle; eject.  kind: which source hand is used for the right hand.
SPEC = {
    "m4": dict(kind="rifle", trig=(-0.0035, -0.094, -0.023), grip=29, sup=(0, 0.140, 0.018), mag=(-0.002, -0.009, -0.15), hip=(-0.105, -0.330, 0.130), ads=(-0.003, -0.3, 0.11), muzzle=(0, 0.436, 0.045), eject=(0.026, -0.03, 0.045)),
    "scar": dict(kind="rifle", trig=(0, -0.132, -0.040), grip=25, sup=(0, 0.13, -0.004), mag=(0, -0.030, -0.175), hip=(-0.105, -0.400, 0.130), ads=(-0.0171, -0.37, 0.1012), muzzle=(-0.020, 0.468, 0.021), eject=(0.028, -0.02, 0.03)),
    "m248": dict(kind="rifle", trig=(0, -0.133, 0.012), grip=20, sup=(0, 0.130, 0.040), mag=(0, -0.03, -0.09), hip=(-0.125, -0.470, 0.215), ads=(0, -0.45, 0.228), muzzle=(0, 0.522, 0.121), eject=(0.035, -0.10, 0.10)),
    "ar7": dict(kind="rifle", trig=(0, 0.0725, -0.045), grip=20, sup=(0, 0.320, -0.024), mag=(0, 0.125, -0.21), hip=(-0.100, -0.185, 0.085), ads=(0, -0.16, 0.0564), muzzle=(0, 0.657, 0), eject=(0.018, 0.085, 0.008)),
    "vx9": dict(kind="rifle", trig=(0, 0.0725, -0.045), grip=20, sup=(0, 0.158, -0.050), mag=(0, 0.10, -0.19), hip=(-0.100, -0.185, 0.085), ads=(0, -0.16, 0.0564), muzzle=(0, 0.347, -0.004), eject=(0.02, 0.08, 0.008)),
    "b12": dict(kind="rifle", trig=(0, 0.0725, -0.045), grip=20, sup=(0, 0.335, -0.048), hip=(-0.100, -0.185, 0.080), ads=(0, -0.2, 0.028), muzzle=(0, 0.632, 0.008), eject=(0.02, 0.085, 0.006), port=(0, 0.11, -0.045)),
    "ls": dict(kind="rifle", trig=(0, 0.0725, -0.045), grip=20, sup=(0, 0.290, -0.045), mag=(0, 0.13, -0.085), hip=(-0.115, -0.340, 0.105), ads=(0, -0.25, 0.064), muzzle=(0, 0.907, 0), eject=(0.02, 0.06, 0.008)),
    "de": dict(kind="pistol", trig=(0, -0.0335, 0.013), grip=0, mag=(0, -0.08, -0.085), hip=(-0.070, -0.365, 0.118), ads=(0, -0.43, 0.089), muzzle=(0, 0.152, 0.062), eject=(0.018, 0.0, 0.066)),
    "n9": dict(kind="pistol", trig=(0, -0.0215, -0.0165), grip=0, mag=(0, -0.074, -0.102), hip=(-0.070, -0.335, 0.085), ads=(0, -0.40, 0.029), muzzle=(0, 0.113, 0.012), eject=(0.015, -0.031, 0.027)),
    "p9": dict(kind="pistol", trig=(0, 0.0725, -0.045), grip=4, mag=(0, -0.007, -0.14), hip=(-0.070, -0.245, 0.050), ads=(0, -0.31, 0.0215), muzzle=(0, 0.19, 0), eject=(0.016, 0.095, 0.016)),
    "kr": dict(kind="pistol", trig=(0, 0.000, -0.088), grip=14, hip=(-0.075, -0.340, 0.040), ads=(0, -0.40, 0.030), muzzle=(0, 0.192, -0.010), eject=(0.02, 0.0, -0.02), hinge=(-0.004, 0.02, -0.058)),
    "ch": dict(kind="pistol", trig=(0, -0.040, -0.078), grip=12, hip=(-0.075, -0.380, 0.052), ads=(0, -0.44, 0.030), muzzle=(0, 0.192, -0.010), eject=(0.02, -0.03, -0.01), hinge=(-0.004, -0.03, -0.046)),
}


import gunspec3 as _g3
SPEC.update(_g3.SPEC); MOUNTS.update(_g3.MOUNTS)
