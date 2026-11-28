"""The game's look for marketing text: the logo (Creepster) and trailer cards (IM Fell English).

Matches the title screen (Assets/_Game/Data/UI/GraveyardTheme.tss): logo green rgb(170,240,110) with a soft glow,
"THE GRAVEYARD" over a large "SHIFT"; text cream rgb(224,218,198) with a dark drop shadow. Both fonts are OFL.
"""
from __future__ import annotations

import textwrap
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

GAME = Path(__file__).resolve().parents[2]
FONTS = GAME / "Assets/_Game/Art/Fonts"
CREEPSTER = str(FONTS / "Creepster-Regular.ttf")
FELL = str(FONTS / "IMFellEnglish-Regular.ttf")
GREEN = (170, 240, 110)
CREAM = (224, 218, 198)
INK = (6, 8, 20)
SAFE = 96  # 5% of 1920: title-safe margin


def _spaced(draw: ImageDraw.ImageDraw, xy, text, font, fill, spacing):
    x, y = xy
    for ch in text:
        draw.text((x, y), ch, font=font, fill=fill)
        x += draw.textlength(ch, font=font) + spacing


def _spaced_width(font, text, spacing):
    d = ImageDraw.Draw(Image.new("L", (1, 1)))
    return sum(d.textlength(ch, font=font) for ch in text) + spacing * (len(text) - 1)


def logo_mask(scale: float = 4.0) -> Image.Image:
    """The two-line logo as a white-on-black L mask, title-screen proportions (58 px over 138 px), tightly cropped."""
    top = ImageFont.truetype(CREEPSTER, int(58 * scale))
    big = ImageFont.truetype(CREEPSTER, int(138 * scale))
    w = int(max(_spaced_width(top, "THE GRAVEYARD", 4 * scale), _spaced_width(big, "SHIFT", 8 * scale))) + int(40 * scale)
    h = int(230 * scale)
    m = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(m)
    tw = _spaced_width(top, "THE GRAVEYARD", 4 * scale)
    bw = _spaced_width(big, "SHIFT", 8 * scale)
    _spaced(d, ((w - tw) / 2, 0), "THE GRAVEYARD", top, 255, 4 * scale)
    _spaced(d, ((w - bw) / 2, 58 * scale - 16 * scale), "SHIFT", big, 255, 8 * scale)
    return m.crop(m.getbbox())


def render_logo(width: int, max_h: int | None = None, glow: bool = True, outline: bool = True) -> Image.Image:
    """Transparent RGBA logo, exactly `width` wide (or exactly `max_h` tall if that is the tighter fit)."""
    mask = logo_mask()
    pad = int(mask.height * 0.12)
    canvas = Image.new("L", (mask.width + 2 * pad, mask.height + 2 * pad), 0)
    canvas.paste(mask, (pad, pad))
    out = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    if glow:
        g = canvas.filter(ImageFilter.GaussianBlur(pad * 0.45)).point(lambda a: int(a * 0.55))
        out = Image.composite(Image.new("RGBA", canvas.size, GREEN + (255,)), out, g)
        out.putalpha(g)
    if outline:  # a dark keyline so the logo reads on bright or busy art and at small sizes
        k = canvas.filter(ImageFilter.MaxFilter(_odd(mask.height * 0.035)))
        dark = Image.new("RGBA", canvas.size, INK + (255,))
        out = Image.alpha_composite(out, Image.merge("RGBA", (*dark.split()[:3], k)))
    fill = Image.new("RGBA", canvas.size, GREEN + (255,))
    out = Image.alpha_composite(out, Image.merge("RGBA", (*fill.split()[:3], canvas)))
    s = min(width / out.width, (max_h / out.height) if max_h else 1e9)
    size = (round(out.width * s), round(out.height * s))
    if size[0] != width and (max_h is None or size[1] != max_h):
        size = (width, size[1])
    return out.resize(size, Image.LANCZOS)


def _odd(x: float) -> int:
    n = max(3, int(x))
    return n if n % 2 else n + 1


def render_card(text: str, small: str | None = None, size=(1920, 1080), style: str = "ad",
                align: str = "center", y: float = 0.70) -> Image.Image:
    """A transparent title card: `text` in IM Fell English (wrapped to the safe area), `small` under it.
    style "ad": a soft dark band behind the text over footage; "cta": larger; "logo": the logo with `text` under it."""
    W, H = size
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    big_px = {"ad": 84, "cta": 96, "logo": 64}[style]
    font = ImageFont.truetype(FELL, big_px)
    sfont = ImageFont.truetype(FELL, int(big_px * 0.5))
    maxw = W - 2 * SAFE - 80
    lines = []
    for para in text.split("\n"):
        chars = max(8, int(maxw / (big_px * 0.48)))
        for ln in textwrap.wrap(para, chars) or [""]:
            while d.textlength(ln, font=font) > maxw and chars > 8:
                chars -= 2
                ln = textwrap.wrap(para, chars)[0]
            lines.append(ln)
    lh = int(big_px * 1.18)
    block_h = lh * len(lines) + (int(big_px * 0.8) if small else 0)
    logo = None
    if style == "logo":
        logo = render_logo(min(1100, W - 2 * SAFE), max_h=int(H * 0.42))
        block_h += logo.height + 30
    # "ad" cards sit at `y` (fraction of the height; 0.70 by default, higher where the footage has UI at the bottom)
    y = (H - block_h) // 2 if style != "ad" else int(H * y) - block_h // 2
    band_layer = Image.new("RGBA", size, (0, 0, 0, 0))
    if style == "ad":
        band = Image.new("L", size, 0)
        ImageDraw.Draw(band).rectangle((0, y - 40, W, y + block_h + 40), fill=150)
        band = band.filter(ImageFilter.GaussianBlur(40))
        band_layer = Image.merge("RGBA", (*Image.new("RGB", size, INK).split(), band))
    if logo is not None:
        img.alpha_composite(logo, ((W - logo.width) // 2, y))
        y += logo.height + 30
    shadow = Image.new("RGBA", size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    for i, ln in enumerate(lines):
        tw = d.textlength(ln, font=font)
        x = (W - tw) / 2 if align == "center" else SAFE + 40
        sd.text((x + 2, y + i * lh + 4), ln, font=font, fill=(0, 0, 0, 220))
        d.text((x, y + i * lh), ln, font=font, fill=CREAM + (255,))
    if small:
        sy = y + len(lines) * lh + int(big_px * 0.15)
        tw = d.textlength(small, font=sfont)
        x = (W - tw) / 2 if align == "center" else SAFE + 40
        sd.text((x + 1, sy + 2), small, font=sfont, fill=(0, 0, 0, 220))
        d.text((x, sy), small, font=sfont, fill=GREEN + (255,))
    shadow = shadow.filter(ImageFilter.GaussianBlur(3))
    return Image.alpha_composite(Image.alpha_composite(band_layer, shadow), img)
