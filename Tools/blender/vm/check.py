# Reads the .bytes files back the way Unity does and compares the skinned result with the source.
import numpy as np, struct, pickle, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from export import RES, S, CI, GIDS
from rig import r_of
class R:
    def __init__(s, f): s.d = open(f, "rb").read(); s.o = 4; assert s.d[:4] == b"ARIG"; s.i()
    def i(s): v = struct.unpack_from("<i", s.d, s.o)[0]; s.o += 4; return v
    def f(s, n): v = struct.unpack_from(f"<{n}f", s.d, s.o); s.o += 4 * n; return np.array(v)
    def s(s): n = struct.unpack_from("<H", s.d, s.o)[0]; s.o += 2 + n; return s.d[s.o - n:s.o].decode()
    def a(s, n, t): v = np.frombuffer(s.d, t, n, s.o); s.o += v.nbytes; return v
    def m(s, n):
        q = s.a(n * 7, "<i2").reshape(n, 7); M = np.tile(np.eye(4), (n, 1, 1))
        for k in range(n): M[k, :3, :3] = r_of(q[k, 3:] / 32767.); M[k, :3, 3] = q[k, :3] / 1e4
        return M
def load(n):
    r = R(f"{RES}/Rigs/{n}.bytes"); o = dict(mk={}, ms={}, cl={})
    for _ in range(r.i()): k = r.s(); o["mk"][k] = r.f(3)
    for _ in range(r.i()):
        k = r.s(); pv = r.f(3); nv = r.i(); p = r.a(nv * 3, "<f4").reshape(-1, 3); r.a(nv * 3, "<i2"); r.a(nv * 4, "<f4"); w = None
        if r.i(): w = (r.a(nv * 4, "u1").reshape(-1, 4), r.a(nv * 4, "<f4").reshape(-1, 4))
        sm = []
        for _ in range(r.i()): q = r.s(); c = r.i(); sm.append((q, r.a(c, "<i4")))
        o["ms"][k] = (pv, p, w, sm)
    nb = r.i(); o["bn"] = [r.s() for _ in range(nb)]; o["rest"] = r.m(nb) if nb else None
    for _ in range(r.i()):
        k = r.s(); d, mv = r.f(2); fr = r.i(); b = r.i(); ev = {}
        for _ in range(r.i()): e = r.s(); ev[e] = r.f(1)[0]
        B = r.m(fr * b).reshape(fr, b, 4, 4); G = r.m(fr); P = {}
        for _ in range(r.i()): q = r.s(); P[q] = r.m(fr)
        o["cl"][k] = (d, mv, ev, B, G, P)
    assert r.o == len(r.d), (n, r.o, len(r.d)); return o
def skin(m, rest, B):
    pv, p, (i, w), _ = m; M = B @ np.linalg.inv(rest); h = np.c_[p, np.ones(len(p))]
    return np.einsum("vk,vkij,vj->vi", w, M[i], h)[:, :3]
A = load("arms"); import anim; lib = anim.Lib(); worst = 0
for g in GIDS:
    o = load(g); P, s, C = pickle.load(open(f"{CI}/guns/{g}_built.pkl", "rb"))
    for k, c in C.items():
        f = len(c["bones"]) // 2; v = lib.arms.skin(c["bones"][f]) @ S.T
        from scipy.spatial import cKDTree as K
        q = np.concatenate([skin(A["ms"][a], A["rest"], o["cl"][k][3][f]) for a in ("ArmL", "ArmR")]); e = K(v).query(q)[0].max()
        for n, Ms in o["cl"][k][5].items():
            pv, p, _, _ = o["ms"][n]; M = Ms[f]; a = p @ M[:3, :3].T + M[:3, 3]; m0 = c["parts"][n][f]; b = (P[n]["p"] @ m0[:3, :3].T + np.maximum(m0[:3, 3], -3.27)) @ S.T; e = max(e, np.abs(a - b).max() if n != "Round" else 0)
        worst = max(worst, e)
        if e > 2e-3: print("BAD", g, k, e)
print("guns/arms worst error mm", worst * 1000)
for z in ("z1", "z2", "gore"):
    o = load(z); Z = pickle.load(open(f"{CI}/guns/{z}_z.pkl", "rb")); e = 0; m = Z["mesh"]; IR = np.linalg.inv(Z["rest"]); h = np.c_[m["p"], np.ones(len(m["p"]))]
    for k, c in Z["clips"].items():
        f = len(c["bones"]) // 3; v = np.einsum("vb,bij,vj->vi", m["w"], np.array(c["bones"][f]) @ IR, h)[:, :3] @ S.T
        e = max(e, np.linalg.norm(v - skin(o["ms"]["Body"], o["rest"], o["cl"][k][3][f]), axis=1).max())
    print(z, "worst error mm", e * 1000, o["bn"])
