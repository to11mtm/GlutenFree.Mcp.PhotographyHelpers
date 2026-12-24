"""Step 3: plan a smooth virtual camera path that keeps the crop inside every source frame."""
import argparse
from pathlib import Path

import numpy as np
from scipy.optimize import least_squares
from scipy.sparse import lil_matrix
from scipy.spatial.transform import Rotation

from common import read_json


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("job")
    ap.add_argument("--cuts", type=int, nargs="*", default=[], help="frames that start a new shot: no smoothing across them")
    ap.add_argument("--loop", action="store_true",
                    help="also smooth last to first; only when both frames aim nearly the same way")
    ap.add_argument("--keep", type=float, default=0.90, help="fraction of the frame that the crop keeps")
    o = ap.parse_args()
    if not 0.3 <= o.keep < 1:
        ap.error("--keep must be from 0.3 to below 1")
    job = Path(o.job)
    cam = np.load(job / "cam.npz")
    R, fi = cam["R"], cam["fi"]
    n, fv = len(R), float(np.median(fi))  # virtual focal length: median of the estimates
    if any(not 0 < c < n for c in o.cuts):
        ap.error(f"--cuts must be from 1 to {n - 1}")
    w, h = read_json(job / "meta.json")["small_size"]

    edge = (-1, 0, 1)
    border = np.array([[a * o.keep * w / 2, b * o.keep * h / 2, fv] for a in edge for b in edge if a or b])
    follow = {i: (i + 1) % n for i in range(n) if (i + 1) % n not in o.cuts and (i + 1 < n or o.loop)}
    links = np.array(list(follow.items()), int).reshape(-1, 2)
    triples = np.array([(i, j, follow[j]) for i, j in follow.items() if j in follow], int).reshape(-1, 3)

    def violation(X):
        V = Rotation.from_rotvec(X / fv).as_matrix()
        q = np.einsum("nji,njk,mk->nmi", R, V, border)
        p = q[:, :, :2] / q[:, :, 2:] * fi[:, None, None]
        return np.maximum(np.abs(p) - [w / 2 - 1, h / 2 - 1], 0)

    def acceleration(X):
        return X[triples[:, 0]] - 2 * X[triples[:, 1]] + X[triples[:, 2]]

    def residuals(v, weight):
        X = v.reshape(n, 3)
        return np.r_[acceleration(X).ravel(), 0.14 * (X[links[:, 1]] - X[links[:, 0]]).ravel(),
                     weight * violation(X).ravel()]

    rows = 3 * (len(triples) + len(links))
    S = lil_matrix((rows + 16 * n, 3 * n), dtype=int)
    for k, group in enumerate([*triples, *links]):
        for i in group:
            for axis in range(3):
                S[3 * k + axis, 3 * i + axis] = 1
    for i in range(n):
        S[rows + 16 * i:rows + 16 * i + 16, 3 * i:3 * i + 3] = 1

    raw = Rotation.from_matrix(R).as_rotvec() * fv
    v = raw.ravel()
    for weight in (1, 5, 30, 200):
        v = least_squares(residuals, v, args=(weight,), jac_sparsity=S, max_nfev=200).x
    X = v.reshape(n, 3)

    # Column layout: source rotation vector (3), source focal px, virtual rotation vector (3). Header: focal, keep, size.
    np.savetxt(job / "cam.csv", np.c_[raw / fv, fi, X / fv], fmt="%.7f", delimiter=",",
               header=f"{fv:.6f},{o.keep},{w},{h}", comments="")
    print(f"largest crop violation {violation(X).max():.2f} px")
    if len(triples):
        before, after = (np.abs(acceleration(Y))[:, :2].max(0) for Y in (raw, X))
        print(f"max acceleration px, pitch {before[0]:.0f} -> {after[0]:.1f}, yaw {before[1]:.0f} -> {after[1]:.1f}")


if __name__ == "__main__":
    main()
