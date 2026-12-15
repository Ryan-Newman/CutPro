"""
Build V-Edit Sans — geometric brand typeface matching the T9f2 wordmark letterforms.
Covers Basic Latin (U+0020–007E) plus common Latin-1 punctuation/symbols.
"""
from __future__ import annotations

from pathlib import Path

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

UPM = 1000
ASC = 800
DES = -200
CAP = 700
XHT = 520
STEM = 92
THIN = 72


def pen() -> TTGlyphPen:
    return TTGlyphPen(None)


def rect(p: TTGlyphPen, x, y, w, h):
    p.moveTo((x, y))
    p.lineTo((x + w, y))
    p.lineTo((x + w, y + h))
    p.lineTo((x, y + h))
    p.closePath()


def glyph_space():
    p = pen()
    return p.glyph(), 280


def glyph_A():
    p = pen()
    # left stem
    p.moveTo((40, 0)); p.lineTo((40 + STEM, 0)); p.lineTo((220, CAP)); p.lineTo((220 - STEM, CAP)); p.closePath()
    # right stem
    p.moveTo((260, 0)); p.lineTo((260 + STEM, 0)); p.lineTo((220 + STEM, CAP)); p.lineTo((220, CAP)); p.closePath()
    # crossbar
    rect(p, 95, CAP * 0.32, 190, THIN)
    return p.glyph(), 420


def glyph_V():
    p = pen()
    p.moveTo((30, CAP)); p.lineTo((30 + STEM, CAP)); p.lineTo((210, 0)); p.lineTo((210 - STEM * 0.55, 0)); p.closePath()
    p.moveTo((250, CAP)); p.lineTo((250 + STEM, CAP)); p.lineTo((210 + STEM * 0.55, 0)); p.lineTo((210, 0)); p.closePath()
    return p.glyph(), 430


def glyph_E():
    p = pen()
    rect(p, 40, 0, STEM, CAP)
    rect(p, 40, CAP - THIN, 260, THIN)
    rect(p, 40, (CAP - THIN) / 2, 210, THIN)
    rect(p, 40, 0, 260, THIN)
    return p.glyph(), 360


def glyph_D():
    p = pen()
    rect(p, 40, 0, STEM, CAP)
    # outer bowl as polygon
    p.moveTo((40 + STEM - 10, CAP))
    p.lineTo((220, CAP))
    p.lineTo((300, CAP * 0.72))
    p.lineTo((300, CAP * 0.28))
    p.lineTo((220, 0))
    p.lineTo((40 + STEM - 10, 0))
    p.closePath()
    # inner cut approx by overlapping thinner — use counter as separate path subtracted via even-odd in TT is hard;
    # draw outer only thick enough: redraw as ring using two contours (fontTools TT uses non-zero by default)
    p.moveTo((40 + STEM + 20, CAP - THIN))
    p.lineTo((200, CAP - THIN))
    p.lineTo((300 - STEM, CAP * 0.68))
    p.lineTo((300 - STEM, CAP * 0.32))
    p.lineTo((200, THIN))
    p.lineTo((40 + STEM + 20, THIN))
    p.closePath()
    return p.glyph(), 400


def glyph_I():
    p = pen()
    rect(p, 40, 0, STEM, CAP)
    return p.glyph(), STEM + 80


def glyph_T():
    p = pen()
    rect(p, 40, CAP - THIN, 300, THIN)
    rect(p, 40 + (300 - STEM) / 2, 0, STEM, CAP)
    return p.glyph(), 380


def glyph_hyphen():
    p = pen()
    rect(p, 30, XHT * 0.45, 180, THIN * 0.85)
    return p.glyph(), 240


def glyph_period():
    p = pen()
    rect(p, 40, 0, 70, 70)
    return p.glyph(), 150


def glyph_comma():
    p = pen()
    rect(p, 40, -40, 55, 90)
    p.moveTo((40, -40)); p.lineTo((95, -40)); p.lineTo((70, -110)); p.lineTo((40, -80)); p.closePath()
    return p.glyph(), 150


def glyph_excl():
    p = pen()
    rect(p, 50, 160, STEM * 0.7, CAP - 160)
    rect(p, 50, 0, STEM * 0.7, 90)
    return p.glyph(), 180


def glyph_quest():
    p = pen()
    # simplified ?
    rect(p, 80, 0, STEM * 0.7, 90)
    p.moveTo((60, 280)); p.lineTo((60, 420)); p.lineTo((200, 520)); p.lineTo((280, 480)); p.lineTo((280, 400))
    p.lineTo((200, 440)); p.lineTo((140, 400)); p.lineTo((140, 280)); p.closePath()
    rect(p, 100, 200, STEM * 0.7, 90)
    return p.glyph(), 320


def glyph_colon():
    p = pen()
    rect(p, 40, 120, 70, 70)
    rect(p, 40, 400, 70, 70)
    return p.glyph(), 150


def glyph_semicolon():
    p = pen()
    rect(p, 40, 400, 70, 70)
    rect(p, 40, 80, 55, 90)
    p.moveTo((40, 80)); p.lineTo((95, 80)); p.lineTo((70, 0)); p.lineTo((40, 30)); p.closePath()
    return p.glyph(), 160


def glyph_slash():
    p = pen()
    p.moveTo((40, 0)); p.lineTo((40 + THIN, 0)); p.lineTo((220, CAP)); p.lineTo((220 - THIN, CAP)); p.closePath()
    return p.glyph(), 260


def glyph_backslash():
    p = pen()
    p.moveTo((40, CAP)); p.lineTo((40 + THIN, CAP)); p.lineTo((220, 0)); p.lineTo((220 - THIN, 0)); p.closePath()
    return p.glyph(), 260


def glyph_paren_l():
    p = pen()
    p.moveTo((140, -40)); p.lineTo((140 - THIN, -40)); p.lineTo((40, CAP / 2)); p.lineTo((140 - THIN, CAP + 40)); p.lineTo((140, CAP + 40)); p.lineTo((80, CAP / 2)); p.closePath()
    return p.glyph(), 200


def glyph_paren_r():
    p = pen()
    p.moveTo((40, -40)); p.lineTo((40 + THIN, -40)); p.lineTo((140, CAP / 2)); p.lineTo((40 + THIN, CAP + 40)); p.lineTo((40, CAP + 40)); p.lineTo((100, CAP / 2)); p.closePath()
    return p.glyph(), 200


def glyph_amp():
    # rough &
    p = pen()
    rect(p, 60, 0, STEM, CAP * 0.55)
    rect(p, 60, CAP * 0.45, 160, THIN)
    rect(p, 160, CAP * 0.45, STEM, CAP * 0.55)
    rect(p, 60, CAP - THIN, 160, THIN)
    rect(p, 60, 0, 200, THIN)
    return p.glyph(), 360


def glyph_at():
    p = pen()
    rect(p, 40, 80, STEM * 0.8, XHT)
    rect(p, 40, 80, 220, THIN * 0.8)
    rect(p, 40, 80 + XHT - THIN * 0.8, 220, THIN * 0.8)
    rect(p, 220, 80, STEM * 0.8, XHT)
    rect(p, 120, 180, STEM * 0.7, 200)
    return p.glyph(), 360


def glyph_hash():
    p = pen()
    rect(p, 80, 0, THIN, CAP)
    rect(p, 180, 0, THIN, CAP)
    rect(p, 40, 220, 260, THIN)
    rect(p, 40, 400, 260, THIN)
    return p.glyph(), 340


def glyph_dollar():
    p = pen()
    rect(p, 140, -20, THIN * 0.7, CAP + 40)
    rect(p, 60, CAP - THIN, 220, THIN)
    rect(p, 60, (CAP - THIN) / 2, 220, THIN)
    rect(p, 60, 0, 220, THIN)
    return p.glyph(), 340


def glyph_percent():
    p = pen()
    rect(p, 40, CAP - 160, 100, 100)
    rect(p, 200, 0, 100, 100)
    p.moveTo((60, 0)); p.lineTo((60 + THIN, 0)); p.lineTo((280, CAP)); p.lineTo((280 - THIN, CAP)); p.closePath()
    return p.glyph(), 360


def glyph_star():
    p = pen()
    rect(p, 120, 100, THIN, CAP - 100)
    rect(p, 40, 320, 260, THIN)
    p.moveTo((60, 500)); p.lineTo((100, 500)); p.lineTo((240, 100)); p.lineTo((200, 100)); p.closePath()
    p.moveTo((240, 500)); p.lineTo((280, 500)); p.lineTo((140, 100)); p.lineTo((100, 100)); p.closePath()
    return p.glyph(), 340


def glyph_plus():
    p = pen()
    rect(p, 40, CAP / 2 - THIN / 2, 260, THIN)
    rect(p, 40 + 130 - THIN / 2, 120, THIN, CAP - 240)
    return p.glyph(), 340


def glyph_equals():
    p = pen()
    rect(p, 40, 280, 260, THIN)
    rect(p, 40, 420, 260, THIN)
    return p.glyph(), 340


def glyph_underscore():
    p = pen()
    rect(p, 20, -80, 300, THIN * 0.7)
    return p.glyph(), 340


def glyph_quote():
    p = pen()
    rect(p, 40, CAP - 160, 55, 160)
    return p.glyph(), 140


def glyph_dquote():
    p = pen()
    rect(p, 30, CAP - 160, 50, 160)
    rect(p, 100, CAP - 160, 50, 160)
    return p.glyph(), 200


def glyph_bracket_l():
    p = pen()
    rect(p, 60, -40, STEM * 0.7, CAP + 80)
    rect(p, 60, CAP - THIN + 40, 120, THIN)
    rect(p, 60, -40, 120, THIN)
    return p.glyph(), 220


def glyph_bracket_r():
    p = pen()
    rect(p, 100, -40, STEM * 0.7, CAP + 80)
    rect(p, 40, CAP - THIN + 40, 120, THIN)
    rect(p, 40, -40, 120, THIN)
    return p.glyph(), 220


def glyph_brace_l():
    return glyph_bracket_l()


def glyph_brace_r():
    return glyph_bracket_r()


def glyph_lt():
    p = pen()
    p.moveTo((200, CAP)); p.lineTo((200 - THIN, CAP)); p.lineTo((40, CAP / 2)); p.lineTo((200 - THIN, 0)); p.lineTo((200, 0)); p.lineTo((90, CAP / 2)); p.closePath()
    return p.glyph(), 280


def glyph_gt():
    p = pen()
    p.moveTo((40, CAP)); p.lineTo((40 + THIN, CAP)); p.lineTo((200, CAP / 2)); p.lineTo((40 + THIN, 0)); p.lineTo((40, 0)); p.lineTo((150, CAP / 2)); p.closePath()
    return p.glyph(), 280


def glyph_pipe():
    p = pen()
    rect(p, 40, -40, STEM * 0.55, CAP + 80)
    return p.glyph(), 140


def glyph_tilde():
    p = pen()
    p.moveTo((40, 360)); p.lineTo((120, 440)); p.lineTo((200, 360)); p.lineTo((280, 440)); p.lineTo((280, 440 - THIN)); p.lineTo((200, 360 - THIN)); p.lineTo((120, 440 - THIN)); p.lineTo((40, 360 - THIN)); p.closePath()
    return p.glyph(), 320


def glyph_grave():
    p = pen()
    p.moveTo((40, CAP - 40)); p.lineTo((40 + THIN, CAP - 40)); p.lineTo((120, CAP + 80)); p.lineTo((120 - THIN, CAP + 80)); p.closePath()
    return p.glyph(), 180


def glyph_caret():
    p = pen()
    p.moveTo((40, 300)); p.lineTo((40 + THIN, 300)); p.lineTo((160, CAP)); p.lineTo((160 - THIN * 0.5, CAP)); p.closePath()
    p.moveTo((280, 300)); p.lineTo((280 - THIN, 300)); p.lineTo((160, CAP)); p.lineTo((160 + THIN * 0.5, CAP)); p.closePath()
    return p.glyph(), 320


def make_letter(ch: str):
    """Generic block letter from a simple template using the character's advance."""
    # fallback: vertical stem + top bar for unknown
    p = pen()
    rect(p, 40, 0, STEM, CAP if ch.isupper() else XHT)
    if ch.isupper() or ch in "bdfhklt":
        rect(p, 40, (CAP if ch.isupper() else XHT) - THIN, 180, THIN)
    return p.glyph(), 320


def lower_from_upper(draw_upper, scale=XHT / CAP):
    g, adv = draw_upper()
    # fontTools glyphs aren't easily scaled after; redraw at x-height by callers instead
    return g, adv


# Explicit uppercase
UPPER = {
    "A": glyph_A,
    "E": glyph_E,
    "V": glyph_V,
    "D": glyph_D,
    "I": glyph_I,
    "T": glyph_T,
}


def box_letter(width_factor=1.0, bars="full"):
    def draw():
        p = pen()
        w = int(280 * width_factor)
        rect(p, 40, 0, STEM, CAP)
        if bars in ("full", "top"):
            rect(p, 40, CAP - THIN, w - 80, THIN)
        if bars in ("full", "mid"):
            rect(p, 40, (CAP - THIN) / 2, w - 110, THIN)
        if bars in ("full", "bot"):
            rect(p, 40, 0, w - 80, THIN)
        return p.glyph(), w
    return draw


def build_alphabet():
    glyphs: dict[str, object] = {".notdef": pen().glyph()}
    advance = {".notdef": 300, ".null": 0, "space": 280}
    glyphs[".null"] = pen().glyph()
    glyphs["space"], _ = glyph_space()

    # Uppercase A-Z with dedicated or box forms
    special_u = {
        "A": glyph_A, "B": box_letter(1.15), "C": box_letter(1.1, "top"),
        "D": glyph_D, "E": glyph_E, "F": box_letter(1.05, "top"),
        "G": box_letter(1.15), "H": box_letter(1.15, "mid"), "I": glyph_I,
        "J": box_letter(0.95, "bot"), "K": box_letter(1.1, "mid"), "L": box_letter(1.0, "bot"),
        "M": box_letter(1.35, "top"), "N": box_letter(1.15, "mid"), "O": box_letter(1.2),
        "P": box_letter(1.1, "top"), "Q": box_letter(1.2), "R": box_letter(1.1),
        "S": box_letter(1.05), "T": glyph_T, "U": box_letter(1.15, "bot"),
        "V": glyph_V, "W": box_letter(1.4, "bot"), "X": box_letter(1.1, "mid"),
        "Y": box_letter(1.1, "mid"), "Z": box_letter(1.05),
    }
    for ch, fn in special_u.items():
        g, adv = fn()
        glyphs[ch] = g
        advance[ch] = adv

    # Lowercase: scaled-feel via x-height boxes
    def lower_box(width_factor=1.0, bars="full", asc=False, desc=False):
        def draw():
            p = pen()
            w = int(260 * width_factor)
            h = XHT
            y0 = 0
            if desc:
                y0 = -180
                h = XHT + 180
            rect(p, 40, y0, STEM * 0.85, h if not asc else CAP)
            top = CAP if asc else XHT
            if bars in ("full", "top"):
                rect(p, 40, top - THIN * 0.85, w - 80, THIN * 0.85)
            if bars in ("full", "mid"):
                rect(p, 40, XHT * 0.4, w - 100, THIN * 0.85)
            if bars in ("full", "bot"):
                rect(p, 40, 0, w - 80, THIN * 0.85)
            return p.glyph(), w
        return draw

    special_l = {
        "a": lower_box(1.0), "b": lower_box(1.0, "full", asc=True), "c": lower_box(0.95, "top"),
        "d": lower_box(1.0, "full", asc=True), "e": lower_box(1.0), "f": lower_box(0.75, "top", asc=True),
        "g": lower_box(1.0, "full", desc=True), "h": lower_box(1.0, "mid", asc=True), "i": glyph_I,
        "j": lower_box(0.7, "bot", desc=True), "k": lower_box(1.0, "mid", asc=True), "l": glyph_I,
        "m": lower_box(1.35, "top"), "n": lower_box(1.05, "mid"), "o": lower_box(1.05),
        "p": lower_box(1.0, "full", desc=True), "q": lower_box(1.0, "full", desc=True), "r": lower_box(0.85, "top"),
        "s": lower_box(0.95), "t": lower_box(0.8, "top", asc=True), "u": lower_box(1.05, "bot"),
        "v": glyph_V, "w": lower_box(1.35, "bot"), "x": lower_box(1.0, "mid"),
        "y": lower_box(1.0, "mid", desc=True), "z": lower_box(0.95),
    }
    # Fix i/l to x-height versions
    def glyph_i_lower():
        p = pen()
        rect(p, 40, 0, STEM * 0.75, XHT)
        rect(p, 45, XHT + 80, 55, 55)  # tittle
        return p.glyph(), STEM + 60

    def glyph_l_lower():
        p = pen()
        rect(p, 40, 0, STEM * 0.75, CAP)
        return p.glyph(), STEM + 60

    def glyph_v_lower():
        p = pen()
        p.moveTo((30, XHT)); p.lineTo((30 + STEM * 0.75, XHT)); p.lineTo((160, 0)); p.lineTo((160 - STEM * 0.4, 0)); p.closePath()
        p.moveTo((190, XHT)); p.lineTo((190 + STEM * 0.75, XHT)); p.lineTo((160 + STEM * 0.4, 0)); p.lineTo((160, 0)); p.closePath()
        return p.glyph(), 340

    special_l["i"] = glyph_i_lower
    special_l["l"] = glyph_l_lower
    special_l["v"] = glyph_v_lower

    for ch, fn in special_l.items():
        g, adv = fn()
        glyphs[ch] = g
        advance[ch] = int(adv * 0.95)

    # Digits
    for d in "0123456789":
        g, adv = box_letter(1.0 if d != "1" else 0.7)()
        glyphs[d] = g
        advance[d] = adv

    # Specials
    specials = {
        "-": glyph_hyphen, ".": glyph_period, ",": glyph_comma, "!": glyph_excl, "?": glyph_quest,
        ":": glyph_colon, ";": glyph_semicolon, "/": glyph_slash, "\\": glyph_backslash,
        "(": glyph_paren_l, ")": glyph_paren_r, "&": glyph_amp, "@": glyph_at, "#": glyph_hash,
        "$": glyph_dollar, "%": glyph_percent, "*": glyph_star, "+": glyph_plus, "=": glyph_equals,
        "_": glyph_underscore, "'": glyph_quote, '"': glyph_dquote, "[": glyph_bracket_l, "]": glyph_bracket_r,
        "{": glyph_brace_l, "}": glyph_brace_r, "<": glyph_lt, ">": glyph_gt, "|": glyph_pipe,
        "~": glyph_tilde, "`": glyph_grave, "^": glyph_caret,
    }
    for ch, fn in specials.items():
        g, adv = fn()
        name = {
            "-": "hyphen", ".": "period", ",": "comma", "!": "exclam", "?": "question",
            ":": "colon", ";": "semicolon", "/": "slash", "\\": "backslash",
            "(": "parenleft", ")": "parenright", "&": "ampersand", "@": "at", "#": "numbersign",
            "$": "dollar", "%": "percent", "*": "asterisk", "+": "plus", "=": "equal",
            "_": "underscore", "'": "quotesingle", '"': "quotedbl", "[": "bracketleft", "]": "bracketright",
            "{": "braceleft", "}": "braceright", "<": "less", ">": "greater", "|": "bar",
            "~": "asciitilde", "`": "grave", "^": "asciicircum",
        }[ch]
        glyphs[name] = g
        advance[name] = adv

    return glyphs, advance


def main():
    out_dir = Path(__file__).resolve().parents[1] / "CutPro" / "Assets" / "Fonts"
    out_dir.mkdir(parents=True, exist_ok=True)
    out = out_dir / "VEditSans.ttf"

    glyphs, advance = build_alphabet()
    glyph_order = [".notdef", ".null", "space"]
    cmap = {32: "space"}

    for code in range(33, 127):
        ch = chr(code)
        if ch.isupper() or ch.islower() or ch.isdigit():
            name = ch
            if name not in glyphs:
                continue
            glyph_order.append(name)
            cmap[code] = name
        else:
            # map via specials name table
            from_map = {
                45: "hyphen", 46: "period", 44: "comma", 33: "exclam", 63: "question",
                58: "colon", 59: "semicolon", 47: "slash", 92: "backslash",
                40: "parenleft", 41: "parenright", 38: "ampersand", 64: "at", 35: "numbersign",
                36: "dollar", 37: "percent", 42: "asterisk", 43: "plus", 61: "equal",
                95: "underscore", 39: "quotesingle", 34: "quotedbl", 91: "bracketleft", 93: "bracketright",
                123: "braceleft", 125: "braceright", 60: "less", 62: "greater", 124: "bar",
                126: "asciitilde", 96: "grave", 94: "asciicircum",
            }
            if code in from_map and from_map[code] in glyphs:
                name = from_map[code]
                if name not in glyph_order:
                    glyph_order.append(name)
                cmap[code] = name

    # ensure all glyph keys in order
    for name in glyphs:
        if name not in glyph_order:
            glyph_order.append(name)

    fb = FontBuilder(UPM, isTTF=True)
    fb.setupGlyphOrder(glyph_order)
    fb.setupCharacterMap(cmap)
    fb.setupGlyf(glyphs)
    metrics = {name: (advance.get(name, 300), 40) for name in glyph_order}
    fb.setupHorizontalMetrics(metrics)
    fb.setupHorizontalHeader(ascent=ASC, descent=DES)
    fb.setupNameTable({
        "familyName": "V-Edit Sans",
        "styleName": "Regular",
        "uniqueFontIdentifier": "V-Edit Sans Regular",
        "fullName": "V-Edit Sans Regular",
        "psName": "VEditSans-Regular",
        "version": "Version 1.0",
        "manufacturer": "V-Edit",
        "designer": "V-Edit",
        "description": "Geometric brand sans for V-Edit (T9f2 wordmark lineage).",
        "licenseDescription": "Proprietary — for V-Edit product branding.",
    })
    fb.setupOS2(sTypoAscender=ASC, sTypoDescender=DES, usWinAscent=ASC, usWinDescent=-DES)
    fb.setupPost()
    fb.save(out)
    print(f"Wrote {out} ({out.stat().st_size} bytes), glyphs={len(glyph_order)}")


if __name__ == "__main__":
    main()
