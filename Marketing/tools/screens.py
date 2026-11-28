"""Store screenshots: the picked 4K stills (captures/stills/<edition>/) and UI frames, scaled to 1920x1080 PNG.

    python screens.py        -> screenshots/itch/*.png (demo) and screenshots/steam/*.png (full)

Picks are default picks (2026-11-24, re-shot on the crypt/web-tree/arms build); edit the lists to swap one.
"""
from __future__ import annotations

from pathlib import Path

from PIL import Image

import edl

M = edl.MARKETING
PICKS = {
    "itch": ("demo", ["01_stairtop", "03_busy_high", "06_low_skull", "11_fp_dig", "12b_fp_carry", "ui:UI_tree:f0100"]),
    "steam": ("full", ["01_stairtop", "03_busy_high", "02_portal", "06_low_skull", "11_fp_dig", "12b_fp_carry",
                       "04_side_wide", "09_smelter", "ui:UI_tree:f0100", "ui:UI_newspaper:f0060"]),
}


def source(edition: str, pick: str) -> Path:
    if pick.startswith("ui:"):
        _, shot, frame = pick.split(":")
        return M / "captures/raw" / shot / f"{frame}.png"
    return M / "captures/stills" / edition / f"{pick}.png"


def export(store: str) -> list[Path]:
    edition, picks = PICKS[store]
    out_dir = M / "screenshots" / store
    out_dir.mkdir(parents=True, exist_ok=True)
    for old in out_dir.glob("*.png"):
        old.unlink()
    out = []
    for i, pick in enumerate(picks, start=1):
        im = Image.open(source(edition, pick)).convert("RGB")
        if im.size != (1920, 1080):
            im = im.resize((1920, 1080), Image.LANCZOS)
        name = pick.split(":")[1] if pick.startswith("ui:") else pick.split("_", 1)[1]
        p = out_dir / f"{i:02d}_{name}.png"
        im.save(p, optimize=True)
        out.append(p)
    return out


if __name__ == "__main__":
    for store in PICKS:
        for p in export(store):
            print(p.relative_to(M), f"{p.stat().st_size / 1e6:.1f} MB")
