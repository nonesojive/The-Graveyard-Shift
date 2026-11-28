"""itch GIFs from the captured frames: 640 px wide, 15 fps, two-pass palette, each under 5 MB.

    python gifs.py   -> gifs/<name>.gif
"""
from __future__ import annotations

import subprocess

import edl
from check_sizes import FFMPEG

M = edl.MARKETING
# name: (capture, first frame, frame count at 30 fps)
GIFS = {
    "dig_and_deliver": ("FP_corpse", 40, 90),     # the grave opens on a corpse, lift, start the walk
    "into_the_portal": ("FP_corpse", 270, 75),    # the toss: the portal takes it
    "the_crew": ("W_busy_yard", 30, 90),          # the yard at work
}


def make(name: str, capture: str, start: int, count: int, width: int = 640, fps: int = 15, colors: int = 128):
    src = M / "captures/raw" / capture / "f%04d.png"
    out = M / "gifs" / f"{name}.gif"
    out.parent.mkdir(exist_ok=True)
    chain = f"select='between(n\\,{start}\\,{start + count - 1})',setpts=N/30/TB,fps={fps},scale={width}:-1:flags=lanczos"
    graph = f"{chain},split[a][b];[a]palettegen=max_colors={colors}:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4"
    subprocess.run([FFMPEG, "-v", "error", "-y", "-i", str(src), "-filter_complex", graph, "-loop", "0", str(out)], check=True)
    return out


if __name__ == "__main__":
    for name, (cap, a, n) in GIFS.items():
        p = make(name, cap, a, n)
        mb = p.stat().st_size / 1e6
        if mb > 5:
            p = make(name, cap, a, n, colors=64)
            mb = p.stat().st_size / 1e6
        print(p.name, f"{mb:.1f} MB")
