# Debug: side + top views of each gun with attachments placed the way PlayerWeapon does it.  python fitcheck.py
import numpy as np, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from PIL import Image, ImageDraw
import gunspec, prims, attach

R = {}
for g in ("scar", "m248", "ls", "ar7", "vx9"):
    gunspec.parts(g); R[g] = dict(gunspec.REMOVED[g])
A = {}
_save = attach.save


def grab(name, m, origin, markers, src=None, procedural=False):
    q = dict(m); q["p"] = m["p"] - np.asarray(origin, float); A[name] = q


attach.save = grab
attach.write = lambda *a, **k: 0
attach.main()

FIT = {   # optic shown, grip, muzzle, laser
    "m4": ("sc4", "vg", True, True), "scar": ("sc6", "ag", True, True), "m248": ("sc6", "vg", False, True),
    "ar7": ("sc4", "ag", True, True), "vx9": ("sc2", None, False, True), "ls": ("sc8", None, True, False),
    "b12": (None, None, False, True), "p9": ("rd", None, True, True), "n9": ("rd", None, True, True),
    "de": ("rd", None, True, True), "kr": ("rd", None, False, True), "ch": ("rd", None, False, True)}


def from_to(a, b):
    a = np.asarray(a, float) / np.linalg.norm(a); b = np.asarray(b, float) / np.linalg.norm(b)
    v = np.cross(a, b); c = a @ b
    if np.linalg.norm(v) < 1e-9: return np.eye(3) if c > 0 else -np.eye(3)
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx / (1 + c)


for g, (op, gr, mz, la) in FIT.items():
    P, _ = gunspec.parts(g); s = gunspec.SPEC[g]; mt = gunspec.MOUNTS.get(g, {})
    items = [(m, (90, 90, 100)) for k, m in P.items() if m is not None and k not in ("Stock",) and not (k == "Irons" and op)]
    if op:
        o = A[op]; items.append((prims.move(o, mt["rail"][0]), (220, 40, 40)))
    if gr:
        sup = s["sup"]; u = mt["under"]; y = sup[1] + (0.055 if gr == "vg" else -0.038)
        items.append((prims.move(A[gr], (u[0], y, u[2])), (40, 160, 40)))
    if mz:
        items.append((prims.move(A["sup"], s["muzzle"]), (40, 80, 220)))
    if la:
        p0, d = mt["laser"]; M = from_to((0, 0, -1), d); q = dict(A["las"]); q["p"] = A["las"]["p"] @ M.T + p0
        items.append((q, (230, 150, 0)))
    allp = np.concatenate([m["p"] for m, _ in items]); y0, y1 = allp[:, 1].min(), allp[:, 1].max()
    S = 1400 / (y1 - y0); ims = []
    for a, b in ((1, 2), (1, 0)):
        lb = allp[:, b].min(); h = int((allp[:, b].max() - lb) * S) + 20
        im = Image.new("RGB", (1420, h), (240, 240, 240)); d = ImageDraw.Draw(im)
        for m, col in items:
            t = m["p"][m["tri"]]
            order = np.argsort(t[:, :, 0 if b == 2 else 2].mean(1))
            for k in order:
                d.polygon([((v[a] - y0) * S + 10, h - 10 - (v[b] - lb) * S) for v in t[k]], fill=col)
        e = np.array(s["ads"])
        if op:
            e = np.array(mt["rail"][0]) + A[op]["p"].min(0) * 0 + np.array([0, 0, 0])
        ims.append(im)
    W = Image.new("RGB", (1420, sum(i.size[1] for i in ims)), "white"); yy = 0
    for i in ims: W.paste(i, (0, yy)); yy += i.size[1]
    W.thumbnail((1000, 1000)); W.save(f"E:/AronexAR-ci/fit_{g}.png")
print("done")
