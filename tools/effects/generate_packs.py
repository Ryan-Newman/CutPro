#!/usr/bin/env python3
"""Turn catalog.json into the 9 built-in pack folders (pack.json + effects.json)."""
import json, os, re

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CATALOG = os.path.join(os.path.dirname(__file__), "catalog.json")
OUT = os.path.join(ROOT, "CutPro.Core", "Effects", "Packs")

# Old Card Gallery ids (fx-1…) so favorites and recents survive the remap.
LEGACY = {
    "Cross Dissolve": "fx-1",
    "Light Leak Gold": "fx-2",
    "Bible Page Turn": "fx-3",
    "Zoom Punch": "fx-4",
    "Whip Pan Left": "fx-5",
    "Film Burn Sparkle": "fx-6",
    "Dip to Black": "fx-7",
    "Dip to White": "fx-8",
    "Push Right": "fx-9",
    "Slide Left": "fx-10",
    "Clock Wipe": "fx-11",
    "Page Peel": "fx-12",
    "Film Dissolve": "fx-13",
    "Cross Zoom": "fx-14",
    "Spin In": "fx-15",
    "Shake Cut": "fx-16",
    "Heart Iris": "fx-17",
    "Star Iris": "fx-18",
    "Scripture lower third": "fx-19",
    "Name and role, bar": "fx-20",
    "Name, pill": "fx-21",
    "Quote card": "fx-22",
    "Location tag": "fx-23",
    "Scripture lower third — gold": "fx-24",
    "Scripture card": "fx-25",
    "Neon verse": "fx-26",
    "Series title": "fx-27",
    "Point title": "fx-28",
    "Series bumper": "fx-29",
    "Series end card": "fx-30",
    "Verse card, linen": "fx-31",
    "Verse card, storm": "fx-32",
    "Scripture full screen": "fx-33",
    "Reference bug": "fx-34",
    "John 3:16 lower third": "fx-35",
    "Isaiah 40:31 lower third": "fx-36",
    "Golden Hour": "fx-53",
    "Warm Film": "fx-54",
    "Matte Cinema": "fx-55",
    "Teal and Orange": "fx-56",
    "Black and White": "fx-57",
    "Soft glow": "fx-58",
    "Film grain": "fx-59",
    "Glow": "fx-60",
    "VHS": "fx-61",
    "Cool Night": "fx-62",
    "Light leak, warm": "fx-63",
    "Dust and scratches": "fx-64",
    "Bokeh, gold": "fx-65",
    "Gold frame": "fx-66",
    "Heart sticker": "fx-67",
    "Cross sticker": "fx-68",
    "Soft particles": "fx-69",
    "Stage haze": "fx-70",
    "Lens flare, soft": "fx-71",
    "Light leak, gold": "fx-72",
}

SUB = {
    "transition": {
        "classic": "Classic", "wipe": "Wipes", "whip": "Energy", "zoom": "Energy",
        "spin": "Energy", "glitch": "Energy", "flash": "Energy", "shake": "Energy",
        "slice": "Energy", "energy": "Energy", "light": "Light & film", "film": "Light & film",
        "leak": "Light & film", "burn": "Light & film", "cinematic": "Cinematic",
        "iris": "Cinematic", "doors": "Cinematic", "gospel": "Gospel", "page": "Gospel",
        "clock": "Gospel",
    },
    "title": {
        "scripture": "Scripture", "verse": "Scripture", "kjv": "Scripture",
        "sermon": "Sermon", "series": "Sermon", "point": "Sermon",
        "lower third": "Lower thirds", "name": "Lower thirds", "pastor": "Lower thirds",
        "hook": "Hooks & CTAs", "cta": "Hooks & CTAs", "subscribe": "Hooks & CTAs",
        "counter": "Counters", "countdown": "Counters", "timer": "Counters",
        "cinematic": "Cinematic", "film": "Cinematic",
    },
    "text-animation": {"in": "In", "out": "Out", "loop": "Loop"},
    "caption-style": {},
    "effect": {},
    "color-look": {},
    "overlay": {
        "light": "Light", "leak": "Light", "bokeh": "Light", "haze": "Light",
        "flare": "Light", "rays": "Light", "sweep": "Light",
        "film": "Film", "dust": "Film", "grain": "Film", "vhs": "Film", "scanlines": "Film",
        "frame": "Frames", "letterbox": "Frames",
        "snow": "Particles", "confetti": "Particles", "sparkle": "Particles", "particles": "Particles",
    },
    "sticker": {},
}

DEFAULT_SUB = {
    "transition": "Classic",
    "title": "Sermon",
    "text-animation": "Text motion",
    "caption-style": "Captions",
    "effect": "Look effects",
    "color-look": "Color looks",
    "overlay": "Light",
    "sticker": "Stickers",
}


def sub_of(it):
    cat = it["category"]
    if cat == "text-animation":
        tags = it.get("tags") or []
        if "out" in tags: return "Out"
        if "loop" in tags: return "Loop"
        return "In"
    table = SUB.get(cat) or {}
    for tag in it.get("tags") or []:
        if tag in table:
            return table[tag]
    return DEFAULT_SUB[cat]


def param_type(p):
    unit = (p.get("unit") or "").lower()
    default = p.get("default")
    if unit == "color" or (isinstance(default, str) and str(default).startswith("#")):
        return "color"
    if unit == "s":
        return "seconds"
    if unit == "text" or isinstance(default, str):
        return "text"
    return "number"


def fonts_of(it):
    ff = it.get("ffmpeg") or ""
    fonts = {}
    if "$[FONT]" in ff:
        fonts["FONT"] = "Anton"
    if "$[FONT2]" in ff:
        fonts["FONT2"] = "Montserrat-Bold"
    if "$[SYMFONT]" in ff:
        fonts["SYMFONT"] = "Noto Sans Symbols 2"
    preset = it.get("captionPreset") or {}
    if preset.get("font"):
        fonts["FONT"] = preset["font"]
    return fonts or None


def texts_of(it):
    sample = it.get("sampleText") or []
    slots = []
    labels = ["Title", "Subtitle"]
    for i, text in enumerate(sample[:2]):
        slots.append({"slot": "TF%d" % (i + 1), "label": labels[i], "default": text, "maxLines": 4 if "\n" in (text or "") else 1})
    if not slots and it["category"] in ("title", "text-animation", "caption-style", "sticker"):
        slots.append({"slot": "TF1", "label": "Title", "default": "PEACE, BE STILL", "maxLines": 1})
    return slots or None


def legacy_of(it):
    ids = []
    existing = it.get("existing")
    if existing:
        # "Zoom Punch (transition)" → Zoom Punch
        key = existing.split(" (")[0]
        if existing in LEGACY:
            ids.append(LEGACY[existing])
        elif key in LEGACY:
            ids.append(LEGACY[key])
        # name match
        if it["name"] in LEGACY and LEGACY[it["name"]] not in ids:
            ids.append(LEGACY[it["name"]])
    elif it["name"] in LEGACY:
        ids.append(LEGACY[it["name"]])
    return ids or None


def item_json(it):
    params = []
    for p in it.get("params") or []:
        q = {
            "key": p["key"],
            "label": p["label"],
            "type": param_type(p),
            "min": p.get("min"),
            "max": p.get("max"),
            "default": p.get("default"),
            "step": 0.01 if param_type(p) in ("number", "seconds") else None,
        }
        if p.get("unit"):
            q["unit"] = p["unit"]
        params.append({k: v for k, v in q.items() if v is not None})
    engine = {
        "ffmpeg": it.get("ffmpeg"),
        "mobile": {"tier": it.get("mobile") or "M1"},
        "veffectStatus": (it.get("veffect") or {}).get("status"),
    }
    out = {
        "id": it["id"],
        "name": it["name"],
        "category": it["category"],
        "sub": sub_of(it),
        "tags": it.get("tags") or [],
        "tier": "Free",
        "durationDefault": it.get("durationDefault"),
        "inputs": it.get("inputs") or 1,
        "params": params,
        "engine": engine,
        "license": {"spdx": "LicenseRef-VEdit-App", "monetizedUse": True, "resale": False},
    }
    if "overlap" in it:
        out["overlap"] = it["overlap"]
    if it.get("lutOps") is not None:
        out["lutOps"] = it["lutOps"]
    if it.get("sampleText"):
        out["sampleText"] = it["sampleText"]
    if it.get("captionPreset"):
        out["captionPreset"] = it["captionPreset"]
    if it.get("existing"):
        out["existing"] = it["existing"]
    if it.get("note"):
        out["note"] = it["note"]
    fonts = fonts_of(it)
    if fonts:
        out["fonts"] = fonts
    texts = texts_of(it)
    if texts:
        out["texts"] = texts
    legacy = legacy_of(it)
    if legacy:
        out["legacyIds"] = legacy
    return out


def main():
    cat = json.load(open(CATALOG))
    by_id = {it["id"]: it for it in cat["items"]}
    os.makedirs(OUT, exist_ok=True)
    for pack in cat["packs"]:
        folder = os.path.join(OUT, pack["id"])
        os.makedirs(folder, exist_ok=True)
        items = [item_json(by_id[i]) for i in pack["items"]]
        pack_json = {
            "schema": "vedit.pack/2",
            "id": pack["id"],
            "name": pack["name"],
            "blurb": pack["blurb"],
            "tier": pack.get("tier") or "Free",
            "version": "1.0.0",
            "minAppVersion": "1.1.0",
            "creator": "V-Edit Studio",
            "builtin": True,
            "items": len(items),
            "itemIds": pack["items"],
            "license": {
                "spdx": "LicenseRef-VEdit-App",
                "monetizedUse": True,
                "resale": False,
                "redistributeInApp": True,
            },
        }
        effects = {"schema": "vedit.effects/1", "packId": pack["id"], "items": items}
        json.dump(pack_json, open(os.path.join(folder, "pack.json"), "w"), indent=2)
        json.dump(effects, open(os.path.join(folder, "effects.json"), "w"), indent=2)
        print(pack["id"], len(items))
    # Keep a copy of the machine-readable catalog next to the packs for the loader.
    dest = os.path.join(ROOT, "CutPro.Core", "Effects", "catalog.json")
    json.dump(cat, open(dest, "w"), indent=1)
    print("wrote", dest, "items", len(cat["items"]))


if __name__ == "__main__":
    main()
