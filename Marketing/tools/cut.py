"""Cut a trailer from its edit list: python cut.py <name> --cut demo|full [--out <mp4>]

Each shot takes the middle of its captured frames (Marketing/captures/raw/<id>/f%04d.png, filmed with handles), or a
placeholder still if there is no capture yet (reported). Cards from brand.render_card fade in and out over 4 frames.
Music from the edit list, loudness-normalised to -14 LUFS integrated, true peak -1 dBTP. Output 1920x1080, 30 fps,
H.264 High yuv420p at 10 Mbps, AAC 48 kHz 256 kbps, +faststart (Marketing/spec.md).
"""
from __future__ import annotations

import argparse
import json
import subprocess
import tempfile
from pathlib import Path

from PIL import Image, ImageEnhance

import brand
import edl
import sfx
import vertical
from check_sizes import FFMPEG

W, H, FPS = 1920, 1080, 30


def shot_frames(shot: edl.Shot) -> tuple[list[Path] | None, int]:
    # "clip": film another shot's capture under this one (the title and button cards sit over existing footage).
    raw = edl.MARKETING / "captures/raw" / shot.raw.get("clip", shot.id)
    frames = sorted(raw.glob("f*.png")) if raw.is_dir() else []
    n = round((shot.end - shot.start) * FPS)
    if not frames:
        return None, n
    # "in": seconds into the capture where the shot starts (nightfall shots start at 0); default the middle.
    off = round(shot.raw["in"] * FPS) if "in" in shot.raw else max(0, (len(frames) - n) // 2)
    off = min(off, max(0, len(frames) - n))
    return frames[off:off + n], n


def placeholder(shot: edl.Shot) -> Image.Image:
    src = edl.GAME / shot.ph if shot.ph else None
    im = Image.open(src).convert("RGB") if src and src.is_file() else Image.new("RGB", (W, H), (20, 22, 40))
    s = max(W / im.width, H / im.height)
    im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
    x, y = (im.width - W) // 2, (im.height - H) // 2
    return im.crop((x, y, x + W, y + H))


def loudnorm(src: Path, dst: Path):
    first = subprocess.run([FFMPEG, "-hide_banner", "-i", str(src), "-af",
                            "loudnorm=I=-14:TP=-1.0:LRA=11:print_format=json", "-f", "null", "-"],
                           capture_output=True, text=True).stderr
    m = json.loads(first[first.rindex("{"):first.rindex("}") + 1])
    af = (f"loudnorm=I=-14:TP=-1.0:LRA=11:measured_I={m['input_i']}:measured_TP={m['input_tp']}:"
          f"measured_LRA={m['input_lra']}:measured_thresh={m['input_thresh']}:offset={m['target_offset']}:linear=true")
    subprocess.run([FFMPEG, "-v", "error", "-y", "-i", str(src), "-af", af, "-ar", "48000", str(dst)], check=True)


def build(name: str, cut: str, out: Path | None = None, vert: bool = False) -> list[str]:
    e = edl.load(edl.MARKETING / "trailers" / name / "edl.json")
    shots = edl.resolve(e, cut)
    if vert:  # YouTube Shorts: 1080x1920, reframed per capture (vertical.py, trailers/shorts.json)
        out = out or edl.MARKETING / "trailers" / "shorts" / f"{name}_{cut}_short.mp4"
        out.parent.mkdir(exist_ok=True)
        focus = vertical.load_focus()
    out = out or edl.MARKETING / "trailers" / f"{name}_{cut}.mp4"
    ow, oh = (vertical.VW, vertical.VH) if vert else (W, H)
    missing = []
    with tempfile.TemporaryDirectory() as tmp:
        wav, norm = Path(tmp) / "m.wav", Path(tmp) / "n.wav"
        edl.render_music(e, wav, FFMPEG, end_at=e["end_at"])
        if e.get("sfx", True):
            # the sound-effects stem under the music (sfx.py), then the whole mix is normalised
            fx, mix = Path(tmp) / "fx.wav", Path(tmp) / "mix.wav"
            sfx.render_sfx(sfx.cues_for(shots), e["end_at"], fx, FFMPEG, wav)
            subprocess.run([FFMPEG, "-v", "error", "-y", "-i", str(wav), "-i", str(fx), "-filter_complex",
                            "[0:a][1:a]amix=inputs=2:normalize=0:duration=first[o]", "-map", "[o]", "-ar", "48000",
                            "-c:a", "pcm_f32le", str(mix)], check=True)
            wav = mix
        loudnorm(wav, norm)
        p = subprocess.Popen([FFMPEG, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{ow}x{oh}",
                              "-r", str(FPS), "-i", "-", "-i", str(norm), "-c:v", "libx264", "-profile:v", "high",
                              "-preset", "slow", "-b:v", "10M", "-maxrate", "12M", "-bufsize", "20M", "-pix_fmt", "yuv420p",
                              "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
                              "-c:a", "aac", "-b:a", "256k", "-ar", "48000", "-shortest", "-movflags", "+faststart",
                              str(out)], stdin=subprocess.PIPE)
        total = round(e["end_at"] * FPS)
        written = 0
        for shot in shots:
            frames, n = shot_frames(shot)
            n = min(n, total - written)
            if frames is None:
                missing.append(shot.id)
                still = placeholder(shot)
            if vert:
                spec = vertical.focus_for(focus, shot.raw.get("clip", shot.id), shot.raw.get("in"))
            kw = dict(shot.card or {})
            if vert and kw:
                kw["size"] = (ow, oh)
                kw["y"] = 0.2  # above the action and clear of the Shorts caption and buttons
            card = brand.render_card(**kw) if kw else None
            for i in range(n):
                fr = Image.open(frames[min(i, len(frames) - 1)]).convert("RGB") if frames else still
                if fr.size != (W, H):
                    fr = fr.resize((W, H), Image.LANCZOS)
                if shot.dim:
                    fr = ImageEnhance.Brightness(fr).enhance(1 - shot.dim)
                if "lift" in shot.raw:  # [gamma, contrast, saturation]: brighten a dark take without flattening it
                    g, c, s = shot.raw["lift"]
                    fr = fr.point([min(255, int(255 * (v / 255) ** (1 / g))) for v in range(256)] * 3)
                    fr = ImageEnhance.Color(ImageEnhance.Contrast(fr).enhance(c)).enhance(s)
                if vert:
                    fr = vertical.reframe(fr, spec, i, n)
                if card is not None:
                    a = min(1.0, (i + 1) / 4, (n - i) / 4)
                    c = card if a >= 1 else Image.merge("RGBA", (*card.split()[:3], card.getchannel("A").point(lambda v: int(v * a))))
                    fr = fr.convert("RGBA")
                    fr.alpha_composite(c)
                p.stdin.write(fr.convert("RGB").tobytes())
            written += n
        p.stdin.close()
        p.wait()
    return missing


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("name")
    ap.add_argument("--cut", default="demo", choices=["demo", "full"])
    ap.add_argument("--out")
    ap.add_argument("--vertical", action="store_true", help="1080x1920 for YouTube Shorts")
    a = ap.parse_args()
    miss = build(a.name, a.cut, Path(a.out) if a.out else None, a.vertical)
    print(f"cut {a.name} {a.cut}" + (f"; placeholders for {len(miss)} shots: {', '.join(miss)}" if miss else "; all shots captured"))
