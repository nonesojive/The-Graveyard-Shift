"""Trailer thumbnails: 1920x1080 PNG, no text, Lanczos from the 4K stills.

    python tools/thumbs.py        (from Marketing/)
"""
from pathlib import Path
from PIL import Image

PICKS = {
    "recruitment_demo": "demo/03_busy_high.png",
    "recruitment_full": "full/03_busy_high.png",
    "growth_demo": "demo/04_side_wide.png",
    "growth_full": "full/09_smelter.png",
    "spooky_demo": "demo/06_low_skull.png",
    "spooky_full": "full/06_low_skull.png",
}


def make(root: Path) -> list[Path]:
    out = []
    for name, src in PICKS.items():
        img = Image.open(root / "captures" / "stills" / src).convert("RGB")
        img = img.resize((1920, 1080), Image.LANCZOS)
        dst = root / "trailers" / f"{name}_thumb.png"
        img.save(dst, optimize=True)
        out.append(dst)
    return out


if __name__ == "__main__":
    for p in make(Path(__file__).resolve().parent.parent):
        print(p.name, round(p.stat().st_size / 1e6, 2), "MB")
