# Contact-sheet renders of the rigged zombies: blender -b -P zprev.py -- z1 z2 gore
import bpy, sys, pickle, math, numpy as np
from mathutils import Vector as V
CI = "E:/AronexAR-ci/v2"
for f in sys.argv[sys.argv.index("--") + 1:]:
    bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
    Z = pickle.load(open(f"{CI}/guns/{f}_z.pkl", "rb")); m = Z["mesh"]; H = Z["height"]
    me = bpy.data.meshes.new("z"); me.from_pydata(m["p"].tolist(), [], m["tri"].tolist()); uv = me.uv_layers.new(); uv.data.foreach_set("uv", m["uv"][m["tri"].ravel()].ravel())
    for n in m["mats"]:
        mt = bpy.data.materials.new(n); mt.use_nodes = True; t = mt.node_tree.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(f"{CI}/tex/{n}.png"); mt.node_tree.nodes.active = t; me.materials.append(mt)
    me.polygons.foreach_set("material_index", m["mi"]); me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    me.normals_split_custom_set_from_vertices(m["n"].tolist())
    o = bpy.data.objects.new("z", me); sc.collection.objects.link(o)
    bpy.ops.mesh.primitive_plane_add(size=8, location=(0, 0, 0))
    sc.render.engine = "BLENDER_WORKBENCH"; s = sc.display.shading; s.color_type = "TEXTURE"; s.light = "STUDIO"; sc.render.resolution_x = 260; sc.render.resolution_y = 260
    sc.view_settings.exposure = 1.0
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.type = "ORTHO"; cam.data.ortho_scale = H * 1.35
    IR = np.array([np.linalg.inv(r) for r in Z["rest"]]); P = np.c_[m["p"], np.ones(len(m["p"]))]
    def show(B, tag):
        S = np.array(B) @ IR; q = np.einsum("vb,bij,vj->vi", m["w"], S, P)[:, :3]
        me.vertices.foreach_set("co", q.ravel()); me.update()
        for vn, dr in (("a", (.55, .85, .15)), ("s", (1, 0, .08))):
            dv = V(dr).normalized(); cam.location = V((0, 0, H * .52)) + dv * 8; cam.rotation_euler = (-dv).to_track_quat("-Z", "Y").to_euler()
            sc.render.filepath = f"{CI}/prev/y_{f}_{tag}_{vn}.png"; bpy.ops.render.render(write_still=True)
    show(Z["rest"], "0bind")
    for c, d in Z["clips"].items():
        n = len(d["bones"])
        for k in range(4): show(d["bones"][min(n - 1, round((k / 4 if "move" in d else k / 3) * (n - 1)))], f"{c}{k}")
