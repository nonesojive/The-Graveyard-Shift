"""Animatic + storyboard from an edit list: python animatic.py <name> [--cut demo|full]

Placeholder stills (each shot's "ph", or its captured frames if Marketing/captures/raw/<id>/ exists) with a slow push,
the cards, a shot label, on the real music edit. Writes trailers/<name>/animatic_<cut>.mp4 (1280x720) and
trailers/<name>/storyboard_<cut>.png.
"""
from __future__ import annotations

import argparse
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFont

import brand
import edl
from check_sizes import FFMPEG

W, H, FPS = 1280, 720, 30


def still(shot: edl.Shot) -> Image.Image:
    raw = edl.MARKETING / "captures/raw" / shot.id
    frames = sorted(raw.glob("f*.png")) if raw.is_dir() else []
    src = frames[len(frames) // 2] if frames else (edl.GAME / shot.ph if shot.ph else None)
    if src is None or not Path(src).is_file():
        im = Image.new("RGB", (1920, 1080), (20, 22, 40))
    else:
        im = Image.open(src).convert("RGB")
    s = max(1920 / im.width, 1080 / im.height)
    im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    x, y = (im.width - 1920) // 2, (im.height - 1080) // 2
    im = im.crop((x, y, x + 1920, y + 1080))
    if shot.dim:
        im = ImageEnhance.Brightness(im).enhance(1 - shot.dim)
    return im


def label(shot: edl.Shot, placeholder: bool) -> Image.Image:
    lay = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    f = ImageFont.truetype("consola.ttf", 16) if Path("C:/Windows/Fonts/consola.ttf").exists() else ImageFont.load_default()
    txt = f"{shot.id}  {shot.start:5.2f}-{shot.end:5.2f}s" + ("  PLACEHOLDER" if placeholder else "")
    d.rectangle((8, 8, 16 + d.textlength(txt, font=f), 32), fill=(0, 0, 0, 160))
    d.text((12, 11), txt, font=f, fill=(255, 220, 120, 255))
    return lay


def build(name: str, cut: str):
    e = edl.load(edl.MARKETING / "trailers" / name / "edl.json")
    shots = edl.resolve(e, cut)
    out_dir = edl.MARKETING / "trailers" / name
    with tempfile.TemporaryDirectory() as tmp:
        wav = Path(tmp) / "music.wav"
        edl.render_music(e, wav, FFMPEG, end_at=e["end_at"])
        p = subprocess.Popen([FFMPEG, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}",
                              "-r", str(FPS), "-i", "-", "-i", str(wav), "-c:v", "libx264", "-preset", "veryfast",
                              "-crf", "23", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-shortest",
                              str(out_dir / f"animatic_{cut}.mp4")], stdin=subprocess.PIPE)
        thumbs = []
        total = round(e["end_at"] * FPS)
        for shot in shots:
            base = still(shot)
            placeholder = not (edl.MARKETING / "captures/raw" / shot.id).is_dir()
            card = brand.render_card(**shot.card).resize((W, H), Image.LANCZOS) if shot.card else None
            lab = label(shot, placeholder)
            f0, f1 = round(shot.start * FPS), min(total, round(shot.end * FPS))
            for f in range(f0, f1):
                k = (f - f0) / max(1, f1 - f0)
                z = 1.0 + 0.06 * k
                cw, ch = 1920 / z, 1080 / z
                fr = base.crop(((1920 - cw) / 2, (1080 - ch) / 2, (1920 + cw) / 2, (1080 + ch) / 2)).resize((W, H))
                fr = fr.convert("RGBA")
                if card is not None:
                    a = min(1.0, (f - f0) / 4)
                    fr.alpha_composite(card if a >= 1 else Image.blend(Image.new("RGBA", (W, H), (0, 0, 0, 0)), card, a))
                fr.alpha_composite(lab)
                if f == f0 + (f1 - f0) // 2:
                    thumbs.append((shot, fr.convert("RGB")))
                p.stdin.write(fr.convert("RGB").tobytes())
        p.stdin.close()
        p.wait()
    storyboard(name, cut, thumbs, e)


def storyboard(name: str, cut: str, thumbs, e):
    cols, tw, th = 4, 480, 270
    rows = (len(thumbs) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * tw, rows * (th + 64) + 60), (14, 14, 24))
    d = ImageDraw.Draw(sheet)
    ft = ImageFont.truetype(brand.FELL, 30)
    fs = ImageFont.truetype("consola.ttf", 15)
    d.text((16, 12), f"{name} ({cut} cut) · {e['bpm']} BPM · {e['end_at']:.2f} s", font=ft, fill=brand.CREAM)
    for i, (shot, im) in enumerate(thumbs):
        x, y = (i % cols) * tw, 60 + (i // cols) * (th + 64)
        sheet.paste(im.resize((tw, th)), (x, y))
        card = (shot.card or {}).get("text", "")
        d.text((x + 6, y + th + 4), f"{i + 1}. {shot.id}  {shot.start:.2f}-{shot.end:.2f}s ({shot.raw['beats']} beats)", font=fs, fill=(255, 220, 120))
        d.text((x + 6, y + th + 24), card[:56], font=fs, fill=(220, 220, 220))
    sheet.save(edl.MARKETING / "trailers" / name / f"storyboard_{cut}.png")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("name")
    ap.add_argument("--cut", default="demo", choices=["demo", "full"])
    a = ap.parse_args()
    build(a.name, a.cut)
    print("done", a.name, a.cut)
