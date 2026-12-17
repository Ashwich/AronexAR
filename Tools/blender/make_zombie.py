# Aronex AR - organic zombie body parts.
# Run:  blender -b --factory-startup -P make_zombie.py -- <fbx_out_dir> <preview_dir>
# Coordinates (metres): +Y forward, +Z up, +X right; feet on z = 0, ~1.78 m tall.
# Limbs and torso are skin-modifier skeletons + subdivision (continuous, smooth joints); the head is a
# sculpted sphere (jaw, brow, sockets, nose, cheekbones). Clothes are torn (holes and ragged hems) over a
# skin body, and blood / rot / hair are painted onto faces.
# One object per animated part, origin at the joint the game rotates it around (matches Zombie.cs):
# LegL, LegR (hips), Torso, Head (neck), ArmL, ArmR (shoulders).
# Materials (re-coloured per zombie in Unity): Skin, Rot, Shirt, Pants, Shoe, Blood, Eye, Mouth, Teeth, Hair.

import bpy, bmesh, math, sys, os, random
from mathutils import Vector, Matrix, Euler, noise

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if len(argv) > 0 else "//out"
PREV = argv[1] if len(argv) > 1 else "//prev"
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREV, exist_ok=True)
V = Vector
M = {}
random.seed(7)

bpy.ops.wm.read_factory_settings(use_empty=True)
MATS = [
    ("Skin",  (0.36, 0.42, 0.30), 0.7),
    ("Rot",   (0.22, 0.24, 0.15), 0.6),
    ("Shirt", (0.30, 0.34, 0.42), 0.95),
    ("Pants", (0.16, 0.18, 0.24), 0.95),
    ("Shoe",  (0.10, 0.09, 0.08), 0.6),
    ("Blood", (0.30, 0.02, 0.02), 0.3),
    ("Eye",   (0.85, 1.0, 0.2),   0.2),
    ("Mouth", (0.06, 0.01, 0.01), 0.5),
    ("Teeth", (0.62, 0.57, 0.42), 0.4),
    ("Hair",  (0.07, 0.06, 0.05), 0.9),
]
for name, col, rough in MATS:
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Roughness"].default_value = rough
    m.diffuse_color = (*col, 1)
    m.roughness = rough
    M[name] = m

scene = bpy.context.scene


def link(ob, parent=None):
    scene.collection.objects.link(ob)
    if parent is not None:
        ob.parent = parent
    return ob


def bake(ob):
    """Applies all modifiers."""
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear()
    old = ob.data
    ob.data = me
    bpy.data.meshes.remove(old)
    return ob


def decimate(ob, tris):
    n = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    if n > tris:
        d = ob.modifiers.new("dec", "DECIMATE")
        d.ratio = tris / n
        bake(ob)


def skin_mesh(name, verts, edges, radii, mat, sub=2, tris=800, smooth=True):
    """Skin-modifier skeleton -> smooth organic tube mesh."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([V(v) for v in verts], edges, [])
    ob = link(bpy.data.objects.new(name, me))
    sk = ob.modifiers.new("skin", "SKIN")
    sk.use_smooth_shade = True
    sv = me.skin_vertices[0].data
    for i, r in enumerate(radii):
        sv[i].radius = r if isinstance(r, tuple) else (r, r)
    sv[0].use_root = True
    ss = ob.modifiers.new("sub", "SUBSURF")
    ss.levels = sub
    ss.render_levels = sub
    bake(ob)
    me = ob.data
    me.materials.append(M[mat])
    for p in me.polygons:
        p.use_smooth = smooth
    decimate(ob, tris)
    return ob


def add_mat(ob, name):
    if M[name].name not in [m.name for m in ob.data.materials]:
        ob.data.materials.append(M[name])
    return [m.name for m in ob.data.materials].index(M[name].name)


def paint(ob, mat, fn):
    """Assigns `mat` to faces whose centre (world-ish coords) satisfies fn(c)."""
    idx = add_mat(ob, mat)
    for p in ob.data.polygons:
        if fn(V(p.center)):
            p.material_index = idx


def tear(ob, fn):
    """Deletes faces where fn(c) is true: holes and ragged hems in clothing."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.faces.ensure_lookup_table()
    kill = [f for f in bm.faces if fn(f.calc_center_median())]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(ob.data)
    bm.free()


def nz(c, s=12.0, seed=0.0):
    return noise.noise(V((c.x * s + seed, c.y * s - seed, c.z * s + seed * 0.5)))   # -1..1


def ico(name, p, r, mat, scale=(1, 1, 1), sub=2):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    bmesh.ops.scale(bm, vec=V(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=V(p), verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for f in me.polygons:
        f.use_smooth = True
    ob = link(bpy.data.objects.new(name, me))
    me.materials.append(M[mat])
    return ob


def box(name, p, size, mat, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=V(size), verts=bm.verts)
    bmesh.ops.rotate(bm, verts=bm.verts, cent=V((0, 0, 0)), matrix=Euler([math.radians(a) for a in rot]).to_matrix())
    bmesh.ops.translate(bm, vec=V(p), verts=bm.verts)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = link(bpy.data.objects.new(name, me))
    me.materials.append(M[mat])
    return ob


def box_uv(me, scale=3.0):
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            c = l.vert.co
            u, v = (c.y, c.z) if ax == 0 else (c.x, c.z) if ax == 1 else (c.x, c.y)
            l[uv].uv = (u * scale, v * scale)
    bm.to_mesh(me)
    bm.free()


def part(name, pivot, pieces, root):
    """Joins pieces into one object whose origin is the joint."""
    with bpy.context.temp_override(active_object=pieces[0], selected_editable_objects=pieces, object=pieces[0]):
        bpy.ops.object.join()
    ob = pieces[0]
    ob.name = name
    ob.data.name = name
    ob.data.transform(Matrix.Translation(-V(pivot)))
    ob.location = V(pivot)
    box_uv(ob.data)
    ob.parent = root
    return ob


def ss(a, b, x):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def mix(a, b, t):
    return V(a).lerp(V(b), t)


ROT, BRUISE, BLOOD, DIRT = (0.45, 0.5, 0.28), (0.62, 0.4, 0.62), (0.8, 0.12, 0.1), (0.62, 0.56, 0.45)


def skin_col(seed, rot=0.15, blood=None, extra=None):
    """Smooth mottled decay: rot patches, bruises, blood. Multiplied by the per-zombie skin tint in Unity."""
    def f(c):
        col = V((1, 1, 1))
        col = mix(col, ROT, ss(rot - 0.1, rot + 0.4, nz(c, 9.0, seed)))
        col = mix(col, BRUISE, ss(0.35, 0.75, nz(c, 4.5, seed + 5)) * 0.7)
        col *= 0.9 + 0.1 * nz(c, 60.0, seed + 2)
        if blood:
            col = mix(col, BLOOD, max(0.0, min(1.0, blood(c))))
        if extra:
            col = extra(c, col)
        return col
    return f


def cloth_col(seed, blood=None):
    def f(c):
        col = mix(V((1, 1, 1)), DIRT, ss(-0.2, 0.6, nz(c, 5.0, seed)) * 0.8)
        col *= 0.88 + 0.12 * nz(c, 50.0, seed + 1)
        if blood:
            col = mix(col, BLOOD, max(0.0, min(1.0, blood(c))))
        return col
    return f


def vcol(ob, fn):
    me = ob.data
    if "Col" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Col"])
    at = me.color_attributes.new("Col", "BYTE_COLOR", "POINT")
    for i, v in enumerate(me.vertices):
        c = fn(V(v.co))
        at.data[i].color = (max(0, min(1, c.x)), max(0, min(1, c.y)), max(0, min(1, c.z)), 1.0)
    me.color_attributes.active_color = at


def white(ob):
    vcol(ob, lambda c: V((1, 1, 1)))


root = link(bpy.data.objects.new("Zombie", None))

# ------------------------------------------------------------------ legs (pivot at hip joint)
def leg(side):
    x = 0.105 * side
    hip, knee, ankle = (x, 0.0, 0.94), (x * 1.1, 0.03, 0.51), (x * 1.12, -0.015, 0.1)
    heel, toe = (x * 1.12, -0.045, 0.045), (x * 1.14, 0.15, 0.035)
    sd = 3.0 + side
    # Bare leg underneath (seen through torn trousers) + foot shape for the shoe.
    body = skin_mesh("LegSkin", [hip, knee, ankle], [(0, 1), (1, 2)], [0.078, 0.052, 0.04], "Skin", tris=500)
    vcol(body, skin_col(sd, blood=(lambda c: ss(0.0, 0.5, nz(c, 25.0, 4)) * ss(0.4, 0.33, c.z) * ss(0.24, 0.3, c.z)) if side > 0 else None))
    pants = skin_mesh("Pants", [(x, 0.0, 0.96), knee, (ankle[0], ankle[1], 0.15)], [(0, 1), (1, 2)],
                      [(0.09, 0.088), (0.068, 0.066), (0.058, 0.056)], "Pants", tris=900)
    # Ragged hem, and the right leg ripped open below the knee.
    tear(pants, lambda c: c.z < 0.17 + 0.04 * nz(c, 30.0, sd))
    if side > 0:
        tear(pants, lambda c: c.y > 0.0 and 0.24 < c.z < 0.44 + 0.03 * nz(c, 40.0, 9) and abs(c.x - knee[0]) < 0.05 + 0.02 * nz(c, 30.0, 2))
    vcol(pants, cloth_col(sd + 11, blood=lambda c: ss(0.25, 0.65, nz(c, 7.0, sd + 11)) + ss(0.3, 0.17, c.z) * 0.5))
    shoe = skin_mesh("Shoe", [heel, (x * 1.13, 0.05, 0.05), toe], [(0, 1), (1, 2)],
                     [(0.05, 0.055), (0.052, 0.045), (0.045, 0.032)], "Shoe", sub=2, tris=400)
    sole = box("Sole", (x * 1.13, 0.05, 0.008), (0.1, 0.27, 0.016), "Shoe")
    white(shoe); white(sole)
    return part("LegL" if side < 0 else "LegR", hip, [body, pants, shoe, sole], root)

leg(-1)
leg(1)

# ------------------------------------------------------------------ torso (pivot at hips + 0.02)
TP = (0, 0, 0.94)
spine = [(0, 0.0, 0.95), (0, 0.012, 1.12), (0, 0.0, 1.29), (0, -0.02, 1.41), (0, -0.0, 1.5)]
tv = spine + [(-0.2, -0.025, 1.44), (0.2, -0.025, 1.44)]
te = [(0, 1), (1, 2), (2, 3), (3, 4), (3, 5), (3, 6)]
torso_skin = skin_mesh("TorsoSkin", tv, te,
                       [(0.15, 0.1), (0.135, 0.095), (0.165, 0.11), (0.15, 0.1), (0.055, 0.055), (0.06, 0.06), (0.06, 0.06)], "Skin", tris=1200)
vcol(torso_skin, skin_col(21, 0.1, blood=lambda c: ss(0.0, 0.4, c.y) * ss(0.1, 0.5, nz(c, 14.0, 5)) + ss(-0.03, -0.09, c.x) * ss(0.04, 0.1, c.y) * ss(1.17, 1.22, c.z) * ss(1.37, 1.32, c.z)))
# Exposed ribs on the left of the chest
ribs = []
for i in range(4):
    ribs.append(box("Rib%d" % i, (-0.09, 0.112 - i * 0.004, 1.22 + i * 0.027), (0.075, 0.012, 0.011), "Teeth", rot=(0, -14, 8)))
shirt = skin_mesh("Shirt", tv, te,
                  [(0.165, 0.115), (0.152, 0.11), (0.18, 0.125), (0.165, 0.115), (0.07, 0.07), (0.072, 0.072), (0.072, 0.072)], "Shirt", tris=1400)
# Torn: open collar, big rip over the ribs, ragged bottom, a few small holes.
tear(shirt, lambda c: c.z > 1.47 or (c.z > 1.41 and c.y > 0.04 and abs(c.x) < 0.07))
tear(shirt, lambda c: c.y > 0.03 and c.x < -0.03 and c.x > -0.16 and 1.19 < c.z < 1.34 + 0.03 * nz(c, 30.0, 3))
tear(shirt, lambda c: c.z < 0.99 + 0.035 * nz(c, 26.0, 8))
tear(shirt, lambda c: nz(c, 22.0, 13) > 0.62)
vcol(shirt, cloth_col(17, blood=lambda c: ss(0.15, 0.55, nz(c, 6.0, 17)) * ss(-0.05, 0.05, c.y)
                       + ss(0.12, 0.04, abs(c.x)) * ss(1.3, 1.4, c.z) * ss(0.0, 0.08, c.y) * 0.9
                       + ss(-0.17, -0.12, c.x) * ss(-0.0, -0.05, c.x) * ss(1.15, 1.2, c.z) * ss(1.38, 1.33, c.z) * ss(0.0, 0.06, c.y)))
belt = skin_mesh("Belt", [(0, 0.0, 0.93), (0, 0.0, 1.0)], [(0, 1)], [(0.158, 0.11), (0.152, 0.108)], "Pants", sub=1, tris=300)
vcol(belt, cloth_col(23))
neck = skin_mesh("Neck", [(0, -0.005, 1.44), (0, 0.012, 1.63)], [(0, 1)], [(0.06, 0.06), (0.052, 0.05)], "Skin", tris=300)
vcol(neck, skin_col(4, 0.0, blood=lambda c: ss(0.0, 0.5, nz(c, 18.0, 9)) * ss(0.0, 0.04, c.y) * 0.9))
for r in ribs:
    vcol(r, lambda c: V((0.95, 0.9, 0.8)))
part("Torso", TP, [torso_skin, shirt, belt, neck] + ribs, root)

# ------------------------------------------------------------------ head (pivot at neck top)
HP = (0, 0, 1.6)
HC = V((0, 0.005, 1.735))     # head centre


def g(d, c, s):
    return math.exp(-((d - V(c).normalized()).length_squared) / (s * s))


bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=56, v_segments=40, radius=1.0)
for v in bm.verts:
    d = v.co.normalized()
    x, y, z = d
    # Base skull: taller than wide, deeper than wide.
    p = V((x * 0.083, y * 0.1, z * 0.112))
    # Narrow, tapered jaw and chin.
    if z < -0.1:
        k = min(1.0, (-0.1 - z) / 0.9)
        p.x *= 1.0 - 0.32 * k
        p.y += 0.012 * k * max(0.0, y)
        p.z -= 0.018 * k
    # Hanging lower jaw: the bottom front drops open.
    if z < -0.42 and y > 0.1:
        p.z -= 0.024 * min(1.0, (-0.42 - z) / 0.2)
        p.y -= 0.006
    p += d * 0.013 * g(d, (0, 0.9, 0.3), 0.32)                     # brow ridge
    p.y += 0.005 * g(d, (0, 0.8, 0.45), 0.5)
    for sx in (-1, 1):
        p -= d * 0.022 * g(d, (0.4 * sx, 0.88, 0.1), 0.2)           # deep eye sockets
        p += d * 0.012 * g(d, (0.66 * sx, 0.68, -0.08), 0.22)       # cheekbones
        p -= d * 0.012 * g(d, (0.6 * sx, 0.6, -0.42), 0.25)         # sunken cheeks
        p -= d * 0.006 * g(d, (0.95 * sx, 0.0, 0.35), 0.4)          # temples
    p.y += 0.026 * g(d, (0, 1.0, -0.12), 0.13)                      # nose
    p.y += 0.012 * g(d, (0, 1.0, 0.03), 0.12)                       # nose bridge
    p -= d * 0.018 * g(d, (0, 0.92, -0.5), 0.19)                    # open mouth cavity
    p.y += 0.008 * g(d, (0, 0.85, -0.83), 0.2)                      # chin
    p += d * 0.0025 * noise.noise(d * 7.0)                          # lumpy, uneven skin
    v.co = p + HC
head = bpy.data.meshes.new("HeadMesh")
bm.to_mesh(head)
bm.free()
head_ob = link(bpy.data.objects.new("HeadSkin", head))
head.materials.append(M["Skin"])
for p in head.polygons:
    p.use_smooth = True
L = lambda c: (c - HC)


def dirc(c):
    return L(c).normalized()

MOUTH = (0, 0.92, -0.5)
SCAR = (0.7, 0.4, 0.45)


def head_extra(c, col):
    d = dirc(c)
    m = ss(0.2, 0.5, g(d, MOUTH, 0.15))
    lips = ss(0.15, 0.4, g(d, MOUTH, 0.2)) * (1 - m)
    drip = ss(0.5, 0.75, d.y) * ss(-0.55, -0.75, d.z) * ss(0.0, 0.5, nz(c, 30.0, 3) + 0.3) * ss(0.4, 0.0, abs(d.x))
    col = mix(col, BLOOD, min(1.0, lips * 0.95 + drip + ss(0.4, 0.7, g(d, SCAR, 0.2)) * 0.9))
    hair = ss(0.2, 0.45, d.z + 0.25 * max(0, -d.y)) * ss(0.65, 0.45, d.y) * ss(-0.5, -0.1, nz(c, 45.0, 11)) * (1 - ss(0.3, 0.6, g(d, SCAR, 0.25)))
    col = mix(col, (0.12, 0.1, 0.09), hair)
    col = mix(col, (0.08, 0.02, 0.02), m)
    col = mix(col, (0.45, 0.38, 0.3), ss(0.3, 0.7, g(d, (0.4, 0.88, 0.1), 0.17)) * 0.6 + ss(0.3, 0.7, g(d, (-0.4, 0.88, 0.1), 0.17)) * 0.6)   # dark sockets
    return col


decimate(head_ob, 2600)
vcol(head_ob, skin_col(31, 0.05, extra=head_extra))
pieces = [head_ob]
# Glowing eyes deep in the sockets
for sx in (-1, 1):
    e = ico("Eye", HC + V((0.033 * sx, 0.066, 0.012)), 0.0135, "Eye")
    white(e)
    pieces.append(e)
# Ears
for sx in (-1, 1):
    ear = skin_mesh("Ear", [HC + V((0.08 * sx, 0.0, 0.02)), HC + V((0.088 * sx, -0.008, -0.012))], [(0, 1)], [(0.006, 0.02), (0.006, 0.016)], "Skin", sub=1, tris=120)
    vcol(ear, skin_col(33))
    pieces.append(ear)
# Crooked, broken teeth in the open mouth
for i in range(7):
    a = (i - 3) * 0.22
    if i == 2:
        continue   # missing tooth
    pieces.append(box("Tooth", HC + V((math.sin(a) * 0.03, 0.084 + math.cos(a) * 0.01 - 0.01, -0.043 - (0.003 if i % 2 else 0))),
                      (0.0075, 0.006, 0.012 + random.uniform(-0.002, 0.004)), "Teeth", rot=(random.uniform(-10, 10), 0, random.uniform(-14, 14))))
for i in range(5):
    a = (i - 2) * 0.24
    pieces.append(box("LTooth", HC + V((math.sin(a) * 0.026, 0.078 + math.cos(a) * 0.008 - 0.01, -0.082)), (0.0065, 0.005, 0.01), "Teeth",
                      rot=(0, 0, random.uniform(-15, 15))))
for o in pieces:
    if o.name.startswith("Tooth") or o.name.startswith("LTooth"):
        vcol(o, lambda c: V((0.9, 0.85, 0.7)))
part("Head", HP, pieces, root)

# ------------------------------------------------------------------ arms (pivot at shoulder)
def arm(side):
    x = 0.215 * side
    sh = (x, -0.015, 1.45)
    elbow = (x * 1.17, 0.02, 1.18)
    wrist = (x * 1.14, 0.1, 0.96)
    palm = (x * 1.13, 0.135, 0.905)
    sd = 40 + side
    verts = [sh, elbow, wrist, palm]
    edges = [(0, 1), (1, 2), (2, 3)]
    radii = [0.058, 0.044, 0.031, (0.03, 0.014)]
    # Bony, curled fingers (claws).
    for i in range(4):
        fx = palm[0] + (i - 1.5) * 0.016
        k0 = V((fx, palm[1] + 0.03, palm[2] - 0.035))
        k1 = k0 + V((0, 0.03, -0.012))
        k2 = k1 + V((0, 0.012, -0.03))
        base = len(verts)
        verts += [tuple(k0), tuple(k1), tuple(k2)]
        edges += [(3, base), (base, base + 1), (base + 1, base + 2)]
        radii += [0.0095, 0.008, 0.0062]
    t0 = V((palm[0] - 0.024 * side, palm[1] + 0.01, palm[2] - 0.005))
    base = len(verts)
    verts += [tuple(t0), tuple(t0 + V((-0.008 * side, 0.03, -0.02)))]
    edges += [(3, base), (base, base + 1)]
    radii += [0.011, 0.008]
    skin = skin_mesh("ArmSkin", verts, edges, radii, "Skin", tris=1400)
    vcol(skin, skin_col(sd, 0.15, blood=lambda c: ss(0.93, 0.86, c.z) * ss(-0.2, 0.4, nz(c, 40.0, sd))
                                             + ((ss(0.02, 0.06, c.y) * ss(1.02, 1.05, c.z) * ss(1.12, 1.09, c.z)) if side < 0 else 0.0)))
    sleeve = skin_mesh("Sleeve", [sh, elbow, (wrist[0], wrist[1], wrist[2] + 0.05)], [(0, 1), (1, 2)],
                       [(0.07, 0.07), (0.056, 0.056), (0.046, 0.046)], "Shirt", tris=600)
    # Short, shredded sleeve: torn off around the elbow.
    tear(sleeve, lambda c: c.z < (1.12 if side < 0 else 1.2) + 0.035 * nz(c, 28.0, sd))
    tear(sleeve, lambda c: nz(c, 25.0, sd + 3) > 0.6)
    vcol(sleeve, cloth_col(sd + 5, blood=lambda c: ss(0.2, 0.6, nz(c, 9.0, sd + 5))))
    return part("ArmL" if side < 0 else "ArmR", sh, [skin, sleeve], root)

arm(-1)
arm(1)

# ------------------------------------------------------------------ export
bpy.context.view_layer.update()
bpy.ops.object.select_all(action="DESELECT")
root.select_set(True)
for o in root.children:
    o.select_set(True)
bpy.context.view_layer.objects.active = root
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "zombie.fbx"), use_selection=True, object_types={"EMPTY", "MESH"},
                         use_mesh_modifiers=True, mesh_smooth_type="OFF", axis_forward="-Z", axis_up="Y",
                         bake_space_transform=True, apply_scale_options="FBX_SCALE_ALL", add_leaf_bones=False,
                         bake_anim=False, use_custom_props=False, colors_type="SRGB")
tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in root.children)
print("[zombie] exported, triangles:", tris, [(o.name, len(o.data.polygons)) for o in root.children])

# ------------------------------------------------------------------ previews
sc = scene
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"
sc.display.shading.color_type = "VERTEX"
sc.display.shading.show_cavity = True
sc.render.resolution_x = 700
sc.render.resolution_y = 900
sc.world = bpy.data.worlds.new("W")
sc.world.color = (0.55, 0.57, 0.6)
sc.display.shading.background_type = "WORLD"


def shot(path, loc, rot, ortho):
    cd = bpy.data.cameras.new("C")
    cd.type = "ORTHO"
    cd.ortho_scale = ortho
    cam = link(bpy.data.objects.new("C", cd))
    cam.location = loc
    cam.rotation_euler = [math.radians(a) for a in rot]
    sc.camera = cam
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)

shot(os.path.join(PREV, "zombie_front.png"), (0.6, 3, 0.95), (90, 0, 168), 2.0)
shot(os.path.join(PREV, "zombie_side.png"), (3, 0, 0.95), (90, 0, 90), 2.0)
shot(os.path.join(PREV, "zombie_face.png"), (0.25, 1, 1.72), (90, 0, 166), 0.34)
