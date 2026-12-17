# Aronex AR - procedural gun + hand models.
# Run:  blender -b -P make_guns.py -- <fbx_out_dir> <preview_dir> [only_id]
# Coordinates (metres): +Y = forward (muzzle), +Z = up, +X = right. Bore axis on z = 0, rear of receiver at y = 0.
# Every gun gets empties used by the game:
#   Muzzle, Eject, ViewHip (camera position when hip firing), ViewADS (camera position when aiming),
#   and animated parts: Mag, Slide / Bolt / Pump, Trigger, HandR, HandL (with sleeves).

import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if len(argv) > 0 else "//out"
PREV = argv[1] if len(argv) > 1 else "//prev"
ONLY = argv[2] if len(argv) > 2 else None
DEBUG = len(argv) > 3
HIP_YAW, HIP_PITCH = 9.0, 0.0
VM_FOV = 50.0   # must match PlayerWeapon.VMFov
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREV, exist_ok=True)

V = Vector
M = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    M.clear()
    for name, col, met, rough in [
        ("Metal",   (0.075, 0.078, 0.085), 0.85, 0.38),
        ("Polymer", (0.040, 0.042, 0.046), 0.0,  0.62),
        ("Accent",  (0.22, 0.24, 0.20),    0.0,  0.55),
        ("Glove",   (0.075, 0.072, 0.068), 0.0,  0.85),
        ("GlovePad",(0.03, 0.03, 0.032),   0.1,  0.6),
        ("Sleeve",  (0.16, 0.18, 0.13),    0.0,  0.95),
        ("Glass",   (0.08, 0.16, 0.2),     0.0,  0.05),
        ("Emit",    (1.0, 0.08, 0.06),     0.0,  0.3),
        ("Brass",   (0.78, 0.58, 0.24),    1.0,  0.3),
        ("Bore",    (0.0, 0.0, 0.0),       0.0,  1.0),
        ("ShellRed",(0.55, 0.05, 0.04),    0.0,  0.45),
        ("Gold",    (1.0, 0.76, 0.2),      1.0,  0.25),
        ("Olive",   (0.24, 0.27, 0.16),    0.0,  0.6),
        ("Skin",    (0.62, 0.43, 0.33),    0.0,  0.55),
        ("Nail",    (0.80, 0.62, 0.56),    0.0,  0.25),
        ("Watch",   (0.05, 0.05, 0.055),   0.3,  0.4),
    ]:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = (*col, 1)
        b.inputs["Metallic"].default_value = met
        b.inputs["Roughness"].default_value = rough
        m.diffuse_color = (*col, 1)
        m.metallic = met
        m.roughness = rough
        M[name] = m


def link(ob, parent):
    bpy.context.scene.collection.objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def empty(name, loc, parent):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    e.empty_display_size = 0.01
    return link(e, parent)


def finish(ob, bevel=0.0012, segs=2, angle=35, smooth=True):
    if bevel > 0:
        md = ob.modifiers.new("bev", "BEVEL")
        md.width = bevel
        md.segments = segs
        md.limit_method = "ANGLE"
        md.angle_limit = math.radians(angle)
        md.harden_normals = False
    if smooth:
        for p in ob.data.polygons:
            p.use_smooth = True
        wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
        wn.keep_sharp = True
        wn.mode = "FACE_AREA"
    ob.modifiers.new("tri", "TRIANGULATE")
    return ob


def box_uv(bm, scale=8.0):
    """Box-projected UVs (8 tiles per metre) so camo / carbon skin textures wrap every part."""
    bm.normal_update()
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            c = l.vert.co
            u, v = (c.y, c.z) if ax == 0 else (c.x, c.z) if ax == 1 else (c.x, c.y)
            l[uv].uv = (u * scale, v * scale)


def bm_obj(name, bm, mat, parent, cuts=(), **kw):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv(bm)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    me.materials.append(M[mat])
    link(ob, parent)
    for c in cuts:
        b = ob.modifiers.new("cut", "BOOLEAN")
        b.operation = "DIFFERENCE"
        b.solver = "EXACT"
        b.object = c
    return finish(ob, **kw)


def cutter(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    link(ob, None)
    ob.hide_render = True
    ob.display_type = "WIRE"
    return ob


# ---------------- primitives (return bmesh) ----------------

def bm_profile(pts, width, x=0.0):
    bm = bmesh.new()
    vs = [bm.verts.new((x - width / 2, y, z)) for (y, z) in pts]
    f = bm.faces.new(vs)
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    nv = [g for g in r["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=nv, vec=(width, 0, 0))
    caps = [f for f in bm.faces if len(f.verts) > 4]
    bmesh.ops.triangulate(bm, faces=caps, quad_method="BEAUTY", ngon_method="EAR_CLIP")
    return bm


def bm_box(size, center, bm=None):
    bm = bm or bmesh.new()
    r = bmesh.ops.create_cube(bm, size=1.0)
    vs = r["verts"]
    bmesh.ops.scale(bm, vec=size, verts=vs)
    bmesh.ops.translate(bm, vec=center, verts=vs)
    return bm


def bm_cyl(r1, r2, y0, y1, x=0.0, z=0.0, segs=24, bm=None, rot=0.0):
    """Cylinder/cone along +Y from y0 (radius r1) to y1 (radius r2)."""
    bm = bm or bmesh.new()
    r = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                              radius1=r1, radius2=r2, depth=abs(y1 - y0))
    vs = r["verts"]
    if rot:
        bmesh.ops.rotate(bm, verts=vs, cent=(0, 0, 0), matrix=Matrix.Rotation(rot, 3, "Z"))
    bmesh.ops.rotate(bm, verts=vs, cent=(0, 0, 0), matrix=Matrix.Rotation(-math.pi / 2, 3, "X"))
    bmesh.ops.translate(bm, verts=vs, vec=(x, (y0 + y1) / 2, z))
    return bm


def bm_vcyl(r, z0, z1, x, y, segs=20, bm=None):
    """Cylinder along +Z."""
    bm = bm or bmesh.new()
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=z1 - z0)
    bmesh.ops.translate(bm, verts=res["verts"], vec=(x, y, (z0 + z1) / 2))
    return bm


def bm_xcyl(r, x0, x1, y, z, segs=20, bm=None):
    """Cylinder along +X."""
    bm = bm or bmesh.new()
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=x1 - x0)
    bmesh.ops.rotate(bm, verts=res["verts"], cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi / 2, 3, "Y"))
    bmesh.ops.translate(bm, verts=res["verts"], vec=((x0 + x1) / 2, y, z))
    return bm


def bm_sphere(r, center, scale=(1, 1, 1), bm=None, u=20, v=12):
    bm = bm or bmesh.new()
    res = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r)
    bmesh.ops.scale(bm, vec=scale, verts=res["verts"])
    bmesh.ops.translate(bm, vec=center, verts=res["verts"])
    return bm


def bm_rod(a, b, r, segs=12, bm=None):
    a, b = V(a), V(b)
    bm = bm or bmesh.new()
    d = b - a
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r, radius2=r, depth=d.length)
    q = V((0, 0, 1)).rotation_difference(d.normalized())
    bmesh.ops.rotate(bm, verts=res["verts"], cent=(0, 0, 0), matrix=q.to_matrix())
    bmesh.ops.translate(bm, verts=res["verts"], vec=(a + b) / 2)
    return bm


def rail(name, y0, y1, z, parent, width=0.021):
    """Picatinny rail: base + teeth."""
    bm = bm_box((width, y1 - y0, 0.005), (0, (y0 + y1) / 2, z + 0.0025))
    n = int((y1 - y0 - 0.004) / 0.0104)
    for i in range(n):
        bm_box((width + 0.001, 0.0052, 0.0034), (0, y0 + 0.006 + i * 0.0104, z + 0.0067), bm)
    return bm_obj(name, bm, "Metal", parent, bevel=0.0006, segs=1)


def bore(y, r, z, parent, name="Bore"):
    return bm_obj(name, bm_cyl(r, r, y - 0.001, y + 0.0004, z=z, segs=20), "Bore", parent, bevel=0, smooth=False)


# ---------------- shared parts ----------------

def ar_grip(parent, dy=0.0, dz=0.0, mat="Polymer", name="Grip"):
    pts = [(0.035, -0.026), (0.066, -0.026), (0.060, -0.040), (0.050, -0.064), (0.047, -0.076), (0.050, -0.088),
           (0.044, -0.100), (0.036, -0.128), (0.028, -0.138), (-0.006, -0.138), (-0.011, -0.130),
           (-0.002, -0.100), (0.012, -0.062), (0.022, -0.036)]
    pts = [(y + dy, z + dz) for y, z in pts]
    g = bm_obj(name, bm_profile(pts, 0.030), mat, parent, bevel=0.0045, segs=3, angle=30)
    # grip axis (bottom centre -> top centre) and centre, for the hand
    bot = V((0, 0.011 + dy, -0.138 + dz))
    top = V((0, 0.045 + dy, -0.026 + dz))
    return g, bot, top


def guard_and_trigger(parent, dy=0.0, dz=0.0):
    g = [(0.088, -0.026), (0.088, -0.058), (0.080, -0.063), (0.048, -0.063), (0.044, -0.050), (0.049, -0.050),
         (0.052, -0.057), (0.079, -0.057), (0.083, -0.053), (0.083, -0.026)]
    bm_obj("Guard", bm_profile([(y + dy, z + dz) for y, z in g], 0.012), "Polymer", parent, bevel=0.0012)
    t = [(0.066, -0.024), (0.070, -0.024), (0.0695, -0.038), (0.066, -0.050), (0.0625, -0.050), (0.0655, -0.038)]
    bm_obj("Trigger", bm_profile([(y + dy, z + dz) for y, z in t], 0.005), "Metal", parent, bevel=0.0008)


def red_dot(parent, y=0.10, z_rail=0.033, name="Optic"):
    """Tube red-dot sight. Returns sight-line height."""
    zc = z_rail + 0.030
    bm = bm_box((0.022, 0.034, 0.014), (0, y, z_rail + 0.007))
    bm_box((0.012, 0.03, 0.012), (0, y, z_rail + 0.016), bm)
    bm_obj(name + "Mount", bm, "Metal", parent, bevel=0.0015)
    hole = cutter(name + "_hole", bm_cyl(0.0165, 0.0165, y - 0.05, y + 0.05, z=zc, segs=32))
    bm_obj(name, bm_cyl(0.0195, 0.0195, y - 0.026, y + 0.026, z=zc, segs=32), "Polymer", parent, cuts=[hole], bevel=0.0015)
    bm_obj(name + "Hood", bm_cyl(0.021, 0.021, y + 0.020, y + 0.030, z=zc, segs=32), "Polymer", parent,
           cuts=[hole], bevel=0.001)
    bm_obj(name + "Knob", bm_xcyl(0.007, 0.018, 0.028, y, zc, segs=16), "Metal", parent, bevel=0.0012)
    bm_obj(name + "Lens", bm_cyl(0.0165, 0.0165, y + 0.004, y + 0.0055, z=zc, segs=32), "Glass", parent, bevel=0, smooth=False)
    bm_obj(name + "Dot", bm_sphere(0.0011, (0, y + 0.0035, zc), u=8, v=6), "Emit", parent, bevel=0, smooth=False)
    return zc


# ---------------- hands (metaball, gloved) ----------------

class Frame:
    """Local frame around something gripped. z = axis of the gripped part, x = palm side, y = finger wrap direction."""

    def __init__(self, origin, ax_z, ax_x, mirror, rx, ry=None):
        self.o = V(origin)
        self.z = V(ax_z).normalized()
        self.x = V(ax_x).normalized()
        self.y = self.z.cross(self.x) * mirror
        self.rx = rx
        self.ry = ry if ry is not None else rx

    def P(self, theta, z, out=0.0):
        t = math.radians(theta)
        return self.o + self.x * ((self.rx + out) * math.cos(t)) + self.y * ((self.ry + out) * math.sin(t)) + self.z * z


K = 1.45  # metaball radius -> visible thickness


def make_arm(name, parent, fingers, thumb, palm, wrist, elbow, finger_r=0.0088, grip=None, watch=False):
    """Bare hand (skin, knuckles, nails) + tactical jacket sleeve. Origin at the wrist.
    grip = (point, axis) of the gripped part, used to find the back of each finger for its nail."""
    mb = bpy.data.metaballs.new(name + "MB")
    mb.resolution = 0.0022
    mb.render_resolution = 0.0022
    mb.threshold = 0.6
    mbo = bpy.data.objects.new(name + "MBObj", mb)
    link(mbo, None)

    def cap(a, b, r):
        a, b = V(a), V(b)
        d = b - a
        el = mb.elements.new(type="CAPSULE")
        el.co = (a + b) / 2
        el.size_x = max(d.length / 2, 0.0005)
        el.radius = r * K
        el.rotation = V((1, 0, 0)).rotation_difference(d.normalized())

    def ball(p, r, stiff=2.0):
        el = mb.elements.new(type="BALL")
        el.co = V(p)
        el.radius = r * K
        el.stiffness = stiff

    nails = []
    for i, chain in enumerate(fingers):
        r = finger_r * (0.84 if i == 3 else 1.0)
        n = len(chain)
        for j in range(n - 1):
            # Fingers taper toward the tip; segments are slightly slimmer than the knuckles between them.
            cap(chain[j], chain[j + 1], r * (0.98 - 0.09 * j))
            if j > 0:
                ball(chain[j], r * (1.04 - 0.09 * j), stiff=1.2)   # knuckle
        a, b = V(chain[-2]), V(chain[-1])
        nails.append((a, b, r * (0.98 - 0.09 * (n - 2))))
    for j in range(len(thumb) - 1):
        cap(thumb[j], thumb[j + 1], 0.0102 * (1.0 - 0.07 * j))
    nails.append((V(thumb[-2]), V(thumb[-1]), 0.0102 * (1.0 - 0.07 * (len(thumb) - 2))))
    for p, r in palm:
        ball(p, r)
    cap(palm[len(palm) // 2][0], wrist, 0.019)
    cap(wrist, elbow, 0.025)

    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(mbo.evaluated_get(dg))
    bpy.data.objects.remove(mbo)
    # Origin at the wrist so the hand rotates naturally.
    w = V(wrist)
    me.transform(Matrix.Translation(-w))
    ob = bpy.data.objects.new(name, me)
    ob.location = w
    me.materials.append(M["Glove"])
    link(ob, parent)
    # Light decimation only: the old smooth + 70% decimate pass is what made fingers look melted.
    dec = ob.modifiers.new("dec", "DECIMATE")
    dec.ratio = 0.6
    for p in me.polygons:
        p.use_smooth = True
    wn = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
    wn.keep_sharp = False
    ob.modifiers.new("tri", "TRIANGULATE")

    # Tactical glove details: a hard knuckle guard across the finger roots, on the back of the hand.
    gp, gax = (V(grip[0]), V(grip[1]).normalized()) if grip else (None, V((0, 1, 0)))
    roots = [V(c[0]) for c in fingers]
    rc = sum(roots, V((0, 0, 0))) / len(roots)
    if gp is not None:
        out = rc - (gp + gax * (rc - gp).dot(gax))
    else:
        out = V((0, 0, 1))
    if out.length > 1e-5:
        out.normalize()
        span = (roots[0] - roots[-1])
        L = span.length + 0.016
        along = span.normalized() if span.length > 1e-5 else gax
        side = along.cross(out).normalized()
        pad = bmesh.new()
        bmesh.ops.create_uvsphere(pad, u_segments=16, v_segments=8, radius=1.0)
        m = Matrix((along * (L / 2), side * 0.0115, out * 0.0045)).transposed().to_4x4()
        m.translation = rc + out * (finger_r * K * 0.95) - w
        bmesh.ops.transform(pad, matrix=m, verts=pad.verts)
        for v in pad.verts:   # flatten the top into a plate
            d = (v.co - (m.translation)).dot(out)
            if d > 0.0025:
                v.co -= out * (d - 0.0025)
        pm = bpy.data.meshes.new(name.replace("Hand", "Knuckle"))
        pad.to_mesh(pm)
        pad.free()
        for pl in pm.polygons:
            pl.use_smooth = True
        po = bpy.data.objects.new(name.replace("Hand", "Knuckle"), pm)
        pm.materials.append(M["GlovePad"])
        link(po, ob)

    # Gloves: no nails.
    nails = []
    nb = bmesh.new()
    gp, gax = (V(grip[0]), V(grip[1]).normalized()) if grip else (None, None)
    for a, b, r in nails:
        d = (b - a).normalized()
        if gp is not None:
            out = b - (gp + gax * (b - gp).dot(gax))
        else:
            out = V((0, 0, 1))
        out = out - d * out.dot(d)
        if out.length < 1e-5:
            continue
        out.normalize()
        side = d.cross(out).normalized()
        c = b - d * (r * 0.55) + out * (r * 0.92 * K * 0.62)
        tmp = bmesh.new()
        bmesh.ops.create_uvsphere(tmp, u_segments=12, v_segments=6, radius=1.0)
        m = Matrix((side * (r * 0.78), d * (r * 1.05), out * (r * 0.16))).transposed().to_4x4()
        m.translation = c - w
        bmesh.ops.transform(tmp, matrix=m, verts=tmp.verts)
        tm = bpy.data.meshes.new("t")
        tmp.to_mesh(tm)
        tmp.free()
        nb.from_mesh(tm)
        bpy.data.meshes.remove(tm)
    if len(nb.verts):
        nm = bpy.data.meshes.new(name.replace("Hand", "Nails"))
        nb.to_mesh(nm)
        nb.free()
        for p in nm.polygons:
            p.use_smooth = True
        no = bpy.data.objects.new(name.replace("Hand", "Nails"), nm)
        nm.materials.append(M["Nail"])
        link(no, ob)
    else:
        nb.free()

    # Sleeve: tactical jacket from a little behind the wrist to past the elbow, slightly wrinkled.
    a = w + (V(elbow) - w).normalized() * 0.06
    b = V(elbow) + (V(elbow) - w).normalized() * 0.08
    bm = bm_rod(a - w, b - w, 1.0, segs=22)
    axis = (b - a).normalized()
    for v in bm.verts:
        p = v.co + w
        t = max(0.0, min(1.0, (p - a).dot(axis) / (b - a).length))
        rad = 0.037 + 0.014 * t
        c = a + axis * ((p - a).dot(axis))
        off = p - c
        if off.length > 1e-6:
            v.co = c + off.normalized() * rad - w
    sl = bm_obj(name.replace("Hand", "Sleeve"), bm, "Sleeve", ob, bevel=0.003, segs=2, angle=60)
    sub = sl.modifiers.new("sub", "SUBSURF")
    sub.levels = 1
    sub.render_levels = 1
    tex = bpy.data.textures.new(name + "Wr", "CLOUDS")
    tex.noise_scale = 0.022
    disp = sl.modifiers.new("disp", "DISPLACE")
    disp.texture = tex
    disp.strength = 0.007
    disp.mid_level = 0.5
    # elastic cuff
    cuff = bm_rod(a - w - axis * 0.004, a - w + axis * 0.018, 0.0395, segs=22)
    bm_obj(name.replace("Hand", "Cuff"), cuff, "Olive", ob, bevel=0.004, segs=2, angle=60)
    sl.modifiers.move(len(sl.modifiers) - 2, 1)
    sl.modifiers.move(len(sl.modifiers) - 1, 2)

    strap = bm_rod(-axis * 0.004, axis * 0.016, 0.0262, segs=22)
    bm_obj(name.replace("Hand", "Strap"), strap, "GlovePad", ob, bevel=0.002, segs=2, angle=60)

    if watch:
        # Wristwatch just in front of the cuff: strap ring + face on the back of the wrist.
        wp = w + axis * 0.034
        strap = bm_rod(wp - w - axis * 0.009, wp - w + axis * 0.009, 0.0275, segs=24)
        bm_obj(name.replace("Hand", "Watch"), strap, "Watch", ob, bevel=0.002, segs=2, angle=60)
        up = V((0, 0, 1)) - axis * axis.z
        up = up.normalized() if up.length > 1e-4 else V((1, 0, 0))
        face = bm_rod(wp - w + up * 0.024, wp - w + up * 0.031, 0.016, segs=24)
        bm_obj(name.replace("Hand", "WatchFace"), face, "Metal", ob, bevel=0.0015, segs=2, angle=60)
    return ob


def grip_hand(name, parent, bot, top, mirror, elbow, depth=0.022, width=0.015, index_to=None, thumb_tip=None,
              z_shift=0.0, wrap_scale=1.0):
    """Hand wrapped around a pistol/vertical grip. Palm on the back strap, fingers around the front."""
    ax = (top - bot).normalized()
    c = (top + bot) / 2 + ax * z_shift
    back = V((0, -ax.z, ax.y)) if abs(ax.x) < 0.5 else V((0, -1, 0))
    back = (back - ax * back.dot(ax)).normalized()
    F = Frame(c, ax, back, mirror, depth, width)
    h = (top - bot).length / 2
    zs = [h - 0.024, h - 0.043, h - 0.0615, h - 0.079]
    fr = 0.0068
    fingers = []
    for i, z in enumerate(zs):
        if i == 0 and index_to is not None:
            k = F.P(80, z, fr)
            fingers.append([k, (k + V(index_to)) / 2 + F.y * 0.004, V(index_to)])
            continue
        w = wrap_scale
        fingers.append([F.P(70, z, fr), F.P(70 + 55 * w, z - 0.002, fr), F.P(70 + 105 * w, z - 0.004, fr),
                        F.P(70 + 145 * w, z - 0.006, fr * 0.85)])
    palm = []
    for th in (-30, 0, 30, 58):
        for z in (zs[0] + 0.004, zs[1], zs[2], zs[3] - 0.004):
            palm.append((F.P(th, z, 0.0075), 0.0115))
    tb = F.P(-30, zs[2], 0.009)
    if thumb_tip is None:
        thumb_tip = F.P(-95, h + 0.006, 0.006)
    thumb = [tb, F.P(-75, zs[0] - 0.004, 0.0075), V(thumb_tip)]
    wrist = F.P(10, zs[3] - 0.018, 0.034) - F.z * 0.012
    empty(name.replace("Hand", "Palm"), F.P(15, (zs[1] + zs[2]) / 2, 0.0), parent)
    return make_arm(name, parent, fingers, thumb, palm, wrist, elbow, grip=(c, ax), watch=(mirror < 0))


def under_hand(name, parent, origin, radius, elbow, mirror=-1, spread=0.019, wrap=1.0):
    """Support hand under a handguard/forend running along +Y: palm below, fingers curling up the right side."""
    F = Frame(origin, V((0, 1, 0)), V((0, 0, -1)), mirror, radius)
    zs = [1.5 * spread, 0.5 * spread, -0.5 * spread, -1.5 * spread]
    fr = 0.0068
    fingers = []
    for z in zs:
        fingers.append([F.P(50, z, fr), F.P(50 + 40 * wrap, z + 0.002, fr), F.P(50 + 75 * wrap, z + 0.003, fr),
                        F.P(50 + 100 * wrap, z + 0.003, fr * 0.85)])
    palm = []
    for th in (-42, -14, 14, 40):
        for z in (zs[0], zs[1], zs[2], zs[3] - 0.006):
            palm.append((F.P(th, z, 0.0075), 0.0115))
    thumb = [F.P(-45, zs[3] - 0.006, 0.009), F.P(-68, zs[2] + 0.012, 0.0075), F.P(-80, zs[0] + 0.018, 0.0065)]
    wrist = F.P(-15, zs[3] - 0.03, 0.028)
    empty(name.replace("Hand", "Palm"), F.P(0, 0.0, 0.0), parent)
    return make_arm(name, parent, fingers, thumb, palm, wrist, elbow, grip=(V(origin), V((0, 1, 0))), watch=True)


# ---------------- guns ----------------

def gun_root(gid):
    return empty(gid, (0, 0, 0), None)


def views(root, hip, ads):
    empty("ViewHip", hip, root)
    empty("ViewADS", ads, root)


def make_p9():
    R = gun_root("p9")
    slide_pts = [(0.0, -0.012), (0.186, -0.012), (0.186, 0.010), (0.181, 0.017), (0.012, 0.0185), (0.002, 0.016), (0.0, 0.012)]
    serr = bmesh.new()
    for i in range(7):
        bm_box((0.0272, 0.0015, 0.019), (0, 0.014 + i * 0.0042, 0.002), serr)
    serr = cutter("serr", serr)
    port = cutter("port", bm_box((0.012, 0.042, 0.014), (0.009, 0.092, 0.019)))
    S = bm_obj("Slide", bm_profile(slide_pts, 0.024), "Metal", R, cuts=[serr, port], bevel=0.0012)
    bm_obj("SlideBarrel", bm_box((0.011, 0.040, 0.010), (0, 0.092, 0.006)), "Brass", S, bevel=0.001)
    fs = bm_box((0.0035, 0.004, 0.005), (0, 0.177, 0.0205))
    bm_obj("FrontSight", fs, "Polymer", S, bevel=0.0006)
    bm_obj("FrontDot", bm_xcyl(0.0012, -0.0005, 0.0005, 0.1752, 0.0215, segs=10), "Emit", S, bevel=0, smooth=False)
    rs = bm_box((0.016, 0.005, 0.003), (0, 0.014, 0.0195))
    bm_box((0.0045, 0.005, 0.0065), (0.0055, 0.014, 0.022), rs)
    bm_box((0.0045, 0.005, 0.0065), (-0.0055, 0.014, 0.022), rs)
    bm_obj("RearSight", rs, "Polymer", S, bevel=0.0006)
    bm_obj("Barrel", bm_cyl(0.0068, 0.0068, 0.17, 0.1875, segs=20), "Metal", R, bevel=0.0006)
    bore(0.1875, 0.0046, 0.0, R)
    frame_pts = [(-0.006, -0.012), (0.175, -0.012), (0.175, -0.030), (0.115, -0.030), (0.112, -0.040), (0.108, -0.062),
                 (0.098, -0.070), (0.060, -0.070), (0.050, -0.066), (0.046, -0.060), (0.038, -0.082), (0.030, -0.104),
                 (0.020, -0.128), (0.014, -0.138), (-0.030, -0.138), (-0.036, -0.130), (-0.028, -0.095),
                 (-0.014, -0.050), (-0.008, -0.032), (-0.016, -0.024), (-0.020, -0.018), (-0.014, -0.012)]
    hole_pts = [(0.099, -0.033), (0.101, -0.057), (0.093, -0.063), (0.063, -0.063), (0.055, -0.057), (0.052, -0.033)]
    hole = cutter("tghole", bm_profile(hole_pts, 0.06))
    rail_cut = cutter("railcut", bm_box((0.04, 0.045, 0.003), (0, 0.145, -0.0285)))
    bm_obj("Frame", bm_profile(frame_pts, 0.028), "Polymer", R, cuts=[hole, rail_cut], bevel=0.0028, segs=3)
    # stippled grip panels (slightly raised)
    bm_obj("GripPanel", bm_profile([(0.036, -0.072), (0.024, -0.124), (-0.024, -0.124), (-0.016, -0.072)], 0.0295),
           "Accent", R, bevel=0.002, segs=2)
    t = [(0.074, -0.032), (0.0785, -0.032), (0.077, -0.048), (0.071, -0.058), (0.0665, -0.058), (0.0705, -0.048)]
    bm_obj("Trigger", bm_profile(t, 0.006), "Metal", R, bevel=0.0008)
    bm_obj("SlideStop", bm_box((0.002, 0.016, 0.004), (-0.0145, 0.105, -0.016)), "Metal", R, bevel=0.0005)
    mag_pts = [(-0.027, -0.136), (0.014, -0.136), (0.030, -0.060), (-0.006, -0.040)]
    MG = bm_obj("Mag", bm_profile(mag_pts, 0.021), "Metal", R, bevel=0.001)
    bm_obj("MagBase", bm_profile([(-0.032, -0.137), (0.018, -0.137), (0.017, -0.145), (-0.031, -0.145)], 0.03),
           "Polymer", MG, bevel=0.002)
    empty("Muzzle", (0, 0.19, 0), R)
    empty("Eject", (0.016, 0.095, 0.016), R)
    views(R, (-0.06, -0.25, 0.03), (0, -0.27, 0.0215))
    bot, top = V((0, -0.008, -0.138)), V((0, 0.019, -0.046))
    grip_hand("HandR", R, bot, top, 1, elbow=(0.085, -0.30, -0.27), depth=0.024, width=0.0145,
              index_to=(0.0055, 0.071, -0.052), thumb_tip=(-0.0175, 0.046, -0.026))
    # support hand cups the shooting hand
    ax = (top - bot).normalized()
    F = Frame((top + bot) / 2 - ax * 0.008, ax, V((-1, 0, 0)), -1, 0.040, 0.032)
    zs = [0.004, -0.016, -0.035, -0.052]
    fingers = [[F.P(40, z, 0.009), F.P(80, z, 0.009), F.P(118, z - 0.003, 0.009), F.P(150, z - 0.005, 0.008)] for z in zs]
    palm = [(F.P(th, z, 0.010), 0.0125) for th in (-45, -15, 12, 35) for z in (zs[0], zs[1], zs[2], zs[3] - 0.004)]
    thumb = [F.P(-5, zs[0] - 0.004, 0.012), (-0.022, 0.03, -0.040), (-0.020, 0.062, -0.034)]
    wrist = F.P(-40, zs[3] - 0.018, 0.03)
    empty("PalmL", F.P(0, (zs[1] + zs[2]) / 2, 0.0), R)
    make_arm("HandL", R, fingers, thumb, palm, wrist, (-0.17, -0.27, -0.26), grip=((top + bot) / 2, ax), watch=True)
    return R


def make_ar7():
    R = gun_root("ar7")
    port = cutter("port", bm_box((0.008, 0.055, 0.016), (0.014, 0.085, 0.006)))
    bm_obj("Upper", bm_profile([(0.0, -0.004), (0.19, -0.004), (0.19, 0.028), (0.172, 0.028), (0.03, 0.028), (0.0, 0.024)], 0.026),
           "Accent", R, cuts=[port], bevel=0.0018)
    bm_obj("PortDoor", bm_box((0.002, 0.05, 0.002), (0.012, 0.085, -0.002)), "Metal", R, bevel=0)
    bm_obj("FwdAssist", bm_rod((0.014, 0.035, 0.012), (0.022, 0.06, 0.018), 0.0055), "Metal", R, bevel=0.001)
    rail("RailUpper", 0.0, 0.19, 0.028, R)
    slots = bmesh.new()
    for i in range(6):
        bm_box((0.06, 0.028, 0.0075), (0, 0.225 + i * 0.045, 0.006), slots)
        bm_box((0.0075, 0.028, 0.06), (0, 0.225 + i * 0.045, -0.02), slots)
    slots = cutter("mlok", slots)
    bm_obj("Handguard", bm_cyl(0.0245, 0.0245, 0.19, 0.50, z=0.006, segs=8, rot=math.pi / 8), "Accent", R,
           cuts=[slots], bevel=0.0022, segs=2, angle=20)
    rail("RailGuard", 0.19, 0.49, 0.029, R)
    bm_obj("Barrel", bm_cyl(0.0085, 0.0085, 0.49, 0.60, segs=20), "Metal", R, bevel=0.0006)
    fh_cut = bmesh.new()
    bm_box((0.0035, 0.035, 0.04), (0, 0.635, 0), fh_cut)
    bm_box((0.04, 0.035, 0.0035), (0, 0.635, 0), fh_cut)
    fh_cut = cutter("fhcut", fh_cut)
    bm_obj("FlashHider", bm_cyl(0.0115, 0.0115, 0.598, 0.655, segs=24), "Metal", R, cuts=[fh_cut], bevel=0.0012)
    bore(0.655, 0.0062, 0.0, R)
    bm_obj("Lower", bm_profile([(0.0, -0.004), (0.17, -0.004), (0.17, -0.018), (0.156, -0.026), (0.154, -0.062), (0.088, -0.062),
                                 (0.086, -0.028), (0.035, -0.028), (0.0, -0.022)], 0.025), "Accent", R, bevel=0.0018)
    bm_obj("Magwell", bm_profile([(0.086, -0.04), (0.156, -0.04), (0.158, -0.066), (0.084, -0.066)], 0.031), "Accent", R, bevel=0.002)
    guard_and_trigger(R)
    g, bot, top = ar_grip(R)
    mag = [(0.092, -0.02), (0.150, -0.02), (0.153, -0.08), (0.158, -0.13), (0.166, -0.175), (0.174, -0.198),
           (0.176, -0.207), (0.110, -0.214), (0.108, -0.205), (0.103, -0.16), (0.097, -0.11), (0.093, -0.06)]
    ribs = bmesh.new()
    for i in range(4):
        bm_box((0.03, 0.05, 0.0025), (0, 0.13 + i * 0.006, -0.10 - i * 0.022), ribs)
    MG = bm_obj("Mag", bm_profile(mag, 0.022), "Polymer", R, bevel=0.0018)
    bm_obj("MagBase", bm_profile([(0.106, -0.212), (0.180, -0.204), (0.181, -0.212), (0.107, -0.220)], 0.026), "Polymer", MG, bevel=0.0015)
    bm_obj("BufferTube", bm_cyl(0.0145, 0.0145, -0.20, 0.0, segs=24), "Metal", R, bevel=0.0008)
    bm_obj("Stock", bm_profile([(-0.10, 0.022), (-0.255, 0.022), (-0.265, 0.015), (-0.268, -0.075), (-0.255, -0.085),
                                 (-0.225, -0.085), (-0.20, -0.03), (-0.10, -0.016)], 0.036), "Polymer", R, bevel=0.004, segs=3)
    bm_obj("Bolt", bm_box((0.032, 0.012, 0.0065), (0, -0.004, 0.021)), "Metal", R, bevel=0.0012)
    zc = red_dot(R, y=0.10, z_rail=0.035)
    empty("Muzzle", (0, 0.657, 0), R)
    empty("Eject", (0.018, 0.085, 0.008), R)
    views(R, (-0.085, -0.25, 0.07), (0, -0.16, zc))
    grip_hand("HandR", R, bot, top, 1, elbow=(0.10, -0.25, -0.26), index_to=(0.006, 0.070, -0.040),
              thumb_tip=(-0.019, 0.05, -0.02))
    under_hand("HandL", R, (0, 0.34, 0.006), 0.0255, elbow=(-0.21, 0.02, -0.30))
    return R


def make_vx9():
    R = gun_root("vx9")
    port = cutter("port", bm_box((0.01, 0.04, 0.014), (0.016, 0.08, 0.006)))
    bm_obj("Receiver", bm_profile([(-0.03, 0.028), (0.195, 0.028), (0.226, 0.008), (0.229, -0.018), (0.206, -0.038),
                                    (0.14, -0.038), (0.135, -0.030), (0.02, -0.030), (-0.03, -0.020)], 0.032),
           "Accent", R, cuts=[port], bevel=0.003, segs=3)
    bm_obj("SidePanel", bm_profile([(0.03, 0.016), (0.17, 0.016), (0.19, 0.0), (0.17, -0.02), (0.04, -0.02)], 0.0335),
           "Polymer", R, bevel=0.0015)
    rail("Rail", -0.01, 0.185, 0.028, R)
    sup = cutter("supcut", bm_cyl(0.0185, 0.0185, 0.24, 0.3, z=-0.004, segs=24))
    bm_obj("Suppressor", bm_cyl(0.0175, 0.0175, 0.225, 0.345, z=-0.004, segs=28), "Metal", R, bevel=0.003, segs=3)
    bm_obj("SupRing", bm_cyl(0.0182, 0.0182, 0.24, 0.25, z=-0.004, segs=28), "Polymer", R, bevel=0.001)
    bore(0.345, 0.0055, -0.004, R)
    guard_and_trigger(R, dy=0.0, dz=-0.004)
    g, bot, top = ar_grip(R, dy=0.0, dz=-0.004)
    bm_obj("Magwell", bm_profile([(0.092, -0.03), (0.13, -0.03), (0.132, -0.056), (0.09, -0.056)], 0.034), "Polymer", R, bevel=0.002)
    MG = bm_obj("Mag", bm_profile([(0.096, -0.03), (0.126, -0.03), (0.134, -0.19), (0.104, -0.19)], 0.024), "Metal", R, bevel=0.0015)
    bm_obj("MagBase", bm_profile([(0.100, -0.188), (0.138, -0.188), (0.139, -0.197), (0.101, -0.197)], 0.029), "Polymer", MG, bevel=0.0015)
    fg = [(0.162, -0.036), (0.192, -0.036), (0.190, -0.06), (0.186, -0.075), (0.189, -0.09), (0.186, -0.13), (0.180, -0.137),
          (0.168, -0.137), (0.163, -0.13), (0.166, -0.09), (0.163, -0.075), (0.165, -0.06)]
    bm_obj("Foregrip", bm_profile(fg, 0.027), "Polymer", R, bevel=0.0045, segs=3)
    st = bmesh.new()
    bm_rod((0.012, 0.0, 0.004), (0.012, -0.19, 0.004), 0.0045, bm=st)
    bm_rod((-0.012, 0.0, 0.004), (-0.012, -0.19, 0.004), 0.0045, bm=st)
    bm_box((0.034, 0.012, 0.085), (0, -0.195, -0.03), st)
    bm_obj("Stock", st, "Metal", R, bevel=0.0015)
    bm_obj("Bolt", bm_box((0.008, 0.018, 0.010), (-0.019, 0.04, 0.012)), "Metal", R, bevel=0.0015)
    # holo sight
    zc = 0.058
    hs = bm_box((0.032, 0.05, 0.009), (0, 0.075, 0.0365))
    bm_box((0.0035, 0.034, 0.03), (0.0148, 0.08, zc - 0.002), hs)
    bm_box((0.0035, 0.034, 0.03), (-0.0148, 0.08, zc - 0.002), hs)
    bm_box((0.0331, 0.034, 0.0035), (0, 0.08, zc + 0.0145), hs)
    bm_box((0.012, 0.03, 0.012), (0.019, 0.06, 0.042), hs)
    bm_obj("Optic", hs, "Polymer", R, bevel=0.0012)
    bm_obj("OpticLens", bm_box((0.026, 0.0015, 0.026), (0, 0.092, zc)), "Glass", R, bevel=0, smooth=False)
    ring = bmesh.new()
    for i in range(16):
        a = i / 16 * math.tau
        bm_box((0.0012, 0.0006, 0.0012), (math.cos(a) * 0.0045, 0.091, zc + math.sin(a) * 0.0045), ring)
    bm_box((0.0012, 0.0006, 0.0012), (0, 0.091, zc), ring)
    bm_obj("OpticDot", ring, "Emit", R, bevel=0, smooth=False)
    empty("Muzzle", (0, 0.347, -0.004), R)
    empty("Eject", (0.02, 0.08, 0.008), R)
    views(R, (-0.085, -0.24, 0.065), (0, -0.16, zc))
    grip_hand("HandR", R, bot, top, 1, elbow=(0.10, -0.25, -0.27), index_to=(0.006, 0.070, -0.044),
              thumb_tip=(-0.02, 0.05, -0.022))
    grip_hand("HandL", R, V((0, 0.175, -0.137)), V((0, 0.177, -0.04)), -1, elbow=(-0.2, -0.02, -0.32),
              depth=0.019, width=0.0135, thumb_tip=(0.0, 0.205, -0.028), z_shift=-0.004)
    return R


def make_b12():
    R = gun_root("b12")
    port = cutter("port", bm_box((0.01, 0.06, 0.02), (0.016, 0.085, 0.004)))
    lport = cutter("lport", bm_box((0.018, 0.07, 0.01), (0, 0.11, -0.036)))
    bm_obj("Receiver", bm_profile([(0.0, -0.035), (0.17, -0.035), (0.17, 0.022), (0.15, 0.028), (0.02, 0.028), (0.0, 0.02)], 0.03),
           "Accent", R, cuts=[port, lport], bevel=0.002)
    bm_obj("Barrel", bm_cyl(0.0108, 0.0108, 0.17, 0.63, z=0.008, segs=24), "Metal", R, bevel=0.0008)
    bm_obj("Rib", bm_box((0.006, 0.45, 0.004), (0, 0.395, 0.0205)), "Metal", R, bevel=0.0006)
    bm_obj("Bead", bm_sphere(0.0026, (0, 0.62, 0.0245), u=10, v=8), "Brass", R, bevel=0, smooth=True)
    bore(0.63, 0.0092, 0.008, R)
    bm_obj("MagTube", bm_cyl(0.0105, 0.0105, 0.17, 0.56, z=-0.019, segs=20), "Metal", R, bevel=0.0006)
    bm_obj("TubeCap", bm_cyl(0.0122, 0.0118, 0.56, 0.578, z=-0.019, segs=20), "Metal", R, bevel=0.0015)
    bm_obj("BarrelClamp", bm_box((0.026, 0.014, 0.042), (0, 0.548, -0.006)), "Metal", R, bevel=0.002)
    grooves = bmesh.new()
    for i in range(8):
        bm_box((0.0445, 0.005, 0.03), (0, 0.272 + i * 0.019, -0.019), grooves)
        bm_box((0.05, 0.005, 0.008), (0, 0.272 + i * 0.019, -0.044), grooves)
    grooves = cutter("pumpgrooves", grooves)
    bm_obj("Pump", bm_profile([(0.26, -0.044), (0.42, -0.044), (0.426, -0.036), (0.426, 0.0), (0.42, 0.005), (0.26, 0.005),
                               (0.254, 0.0), (0.254, -0.036)], 0.042), "Polymer", R, cuts=[grooves], bevel=0.005, segs=3)
    guard_and_trigger(R, dy=0.0, dz=-0.009)
    g, bot, top = ar_grip(R, dz=-0.009)
    st = [(0.0, 0.02), (-0.03, 0.017), (-0.27, 0.004), (-0.285, -0.002), (-0.29, -0.115), (-0.275, -0.12), (-0.24, -0.115),
          (-0.10, -0.068), (-0.02, -0.05), (0.0, -0.035)]
    bm_obj("Stock", bm_profile(st, 0.04), "Polymer", R, bevel=0.005, segs=3)
    sight = bm_box((0.018, 0.012, 0.006), (0, 0.03, 0.031))
    bm_box((0.004, 0.012, 0.012), (0.007, 0.03, 0.037), sight)
    bm_box((0.004, 0.012, 0.012), (-0.007, 0.03, 0.037), sight)
    bm_obj("RearSight", sight, "Metal", R, bevel=0.0008)
    empty("Muzzle", (0, 0.632, 0.008), R)
    empty("Eject", (0.02, 0.085, 0.006), R)
    empty("LoadPort", (0, 0.11, -0.045), R)
    views(R, (-0.085, -0.25, 0.06), (0, -0.2, 0.0275))
    grip_hand("HandR", R, bot, top, 1, elbow=(0.10, -0.25, -0.27), index_to=(0.006, 0.070, -0.048),
              thumb_tip=(-0.02, 0.05, -0.03))
    H = under_hand("HandL", R, (0, 0.335, -0.019), 0.026, elbow=(-0.21, 0.02, -0.31))
    return R


def make_ls():
    R = gun_root("ls")
    stock = [(-0.33, 0.030), (-0.31, 0.034), (-0.20, 0.024), (-0.07, 0.008), (-0.02, 0.0), (0.02, -0.010), (0.45, -0.010),
             (0.455, -0.018), (0.452, -0.040), (0.44, -0.046), (0.14, -0.046), (0.12, -0.040), (0.104, -0.040),
             (0.072, -0.040), (0.062, -0.052), (0.052, -0.09), (0.044, -0.125), (0.036, -0.132), (0.004, -0.132),
             (-0.002, -0.124), (0.004, -0.09), (0.008, -0.062), (-0.006, -0.052), (-0.06, -0.058), (-0.18, -0.085),
             (-0.30, -0.10), (-0.325, -0.098), (-0.335, -0.09)]
    bm_obj("Chassis", bm_profile(stock, 0.042), "Accent", R, bevel=0.006, segs=3, angle=30)
    bm_obj("ButtPad", bm_profile([(-0.335, 0.03), (-0.325, 0.034), (-0.325, -0.098), (-0.337, -0.09)], 0.044), "Polymer", R, bevel=0.004)
    bm_obj("Receiver", bm_cyl(0.017, 0.017, -0.01, 0.2, segs=28), "Metal", R, bevel=0.002)
    bm_obj("Barrel", bm_cyl(0.0125, 0.0092, 0.2, 0.85, segs=24), "Metal", R, bevel=0.001)
    mb_cut = bmesh.new()
    for y in (0.868, 0.888):
        bm_box((0.04, 0.008, 0.011), (0, y, 0), mb_cut)
    mb_cut = cutter("brakecut", mb_cut)
    bm_obj("Brake", bm_profile([(0.848, -0.013), (0.905, -0.013), (0.905, 0.013), (0.848, 0.013)], 0.03), "Metal", R,
           cuts=[mb_cut], bevel=0.003)
    bore(0.905, 0.005, 0.0, R)
    B = bmesh.new()
    bm_cyl(0.0125, 0.0125, -0.04, 0.0, segs=20, bm=B)
    bm_rod((0.012, 0.015, 0.004), (0.046, 0.008, -0.012), 0.0037, bm=B)
    bm_sphere(0.0095, (0.048, 0.008, -0.014), bm=B, u=14, v=10)
    bm_obj("Bolt", B, "Metal", R, bevel=0.001)
    bm_obj("Mag", bm_profile([(0.106, -0.04), (0.158, -0.04), (0.160, -0.076), (0.104, -0.076)], 0.03), "Metal", R, bevel=0.002)
    guard_and_trigger(R, dy=0.016, dz=-0.012)
    zc = 0.064
    rings = bmesh.new()
    for y in (0.035, 0.145):
        bm_box((0.028, 0.016, 0.03), (0, y, 0.032), rings)
        bm_cyl(0.0165, 0.0165, y - 0.008, y + 0.008, z=zc, segs=24, bm=rings)
    bm_obj("ScopeRings", rings, "Metal", R, bevel=0.0015)
    sc = bmesh.new()
    bm_cyl(0.0127, 0.0127, -0.06, 0.22, z=zc, segs=32, bm=sc)
    bm_cyl(0.0127, 0.025, 0.22, 0.27, z=zc, segs=32, bm=sc)
    bm_cyl(0.025, 0.025, 0.27, 0.335, z=zc, segs=32, bm=sc)
    bm_cyl(0.0205, 0.0127, -0.11, -0.06, z=zc, segs=32, bm=sc)
    bm_cyl(0.0205, 0.0205, -0.15, -0.11, z=zc, segs=32, bm=sc)
    bm_vcyl(0.012, zc, zc + 0.032, 0, 0.09, segs=20, bm=sc)
    bm_xcyl(0.012, 0, 0.032, 0.09, zc, segs=20, bm=sc)
    bm_xcyl(0.009, -0.026, 0, 0.09, zc, segs=16, bm=sc)
    bm_obj("Scope", sc, "Polymer", R, bevel=0.0015, angle=30)
    bm_obj("ScopeLensF", bm_cyl(0.022, 0.022, 0.333, 0.3365, z=zc, segs=32), "Glass", R, bevel=0, smooth=False)
    bm_obj("ScopeLensR", bm_cyl(0.017, 0.017, -0.1515, -0.149, z=zc, segs=32), "Glass", R, bevel=0, smooth=False)
    empty("Muzzle", (0, 0.907, 0), R)
    empty("Eject", (0.02, 0.06, 0.008), R)
    views(R, (-0.09, -0.32, 0.085), (0, -0.25, zc))
    grip_hand("HandR", R, V((0, 0.020, -0.132)), V((0, 0.037, -0.046)), 1, elbow=(0.10, -0.28, -0.27),
              index_to=(0.006, 0.084, -0.054), thumb_tip=(-0.022, 0.03, -0.028))
    under_hand("HandL", R, (0, 0.31, -0.028), 0.024, elbow=(-0.21, 0.0, -0.31))
    return R


# ---------------- imported models (GLB from the user) ----------------

HERE = os.path.dirname(os.path.abspath(__file__))
TEX_OUT = os.path.join(HERE, "..", "..", "Assets", "AronexAR", "Resources", "GunTex")


def import_glb(gid, path, length, flip=False):
    """Imports a one-piece GLB gun, turns it to the game's axes (muzzle +Y, up +Z, bore at z=0),
    scales it to `length` metres, saves its texture for Unity and returns (root, mesh object)."""
    R = gun_root(gid)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH"]
    bpy.context.view_layer.update()
    # Bake every mesh into world space and join them.
    me = bpy.data.meshes.new(gid + "Body")
    bm = bmesh.new()
    for o in meshes:
        tmp = o.data.copy()
        tmp.transform(o.matrix_world)
        bm.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
    img = None
    for o in meshes:
        for m in o.data.materials:
            if m and m.use_nodes:
                for n in m.node_tree.nodes:
                    if n.type == "TEX_IMAGE" and n.image is not None and img is None:
                        img = n.image
    bm.to_mesh(me)
    bm.free()
    for o in new:
        bpy.data.objects.remove(o)
    # Longest axis = barrel. Muzzle end = the end with the thinner cross-section (the grip end is tall).
    vs = [v.co.copy() for v in me.vertices]
    mn = V((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = V((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    size = mx - mn
    ax = max(range(3), key=lambda i: size[i])
    others = [i for i in range(3) if i != ax]
    up = max(others, key=lambda i: size[i])      # the grip makes the gun tallest vertically
    side = [i for i in others if i != up][0]
    def ext(sel):
        pts = [v for v in vs if sel(v[ax])]
        return max(v[up] for v in pts) - min(v[up] for v in pts) if pts else 0.0
    lo, hi = mn[ax], mx[ax]
    tall_lo = ext(lambda t: t < lo + 0.25 * (hi - lo))
    tall_hi = ext(lambda t: t > hi - 0.25 * (hi - lo))
    fwd_sign = 1.0 if tall_lo > tall_hi else -1.0        # muzzle is at the short end
    # Up: the barrel (muzzle end) sits at the top of the gun; grip hangs below.
    muz = [v for v in vs if (v[ax] - lo if fwd_sign > 0 else hi - v[ax]) > 0.85 * (hi - lo)]
    mz = sum(v[up] for v in muz) / len(muz)
    up_sign = 1.0 if mz > (mn[up] + mx[up]) / 2 else -1.0
    if flip:
        up_sign = -up_sign
    rows = [[0.0] * 3 for _ in range(3)]
    rows[1][ax] = fwd_sign                 # new Y
    rows[2][up] = up_sign                  # new Z
    rows[0][side] = 1.0                    # new X
    m3 = Matrix(rows)
    if m3.determinant() < 0:
        rows[0][side] = -1.0
        m3 = Matrix(rows)
    me.transform(m3.to_4x4())
    vs = [v.co.copy() for v in me.vertices]
    mn = V((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = V((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    k = length / (mx.y - mn.y)
    me.transform(Matrix.Scale(k, 4))
    vs = [v.co.copy() for v in me.vertices]
    mn = V((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
    mx = V((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
    # Bore height: centre of the front 10% of the gun.
    front = [v for v in vs if v.y > mx.y - 0.1 * (mx.y - mn.y)]
    bz = (min(v.z for v in front) + max(v.z for v in front)) / 2
    bx = (mn.x + mx.x) / 2
    me.transform(Matrix.Translation(V((-bx, -mx.y + 0.19, -bz))))   # muzzle at y=0.19 like the P9
    for p in me.polygons:
        p.use_smooth = True
    me.materials.clear()
    mat = bpy.data.materials.new("Tex")
    me.materials.append(mat)
    ob = bpy.data.objects.new("Body", me)
    link(ob, R)
    if img is not None:
        os.makedirs(TEX_OUT, exist_ok=True)
        img.filepath_raw = os.path.join(TEX_OUT, gid + ".png")
        img.file_format = "PNG"
        img.save()
    return R, ob


def grip_points(ob):
    """Finds the grip: the part hanging below the bore at the back. Returns (bottom, top) on its centre line."""
    vs = [v.co for v in ob.data.vertices]
    zmin = min(v.z for v in vs)
    y0 = min(v.y for v in vs)
    yb = y0 + 0.5 * (max(v.y for v in vs) - y0)    # the grip is in the rear half (skips the trigger guard)
    def band(z0, z1):
        pts = [v for v in vs if z0 <= v.z <= z1 and v.y < yb]
        return V((0, sum(v.y for v in pts) / len(pts), (z0 + z1) / 2)) if pts else None
    bot = band(zmin, zmin + 0.012)
    top = band(zmin * 0.42 - 0.006, zmin * 0.42 + 0.006)
    return bot, top


def glb_pistol(gid, file, length, flip=False):
    R, body = import_glb(gid, os.path.join(HERE, "glb", file), length, flip)
    vs = [v.co for v in body.data.vertices]
    ymax = max(v.y for v in vs)
    empty("Muzzle", (0, ymax + 0.002, 0), R)
    # Revolvers keep their casings: no Eject point.
    bot, top = grip_points(body)
    # Sights sit on top of the gun: the camera aims along the top edge.
    topz = max(v.z for v in vs if v.y > ymax - 0.06)
    views(R, (-0.06, -0.25, 0.03), (0, -0.27, topz + 0.004))
    ax = (top - bot).normalized()
    h = (top - bot).length
    grip_hand("HandR", R, bot, top, 1, elbow=(0.085, -0.30, -0.27), depth=0.024, width=0.0145,
              index_to=(0.0055, top.y + 0.045, top.z - 0.004), thumb_tip=(-0.0175, top.y + 0.03, top.z + 0.018))
    F = Frame((top + bot) / 2 - ax * 0.008, ax, V((-1, 0, 0)), -1, 0.040, 0.032)
    zs = [0.004, -0.016, -0.035, -0.052]
    fingers = [[F.P(40, z, 0.009), F.P(80, z, 0.009), F.P(118, z - 0.003, 0.009), F.P(150, z - 0.005, 0.008)] for z in zs]
    palm = [(F.P(th, z, 0.010), 0.0125) for th in (-45, -15, 12, 35) for z in (zs[0], zs[1], zs[2], zs[3] - 0.004)]
    thumb = [F.P(-5, zs[0] - 0.004, 0.012), (-0.022, top.y + 0.01, top.z + 0.006), (-0.020, top.y + 0.04, top.z + 0.012)]
    wrist = F.P(-40, zs[3] - 0.018, 0.03)
    empty("PalmL", F.P(0, (zs[1] + zs[2]) / 2, 0.0), R)
    make_arm("HandL", R, fingers, thumb, palm, wrist, (-0.17, -0.27, -0.26), grip=((top + bot) / 2, ax), watch=True)
    print("[guns]", gid, "grip", tuple(round(c, 3) for c in bot), tuple(round(c, 3) for c in top))
    return R


def make_kraken():
    return glb_pistol("kr", "kraken.glb", 0.30)


def make_chrono():
    return glb_pistol("ch", "chrono.glb", 0.34)


def make_props():
    R = empty("props", (0, 0, 0), None)
    G = empty("Grenade", (0, 0, 0), R)
    body = bm_sphere(0.028, (0, 0, 0), scale=(1, 1, 1.18), u=24, v=16)
    bm_obj("GrenadeBody", body, "Olive", G, bevel=0, smooth=True)
    bm_obj("GrenadeFuse", bm_vcyl(0.010, 0.028, 0.046, 0, 0, segs=16), "Metal", G, bevel=0.0012)
    sp = [(0.0, 0.044), (0.008, 0.046), (0.012, 0.04), (0.016, 0.0), (0.014, -0.02), (0.011, -0.02), (0.013, 0.0),
          (0.009, 0.038), (0.006, 0.042), (0.0, 0.041)]
    spoon = bm_profile([(y, z) for y, z in sp], 0.012)
    bmesh.ops.rotate(spoon, verts=spoon.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi / 2, 3, "Z"))
    bmesh.ops.translate(spoon, verts=spoon.verts, vec=(0.018, 0, 0))
    bm_obj("GrenadeSpoon", spoon, "Metal", G, bevel=0.0006)
    ring = bmesh.new()
    for i in range(20):
        a = i / 20 * math.tau
        a2 = (i + 1) / 20 * math.tau
        bm_rod((-0.004, 0.012 + math.cos(a) * 0.011, 0.04 + math.sin(a) * 0.011),
               (-0.004, 0.012 + math.cos(a2) * 0.011, 0.04 + math.sin(a2) * 0.011), 0.0013, segs=6, bm=ring)
    bm_obj("GrenadeRing", ring, "Metal", G, bevel=0, smooth=True)
    C = empty("Coin", (0, 0, 0), R)
    coin = bm_xcyl(0.028, -0.003, 0.003, 0, 0, segs=40)
    bm_obj("CoinBody", coin, "Gold", C, bevel=0.0012)
    star = bmesh.new()
    pts = []
    for i in range(10):
        a = i / 10 * math.tau + math.pi / 2
        r = 0.016 if i % 2 == 0 else 0.0068
        pts.append((math.cos(a) * r, math.sin(a) * r))
    for side in (-1, 1):
        vs = [star.verts.new((side * 0.0028, y, z)) for (y, z) in pts]
        f = star.faces.new(vs)
        r = bmesh.ops.extrude_face_region(star, geom=[f])
        nv = [g for g in r["geom"] if isinstance(g, bmesh.types.BMVert)]
        bmesh.ops.translate(star, verts=nv, vec=(side * 0.0012, 0, 0))
    bmesh.ops.triangulate(star, faces=[f for f in star.faces if len(f.verts) > 4], quad_method="BEAUTY", ngon_method="EAR_CLIP")
    bm_obj("CoinStar", star, "Gold", C, bevel=0.0004, segs=1)
    S = empty("Shell", (0, 0, 0), R)
    bm_obj("ShellHull", bm_cyl(0.0102, 0.0102, 0.012, 0.068, segs=20), "ShellRed", S, bevel=0.0012)
    bm_obj("ShellHead", bm_cyl(0.0108, 0.0108, 0.0, 0.016, segs=20), "Brass", S, bevel=0.0008)
    bm_obj("ShellRim", bm_cyl(0.0116, 0.0116, 0.0, 0.0018, segs=20), "Brass", S, bevel=0.0004)
    Cs = empty("Casing", (0, 0, 0), R)
    bm_obj("CasingBody", bm_cyl(0.0048, 0.0045, 0.0, 0.021, segs=14), "Brass", Cs, bevel=0.0005)
    return R


# ---------------- export + preview ----------------

def export(root, path):
    # The FBX exporter's bake_space_transform breaks nested parents (grandchildren land in the wrong
    # place in Unity). Flatten them under the root as "Name@Parent"; AronexModelImport re-parents them.
    bpy.context.view_layer.update()   # world matrices of freshly created objects are stale until evaluated
    flat = []
    for o in list(root.children_recursive):
        if o.parent is not None and o.parent != root:
            flat.append((o, o.parent, o.name, o.matrix_world.copy()))
    for o, par, name, mw in flat:
        o.name = name + "@" + par.name
        o.parent = root
        o.matrix_world = mw
    bpy.context.view_layer.update()
    _export(root, path)
    for o, par, name, mw in reversed(flat):
        o.parent = par
        o.matrix_world = mw
        o.name = name
    bpy.context.view_layer.update()


def _export(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for o in root.children_recursive:
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
                             use_mesh_modifiers=True, mesh_smooth_type="OFF", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_ALL", add_leaf_bones=False,
                             bake_anim=False, use_custom_props=False)


def setup_render():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light = "STUDIO"
    sc.display.shading.color_type = "MATERIAL"
    sc.display.shading.show_cavity = True
    sc.display.shading.show_specular_highlight = True
    sc.render.resolution_x = 1100
    sc.render.resolution_y = 495
    sc.render.film_transparent = False
    if sc.world is None:
        sc.world = bpy.data.worlds.new("W")
    sc.world.color = (0.45, 0.47, 0.5)
    sc.display.shading.background_type = "WORLD"


def render(path, loc, rot, ortho=None, fov=VM_FOV):
    cam_d = bpy.data.cameras.new("Cam")
    cam_d.clip_start = 0.01
    if ortho:
        cam_d.type = "ORTHO"
        cam_d.ortho_scale = ortho
    else:
        cam_d.sensor_fit = "VERTICAL"
        cam_d.angle = math.radians(fov)
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.scene.collection.objects.link(cam)
    cam.location = loc
    cam.rotation_euler = rot
    bpy.context.scene.camera = cam
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def build(gid, fn):
    reset()
    setup_render()
    root = fn()
    export(root, os.path.join(OUT, gid + ".fbx"))
    if gid == "props":
        render(os.path.join(PREV, gid + "_side.png"), (0.5, 0.0, 0.0), (math.radians(90), 0, math.radians(90)), ortho=0.16)
        return
    hip = root.children and [o for o in root.children if o.name.startswith("ViewHip")][0]
    ads = [o for o in root.children if o.name.startswith("ViewADS")][0]
    render(os.path.join(PREV, gid + "_hip.png"), hip.location, (math.radians(90 - HIP_PITCH), 0, math.radians(-HIP_YAW)))
    render(os.path.join(PREV, gid + "_ads.png"), ads.location, (math.radians(90), 0, 0))
    render(os.path.join(PREV, gid + "_side.png"), (1.0, 0.25, -0.05), (math.radians(90), 0, math.radians(90)), ortho=1.3)
    if DEBUG:
        for o in root.children:
            if o.name.startswith("HandR") or o.name.startswith("HandL"):
                c = o.location
                render(os.path.join(PREV, gid + "_" + o.name + "_r.png"), (c.x + 0.5, c.y + 0.03, c.z + 0.02), (math.radians(90), 0, math.radians(90)), ortho=0.22)
                render(os.path.join(PREV, gid + "_" + o.name + "_l.png"), (c.x - 0.5, c.y + 0.03, c.z + 0.02), (math.radians(90), 0, math.radians(-90)), ortho=0.22)
                render(os.path.join(PREV, gid + "_" + o.name + "_b.png"), (c.x, c.y + 0.03, c.z - 0.5), (0, 0, 0), ortho=0.22)
                render(os.path.join(PREV, gid + "_" + o.name + "_f.png"), (c.x, c.y + 0.5, c.z + 0.02), (math.radians(90), 0, math.radians(180)), ortho=0.22)
    print("[guns] built", gid)


GUNS = [("p9", make_p9), ("vx9", make_vx9), ("ar7", make_ar7), ("b12", make_b12), ("ls", make_ls), ("props", make_props),
        ("kr", make_kraken), ("ch", make_chrono)]
for gid, fn in GUNS:
    if ONLY and gid != ONLY:
        continue
    build(gid, fn)
print("[guns] done")
