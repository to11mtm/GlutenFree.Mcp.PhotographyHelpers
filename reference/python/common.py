"""Small helpers shared by the four steps."""
import json
import re
import sys
from pathlib import Path


def natural_key(path):
    return [int(p) if p.isdigit() else p.lower() for p in re.split(r"(\d+)", Path(path).name)]


def list_images(folder, pattern):
    files = sorted(Path(folder).glob(pattern), key=natural_key)
    if not files:
        sys.exit(f"No files match {pattern} in {folder}")
    return files


def new_dir(path, overwrite=False):
    path = Path(path)
    if path.exists() and any(path.iterdir()) and not overwrite:
        sys.exit(f"{path} is not empty; choose another folder or pass --overwrite")
    path.mkdir(parents=True, exist_ok=True)
    return path


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def write_json(path, data):
    Path(path).write_text(json.dumps(data, indent=1), encoding="utf-8")
