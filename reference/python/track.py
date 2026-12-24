"""Step 2: estimate each frame's camera rotation and focal scale from a static region at the top of the frame."""
import argparse
from pathlib import Path

import cv2
import numpy as np
from scipy.optimize import least_squares
from scipy.sparse import lil_matrix
from scipy.spatial.transform import Rotation

from common import read_json


def fit_rotation(a, b):
    """Rotation R that best maps unit rays a to b (Kabsch)."""
    u, _, vt = np.linalg.svd(b.T @ a)
    return u @ np.diag([1, 1, np.linalg.det(u @ vt)]) @ vt


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("job")
    ap.add_argument("--static-top", type=float, required=True,
                    help="fraction of the image height, from the top, that shows only static background")
    ap.add_argument("--focal-mm", type=float, help="overrides the focal length from EXIF")
    ap.add_argument("--sensor-long-mm", type=float, default=36.0, help="sensor long side; 36 = full frame")
    ap.add_argument("--ransac-px", type=float, default=5.0)
    o = ap.parse_args()
    if not 0 < o.static_top <= 1:
        ap.error("--static-top must be above 0 and at most 1")
    job = Path(o.job)
    focal_mm = o.focal_mm or read_json(job / "meta.json")["focal_mm"]
    if not focal_mm:
        ap.error("no focal length in EXIF; pass --focal-mm")

    images = [cv2.imread(str(p)) for p in sorted((job / "small").glob("*.png"))]
    n = len(images)
    if n < 2:
        ap.error("need at least two frames")
    h, w = images[0].shape[:2]
    f = focal_mm / o.sensor_long_mm * max(w, h)

    sift = cv2.SIFT_create(4000, contrastThreshold=0.01)
    clahe = cv2.createCLAHE(3, (8, 8))
    mask = np.zeros((h, w), "u1")
    mask[:int(h * o.static_top)] = 255
    features = [sift.detectAndCompute(clahe.apply(cv2.cvtColor(x, cv2.COLOR_BGR2GRAY)), mask) for x in images]

    centre, matcher, rng = np.array([w / 2, h / 2]), cv2.BFMatcher(), np.random.default_rng(0)

    def rays(p):
        r = np.c_[p / f, np.ones(len(p))]
        return r / np.linalg.norm(r, axis=1, keepdims=True)

    ref = n // 2
    pairs = {(i, i + k) for k in (1, 2, 3, 5, 8, 13, 21, 34) for i in range(n - k)}
    pairs |= {(min(i, r), max(i, r)) for i in range(n) for r in (0, ref, n - 1) if i != r}
    edges, I, J, P, Q = [], [], [], [], []
    for i, j in sorted(pairs):
        (k1, d1), (k2, d2) = features[i], features[j]
        if d1 is None or d2 is None or len(k2) < 2:
            continue
        good = [m[0] for m in matcher.knnMatch(d1, d2, k=2) if m[0].distance < 0.75 * m[1].distance]
        if len(good) < 20:
            continue
        p = np.float64([k1[m.queryIdx].pt for m in good]) - centre
        q = np.float64([k2[m.trainIdx].pt for m in good]) - centre
        a, b, best = rays(p), rays(q), None
        for _ in range(400):  # RANSAC directly on a pure rotation: two points are enough
            s = rng.choice(len(p), 2, replace=False)
            t = a @ fit_rotation(a[s], b[s]).T
            ok = np.hypot(*(t[:, :2] / t[:, 2:] * f - q).T) < o.ransac_px
            if best is None or ok.sum() > best.sum():
                best = ok
        if best.sum() < 20 or best.mean() < 0.15:
            continue
        edges.append((best.sum(), i, j, fit_rotation(a[best], b[best])))
        s = rng.permutation(np.flatnonzero(best))[:60]
        I += [i] * len(s)
        J += [j] * len(s)
        P += list(p[s])
        Q += list(q[s])

    # Spanning tree, strongest links first. W is camera to world; ray_j = R ray_i, so W_i = W_j R.
    W = [None] * n
    W[ref] = np.eye(3)
    while True:
        ready = [e for e in edges if (W[e[1]] is None) != (W[e[2]] is None)]
        if not ready:
            break
        _, i, j, R = max(ready, key=lambda e: e[0])
        if W[i] is None:
            W[i] = W[j] @ R
        else:
            W[j] = W[i] @ R.T
    unlinked = [i for i in range(n) if W[i] is None]
    if unlinked:
        raise SystemExit(f"Frames without a link to the rest: {unlinked}. Remove them, split the sequence there, "
                         "or change --static-top.")
    W, I, J, P, Q = np.stack(W), np.array(I), np.array(J), np.array(P), np.array(Q)

    def cameras(z):
        z = z.reshape(n, 4)
        return Rotation.from_rotvec(z[:, :3]).as_matrix() @ W, f * np.exp(z[:, 3])

    def reprojection(z):
        R, fi = cameras(z)
        world = np.einsum("nij,nj->ni", R[I], np.c_[P / fi[I][:, None], np.ones(len(P))])
        b = np.einsum("nji,nj->ni", R[J], world)
        return b[:, :2] / b[:, 2:] * fi[J][:, None] - Q

    def residuals(z):  # the reference frame is pinned; focal scale has a weak prior at 1
        c = z.reshape(n, 4)
        return np.r_[reprojection(z).ravel(), c[ref] * 1e4, c[:, 3] * 200]

    m = len(I)
    S = lil_matrix((2 * m + 4 + n, 4 * n), dtype=int)
    for k in range(m):
        S[2 * k:2 * k + 2, 4 * I[k]:4 * I[k] + 4] = 1
        S[2 * k:2 * k + 2, 4 * J[k]:4 * J[k] + 4] = 1
    S[2 * m:2 * m + 4, 4 * ref:4 * ref + 4] = 1
    for i in range(n):
        S[2 * m + 4 + i, 4 * i + 3] = 1
    fit = least_squares(residuals, np.zeros(4 * n), jac_sparsity=S, loss="soft_l1", x_scale="jac", max_nfev=40)
    R, fi = cameras(fit.x)
    r = np.hypot(*reprojection(fit.x).T)
    np.savez(job / "cam.npz", R=R, fi=fi)

    print(f"{n} frames, {len(edges)} linked pairs, residual median {np.median(r):.2f} px, p90 {np.percentile(r, 90):.2f} px")
    v = Rotation.from_matrix(R).as_rotvec()
    print("frame  obs  residual  pitch_px  yaw_px  roll_deg  focal_scale")
    for i in range(n):
        s = (I == i) | (J == i)
        print(f"{i:5d} {s.sum():4d} {np.median(r[s]):9.2f} {v[i, 0] * f:9.0f} {v[i, 1] * f:7.0f} "
              f"{np.degrees(v[i, 2]):9.1f} {fi[i] / f:12.3f}")


if __name__ == "__main__":
    main()
