# Aronex AR - app icon.
# Run:  blender -b --factory-startup -P make_icon.py -- <out_dir>
# Renders icon.png (full square), icon_fg.png (emblem on transparent, for Android adaptive icons),
# icon_bg.png (background only) and logo.png (emblem on transparent, used by the in-game intro).
# Design: a geometric "A" (chevron + crosshair crossbar) inside a broken neon reticle; magenta/cyan glow on deep navy.

import bpy, bmesh, math, sys, os
from mathutils import Vector, Euler

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "//icon"
os.makedirs(OUT, exist_ok=True)
V = Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"
sc.cycles.samples = 96
sc.cycles.use_denoising = True
sc.cycles.device = "CPU"
sc.render.resolution_x = 1024
sc.render.resolution_y = 1024
sc.view_settings.view_transform = "Standard"
sc.view_settings.look = "None"
sc.world = bpy.data.worlds.new("W")
sc.world.use_nodes = True
sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
sc.world.node_tree.nodes["Background"].inputs[1].default_value = 0.0


def link(ob):
    sc.collection.objects.link(ob)
    return ob


def emit_mat(name, col, strength, base=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*(base or col), 1)
    b.inputs["Emission Color"].default_value = (*col, 1)
    b.inputs["Emission Strength"].default_value = strength
    b.inputs["Roughness"].default_value = 0.3
    return m


def metal_mat(name, col, edge_glow=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Metallic"].default_value = 0.9
    b.inputs["Roughness"].default_value = 0.28
    return m


def mesh_from_bm(name, bm, mat):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = link(bpy.data.objects.new(name, me))
    me.materials.append(mat)
    for p in me.polygons:
        p.use_smooth = False
    return ob


def bar(name, a, b, w, depth, mat, z=0.0):
    """Flat extruded bar from a to b (in XY), width w."""
    a, b = V((a[0], a[1], 0)), V((b[0], b[1], 0))
    d = (b - a).normalized()
    n = V((-d.y, d.x, 0)) * (w / 2)
    bm = bmesh.new()
    pts = [a + n, b + n, b - n, a - n]
    vs = [bm.verts.new((p.x, p.y, z)) for p in pts]
    f = bm.faces.new(vs)
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    for v in [e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)]:
        v.co.z += depth
    ob = mesh_from_bm(name, bm, mat)
    bv = ob.modifiers.new("bev", "BEVEL")
    bv.width = 0.012
    bv.segments = 3
    return ob


def arc(name, r, w, a0, a1, depth, mat, segs=48, z=0.0):
    bm = bmesh.new()
    outer, inner = [], []
    for i in range(segs + 1):
        a = math.radians(a0 + (a1 - a0) * i / segs)
        outer.append(bm.verts.new((math.cos(a) * (r + w / 2), math.sin(a) * (r + w / 2), z)))
        inner.append(bm.verts.new((math.cos(a) * (r - w / 2), math.sin(a) * (r - w / 2), z)))
    faces = []
    for i in range(segs):
        faces.append(bm.faces.new([outer[i], outer[i + 1], inner[i + 1], inner[i]]))
    r2 = bmesh.ops.extrude_face_region(bm, geom=faces)
    for v in [e for e in r2["geom"] if isinstance(e, bmesh.types.BMVert)]:
        v.co.z += depth
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    ob = mesh_from_bm(name, bm, mat)
    bv = ob.modifiers.new("bev", "BEVEL")
    bv.width = 0.008
    bv.segments = 2
    return ob


CYAN = (0.0, 0.85, 1.0)
MAG = (1.0, 0.12, 0.62)
cyan = emit_mat("Cyan", CYAN, 4.0)
mag = emit_mat("Magenta", MAG, 3.5)
steel = metal_mat("Steel", (0.08, 0.09, 0.12))
white = emit_mat("White", (1, 1, 1), 6.0)

emblem = []
# Reticle: four arcs with gaps at N/E/S/W, plus tick marks pointing in.
for k in range(4):
    c = 90 * k + 45
    emblem.append(arc("Ring%d" % k, 1.62, 0.085, c - 33, c + 33, 0.06, cyan))
for k in range(4):
    a = math.radians(90 * k)
    d = V((math.cos(a), math.sin(a), 0))
    emblem.append(bar("Tick%d" % k, d * 1.86, d * 1.42, 0.085, 0.06, cyan))
# Outer thin ring
emblem.append(arc("Outer", 1.86, 0.03, 0, 360, 0.03, mag, segs=128))

# Geometric "A": two thick legs (steel with magenta glow core), crossbar is a cyan crosshair line.
top = V((0, 1.12))
for s in (-1, 1):
    foot = V((0.78 * s, -1.0))
    emblem.append(bar("Leg%d" % s, top + V((0.02 * s, 0)), foot, 0.34, 0.22, steel, z=0.06))
    emblem.append(bar("LegGlow%d" % s, top + V((0.02 * s, -0.08)), foot + V((0, 0.06)), 0.09, 0.3, mag, z=0.06))
emblem.append(bar("Cross", V((-0.98, -0.22)), V((0.98, -0.22)), 0.1, 0.32, white, z=0.06))
# Apex: small diamond "sight"
bm = bmesh.new()
pts = [(0, 1.42), (0.14, 1.27), (0, 1.12), (-0.14, 1.27)]
f = bm.faces.new([bm.verts.new((x, y, 0.06)) for x, y in pts])
r = bmesh.ops.extrude_face_region(bm, geom=[f])
for v in [e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)]:
    v.co.z += 0.3
emblem.append(mesh_from_bm("Apex", bm, white))
# Centre dot on the crossbar
bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=12, radius=0.1)
bmesh.ops.translate(bm, vec=V((0, -0.22, 0.4)), verts=bm.verts)
emblem.append(mesh_from_bm("Dot", bm, white))

# Background: deep navy radial gradient card + faint grid.
bgm = bpy.data.materials.new("BG")
bgm.use_nodes = True
nt = bgm.node_tree
for n in list(nt.nodes):
    nt.nodes.remove(n)
o = nt.nodes.new("ShaderNodeOutputMaterial")
em = nt.nodes.new("ShaderNodeEmission")
tc = nt.nodes.new("ShaderNodeTexCoord")
grad = nt.nodes.new("ShaderNodeTexGradient")
grad.gradient_type = "SPHERICAL"
mp = nt.nodes.new("ShaderNodeMapping")
mp.inputs["Scale"].default_value = (0.42, 0.42, 1)
ramp = nt.nodes.new("ShaderNodeValToRGB")
ramp.color_ramp.elements[0].color = (0.004, 0.006, 0.02, 1)
ramp.color_ramp.elements[1].color = (0.03, 0.05, 0.14, 1)
nt.links.new(tc.outputs["Object"], mp.inputs["Vector"])
nt.links.new(mp.outputs["Vector"], grad.inputs["Vector"])
nt.links.new(grad.outputs["Color"], ramp.inputs["Fac"])
nt.links.new(ramp.outputs["Color"], em.inputs["Color"])
em.inputs["Strength"].default_value = 1.0
nt.links.new(em.outputs[0], o.inputs[0])
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=2.6)
bg = mesh_from_bm("BG", bm, bgm)
bg.location.z = -0.3
grid = []
for i in range(-6, 7):
    grid.append(bar("GX%d" % i, V((i * 0.42, -2.6)), V((i * 0.42, 2.6)), 0.008, 0.001, emit_mat("Grid%d" % i, (0.1, 0.3, 0.6), 0.22, base=(0, 0, 0)), z=-0.29))
    grid.append(bar("GY%d" % i, V((-2.6, i * 0.42)), V((2.6, i * 0.42)), 0.008, 0.001, emit_mat("GridY%d" % i, (0.1, 0.3, 0.6), 0.22, base=(0, 0, 0)), z=-0.29))

# Soft key light so the steel legs read as 3D.
ld = bpy.data.lights.new("Key", "AREA")
ld.energy = 900
ld.size = 3
key = link(bpy.data.objects.new("Key", ld))
key.location = (-2.5, 2.5, 4)
key.rotation_euler = Euler((math.radians(-35), math.radians(-30), 0))
ld2 = bpy.data.lights.new("Rim", "AREA")
ld2.energy = 500
ld2.color = MAG
ld2.size = 2
rim = link(bpy.data.objects.new("Rim", ld2))
rim.location = (3, -2, 2)
rim.rotation_euler = Euler((math.radians(50), math.radians(40), 0))

cd = bpy.data.cameras.new("Cam")
cd.type = "ORTHO"
cd.ortho_scale = 4.6
cam = link(bpy.data.objects.new("Cam", cd))
cam.location = (0, 0, 10)
sc.camera = cam

# Neon bloom via the compositor.
sc.use_nodes = True
ct = sc.node_tree
for n in list(ct.nodes):
    ct.nodes.remove(n)
rl = ct.nodes.new("CompositorNodeRLayers")
gl = ct.nodes.new("CompositorNodeGlare")
try:
    gl.glare_type = "FOG_GLOW"
except Exception:
    pass
for attr, val in (("quality", "HIGH"), ("size", 8), ("mix", 0.0)):
    try:
        setattr(gl, attr, val)
    except Exception:
        pass
for sock, val in (("Size", 0.7), ("Strength", 1.0), ("Threshold", 1.0)):
    if sock in gl.inputs:
        try:
            gl.inputs[sock].default_value = val
        except Exception:
            pass
comp = ct.nodes.new("CompositorNodeComposite")
ct.links.new(rl.outputs["Image"], gl.inputs["Image"])
ct.links.new(gl.outputs["Image"], comp.inputs["Image"])
if "Alpha" in comp.inputs:
    ct.links.new(rl.outputs["Alpha"], comp.inputs["Alpha"])


def render(path, transparent, show_bg, show_emblem, scale=1.0):
    sc.render.film_transparent = transparent
    bg.hide_render = not show_bg
    for g in grid:
        g.hide_render = not show_bg
    for e in emblem:
        e.hide_render = not show_emblem
    cd.ortho_scale = 4.6 / scale
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA" if transparent else "RGB"
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[icon] wrote", path)


render(os.path.join(OUT, "icon.png"), False, True, True)
render(os.path.join(OUT, "icon_bg.png"), False, True, False)
render(os.path.join(OUT, "icon_fg.png"), True, False, True, scale=0.72)   # adaptive icon safe zone
render(os.path.join(OUT, "logo.png"), True, False, True, scale=1.15)
