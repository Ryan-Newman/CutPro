"""Replace the broken geometric VEditSans with a real display serif matching the T9f2 wordmark.

Source: Playfair Display (SIL OFL 1.1). Renamed to "V-Edit Display" so the reserved
name "Playfair" is not used in the modified version.
"""
from __future__ import annotations

import re
import shutil
import urllib.request
from pathlib import Path

from fontTools.ttLib import TTFont

ROOT = Path(__file__).resolve().parents[1]
FONT_DIR = ROOT / "CutPro" / "Assets" / "Fonts"
SRC = FONT_DIR / "_src"
NOTICE = FONT_DIR / "OFL-PlayfairDisplay.txt"


def fetch_google_ttf(family: str, weight: int, out: Path) -> None:
    fam = family.replace(" ", "+")
    css_url = f"https://fonts.googleapis.com/css2?family={fam}:wght@{weight}&display=swap"
    req = urllib.request.Request(css_url, headers={"User-Agent": "Mozilla/5.0"})
    with urllib.request.urlopen(req) as r:
        css = r.read().decode("utf-8")
    m = re.search(r"url\((https://[^)]+\.ttf)\)", css)
    if not m:
        raise RuntimeError(f"No TTF URL for {family} {weight}\n{css}")
    ttf_url = m.group(1)
    print(f"Downloading {family} {weight}…")
    urllib.request.urlretrieve(ttf_url, out)
    print(f"  -> {out.name} ({out.stat().st_size} bytes)")


def set_name(font: TTFont, name_id: int, string: str, lang: int = 0x409, platform: int = 3, enc: int = 1) -> None:
    name = font["name"]
    name.names = [n for n in name.names if not (n.nameID == name_id and n.platformID == platform and n.langID == lang)]
    name.setName(string, name_id, platform, enc, lang)


def rename(src: Path, style: str, out: Path) -> None:
    font = TTFont(src)
    family = "V-Edit Display"
    full = family if style == "Regular" else f"{family} {style}"
    ps = f"VEditDisplay-{style}"
    set_name(font, 1, family)
    set_name(font, 2, style)
    set_name(font, 3, f"{family}:{style}")
    set_name(font, 4, full)
    set_name(font, 6, ps)
    set_name(font, 16, family)
    set_name(font, 17, style)
    set_name(
        font,
        0,
        "Based on Playfair Display by Claus Eggers Sørensen. "
        "Modified and renamed for V-Edit under the SIL Open Font License 1.1. "
        "Reserved Font Name “Playfair” is not used in this modified version.",
    )
    set_name(
        font,
        13,
        "This Font Software is licensed under the SIL Open Font License, Version 1.1. "
        "See OFL-PlayfairDisplay.txt in this folder. https://scripts.sil.org/OFL",
    )
    set_name(font, 14, "https://scripts.sil.org/OFL")
    font.save(out)
    print(f"Wrote {out.name} ({out.stat().st_size} bytes)")


def write_ofl() -> None:
    NOTICE.write_text(
        """Copyright 2017 The Playfair Display Project Authors (https://github.com/clauseggers/Playfair-Display),
with Reserved Font Name "Playfair".

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
https://scripts.sil.org/OFL

V-Edit ships a renamed derivative (“V-Edit Display”) that does not use the reserved name.

-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that they are not
sold by themselves, and provided that any Reserved Font Names are not used
by derivative works.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) with their
explicit written permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT.
""",
        encoding="utf-8",
    )


def main() -> None:
    SRC.mkdir(parents=True, exist_ok=True)
    weights = {
        400: ("Regular", "PlayfairDisplay-Regular.ttf"),
        600: ("SemiBold", "PlayfairDisplay-SemiBold.ttf"),
        700: ("Bold", "PlayfairDisplay-Bold.ttf"),
    }
    for weight, (style, file) in weights.items():
        raw = SRC / file
        fetch_google_ttf("Playfair Display", weight, raw)
        rename(raw, style, FONT_DIR / f"VEditDisplay-{style}.ttf")

    # App still references VEditSans.ttf — point it at the SemiBold display cut
    primary = FONT_DIR / "VEditDisplay-SemiBold.ttf"
    shutil.copy2(primary, FONT_DIR / "VEditSans.ttf")
    write_ofl()
    print("Primary brand face: VEditSans.ttf (= V-Edit Display SemiBold)")


if __name__ == "__main__":
    main()
