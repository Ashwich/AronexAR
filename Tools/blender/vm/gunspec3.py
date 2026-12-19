# The v3 guns (Dec 2026 pack): parts, hand points and mounts. Gun space as in gunspec (muzzle +Y, up +Z, metres).
# Meshes come from E:/AronexAR-ci/v3/n/{g}.pkl (made by v3/tools/norm.py: oriented, scaled, decimated).
import pickle
import numpy as np

V3 = "E:/AronexAR-ci/v3/n"
GUNS = ["sea", "tent", "flame", "rpg", "asmg", "sty", "ak74", "ak74t", "leo", "apo", "sfr", "hpmg", "m12", "blast", "rep", "aby"]

RH = np.array([-0.10, -0.2575, 0.13])     # rifle: eye at the hip, from the trigger
PH = np.array([-0.07, -0.3175, 0.095])    # pistol
VH = np.array([-0.075, -0.34, 0.128])     # revolver


def R(style, trig, grip, sup, mag, sight, muzzle, eject, x=0.0, hip=None, ads=None, **k):
    t = np.array(trig, float)
    d = dict(kind="rifle", style=style, trig=tuple(t), grip=grip, sup=sup, mag=mag, muzzle=muzzle, eject=eject,
             hip=tuple(hip if hip is not None else (t[0] + RH[0], t[1] + RH[1], sight + 0.025)), ads=tuple(ads if ads is not None else (x, t[1] - 0.23, sight)))
    d.update(k); return d


def P(style, trig, grip, sight, muzzle, eject, mag=None, off=PH, ady=-0.3825, **k):
    t = np.array(trig, float)
    d = dict(kind="pistol", style=style, trig=tuple(t), grip=grip, muzzle=muzzle, eject=eject, hip=(t[0] + off[0], t[1] + off[1], sight + 0.01), ads=(0, t[1] + ady, sight))
    if mag: d["mag"] = mag
    d.update(k); return d


SPEC = {
    "ak74":  R("ar7", (0, -0.155, 0.03), 20, (0, 0.11, 0.045), (0, -0.03, -0.06), 0.128, (0, 0.47, 0.075), (0.03, -0.05, 0.09)),
    "ak74t": R("ar7", (0, -0.14, 0.035), 20, (0, 0.10, 0.05), (0, -0.02, -0.06), 0.14, (0, 0.47, 0.08), (0.03, -0.05, 0.095)),
    "sty":   R("vx9", (0.007, -0.083, 0.065), 15, (0.007, 0.09, 0.065), (0.007, 0.0, -0.10), 0.15, (0.007, 0.375, 0.084), (0.03, -0.02, 0.10), x=0.007),
    "sfr":   R("ar7", (0, -0.218, -0.06), 30, (0, 0.06, -0.06), (0, -0.12, -0.13), 0.095, (0, 0.575, 0.02), (0.04, -0.12, 0.05)),
    "blast": R("ar7", (0, -0.12, -0.01), 30, (0, 0.13, -0.025), (0, -0.04, -0.10), 0.108, (0, 0.425, 0.05), (0.03, -0.05, 0.06)),
    "asmg":  R("vx9", (0, -0.065, 0.035), 15, (0, 0.14, 0.05), (0, 0.03, -0.12), 0.172, (0, 0.31, 0.10), (0.03, -0.02, 0.11)),
    "aby":   R("ar7", (0, -0.05, -0.03), 20, (0, 0.20, 0.0), (0, 0.07, -0.09), 0.145, (0, 0.40, 0.07), (0.03, 0.0, 0.08)),
    "hpmg":  R("ar7", (0, -0.36, -0.03), 10, (0, -0.06, -0.10), (0, -0.22, -0.15), 0.21, (0, 0.575, 0.0), (0.05, -0.15, 0.05), hip=(-0.13, -0.69, 0.17), ads=(0, -0.62, 0.21)),
    "rep":   R("ar7", (0, -0.155, 0.0), 15, (0, 0.12, -0.02), (0, -0.35, 0.05), 0.192, (0, 0.525, 0.12), (0.04, -0.05, 0.10)),
    "flame": R("ar7", (0, -0.33, -0.04), 5, (0, -0.05, 0.08), (0, -0.33, -0.10), 0.17, (0, 0.525, 0.10), (0, -0.2, 0.1), hip=(-0.12, -0.70, 0.25), ads=(0, -0.62, 0.20)),
    "rpg":   R("ar7", (0, 0.32, -0.04), 10, (0, 0.45, 0.0), (0, 0.55, 0.025), 0.122, (0, 0.48, 0.025), (0, 0.2, 0.03), hip=(-0.10, 0.06, 0.17), ads=(-0.016, -0.05, 0.122)),
    "m12":   R("b12", (0, -0.155, 0.012), 25, (0, 0.27, 0.023), (0, -0.05, -0.02), 0.112, (0, 0.575, 0.075), (0.02, -0.06, 0.07), port=(0, -0.05, 0.025)),
    "tent":  P("p9", (0, -0.055, -0.04), 15, 0.09, (0, 0.15, 0.035), (0.02, 0.0, 0.06), mag=(0, -0.115, -0.06), ady=-0.3825),
    "leo":   P("kr", (0, -0.068, -0.035), 20, 0.07, (0, 0.15, 0.035), (0.02, -0.05, 0.03), off=VH, ady=-0.40, hinge=(-0.004, -0.035, 0.002)),
    "sea":   P("kr", (0, -0.095, -0.04), 30, 0.088, (0, 0.21, 0.05), (0.02, -0.08, 0.05), off=VH, ady=-0.40, hinge=(-0.004, -0.087, 0.016)),
    "apo":   P("ch", (0, -0.10, -0.05), 25, 0.085, (0, 0.18, 0.012), (0.02, -0.03, 0.05), off=VH, ady=-0.40, hinge=(-0.004, -0.02, 0.015)),
}

MOUNTS = {
    "ak74":  dict(rail=((0, -0.11, 0.114), "Body"), under=(0, 0.12, 0.045), laser=((0.028, 0.13, 0.075), (1, 0, 0))),
    "ak74t": dict(rail=((0, -0.10, 0.128), "Body"), laser=((0.03, 0.17, 0.10), (1, 0, 0))),
    "sty":   dict(rail=((0.007, -0.05, 0.1306), "Body"), laser=((0.03, 0.10, 0.09), (1, 0, 0)), buis=(0.007, (-0.13, 0.1306), (0.15, 0.1306))),
    "sfr":   dict(rail=((0, -0.10, 0.075), "Body"), under=(0, 0.10, -0.068), laser=((0.05, 0.10, 0.0), (1, 0, 0)), buis=(0.0, (-0.20, 0.075), (0.17, 0.047))),
    "blast": dict(rail=((0, -0.10, 0.088), "Body"), under=(0, 0.15, -0.03), laser=((0.04, 0.20, 0.03), (1, 0, 0)), buis=(0.0, (-0.20, 0.088), (0.26, 0.083))),
    "asmg":  dict(rail=((0, -0.06, 0.152), "Body"), laser=((0.035, 0.20, 0.08), (1, 0, 0)), buis=(0.0, (-0.09, 0.152), (0.10, 0.165))),
    "aby":   dict(rail=((0, -0.02, 0.125), "Body"), under=(0, 0.22, 0.0), laser=((0.04, 0.25, 0.04), (1, 0, 0)), buis=(0.0, (-0.10, 0.12), (0.30, 0.10))),
    "hpmg":  dict(laser=((0.06, 0.30, 0.06), (1, 0, 0))),
    "rep":   dict(rail=((0, -0.05, 0.167), "Body"), laser=((0.045, 0.30, 0.08), (1, 0, 0)), buis=(0.0, (-0.12, 0.174), (0.45, 0.145))),
    "flame": dict(),
    "rpg":   dict(),
    "m12":   dict(rail=((0, -0.10, 0.101), "Body"), laser=((0.02, 0.45, 0.05), (1, 0, 0))),
    "tent":  dict(rail=((0, 0.0, 0.075), "Body"), laser=((0, 0.08, -0.01), (0, 0, -1))),
    "leo":   dict(rail=((0, -0.03, 0.058), "Body"), laser=((0, 0.10, 0.005), (0, 0, -1))),
    "sea":   dict(rail=((0, -0.03, 0.077), "Body"), laser=((0, 0.10, 0.015), (0, 0, -1))),
    "apo":   dict(rail=((0, 0.09, 0.065), "Body"), laser=((0, 0.13, -0.015), (0, 0, -1))),
}


def _rocket(m):
    """RPG warhead: the loose rocket is laid along the tube, fins at the muzzle."""
    p = m["p"]; c = p.mean(0); u, s, vt = np.linalg.svd(p - c, full_matrices=False); a = vt[0]
    if a[1] < 0: a = -a
    b = np.array([0, 1.0, 0]); v = np.cross(a, b); cs = a @ b; K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    Rm = np.eye(3) + K + K @ K / (1 + cs)
    q = (p - c) @ Rm.T; lo, hi = q[:, 1].min(), q[:, 1].max()
    q = q - np.array([q[:, 0].mean(), lo + 0.57 * (hi - lo) - 0.475, q[:, 2].mean() - 0.025])
    m = dict(m); m["p"] = q; m["n"] = m["n"] @ Rm.T
    return m


def parts(g):
    import gunspec as G
    ms = pickle.load(open(f"{V3}/{g}.pkl", "rb"))
    st = lambda *pre: [m for m in ms if m["name"].startswith(pre)]
    ex = lambda *pre: [m for m in ms if not m["name"].startswith(pre)]
    J = lambda L: G.join(L)

    def cut(mesh, f):
        a, b = G.tri_pick(mesh, f); return a, b
    if g in ("ak74", "ak74t"):
        body = J([m for i, m in enumerate(ms) if i != 4])
        st_, body = cut(body, lambda c: c[:, 1] < -0.245)
        return dict(Body=body, Stock=st_, Mag=J([ms[4]]))
    if g == "sty":
        return dict(Body=J(ex("Kundak", "Okvir", "Okidac", "Reddot")), Stock=J(st("Kundak")), Mag=J(st("Okvir")), Trigger=J(st("Okidac")))
    if g == "sfr":
        body = J(ex("Object_7"))
        _, body = cut(body, lambda c: (c[:, 2] > 0.078) & (c[:, 1] > -0.31) & (c[:, 1] < 0.135))
        stock, body = cut(body, lambda c: c[:, 1] < -0.42)
        mag, body = cut(body, lambda c: (c[:, 1] > -0.175) & (c[:, 1] < -0.065) & (c[:, 2] < -0.06))
        return dict(Body=body, Stock=stock, Mag=mag, Trigger=J(st("Object_7")))
    if g == "blast":
        body = J(ms)
        _, body = cut(body, lambda c: (c[:, 2] > 0.093) & (c[:, 1] > -0.25) & (c[:, 1] < 0.06))
        stock, body = cut(body, lambda c: c[:, 1] < -0.25)
        mag, body = cut(body, lambda c: (c[:, 1] > -0.09) & (c[:, 1] < 0.02) & (c[:, 2] < -0.04))
        return dict(Body=body, Stock=stock, Mag=mag)
    if g in ("asmg", "aby"):
        body = J(ms)
        stock, body = cut(body, (lambda c: c[:, 1] < -0.13) if g == "asmg" else (lambda c: c[:, 1] < -0.25))
        mag, body = cut(body, (lambda c: (c[:, 1] > -0.01) & (c[:, 1] < 0.09) & (c[:, 2] < -0.01)) if g == "asmg" else (lambda c: (c[:, 1] > 0.02) & (c[:, 1] < 0.13) & (c[:, 2] < -0.03)))
        return dict(Body=body, Stock=stock, Mag=mag)
    if g == "hpmg":
        mag, body = cut(J(ms), lambda c: (c[:, 1] > -0.32) & (c[:, 1] < -0.12) & (c[:, 2] < -0.045))
        stock, body = cut(body, lambda c: c[:, 1] < -0.40)
        return dict(Body=body, Mag=mag, Stock=stock)
    if g == "rep":
        box = lambda m: m["p"][:, 1].min() > -0.45 and m["p"][:, 1].max() < -0.25 and m["p"][:, 2].min() > -0.01
        stk = lambda m: m["p"][:, 1].max() < -0.40
        return dict(Body=J([m for m in ms if not box(m) and not stk(m)]), Mag=J([m for m in ms if box(m)]), Stock=J([m for m in ms if stk(m)]))
    if g == "flame":
        for m in ms: m["p"] = m["p"] - np.array([0.066, 0, 0])
        return dict(Body=J(ms))
    if g == "rpg":
        return dict(Body=J(ex("rocket")), Mag=J([_rocket(m) for m in st("rocket")]))
    if g == "m12":
        return dict(Body=J(ex("corncob", "trigger", "stock")), Pump=J(st("corncob")), Trigger=J(st("trigger")), Stock=J(st("stock")))
    if g == "leo":
        return dict(Body=J(ex("defaultMaterial.004")), Cylinder=J(st("defaultMaterial.004")))
    if g == "sea":
        return dict(Body=J(ex("Pearls", "Petal")), Cylinder=J(st("Pearls", "Petal")))
    if g == "apo":
        cyl, body = cut(J(ms), lambda c: (c[:, 1] > -0.05) & (c[:, 1] < 0.008) & (c[:, 2] > 0.015) & (c[:, 2] < 0.078) & (np.abs(c[:, 0]) < 0.032))
        return dict(Body=body, Cylinder=cyl)
    return dict(Body=J(ms))
