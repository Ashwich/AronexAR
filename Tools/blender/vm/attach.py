# Builds the attachments (Resources/Rigs/att_<id>.bytes): optics, grips, suppressor, laser.
#   python -X utf8 attach.py
# Each one is moved so its origin is where it meets the gun:
#   optics: centre of the mount's foot on the rail      markers: axis (centre of the sight picture), back (rear end, on the axis)
#   grips:  top of the clamp (vertical: its centre; angled: its rear end)
#   suppressor: rear end on the bore axis               marker: len (its length along +y)
#   laser: centre of its mount face; it hangs down (-z) and points along +y
import numpy as np, sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gunspec, prims
from export import write, boxuv


def rename(mats, src):
    """Gun material names -> attachment names: textured slots get no gun skin (Q:), painted slots plain finishes (A...)."""
    out = []
    for x in mats:
        if x[0] == "T" and x[1:].isdigit(): out.append(f"Q:{src}_{x[1:]}")
        elif x in ("Metal", "Polymer", "Accent", "Brass"): out.append("A" + x)
        else: out.append(x)
    return out


def centre_of(m, mat):
    if mat not in m["mats"]: return None
    k = m["mats"].index(mat); sel = m["mi"] == k
    return m["p"][m["tri"][sel]].reshape(-1, 3).mean(0) if sel.any() else None


def save(name, m, origin, markers, src=None, procedural=False):
    m = dict(m); origin = np.asarray(origin, float)
    m["p"] = m["p"] - origin
    if procedural: m["uv"] = boxuv(m["p"], m["n"], 8.0)
    if any(x[0] == "T" and x[1:].isdigit() for x in m["mats"]): m["uv2"] = boxuv(m["p"], m["n"], 8.0)
    mk = {k: (np.asarray(v, float) - (0 if k == "len" else origin)) for k, v in markers.items()}
    n = write("att_" + name, mk, [(name, m, np.zeros(3), rename(m["mats"], src), None)], ([], []), {})
    lo, hi = m["p"].min(0), m["p"].max(0)
    print("ATT", name, "tris", len(m["tri"]), f"{n / 1e3:.0f} KB", "size", (hi - lo).round(3), {k: np.round(v, 4).tolist() for k, v in mk.items()})


def two_sided(m):
    """Some optics cut from the gun models have faces that only show from one side (thin shells, flipped
    normals): in the game you saw through parts of the tube. Add a back face for every face."""
    n = len(m["p"]); out = dict(m)
    for k, v in m.items():
        if isinstance(v, np.ndarray) and len(v) == n and k != "tri":
            out[k] = np.concatenate([v, -v if k == "n" else v])
    out["tri"] = np.concatenate([m["tri"], m["tri"][:, ::-1] + n])
    if "mi" in m: out["mi"] = np.concatenate([m["mi"], m["mi"]])
    return out


def optic(name, m, src, eye_mat):
    m = two_sided(m)
    p = m["p"]; z0 = p[:, 2].min(); foot = p[p[:, 2] < z0 + 0.004]
    origin = np.array([(foot[:, 0].min() + foot[:, 0].max()) / 2, (p[:, 1].min() + p[:, 1].max()) / 2, z0])
    c = centre_of(m, eye_mat)
    axis = np.array([c[0], origin[1], c[2]])
    back = np.array([c[0], p[:, 1].min(), c[2]])
    save(name, m, origin, dict(axis=axis, back=back), src)


def main():
    R = {}
    for g in ("scar", "m248", "ls", "ar7", "vx9"):
        gunspec.parts(g); R[g] = gunspec.REMOVED[g]
    # optics
    optic("rd", R["ar7"]["dot"], "ar7", "Emit")
    optic("holo", R["vx9"]["holo"], "vx9", "Emit")
    m, ax = prims.minidot()   # pistols and revolvers
    save("rdp", m, (0, 0, 0), dict(axis=(0, 0, ax), back=(0, m["p"][:, 1].min(), ax)), procedural=True)
    m, ax = prims.scope2x()
    save("sc2", m, (0, 0, 0), dict(axis=(0, 0, ax), back=(0, m["p"][:, 1].min(), ax)), procedural=True)
    optic("sc4", R["scar"]["scope"], "scar", "Glass")
    optic("sc6", R["m248"]["scope"], "m248", "Glass")
    optic("sc8", R["ls"]["scope"], "ls", "Glass")
    # grips
    g = R["vx9"]["vgrip"]; p = g["p"]
    save("vg", g, ((p[:, 0].min() + p[:, 0].max()) / 2, (p[:, 1].min() + p[:, 1].max()) / 2, p[:, 2].max()), {}, "vx9")
    g = R["scar"]["grip"]; p = g["p"]
    save("ag", g, ((p[:, 0].min() + p[:, 0].max()) / 2, p[:, 1].min(), p[:, 2].max()), {}, "scar")
    # suppressor
    s = R["vx9"]["sup"]; p = s["p"]; lo, hi = p.min(0), p.max(0)
    save("sup", s, ((lo[0] + hi[0]) / 2, lo[1], (lo[2] + hi[2]) / 2), dict(len=(0, hi[1] - lo[1], 0)), "vx9")
    # laser
    save("las", prims.laser(), (0, 0, 0), dict(beam=(-0.006, 0.03, -0.019)), procedural=True)


if __name__ == "__main__":
    main()
