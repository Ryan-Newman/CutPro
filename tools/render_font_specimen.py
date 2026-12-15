"""Render a specimen sheet of V-Edit Display with correct advances (no overlapping)."""
from __future__ import annotations

from pathlib import Path

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
FONT_PATH = ROOT / "CutPro" / "Assets" / "Fonts" / "VEditSans.ttf"
OUT = ROOT / "_brand_samples" / "vedit-sans-specimen.png"


def draw_text(draw: ImageDraw.ImageDraw, xy: tuple[int, int], text: str, font: ImageFont.FreeTypeFont, fill, tracking: float = 0.0) -> float:
    """Draw left-to-right using each glyph’s advance so Didone serifs don’t visually collide."""
    x, y = xy
    # Pillow can report wrong spacing on some TTFs; use fontTools advances scaled to px
    tt = TTFont(FONT_PATH)
    cmap = tt.getBestCmap()
    hmtx = tt["hmtx"].metrics
    upem = tt["head"].unitsPerEm
    size = font.size
    scale = size / upem
    for ch in text:
        draw.text((x, y), ch, font=font, fill=fill)
        g = cmap.get(ord(ch))
        adv = hmtx[g][0] if g in hmtx else upem // 2
        x += adv * scale + tracking
    return x


def main() -> None:
    font_title = ImageFont.truetype(str(FONT_PATH), 70)
    font_lg = ImageFont.truetype(str(FONT_PATH), 56)
    font_md = ImageFont.truetype(str(FONT_PATH), 38)
    font_sm = ImageFont.truetype(str(FONT_PATH), 20)
    w, h = 1600, 1200
    img = Image.new("RGB", (w, h), (8, 8, 8))
    d = ImageDraw.Draw(img)
    gold = (226, 190, 74)
    hi = (255, 236, 186)
    dim = (150, 150, 150)

    d.text((64, 44), "V-Edit Display", font=font_title, fill=hi)
    d.text((64, 124), "Brand typeface · elegant serif matched to the T9f2 wordmark", font=font_sm, fill=gold)
    d.text((64, 152), "Based on Playfair Display (SIL OFL 1.1) · renamed for V-Edit", font=font_sm, fill=dim)

    rows = [
        ("Wordmark", "V-Edit", font_lg, 1.5),
        ("Uppercase", "ABCDEFGHIJKLMNOPQRSTUVWXYZ", font_md, 2.0),
        ("Lowercase", "abcdefghijklmnopqrstuvwxyz", font_md, 1.5),
        ("Digits", "0123456789", font_md, 2.0),
        ("Specials", "-.,!?:;'\"()[]{}/\\@#$%&*+=_", font_md, 4.0),
        ("Sample", "Cut sermons and gospel films with clarity.", font_md, 1.0),
    ]
    y = 220
    for label, text, font, track in rows:
        d.text((64, y), label, font=font_sm, fill=dim)
        y += 30
        draw_text(d, (64, y), text, font, gold, tracking=track)
        y += int(font.size * 1.55)

    y += 8
    d.line((64, y, 440, y), fill=gold, width=2)
    cx, cy = 252, y
    d.rectangle((cx - 2, cy - 16, cx + 2, cy + 16), fill=gold)
    d.rectangle((cx - 14, cy - 2, cx + 14, cy + 2), fill=gold)

    OUT.parent.mkdir(parents=True, exist_ok=True)
    img.save(OUT, optimize=True)
    print("Wrote", OUT)


if __name__ == "__main__":
    main()
