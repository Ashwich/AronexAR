# Zombies: cut the triangle count, give the two without a skeleton one, animate all three.
# Same axes as the guns while working: forward +Y, up +Z, right +X, metres, feet at z = 0.
import bpy, sys, math, pickle
import numpy as np
from mathutils import Matrix
sys.path.insert(0, __file__.replace("\\", "/").rsplit("/", 1)[0])
import guns_load as G
from rig import unit, rot_between, mat, euler, inv, axis_rot

CI = "E:/AronexAR-ci/v2"
Z180 = Matrix.Rotation(math.pi, 4, "Z")


from mathutils.kdtree import KDTree
SRC = {}       # object -> normals of the full-detail surface


def smooth_normals(o, m, T):
    """Shade the reduced mesh with the normals of the original one."""
    if o.name not in SRC: return m
    kd, N = SRC[o.name]; M = np.array(T @ o.matrix_world); A = np.linalg.inv(M)[:3, :3]
    L = np.c_[m["p"], np.ones(len(m["p"]))] @ np.linalg.inv(M).T
    ln = m["n"] @ M[:3, :3]; ln /= np.linalg.norm(ln, axis=1, keepdims=True); out = []
    for q, n in zip(L[:, :3], ln):
        a = np.array([N[i] / (dd + 1e-4) for _, i, dd in kd.find_n(q, 6) if N[i] @ n > 0.3])
        out.append(a.sum(0) if len(a) else n)
    n = np.array(out) @ A; m["n"] = n / np.maximum(1e-9, np.linalg.norm(n, axis=1, keepdims=True)); return m


def only(*o):
    bpy.ops.object.select_all(action="DESELECT")
    for x in o: x.select_set(True)
    bpy.context.view_layer.objects.active = o[-1]


def prep(f, height, tris, matname, drop=()):
    objs = G.imp(f"{CI}/src/{f}.glb")
    for o in [o for o in objs if any(o.name.startswith(d) for d in drop)]:
        bpy.data.objects.remove(o, do_unlink=True)
    objs = [o for o in objs if o.name in bpy.data.objects]
    sc = bpy.context.scene
    sc.frame_set(1); bpy.context.view_layer.update()
    P = []
    dg = bpy.context.evaluated_depsgraph_get()
    for o in objs:
        e = o.evaluated_get(dg); P.append(np.array([tuple(e.matrix_world @ v.co) for v in e.data.vertices]))
    P = np.concatenate(P); lo, hi = P.min(0), P.max(0); k = height / (hi[2] - lo[2])
    T = Matrix.Scale(k, 4) @ Z180 @ Matrix.Translation((-(lo[0] + hi[0]) / 2, -(lo[1] + hi[1]) / 2, -lo[2]))
    tot = sum(len(o.data.polygons) for o in objs)
    out = []; SRC.clear()
    for o in objs:
        n = len(o.data.polygons)
        only(o)
        for m in list(o.modifiers):
            if m.type == "ARMATURE": m.show_viewport = False
        if tot > tris * 1.1:
            bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT"); bpy.ops.mesh.remove_doubles(threshold=1e-5); bpy.ops.object.mode_set(mode="OBJECT")
            kd = KDTree(len(o.data.vertices))
            for v in o.data.vertices: kd.insert(v.co, v.index)
            kd.balance(); SRC[o.name] = (kd, np.array([tuple(v.normal) for v in o.data.vertices]))
            md = o.modifiers.new("d", "DECIMATE"); md.ratio = max(0.01, tris / tot * (1 if n > 5000 else 0.6)); bpy.ops.object.modifier_move_to_index(modifier="d", index=0); bpy.ops.object.modifier_apply(modifier="d")
        for p in o.data.polygons: p.use_smooth = True
        out.append(o)
    print("ZPREP", f, tot, "->", sum(len(o.data.polygons) for o in out), "scale", k)
    return out, T


def skin_np(o, T, names):
    m = G.mesh_np(o, T)
    # vertex of every split corner, to look up weights
    W = np.zeros((len(o.data.vertices), len(names)))
    for v in o.data.vertices:
        for g in v.groups:
            nme = o.vertex_groups[g.group].name
            if nme in names: W[v.index, names.index(nme)] = g.weight
    m["w"] = W[m["vi"]]; smooth_normals(o, m, T)
    return m


def joinz(ms):
    import gunspec
    w = np.concatenate([m["w"] for m in ms]); j = gunspec.join(ms); j["w"] = w
    return j


def top4(w):
    s = np.sort(w, 1)[:, -4][:, None]; w = np.where(w >= s, w, 0)
    return w / np.maximum(1e-9, w.sum(1, keepdims=True))


# ------------------------------------------------------------------ own skeleton for unrigged models
def seg_dist(p, a, b):
    ab = b - a; t = np.clip(((p - a) @ ab) / max(1e-9, ab @ ab), 0, 1)
    return np.linalg.norm(p - (a + t[:, None] * ab), axis=1)


def auto_weights(m, J, segs, gate):
    """segs: bone -> (from, to, radius). Weight by distance measured in bone radii, then smoothed over the surface."""
    p = m["p"]; names = list(segs)
    D = np.stack([seg_dist(p, J[a], J[b]) / r for a, b, r in segs.values()], 1)
    for i, n in enumerate(names):
        if n in gate: D[~gate[n](p), i] = 99
    D0 = D.min(1, keepdims=True)
    w = np.exp(-((D - D0) / 0.30) ** 2 * 1.2) * (D < 90)
    w /= w.sum(1, keepdims=True)
    _, inv_ = np.unique(np.round(p * 1e4).astype(int), axis=0, return_inverse=True); inv_ = inv_.ravel(); n = inv_.max() + 1
    W = np.zeros((n, len(names))); c = np.bincount(inv_, minlength=n)[:, None]; np.add.at(W, inv_, w); W /= c
    t = inv_[m["tri"]]; E = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]]); E = np.concatenate([E, E[:, ::-1]])
    deg = np.bincount(E[:, 0], minlength=n)[:, None]
    for _ in range(6):
        A = np.zeros_like(W); np.add.at(A, E[:, 0], W[E[:, 1]]); W = 0.5 * W + 0.5 * A / np.maximum(1, deg)
    m["w"] = W[inv_]
    return names


# ------------------------------------------------------------------ animation
class Body:
    """roles -> bone; the remaining bones ride along with their parent."""

    def __init__(self, names, par, rest, roles, spine):
        self.names, self.par, self.rest, self.r, self.spine = names, par, rest, roles, spine
        self.p = lambda n: rest[names.index(n)][:3, 3]
        self.order = sorted(range(len(names)), key=lambda i: self.depth(i))

    def depth(self, i):
        d = 0
        while self.par[i] >= 0: i = self.par[i]; d += 1
        return d

    def pose(self, hip_off, hip_R, spine_R, neck_R, head_R, arms, feet, toe):
        """arms[s] = (upper dir, fore dir, hand dir) ; feet[s] = ankle position ; toe[s] = foot pitch (deg)."""
        R, N = self.r, self.names.index
        D, X = {}, {}       # global rotation (delta from bind) and position
        ph = self.p(R["hips"])
        for i in self.order:
            n, pr = self.names[i], self.par[i]
            if n == R["hips"]:
                D[i], X[i] = hip_R, np.array(hip_off, float); continue
            if pr < 0:
                D[i], X[i] = np.eye(3), self.rest[i][:3, 3].copy(); continue
            D[i] = D[pr]; X[i] = X[pr] + D[pr] @ (self.rest[i][:3, 3] - self.rest[pr][:3, 3])
            if n in self.spine: D[i] = spine_R[self.spine.index(n)] @ D[pr]
            elif n == R["neck"]: D[i] = neck_R @ D[pr]
            elif n == R["head"]: D[i] = head_R @ D[pr]
            for s in "LR":
                U, F, H = R["arm" + s]
                T, S, K = R["leg" + s]
                if n == U: D[i] = rot_between(D[pr] @ (self.p(F) - self.p(U)), arms[s][0]) @ D[pr]
                elif n == F: D[i] = rot_between(D[pr] @ (self.p(H) - self.p(F)), arms[s][1]) @ D[pr]
                elif n == T:
                    a, b = np.linalg.norm(self.p(S) - self.p(T)), np.linalg.norm(self.p(K) - self.p(S))
                    v = feet[s] - X[i]; L = min(np.linalg.norm(v), (a + b) * 0.998); v = unit(v)
                    c = (a * a + L * L - b * b) / (2 * a * L); side = 1 if s == "R" else -1
                    pole = unit(hip_R @ np.array([0.18 * side, 1, 0])); pole = unit(pole - v * (pole @ v))
                    knee = X[i] + v * a * c + pole * a * math.sqrt(max(0, 1 - c * c)); self._k = getattr(self, "_k", {}); self._k[s] = (knee, X[i] + v * L)
                    D[i] = rot_between(D[pr] @ (self.p(S) - self.p(T)), knee - X[i]) @ D[pr]
                elif n == S: D[i] = rot_between(D[pr] @ (self.p(K) - self.p(S)), self._k[s][1] - self._k[s][0]) @ D[pr]
                elif n == K:
                    yaw = euler(z=(-8 if s == "R" else 8)); D[i] = hip_R @ yaw @ euler(x=toe[s]) @ self.foot0[s]
        return np.array([mat(D[i] @ self.rest[i][:3, :3], X[i]) for i in range(len(self.names))])


def d(x, y, z):
    return unit(np.array([x, y, z], float))


def lerp(a, b, t):
    return a * (1 - t) + b * t


def sm(x):
    x = min(1, max(0, x)); return x * x * (3 - 2 * x)


def make_clips(B, H, st):
    """st: style numbers for this zombie."""
    R = B.r; hz = B.p(R["hips"])[2]; ank = {s: B.p(R["leg" + s][2]) for s in "LR"}; az = min(ank["L"][2], ank["R"][2])
    leg = np.linalg.norm(B.p(R["legL"][0]) - B.p(R["legL"][1])) + np.linalg.norm(B.p(R["legL"][1]) - B.p(R["legL"][2]))
    stand = az + leg * st["stand"]; hipoff = hz - B.p(R["legL"][0])[2]
    wid = {"L": -st["wide"], "R": st["wide"]}; ns = len(B.spine)

    def build(n, fn, loop, dur, **kw):
        fr = [B.pose(*fn(i / n if loop else i / (n - 1))) for i in range(n + (1 if loop else 0))]
        return dict(dur=dur, bones=fr, **kw)

    def gait(stride, lift, lean, sway, bob, arms, limp=0.0, hd=10):
        def f(p):
            feet, toe = {}, {}
            for s, o in (("L", 0.0), ("R", 0.5)):
                q = (p + o) % 1.0; k = 0.62        # share of the cycle the foot is on the floor
                l = lift * (1 - limp if s == "R" else 1)
                if q < k: y, z, t = stride * (0.5 - q / k), 0, lerp(8, -22, sm((q / k - 0.55) / 0.45)) if q / k > 0.55 else lerp(10, 0, sm(q / k / 0.15)) * 1.0
                else: u = (q - k) / (1 - k); y, z, t = stride * (-0.5 + sm(u)), l * math.sin(u * math.pi), lerp(-35, 12, sm(u))
                feet[s] = np.array([wid[s], y, az + z + (abs(t) * 0.0006 if q < k else 0)]); toe[s] = t
            a = 2 * math.pi * p
            hip = np.array([sway * math.sin(a), 0.0, stand + hipoff + bob * math.cos(2 * a) - bob])
            hr = euler(y=3.5 * math.sin(a), z=6 * math.sin(a), x=-lean * 0.25)
            sr = [euler(x=-lean * 0.75 / ns, z=-9 * math.sin(a) / ns, y=-4 * math.sin(a) / ns)] * ns
            return hip, hr, sr, euler(x=lean * 0.45, y=3 * math.sin(a)), euler(x=lean * 0.3 + 4 * math.sin(2 * a), y=hd * math.sin(a), z=hd * 0.6 * math.cos(a)), arms(a), feet, toe
        return f
    C = {}
    sw = math.sin
    reach = lambda a: {"L": (d(-.28, .85 + .1 * sw(a), -.42 + .12 * sw(a)), d(.14, .95, .10 + .1 * sw(a)), None), "R": (d(.30, .62, -.72 - .12 * sw(a)), d(-.16, .95, -.10 - .1 * sw(a)), None)}
    hang = lambda a: {"L": (d(-.28, .10 + .35 * sw(a), -.95), d(-.05, .55 + .2 * sw(a), -.85), None), "R": (d(.28, .10 - .35 * sw(a), -.95), d(.05, .55 - .2 * sw(a), -.85), None)}
    pump = lambda a: {"L": (d(-.35, -.10 + .75 * sw(a), -.75), d(.10, .95, .15 + .4 * sw(a)), None), "R": (d(.35, -.10 - .75 * sw(a), -.75), d(-.10, .95, .15 - .4 * sw(a)), None)}
    claw = lambda a: {"L": (d(-.75, .30 + .2 * sw(a), -.62), d(.05, .75, -.60 + .1 * sw(a)), None), "R": (d(.75, .30 - .2 * sw(a), -.62), d(-.05, .75, -.60 - .1 * sw(a)), None)}
    A = dict(reach=reach, hang=hang, pump=pump, claw=claw)
    stride = st["stride"] * leg
    C["walk"] = build(36, gait(stride, 0.10 * leg, st["lean"], st["sway"], 0.02 * leg, A[st["arms"]], limp=st["limp"]), True, 1.2, move=stride / 0.62)
    if st.get("run"):
        rs = 1.25 * leg
        C["run"] = build(24, gait(rs, 0.24 * leg, 24, 0.02, 0.035 * leg, pump, hd=6), True, 0.6, move=rs / 0.62)

    def idle(p):
        a = 2 * math.pi * p
        feet = {"L": np.array([wid["L"] * 1.1, 0.10 * leg, az]), "R": np.array([wid["R"] * 1.1, -0.12 * leg, az])}
        ln = st["lean"]
        return np.array([0.02 * sw(a), 0, stand + hipoff - 0.01 + 0.006 * sw(2 * a)]), euler(x=-ln * .2, z=4 * sw(a)), [euler(x=-(ln * .8 + 2 * sw(2 * a)) / ns, z=14 * sw(a) / ns)] * ns, euler(x=ln * .4, z=18 * sw(a)), euler(x=ln * .3 - 4 * sw(2 * a), z=20 * sw(a), y=8 * sw(2 * a)), hang(0.5 * sw(a)), feet, {"L": 0, "R": 0}
    C["idle"] = build(90, idle, True, 3.0)
    heavy = st.get("heavy", False)

    def attack(p):
        w = sm(p / 0.42) * (1 - sm((p - 0.42) / 0.12)); s_ = sm((p - 0.42) / 0.12) * (1 - sm((p - 0.62) / 0.38))
        b = A[st["arms"]](0); ar = {}
        for s, x in (("L", -1), ("R", 1)):
            U0, F0, _ = b[s]
            hi_u, hi_f = d(.35 * x, .25, .90), d(-.10 * x, .25 if heavy else .1, .95)
            lo_u, lo_f = d(.12 * x, .92, -.38), d(-.22 * x, .88, -.45)
            k = w * (1 if (heavy or s == "R") else .75)
            ar[s] = (unit(U0 * (1 - k - s_) + hi_u * k + lo_u * s_), unit(F0 * (1 - k - s_) + hi_f * k + lo_f * s_), None)
        ln = st["lean"] - 24 * w + 26 * s_
        feet = {"L": np.array([wid["L"], (0.14 + 0.20 * s_) * leg, az + 0.06 * leg * w * 0]), "R": np.array([wid["R"], -0.20 * leg, az])}
        return np.array([0, (-0.06 * w + 0.20 * s_) * leg, stand + hipoff - (0.02 * w + 0.07 * s_) * leg]), euler(x=-ln * .25, z=10 * w - 10 * s_), [euler(x=-ln * .75 / ns, z=(12 * w - 16 * s_) / ns)] * ns, euler(x=ln * .4), euler(x=ln * .3 + 10 * s_), ar, feet, {"L": 0, "R": -12 * s_}
    C["attack"] = build(34 if heavy else 26, attack, False, 1.1 if heavy else 0.8)

    def death(p):
        # Knees give way, then the body drops onto its back (or face) and settles.
        k1, k2 = sm(p / 0.38), sm((p - 0.24) / 0.50); bounce = math.sin(min(1, max(0, (p - 0.74) / 0.16)) * math.pi) * 0.025
        back = st["fall"]      # +1 backwards, -1 forwards
        thick = st["thick"]
        z = lerp(lerp(stand + hipoff, az + leg * 0.62, k1), thick, k2) + bounce
        y = -back * 0.30 * leg * k2 - 0.05 * k1
        rx = back * 88 * k2 - back * 6 * k1
        feet = {s: np.array([wid[s] * (1 + .5 * k2), lerp(0.05, back * (0.75 if back > 0 else 0.92) * leg * (1 if s == "L" else .86) - back * 0.30 * leg, k2) if back > 0 else lerp(0.0, -1.0 * leg * (1 if s == "L" else .985) + 0.30 * leg, k2), az + 0.02 * k2]) for s in "LR"}
        b = hang(0); ar = {}
        for s, x in (("L", -1), ("R", 1)):
            fl = d(.95 * x, (-.15 if back > 0 else .55) * 1.0, .10 if k2 < .9 else -.02) if back > 0 else d(.8 * x, .75, -.02)
            fl2 = d(.75 * x, -.55, .02) if back > 0 else d(.2 * x, .95, -.02)
            up = d(.6 * x, .6, .4); m1 = k1 * (1 - k2)
            ar[s] = (unit(b[s][0] * (1 - k1) + up * m1 + fl * k2 + 1e-3), unit(b[s][1] * (1 - k1) + up * m1 + fl2 * k2 + 1e-3), None)
        c = st["lean"] * (1 - k2) + 14 * k1 * (1 - k2)
        tz = lerp(0, 70 if back > 0 else -60, k2)
        return np.array([0.05 * k2, y, z]), euler(x=rx - c * .25, z=8 * k2), [euler(x=-c * .75 / ns, z=5 * k2 / ns)] * ns, euler(x=c * .3, z=20 * k2), euler(x=(8 if back > 0 else 20) * k2, z=22 * k2), ar, feet, {"L": tz, "R": tz * .85}
    C["death"] = build(44, death, False, 1.35)

    def rise(p):
        k = sm(p); a = p * 9
        b = A[st["arms"]](0); ar = {}
        for s, x in (("L", -1), ("R", 1)):
            g = .25 * sw(a + (0 if s == "L" else 2)); u, f = d(.4 * x, .5 + g, .85), d(-.1 * x, .8, .6 + g)
            ar[s] = (unit(u * (1 - k) + b[s][0] * k), unit(f * (1 - k) + b[s][1] * k), None)
        drop = -(H * 1.12) * (1 - sm(p / 0.92)); ln = st["lean"] + 22 * sw(p * math.pi)
        feet = {s: np.array([wid[s], 0.06 * leg * (1 if s == "L" else -1), az + drop]) for s in "LR"}
        return np.array([0.03 * sw(a), 0, stand + hipoff + drop]), euler(x=-ln * .25, z=6 * sw(a) * (1 - k)), [euler(x=-ln * .75 / ns, y=8 * sw(a) * (1 - k) / ns)] * ns, euler(x=ln * .4), euler(x=ln * .4, y=10 * sw(a) * (1 - k)), ar, feet, {"L": 0, "R": 0}
    C["rise"] = build(50, rise, False, 1.6)
    return C


def finish(f, m, names, par, rest, roles, spine, H, st):
    B = Body(names, par, rest, roles, spine)
    B.foot0 = {}
    for s in "LR":       # bind pose foot -> flat on the floor, pointing forward
        K = roles["leg" + s][2]; tip = roles["toe" + s]
        v = (tip if isinstance(tip, np.ndarray) else B.p(tip)) - B.p(K); v2 = unit(np.array([v[0], v[1], 0.0]))
        B.foot0[s] = rot_between(v2, np.array([0, 1.0, 0])) @ np.eye(3)
    C = make_clips(B, H, st)
    up = [i for i, n in enumerate(names) if any(a in spine for a in chain(names, par, i))]
    pickle.dump(dict(mesh=m, names=names, par=par, rest=rest, clips=C, head=names.index(roles["head"]), hips=names.index(roles["hips"]), spine=names.index(spine[0]), upper=up, height=H), open(f"{CI}/guns/{f}_z.pkl", "wb"))
    print("ZOK", f, len(m["tri"]), "bones", len(names), {k: (c["dur"], len(c["bones"]), round(c.get("move", 0), 3)) for k, c in C.items()})
    return B, C


def chain(names, par, i):
    o = []
    while i >= 0: o.append(names[i]); i = par[i]
    return o


def do_z1(f="z1", H=1.72, tris=14000, drop=(), st=None):
    objs, T = prep(f, H, tris, None, drop)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    names = [b.name for b in arm.data.bones]; par = [names.index(b.parent.name) if b.parent else -1 for b in arm.data.bones]
    def nz(m):
        l, r, s = m.decompose(); return np.array([list(q) for q in (Matrix.Translation(l) @ r.to_matrix().to_4x4())])
    rest = np.array([nz(T @ arm.matrix_world @ b.matrix_local) for b in arm.data.bones])
    ms = []
    for o in objs:
        m = skin_np(o, T, names); m["mats"] = [f]; ms.append(m)
    m = joinz(ms); m["w"] = top4(m["w"])
    at = lambda s: rest[names.index(next(n for n in names if n.split(":")[-1].rsplit("_", 1)[0] == s))][:3, 3]
    uz = unit(at("Head") - at("Hips")); ux = at("RightUpLeg") - at("LeftUpLeg"); ux = unit(ux - uz * (ux @ uz)); Q = np.array([ux, np.cross(uz, ux), uz])
    m["p"] = m["p"] @ Q.T; m["n"] = m["n"] @ Q.T; rest = np.array([mat(Q) @ a for a in rest])
    P = m["p"]; lo, hi = P.min(0), P.max(0); print("Z1 bind", lo.round(2), hi.round(2))
    # The bind pose may be off the floor / another height than the idle frame: normalise.
    k = H / (hi[2] - lo[2]); c = np.array([0, 0, lo[2]]); hips = names.index(next(n for n in names if "Hips" in n)); c[:2] = rest[hips][:2, 3]
    m["p"] = (P - c) * k; rest[:, :3, 3] = (rest[:, :3, 3] - c) * k
    g = lambda s: next(n for n in names if n.split(":")[-1].rsplit("_", 1)[0] == s)
    roles = dict(hips=g("Hips"), neck=g("Neck"), head=g("Head"), armL=(g("LeftArm"), g("LeftForeArm"), g("LeftHand")), armR=(g("RightArm"), g("RightForeArm"), g("RightHand")), legL=(g("LeftUpLeg"), g("LeftLeg"), g("LeftFoot")), legR=(g("RightUpLeg"), g("RightLeg"), g("RightFoot")), toeL=g("LeftToeBase"), toeR=g("RightToeBase"))
    return finish(f, m, names, par, rest, roles, [g("Spine"), g("Spine1"), g("Spine2")], H, st or dict(stand=0.955, wide=0.10, lean=20, sway=0.035, stride=0.62, arms="reach", limp=0.5, run=True, fall=1, thick=0.14))


def custom(f, H, tris, J, rad, st, gate):
    objs, T = prep(f, H, tris, None)
    ms = []
    for o in objs:
        m = smooth_normals(o, G.mesh_np(o, T), T); m["mats"] = [f if f == "gore" else "z2_" + x for x in m["mats"]]; ms.append(m)
    import gunspec
    m = gunspec.join(ms)
    J = {k: np.array(v, float) for k, v in J(m, ms).items()}
    print("JOINTS", f, {k: v.round(2).tolist() for k, v in J.items()})
    bones = [("hips", None, "hips", "spine"), ("spine", "hips", "spine", "chest"), ("chest", "spine", "chest", "neck"), ("neck", "chest", "neck", "head"), ("head", "neck", "head", "top")]
    for s in "LR":
        bones += [("shoulder" + s, "chest", "clav" + s, "arm" + s), ("arm" + s, "shoulder" + s, "arm" + s, "elbow" + s), ("fore" + s, "arm" + s, "elbow" + s, "wrist" + s), ("hand" + s, "fore" + s, "wrist" + s, "tip" + s),
                  ("thigh" + s, "hips", "hip" + s, "knee" + s), ("shin" + s, "thigh" + s, "knee" + s, "ankle" + s), ("foot" + s, "shin" + s, "ankle" + s, "toe" + s)]
    segs = {b: (a, c, rad[b[:-1] if b[-1] in "LR" else b]) for b, _, a, c in bones}
    names = auto_weights(m, J, segs, gate(J)); m["w"] = top4(m["w"])
    par = [names.index(p) if p else -1 for _, p, _, _ in bones]; rest = np.array([mat(None, J[a]) for _, _, a, _ in bones])
    roles = dict(hips="hips", neck="neck", head="head", **{"arm" + s: ("arm" + s, "fore" + s, "hand" + s) for s in "LR"}, **{"leg" + s: ("thigh" + s, "shin" + s, "foot" + s) for s in "LR"}, toeL=J["toeL"], toeR=J["toeR"])
    return finish(f, m, names, par, rest, roles, ["spine", "chest"], H, st)


def j_z2(m, ms):
    """Joints measured from the clothes: boots, trouser legs, sleeves."""
    by = {x["mats"][0]: x for x in ms}; b, p, t, h, hd = (by["z2_" + k]["p"] for k in ("boots", "pants", "tors", "hands", "head"))
    o = {}
    cx = np.median(p[p[:, 2] > 0.95 * p[:, 2].max()][:, 0]); top = p[:, 2].max()
    c = lambda q: (q.min(0) + q.max(0)) / 2
    split = lambda q, lev: (q[:, 0] < lev)
    for s, f in (("L", lambda q, l: q[:, 0] < l), ("R", lambda q, l: q[:, 0] >= l)):
        bx = (b[:, 0].min() + b[:, 0].max()) / 2; B = b[f(b, bx)]; topb = B[B[:, 2] > B[:, 2].max() - 0.05]
        o["ankle" + s] = c(topb) * [1, 1, 0] + [0, 0, B[:, 2].min() + 0.09]; tip = B[np.argsort(B[:, 1])[-12:]].mean(0); o["toe" + s] = np.array([tip[0], tip[1] - 0.04, B[:, 2].min() + 0.03])
        for nm, z in (("knee", 0.27 * H2), ("hip", 0.51 * H2)):
            q = p[np.abs(p[:, 2] - z) < 0.05]; l = cx if nm == "hip" else (q[:, 0].min() + q[:, 0].max()) / 2; o[nm + s] = c(q[f(q, l)])
        hx = np.median(h[:, 0]); HH = h[f(h, hx)]; far = HH[np.argsort(HH[:, 1])]; o["wrist" + s] = far[:25].mean(0); o["tip" + s] = far[-25:].mean(0)
        sl = t[(t[:, 1] > t[:, 1].max() - 0.62 * 0) & f(t, 0 * 0 + np.median(t[:, 0]))]
    sh = t[(t[:, 2] > 0.80 * H2)]; xs = (sh[:, 0].min(), sh[:, 0].max()); body_y = np.median(t[np.abs(t[:, 2] - 0.70 * H2) < 0.05][:, 1])
    neck = hd[hd[:, 2] < hd[:, 2].min() + 0.05]
    mid = np.median(hd[:, 0])
    for s, x in (("L", -1), ("R", 1)):
        o["arm" + s] = np.array([mid + x * 0.185, body_y + 0.03, 0.845 * H2]); o["clav" + s] = np.array([mid + x * 0.05, body_y + 0.02, 0.85 * H2])
        a, w = o["arm" + s], o["wrist" + s]; o["elbow" + s] = (a + w) / 2 + np.array([x * 0.05, -0.02, -0.055])
        v = np.linalg.norm(w - a)
    o["hips"] = (o["hipL"] + o["hipR"]) / 2 + [0, 0, 0.05]; o["spine"] = o["hips"] + (np.array([mid, body_y, 0.66 * H2]) - o["hips"]) * 0.6
    o["chest"] = np.array([mid, body_y, 0.72 * H2]); o["neck"] = np.array([mid, body_y + 0.06, 0.87 * H2]); o["head"] = np.array([mid, np.median(hd[:, 1]) - 0.02, 0.905 * H2]); o["top"] = np.array([mid, np.median(hd[:, 1]), H2])
    return o


H2 = 1.74
HG = 1.95


def j_gore(m, ms):
    k = HG / 1.771
    q = lambda x, y, z: (-x * k, -y * k, (z + 0.888) * k)
    o = dict(hips=q(0, .24, -.16), spine=q(0, .24, .02), chest=q(0, .18, .22), neck=q(0, .00, .46), head=q(0, -.12, .52), top=q(0, -.20, .86))
    for s, x in (("L", 1), ("R", -1)):     # its left arm is on +X in the file
        o.update({"clav" + s: q(.12 * x, .10, .42), "arm" + s: q(.40 * x, .10, .42), "elbow" + s: q(.60 * x, .06, .12), "wrist" + s: q(.75 * x, -.04, -.17), "tip" + s: q(.74 * x, -.12, -.45),
                  "hip" + s: q(.19 * x, .22, -.26), "knee" + s: q(.35 * x, .08, -.44), "ankle" + s: q(.40 * x, .14, -.74), "toe" + s: q(.42 * x, -.12, -.84)})
    return o


def g_z2(J):
    return {**{a + s: (lambda p, s=s: p[:, 0] < J["hips"][0] + .03) if s == "L" else (lambda p, s=s: p[:, 0] > J["hips"][0] - .03) for a in ("thigh", "shin", "foot") for s in "LR"},
            **{a + "L": (lambda p: p[:, 0] < J["neck"][0] + .10) for a in ("arm", "fore", "hand")}, **{a + "R": (lambda p: p[:, 0] > J["neck"][0] - .10) for a in ("arm", "fore", "hand")}}


def g_gore(J):
    g = {}
    for s, x in (("L", -1), ("R", 1)):
        for a in ("thigh", "shin", "foot"): g[a + s] = lambda p, x=x: p[:, 0] * x > -.02
        for a in ("thigh", "shin", "foot"): g[a + s] = lambda p, x=x: (p[:, 0] * x > -.02) & (p[:, 0] * x < np.where(p[:, 2] > .55, .62, .9))
        g["arm" + s] = lambda p, x=x: p[:, 0] * x > .30; g["fore" + s] = lambda p, x=x: p[:, 0] * x > .50; g["hand" + s] = lambda p, x=x: (p[:, 0] * x > .58) & (p[:, 2] > .3)
    return g


# ------------------------------------------------------------------ T-pose models without a skeleton (Dec 2026 pack)
def j_tpose(m, H, cr=0.47):
    """Joints from body proportions of a T-pose (facing +Y, up +Z, feet at 0, arms along X)."""
    P = m["p"]; x, y, z = P.T
    yb = np.median(y[(np.abs(x) < 0.1 * H) & (np.abs(z - 0.7 * H) < 0.05 * H)])
    crotch = cr * H     # hanging clothes and fur make a measured crotch unreliable
    xm = np.abs(x).max()
    xm = np.abs(x[z > 0.5 * H]).max()
    ap = P[(np.abs(x) > 0.35 * xm) & (np.abs(x) < 0.65 * xm) & (z > 0.5 * H)]
    armz, army = np.median(ap[:, 2]), np.median(ap[:, 1])
    yh = np.median(y[z > 0.93 * H])
    o = {}
    for s, sg in (("L", -1), ("R", 1)):
        side = P[x * sg > 0]
        kz = crotch * 0.52
        kn = side[(np.abs(side[:, 2] - kz) < 0.03 * H) & (np.abs(side[:, 0]) < 0.25 * H)]
        kx, ky = np.median(kn[:, 0]), np.median(kn[:, 1])
        ft = side[(side[:, 2] < 0.06 * H) & (np.abs(side[:, 0]) < 0.16 * H)]
        ax = np.median(ft[:, 0])
        o["hip" + s] = np.array([kx * 0.85, yb, crotch + 0.02 * H]); o["knee" + s] = np.array([kx, ky, kz])
        o["ankle" + s] = np.array([ax, np.median(ft[:, 1]) - 0.02 * H, 0.045 * H]); o["toe" + s] = np.array([ax, ft[:, 1].max() - 0.03 * H, 0.015 * H])
        sx = sg * max(0.1 * H, 0.2 * xm)
        o["clav" + s] = np.array([sg * 0.03 * H, yb, armz]); o["arm" + s] = np.array([sx, army, armz])
        o["wrist" + s] = np.array([sg * (xm - 0.1 * H), army, armz]); o["tip" + s] = np.array([sg * xm, army, armz])
        o["elbow" + s] = (o["arm" + s] + o["wrist" + s]) / 2 + np.array([0, -0.01 * H, 0])
    o["hips"] = np.array([0, yb, crotch + 0.05 * H]); o["spine"] = np.array([0, yb, crotch + 0.05 * H + (armz - crotch) * 0.3])
    o["chest"] = np.array([0, yb, crotch + (armz - crotch) * 0.65]); o["neck"] = np.array([0, yb, armz + 0.03 * H])
    o["head"] = np.array([0, yh, armz + 0.08 * H]); o["top"] = np.array([0, yh, H])
    return o


def g_tpose(J, H):
    cr = J["hipL"][2]; g = {}
    for s, sg in (("L", -1), ("R", 1)):
        for a in ("thigh", "shin", "foot"): g[a + s] = lambda p, sg=sg: (p[:, 0] * sg > -0.02 * H) & (p[:, 2] < cr + 0.08 * H)
        ax, ex, wx = abs(J["arm" + s][0]), abs(J["elbow" + s][0]), abs(J["wrist" + s][0])
        g["arm" + s] = lambda p, sg=sg, ax=ax: p[:, 0] * sg > ax * 0.7
        g["fore" + s] = lambda p, sg=sg, ex=ex: p[:, 0] * sg > ex * 0.85
        g["hand" + s] = lambda p, sg=sg, wx=wx: p[:, 0] * sg > wx - 0.03 * H
    return g


def tpose(f, H, tris, st, thick=1.0, cr=0.47):
    from meshutil import sub
    import gunspec
    objs, T = prep(f, H, tris, None)
    ms = []
    for o in objs:
        m = smooth_normals(o, G.mesh_np(o, T), T); m["mats"] = [f + "_" + "".join(c for c in x.lower() if c.isalnum()) for x in m["mats"]]; ms.append(m)
    m = gunspec.join(ms)
    t = m["p"][m["tri"]]; c = t.mean(1)      # blood pools and floor decals
    m = sub(m, ~((t[:, :, 2].max(1) < 0.03 * H) | ((c[:, 2] < 0.06 * H) & ((np.abs(c[:, 0]) > 0.16 * H) | (np.abs(c[:, 1]) > 0.2 * H)))))
    J = {k: np.array(v, float) for k, v in j_tpose(m, H, cr).items()}
    print("JOINTS", f, {k: v.round(2).tolist() for k, v in J.items()})
    k = H / 1.74 * thick
    rad = {a: r * k for a, r in dict(hips=.13, spine=.15, chest=.17, neck=.07, head=.12, shoulder=.10, arm=.065, fore=.05, hand=.05, thigh=.09, shin=.07, foot=.06).items()}
    bones = [("hips", None, "hips", "spine"), ("spine", "hips", "spine", "chest"), ("chest", "spine", "chest", "neck"), ("neck", "chest", "neck", "head"), ("head", "neck", "head", "top")]
    for s in "LR":
        bones += [("shoulder" + s, "chest", "clav" + s, "arm" + s), ("arm" + s, "shoulder" + s, "arm" + s, "elbow" + s), ("fore" + s, "arm" + s, "elbow" + s, "wrist" + s), ("hand" + s, "fore" + s, "wrist" + s, "tip" + s),
                  ("thigh" + s, "hips", "hip" + s, "knee" + s), ("shin" + s, "thigh" + s, "knee" + s, "ankle" + s), ("foot" + s, "shin" + s, "ankle" + s, "toe" + s)]
    segs = {b: (a, c, rad[b[:-1] if b[-1] in "LR" else b]) for b, _, a, c in bones}
    names = auto_weights(m, J, segs, g_tpose(J, H)); m["w"] = top4(m["w"])
    par = [names.index(p) if p else -1 for _, p, _, _ in bones]; rest = np.array([mat(None, J[a]) for _, _, a, _ in bones])
    roles = dict(hips="hips", neck="neck", head="head", **{"arm" + s: ("arm" + s, "fore" + s, "hand" + s) for s in "LR"}, **{"leg" + s: ("thigh" + s, "shin" + s, "foot" + s) for s in "LR"}, toeL=J["toeL"], toeR=J["toeR"])
    return finish(f, m, names, par, rest, roles, ["spine", "chest"], H, st)


if __name__ == "__main__":
    w = sys.argv[sys.argv.index("--") + 1:]
    if "z1" in w: do_z1()
    if "z2" in w: custom("z2", H2, 99999, j_z2, dict(hips=.13, spine=.15, chest=.17, neck=.07, head=.12, shoulder=.10, arm=.065, fore=.05, hand=.05, thigh=.09, shin=.07, foot=.06), dict(stand=0.965, wide=0.11, lean=10, sway=0.04, stride=0.66, arms="reach", limp=0.2, fall=-1, thick=0.17), g_z2)
    if "gore" in w: custom("gore", HG, 36000, j_gore, dict(hips=.30, spine=.34, chest=.36, neck=.16, head=.20, shoulder=.22, arm=.17, fore=.14, hand=.14, thigh=.20, shin=.17, foot=.15), dict(stand=0.97, wide=0.36, lean=8, sway=0.07, stride=0.75, arms="claw", limp=0.0, heavy=True, fall=1, thick=0.42), g_gore)
    if "zmale" in w: tpose("zmale", 1.78, 16000, dict(stand=0.965, wide=0.11, lean=12, sway=0.04, stride=0.64, arms="reach", limp=0.3, fall=-1, thick=0.17))
    if "zvir" in w: tpose("zvir", 1.80, 16000, dict(stand=0.96, wide=0.11, lean=16, sway=0.05, stride=0.66, arms="reach", limp=0.15, run=True, fall=1, thick=0.16))
    if "zape" in w: tpose("zape", 2.35, 16000, dict(stand=0.95, wide=0.30, lean=14, sway=0.07, stride=0.72, arms="claw", limp=0.0, heavy=True, fall=1, thick=0.40), 1.5, 0.37)
    if "zwar" in w: do_z1("zwar", 1.75, 15000, ("Icosphere",), dict(stand=0.955, wide=0.11, lean=18, sway=0.04, stride=0.64, arms="reach", limp=0.35, run=True, fall=-1, thick=0.15))
