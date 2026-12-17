# Aronex AR - gloved hands built from real hand proportions.
# The hand is a signed distance field (bones = tapered capsules, blended like flesh), meshed with OpenVDB.
# Armour pads and straps are cut from the same field, so they follow the glove surface exactly.

import bpy, bmesh, math
import numpy as np
import openvdb as vdb
from mathutils import Vector, Matrix

V = Vector
VOX = 0.0011


class Field:
    """Sample grid in world space; all shapes return distance arrays on it."""

    def __init__(self, lo, hi):
        self.lo = np.array(lo, dtype=np.float32)
        n = np.ceil((np.array(hi) - np.array(lo)) / VOX).astype(int) + 1
        ax = [self.lo[i] + np.arange(n[i], dtype=np.float32) * VOX for i in range(3)]
        self.X = ax[0][:, None, None]
        self.Y = ax[1][None, :, None]
        self.Z = ax[2][None, None, :]

    def cone(self, a, b, ra, rb):
        """Capsule whose radius goes from ra to rb."""
        ab = np.array(b - a, dtype=np.float32)
        L2 = max(float(ab @ ab), 1e-12)
        x, y, z = self.X - a.x, self.Y - a.y, self.Z - a.z
        t = np.clip((x * ab[0] + y * ab[1] + z * ab[2]) / L2, 0, 1)
        d = np.sqrt((x - t * ab[0]) ** 2 + (y - t * ab[1]) ** 2 + (z - t * ab[2]) ** 2)
        return (d - (ra + (rb - ra) * t)).astype(np.float32)

    def ball(self, c, r):
        return (np.sqrt((self.X - c.x) ** 2 + (self.Y - c.y) ** 2 + (self.Z - c.z) ** 2) - r).astype(np.float32)

    def slab(self, c, n, half):
        """Region within `half` of the plane through c with normal n."""
        d = (self.X - c.x) * n.x + (self.Y - c.y) * n.y + (self.Z - c.z) * n.z
        return (np.abs(d) - half).astype(np.float32)

    def side(self, c, n):
        """Half space: negative on the side n points to."""
        return (-((self.X - c.x) * n.x + (self.Y - c.y) * n.y + (self.Z - c.z) * n.z)).astype(np.float32)

    def mesh(self, d, name, tris):
        g = vdb.FloatGrid(VOX * 3)
        g.copyFromArray(np.clip(d, -VOX * 3, VOX * 3).astype(np.float32))
        g.transform = vdb.createLinearTransform(VOX)
        pts, tr, quads = g.convertToPolygons(isovalue=0.0, adaptivity=0.0)
        me = bpy.data.meshes.new(name)
        me.from_pydata((pts + self.lo).tolist(), [], tr.tolist() + quads.tolist())
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        return me, tris


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def build_hand(name, parent, materials, link, box_uv, fingers, thumb, wrist, elbow, backs, sleeve):
    """fingers: 4 chains [MCP, PIP, DIP, TIP] index..little.  thumb: [CMC, MCP, IP, TIP].
    backs: per finger, 3 directions pointing out of the BACK of each bone."""
    fingers = [[V(p) for p in c] for c in fingers]
    thumb = [V(p) for p in thumb]
    wrist, elbow = V(wrist), V(elbow)
    arm = (elbow - wrist).normalized()
    cuff_end = wrist + arm * 0.075

    pts = [p for c in fingers for p in c] + thumb + [wrist, cuff_end]
    m = 0.034
    F = Field([min(p[i] for p in pts) - m for i in range(3)], [max(p[i] for p in pts) + m for i in range(3)])

    # Gloved finger radii (m) at MCP, PIP, DIP, TIP.
    R = [(0.0118, 0.0105, 0.0094, 0.0080), (0.0120, 0.0107, 0.0096, 0.0082),
         (0.0116, 0.0102, 0.0092, 0.0078), (0.0106, 0.0091, 0.0082, 0.0070)]

    # Palm: the four metacarpals, blended into one solid mass, plus the two muscle pads.
    across = (fingers[0][0] - fingers[3][0]).normalized()
    palm = None
    for i, c in enumerate(fingers):
        base = wrist + across * (0.0135 - 0.009 * i)
        s = F.cone(base, c[0], 0.0170, 0.0128 if i < 3 else 0.0118)
        palm = s if palm is None else smin(palm, s, 0.012)
    heel = wrist.lerp(fingers[3][0], 0.45)
    palm = smin(palm, F.cone(wrist - across * 0.008, heel, 0.0185, 0.0165), 0.012)          # little-finger side pad
    palm = smin(palm, F.cone(wrist + across * 0.010, thumb[1], 0.0180, 0.0135), 0.014)      # thumb muscle
    palm = smin(palm, F.cone(thumb[0].lerp(thumb[1], 0.6), wrist.lerp(fingers[0][0], 0.72), 0.0105, 0.0110), 0.014)  # web
    fore = F.cone(wrist - arm * 0.004, cuff_end, 0.0262, 0.0325)
    palm = smin(palm, fore, 0.020)

    hand = palm
    for c, r in zip(fingers, R):
        f = F.cone(c[0], c[1], r[0], r[1])
        f = smin(f, F.cone(c[1], c[2], r[1], r[2]), 0.0030)
        f = smin(f, F.cone(c[2], c[3], r[2], r[3]), 0.0030)
        f = smin(f, F.ball(c[1], r[1] * 1.05), 0.004)                # knuckle
        fp = smin(f, palm, 0.0075)                                    # grows out of the palm...
        hand = np.minimum(hand, fp)                                   # ...but stays separate from its neighbours
    t = F.cone(thumb[1], thumb[2], 0.0132, 0.0118)
    t = smin(t, F.cone(thumb[2], thumb[3], 0.0118, 0.0092), 0.003)
    hand = np.minimum(hand, smin(t, palm, 0.010))

    w = wrist
    out = {}

    def add(d, suffix, mat, tris, smooth=0):
        nm = name if suffix is None else name.replace("Hand", suffix)
        me, target = F.mesh(d, nm, tris)
        me.transform(Matrix.Translation(-w))
        ob = bpy.data.objects.new(nm, me)
        me.materials.append(materials[mat])
        if suffix is None:
            ob.location = w
            link(ob, parent)
        else:
            link(ob, out["hand"])
        for p in me.polygons:
            p.use_smooth = True
        if smooth:
            sm = ob.modifiers.new("sm", "SMOOTH")
            sm.factor = 0.5
            sm.iterations = smooth
        # Bake smoothing + decimation, then give it box UVs.
        n = sum(len(p.vertices) - 2 for p in me.polygons)
        if n > tris:
            dec = ob.modifiers.new("dec", "DECIMATE")
            dec.ratio = tris / n
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        baked = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        ob.modifiers.clear()
        ob.data = baked
        bm = bmesh.new()
        bm.from_mesh(baked)
        box_uv(bm)
        bm.to_mesh(baked)
        bm.free()
        for p in baked.polygons:
            p.use_smooth = True
        ob.modifiers.new("tri", "TRIANGULATE")
        return ob

    out["hand"] = add(hand, None, "Glove", 7000, smooth=2)

    # Moulded armour: a shell just above the glove, kept only where `region` is negative.
    def shell(region, thick):
        return np.maximum(np.maximum(hand - thick, -(hand + 0.0012)), region)

    region = None
    for i, (c, r, b) in enumerate(zip(fingers, R, backs)):
        back = [V(x).normalized() for x in b]
        k = F.ball(c[0] + back[0] * 0.010, 0.0118 if i < 3 else 0.0105)      # knuckle caps, joined in one guard
        region = k if region is None else smin(region, k, 0.005)
    add(shell(region, 0.0034), "Knuckle", "GlovePad", 1400, smooth=2)

    region = None
    for c, r, b in zip(fingers, R, backs):
        for j, (lo, hi) in enumerate(((0.34, 0.76), (0.28, 0.72))):
            d = V(b[j + 1 if j else 0]).normalized()
            a0, a1 = c[j].lerp(c[j + 1], lo), c[j].lerp(c[j + 1], hi)
            k = F.cone(a0 + d * r[j + 1], a1 + d * r[j + 1], r[j + 1] * 0.62, r[j + 1] * 0.62)
            region = k if region is None else np.minimum(region, k)
    add(shell(region, 0.0020), "FingerPads", "GlovePad", 2000, smooth=1)

    # Wrist strap and cuff hem.
    strap = np.minimum(F.slab(wrist + arm * 0.020, arm, 0.0095), F.slab(wrist + arm * 0.060, arm, 0.004))
    add(shell(strap, 0.0024), "Strap", "GlovePad", 1400, smooth=1)

    if sleeve:
        sleeve(name, out["hand"], wrist, cuff_end, elbow)
    return out["hand"]
