# Step 2: textures straight out of the GLB files -> colour, normal and mask (R metal, G smoothness, B contact shadow).
import sys, json, struct, io, os
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
SRC, OUT = sys.argv[1:3]
only = sys.argv[3:]


def glb(p):
    b = open(p, "rb").read()
    n = struct.unpack("<I", b[12:16])[0]
    j = json.loads(b[20:20 + n]); bin_ = b[20 + n + 8:]

    def img(ti):
        im = j["images"][j["textures"][ti]["source"]]; bv = j["bufferViews"][im["bufferView"]]
        o = bv.get("byteOffset", 0)
        return Image.open(io.BytesIO(bin_[o:o + bv["byteLength"]]))
    return j, img


# file, material name, output name, colour size, normal/mask size
JOBS = [
    ("arms", "arms", "arms", 2048, 1024),
    ("m4", "M4_D", "m4_0", 2048, 1024), ("m4", "Bullet5_56x45mm_D", "m4_1", 256, 128),
    ("scar", "Material__183", "scar_0", 2048, 1024), ("scar", "Material__180", "scar_1", 1024, 512), ("scar", "Material__184", "scar_2", 512, 512),
    ("m248", "m2049gun", "m248_0", 2048, 1024),
    ("n9", "GunGs", "n9_0", 2048, 1024),
    ("z1", "deadman", "z1", 1024, 1024),
    ("gore", "BakedMaterial", "gore", 2048, 1024),
    ("z2", "tors", "z2_tors", 1024, 1024), ("z2", "head", "z2_head", 512, 512), ("z2", "hands", "z2_hands", 512, 512),
    ("z2", "pants", "z2_pants", 512, 512), ("z2", "boots", "z2_boots", 512, 512),
]


def rgb(im, s, f=(1, 1, 1)):
    a = np.asarray(im.convert("RGB").resize((s, s), Image.LANCZOS), np.float32) / 255
    f = np.asarray(f[:3], np.float32)
    if not np.allclose(f, 1):
        a = np.clip(a ** 2.2 * f, 0, 1) ** (1 / 2.2)
    return a


def gray(v, s):
    return np.full((s, s), v, np.float32)


os.makedirs(OUT, exist_ok=True)
for f, mn, out, cs, ms in JOBS:
    if only and f not in only:
        continue
    j, img = glb(f"{SRC}/{f}.glb")
    m = next(x for x in j["materials"] if x["name"] == mn)
    p = m.get("pbrMetallicRoughness", {}); sg = m.get("extensions", {}).get("KHR_materials_pbrSpecularGlossiness")
    if sg:
        col = rgb(img(sg["diffuseTexture"]["index"]), cs, sg.get("diffuseFactor", (1, 1, 1))) if "diffuseTexture" in sg else np.ones((cs, cs, 3), np.float32) * np.array(sg.get("diffuseFactor", (1, 1, 1, 1))[:3], np.float32)
        metal, smooth = gray(0, ms), gray(sg.get("glossinessFactor", 0.5), ms)
        if "specularGlossinessTexture" in sg:
            t = img(sg["specularGlossinessTexture"]["index"]).convert("RGBA")
            s4 = np.asarray(t.resize((ms, ms), Image.LANCZOS), np.float32) / 255
            lin = (s4[..., :3] ** 2.2).max(-1)
            metal = np.clip((lin - 0.05) / 0.35, 0, 1); smooth = s4[..., 3] * sg.get("glossinessFactor", 1)
            sc = rgb(t, cs); k = np.clip(((sc ** 2.2).max(-1) - 0.05) / 0.35, 0, 1)[..., None]
            col = np.maximum(col, sc * k)
    else:
        col = rgb(img(p["baseColorTexture"]["index"]), cs, p.get("baseColorFactor", (1, 1, 1))) if "baseColorTexture" in p else np.ones((cs, cs, 3), np.float32) * (np.array(p.get("baseColorFactor", (1, 1, 1, 1))[:3], np.float32) ** (1 / 2.2))
        if "metallicRoughnessTexture" in p:
            a = rgb(img(p["metallicRoughnessTexture"]["index"]), ms)
            metal = a[..., 2] * p.get("metallicFactor", 1); smooth = 1 - a[..., 1] * p.get("roughnessFactor", 1)
        else:
            metal, smooth = gray(p.get("metallicFactor", 1), ms), gray(1 - p.get("roughnessFactor", 1), ms)
    if f == "m4":      # this file lost its shine values in conversion: blued steel / brass
        l = rgb(Image.fromarray((col * 255).astype(np.uint8)), ms).mean(-1)
        metal, smooth = (gray(0.95, ms), gray(0.7, ms)) if "Bullet" in mn else (np.clip(0.25 + l, 0, 0.6), np.clip(0.36 + l * 0.9, 0, 0.62))
    ao = rgb(img(m["occlusionTexture"]["index"]), ms)[..., 0] if "occlusionTexture" in m else gray(1, ms)
    Image.fromarray((col * 255).astype(np.uint8)).save(f"{OUT}/{out}.png", optimize=True)
    Image.fromarray((np.clip(np.stack([metal, smooth, ao], -1), 0, 1) * 255).astype(np.uint8)).save(f"{OUT}/{out}_m.png", optimize=True)
    if "normalTexture" in m:
        n = rgb(img(m["normalTexture"]["index"]), ms) * 2 - 1
        n /= np.maximum(1e-6, np.linalg.norm(n, axis=-1, keepdims=True))
        Image.fromarray(((n * .5 + .5) * 255).round().astype(np.uint8)).save(f"{OUT}/{out}_n.png", optimize=True)
    print(out, {k: (v if not isinstance(v, dict) else "tex") for k, v in {**p, **(sg or {})}.items()}, "normal" in str(m.keys()), "metal %.2f smooth %.2f col %s" % (metal.mean(), smooth.mean(), col.mean((0, 1)).round(2)), "emissive" if "emissiveTexture" in m else "", "kb", os.path.getsize(f"{OUT}/{out}.png") // 1024)
