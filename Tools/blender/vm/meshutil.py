# Pure numpy mesh helpers (usable outside Blender).
import numpy as np


def sub(m, sel):
    """Only the triangles in sel."""
    t = m["tri"][sel]
    u, inv = np.unique(t, return_inverse=True)
    return dict(name=m.get("name", ""), p=m["p"][u], n=m["n"][u], uv=m["uv"][u], uv2=m["uv2"][u], tri=inv.reshape(-1, 3), mi=m["mi"][sel], mats=m["mats"])


def islands(m):
    """Loose parts: label per triangle, plus bounds per label (largest first)."""
    _, inv = np.unique(np.round(m["p"] * 2e4).astype(np.int64), axis=0, return_inverse=True)
    t = inv.ravel()[m["tri"]]
    lab = np.arange(t.max() + 1)
    while True:
        new = lab.copy(); lo = lab[t].min(1)
        for k in range(3):
            np.minimum.at(new, t[:, k], lo)
        new = new[new]
        if (new == lab).all():
            break
        lab = new
    tl = lab[t[:, 0]]
    ids, tl2, cnt = np.unique(tl, return_inverse=True, return_counts=True)
    tl2 = tl2.ravel()
    c = m["p"][m["tri"]]
    lo = np.full((len(ids), 3), 9.0); hi = -lo
    np.minimum.at(lo, tl2, c.min(1)); np.maximum.at(hi, tl2, c.max(1))
    return tl2, cnt, lo, hi
