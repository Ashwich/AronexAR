# Hand poses and reload animations for every gun, sampled at 30 fps.
import numpy as np, pickle
from rig import *
from gunspec import SPEC, CI

FPS = 30
I4 = np.eye(4)


def ease(x):
    x = min(1.0, max(0.0, x)); return x * x * (3 - 2 * x)


def key(ks, t):
    """Keyed matrices [(time, 4x4)], eased."""
    if t <= ks[0][0]: return ks[0][1]
    for (a, A), (b, B) in zip(ks, ks[1:]):
        if t <= b: return lerp_m(A, B, ease((t - a) / max(1e-6, b - a)))
    return ks[-1][1]


T = lambda x=0, y=0, z=0: mat(None, (x, y, z))


def about(p, R):
    """Rotation R around point p."""
    return T(*p) @ mat(R) @ T(*(-np.asarray(p, float)))


class Lib:
    """Source hands, taken from the arms file and the M4 file."""

    def __init__(self):
        cap = pickle.load(open(CI + "/capture.pkl", "rb"))
        self.arms = A = Arms(cap["arms"])
        self.ap, self.m4 = A.frames, cap["m4"]["clips"]
        nm = m4_names(list(self.m4["Draw"][0]["bones"]))
        rt = lambda fr, s: A.retarget(fr["bones"], s, nm[s])
        self.rifleR = rt(self.m4["Draw"][25], "R")
        self.rifleL = rt(self.m4["Draw"][25], "L")
        self.m4L = {c: [rt(f, "L") for f in self.m4[c]] for c in ("Reload", "Reload_Empty")}
        hold = self.m4["Reload_Empty"][23]
        self.rifleMag = A.moved(self.m4L["Reload_Empty"][23], inv(hold["parts"]["Mag1"]))     # as if the magazine were seated
        self.rifleSlap = self.m4L["Reload_Empty"][72]
        pf = lambda f, s: A.pose_from(self.ap[f]["bones"], s)
        self.pistolR, self.pistolRsafe = pf(0, "R"), pf(30, "R")
        self.down = pf(0, "L")
        self.pistolMag = A.moved(pf(34, "L"), inv(self.ap[34]["parts"]["mag"]))
        self.pistolOpen = pf(24, "L")
        self.pistolSlide = A.moved(pf(102, "L"), inv(self.ap[102]["parts"]["slide"]))


class Gun:
    def __init__(self, lib, gid, dist):
        self.lib, self.gid, self.s = lib, gid, SPEC[gid]
        A, s = lib.arms, self.s
        src = SPEC["m4"] if s["kind"] == "rifle" else None
        st = np.array(src["trig"]) if src else np.array([0, -0.030, 0.013])
        tilt = (s["grip"] - (src["grip"] if src else 0))
        # Grip more upright than the source's -> turn the hand with it, around the trigger.
        self.RM = T(*s["trig"]) @ mat(euler(x=-tilt if src else -tilt)) @ T(*(-st))
        r = A.moved(lib.rifleR if src else lib.pistolR, self.RM)
        self.R, self.fitR = A.fit_fingers(r, "R", dist, r=0.0055, rng=(-14, 20)) if gid not in ("m4", "de") else (r, {})
        if src:
            off = np.array(s["sup"]) - np.array(src["sup"])
            l = A.moved(lib.rifleL, T(*off))
            self.L, self.fitL = A.fit_fingers(l, "L", dist, keys=("point", "middle", "ring", "pink", "thumb")) if gid != "m4" else (l, {})
        else:
            # Pistols are fired one-handed like the sample: the free hand waits low, out of view.
            self.L, self.fitL = A.moved(lib.down, T(*(np.array(s["trig"]) - st))), {}
        self.st = st

    def hold_mag(self):
        """Hand wrapped around this gun's magazine, magazine seated."""
        s = self.s
        if s["kind"] == "rifle":
            return self.lib.arms.moved(self.lib.rifleMag, T(*(np.array(s["mag"]) - np.array(SPEC["m4"]["mag"]))))
        return self.lib.arms.moved(self.lib.pistolMag, T(*(np.array(s["mag"]) - np.array([0, -0.085, -0.088]))))

    # ---- clip from key lists
    def clip(self, dur, L, parts, G=None, ev=None, R=None):
        """L: [(t, pose, part or None)] - a pose tied to a part moves with it."""
        n = max(2, int(round(dur * FPS)) + 1)
        A = self.lib.arms
        out = dict(dur=dur, bones=[], parts={k: [] for k in parts}, G=[], ev=ev or {})
        for i in range(n):
            t = i / (n - 1)
            pm = {k: key(v, t) for k, v in parts.items()}
            at = lambda k: A.moved(k[1], pm[k[2]]) if k[2] else k[1]
            if t <= L[0][0]: l = at(L[0])
            else:
                for a, b in zip(L, L[1:]):
                    if t <= b[0]:
                        l = A.blend(at(a), at(b), ease((t - a[0]) / max(1e-6, b[0] - a[0]))); break
                else: l = at(L[-1])
            self.emit(out, l, R or self.R, pm, key(G, t) if G else I4)
        return out

    def emit(self, out, l, r, pm, G):
        A = self.lib.arms
        b = A.blank()
        Gi = inv(G)
        hip = np.array(self.s["hip"])
        # Shoulders stay with the body while the gun moves.
        sh = {"R": hip + np.array([0.19, -0.16, -0.20]), "L": hip + np.array([-0.17, -0.16, -0.22])}
        for s, p in (("R", r), ("L", l)):
            q = (Gi @ np.append(sh[s], 1))[:3]
            A.solve(b, s, p, q)
        out["bones"].append(b)
        for k, m in pm.items(): out["parts"][k].append(m)
        out["G"].append(G)


def tilt(g, x=0, y=0, z=0, dx=0, dy=0, dz=0):
    """Gun turned around its grip: x muzzle up, y rolled (top to the right), z muzzle left."""
    c = np.array(g.s["trig"]) + np.array([0, -0.02, 0])
    return T(dx, dy, dz) @ about(c, euler(x, y, z))


def source_clip(g, frames, Ls, Rs, partmap, dur, ev, gains=1.0):
    """A clip straight from a source file, resampled."""
    n = int(round(dur * FPS)) + 1
    out = dict(dur=dur, bones=[], parts={k: [] for k in partmap}, G=[], ev=ev)
    G0 = inv(frames[0]["G"])
    for i in range(n):
        f = i / (n - 1) * (len(frames) - 1); a = int(f); b = min(a + 1, len(frames) - 1); t = f - a
        l = g.lib.arms.blend(Ls[a], Ls[b], t); r = g.lib.arms.blend(Rs[a], Rs[b], t)
        pm = {k: lerp_m(fn(frames[a]), fn(frames[b]), t) for k, fn in partmap.items()}
        g.emit(out, l, r, pm, lerp_m(frames[a]["G"], frames[b]["G"], t))
    return out


def clips(g):
    lib, A, s, gid = g.lib, g.lib.arms, g.s, g.s.get("style", g.gid)
    C = {}
    L0 = g.L
    C["idle"] = g.clip(0.1, [(0, L0, None)], {})
    low = A.moved(L0, T(-0.06, -0.18, -0.26))
    if s["kind"] == "pistol" and gid in ("de", "n9", "p9"):
        off = T(*(np.array(s["trig"]) - g.st))
        moff = T(*(np.array(s["mag"]) - np.array([0, -0.085, -0.088])))
        conj = lambda M: off @ M @ inv(off)
        fr = lib.ap
        Rrel = lambda f: A.moved(A.pose_from(fr[f]["bones"], "R"), g.RM)

        def seq(a, b, dur, ev):
            F = [dict(fr[f], G=conj(fr[f]["G"])) for f in range(a, b + 1)]
            Ls = [A.moved(A.pose_from(fr[f]["bones"], "L"), off) for f in range(a, b + 1)]
            Rs = [dict(A.blend(g.R, g.R, 0), F={**g.R["F"], **{j: Rrel(f)["F"][j] for j in A.side["R"]["F"]["point"]}}) for f in range(a, b + 1)]
            pm = dict(Mag=lambda x: conj(x["parts"]["mag"]), Slide=lambda x: conj(x["parts"]["slide"]))
            return source_clip(g, F, Ls, Rs, pm, dur, ev)
        if gid == "de":      # heavy pistol: full magazine change, then a strong overhand rack
            C["reload"] = seq(12, 54, 1.75, dict(out=0.12, show=0.2, put=0.72))
            C["empty"] = seq(54, 126, 2.6, dict(out=0.06, put=0.40, rack=0.60))
        elif gid == "n9":    # fast change; the slide is let go with the thumb
            C["reload"] = seq(12, 54, 1.25, dict(out=0.12, put=0.72))
            e = seq(12, 54, 1.45, dict(out=0.12, put=0.72, rack=0.86))
            n = len(e["G"])
            e["parts"]["Slide"] = [T(0, -0.032 * (1 - ease((i / (n - 1) - 0.84) / 0.05)), 0) for i in range(n)]
            C["empty"] = e
        else:                # P9: the gun rolls over to drop the magazine, the hand feeds it from the side
            mh = g.hold_mag(); away = T(-0.10, -0.10, -0.26) @ mat(euler(x=-15)); dn = T(0, -0.022, -0.16)
            roll = tilt(g, x=24, y=30, z=12, dx=-0.01, dy=0.07, dz=0.075)
            P = [(0, I4), (0.10, I4), (0.24, T(0, -0.04, -0.30)), (0.25, away), (0.36, away), (0.50, dn), (0.60, T(0, -0.006, -0.045)), (0.68, I4), (1, I4)]
            Gk = [(0, I4), (0.14, roll), (0.66, roll), (0.74, tilt(g, x=14, y=14, dy=0.05, dz=0.05)), (1, I4)]
            C["reload"] = g.clip(1.5, [(0, L0, None), (0.12, low, None), (0.25, mh, "Mag"), (0.70, mh, "Mag"), (1, L0, None)], dict(Mag=P), Gk, dict(out=0.1, put=0.66))
            sl = A.moved(lib.pistolSlide, off @ T(0, 0.0, -0.012))
            Pe = [(t * 0.72, m) for t, m in P[:-1]] + [(1, I4)]
            rk = T(-0.01, 0.07, 0.0) @ conj(fr[102]["G"] @ inv(fr[54]["G"]))
            S = [(0, T(0, -0.026, 0)), (0.66, T(0, -0.026, 0)), (0.74, T(0, -0.034, 0)), (0.79, I4), (1, I4)]
            C["empty"] = g.clip(2.1, [(0, L0, None), (0.09, low, None), (0.18, mh, "Mag"), (0.50, mh, "Mag"), (0.63, sl, "Slide"), (0.75, sl, "Slide"), (0.84, A.moved(sl, T(-0.07, -0.09, -0.03)), None), (1, L0, None)],
                                dict(Mag=Pe, Slide=S), [(0, I4), (0.10, roll), (0.48, roll), (0.62, rk), (0.79, rk), (1, I4)], dict(out=0.07, put=0.48, rack=0.76))
        return C
    if gid == "m4":
        for c, src, d, ev in (("reload", "Reload", 2.2, dict(out=0.2, put=0.56, slap=0.69)), ("empty", "Reload_Empty", 2.6, dict(out=0.2, put=0.54, rack=0.79))):
            fr = lib.m4[src]; Ls = lib.m4L[src]
            C[c] = source_clip(g, fr, Ls, [g.R] * len(fr), dict(Mag=lambda x: x["parts"]["Mag1"], Bolt=lambda x: x["parts"]["Bolt"]), d, ev)
        return C
    if s["kind"] == "rifle" and gid != "b12":
        mh = g.hold_mag()
    if gid in ("ar7", "scar", "vx9"):
        bag = T(-0.10, -0.20, -0.34) @ mat(euler(x=-30, z=10))
        dn = T(0, -0.02, -0.19)
        if gid == "ar7":     # rifle: muzzle up, magazine rocked out forward, charging handle pulled
            G1 = tilt(g, x=17, y=20, z=8, dx=-0.02, dy=0.05, dz=0.075); rock = about(np.array([0, 0.15, -0.07]), euler(x=16)) @ T(0, 0, -0.03)
            P = [(0, I4), (0.16, I4), (0.21, rock), (0.31, bag), (0.40, bag), (0.54, dn), (0.62, about(np.array([0, 0.15, -0.07]), euler(x=10)) @ T(0, 0, -0.035)), (0.70, I4), (1, I4)]
            hb = np.array([-0.012, -0.015, 0.030])
        elif gid == "scar":  # battle rifle: gun canted hard left, straight pull down, side charging handle
            G1 = tilt(g, x=10, y=34, z=14, dx=-0.03, dy=0.07, dz=0.085)
            P = [(0, I4), (0.17, I4), (0.24, T(0, 0.004, -0.06)), (0.33, bag), (0.42, bag), (0.56, dn), (0.64, T(0, 0, -0.05)), (0.71, I4), (1, I4)]
            hb = np.array([-0.050, 0.060, 0.035])
        else:                # SMG: quick flick, empty magazine falls free, new one goes straight in
            G1 = tilt(g, x=26, y=18, z=2, dx=-0.03, dy=0.05, dz=0.085)
            P = [(0, I4), (0.08, I4), (0.22, T(0.03, -0.05, -0.42) @ mat(euler(x=30))), (0.23, bag), (0.34, bag), (0.48, dn), (0.58, T(0, 0, -0.05)), (0.66, I4), (1, I4)]
            hb = np.array([-0.030, 0.09, 0.012])
        g0 = 0.15 if gid != "vx9" else 0.30
        Lk = [(0, L0, None), (g0, mh if gid != "vx9" else A.moved(mh, bag), "Mag" if gid != "vx9" else None)] + ([(0.34, mh, "Mag")] if gid == "vx9" else []) + [(0.72, mh, "Mag")]
        dur = dict(ar7=2.2, scar=2.4, vx9=1.7)[gid]
        put = [t for t, m in P if t > 0.6 and np.allclose(m, I4)][0]
        C["reload"] = g.clip(dur, Lk + [(1, L0, None)], dict(Mag=P), [(0, I4), (0.16, G1), (0.70, G1), (0.77, tilt(g, x=12, y=12, z=5, dy=0.04, dz=0.05)), (1, I4)], dict(out=P[1][0] + 0.02, put=put - 0.02))
        # Empty: the same change, then the bolt is worked by hand.
        k = 0.70
        bk = -0.055
        fy = 0.22 if gid == "ar7" else 0.05
        pull = A.moved(lib.rifleSlap, T(*(hb - lib.rifleSlap["W"][:3, 3] - (lib.rifleSlap["W"][:3, :3] @ np.zeros(3)))) @ T(-0.055, -0.10, -0.02))
        B = [(0, T(0, bk if gid == "scar" else 0, 0)), (0.80, T(0, bk if gid == "scar" else 0, 0)), (0.86, T(0, bk, 0)), (0.885, I4), (1, I4)]
        Le = [(t * k, p, q) for t, p, q in Lk] + [(0.64, A.moved(pull, T(0, 0.02, 0)), None), (0.78, pull, None), (0.86, A.moved(pull, T(-0.004, bk, 0)), None), (0.91, A.moved(pull, T(-0.05, bk - 0.02, -0.02)), None), (1, L0, None)]
        Le = [x for i, x in enumerate(Le) if i == 0 or x[0] > Le[i - 1][0]]
        C["empty"] = g.clip(dur * 1.3, Le, dict(Mag=[(t * k, m) for t, m in P[:-1]] + [(1, I4)], Bolt=B),
                            [(0, I4), (0.11, G1), (0.49, G1), (0.62, tilt(g, x=8, y=14, z=3, dy=fy, dz=0.03)), (0.84, tilt(g, x=9, y=16, z=3, dy=fy - 0.01, dz=0.03)), (0.88, tilt(g, x=6, y=12, z=2, dy=fy, dz=0.02)), (1, I4)], dict(out=(P[1][0] + 0.02) * k, put=(put - 0.02) * k, rack=0.84))
        return C
    if gid == "m248":        # belt-fed: open the cover, swap the box, lay the belt, slam it shut, charge
        hinge = np.array([0, -0.295, 0.150])
        op = about(hinge, euler(x=36))
        G1 = tilt(g, x=6, y=8, z=6, dx=-0.02, dy=0.12, dz=-0.02); bag = T(-0.12, -0.18, -0.34) @ mat(euler(x=-10, z=12))
        top = A.moved(lib.rifleSlap, T(*(np.array([-0.075, -0.13, 0.150]) - lib.rifleSlap["W"][:3, 3])))
        lay = A.moved(top, T(0.0, 0.03, -0.02))
        C["reload"] = C["empty"] = g.clip(5.2, [(0, L0, None), (0.08, top, None), (0.16, A.moved(top, T(-0.02, -0.03, 0.10)), None), (0.24, mh, "Mag"), (0.56, mh, "Mag"), (0.64, lay, None), (0.72, A.moved(lay, T(0.01, 0.02, 0)), None), (0.78, A.moved(top, T(-0.02, -0.02, 0.10)), None), (0.84, A.moved(top, T(0, 0, 0.005)), None), (0.88, A.moved(top, T(0, 0, 0.005)), None), (1, L0, None)],
                                           dict(Mag=[(0, I4), (0.25, I4), (0.31, T(-0.06, 0.0, -0.07)), (0.38, bag), (0.44, bag), (0.52, T(-0.05, 0, -0.08)), (0.57, I4), (1, I4)], Cover=[(0, I4), (0.08, I4), (0.16, op), (0.77, op), (0.84, I4), (1, I4)]),
                                           [(0, I4), (0.07, G1), (0.24, tilt(g, x=10, y=18, z=10, dx=-0.02, dy=0.14, dz=0.055)), (0.56, tilt(g, x=10, y=18, z=10, dx=-0.02, dy=0.14, dz=0.055)), (0.64, G1), (0.82, G1), (0.85, tilt(g, x=3, y=8, z=5, dx=-0.02, dy=0.11, dz=-0.035)), (1, I4)], dict(open=0.10, out=0.27, put=0.555, rack=0.835))
        return C
    if gid == "b12":         # pump shotgun: one shell at a time into the tube
        port = np.array(s["port"])
        sh = A.moved(lib.rifleMag, T(*(port + np.array([0, -0.005, -0.075]) - np.array(SPEC["m4"]["mag"]) )))
        G1 = tilt(g, x=20, y=32, z=10, dx=-0.02, dy=0.04, dz=0.075)
        C["open"] = g.clip(0.3, [(0, L0, None), (1, A.moved(sh, T(-0.05, -0.08, -0.14)), None)], {}, [(0, I4), (1, G1)])
        pt = [(0, A.moved(sh, T(-0.05, -0.08, -0.14)), None), (0.45, A.moved(sh, T(0, -0.012, -0.02)), None), (0.68, A.moved(sh, T(0, 0.018, 0.012)), None), (1, A.moved(sh, T(-0.05, -0.08, -0.14)), None)]
        rnd = [(0, T(-0.05, -0.08, -0.14)), (0.45, T(0, -0.012, -0.02)), (0.68, T(0, 0.03, 0.02)), (0.69, T(0, 0, -5)), (1, T(0, 0, -5))]
        C["shell"] = g.clip(0.55, pt, dict(Round=rnd), [(0, G1), (0.6, G1), (0.68, tilt(g, x=21.5, y=32, z=10, dx=-0.02, dy=0.04, dz=0.079)), (1, G1)], dict(put=0.66))
        C["close"] = g.clip(0.3, [(0, A.moved(sh, T(-0.05, -0.08, -0.14)), None), (1, L0, None)], {}, [(0, G1), (1, I4)])
        bk = T(0, -0.085, 0)
        C["pump"] = g.clip(0.62, [(0, L0, "Pump"), (1, L0, "Pump")], dict(Pump=[(0, I4), (0.14, I4), (0.42, bk), (0.52, bk), (0.85, I4), (1, I4)]), [(0, I4), (0.4, tilt(g, x=4, y=-3)), (0.85, tilt(g, x=1)), (1, I4)], dict(rack=0.40))
        return C
    if gid == "ls":          # sniper: right hand works the bolt between shots
        knob = np.array([0.050, 0.030, -0.012])
        R0 = g.R
        up = about(np.array([0, 0.03, 0.0]), euler(y=-62)); bkk = T(0, -0.085, 0)
        # Hand moves from the grip to the bolt knob with a loose fist.
        w = R0["W"][:3, 3]
        Rb = dict(R0, W=mat(euler(y=-28, z=10) @ R0["W"][:3, :3], w + knob - np.array(s["trig"]) + np.array([0.030, -0.015, -0.010])))
        n = int(1.0 * FPS) + 1
        Bk = [(0, I4), (0.22, I4), (0.34, up), (0.50, bkk @ up), (0.56, bkk @ up), (0.70, up), (0.80, I4), (1, I4)]
        Gk = [(0, I4), (0.3, tilt(g, x=2, y=6)), (0.5, tilt(g, x=5, y=8, dy=-0.01)), (0.75, tilt(g, x=1, y=4)), (1, I4)]

        def bolt_clip(dur, a, b, extra=None):
            out = None; n = int(dur * FPS) + 1
            base = dict(dur=dur, bones=[], parts={"Bolt": [], **({"Mag": []} if extra else {})}, G=[], ev=dict(rack=a + (b - a) * 0.48))
            for i in range(n):
                t = i / (n - 1); u = min(1, max(0, (t - a) / (b - a)))
                bm = key(Bk, u)
                hold = A.moved(Rb, bm)
                r = A.blend(R0, hold, ease(u / 0.2) * (1 - ease((u - 0.82) / 0.18)))
                l, pm, G = L0, {"Bolt": bm}, key(Gk, u)
                if extra: l, pm["Mag"], G2 = extra(t); G = G @ G2
                g.emit(base, l, r, pm, G)
            return base
        C["bolt"] = bolt_clip(1.0, 0.0, 1.0)
        bag = T(-0.10, -0.20, -0.30) @ mat(euler(x=-25)); G1 = tilt(g, x=14, y=20, z=8, dx=-0.02, dy=0.04, dz=0.075)
        P = [(0, I4), (0.14, I4), (0.20, T(0, 0, -0.05)), (0.30, bag), (0.40, bag), (0.54, T(0, -0.01, -0.12)), (0.66, I4), (1, I4)]

        def mk(k):
            Pk = [(t * k, m) for t, m in P[:-1]] + [(1, I4)]
            Lk = [(0, L0, None), (0.13 * k, mh, "Mag"), (0.69 * k, mh, "Mag"), (min(1, 0.95 * k), L0, None)]
            Gq = [(0, I4), (0.13 * k, G1), (0.66 * k, G1), (0.9 * k, I4)]

            def f(t):
                m = key(Pk, t); at = lambda q: A.moved(q[1], m) if q[2] else q[1]; l = at(Lk[-1])
                for a, b in zip(Lk, Lk[1:]):
                    if t <= b[0]: l = A.blend(at(a), at(b), ease((t - a[0]) / (b[0] - a[0]))); break
                return l, m, key(Gq, t)
            return f
        C["reload"] = bolt_clip(2.3, 2.0, 3.0, mk(1.0)); C["reload"]["ev"] = dict(out=0.17, put=0.65)
        C["empty"] = bolt_clip(3.3, 0.70, 1.0, mk(0.70)); C["empty"]["ev"].update(out=0.12, put=0.46)
        return C
    if gid in ("kr", "ch"):  # revolvers: cylinder swings out, empties fall, fresh rounds go in, cylinder snaps shut
        hg = np.array(s["hinge"]); cyl = hg + np.array([0, 0, 0.03])
        op = about(hg, euler(y=-88 if gid == "kr" else -80))
        c_out = (op @ np.append(cyl, 1))[:3]
        base = lib.pistolMag
        hand = A.moved(base, T(*(c_out + np.array([-0.030, -0.075, -0.050]) - np.array([0, -0.085, -0.02]))))
        push = A.moved(hand, T(0.0, 0.10, 0.0))
        if gid == "kr":      # muzzle up, punch out the empties, speed-loader with all six
            U, D = tilt(g, x=50, y=14, z=6, dy=0.08, dz=0.03), tilt(g, x=12, y=18, z=10, dx=0.02, dy=0.13, dz=0.05)
            spin = about(np.array([0, 0, cyl[2]]), euler(y=0))
            Cy = [(0, I4), (0.10, I4), (0.18, op), (0.80, op), (0.87, I4), (1, I4)]
            L = [(0, L0, None), (0.14, A.moved(hand, T(-0.05, 0.02, -0.05)), None), (0.24, push, None), (0.30, A.moved(push, T(0, -0.025, 0)), None), (0.44, low, None), (0.52, A.moved(hand, T(-0.03, -0.10, -0.03)), None), (0.64, hand, None), (0.70, A.moved(hand, T(0, 0.012, 0)), None), (0.80, A.moved(hand, T(-0.03, 0.01, 0)), None), (0.87, A.moved(hand, T(0.03, 0.0, 0.02)), None), (1, L0, None)]
            Rn = [(0, T(0, 0, -5)), (0.44, T(0, 0, -5)), (0.45, T(c_out[0] - 0.03, c_out[1] - 0.14, c_out[2] - 0.05)), (0.52, T(c_out[0] - 0.02, c_out[1] - 0.10, c_out[2] - 0.02)), (0.64, T(c_out[0], c_out[1] - 0.030, c_out[2])), (0.70, T(c_out[0], c_out[1] - 0.004, c_out[2])), (0.71, T(0, 0, -5)), (1, T(0, 0, -5))]
            C["reload"] = C["empty"] = g.clip(2.5, L, dict(Cylinder=Cy, Round=Rn), [(0, I4), (0.14, U), (0.32, U), (0.46, D), (0.74, D), (0.84, tilt(g, x=4, y=12, dz=0.01)), (1, I4)], dict(open=0.11, out=0.25, put=0.69, rack=0.86))
        else:                # flick open, quick twist loader, flick shut with the wrist
            U, D = tilt(g, x=36, y=40, z=-8, dx=-0.02, dy=0.07, dz=0.03), tilt(g, x=20, y=6, z=14, dx=0.02, dy=0.13, dz=0.05)
            Cy = [(0, I4), (0.08, I4), (0.15, op), (0.84, op), (0.90, I4), (1, I4)]
            L = [(0, L0, None), (0.30, low, None), (0.44, A.moved(hand, T(-0.06, -0.08, -0.06)), None), (0.56, hand, None), (0.64, A.moved(hand, T(0, 0.01, 0)), None), (0.76, A.moved(hand, T(-0.08, -0.05, -0.08)), None), (1, L0, None)]
            Rn = [(0, T(0, 0, -5)), (0.33, T(0, 0, -5)), (0.34, T(c_out[0] - 0.07, c_out[1] - 0.14, c_out[2] - 0.10)), (0.44, T(c_out[0] - 0.05, c_out[1] - 0.10, c_out[2] - 0.05)), (0.56, T(c_out[0], c_out[1] - 0.030, c_out[2])), (0.64, T(c_out[0], c_out[1] - 0.004, c_out[2])), (0.65, T(0, 0, -5)), (1, T(0, 0, -5))]
            C["reload"] = C["empty"] = g.clip(2.1, L, dict(Cylinder=Cy, Round=Rn), [(0, I4), (0.12, tilt(g, x=10, y=-34, dz=0.02)), (0.22, U), (0.30, U), (0.42, D), (0.68, D), (0.80, tilt(g, x=10, y=-40, dz=0.02)), (0.90, tilt(g, x=2, y=22)), (1, I4)], dict(open=0.09, out=0.23, put=0.63, rack=0.89))
        return C
    raise ValueError(gid)
