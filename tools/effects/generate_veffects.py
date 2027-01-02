#!/usr/bin/env python3
"""Write the 102 native library items as veffect/1 compositions."""
import json, os, shutil

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CATALOG = os.path.join(os.path.dirname(__file__), "catalog.json")
SAMPLES = "/tmp/vedit-effects/veffects"
OUT = os.path.join(ROOT, "CutPro.Core", "Effects", "Veffects")

W, H, FPS = 1080, 1920, 30


def fade(dur, fin=0.35, fout=0.35):
    return [
        {"t": 0, "v": 0},
        {"t": fin, "v": 1, "ease": {"preset": "Smooth"}},
        {"t": max(fin, dur - fout), "v": 1},
        {"t": dur, "v": 0, "ease": {"preset": "Smooth"}},
    ]


def clip(source="clip"):
    return {"id": "clip" if source == "clip" else source, "type": "video", "name": "Your clip", "source": source}


def text_layer(text, y, size, fill="#FFFFFF", font="Anton", dur=3, extra=None):
    layer = {
        "id": "title",
        "type": "text",
        "text": text,
        "fill": fill,
        "font": font,
        "fontSize": size,
        "transform": {"position": [W / 2, y], "opacity": fade(dur)},
    }
    if extra:
        layer.update(extra)
    return layer


def doc(it, layers, controls=None, duration=None, kind=None):
    d = duration if duration is not None else (it.get("durationDefault") or 3)
    out = {
        "format": "veffect/1",
        "id": it["id"],
        "name": it["name"],
        "kind": kind or {
            "transition": "transition",
            "title": "title",
            "text-animation": "title",
            "effect": "effect",
            "overlay": "overlay",
            "sticker": "overlay",
        }.get(it["category"], "effect"),
        "canvas": {"w": W, "h": H, "fps": FPS, "duration": d},
        "controls": controls or [],
        "layers": layers,
    }
    return out


def transition(it):
    d = it.get("durationDefault") or 0.6
    iid = it["id"]
    a = {"id": "a", "type": "video", "source": "clipA"}
    b = {"id": "b", "type": "video", "source": "clipB"}
    if "dissolve" in iid or iid in ("tr.dip-black", "tr.dip-white", "tr.dip-gold", "tr.fade-fast", "tr.flash-white"):
        b["transform"] = {"opacity": [{"t": 0, "v": 0}, {"t": d, "v": 1}]}
        return doc(it, [b, a], duration=d, kind="transition")
    if "wipe-left" in iid or iid == "tr.cover-left":
        b["masks"] = [{"id": "m", "type": "rect", "x": [{"t": 0, "v": W}, {"t": d, "v": W / 2}], "y": H / 2, "w": W, "h": H}]
        return doc(it, [b, a], duration=d, kind="transition")
    if "wipe-up" in iid or iid in ("tr.cover-up", "tr.reveal-down"):
        b["masks"] = [{"id": "m", "type": "rect", "x": W / 2, "y": [{"t": 0, "v": H}, {"t": d, "v": H / 2}], "w": W, "h": H}]
        return doc(it, [b, a], duration=d, kind="transition")
    if "iris" in iid:
        grow = "open" in iid
        b["masks"] = [{"id": "m", "type": "ellipse", "x": W / 2, "y": H / 2,
                       "w": [{"t": 0, "v": 0 if grow else W}, {"t": d, "v": W if grow else 0}],
                       "h": [{"t": 0, "v": 0 if grow else H}, {"t": d, "v": H if grow else 0}]}]
        return doc(it, [b, a], duration=d, kind="transition")
    if iid in ("tr.barn-open", "tr.split-open"):
        b["masks"] = [{"id": "m", "type": "rect", "x": W / 2, "y": H / 2,
                       "w": [{"t": 0, "v": 0 if iid == "tr.barn-open" else W}, {"t": d, "v": W}],
                       "h": [{"t": 0, "v": H if iid == "tr.barn-open" else 0}, {"t": d, "v": H}]}]
        return doc(it, [b, a], duration=d, kind="transition")
    # whip / zoom / spin / punch / shake / blinds: move or scale B over A
    if "whip-left" in iid:
        a["transform"] = {"position": [{"t": 0, "v": [W / 2, H / 2]}, {"t": d, "v": [-W / 2, H / 2], "ease": {"preset": "Smooth"}}]}
        b["transform"] = {"position": [{"t": 0, "v": [W * 1.5, H / 2]}, {"t": d, "v": [W / 2, H / 2], "ease": {"preset": "Smooth"}}]}
    elif "whip-right" in iid:
        a["transform"] = {"position": [{"t": 0, "v": [W / 2, H / 2]}, {"t": d, "v": [W * 1.5, H / 2]}]}
        b["transform"] = {"position": [{"t": 0, "v": [-W / 2, H / 2]}, {"t": d, "v": [W / 2, H / 2]}]}
    elif "whip-up" in iid:
        a["transform"] = {"position": [{"t": 0, "v": [W / 2, H / 2]}, {"t": d, "v": [W / 2, -H / 2]}]}
        b["transform"] = {"position": [{"t": 0, "v": [W / 2, H * 1.5]}, {"t": d, "v": [W / 2, H / 2]}]}
    elif "whip-down" in iid:
        a["transform"] = {"position": [{"t": 0, "v": [W / 2, H / 2]}, {"t": d, "v": [W / 2, H * 1.5]}]}
        b["transform"] = {"position": [{"t": 0, "v": [W / 2, -H / 2]}, {"t": d, "v": [W / 2, H / 2]}]}
    elif "zoom" in iid or iid == "tr.punch-cut":
        a["transform"] = {"scale": [{"t": 0, "v": 100}, {"t": d, "v": 140}]}
        b["transform"] = {"scale": [{"t": 0, "v": 140}, {"t": d, "v": 100}], "opacity": [{"t": 0, "v": 0}, {"t": d, "v": 1}]}
    elif iid == "tr.spin":
        a["transform"] = {"rotation": [{"t": 0, "v": 0}, {"t": d, "v": 25}], "scale": [{"t": 0, "v": 100}, {"t": d, "v": 120}]}
        b["transform"] = {"rotation": [{"t": 0, "v": -25}, {"t": d, "v": 0}], "opacity": [{"t": 0, "v": 0}, {"t": d, "v": 1}]}
    elif iid == "tr.impact-shake":
        a["transform"] = {"position": [{"t": 0, "v": [W / 2, H / 2]}, {"t": d * 0.3, "v": [W / 2 + 24, H / 2 - 16]}, {"t": d, "v": [W / 2, H / 2]}]}
        b["transform"] = {"opacity": [{"t": 0, "v": 0}, {"t": d * 0.4, "v": 1}]}
    else:
        b["transform"] = {"opacity": [{"t": 0, "v": 0}, {"t": d, "v": 1}]}
    a["motionBlur"] = True
    b["motionBlur"] = True
    return doc(it, [b, a], duration=d, kind="transition")


def title(it):
    d = it.get("durationDefault") or 3
    sample = (it.get("sampleText") or ["PEACE, BE STILL"])[0]
    controls = [{"id": "text", "type": "text", "default": sample, "label": "Title"}]
    layers = []
    if it["id"] == "ti.video-in-text":
        return None  # sample file
    y = 900
    if "lower" in it["id"] or "pastor" in it["id"] or "location" in it["id"] or "verse-lower" in it["id"]:
        y = 1280
    if "progress" in it["id"]:
        layers.append({
            "id": "bar", "type": "shape",
            "shape": {"kind": "rect", "w": W, "h": 16, "fill": "#F0D05A"},
            "transform": {"position": [{"t": 0, "v": [0, 8]}, {"t": d, "v": [W / 2, 8]}]},
        })
        layers.append(clip())
        return doc(it, layers, controls, d, "title")
    layers.append(text_layer("{text}", y, 96 if y > 1100 else 128, "#F0D05A" if "gold" in it["id"] or "verse" in it["id"] else "#FFFFFF", dur=d))
    if it.get("sampleText") and len(it["sampleText"]) > 1:
        controls.append({"id": "sub", "type": "text", "default": it["sampleText"][1], "label": "Subtitle"})
        sub = text_layer("{sub}", y + 90, 42, "#FFFFFF", "Montserrat-Bold", d)
        sub["id"] = "sub"
        layers.insert(0, sub)
    layers.append(clip())
    return doc(it, layers, controls, d, "title")


def anim(it):
    d = it.get("durationDefault") or 2.5
    controls = [{"id": "text", "type": "text", "default": "PEACE, BE STILL", "label": "Title"}]
    layer = text_layer("{text}", 960, 140, dur=d)
    iid = it["id"]
    if iid == "an.pop":
        return None
    if "fade-in" in iid:
        layer["transform"]["opacity"] = [{"t": 0, "v": 0}, {"t": 0.45, "v": 1}]
    elif iid == "an.rise":
        layer["transform"]["position"] = [{"t": 0, "v": [540, 1040]}, {"t": 0.45, "v": [540, 960], "ease": {"preset": "Ease out"}}]
    elif iid == "an.drop":
        layer["transform"]["position"] = [{"t": 0, "v": [540, 860]}, {"t": 0.45, "v": [540, 960], "ease": {"preset": "Ease out"}}]
    elif "slide-left" in iid:
        layer["transform"]["position"] = [{"t": 0, "v": [200, 960]}, {"t": 0.45, "v": [540, 960], "ease": {"preset": "Ease out"}}]
    elif "slide-right" in iid:
        layer["transform"]["position"] = [{"t": 0, "v": [880, 960]}, {"t": 0.45, "v": [540, 960], "ease": {"preset": "Ease out"}}]
    elif "fade-out" in iid:
        layer["transform"]["opacity"] = [{"t": 0, "v": 1}, {"t": d, "v": 0}]
    elif "pulse" in iid or "heartbeat" in iid:
        layer["transform"]["scale"] = [{"t": 0, "v": 100}, {"t": 0.4, "v": 108}, {"t": 0.8, "v": 100}, {"t": 1.2, "v": 108}, {"t": 1.6, "v": 100}]
    elif "float" in iid:
        layer["transform"]["position"] = [{"t": 0, "v": [540, 960]}, {"t": 1.0, "v": [540, 940]}, {"t": 2.0, "v": [540, 960]}]
    elif "wiggle" in iid:
        layer["transform"]["position"] = [{"t": 0, "v": [540, 960]}, {"t": 0.2, "v": [552, 952]}, {"t": 0.4, "v": [528, 968]}, {"t": 0.6, "v": [540, 960]}]
    else:
        layer["transform"]["opacity"] = fade(d, 0.3, 0.3)
        layer["transform"]["scale"] = [{"t": 0, "v": 80}, {"t": 0.35, "v": 100, "ease": {"preset": "Back", "in": [0.34, 1.56, 0.64, 1]}}]
    return doc(it, [layer, clip()], controls, d, "title")


def effect(it):
    d = it.get("durationDefault") or 1
    layer = clip()
    iid = it["id"]
    if "zoom" in iid or "punch" in iid or "push" in iid or "pull" in iid or "heartbeat" in iid:
        layer["transform"] = {"scale": [{"t": 0, "v": 100}, {"t": min(0.2, d), "v": 118, "ease": {"preset": "Ease out"}}, {"t": d, "v": 100}]}
    elif "shake" in iid or "impact" in iid or "handheld" in iid:
        layer["transform"] = {"position": [
            {"t": 0, "v": [540, 960]},
            {"t": 0.08, "v": [556, 948]},
            {"t": 0.16, "v": [524, 972]},
            {"t": 0.24, "v": [548, 954]},
            {"t": d, "v": [540, 960]},
        ]}
    elif "flash" in iid or "strobe" in iid:
        layer["transform"] = {"opacity": [{"t": 0, "v": 1}, {"t": 0.08, "v": 0.35}, {"t": 0.16, "v": 1}, {"t": 0.24, "v": 0.4}, {"t": 0.4, "v": 1}]}
    elif iid == "fx.split-2":
        top = clip()
        top["id"] = "top"
        top["transform"] = {"position": [540, 480], "scale": 50}
        bot = {"id": "bot", "type": "video", "source": "clipB", "transform": {"position": [540, 1440], "scale": 50}}
        return doc(it, [top, bot], duration=d, kind="effect")
    return doc(it, [layer], duration=max(d, 1), kind="effect")


def overlay(it):
    d = it.get("durationDefault") or 3
    layers = []
    if "letterbox" in it["id"]:
        layers.append({"id": "top", "type": "shape", "shape": {"kind": "rect", "w": W, "h": 230, "fill": "#FF000000"}, "transform": {"position": [540, 115]}})
        layers.append({"id": "bot", "type": "shape", "shape": {"kind": "rect", "w": W, "h": 230, "fill": "#FF000000"}, "transform": {"position": [540, 1805]}})
    elif "gold-frame" in it["id"]:
        layers.append({"id": "frame", "type": "shape", "shape": {"kind": "rect", "w": 1000, "h": 1840, "fill": "#00000000"},
                       "stroke": {"width": 8, "color": "#F0D05A", "points": [[40, 40], [1040, 40], [1040, 1880], [40, 1880], [40, 40]]},
                       "transform": {"position": [540, 960]}})
    elif "vignette" in it["id"]:
        layers.append({"id": "vig", "type": "shape", "shape": {"kind": "ellipse", "w": 1400, "h": 2200, "fill": "#00000000"},
                       "masks": [{"id": "m", "type": "ellipse", "x": 540, "y": 960, "w": 900, "h": 1500, "feather": 80, "invert": True}],
                       "transform": {"position": [540, 960], "opacity": 0.7}})
    elif "rec-frame" in it["id"]:
        layers.append(text_layer("REC", 120, 48, "#FF3B30", dur=d))
    elif "vhs" in it["id"]:
        layers.append(text_layer("PLAY", 140, 56, "#FFFFFF", "VT323", d))
    layers.append(clip())
    return doc(it, layers, duration=d, kind="overlay")


def sticker(it):
    d = it.get("durationDefault") or 3
    glyph = {"st.arrow": "➜", "st.check": "✔", "st.x-mark": "✘", "st.cross": "✝", "st.heart-pop": "❤", "st.underline": "____"}[it["id"]]
    fill = {"st.check": "#35C759", "st.x-mark": "#FF3B30", "st.heart-pop": "#FF2D55"}.get(it["id"], "#F0D05A")
    layer = text_layer(glyph, 700 if it["id"] == "st.cross" else 960, 180, fill, "Noto Sans Symbols 2", d)
    if "pop" in it["id"] or it["id"] in ("st.check", "st.x-mark"):
        layer["transform"]["scale"] = [{"t": 0, "v": 0}, {"t": 0.25, "v": 110, "ease": {"preset": "Back", "in": [0.34, 1.56, 0.64, 1]}}, {"t": 0.4, "v": 100}]
    return doc(it, [layer, clip()], duration=d, kind="overlay")


def main():
    cat = json.load(open(CATALOG))
    os.makedirs(OUT, exist_ok=True)
    n = 0
    for it in cat["items"]:
        if (it.get("veffect") or {}).get("status") != "native":
            continue
        sample = os.path.join(SAMPLES, it["id"] + ".veffect")
        dest = os.path.join(OUT, it["id"] + ".veffect")
        if os.path.exists(sample):
            data = json.load(open(sample))
            data["kind"] = "transition" if it["category"] == "transition" else ("title" if it["category"] in ("title", "text-animation") else "effect")
            json.dump(data, open(dest, "w"), indent=2)
        else:
            builders = {
                "transition": transition,
                "title": title,
                "text-animation": anim,
                "effect": effect,
                "overlay": overlay,
                "sticker": sticker,
            }
            data = builders[it["category"]](it)
            json.dump(data, open(dest, "w"), indent=2)
        n += 1
    print("wrote", n, "veffect files to", OUT)


if __name__ == "__main__":
    main()
