"""itch.io page art from the 4K stills and the logo (brand.render_logo).

    python itch_art.py  -> store/itch/cover.png (630x500), banner.png (960x300, transparent), background.png (1920x1080)

cover: the crypt portal at night (demo still 01_stairtop), cropped around the portal, the logo across the top third.
banner: the logo alone on transparency (itch draws it over the page background).
background: the busy yard from above (demo still 03_busy_high), dimmed with a vignette so page text reads over it.
"""
from __future__ import annotations

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

import brand
import edl

M = edl.MARKETING
OUT = M / "store/itch"


def cover_crop(im: Image.Image, w: int, h: int, cx: float, cy: float, zoom: float) -> Image.Image:
    """A w:h crop centred on (cx, cy) (fractions of the image), `zoom` x tighter than the largest that fits."""
    s = min(im.width / w, im.height / h) / zoom
    cw, ch = w * s, h * s
    x = min(max(cx * im.width - cw / 2, 0), im.width - cw)
    y = min(max(cy * im.height - ch / 2, 0), im.height - ch)
    return im.crop((round(x), round(y), round(x + cw), round(y + ch))).resize((w, h), Image.LANCZOS)


def vignette(size: tuple[int, int], strength: float) -> Image.Image:
    """An L mask, 255 at the centre falling to 255*(1-strength) at the corners."""
    w, h = size
    small = Image.new("L", (64, 36), 0)
    d = ImageDraw.Draw(small)
    for i in range(18):
        v = round(255 * (1 - strength) + 255 * strength * i / 17)
        d.ellipse((-14 + i * 2.2, -8 + i * 1.3, 78 - i * 2.2, 44 - i * 1.3), fill=v)
    return small.resize(size, Image.BICUBIC).filter(ImageFilter.GaussianBlur(w / 40))


def cover() -> Image.Image:
    still = Image.open(M / "captures/stills/demo/01_stairtop.png").convert("RGB")
    im = cover_crop(still, 630, 500, 0.5, 0.42, 1.35).convert("RGBA")
    # darken the top so the logo reads, keep the portal bright
    shade = Image.new("L", im.size, 0)
    ImageDraw.Draw(shade).rectangle((0, 0, 630, 500), fill=0)
    for y in range(500):
        a = max(0, 1 - y / 230) * 170
        ImageDraw.Draw(shade).line((0, y, 630, y), fill=round(a))
    im = Image.composite(Image.new("RGBA", im.size, (8, 6, 20, 255)), im, shade)
    logo = brand.render_logo(560, max_h=200)
    im.alpha_composite(logo, ((630 - logo.width) // 2, 14))
    return im.convert("RGB")


def banner() -> Image.Image:
    img = Image.new("RGBA", (960, 300), (0, 0, 0, 0))
    logo = brand.render_logo(900, max_h=270)
    img.alpha_composite(logo, ((960 - logo.width) // 2, (300 - logo.height) // 2))
    return img


def background() -> Image.Image:
    still = Image.open(M / "captures/stills/demo/03_busy_high.png").convert("RGB").resize((1920, 1080), Image.LANCZOS)
    im = ImageEnhance.Brightness(still).enhance(0.55)
    im = ImageEnhance.Color(im).enhance(0.85)
    dark = Image.new("RGB", im.size, (6, 5, 16))
    return Image.composite(im, dark, vignette(im.size, 0.85))


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for name, fn in (("cover.png", cover), ("banner.png", banner), ("background.png", background)):
        p = OUT / name
        fn().save(p, optimize=True)
        print(p.relative_to(M), Image.open(p).size, f"{p.stat().st_size / 1e6:.2f} MB")
