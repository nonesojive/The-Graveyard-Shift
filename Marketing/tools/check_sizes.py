"""Check every marketing export against the store specs in sizes.json (Marketing/spec.md tables).

    python Marketing/tools/check_sizes.py [--store itch|steam|all]

Exits 1 and lists each problem if anything is missing, the wrong size, format, alpha, file size, or (videos)
resolution, fps, duration, bitrate or codec.
"""
from __future__ import annotations

import argparse
import json
import os
import subprocess
import sys
from fractions import Fraction
from pathlib import Path

from PIL import Image

FFMPEG = os.path.expandvars(r"%USERPROFILE%\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\ffmpeg-8.1.2-full_build\bin\ffmpeg.exe")
FFPROBE = FFMPEG.replace("ffmpeg.exe", "ffprobe.exe")
FORMATS = {"PNG": "png", "JPEG": "jpg", "GIF": "gif"}
ROOT = Path(__file__).resolve().parent.parent


def _image(path: Path, rel: str, it: dict) -> list[str]:
    out = []
    with Image.open(path) as im:
        w, h = im.size
        fmt = FORMATS.get(im.format, (im.format or "?").lower())
        alpha = im.mode in ("RGBA", "LA", "PA") or "transparency" in im.info
    ew, eh = it.get("w"), it.get("h")
    if (ew is not None and w != ew) or (eh is not None and h != eh):
        out.append(f"{rel}: {w}x{h}, expected {ew or '*'}x{eh or '*'}")
    if it.get("formats") and fmt not in it["formats"]:
        out.append(f"{rel}: format {fmt}, expected {'/'.join(it['formats'])}")
    if it.get("alpha") is True and not alpha:
        out.append(f"{rel}: needs alpha (transparent background)")
    if it.get("alpha") is False and alpha:
        out.append(f"{rel}: must not have alpha")
    return out


def _video(path: Path, rel: str, v: dict) -> list[str]:
    raw = subprocess.run([FFPROBE, "-v", "error", "-show_streams", "-show_format", "-of", "json", str(path)],
                         capture_output=True, text=True, check=True).stdout
    info = json.loads(raw)
    vs = next((s for s in info["streams"] if s["codec_type"] == "video"), None)
    au = next((s for s in info["streams"] if s["codec_type"] == "audio"), None)
    out = []
    if vs is None:
        return [f"{rel}: no video stream"]
    if (vs["width"], vs["height"]) != (v["w"], v["h"]):
        out.append(f"{rel}: {vs['width']}x{vs['height']}, expected {v['w']}x{v['h']}")
    fps = float(Fraction(vs["avg_frame_rate"])) if vs.get("avg_frame_rate", "0/0") != "0/0" else 0
    if "fps" in v and abs(fps - v["fps"]) > 0.05:
        out.append(f"{rel}: {fps:.2f} fps, expected {v['fps']}")
    dur = float(info["format"].get("duration", 0))
    if not (v.get("min_s", 0) <= dur <= v.get("max_s", 1e9)):
        out.append(f"{rel}: duration {dur:.2f} s, expected {v.get('min_s')}-{v.get('max_s')} s")
    kbps = int(info["format"].get("bit_rate", 0)) / 1000
    if kbps < v.get("min_kbps", 0):
        out.append(f"{rel}: {kbps:.0f} kbps, expected at least {v['min_kbps']}")
    if v.get("vcodec") and vs["codec_name"] != v["vcodec"]:
        out.append(f"{rel}: video codec {vs['codec_name']}, expected {v['vcodec']}")
    if v.get("acodec") and (au is None or au["codec_name"] != v["acodec"]):
        out.append(f"{rel}: audio codec {au['codec_name'] if au else 'none'}, expected {v['acodec']}")
    return out


def _one(root: Path, rel: str, it: dict) -> list[str]:
    path = root / rel
    if not path.is_file():
        return [f"{rel}: missing"]
    out = []
    if it.get("max_mb") is not None and path.stat().st_size / 1e6 > it["max_mb"]:
        out.append(f"{rel}: {path.stat().st_size / 1e6:.2f} MB, max {it['max_mb']} MB")
    out += _video(path, rel, it["video"]) if "video" in it else _image(path, rel, it)
    return out


def check(root: Path, manifest: dict, store: str = "all") -> list[str]:
    problems: list[str] = []
    for it in manifest["items"]:
        s = it.get("store", "both")
        if store != "all" and s not in (store, "both"):
            continue
        if "glob" in it:
            files = sorted(Path(root).glob(it["glob"]))
            if len(files) < it.get("min_count", 1):
                problems.append(f"{it['glob']}: {len(files)} files, need at least {it.get('min_count', 1)}")
            for f in files:
                problems += _one(Path(root), f.relative_to(root).as_posix(), it)
        else:
            problems += _one(Path(root), it["path"], it)
    return problems


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--store", default="all", choices=["all", "itch", "steam"])
    a = ap.parse_args()
    manifest = json.loads((Path(__file__).parent / "sizes.json").read_text(encoding="utf-8"))
    problems = check(ROOT, manifest, a.store)
    for p in problems:
        print("FAIL", p)
    print(f"{len(problems)} problem(s)" if problems else "all sizes OK")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
