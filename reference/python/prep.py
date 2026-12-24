"""Step 1: make small working copies, a contact sheet with timing gaps, and meta.json."""
import argparse
from datetime import datetime
from pathlib import Path

from PIL import Image, ImageDraw, ImageOps

from common import list_images, new_dir, write_json


def capture_seconds(exif):
    try:
        t = datetime.strptime(exif[0x9003], "%Y:%m:%d %H:%M:%S").timestamp()
    except (KeyError, ValueError):
        return None
    sub = str(exif.get(0x9291, "")).strip("\0 ")
    return t + float("0." + sub) if sub.isdigit() else t


def main():
    a = argparse.ArgumentParser(description=__doc__)
    a.add_argument("source", help="folder with the original images (read only)")
    a.add_argument("job", help="new job folder for working files; keep it outside the source folder")
    a.add_argument("--pattern", default="*.jpg")
    a.add_argument("--short-side", type=int, default=1168, help="short side of the working copies, px")
    a.add_argument("--gap", type=float, default=0.2, help="label gaps longer than this many seconds")
    a.add_argument("--overwrite", action="store_true")
    o = a.parse_args()
    if Path(o.job).resolve().is_relative_to(Path(o.source).resolve()):
        a.error("the job folder must be outside the source folder")

    files = list_images(o.source, o.pattern)
    job = new_dir(o.job, o.overwrite)
    small = new_dir(job / "small", o.overwrite)
    for old in small.glob("*.png"):
        old.unlink()
    sheet, before, size, focals = None, None, None, []
    for i, f in enumerate(files):
        with Image.open(f) as im:
            exif = im.getexif().get_ifd(0x8769)
            im.draft("RGB", (o.short_side * 2, o.short_side * 2))
            im = ImageOps.exif_transpose(im).convert("RGB")
            if size is None:
                k = o.short_side / min(im.size)
                size = (round(im.width * k), round(im.height * k))
                tile = (200, round(200 * size[1] / size[0])) if size[0] < size[1] else (240, round(240 * size[1] / size[0]))
                columns = 10 if size[0] < size[1] else 8
                sheet = Image.new("RGB", (columns * tile[0], -(-len(files) // columns) * tile[1]))
            im = im.resize(size, Image.LANCZOS)
        im.save(small / f"{i:04d}.png")
        if exif.get(0x920A):
            focals.append(float(exif[0x920A]))
        now = capture_seconds(exif)
        gap = now - before if now is not None and before is not None else 0
        before = now
        thumb = im.resize(tile, Image.LANCZOS)
        ImageDraw.Draw(thumb).text((3, 3), f"{i}" + (f"  +{gap:.2f}s" if gap > o.gap else ""), fill="yellow")
        sheet.paste(thumb, (i % columns * tile[0], i // columns * tile[1]))
    sheet.save(job / "sheet.jpg", quality=92)
    write_json(job / "meta.json", {"files": [f.name for f in files], "small_size": size,
                                   "focal_mm": sorted(focals)[len(focals) // 2] if focals else None})
    print(f"{len(files)} frames, working size {size[0]}x{size[1]}, sheet: {job / 'sheet.jpg'}")


if __name__ == "__main__":
    main()
