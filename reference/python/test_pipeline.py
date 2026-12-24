"""Runs all four steps on a synthetic burst with a known camera path. No photos are used."""
import re
import subprocess
import sys
from pathlib import Path

import cv2
import numpy as np
import pytest
from PIL import Image
from scipy.spatial.transform import Rotation

HERE = Path(__file__).parent


def run(script, *args, ok=True):
    p = subprocess.run([sys.executable, HERE / script, *map(str, args)], capture_output=True, text=True)
    assert (p.returncode == 0) == ok, p.stdout + p.stderr
    return p.stdout + p.stderr


def make_burst(folder, w, h, angles, focal_mm=35):
    """Views of one textured distant plane under pure rotation, with a moving block low in the frame."""
    folder.mkdir()
    rng = np.random.default_rng(3)
    f = focal_mm / 36 * max(w, h)
    side = 3 * max(w, h)
    world = np.full((side, side, 3), 90, "u1")
    for _ in range(9000):
        p, s = rng.integers(0, side, 2), rng.integers(4, 45, 2)
        cv2.rectangle(world, p.tolist(), (p + s).tolist(), rng.integers(0, 256, 3).tolist(), -1)
    world = cv2.GaussianBlur(world, (0, 0), 1)
    K = np.array([[f, 0, (w - 1) / 2], [0, f, (h - 1) / 2], [0, 0, 1]])
    Kw = np.array([[f, 0, (side - 1) / 2], [0, f, (side - 1) / 2], [0, 0, 1]])
    for i, a in enumerate(angles):
        R = Rotation.from_rotvec(a).as_matrix()
        im = cv2.warpPerspective(world, Kw @ R @ np.linalg.inv(K), (w, h), flags=cv2.INTER_LINEAR | cv2.WARP_INVERSE_MAP)
        x = 20 + 17 * i
        cv2.rectangle(im, (x, int(h * .75)), (x + 90, h), (40, 40, 220), -1)
        exif = Image.Exif()
        exif.get_ifd(0x8769).update({0x9003: "2026:01:02 03:04:05", 0x9291: f"{i * 5:02d}", 0x920A: float(focal_mm)})
        Image.fromarray(im[:, :, ::-1]).save(folder / f"f{i + 1}.jpg", quality=95, exif=exif)


def shaky_pan(n):
    rng = np.random.default_rng(5)
    a = np.c_[np.zeros(n), np.linspace(-.05, .05, n), np.zeros(n)]
    return a + rng.normal(0, [.006, .008, .004], (n, 3))


@pytest.mark.parametrize("size", [(1200, 800), (800, 1200)])
def test_pipeline(tmp_path, size):
    n, src, job, out = 12, tmp_path / "src", tmp_path / "job", tmp_path / "out"
    truth = shaky_pan(n)
    make_burst(src, *size, truth)
    before = {p.name: p.read_bytes() for p in src.iterdir()}

    print(run("prep.py", src, job, "--short-side", 600))
    print(run("track.py", job, "--static-top", 0.6))
    cam = np.load(job / "cam.npz")
    rel = lambda R: np.einsum("ji,njk->nik", R[0], R)
    error = Rotation.from_matrix(np.einsum("nji,njk->nik", rel(cam["R"]), rel(Rotation.from_rotvec(truth).as_matrix())))
    worst = np.degrees(error.magnitude().max())
    print("worst rotation error, degrees:", worst)
    assert worst < 0.1

    text = run("smooth.py", job)
    print(text)
    raw, smooth = map(float, re.search(r"yaw (\S+) -> (\S+)", text).groups())
    assert smooth < raw / 5
    text = run("rend.py", src, job, out, "--short-side", 400)
    print(text)
    assert text.strip().endswith("edge-gap pixels: 0")
    frames = sorted(out.glob("*.png"))
    assert len(frames) == n and min(Image.open(frames[0]).size) == 400

    # The rendered frames must move the way the plan says: tiny steps between neighbours in the static region.
    grey = [cv2.imread(str(p), 0)[:200].astype("f4") for p in frames]
    window = cv2.createHanningWindow(grey[0].shape[::-1], cv2.CV_32F)
    steps = np.array([cv2.phaseCorrelate(a, b, window)[0] for a, b in zip(grey, grey[1:])])
    jerk = np.abs(np.diff(steps, axis=0)).max()
    print("largest change between neighbouring steps, px:", jerk)
    assert jerk < 1.5

    assert before == {p.name: p.read_bytes() for p in src.iterdir()}  # originals untouched
    run("rend.py", src, job, out, ok=False)                           # and no silent overwrite
    run("prep.py", src, src / "job", ok=False)


def test_cut(tmp_path):
    n, src, job = 12, tmp_path / "src", tmp_path / "job"
    truth = shaky_pan(n)
    truth[6:, 0] += 0.12  # a tilt jump
    make_burst(src, 1200, 800, truth)
    run("prep.py", src, job, "--short-side", 600)
    run("track.py", job, "--static-top", 0.6)
    pitch = lambda: np.loadtxt(job / "cam.csv", delimiter=",", skiprows=1)[:, 4]
    run("smooth.py", job, "--cuts", 6)
    jump = np.abs(np.diff(pitch()))
    assert jump.argmax() == 5 and jump[5] > .08 and np.delete(jump, 5).max() < .01
