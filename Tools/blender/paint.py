# Aronex AR - painted gun textures. Every gun gets its own theme (pattern, trim, glow), baked with Cycles into:
#   GunTex/<id>.png    RGB = painted colour, A = shading (contact shadows + worn edges, 0.5 = neutral; used under skins)
#   GunTex/<id>_m.png  R = metal, G = smoothness, B = glow
# The bake uses a second UV layer ("Atlas"); the first stays box-projected for the skins.

import bpy, os, math
import numpy as np

SIZE = 1024
SLOTS = ("Metal", "Polymer", "Accent", "Brass")


def S(c, c2=None, pat=None, scale=60.0, w=0.06, line=(0, 0, 0), glow=0.0, metal=0.0, smooth=0.5, edge=(0.6, 0.6, 0.62), edge_k=0.6):
    return dict(c=c, c2=c2 or c, pat=pat, scale=scale, w=w, line=line, glow=glow, metal=metal, smooth=smooth, edge=edge, edge_k=edge_k)


GOLD = (0.83, 0.53, 0.13)
THEMES = {
    # Viper: emerald snake scales, gold trim, venom-green glow
    "p9": dict(
        Metal=S((0.035, 0.05, 0.05), (0.06, 0.085, 0.08), "swirl", 34, 0.10, GOLD, 0, 0.85, 0.62, GOLD, 0.9),
        Polymer=S((0.02, 0.17, 0.08), (0.05, 0.33, 0.13), "scales", 165, 0.10, (0.004, 0.03, 0.015), 0, 0.15, 0.6, GOLD, 0.9),
        Accent=S((0.16, 0.42, 0.07), (0.30, 0.62, 0.10), "scales", 200, 0.09, (0.01, 0.05, 0.01), 0, 0.2, 0.65, GOLD, 0.9),
        Brass=S((0.25, 1.0, 0.25), None, None, glow=1.0)),
    # Vector: violet / white armour, cyan circuits
    "vx9": dict(
        Metal=S((0.07, 0.07, 0.11), (0.11, 0.10, 0.17), "circuit", 42, 0.05, (0.05, 0.9, 1.0), 1.0, 0.8, 0.65, (0.65, 0.68, 0.8), 0.8),
        Polymer=S((0.035, 0.03, 0.06), (0.07, 0.05, 0.12), "circuit", 60, 0.05, (0.9, 0.08, 0.7), 1.0, 0.1, 0.5, (0.35, 0.2, 0.6), 0.8),
        Accent=S((0.20, 0.07, 0.48), (0.30, 0.11, 0.62), "circuit", 30, 0.045, (0.05, 0.9, 1.0), 1.0, 0.45, 0.7, (0.85, 0.85, 0.95), 0.9),
        Brass=S(GOLD, metal=1.0, smooth=0.7)),
    # Ranger: burnt orange and charcoal, map contour lines, amber
    "ar7": dict(
        Metal=S((0.05, 0.05, 0.052), (0.085, 0.08, 0.075), "swirl", 30, 0.07, (0.65, 0.30, 0.10), 0, 0.85, 0.6, (0.75, 0.45, 0.2), 0.8),
        Polymer=S((0.03, 0.031, 0.034), (0.055, 0.053, 0.05), "contour", 16, 0.16, (0.45, 0.16, 0.03), 0, 0.05, 0.42, (0.6, 0.3, 0.1), 0.6),
        Accent=S((0.50, 0.15, 0.025), (0.72, 0.27, 0.05), "contour", 14, 0.16, (0.06, 0.025, 0.015), 0, 0.35, 0.62, (0.95, 0.75, 0.45), 0.9),
        Brass=S(GOLD, metal=1.0, smooth=0.7)),
    # Breaker: cracked volcanic rock with lava, brass hardware
    "b12": dict(
        Metal=S((0.055, 0.05, 0.05), (0.10, 0.085, 0.08), "swirl", 26, 0.08, GOLD, 0, 0.85, 0.55, GOLD, 0.8),
        Polymer=S((0.03, 0.026, 0.026), (0.075, 0.06, 0.055), "cracks", 30, 0.07, (1.0, 0.22, 0.02), 1.0, 0.0, 0.3, (0.35, 0.2, 0.14), 0.6),
        Accent=S((0.27, 0.035, 0.02), (0.42, 0.07, 0.03), "cracks", 24, 0.055, (1.0, 0.36, 0.04), 1.0, 0.4, 0.55, GOLD, 1.0),
        Brass=S(GOLD, metal=1.0, smooth=0.7)),
    # Longshot: deep navy and ice
    "ls": dict(
        Metal=S((0.10, 0.13, 0.18), (0.18, 0.23, 0.30), "swirl", 24, 0.07, (0.65, 0.85, 1.0), 0, 0.9, 0.7, (0.85, 0.92, 1.0), 0.9),
        Polymer=S((0.02, 0.035, 0.07), (0.035, 0.07, 0.13), "cracks", 40, 0.04, (0.35, 0.8, 1.0), 0.6, 0.1, 0.5, (0.5, 0.65, 0.8), 0.7),
        Accent=S((0.035, 0.13, 0.32), (0.45, 0.70, 0.88), "frost", 13, 0.05, (0.75, 0.95, 1.0), 0.7, 0.3, 0.68, (0.9, 0.96, 1.0), 0.9),
        Brass=S(GOLD, metal=1.0, smooth=0.7)),
}


class N:
    """Tiny node-graph helper: values in, sockets out."""

    def __init__(self, mat):
        self.t = mat.node_tree
        self.t.nodes.clear()

    def n(self, kind, **props):
        x = self.t.nodes.new(kind)
        for k, v in props.items():
            setattr(x, k, v)
        return x

    def put(self, sock, v):
        if isinstance(v, bpy.types.NodeSocket):
            self.t.links.new(v, sock)
        elif isinstance(v, tuple) and sock.type == "RGBA":
            sock.default_value = (*v, 1)
        else:
            sock.default_value = v

    def m(self, op, a, b=0.0, c=0.0, clamp=False):
        x = self.n("ShaderNodeMath", operation=op, use_clamp=clamp)
        self.put(x.inputs[0], a); self.put(x.inputs[1], b); self.put(x.inputs[2], c)
        return x.outputs[0]

    def step(self, v, lo, hi):
        """0 below lo, 1 above hi (or reversed when lo > hi)."""
        x = self.n("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        self.put(x.inputs[0], v)
        a, b, o0, o1 = (lo, hi, 0.0, 1.0) if lo < hi else (hi, lo, 1.0, 0.0)
        for i, q in enumerate((a, b, o0, o1)):
            x.inputs[i + 1].default_value = q
        return x.outputs[0]

    def mix(self, f, a, b):
        x = self.n("ShaderNodeMix", data_type="RGBA")
        self.put(x.inputs[0], f); self.put(x.inputs[6], a); self.put(x.inputs[7], b)
        return x.outputs[2]

    def noise(self, vec, scale, detail=3.0, dist=0.0):
        x = self.n("ShaderNodeTexNoise")
        self.put(x.inputs["Vector"], vec)
        x.inputs["Scale"].default_value = scale
        x.inputs["Detail"].default_value = detail
        x.inputs["Distortion"].default_value = dist
        return x

    def voronoi(self, vec, scale, feature, metric=None):
        x = self.n("ShaderNodeTexVoronoi", feature=feature)
        if metric:
            x.distance = metric
        self.put(x.inputs["Vector"], vec)
        x.inputs["Scale"].default_value = scale
        return x

    def warp(self, vec, scale, amount):
        no = self.noise(vec, scale)
        a = self.n("ShaderNodeVectorMath", operation="SUBTRACT")
        self.put(a.inputs[0], no.outputs["Color"]); a.inputs[1].default_value = (0.5, 0.5, 0.5)
        b = self.n("ShaderNodeVectorMath", operation="SCALE")
        self.put(b.inputs[0], a.outputs[0]); b.inputs["Scale"].default_value = amount
        c = self.n("ShaderNodeVectorMath", operation="ADD")
        self.put(c.inputs[0], vec); self.put(c.inputs[1], b.outputs[0])
        return c.outputs[0]


def graph(mat, s, seed):
    """Builds the paint; returns {pass: socket} for colour, metal/smooth/glow and shade."""
    g = N(mat)
    pos = g.n("ShaderNodeNewGeometry").outputs["Position"]
    mp = g.n("ShaderNodeMapping")
    g.put(mp.inputs["Vector"], pos)
    mp.inputs["Location"].default_value = (seed * 1.7, seed * 0.9, seed * 2.3)
    p = mp.outputs[0]

    # Line / cell masks of the pattern.
    line, cell = 0.0, g.step(g.noise(p, 28, 4).outputs[0], 0.35, 0.65)
    k, w = s["scale"], s["w"]
    if s["pat"] == "scales":
        st = g.n("ShaderNodeMapping"); g.put(st.inputs["Vector"], p); st.inputs["Scale"].default_value = (0.6, 0.72, 1.0)
        v = g.voronoi(st.outputs[0], k, "DISTANCE_TO_EDGE")
        v.inputs["Randomness"].default_value = 0.3                # reptile scales, not cobblestones
        line = g.step(v.outputs["Distance"], w, w * 0.35)
        cell = g.step(v.outputs["Distance"], 0.05, 0.42)          # each scale brightens to its middle
    elif s["pat"] == "circuit":
        # Traces: thin lines between blocky cells, only in some areas, with a few solder pads.
        v = g.voronoi(p, k, "F1", "CHEBYCHEV")
        v2 = g.voronoi(p, k, "F2", "CHEBYCHEV")
        d = g.m("SUBTRACT", v2.outputs["Distance"], v.outputs["Distance"])
        area = g.step(g.noise(p, 13, 1).outputs[0], 0.52, 0.56)
        line = g.m("MULTIPLY", g.step(d, w, w * 0.4), area)
        line = g.m("MAXIMUM", line, g.m("MULTIPLY", g.step(v.outputs["Distance"], 0.10, 0.07), area))
        sep = g.n("ShaderNodeSeparateColor"); g.put(sep.inputs[0], v.outputs["Color"])
        cell = g.m("MULTIPLY", g.step(sep.outputs[0], 0.5, 0.52), 0.8)
    elif s["pat"] == "contour":
        h = g.noise(p, k, 1.5, 0.4).outputs[0]
        f = g.m("ABSOLUTE", g.m("SUBTRACT", g.m("FRACT", g.m("MULTIPLY", h, 13.0)), 0.5))
        line = g.step(f, w * 0.65, w * 0.35)
        cell = g.step(h, 0.38, 0.62)
    elif s["pat"] == "cracks":
        v = g.voronoi(g.warp(p, k * 1.6, 0.55 / k), k, "DISTANCE_TO_EDGE")
        thin = g.m("MULTIPLY", g.step(g.noise(p, 16, 2).outputs[0], 0.38, 0.60), w * 1.6)
        line = g.step(g.m("DIVIDE", v.outputs["Distance"], g.m("ADD", thin, 0.004)), 1.0, 0.45)
    elif s["pat"] == "frost":
        v = g.voronoi(g.warp(p, k * 3, 0.5 / k), k * 2.6, "DISTANCE_TO_EDGE")
        area = g.step(g.noise(p, k, 5, 0.8).outputs[0], 0.47, 0.60)
        line = g.m("MULTIPLY", g.step(v.outputs["Distance"], w, w * 0.3), g.step(area, 0.15, 0.5))
        cell = area
    elif s["pat"] == "swirl":
        # Engraved scroll-work: bent bands, only in patches.
        h = g.noise(g.warp(p, k * 0.8, 0.9 / k), k, 0.0, 1.6).outputs[0]
        f = g.m("ABSOLUTE", g.m("SUBTRACT", g.m("FRACT", g.m("MULTIPLY", h, 7.0)), 0.5))
        line = g.m("MULTIPLY", g.step(f, w, w * 0.5), g.step(g.noise(p, 15, 1).outputs[0], 0.50, 0.56))

    # Wear and contact shadow.
    ao = g.n("ShaderNodeAmbientOcclusion", samples=16)
    ao.inputs["Distance"].default_value = 0.012
    occ = g.m("POWER", ao.outputs["AO"], 1.3)
    bev = g.n("ShaderNodeBevel", samples=8)
    bev.inputs["Radius"].default_value = 0.0013
    geo = g.n("ShaderNodeNewGeometry")
    dot = g.n("ShaderNodeVectorMath", operation="DOT_PRODUCT")
    g.put(dot.inputs[0], bev.outputs[0]); g.put(dot.inputs[1], geo.outputs["True Normal"])
    edge = g.step(dot.outputs["Value"], 0.997, 0.94)
    worn = g.m("MULTIPLY", edge, g.step(g.noise(p, 90, 4).outputs[0], 0.30, 0.55))
    trim = g.m("MULTIPLY", worn, s["edge_k"])
    scratch = g.n("ShaderNodeMapping"); g.put(scratch.inputs["Vector"], p); scratch.inputs["Scale"].default_value = (1, 0.06, 1)
    scr = g.m("MULTIPLY", g.step(g.noise(scratch.outputs[0], 420, 2).outputs[0], 0.69, 0.75), 0.35)

    # Cavity line next to the engraving gives it depth.
    col = g.mix(cell, s["c"], s["c2"])
    col = g.mix(g.m("MULTIPLY", g.noise(p, 9, 5).outputs[0], 0.35), col, tuple(x * 0.45 for x in s["c"]))
    if s["pat"]:
        col = g.mix(line, col, s["line"])
    col = g.mix(scr, col, s["edge"])
    col = g.mix(trim, col, s["edge"])
    glow = g.m("MULTIPLY", line, s["glow"]) if s["pat"] else s["glow"]
    occ_c = g.m("MAXIMUM", g.m("MULTIPLY_ADD", occ, 0.85, 0.15), glow)
    mul = g.n("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
    mul.inputs[0].default_value = 1.0
    g.put(mul.inputs[6], col)
    cc = g.n("ShaderNodeCombineColor")
    for i in range(3):
        g.put(cc.inputs[i], occ_c)
    g.put(mul.inputs[7], cc.outputs[0])

    metal = g.m("MAXIMUM", s["metal"], g.m("MULTIPLY", trim, 0.9), clamp=True)
    rough = g.m("MULTIPLY", g.noise(p, 40, 4).outputs[0], 0.28)
    smooth = g.m("ADD", g.m("SUBTRACT", s["smooth"], g.m("SUBTRACT", rough, 0.14)), g.m("MULTIPLY", trim, 0.15), clamp=True)
    mge = g.n("ShaderNodeCombineColor")
    g.put(mge.inputs[0], metal); g.put(mge.inputs[1], smooth); g.put(mge.inputs[2], glow)
    shade = g.m("ADD", g.m("MULTIPLY", occ_c, 0.5), g.m("MULTIPLY", trim, 0.4), clamp=True)
    shc = g.n("ShaderNodeCombineColor")
    for i in range(3):
        g.put(shc.inputs[i], shade)
    em = g.n("ShaderNodeEmission")
    out = g.n("ShaderNodeOutputMaterial")
    g.t.links.new(em.outputs[0], out.inputs[0])
    return g, em, dict(col=mul.outputs[2], mge=mge.outputs[0], shade=shc.outputs[0])


def paint(gid, root, M, out_dir):
    theme = THEMES.get(gid)
    if theme is None:
        return False
    sc = bpy.context.scene
    obs = []
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    hand_names = ("HandL", "HandR")
    for o in root.children_recursive:
        if o.type != "MESH" or not o.data.materials or o.data.materials[0].name not in SLOTS:
            continue
        q, skip = o, False
        while q is not None:
            skip |= q.name in hand_names
            q = q.parent
        if not skip:
            obs.append(o)
    meshes = [(o, bpy.data.meshes.new_from_object(o.evaluated_get(dg))) for o in obs]
    for o, me in meshes:
        o.modifiers.clear()
        o.data = me
        me.uv_layers[0].name = "Box"
        me.uv_layers.new(name="Atlas")
        me.uv_layers.active = me.uv_layers["Atlas"]

    bpy.ops.object.select_all(action="DESELECT")
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0, correct_aspect=True)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin=0.003)
    bpy.ops.object.mode_set(mode="OBJECT")

    engine = sc.render.engine
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 24
    sc.cycles.use_denoising = False
    sc.render.bake.margin = 6
    sc.view_settings.view_transform = "Standard"
    graphs = {}
    for i, slot in enumerate(SLOTS):
        graphs[slot] = graph(M[slot], theme[slot], i + 1)
    res = {}
    for ps in ("col", "mge", "shade"):
        img = bpy.data.images.new(gid + "_" + ps, SIZE, SIZE, alpha=False, float_buffer=True)
        img.colorspace_settings.name = "Non-Color"
        for slot, (g, em, socks) in graphs.items():
            g.t.links.new(socks[ps], em.inputs[0])
            t = g.n("ShaderNodeTexImage", image=img)
            g.t.nodes.active = t
        bpy.ops.object.bake(type="EMIT", use_clear=(ps is None), margin=6)
        a = np.empty(SIZE * SIZE * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        res[ps] = a.reshape(SIZE, SIZE, 4)
    sc.render.engine = engine

    def save(name, rgba, srgb):
        rgba = np.clip(rgba, 0, 1)
        if srgb:
            c = rgba[..., :3]
            rgba[..., :3] = np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.maximum(c, 1e-6), 1 / 2.4) - 0.055)
        im = bpy.data.images.new(name, SIZE, SIZE, alpha=True)
        im.colorspace_settings.name = "Non-Color"
        im.alpha_mode = "CHANNEL_PACKED"
        im.pixels.foreach_set(rgba.astype(np.float32).ravel())
        im.filepath_raw = os.path.join(out_dir, name + ".png")
        im.file_format = "PNG"
        im.save()
        return im

    os.makedirs(out_dir, exist_ok=True)
    col = res["col"].copy(); col[..., 3] = res["shade"][..., 0]
    mge = res["mge"].copy(); mge[..., 3] = 1
    im = save(gid, col, True)
    save(gid + "_m", mge, False)

    # Plain materials again for export, with the painting as the preview texture.
    for slot in SLOTS:
        g = N(M[slot])
        b = g.n("ShaderNodeBsdfPrincipled"); o = g.n("ShaderNodeOutputMaterial")
        g.t.links.new(b.outputs[0], o.inputs[0])
    prev = im.copy(); prev.colorspace_settings.name = "sRGB"
    for o in obs:
        o.data.uv_layers.active = o.data.uv_layers["Box"]
        o.data.uv_layers["Box"].active_render = True
    return obs, prev


def preview_mode(obs, img, M):
    for slot in SLOTS:
        t = M[slot].node_tree.nodes.new("ShaderNodeTexImage")
        t.image = img
        M[slot].node_tree.nodes.active = t
    for o in obs:
        o.data.uv_layers.active = o.data.uv_layers["Atlas"]
        o.data.uv_layers["Atlas"].active_render = True
    bpy.context.scene.display.shading.color_type = "TEXTURE"
