# V-Effects composition format (`veffect/1`)

`.veffect` files are JSON compositions shared by the Avalonia desktop app, iPhone, and Android. The same Skia compositor draws preview and export.

Current version: **`veffect/1`**. Readers must reject a `format` that does not start with `veffect/`. Unknown keys are ignored so Phase 2 fields can land without breaking MVP files.

Schema: [`veffects.schema.json`](veffects.schema.json).

## Document

| Key | Type | Notes |
|---|---|---|
| `format` | string | `veffect/1` |
| `id` | string | Stable preset id |
| `name` | string | Card Gallery label |
| `kind` | string | Optional. `transition`, `title`, `effect`, or `overlay`. Older readers ignore it. |
| `canvas` | object | `w`, `h`, `fps`, `duration` (seconds) |
| `controls` | array | Essential Graphics-style exposed controls |
| `layers` | array | Top of the stack first |
| `expressions` | object | Reserved, Phase 2 |

## Controls

```json
{ "id": "text", "type": "text", "default": "GRACE" }
```

Layer strings may contain `{id}` tokens. Studio and the Card Gallery fill them from the control defaults or the user's values.

## Layers

MVP types: `video`, `text`, `shape`, `image`, `adjustment`.

Additive `veffect/1` types: `shader` (built-in `shader` name plus optional `uniforms`).

Video `source` may be `clip`, `clipA`, or `clipB`. Transitions use `clipA` and `clipB`. A preview that only has `clip` falls back to that file for both sides.

Any layer may carry an `effects` array. Known types: `blur`, `invert`, `vignette`, `pixelate`, `rgbSplit`, `glow`, `noise`, `sharpen`. Unknown types are skipped.

Reserved types (parsed, not rendered, never faked): `cutout`, `tracker`.

Common fields: `id`, `type`, `name`, `blend`, `motionBlur`, `motionBlurShutter` (degrees, default 180), `visible`, `locked`, `inPoint`, `outPoint`, `transform`, `masks`, `trackMatte`, `stroke`.

Phase 2 plug-in fields, ignored by the MVP renderer: `parent`, `subject`, `timeRemap`, `expressions`.

### Transform

Each property is a constant or a key list.

```json
"position": [ { "t": 0.0, "v": [540, 1400] }, { "t": 0.9, "v": [540, 612], "ease": { "preset": "Back", "in": [0.34, 1.56, 0.64, 1] } } ]
"opacity":  [ { "t": 0.0, "v": 0 }, { "t": 0.45, "v": 1 } ]
"scale": 100
"rotation": 0
"anchor": [0.5, 0.5]
```

`v` is a number or `[x, y]`. Position keys form the motion path.

### Ease

Presets: `Linear`, `Smooth`, `Ease out`, `Back`, `Bounce`, `Custom`.

`ease.in` / `ease.out` are CSS cubic-bezier `[x1, y1, x2, y2]`. Back uses `[0.34, 1.56, 0.64, 1]` and may overshoot.

Hold: `"hold": true` on a key steps until the next key.

### Masks

```json
{ "id": "mask1", "type": "ellipse", "x": 540, "y": 960, "w": 400, "h": 500, "feather": 24, "invert": false }
```

`type` is `ellipse` or `rect`. `path` is reserved for pen masks.

### Track mattes

```json
{ "layer": "title", "mode": "alpha", "invert": false }
```

`mode` is `alpha` or `luma`. Video inside text is a video layer whose track matte points at a text layer.

### Stroke write-on

```json
"stroke": {
  "width": 10,
  "color": "#FFD25A",
  "points": [[280, 760], [800, 760]],
  "trimStart": 0,
  "trimEnd": [ { "t": 0.6, "v": 0 }, { "t": 1.35, "v": 1 } ]
}
```

### Blend modes

`normal`, `multiply`, `screen`, `overlay`, `add`, `softlight`.

## Sample

```json
{
  "format": "veffect/1",
  "id": "title-behind-speaker",
  "canvas": { "w": 1080, "h": 1920, "fps": 30, "duration": 3.0 },
  "controls": [
    { "id": "text", "type": "text", "default": "GRACE" },
    { "id": "color", "type": "color", "default": "#FFD25A" }
  ],
  "layers": [
    { "id": "cutout", "type": "cutout", "source": "clip", "subject": "person" },
    { "id": "title", "type": "text", "text": "{text}", "fill": "{color}",
      "blend": "normal", "motionBlur": true,
      "transform": {
        "position": [ { "t": 0.0, "v": [540, 1400] },
                      { "t": 0.9, "v": [540, 612], "ease": { "in": [0.34, 1.56, 0.64, 1] } } ],
        "opacity":  [ { "t": 0.0, "v": 0 }, { "t": 0.45, "v": 1 } ] } },
    { "id": "clip", "type": "video", "source": "clip" }
  ]
}
```

The `cutout` layer is reserved. MVP readers keep it in the file and skip drawing it. They do not invent a person matte.

## Versioning

- `veffect/1` is the MVP.
- A future `veffect/2` may require Phase 2 fields.
- Library packs should pin `format` and keep unknown keys when rewriting a file.
