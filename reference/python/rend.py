"""Step 4: render every frame once from the full-resolution originals and count edge-gap pixels."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import cv2
import numpy as np

from common import new_dir, read_json

MAGENTA = (255, 0, 255)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("source", help="folder with the original images (read only)")
    ap.add_argument("job")
    ap.add_argument("out", help="new folder for the rendered PNG frames")
    ap.add_argument("--short-side", type=int, default=1080, help="short side of the output, px")
    ap.add_argument("--threads", type=int, default=2)
    ap.add_argument("--overwrite", action="store_true")
    o = ap.parse_args()
    if Path(o.out).resolve().is_relative_to(Path(o.source).resolve()):
        ap.error("the output folder must be outside the source folder")
    job = Path(o.job)
    names = read_json(job / "meta.json")["files"]
    with open(job / "cam.csv", encoding="utf-8") as f:
        fv, keep, sw, sh = map(float, f.readline().split(","))
        cams = np.loadtxt(f, delimiter=",", ndmin=2)
    if len(names) != len(cams):
        ap.error("meta.json and cam.csv have different frame counts")
    k = 2 * o.short_side / min(sw, sh)
    big = (2 * round(sw * k / 2), 2 * round(sh * k / 2))
    out = new_dir(o.out, o.overwrite)

    def render(i):
        im = cv2.imread(str(Path(o.source) / names[i]))
        h, w = im.shape[:2]
        scale, step = min(w, h) / min(sw, sh), keep * w / big[0]
        fi = cams[i, 3] * scale
        ray = np.array([[step, 0, -step * (big[0] - 1) / 2], [0, step, -step * (big[1] - 1) / 2], [0, 0, fv * scale]])
        src = np.array([[fi, 0, (w - 1) / 2], [0, fi, (h - 1) / 2], [0, 0, 1]])
        M = src @ cv2.Rodrigues(cams[i, :3])[0].T @ cv2.Rodrigues(cams[i, 4:7])[0] @ ray
        warped = cv2.warpPerspective(im, M, big, flags=cv2.INTER_LANCZOS4 | cv2.WARP_INVERSE_MAP, borderValue=MAGENTA)
        gaps = int((warped == np.array(MAGENTA, "u1")).all(2).sum())
        cv2.imwrite(str(out / f"{i:04d}.png"), cv2.resize(warped, (big[0] // 2, big[1] // 2), interpolation=cv2.INTER_AREA))
        return gaps

    with ThreadPoolExecutor(o.threads) as pool:
        gaps = list(pool.map(render, range(len(names))))
    print(f"{len(names)} frames at {big[0] // 2}x{big[1] // 2} in {out}, edge-gap pixels: {sum(gaps)}")
    if sum(gaps):
        print("frames with gaps:", [i for i, g in enumerate(gaps) if g])


if __name__ == "__main__":
    main()
