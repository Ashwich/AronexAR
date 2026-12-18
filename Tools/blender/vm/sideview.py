# Debug: side view (y forward, z up) of a gun part, with chosen islands in red.  python sideview.py gid part "expr"
import sys, numpy as np
from PIL import Image, ImageDraw
from gunspec import parts
from meshutil import islands

g, part, expr = sys.argv[1], sys.argv[2], sys.argv[3]
P, _ = parts(g)
m = P[part]
lab, cnt, lo, hi = islands(m)
sel = np.array([bool(eval(expr, dict(lo=lo[i], hi=hi[i], n=cnt[i], np=np))) for i in range(len(cnt))])
p = m["p"]; t = p[m["tri"]]
y0, y1, z0, z1 = p[:, 1].min(), p[:, 1].max(), p[:, 2].min(), p[:, 2].max()
S = 1600 / (y1 - y0); W, H = 1600, int((z1 - z0) * S) + 20
for view, (a, b) in (("side", (1, 2)), ("top", (1, 0))):
    lo_b = p[:, b].min(); hb = int((p[:, b].max() - lo_b) * S) + 20
    im = Image.new("RGB", (W + 20, hb), (240, 240, 240)); d = ImageDraw.Draw(im)
    order = np.argsort(t[:, :, 0].mean(1) if view == "side" else t[:, :, 2].mean(1))
    for k in order:
        q = [((v[a] - y0) * S + 10, hb - 10 - (v[b] - lo_b) * S) for v in t[k]]
        d.polygon(q, fill=(220, 40, 40) if sel[lab[k]] else (90, 90, 100))
    for yy in np.arange(np.ceil(y0 * 20) / 20, y1, 0.05):
        x = (yy - y0) * S + 10; d.line((x, 0, x, 8), fill=(0, 0, 200)); d.text((x + 2, 0), f"{yy:.2f}", fill=(0, 0, 200))
    for zz in np.arange(np.ceil(lo_b * 50) / 50, p[:, b].max(), 0.02):
        yv = hb - 10 - (zz - lo_b) * S; d.line((0, yv, 8, yv), fill=(0, 0, 200)); d.text((10, yv - 6), f"{zz:.2f}", fill=(0, 0, 200))
    im.save(f"E:/AronexAR-ci/sv_{g}_{part}_{view}.png")
print("islands selected", sel.sum(), "tris", sel[lab].sum())
