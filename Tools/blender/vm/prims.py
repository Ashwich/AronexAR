# Small numpy mesh builders for attachments (gun space: x right, y forward, z up, metres).
# Every mesh: p, n, uv, uv2, tri, mi, mats.  Flat normals (vertices are not shared between faces).
import numpy as np


def _mesh(quads_or_tris, mat):
    """List of polygons (each a list of 3 or 4 points, counter-clockwise seen from outside)."""
    P, T = [], []
    for poly in quads_or_tris:
        poly = np.asarray(poly, float); o = len(P)
        P.extend(poly)
        for k in range(1, len(poly) - 1): T.append([o, o + k, o + k + 1])
    P = np.array(P); T = np.array(T)
    t = P[T]; n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]); n /= np.maximum(1e-12, np.linalg.norm(n, axis=1, keepdims=True))
    N = np.zeros_like(P)
    for k in range(3): N[T[:, k]] = n
    return dict(p=P, n=N, uv=np.zeros((len(P), 2)), uv2=np.zeros((len(P), 2)), tri=T, mi=np.zeros(len(T), int), mats=[mat])


def box(c, s, mat, bevel=0.0):
    """Axis-aligned box, centre c, size s."""
    c = np.asarray(c, float); h = np.asarray(s, float) / 2
    v = np.array([[x, y, z] for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]) * h + c
    f = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    return _mesh([[v[i] for i in q] for q in f], mat)


def _ring(r, seg, a0=0.0):
    a = np.linspace(0, 2 * np.pi, seg, endpoint=False) + a0
    return np.stack([np.cos(a) * r, np.sin(a) * r], 1)


def tube(c, r0, r1, y0, y1, mat, seg=24, inner=None, caps=True, axis="y"):
    """Cylinder (cone if r0 != r1) along an axis from y0 to y1 (relative to c); optional hole of radius inner."""
    c = np.asarray(c, float)
    ax = {"x": 0, "y": 1, "z": 2}[axis]; k = [i for i in range(3) if i != ax]

    def pt(q, y):
        v = np.zeros(3); v[k[0]], v[k[1]], v[ax] = q[0], q[1], y; return c + v
    A, B = _ring(r0, seg), _ring(r1, seg); polys, want = [], []   # want: +1 outward, -1 inward, +2 end facing +axis, -2 facing -axis
    for i in range(seg):
        j = (i + 1) % seg
        polys.append([pt(A[i], y0), pt(A[j], y0), pt(B[j], y1), pt(B[i], y1)]); want.append(1)
    if inner:
        Ai = _ring(inner, seg)
        for i in range(seg):
            j = (i + 1) % seg
            polys.append([pt(Ai[i], y0), pt(Ai[j], y0), pt(Ai[j], y1), pt(Ai[i], y1)]); want.append(-1)
            if caps:
                polys.append([pt(A[i], y0), pt(A[j], y0), pt(Ai[j], y0), pt(Ai[i], y0)]); want.append(-2)
                polys.append([pt(B[i], y1), pt(B[j], y1), pt(Ai[j], y1), pt(Ai[i], y1)]); want.append(2)
    elif caps:
        polys.append([pt(A[i], y0) for i in range(seg)]); want.append(-2)
        polys.append([pt(B[i], y1) for i in range(seg)]); want.append(2)
    fixed = []
    for poly, w in zip(polys, want):
        poly = np.array(poly); n = np.cross(poly[1] - poly[0], poly[2] - poly[0])
        if abs(w) == 1:
            ctr = poly.mean(0) - c; ctr[ax] = 0; ok = (n @ ctr) * w > 0
        else:
            ok = n[ax] * w > 0
        fixed.append(poly if ok else poly[::-1])
    return _mesh(fixed, mat)


def disc(c, r, y, mat, seg=24, face=1):
    """Flat disc across the y axis at c.y + y, facing +y (face=1) or -y."""
    c = np.asarray(c, float); A = _ring(r, seg)
    pts = np.array([c + np.array([q[0], y, q[1]]) for q in A])
    n = np.cross(pts[1] - pts[0], pts[2] - pts[0])
    return _mesh([pts if n[1] * face > 0 else pts[::-1]], mat)


def join(ms):
    mats = []
    P, N, U, U2, T, MI = [], [], [], [], [], []
    off = 0
    for m in ms:
        if m is None or not len(m["tri"]): continue
        mp = []
        for x in m["mats"]:
            if x not in mats: mats.append(x)
            mp.append(mats.index(x))
        P.append(m["p"]); N.append(m["n"]); U.append(m["uv"]); U2.append(m["uv2"]); T.append(m["tri"] + off)
        MI.append(np.array(mp)[np.minimum(m["mi"], len(mp) - 1)]); off += len(m["p"])
    return dict(p=np.concatenate(P), n=np.concatenate(N), uv=np.concatenate(U), uv2=np.concatenate(U2), tri=np.concatenate(T), mi=np.concatenate(MI), mats=mats)


def move(m, d):
    m = dict(m); m["p"] = m["p"] + np.asarray(d, float); return m


# ---------------- parts ----------------

def buis(rear, front, x=0.0, ap=0.020):
    """Flip-up iron sights: rear aperture at `rear` (y, base z), front post at `front` (y, base z).
    The aperture centre is ap above the rear base; the front post tip is level with it."""
    ry, rz = rear; fy, fz = front; ms = []
    # rear: clamp, upright plate, aperture ring
    ms.append(box((x, ry, rz + 0.004), (0.024, 0.026, 0.008), "RPolymer"))
    ms.append(box((x, ry + 0.004, rz + 0.008 + (ap - 0.008) / 2), (0.016, 0.005, ap - 0.008), "RPolymer"))
    ms.append(tube((x, ry + 0.004, rz + ap), 0.0065, 0.0065, -0.003, 0.003, "RPolymer", seg=20, inner=0.0024))
    for s in (-1, 1):   # protective wings
        ms.append(box((x + s * 0.0095, ry + 0.004, rz + ap * 0.55), (0.003, 0.006, ap * 0.9), "RPolymer"))
    # front: clamp, tower, post, wings
    tip = rz + ap - fz
    ms.append(box((x, fy, fz + 0.004), (0.024, 0.022, 0.008), "RPolymer"))
    ms.append(box((x, fy, fz + 0.008 + (tip - 0.012) / 2), (0.012, 0.008, tip - 0.012), "RPolymer"))
    ms.append(box((x, fy, fz + tip - 0.0025), (0.0024, 0.003, 0.009), "RMetal"))
    for s in (-1, 1):
        ms.append(box((x + s * 0.0075, fy, fz + tip - 0.002), (0.0025, 0.007, 0.012), "RPolymer"))
    return join(ms)


def scope2x():
    """Compact 2x scope with its two rings: origin = mount base centre. Optical axis 0.040 above the base."""
    ax = 0.040; ms = []
    ms.append(tube((0, 0, ax), 0.0135, 0.0135, -0.045, 0.040, "RPolymer"))          # body tube
    ms.append(tube((0, 0, ax), 0.0135, 0.0185, 0.040, 0.058, "RPolymer"))           # objective bell
    ms.append(tube((0, 0, ax), 0.0185, 0.0185, 0.058, 0.070, "RPolymer", inner=0.0155))
    ms.append(tube((0, 0, ax), 0.0165, 0.0165, -0.070, -0.045, "RPolymer", inner=0.0135))  # eyepiece
    ms.append(tube((0, 0, ax), 0.0135, 0.0165, -0.045, -0.040, "RPolymer"))
    ms.append(disc((0, 0, ax), 0.0156, 0.064, "Glass")); ms.append(disc((0, 0, ax), 0.0136, -0.066, "Glass", face=-1))
    ms.append(tube((0, 0.0, ax + 0.0135), 0.007, 0.007, 0, 0.008, "RMetal", axis="z"))       # turrets
    ms.append(tube((0.0135, 0.0, ax), 0.007, 0.007, 0, 0.008, "RMetal", axis="x"))
    for y in (-0.025, 0.022):   # rings and clamps down to the rail
        ms.append(tube((0, y, ax), 0.0158, 0.0158, -0.006, 0.006, "RMetal", inner=0.0135))
        ms.append(box((0, y, (ax - 0.0158) / 2 + 0.002), (0.022, 0.012, ax - 0.0158 + 0.004), "RMetal"))
        ms.append(box((0, y, 0.003), (0.03, 0.016, 0.006), "RMetal"))
    return join(ms), ax


def laser():
    """Laser module hanging down from its mount (origin = mount face centre; points along +y)."""
    ms = [box((0, 0, -0.004), (0.022, 0.03, 0.008), "RMetal"),
          box((0, 0.004, -0.019), (0.026, 0.044, 0.022), "RPolymer"),
          tube((-0.006, 0.026, -0.019), 0.004, 0.004, 0, 0.003, "RMetal", seg=12),
          disc((-0.006, 0.026, -0.019), 0.0028, 0.0035, "Emit", seg=12),
          tube((0.007, 0.026, -0.019), 0.0045, 0.0045, 0, 0.003, "RMetal", seg=12),
          disc((0.007, 0.026, -0.019), 0.0032, 0.0035, "Glass", seg=12),
          box((0.0135, -0.006, -0.019), (0.003, 0.01, 0.008), "RShellRed")]       # switch
    return join(ms)


def minidot():
    """Low pistol red dot (open window): origin = base centre. Dot / window centre 0.016 above the base."""
    ax = 0.016; ms = []
    ms.append(box((0, 0, 0.003), (0.026, 0.044, 0.006), "RPolymer"))                 # base
    ms.append(box((0, -0.016, 0.012), (0.026, 0.012, 0.012), "RPolymer"))           # rear body with the emitter
    for s in (-1, 1):                                                                # window frame sides
        ms.append(box((s * 0.0115, 0.006, 0.014), (0.003, 0.02, 0.016), "RPolymer"))
    ms.append(box((0, 0.006, 0.0235), (0.026, 0.022, 0.003), "RPolymer"))           # top of the frame
    ms.append(box((0, 0.012, 0.0145), (0.02, 0.0025, 0.015), "Glass"))               # window
    ms.append(box((0.0135, -0.017, 0.012), (0.002, 0.006, 0.005), "RMetal"))         # buttons
    ms.append(box((0, -0.0098, ax), (0.0018, 0.0012, 0.0018), "Emit"))              # the dot
    return join(ms), ax
