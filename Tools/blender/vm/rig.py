# Arm rig maths shared by all guns: poses, retargeting, IK, finger contact.
# A hand pose = wrist matrix in gun space + finger rotations relative to their parent bone.
import numpy as np

R_, L_ = "R", "L"


def unit(v):
    return v / max(1e-9, np.linalg.norm(v))


def rot_between(a, b):
    """Smallest rotation turning a onto b."""
    a, b = unit(a), unit(b)
    c = float(a @ b)
    if c < -0.99999:
        x = unit(np.cross(a, [1, 0, 0] if abs(a[0]) < 0.9 else [0, 1, 0]))
        return 2 * np.outer(x, x) - np.eye(3)
    v = np.cross(a, b)
    K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + K + K @ K / (1 + c)


def axis_rot(ax, deg):
    ax = unit(np.asarray(ax, float)); t = np.radians(deg)
    K = np.array([[0, -ax[2], ax[1]], [ax[2], 0, -ax[0]], [-ax[1], ax[0], 0]])
    return np.eye(3) + np.sin(t) * K + (1 - np.cos(t)) * K @ K


def euler(x=0, y=0, z=0):
    return axis_rot([0, 0, 1], z) @ axis_rot([0, 1, 0], y) @ axis_rot([1, 0, 0], x)


def mat(R=None, t=(0, 0, 0)):
    M = np.eye(4)
    if R is not None:
        M[:3, :3] = R
    M[:3, 3] = t
    return M


def inv(M):
    R = M[:3, :3].T
    return mat(R, -R @ M[:3, 3])


def q_of(R):
    """Matrix -> quaternion xyzw."""
    t = np.trace(R)
    if t > 0:
        s = np.sqrt(t + 1) * 2
        q = [(R[2, 1] - R[1, 2]) / s, (R[0, 2] - R[2, 0]) / s, (R[1, 0] - R[0, 1]) / s, s / 4]
    else:
        i = int(np.argmax(np.diag(R))); j, k = (i + 1) % 3, (i + 2) % 3
        s = np.sqrt(max(1e-12, 1 + R[i, i] - R[j, j] - R[k, k])) * 2
        q = [0, 0, 0, (R[k, j] - R[j, k]) / s]
        q[i] = s / 4; q[j] = (R[j, i] + R[i, j]) / s; q[k] = (R[k, i] + R[i, k]) / s
    q = np.array(q)
    return q / np.linalg.norm(q)


def r_of(q):
    x, y, z, w = q / np.linalg.norm(q)
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def slerp_r(A, B, t):
    a, b = q_of(A), q_of(B)
    d = a @ b
    if d < 0:
        b, d = -b, -d
    if d > 0.9995:
        return r_of(a + (b - a) * t)
    th = np.arccos(min(1, d))
    return r_of((np.sin((1 - t) * th) * a + np.sin(t * th) * b) / np.sin(th))


def lerp_m(A, B, t):
    return mat(slerp_r(A[:3, :3], B[:3, :3], t), A[:3, 3] * (1 - t) + B[:3, 3] * t)


class Arms:
    def __init__(self, cap):
        self.names, self.par, self.rest = cap["names"], cap["parents"], cap["rest"].copy()
        self.mesh, self.frames = cap["mesh"], cap["frames"]
        n = self.names.index
        self.side = {}
        for s, i in (("L", 2), ("R", 25)):
            pre = s + "_"
            find = lambda k: next(j for j, x in enumerate(self.names) if x.startswith(pre + k))
            arm, elbow, wrist = find("arm"), find("elbow"), find("wrist")
            palm = next(j for j, x in enumerate(self.names) if x.startswith("palm") and self.par[j] == wrist)
            F = {}
            for k in ("thumb", "point", "middle", "ring", "pink"):
                F[k] = [find(k + "1"), find(k + "2"), find(k + "3"), next(j for j, x in enumerate(self.names) if x.startswith(pre + k + "_0"))]
            self.side[s] = dict(arm=arm, elbow=elbow, wrist=wrist, palm=palm, F=F)
        # The finger-tip bones have no valid rest position in the file; take them from an animated frame.
        B = self.frames[0]["bones"]
        for s in "LR":
            for k, (a, b, c, t) in self.side[s]["F"].items():
                self.rest[t] = self.rest[c] @ inv(B[c]) @ B[t]
        self.under = {s: [j for j in range(len(self.names)) if self._under(j, self.side[s]["wrist"])] for s in "LR"}
        self.len = {s: (np.linalg.norm(self.rest[d["elbow"]][:3, 3] - self.rest[d["arm"]][:3, 3]),
                        np.linalg.norm(self.rest[d["wrist"]][:3, 3] - self.rest[d["elbow"]][:3, 3])) for s, d in self.side.items()}

    def _under(self, j, w):
        while j >= 0:
            if j == w:
                return True
            j = self.par[j]
        return False

    # ---- poses
    def pose_from(self, bones, s):
        """Hand pose out of full bone matrices."""
        d = self.side[s]
        return dict(W=bones[d["wrist"]].copy(), E=bones[d["elbow"]][:3, 3] - bones[d["wrist"]][:3, 3],
                    F={j: inv(bones[self.par[j]]) @ bones[j] for j in self.under[s] if j != d["wrist"]})

    def retarget(self, src, s, side_names, knuckle_fit=1.0):
        """Pose of this rig whose segments point the same way as another rig's (src: name -> matrix)."""
        d, rest = self.side[s], self.rest
        g = lambda n: src[n][:3, 3]
        wr, elb, fing = side_names
        rp = lambda j: rest[j][:3, 3]
        F = d["F"]

        def frame(w, idx, mid, pin):
            y = unit(mid - w)
            x = idx - pin
            x = unit(x - y * (x @ y))
            return np.stack([x, y, np.cross(x, y)], 1)
        D = frame(g(wr), g(fing["point"][0]), g(fing["middle"][0]), g(fing["pink"][0])) @ \
            frame(rp(d["wrist"]), rp(F["point"][0]), rp(F["middle"][0]), rp(F["pink"][0])).T
        new = {}
        Wr = D @ rest[d["wrist"]][:3, :3]
        # Put the knuckles where the other hand's knuckles are (contact matters more than the wrist).
        ks = [F[k][0] for k in ("point", "middle", "ring", "pink")]
        kn = np.mean([rp(j) for j in ks], 0)
        tk = np.mean([g(fing[k][0]) for k in ("point", "middle", "ring", "pink")], 0)
        wpos = tk - D @ (kn - rp(d["wrist"])) * 1.0
        wpos = wpos * knuckle_fit + g(wr) * (1 - knuckle_fit)
        new[d["wrist"]] = mat(Wr, wpos)
        for j in self.under[s]:
            if j == d["wrist"]:
                continue
            new[j] = new[self.par[j]] @ inv(rest[self.par[j]]) @ rest[j]
        for k, chain in F.items():
            for i in range(3):
                b, c = chain[i], chain[i + 1]
                p = self.par[b]
                cur = new[p] @ inv(rest[p]) @ rest[b]
                d0 = cur[:3, :3] @ rest[b][:3, :3].T @ (rp(c) - rp(b))
                d1 = g(fing[k][i + 1]) - g(fing[k][i])
                new[b] = mat(rot_between(d0, d1) @ cur[:3, :3], cur[:3, 3])
            t = chain[3]
            new[t] = new[self.par[t]] @ inv(rest[self.par[t]]) @ rest[t]
        return dict(W=new[d["wrist"]], E=g(elb) - g(wr), F={j: inv(new[self.par[j]]) @ new[j] for j in self.under[s] if j != d["wrist"]})

    @staticmethod
    def moved(pose, M):
        return dict(W=M @ pose["W"], E=M[:3, :3] @ pose["E"], F=pose["F"])

    @staticmethod
    def blend(a, b, t):
        if t <= 0: return a
        if t >= 1: return b
        return dict(W=lerp_m(a["W"], b["W"], t), E=a["E"] * (1 - t) + b["E"] * t, F={j: lerp_m(a["F"][j], b["F"][j], t) for j in a["F"]})

    def solve(self, bones, s, pose, shoulder=None):
        """Writes one arm into `bones` (n x 4 x 4). Elbow direction comes from the pose."""
        d, rest = self.side[s], self.rest
        up, fore = self.len[s]
        W = pose["W"]
        bones[d["wrist"]] = W
        for j in self.under[s]:
            if j != d["wrist"]:
                bones[j] = bones[self.par[j]] @ pose["F"][j]
        w = W[:3, 3]
        D = W[:3, :3] @ rest[d["wrist"]][:3, :3].T
        e = w + unit(pose["E"]) * fore
        fr = D @ rest[d["elbow"]][:3, :3]
        d0 = D @ (rest[d["wrist"]][:3, 3] - rest[d["elbow"]][:3, 3])
        bones[d["elbow"]] = mat(rot_between(d0, w - e) @ fr, e)
        sh = np.array([0.20 if s == "R" else -0.22, -0.62, -0.22]) if shoulder is None else shoulder
        Du = bones[d["elbow"]][:3, :3] @ rest[d["elbow"]][:3, :3].T
        u0 = rest[d["elbow"]][:3, 3] - rest[d["arm"]][:3, 3]
        # Sleeve: bend at the elbow at most ~75 degrees so the cloth never folds through itself.
        ud = unit(e - sh); fd = unit(w - e)
        c = ud @ fd
        if c < 0.25:
            ax = unit(ud - fd * c)
            ud = unit(fd * 0.25 + ax * np.sqrt(1 - 0.25 ** 2))
        a = e - ud * up
        bones[d["arm"]] = mat(rot_between(Du @ u0, ud) @ Du @ rest[d["arm"]][:3, :3], a)

    def blank(self):
        b = np.repeat(np.eye(4)[None], len(self.names), 0)
        b[:2] = self.rest[:2]
        return b

    def skin(self, bones):
        M = np.einsum("nij,njk->nik", bones, np.array([np.linalg.inv(m) for m in self.rest]))
        p = np.concatenate([self.mesh["p"], np.ones((len(self.mesh["p"]), 1))], 1)
        w = self.mesh["w"] / np.maximum(1e-9, self.mesh["w"].sum(1, keepdims=True))
        return np.einsum("vn,nij,vj->vi", w, M, p, optimize=True)[:, :3]

    # ---- fingers against the gun
    def fit_fingers(self, pose, s, dist, keys=("middle", "ring", "pink", "thumb"), r=0.0075, rng=(-45, 40)):
        """Opens / closes each finger until it just touches. dist(p) = signed distance to the gun."""
        d = self.side[s]
        F = dict(pose["F"])
        out = dict(W=pose["W"], E=pose["E"], F=F)

        def chain_mats(ch, ang):
            M = {d["wrist"]: pose["W"]}
            if self.par[ch[0]] != d["wrist"]:
                M[d["palm"]] = pose["W"] @ F[d["palm"]]
            ax = None
            for i, j in enumerate(ch):
                m = M[self.par[j]] @ pose["F"][j]
                if i < 3:
                    if ax is None:
                        base = M[self.par[j]]
                        ps = [base[:3, 3] * 0 + m[:3, 3]]
                        mm = m
                        for k in ch[1:]:
                            mm = mm @ pose["F"][k]; ps.append(mm[:3, 3])
                        ax = np.cross(ps[1] - ps[0], ps[3] - ps[1])
                        if np.linalg.norm(ax) < 1e-6:
                            ax = np.cross(ps[1] - ps[0], pose["W"][:3, 2])
                        ax = unit(ax)
                    k = (0.6, 1.0, 0.7)[i] * ang
                    m = mat(axis_rot(ax, k) @ m[:3, :3], m[:3, 3])
                M[j] = m
            return M

        def gap(ch, M):
            best = 9.0
            P = [M[j][:3, 3] for j in ch]
            for i in (1, 2):
                for t in (0.15, 0.5, 0.85, 1.0):
                    best = min(best, dist(P[i] * (1 - t) + P[i + 1] * t))
            return best - r
        info = {}
        for k in keys:
            ch = d["F"][k]
            a = 0.0
            g = gap(ch, chain_mats(ch, 0))
            if g < 0:
                while g < 0 and a > (rng[0] if k != "thumb" else -18):
                    a -= 3; g = gap(ch, chain_mats(ch, a))
            else:
                while a < rng[1]:
                    if gap(ch, chain_mats(ch, a + 3)) < 0: break
                    a += 3
                else:
                    a = 0.0      # nothing to touch: leave the finger as it was
            M = chain_mats(ch, a)
            for j in ch:
                F[j] = inv(M[self.par[j]]) @ M[j]
            info[k] = a
        return out, info


M4_HAND = {s: (f"{w}Hand_{a}", f"{w}ForeArm_{b}", {k: [f"{w}Hand{n}{i + 1}_{str(st + i).zfill(3)}" for i in range(4)] for k, n, st in fl})
           for s, w, a, b, fl in (
    ("R", "Right", "05", "04", (("thumb", "Thumb", 6), ("point", "Index", 10), ("middle", "Middle", 14), ("ring", "Ring", 18), ("pink", "Pinky", 22))),
    ("L", "Left", "028", "027", (("thumb", "Thumb", 29), ("point", "Index", 33), ("middle", "Middle", 37), ("ring", "Ring", 41), ("pink", "Pinky", 45))))}


def m4_names(some):
    """The file numbers bones 06..09 with two digits and the rest with three; match by prefix."""
    out = {}
    for s, (w, e, f) in M4_HAND.items():
        fix = lambda n: next(x for x in some if x.rsplit("_", 1)[0] == n.rsplit("_", 1)[0])
        out[s] = (fix(w), fix(e), {k: [fix(n) for n in v] for k, v in f.items()})
    return out
