# V-Edit Effects Library v1: build spec (free packs)

Status: ready to build · Written Jan 2, 2027 · Owner: V-Edit Update Bot · Repo: https://github.com/Ryan-Newman/CutPro (main @ b0cb24e)
Machine-readable companions (same folder): `catalog.json` (every item, generated), `catalog.py` (source of truth), `luts.py` (exact look math), `validate.py` (render check). Copy them into the repo under `tools/effects/`.

## 1. Summary

V-Edit gets a free effects library of **196 items** (45 transitions, 33 titles, 26 text animations, 12 new caption styles on top of the 6 existing ones, 31 video effects, 22 procedural color looks, 21 procedural overlays, 6 stickers), organised into 9 free packs and shown in the existing **Direction B Card Gallery** on WPF, Avalonia (Mac/Windows) and mobile. Every item is data: a V-Effects (.veffect, PR #115) composition where the format can express it, plus an ffmpeg filter-graph template and typed parameters in a per-pack JSON manifest, so premium packs can later ship as JSON + assets with no code change. Nothing here needs GPL filters or libass: every template was rendered on real Brother Newman footage with FFmpeg 7.1, and all 43 filters it uses exist in the LGPL FFmpeg 9.1 bundled in the Mac app (checked against `/Applications/V-Edit.app/Contents/MacOS/ffmpeg -filters` on Ryan's Mac). All 196 passed the frame checks in §13 (median 0.29 s to render 3 s at 540x960 on the build box).

Design rules that apply to everything below:
- Black and Gold default: accent `#F0D05A` (gold used by ViralCaptions), ink `#0B0B0B`, cream `#F5EBD7`. The Effects panel UI keeps `EffectsTokens.VGold` (#FFD25A) for chrome.
- 9:16 first. Anything readable stays out of the platforms' UI bands: bottom 25% of the frame (caption, channel and buttons) and the right 12% below mid-height (like/comment rail). Lower thirds sit at 0.56-0.74 H; the progress bar sits at the top edge.
- Real footage only. Previews render from the user's own selected clip (already how `LibPreview.BindFootage` works in WPF). The fallback preview set is rendered at build time from a Ryan-owned clip (§11.3). No sample art, no stock footage.
- Free only in v1. `PackTier.Premium` stays reserved; the gallery never shows prices or locks.

## 2. What already exists (extend, don't duplicate)

| Area | Where | What is there today |
|---|---|---|
| Card Gallery data | `CutPro.Core/Effects/EffectsCatalog.cs` | 72 items (18 transitions, 18 titles, 16 synth sounds, 10 looks, 10 overlays), ids `fx-1`...`fx-72`, 5 categories (Trans, Titles, Sfx, Looks, Over) + Packs + Fav. Items point at engines by name (`EffectsEngine` Transition / Graphic / Sound / Look / ColorLook / Overlay). |
| Packs | `CutPro.Core/Effects/PackManifest.cs`, `CutPro/PackStore.cs` | `PackCatalog` / `PackManifest` (id, name, tier, items, size, license, url, sha256, files, categories). Host: `https://veditweb.blob.core.windows.net/releases/packs/catalog.json`, zips at `packs/<id>-<version>.zip`. Free packs: sunday-starter (built in), scripture-essentials, sermon-series-titles, overlay-lights, sanctuary-synth. |
| Gallery UI (WPF) | `CutPro/EffectsGalleryUi.cs` (1,234 lines) | Direction B: icon rail, 166x93 cards, hover scrub preview on the user's footage, favorites, recents, inspector (340 px), pack store, drag and double-click to apply. Tokens in `EffectsTokens.cs`; self-check in `EffectsSelfCheck.cs`. |
| Transition engine (WPF) | `CutPro/Transitions.cs` (898 lines) | 51 engines: xfade types (fade, wipes, circleopen) plus custom Mask/Move/Push/Dip/Iris engines (Clock Wipe, Page Peel, Bible Page Turn, Cube Spin, Heart/Star Iris, Block Glitch, Paint Stroke, Grid Collapse, Mirror Bands...) and 2 audio crossfades. |
| Titles (WPF) | `CutPro/TitleVisual.cs`, `GraphicsUi.cs` | Verse lower thirds, scripture card, series title/bumper/end card, neon verse, type-on quote, lower-third bar/pill. |
| Looks / grade (WPF) | `Grade.cs`, `Looks.cs`, `EffectPresets.cs`, `Ocio.cs` | Lumetri-style ColorGrade; 5 preset looks; look effects Soft glow, Film grain, Glow, VHS. **Uses `eq` (GPL-only) in `Looks.cs`, `Toon.cs`, `NodeComp.cs`**: these break on the LGPL Mac ffmpeg. Port to `colorlevels`/`curves`/`huesaturation`/`lutyuv` (fix in the same PR series). |
| Distort / FX (WPF) | `Distort.cs` (Twirl, Wave, Spherize, Mesh, Roll), `VideoFx.cs` (key, toon, comp, looks, grade, warp), `Blend.cs`, `OverlayGen.cs` | Overlay generator for light leak, bokeh, particles, dust, frames, heart/cross stickers, haze, flare. |
| Captions | `CutPro.Core/ViralCaptions.cs` | 6 presets: karaoke-gold, karaoke-pop, keyword-punch, karaoke-box, bounce, outline-viral; keyword emphasis + emoji map. |
| Avalonia desktop | `CutPro.Desktop/MainWindow.axaml.cs` | "Effect Controls" inspector only; no Card Gallery yet. |
| Mobile | `CutPro.Mobile` | "Effects" button exists in the editor tool row (`RootPage.Screens.cs:588`) with no effects engine. Export: iOS `AVAssetExportSession` (`IosExport.cs`), Android Media3 Transformer 1.5.1 with `OverlayEffect`/`BitmapOverlay` for titles and captions (`AndroidExport.cs`). No ffmpeg on device. |
| Mac ffmpeg | `packaging/macos/build-ffmpeg-lgpl.sh` | FFmpeg 9.1, `--disable-gpl`, FreeType + HarfBuzz (drawtext), VideoToolbox, **no libass, no fontconfig** (drawtext needs `fontfile=` paths). Windows WPF uses an external ffmpeg (GPL builds not bundled). |

Mapping rule: each new item whose `existing` field is set replaces the matching old card (same engine on WPF where the old engine looks better, e.g. Bible Page Turn). Keep the old `fx-N` ids as aliases in a `legacyIds` map so favorites/recents survive.

## 3. Research

### 3.1 SonduckFilm Shorts (techniques only, no assets)

Listed with yt-dlp on Jan 2, 2027: **480 Shorts**. The channel is mostly After Effects / Premiere motion-design tutorials (3D text, glass, gradients, carousels, motion tracking) rather than talking-head editing. I read the descriptions of 34 representative Shorts and the auto-transcripts of the 19 that had them. Techniques that transfer to a sermon-Shorts editor:

| # | Technique (example Short) | How SonduckFilm does it | V-Edit implementation | Segmentation / mask? |
|---|---|---|---|---|
| 1 | Camera shake ("Easily Apply Seamless Camera Shake to Anything") | Adjustment layer + Motion Tile, `wiggle(2,50)` on tile centre, mirror edges | fx.shake / fx.impact / an.wiggle: overscan + crop x/y = sum of incommensurate sines | No |
| 2 | Warp zoom ("Capture Attention With Warp Zoom Effects") | Motion Tile + Optics Compensation + Transform scale 25->100 | tr.zoom-through, fx.zoom-punch, optional fx.lens-warp | No |
| 3 | RGB glitch / distortion ("Fast Glitch Effects", "Easy RGB Glitch Effects", "4 Best Glitch Distortion Effects") | Channel offsets, displacement, blocks | tr.glitch-cut, fx.glitch (per-band geq displacement + channel split), fx.rgb-split, an.glitch-in | No |
| 4 | Animated subtitles ("Make Your Videos Engaging with Animated Subtitles") | Captions -> graphics, anchor top-middle, scale 0 -> 110 -> 100 over 2 frames, eased | an.pop (ease-out-back), cap.bold-impact / cap.stacked-pop / cap.one-word | No |
| 5 | Auto subtitles ("Create Automated Subtitles Within Seconds") | Transcribe, create captions, style | Existing Whisper + ViralCaptions; 12 new caption styles | No |
| 6 | Counters ("Create Any Count Up Or Countdown Timer Graphic") | Counter presets: currency, percent, timer, pad zeros | ti.count-up (eased eif), ti.countdown-321, ti.service-countdown (mm:ss) | No |
| 7 | Progress timer ("Create Progress Video Duration Timers") | Bar width keyed to comp duration | ti.progress-bar (overlay x = -W + W*t/LEN) | No |
| 8 | Video inside text ("Place Video Inside Text & Graphics") | Track matte of footage to title | ti.video-in-text (drawtext mask -> alphamerge) | No |
| 9 | Handwritten write-on ("Handwritten Text Stroke Write-On Animation") | Masks per letter + Stroke effect end 0->100%, track matte | ti.write-on: soft left-to-right alpha reveal of a script font (true stroke order is v2) | No |
| 10 | Split screen ("Make the Best Split Screen Edits", "Easy Split Screen Effect") | Scale/crop dominant shot first, stack | fx.split-2 (crop + vstack + gold divider) | No |
| 11 | Glow ("Make the Best Glow Effect") | Two drop shadows (softness 20, 100) + Glow | ti.neon, fx.dream-glow, fx.bloom (screen blend in RGB) | No |
| 12 | Light sweep ("5 Trendy Effects": CC Light Sweep) | Keyframed sweep across layer | an.light-sweep (text only), ov.light-sweep (frame) | No |
| 13 | Cinematic film titles ("Create Cinematic Film Titles") | Font pairing (Anton title, Poppins sub), placement | ti.cinematic-title, Anton + Poppins bundled | No |
| 14 | Speed ramp ("Create Super Smooth Slow Motion With Speed Ramping") | Time remapping with eased ramps | fx.speed-ramp (setpts piecewise), optional minterpolate on desktop | No |
| 15 | Snow / confetti ("Create the Best Snow Effects", "Make New Years Confetti Particles") | Particle plugins | ov.snow, ov.confetti (random field + scroll) | No |
| 16 | Cinematic light ("Make Cinematic Motion Graphics With Light", volumetric light) | Light layers, glows | ov.god-rays, ov.leak-*, tr.light-leak | No |
| 17 | Slice & dice / stretch text ("Slice & Dice Animated Text", "Stretch Letters in Your Titles") | Masked slices, non-uniform scale | tr.slice-h/v (xfade hlslice/vuslice), an.slam (uniform). Non-uniform stretch is v2 (native transform) | No |
| 18 | Morph words / shape and liquid transitions ("Morph Words Into Other Words", "Create Liquid Transitions") | Shape layers, CC Mr. Mercury | Approximated by tr.ink-bleed (xfade distance), tr.wind-*, fx.wave. True liquid morph needs vector shapes: not v1 | No |
| 19 | Seamless transition packs ("100 Free Templates & Transitions") | Motion Duck extension presets | Whip pans x4, zoom through/out, spin blur, punch-in cut, impact shake | No |
| 20 | Motion tracking ("Attach Graphics in Moving Objects") | Point tracker -> null -> parent | Desktop: reuse the existing tracker (`TrackTest.cs`) to drive a title's x/y keyframes. Mobile: v2 (Vision `VNTrackObjectRequest` / ML Kit) | Tracking, not masks |
| 21 | Text behind subject ("Rotobrush Text Behind Complex Objects") | Rotobrush matte | **v2, needs person segmentation**: iOS `VNGeneratePersonSegmentationRequest` (iOS 15+), Android ML Kit Selfie Segmentation, desktop ONNX (MediaPipe selfie segmentation, Apache-2.0) run per frame -> alpha mask -> overlay text between background and person. Feasible on-device at export time (Apple and Google ship these models for video use); measure per-frame cost on iPhone 15 Pro and a mid-range Android before promising live preview | Yes |
| 22 | 3D text, glass, neumorphism, carousels, topographic maps | AE 3D renderer, plugins | Out of scope for a sermon-Shorts editor | n/a |

**The 10 most valuable for Ryan's Shorts** (ranked by how often they appear in viral sermon and faith Shorts and the cost to build):
1. Punch-in zoom on key sentences (fx.punch-hold / fx.zoom-punch): the StoryCut "Punchy Shorts" pattern, 4-25% in, held 2-5 s.
2. Pop and word-by-word captions (an.pop, an.word-by-word, cap.bold-impact): SonduckFilm's 0 -> 110 -> 100% curve.
3. Whip pan transitions (tr.whip-*): the "velocity zoom / whip" trend.
4. Zoom-through warp (tr.zoom-through).
5. RGB glitch cut (tr.glitch-cut, fx.glitch) for hook moments.
6. Camera shake and impact (fx.shake, fx.impact, tr.impact-shake) on emphasis words.
7. Light leaks, light sweep and god rays (tr.light-leak, ov.leak-*, ov.god-rays): fits worship and scripture moments.
8. Counters and the progress bar (ti.count-up, ti.progress-bar): retention devices.
9. Video inside text (ti.video-in-text) for series titles.
10. Speed ramp (fx.speed-ramp) for testimony and baptism moments. (Text behind subject would rank here but needs segmentation: v2.)

### 3.2 Competitor catalogs

Most vendors don't publish exact counts; the table shows what could be sourced, with dates.

| App | Transitions | Text / titles | Effects / filters | Stickers / overlays | Notes and source |
|---|---|---|---|---|---|
| CapCut (mobile, desktop, web) | "Hundreds" built in; categories include Camera (Pull In / Camera In-Out), Glitch, Slide, Blur | Large text-template library (trending, glow, basic) | Effects and filters, some free and some Pro | Large sticker library | Phone app has the most templates, desktop the most control; templates, effects and filters are "some free, some Pro"; auto captions need Pro to export (no-lang.com, 2026; capsapk.com "Trending CapCut Transitions in 2026": velocity/whip zoom is "the single most-used transition", RGB glitch second) |
| VN | Built-in set, premium extras | Text + subtitle tracks | Filters, effects; some premium | Sticker/overlay track | Core editing free without login; "some AI tools and premium effects need a paid plan" (primalvideo.com 2025 guide). No count published |
| InShot | Site names 6 types: Paint, Blur, Shake, 3D Space, Distort, Ripped Paper; paid packs (Power, Glitch) $3.99 each | Text + animations | Effects, AI effects, filters | Stickers | blog.tribute.co, Oct 2026 |
| Premiere (mobile) | "New transitions and effects" added 2026; track mattes and shape masks for transitions | Thousands of Adobe Fonts in app; editable text in templates | Effects collection | YouTube Shorts templates | helpx.adobe.com "What's new in Premiere on mobile" |
| Filmora | Large built-in set + Filmstock store | 3D title presets | Filmstock effects | Claims 15,000,000+ creative assets (marketing) | toolsurf.com 2026 review; filmora.wondershare.net guides |
| Captions | Basic transitions on free | **100+ caption styles on paid plans, 1 on free** | Zoom, AI edits | B-roll | themepatio.com review 2026 |
| Splice | Transitions and filters documented | Text | Filters | n/a | support.spliceapp.com. No count published |

What matters for Shorts (2026): whip/velocity zoom, RGB glitch, punch-in zooms on speech (StoryCut measured calm styles at 1-3 zooms a minute of 4-15% and energetic ones at about 6 a minute of 12-25%), pop/word-by-word captions with keyword colour, light leaks, and beat flashes. For faith and motivational content: scripture cards and lower thirds, gold/warm grades, soft glow, light rays, slow push-ins and letterbox for "cinematic" testimony, countdowns for live services. V-Edit's 196 free items (no paywall) beat InShot and VN's free tiers and match CapCut's free core for Shorts editing; the faith-specific titles (verse card, reference bug, pastor tag, prayer prompt, service countdown) are something none of them ship.

### 3.3 Licensing

- **Fonts (bundle static TTFs; OFL-1.1 unless noted)**, all from Google Fonts upstream (https://github.com/google/fonts): Anton, Bebas Neue, Archivo Black, Poppins (SemiBold, Bold, ExtraBold, Black), Montserrat (Regular, Bold, ExtraBold; static files from https://github.com/JulietaUla/Montserrat), Inter (already bundled), Oswald, Playfair Display, Cinzel, Cormorant Garamond, EB Garamond, Lora, DM Serif Display, Abril Fatface, Great Vibes, Caveat, Righteous, Bangers, Lilita One, Monoton, VT323, Press Start 2P, Space Mono, Noto Sans Symbols 2 (stickers, `●` `➜` `✔` `✘` `✝` `❤`), and **Permanent Marker (Apache-2.0)**. Ship each font's OFL.txt / LICENSE.txt inside the pack and list them in `NOTICE`. Use upstream static instances; don't instance variable fonts ourselves (a generated instance is a Modified Version under the OFL and would need renaming if the font has a Reserved Font Name). CI fails if any font file in a pack lacks a license file whose text matches OFL-1.1 or Apache-2.0.
- **No LUTs, overlays or textures from third parties.** All 22 looks are generated by `luts.py` (§10) and every overlay is procedural (`gradients`, `geq`, `noise`, `drawbox`). If a texture is ever needed, take it only from CC0 sources: ambientCG (https://ambientcg.com/license: "All ambientCG assets are provided under the Creative Commons CC0 1.0 Universal License") or Poly Haven (CC0). Pexels/Pixabay licences are not CC0: don't use them.
- **Sound effects:** out of scope (the 16 existing sounds are synthesised). If ever wanted, CC0-only sources: Freesound with the CC0 filter, Kenney audio packs (CC0), and https://github.com/Robj1925/free-sfx-library (7,863 files, CC0 / public domain / Unlicense; verify each file's licence field).
- SonduckFilm: techniques only. No templates, presets, fonts, or footage from the channel or its paid packs.

## 4. Packs, tags and search

| Pack id | Name | Blurb | Items |
|---|---|---|---|
| sermon-essentials | Sermon Essentials | Sermon titles, pastor tags, countdowns, calls to action, gold flash and warm looks | 25 (5 transition, 13 title, 4 color-look, 1 overlay, 2 sticker) |
| scripture-essentials | Scripture Essentials (extended) | Verse cards, lower thirds, reference bug and page turn (existing pack, extended) | 5 (1 transition, 4 title) |
| shorts-energy | Shorts Energy | Whip pans, zoom punches, glitch cuts, shakes, counters and hooks for retention | 43 (18 transition, 7 title, 12 effect, 1 color-look, 1 overlay, 4 sticker) |
| cinematic | Cinematic | Letterbox, film titles, slow push, teal and gold grades, iris and barn doors | 28 (6 transition, 4 title, 7 effect, 9 color-look, 2 overlay) |
| retro | Retro | VHS, RGB split, glitch, grain, dust, sepia and 70s looks | 19 (3 transition, 6 effect, 5 color-look, 5 overlay) |
| minimal | Minimal | Clean dissolves and wipes, minimal lower thirds, matte and natural looks | 21 (10 transition, 4 title, 3 effect, 3 color-look, 1 overlay) |
| light-film | Light & Film | Procedural light leaks, god rays, bokeh, snow, glow and film burns | 17 (2 transition, 1 title, 3 effect, 11 overlay) |
| motion-text | Motion Text | 26 in, out and loop animations for any title | 26 (26 text-animation) |
| captions-plus | Captions Plus | 12 new caption styles on top of the 6 viral presets | 12 (12 caption-style) |

Existing packs stay (sunday-starter remains the built-in "everything essential" pack; its old cards map to the new ids via `legacyIds`). All new packs are **built in**: their definitions, LUTs and fonts are tiny (22 LUTs at 33^3 are about 21 MB as text; ship them as 17^3 binary float16 for about 60 KB total and up-sample at load, or generate on first run from `lutOps`, which is the recommended path: zero bytes on disk until used). Preview MP4s download on demand (§11.3).

Tags: every item has 2-6 lower-case tags (see catalog). Search matches name, tags, pack name and category label, case- and accent-insensitive, with simple synonyms: whip=swipe=swoosh, leak=light, verse=scripture=bible, title=text, glitch=rgb, zoom=punch, countdown=timer, name=lower third. Ranking: exact name prefix > tag hit > name substring > pack/category. Existing test "baptism water returns nothing" must be updated (ov.confetti is tagged baptism; keep the test with a different nonsense query).

Gallery categories: keep the 5 rail categories and add sub-chips:
- Transitions: Classic, Wipes, Energy (whip, zoom, spin, glitch, flash, shake), Light & film, Cinematic, Gospel.
- Titles: Scripture, Sermon, Lower thirds, Hooks & CTAs, Counters, Cinematic, **Text motion** (the 26 text animations), **Captions** (the 12 caption styles).
- Looks: Color looks (22 LUTs), Look effects (the 31 video effects), Existing LUTs.
- Overlays: Light, Film, Frames, Particles, Stickers.
- Sounds: unchanged.

## 4a. Alignment with V-Effects (.veffect, PR #115)

Ryan approved V-Effects, and its composition format is being built in https://github.com/Ryan-Newman/CutPro/pull/115 (branch `cursor/veffects-core-format-64db`, head 3887172, Jan 2 2027 03:32 EST): `docs/veffects-format.md`, `docs/veffects.schema.json`, `CutPro.Core/VEffects/*`. A `.veffect` is a JSON composition (`format: "veffect/1"`, canvas, controls with `{id}` tokens, layers `video | text | shape | image | adjustment`, reserved `cutout | tracker`) with keyframed transforms, Back/Bounce/Smooth/Custom bezier eases, hold keys, ellipse/rect masks, alpha/luma track mattes, stroke write-on, six blend modes and per-layer motion blur. One **Skia** compositor draws preview and export on Avalonia desktop, iPhone and Android.

**Decision for this library:** V-Effects is the primary engine wherever an item can be expressed in `veffect/1`, because that one file then renders identically on desktop and both phones with no ffmpeg on the device. The ffmpeg templates in §7 stay as (a) the desktop/WPF export path for everything, (b) the reference render the Skia output is compared against in CI, and (c) the only path for items the format can't express yet.

Per-item status (field `veffect.status` in `catalog.json`): native 102, gap 67, partial 15, n/a 12.
- **native**: expressible with MVP features only (text/shape/video layers, transform keys, masks, track mattes, stroke, motion blur). Titles, stickers, most text animations, push/slide/whip/zoom/spin/iris/wipe/dissolve transitions, zoom and shake effects, letterbox/frames. Loops (pulse, float, wiggle, shake) are baked as keys at the project fps until Phase-2 expressions land.
- **partial**: needs one missing feature (listed per item).
- **gap**: needs a per-layer effects stack or a shader layer (color looks, glitch, blur, grain, light leaks, procedural overlays, most "effect" transitions).
- **n/a**: caption styles stay on the ViralCaptions renderer.

Nine sample `.veffect` files generated from this catalog are in `veffects/` next to this spec (ti.sermon-title, ti.pastor-tag, ti.video-in-text, ti.progress-bar, an.pop, tr.dissolve, tr.whip-left, tr.iris-open, fx.zoom-punch). They use MVP features only and pass a structural check (format, layer types); run them through `VEffectIo` + `VEffectSelfTest` once PR #115 merges.

**Format gaps found (don't block; propose as veffect/1 additive keys or veffect/2):**
1. **Transitions / two sources.** The docs only show `source: "clip"`. Library transitions need `"clipA"` / `"clipB"` (A's tail, B's head, canvas.duration = D) and a doc-level `"kind": "transition" | "title" | "effect" | "overlay"` so the timeline knows where it can drop.
2. **Per-layer effects stack.** The `adjustment` layer is currently a fixed gold screen (`VEffectCompositor.DrawAdjustment`). Needed: `"effects": [{"type":"lut","src":"luts/x.cube","amount":0.85}, {"type":"blur","radius":...}, {"type":"rgbSplit","x":...}, {"type":"noise","amount":...}, {"type":"glow"}, {"type":"pixelate"}, {"type":"invert"}, {"type":"sharpen"}, {"type":"lens","k1":...}, {"type":"vignette"}]` on any layer, each param keyframeable. Skia covers these with `SKImageFilter` (blur, colour matrix, displacement) and `SKColorFilter`/`SKRuntimeEffect` (3D LUT as a 2D strip texture).
3. **Shader layer.** `"type": "shader"` with an SkSL `SKRuntimeEffect` source and uniforms (time, resolution, params) for light leaks, grain, dust, snow, confetti, god rays, scanlines, glitch displacement. SkSL runs on every Skia backend, so one shader serves desktop, iOS and Android. Port the geq expressions in §7 1:1.
4. **Text expressions / counters.** Countdowns and count-ups need per-frame text (`"text": "{counter}"` with a `counter` control type {from, to, decimals, pad, prefix, suffix, ease}) or Phase-2 expressions.
5. **Non-uniform scale.** `scale` is one number; mirror, squeeze and stretch need `[sx, sy]`.
6. **Mask rotation / path masks.** Diagonal and clock wipes need rotated rects or the reserved `path`.
7. **Time remap.** Freeze, speed ramp and rewind need the reserved `timeRemap` (Phase 2).
8. **Colour alpha and fonts.** Specify the colour string format (`#RRGGBB` and `#AARRGGBB`; the samples assume AARRGGBB for translucent boxes, matching `VEffectCompositor.Parse`'s `v >> 24` alpha) and that `font` names resolve to the bundled OFL fonts in §3.3 (font fallback for `●➜✔✘✝❤`).
9. **Text box / wrapping.** No max width or line wrap; scripture cards need `"box": {"w": 860, "wrap": true, "lineHeight": 1.25, "align": "left"}`.
10. **Library metadata.** Keep library-only fields (pack, tags, tier, params ranges, preview) in the pack's `effects.json` (§5) and point to the doc with `"engine": {"veffect": "tr.whip-left.veffect", "ffmpeg": "..."}`. Unknown-key tolerance in `veffect/1` means this needs no format change. Controls need `min/max/step` for the parameter sheet (today: id, type, default, label).

## 5. Data format (per-pack JSON, premium-ready)

Each pack is a folder (built in: `CutPro.Core/Effects/Packs/<pack-id>/`, embedded resource; downloaded: `packs/<id>-<version>.zip` on the releases blob) containing:

~~~
pack.json            PackManifest (existing class) + "schema": "vedit.pack/2", "version": "1.0.0", "minAppVersion": "1.1.0"
effects.json         the items (schema below)
fonts/*.ttf + fonts/LICENSES/*.txt
luts/*.cube          optional; looks may instead carry "lutOps" and be generated on first use
previews/<id>.mp4    optional 2 s loop, 360x640 H.264 (~60-120 KB); previews/<id>.jpg poster
~~~

`effects.json` schema ("vedit.effects/1"):

~~~json
{
  "schema": "vedit.effects/1",
  "packId": "shorts-energy",
  "items": [
    {
      "id": "tr.whip-left",                 // globally unique, stable forever; namespaces tr. ti. an. cap. fx. lk. ov. st.
      "name": "Whip Pan Left",
      "category": "transition",            // transition | title | text-animation | caption-style | effect | color-look | overlay | sticker
      "sub": "Energy",                      // gallery chip
      "tags": ["whip","fast","trending"],
      "tier": "Free",                       // Free | Premium (reserved; entitlement check only, no code change)
      "durationDefault": 0.35,              // seconds; null = whole clip / until removed
      "inputs": 2,                          // 1 = applied to a clip, 2 = needs clip A and B (transitions, split screen)
      "overlap": true,                      // transitions: true = A and B overlap by D; false = cut-based (mobile-friendly)
      "params": [
        {"key":"D","label":"Duration","type":"seconds","min":0.15,"max":1,"default":0.35,"step":0.01},
        {"key":"blur","label":"Blur","type":"number","min":4,"max":80,"default":36,"unit":"px"}
      ],
      "texts": [ {"slot":"TF1","label":"Title","default":"PEACE, BE STILL","maxLines":1} ],   // titles only
      "fonts": { "FONT": "Anton", "FONT2": "Montserrat-Bold" },                              // defaults; user may change
      "engine": {
        "ffmpeg": "[0:v][1:v]xfade=transition=slideleft:duration=$[D]:offset=$[OFF],avgblur=...",
        "mobile": { "tier": "M1", "recipe": "slide+directional-blur", "cutBased": false }
      },
      "lutOps": null,                        // color looks: list of ops (§10) when no .cube is shipped
      "preview": { "mp4": "previews/tr.whip-left.mp4", "poster": "previews/tr.whip-left.jpg" },
      "legacyIds": ["fx-5"],
      "license": { "spdx": "LicenseRef-VEdit-App", "monetizedUse": true, "resale": false }
    }
  ]
}
~~~

Param types: `number`, `seconds`, `color` (#RRGGBB, engine converts to `0xRRGGBB` and for YUV constants computes BT.709 limited-range Y/Cb/Cr), `text`, `font` (family from the bundled list), `enum` (with `options`), `bool`. The UI builds the parameter sheet from this list only: no per-item UI code.

C# mapping: add `EffectsEngine.Template`; `EffectsItem.EngineId = "tpl:" + id`; new `EffectDef` class mirrors the JSON; `EffectsCatalog.BuiltIn` = legacy items (mapped) + all `effects.json` items from built-in and installed packs. `PackManifest` gains nullable `Version`, `MinAppVersion`, `Schema` (all optional, so the existing `catalog.json` still parses; the current round-trip self-check keeps passing). Adding a premium pack later = upload `pack.json` + `effects.json` + assets and add it to `catalog.json` with `"tier":"Premium"`; the only code needed then is the entitlement check (decision deferred by Ryan).

## 6. Render engine (desktop: WPF and Avalonia, both through ffmpeg)

One shared class in `CutPro.Core/Effects/EffectTemplate.cs` (used by WPF `Exporter`/`Preview` and Avalonia `DesktopExport`):

1. **Tokens.** Templates use `$[NAME]` (never dollar-brace, and never `%{}`, which drawtext reserves). Substitution is one regex pass; unknown tokens are a hard error. Reserved tokens:

| Token | Meaning |
|---|---|
| `W`, `H`, `FPS` | output size and frame rate (1080x1920 / 30 by default) |
| `W2 H2 W3 H3 W4 H4` | integer W/2... (ffmpeg size options don't take expressions) |
| `AT`, `LEN` | item start on the clip and on-screen length (titles, stickers, windowed effects) |
| `HL` | LEN/2 (fade `d`/`st` options are durations, not expressions) |
| `D`, `OFF`, `HD`, `D4`, `D6` | transition duration, offset = A.duration - D, D/2, 0.4D, 0.6D |
| `fin`, `fout`, `FOUTST` | title fade in/out and LEN - fout |
| `FONT`, `FONT2`, `SYMFONT` | absolute font file paths (no fontconfig in the LGPL build) |
| `TF1`, `TF2` | UTF-8 temp files holding the user's text (drawtext `textfile=` + `expansion=none` avoids all escaping bugs with `: ' , % \`) |
| `LUTDIR` | folder with generated .cube files |
| `LS` | round(H*0.012) line spacing in px (drawtext `line_spacing` is an int) |
| any param key | the user's value (colours as `0xRRGGBB`) |

2. **Graph shape.** Inputs `[0:v]` (clip or A) and `[1:v]` (B or second clip); output label `[v]`. Titles/stickers/text animations build an RGBA layer `color=c=black@0:s=WxH:r=FPS:d=LEN,format=rgba,...` whose local `t` starts at 0, fade it with `fade=...:alpha=1`, then `setpts=PTS+AT/TB` and `overlay=eof_action=pass`.
3. **Segment rendering.** Never run an effect graph over a whole sermon. The exporter splits each clip into [head][body][tail]; transitions render only A's last D seconds + B's first D seconds; windowed effects render only [AT, AT+LEN] (+1 frame). Segments are encoded with the same codec settings and joined with the concat demuxer (stream copy when GOP-aligned, otherwise re-encode only the joined segment). This is what keeps geq-based items cheap.
4. **Rules learned while validating (enforce with unit tests/lint):**
   - `drawbox`/`drawgrid` on an RGBA layer must use `replace=1`, otherwise the box never gets alpha and is invisible.
   - Screen/lighten blends must run in `gbrp`; blending in YUV shifts chroma (glow turned magenta).
   - Don't use `st()`/`ld()` in `xfade` custom expressions: slices run on several threads sharing the registers and produced banding. Inline constants.
   - xfade `P` runs from 1 (all A) to 0 (all B).
   - Both xfade inputs need identical time bases: add `settb=AVTB` to both branches when one side went through `zoompan`.
   - `zoompan` drops alpha: don't use it on text layers; animate `fontsize` (evaluated per frame in FFmpeg 7+) instead.
   - `reverse` must be followed by `setpts=N/FPS/TB`.
   - For custom xfade expressions that read `a0(X,Y)` or depend on Y, convert inputs to `yuv444p` first (chroma planes are half size in 4:2:0).
   - drawtext can't wrap: the engine wraps text with FreeType metrics (SkiaSharp `SKFont.MeasureText` on all platforms) to the item's box width and writes line breaks into TF1. Big single words auto-shrink so text width <= 0.9 W. "Wide" tracking = insert U+2009 between glyphs.
   - `%{eif}` expressions: escape `:` as `\:` and `,` as `\,` inside the text option.
5. **Forbidden filters** (GPL-only, libass or absent from the bundled build): `eq, boxblur, perspective, frei0r, subtitles, ass, hqdn3d, smartblur, zscale, delogo, colormatrix, super2xsai, stereo3d, pp, spp, uspp, fspp, pp7, mpdecimate, owdenoise, sab, cover_rect, find_rect, vaguedenoiser, signature, tinterlace, pullup, phase, repeatfields, mptestsrc, lensfun, vidstabdetect, vidstabtransform, ocr, interlace, kerndeint, mcdeint, nnedi, w3fdif, qp`. CI lint rejects any template that uses them (see `validate.py` `FORBIDDEN`).
6. **Filters used by the catalog (43, all present in the bundled LGPL FFmpeg 9.1):** avgblur, blend, chromashift, color, colorchannelmixer, colortemperature, crop, drawbox, drawgrid, drawtext, edgedetect, fade, fps, gblur, geq, gradients, hflip, hstack, lagfun, lenscorrection, loop, lut3d, lutyuv, maskedmerge, negate, noise, nullsrc, overlay, reverse, rgbashift, rotate, scale, scroll, setpts, settb, split, tmix, trim, unsharp, vignette, xfade, zoompan (+ vstack, alphamerge for the 2 items added last).
7. **Stacking order** per clip: speed/time effects -> transforms (zoom/shake) -> video effects -> color look -> overlays -> titles and stickers -> captions (always on top). Transitions apply after per-clip stacks.

## 7. Full catalog

Conventions for every entry: **Params** lists key [min-max, default unit]. The ffmpeg template is exact and was rendered by `validate.py`; `t` is clip time in effects, layer-local time in titles and text animations. **Mobile** = M1 (ships with the first mobile release), M2 (later; the mobile gallery hides it). **Replaces** = the existing card or engine it supersedes. Text animations are modifiers: the template shows the animation on a bare title; in the app they apply to the main drawtext of any title (the engine swaps the title's `x/y/alpha/fontsize` expressions or wraps its layer).

### 7.1 Transitions: 45 items

#### tr.dissolve: Cross Dissolve

- Pack: minimal · Tags: classic, soft · Default duration: 0.6 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- Replaces: Cross Dissolve

~~~
[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.dip-black: Dip to Black

- Pack: sermon-essentials · Tags: classic, calm · Default duration: 0.8 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.8 s]
- Replaces: Dip to Black

~~~
[0:v][1:v]xfade=transition=fadeblack:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.dip-white: Dip to White

- Pack: sermon-essentials · Tags: classic, heaven, light · Default duration: 0.6 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- Replaces: Dip to White

~~~
[0:v][1:v]xfade=transition=fadewhite:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.fade-gray: Fade Through Gray

- Pack: minimal · Tags: soft, mono · Default duration: 0.8 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.8 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fadegrays:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.fade-fast: Quick Fade

- Pack: minimal · Tags: fast, clean · Default duration: 0.35 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.35 s]

~~~
[0:v][1:v]xfade=transition=fadefast:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.ink-bleed: Ink Bleed

- Pack: cinematic · Tags: organic, dream · Default duration: 0.8 s · Mobile: M2 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.8 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=distance:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.wipe-left: Wipe Left

- Pack: minimal · Tags: wipe · Default duration: 0.5 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.5 s]
- Replaces: Wipe Left

~~~
[0:v][1:v]xfade=transition=wipeleft:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.wipe-up: Wipe Up

- Pack: minimal · Tags: wipe · Default duration: 0.5 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.5 s]
- Replaces: Wipe Up

~~~
[0:v][1:v]xfade=transition=wipeup:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.soft-wipe-left: Soft Wipe Left

- Pack: minimal · Tags: wipe, soft · Default duration: 0.6 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]

~~~
[0:v][1:v]xfade=transition=smoothleft:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.soft-wipe-up: Soft Wipe Up

- Pack: minimal · Tags: wipe, soft · Default duration: 0.6 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]

~~~
[0:v][1:v]xfade=transition=smoothup:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.diag-tl: Diagonal Wipe

- Pack: minimal · Tags: wipe · Default duration: 0.6 s · Mobile: M1 · V-Effects: partial · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- Replaces: Diagonal Wipe
- V-Effects gap: rect masks can't rotate: needs mask rotation or pen-path masks (path is reserved)

~~~
[0:v][1:v]xfade=transition=diagtl:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.radial: Radial Sweep

- Pack: sermon-essentials · Tags: clock, reveal · Default duration: 0.7 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.7 s]
- Replaces: Clock Wipe
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=radial:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.iris-open: Iris Open

- Pack: sermon-essentials · Tags: iris, reveal · Default duration: 0.7 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.7 s]
- Replaces: Iris Round

~~~
[0:v][1:v]xfade=transition=circleopen:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.iris-close: Iris Close

- Pack: cinematic · Tags: iris, ending · Default duration: 0.7 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.7 s]

~~~
[0:v][1:v]xfade=transition=circleclose:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.barn-open: Barn Doors

- Pack: cinematic · Tags: doors, reveal · Default duration: 0.7 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.7 s]
- Replaces: Barn Doors

~~~
[0:v][1:v]xfade=transition=horzopen:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.split-open: Split Open

- Pack: cinematic · Tags: doors, reveal · Default duration: 0.7 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.7 s]

~~~
[0:v][1:v]xfade=transition=vertopen:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.slice-h: Slice Left

- Pack: shorts-energy · Tags: slice, energy · Default duration: 0.5 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.1-2.5, 0.5 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=hlslice:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.slice-v: Slice Up

- Pack: shorts-energy · Tags: slice, energy · Default duration: 0.5 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.1-2.5, 0.5 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=vuslice:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.wind-left: Wind Left

- Pack: shorts-energy · Tags: wind, energy · Default duration: 0.6 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=hlwind:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.wind-up: Wind Up

- Pack: shorts-energy · Tags: wind, energy · Default duration: 0.6 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=vuwind:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.cover-up: Card Cover Up

- Pack: shorts-energy · Tags: card, swipe · Default duration: 0.45 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.45 s]

~~~
[0:v][1:v]xfade=transition=coverup:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.reveal-down: Card Reveal Down

- Pack: minimal · Tags: card, swipe · Default duration: 0.45 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.45 s]

~~~
[0:v][1:v]xfade=transition=revealdown:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.squeeze: Squeeze

- Pack: shorts-energy · Tags: squeeze, fun · Default duration: 0.5 s · Mobile: M2 · V-Effects: partial · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.5 s]
- V-Effects gap: needs non-uniform scale

~~~
[0:v][1:v]xfade=transition=squeezeh:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.pixelize: Pixelize

- Pack: retro · Tags: pixel, retro, glitch · Default duration: 0.6 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.6 s]
- Replaces: Pixel Wipe
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=pixelize:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.cover-left: Card Cover Left

- Pack: shorts-energy · Tags: card, swipe · Default duration: 0.45 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.45 s]

~~~
[0:v][1:v]xfade=transition=coverleft:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.hblur: Motion Smear

- Pack: shorts-energy · Tags: blur, whip · Default duration: 0.5 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.1-2.5, 0.5 s]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=hblur:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.whip-left: Whip Pan Left

- Pack: shorts-energy · Tags: whip, fast, trending · Default duration: 0.35 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.15-1, 0.35 s]; blur [4-80, 36 px]
- Replaces: Push Left

~~~
[0:v][1:v]xfade=transition=slideleft:duration=$[D]:offset=$[OFF],avgblur=sizeX=$[blur]:sizeY=1:enable='between(t,$[OFF]+$[D]*0.15,$[OFF]+$[D]*0.85)'[v]
~~~

#### tr.whip-right: Whip Pan Right

- Pack: shorts-energy · Tags: whip, fast, trending · Default duration: 0.35 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.15-1, 0.35 s]; blur [4-80, 36 px]

~~~
[0:v][1:v]xfade=transition=slideright:duration=$[D]:offset=$[OFF],avgblur=sizeX=$[blur]:sizeY=1:enable='between(t,$[OFF]+$[D]*0.15,$[OFF]+$[D]*0.85)'[v]
~~~

#### tr.whip-up: Whip Pan Up

- Pack: shorts-energy · Tags: whip, fast, trending · Default duration: 0.35 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.15-1, 0.35 s]; blur [4-80, 36 px]

~~~
[0:v][1:v]xfade=transition=slideup:duration=$[D]:offset=$[OFF],avgblur=sizeX=1:sizeY=$[blur]:enable='between(t,$[OFF]+$[D]*0.15,$[OFF]+$[D]*0.85)'[v]
~~~

#### tr.whip-down: Whip Pan Down

- Pack: shorts-energy · Tags: whip, fast, trending · Default duration: 0.35 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.15-1, 0.35 s]; blur [4-80, 36 px]

~~~
[0:v][1:v]xfade=transition=slidedown:duration=$[D]:offset=$[OFF],avgblur=sizeX=1:sizeY=$[blur]:enable='between(t,$[OFF]+$[D]*0.15,$[OFF]+$[D]*0.85)'[v]
~~~

#### tr.zoom-through: Zoom Through

- Pack: shorts-energy · Tags: zoom, warp, trending, fast · Default duration: 0.45 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.2-1.2, 0.45 s]; amt [0.2-2, 0.8 x]; blur [0.5-30, 8 px]
- Replaces: Cross Zoom

~~~
[0:v]zoompan=z='1+$[amt]*max(0,it-$[OFF])/$[D]':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],gblur=sigma=$[blur]:enable='gte(t,$[OFF]+$[D]*0.4)'[a1];[1:v]zoompan=z='1+$[amt]*max(0,1-it/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],gblur=sigma=$[blur]:enable='lt(t,$[D]*0.6)'[b1];[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.zoom-out-through: Zoom Out Through

- Pack: shorts-energy · Tags: zoom, pull · Default duration: 0.5 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.2-1.2, 0.5 s]
- Note: zoompan cannot zoom below 1x, so clips are pre-scaled 1.6x; A runs 1.6->1 (appears to pull out), B runs 1->1.6.

~~~
[0:v]scale=iw*1.6:ih*1.6,zoompan=z='1.6-0.6*min(1,max(0,it-$[OFF])/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][a1];[1:v]scale=iw*1.6:ih*1.6,zoompan=z='1+0.6*min(1,it/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][b1];[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.spin: Spin Blur

- Pack: shorts-energy · Tags: spin, energy · Default duration: 0.45 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.2-1, 0.45 s]; deg [30-360, 180 deg]; blur [0.5-30, 10 px]
- Replaces: Spin In

~~~
[0:v]scale=iw*1.5:ih*1.5,rotate='$[deg]*PI/180*pow(max(0,t-$[OFF])/$[D],2)':ow=$[W]:oh=$[H]:c=black,gblur=sigma=$[blur]:enable='gte(t,$[OFF]+$[D]*0.3)'[a1];[1:v]scale=iw*1.5:ih*1.5,rotate='-$[deg]*PI/180*pow(max(0,1-t/$[D]),2)':ow=$[W]:oh=$[H]:c=black,gblur=sigma=$[blur]:enable='lt(t,$[D]*0.7)'[b1];[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.glitch-cut: RGB Glitch Cut

- Pack: retro · Tags: glitch, rgb, trending, tech · Default duration: 0.25 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.1-0.8, 0.25 s]; shift [0-120, 48 px]; split [0-40, 12 px]; band [8-120, 36 px]
- Replaces: Block Glitch
- Note: geq runs only inside the enable window; production trims the graph to the transition segment.
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],format=gbrp,geq=r='r(X+if(lt(mod(floor(Y/$[band])+floor(T*23),5),1),$[shift]*sin(T*70),0)+$[split],Y)':g='g(X+if(lt(mod(floor(Y/$[band])+floor(T*23),5),1),$[shift]*sin(T*70),0),Y)':b='b(X+if(lt(mod(floor(Y/$[band])+floor(T*23),5),1),$[shift]*sin(T*70),0)-$[split],Y)':enable='between(t,$[OFF]-0.1,$[OFF]+$[D]+0.1)',format=yuv420p[v]
~~~

#### tr.flash-white: Flash Cut

- Pack: shorts-energy · Tags: flash, beat, trending · Default duration: 0.25 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.1-0.8, 0.25 s]
- Note: No st()/ld() in xfade expressions: xfade evaluates slices on several threads that share the variable registers (caused banding in testing). xfade P runs 1 -> 0 (verified: 10% in, output is 27 dB PSNR to A vs 7.6 dB to B).

~~~
[0:v][1:v]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(P,0.5),A,B)*abs(2*P-1)+if(eq(PLANE,0),235,128)*(1-abs(2*P-1))'[v]
~~~

#### tr.dip-gold: Gold Flash

- Pack: sermon-essentials · Tags: gold, worship, brand · Default duration: 0.5 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.2-1.5, 0.5 s]
- Note: 191/71/150 = #F0D05A in limited-range BT.709 YUV (engine computes it from the accent colour).

~~~
[0:v][1:v]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(P,0.5),A*(2*P-1)+if(eq(PLANE,0),191,if(eq(PLANE,1),71,150))*(2-2*P),B*(1-2*P)+if(eq(PLANE,0),191,if(eq(PLANE,1),71,150))*(2*P))'[v]
~~~

#### tr.light-leak: Light Leak Burn

- Pack: light-film · Tags: light leak, warm, film, worship · Default duration: 1.0 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap) · SonduckFilm technique
- Params: D [0.4-2.5, 1.0 s]; speed [0.005-0.05, 0.02]; seed [1-99, 7]
- Replaces: Light Leak
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF][x];gradients=s=$[W]x$[H]:c0=0xFFD08A@0.95:c1=0xFF6A1A@0.6:c2=black@0:nb_colors=3:type=radial:speed=$[speed]:seed=$[seed]:d=$[D]:r=$[FPS],fade=t=in:st=0:d=$[HD]:alpha=1,fade=t=out:st=$[HD]:d=$[HD]:alpha=1,setpts=PTS+$[OFF]/TB[lk];[x][lk]overlay=eof_action=pass:format=auto[v]
~~~

#### tr.film-burn: Film Burn

- Pack: light-film · Tags: film, burn, retro · Default duration: 0.9 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.4-2, 0.9 s]; seed [1-99, 3]
- Replaces: Film Burn
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fadewhite:duration=$[D]:offset=$[OFF][x];gradients=s=$[W]x$[H]:c0=0xFFF2C0@1:c1=0xE85A20@0.9:c2=0x5A0A00@0:nb_colors=3:type=radial:x0=$[W4]:y0=$[H2]:x1=$[W]:y1=$[H]:speed=0.04:seed=$[seed]:d=$[D]:r=$[FPS],colorchannelmixer=aa=0.85,fade=t=in:st=0:d=$[D4]:alpha=1,fade=t=out:st=$[D6]:d=$[D4]:alpha=1,setpts=PTS+$[OFF]/TB[lk];[x][lk]overlay=eof_action=pass:format=auto[v]
~~~

#### tr.impact-shake: Impact Shake

- Pack: shorts-energy · Tags: shake, impact, beat · Default duration: 0.1 s · Mobile: M1 · V-Effects: native · Inputs: 2 (cut-based) · SonduckFilm technique
- Params: D [0.04-0.3, 0.1 s]; amp [4-60, 24 px]; decay [2-20, 7]
- Replaces: Shake Cut
- Note: Cut-based: only B is processed, so mobile can implement it as an in-effect on B after a hard cut.

~~~
[1:v]scale=iw*1.08:ih*1.08,crop=$[W]:$[H]:x='(iw-ow)/2+$[amp]*sin(t*83)*exp(-t*$[decay])':y='(ih-oh)/2+$[amp]*cos(t*67)*exp(-t*$[decay])'[b1];[0:v][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.punch-cut: Punch-In Cut

- Pack: shorts-energy · Tags: zoom, punch, beat, trending · Default duration: 0.08 s · Mobile: M1 · V-Effects: native · Inputs: 2 (cut-based)
- Params: D [0.04-0.3, 0.08 s]; amt [0.05-0.6, 0.25 x]; decay [2-20, 8]
- Replaces: Zoom Punch

~~~
[0:v]settb=AVTB[a1];[1:v]zoompan=z='1+$[amt]*exp(-it*$[decay])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],settb=AVTB[b1];[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]
~~~

#### tr.luma-reveal: Light Through

- Pack: cinematic · Tags: luma, light, cinematic · Default duration: 1.0 s · Mobile: M2 · V-Effects: partial · Inputs: 2 (overlap)
- Params: D [0.4-2.5, 1.0 s]
- Note: Brightest parts of A give way to B first. Inputs forced to yuv444p so a0(X,Y) lines up on every plane.
- V-Effects gap: trackMatte mode luma exists, but the threshold must animate: needs matte levels/threshold

~~~
[0:v]format=yuv444p[a4];[1:v]format=yuv444p[b4];[a4][b4]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(a0(X,Y)/255,P),B,A)',format=yuv420p[v]
~~~

#### tr.blinds: Blinds

- Pack: minimal · Tags: blinds, stripes · Default duration: 0.6 s · Mobile: M1 · V-Effects: native · Inputs: 2 (overlap)
- Params: D [0.2-1.5, 0.6 s]; band [8-160, 48 px]
- Replaces: Venetian Blinds

~~~
[0:v]format=yuv444p[a4];[1:v]format=yuv444p[b4];[a4][b4]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(lt(mod(Y,$[band])/$[band],1-P),B,A)',format=yuv420p[v]
~~~

#### tr.blur-dissolve: Blur Dissolve

- Pack: cinematic · Tags: blur, soft, dream · Default duration: 0.7 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.2-2, 0.7 s]; blur [2-40, 16 px]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],gblur=sigma=$[blur]/2:enable='between(t,$[OFF],$[OFF]+$[D]/3)',gblur=sigma=$[blur]:enable='between(t,$[OFF]+$[D]/3,$[OFF]+2*$[D]/3)',gblur=sigma=$[blur]/2:enable='between(t,$[OFF]+2*$[D]/3,$[OFF]+$[D])'[v]
~~~

#### tr.chroma-dissolve: Chromatic Dissolve

- Pack: retro · Tags: rgb, chromatic · Default duration: 0.5 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.2-1.5, 0.5 s]; split [2-40, 14 px]
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],rgbashift=rh=-$[split]:bh=$[split]:enable='between(t,$[OFF],$[OFF]+$[D])'[v]
~~~

#### tr.page-turn: Page Turn

- Pack: scripture-essentials · Tags: page, bible, scripture · Default duration: 1.0 s · Mobile: M1 · V-Effects: gap · Inputs: 2 (overlap)
- Params: D [0.4-2, 1.0 s]
- Replaces: Bible Page Turn
- Note: WPF keeps its existing parchment page engine; Avalonia/Mac use revealleft; iOS uses CIPageCurlTransition.
- V-Effects gap: needs per-layer effects (blur, pixelate, displacement, channel shift) or a shader layer

~~~
[0:v][1:v]xfade=transition=revealleft:duration=$[D]:offset=$[OFF][v]
~~~

### 7.2 Titles: 33 items

#### ti.sermon-title: Sermon Title Card

- Pack: sermon-essentials · Tags: sermon, title, card · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: PEACE, BE STILL / PART 2  THE STORM

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih:color=black@0.45:t=fill:replace=1,drawbox=x=iw*0.2:y=ih*0.43:w=iw*0.6:h=4:color=$[color]:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.075:x=(w-tw)/2:y=h*0.45,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.03:x=(w-tw)/2:y=h*0.55,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.sermon-title-lower: Sermon Title, Lower

- Pack: sermon-essentials · Tags: sermon, lower third · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: PEACE, BE STILL / Mark 4:35-41

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=ih*0.58:w=iw:h=ih*0.15:color=black@0.55:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.055:x=w*0.07:y=h*0.595,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.026:x=w*0.07:y=h*0.67,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.series-bumper: Series Bumper

- Pack: sermon-essentials · Tags: series, bumper, intro · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); din [0.1-1.5, 0.6 s]
- Preview text: THE STORM / A SERMON SERIES

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.85:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.09:x=(w-tw)/2:y='h*0.42+h*0.03*(1-(1-pow(1-min(1,t/$[din]),3)))',drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.028:x=(w-tw)/2:y=h*0.54,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.point-title: Point Title

- Pack: sermon-essentials · Tags: point, outline, sermon · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: POINT 2 / Your boat is not too small

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.12:x=w*0.08:y=h*0.30:borderw=4:bordercolor=black@0.6,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.04:x=w*0.08:y=h*0.43:borderw=2:bordercolor=black@0.6,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.verse-card: Scripture Verse Card

- Pack: scripture-essentials · Tags: scripture, verse, kjv · Default duration: 6 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 6 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Scripture card
- Preview text: And he arose, and rebuked the wind, and said unto the sea, Peace, be still. And the wind ceased, and there was a great calm. / MARK 4:39 KJV
- Note: Engine pre-wraps the verse to 0.78*W using FreeType metrics of the same font (max 7 lines) into TF1; reference goes in TF2.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.06:y=ih*0.30:w=iw*0.88:h=ih*0.36:color=0x0B0B0B@0.72:t=fill:replace=1,drawbox=x=iw*0.06:y=ih*0.30:w=6:h=ih*0.36:color=$[color]:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0xF5EBD7:fontsize=h*0.032:line_spacing=$[LS]:x=w*0.11:y=h*0.33,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.026:x=w*0.11:y=h*0.60,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.verse-full: Scripture Full Screen

- Pack: scripture-essentials · Tags: scripture, verse, full · Default duration: 7 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 7 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Scripture full screen
- Preview text: And he arose, and rebuked the wind, and said unto the sea, Peace, be still. / MARK 4:39 KJV

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.8:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0xF5EBD7:fontsize=h*0.04:line_spacing=$[LS]:x=(w-tw)/2:y=(h-th)/2,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.028:x=(w-tw)/2:y=h*0.72,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.verse-lower: Scripture Lower Third

- Pack: scripture-essentials · Tags: scripture, lower third · Default duration: 6 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 6 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Verse lower third
- Preview text: And the wind ceased, and there was a great calm. / MARK 4:39 KJV

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.05:y=ih*0.56:w=iw*0.9:h=ih*0.17:color=0x0B0B0B@0.7:t=fill:replace=1,drawbox=x=iw*0.05:y=ih*0.56:w=iw*0.9:h=3:color=$[color]:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.024:line_spacing=$[LS]:x=w*0.08:y=h*0.575,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.022:x=w*0.08:y=h*0.695,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.reference-bug: Reference Bug

- Pack: scripture-essentials · Tags: scripture, reference, corner · Default duration: 5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Reference bug
- Preview text: MARK 4:39

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.05:y=ih*0.06:w=iw*0.34:h=ih*0.045:color=$[color]@0.95:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0x0B0B0B:fontsize=h*0.024:x=w*0.07:y=h*0.071,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.pastor-tag: Pastor Name Tag

- Pack: sermon-essentials · Tags: name, pastor, lower third · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Lower third — bar
- Preview text: Ryan Newman / Brother Newman  Evangelist

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.06:y=ih*0.62:w=8:h=ih*0.085:color=$[color]:t=fill:replace=1,drawbox=x=iw*0.06+8:y=ih*0.62:w=iw*0.66:h=ih*0.085:color=0x0B0B0B@0.75:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.03:x=w*0.1:y=h*0.628,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.02:x=w*0.1:y=h*0.668,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.name-minimal: Name, Minimal Line

- Pack: minimal · Tags: name, minimal, lower third · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Preview text: Ryan Newman / Evangelist

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.08:y=ih*0.685:w=iw*0.25:h=2:color=white@0.9:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.028:x=w*0.08:y=h*0.64,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.018:x=w*0.08:y=h*0.695,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.location-tag: Location Tag

- Pack: minimal · Tags: location, place, corner · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Replaces: Location tag
- Preview text: Huntersville, NC

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.06:y=ih*0.08:w=iw*0.5:h=ih*0.045:color=black@0.55:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.022:x=w*0.09:y=h*0.092,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.hook-headline: Hook Headline

- Pack: shorts-energy · Tags: hook, headline, top · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: WATCH TILL THE END

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.055:x=(w-tw)/2:y=h*0.12:borderw=6:bordercolor=black,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.question-hook: Question Hook

- Pack: shorts-energy · Tags: hook, question, box · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Preview text: Is He still in the boat?

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.07:y=ih*0.1:w=iw*0.86:h=ih*0.11:color=white@0.95:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0x0B0B0B:fontsize=h*0.036:x=(w-tw)/2:y=h*0.135,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.big-word: Big Word Punch

- Pack: shorts-energy · Tags: punch, word, emphasis, trending · Default duration: 1.2 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 1.2 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); din [0.05-0.6, 0.22 s]
- Preview text: PEACE

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize='h*0.14*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x=(w-tw)/2:y=(h-th)/2:borderw=8:bordercolor=black,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.countdown-321: Countdown 3-2-1

- Pack: shorts-energy · Tags: countdown, timer · Default duration: 3 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- V-Effects gap: needs text expressions (or generator bakes one text layer per second with in/out points)

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':text='%{eif\:ceil($[LEN]-t)\:d}':fontcolor=$[color]:fontsize=h*0.22:x=(w-tw)/2:y=(h-th)/2:borderw=8:bordercolor=black,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.service-countdown: Service Countdown

- Pack: sermon-essentials · Tags: countdown, service, live · Default duration: 10 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 10 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text:  / SERVICE STARTS SOON
- Note: LEN up to 3600 s for pre-service loops; mm:ss zero-padded.
- V-Effects gap: same as countdown; baking 3600 layers is not acceptable, so needs text expressions

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.6:t=fill:replace=1,drawtext=fontfile='$[FONT]':text='%{eif\:floor(($[LEN]-t)/60)\:d\:2}\:%{eif\:mod(floor($[LEN]-t),60)\:d\:2}':fontcolor=white:fontsize=h*0.11:x=(w-tw)/2:y=(h-th)/2,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.03:x=(w-tw)/2:y=h*0.62,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.count-up: Count-Up Number

- Pack: shorts-energy · Tags: counter, stats, number · Default duration: 3 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); target [1-1000000, 1000]; suffix (text, default +); din [0.3-5, 1.6 s]
- Preview text:  / SOULS SAVED THIS YEAR
- Note: Commas inside %{eif} must be escaped as \, because drawtext splits expansion arguments on commas... verified in CI.
- V-Effects gap: number must change per frame: needs a 'counter' control or Phase-2 text expressions

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':text='%{eif\:$[target]*(1-pow(1-min(1\,t/$[din])\,3))\:d}$[suffix]':fontcolor=$[color]:fontsize=h*0.12:x=(w-tw)/2:y=h*0.35:borderw=6:bordercolor=black,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.03:x=(w-tw)/2:y=h*0.5,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.progress-bar: Progress Bar Timer

- Pack: shorts-energy · Tags: progress, timer, retention · Default duration: clip length · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0 s]; LEN [1-180, 3 s]; bar [4-30, 10 px]; color (color, default #F0D05A)
- Note: Default LEN = clip length. Sits at the TOP edge: the bottom edge is covered by the platforms' own scrubber.

~~~
color=c=$[color]:s=$[W]x$[bar]:r=$[FPS]:d=$[LEN][pb];[0:v][pb]overlay=x='-W+W*min(1,(t-$[AT])/$[LEN])':y=0:eof_action=pass[v]
~~~

#### ti.cta-subscribe: Subscribe Call to Action

- Pack: sermon-essentials · Tags: cta, subscribe, end · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Preview text: SUBSCRIBE FOR MORE

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.2:y=ih*0.68:w=iw*0.6:h=ih*0.065:color=0xCC0000@0.95:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.03:x=(w-tw)/2:y=h*0.695,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.end-card: Follow End Card

- Pack: sermon-essentials · Tags: cta, end card, follow · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Series end card
- Preview text: FOLLOW FOR MORE / @brother_newman

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.88:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.05:x=(w-tw)/2:y=h*0.4,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.028:x=(w-tw)/2:y=h*0.5,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.quote-card: Quote Card

- Pack: minimal · Tags: quote, pull quote · Default duration: 5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Replaces: Quote card
- Preview text: Peace is the presence of the One who speaks to the storm. / BROTHER NEWMAN

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':text='“':fontcolor=$[color]:fontsize=h*0.12:x=w*0.08:y=h*0.26,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.036:line_spacing=$[LS]:x=w*0.1:y=h*0.36:shadowx=2:shadowy=2:shadowcolor=black@0.7,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=$[color]:fontsize=h*0.024:x=w*0.1:y=h*0.6,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.chapter: Chapter Marker

- Pack: cinematic · Tags: chapter, section · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: 01  THE STORM / Mark 4:37

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.05:x=w*0.08:y=h*0.42,drawbox=x=iw*0.08:y=ih*0.49:w=iw*0.3:h=3:color=white@0.9:t=fill:replace=1,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.03:x=w*0.08:y=h*0.51,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.date-stamp: Date Stamp

- Pack: minimal · Tags: date, event · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Preview text: SUNDAY  JAN 4

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.022:x=w-tw-w*0.06:y=h*0.06:shadowx=1:shadowy=1:shadowcolor=black,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.event-promo: Event Promo

- Pack: sermon-essentials · Tags: event, promo, announcement · Default duration: 5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: BAPTISM SUNDAY / JAN 18  10:30 AM

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=ih*0.62:w=iw:h=ih*0.2:color=$[color]@0.95:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0x0B0B0B:fontsize=h*0.05:x=(w-tw)/2:y=h*0.645,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=0x0B0B0B:fontsize=h*0.026:x=(w-tw)/2:y=h*0.73,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.prayer-prompt: Prayer Prompt

- Pack: sermon-essentials · Tags: prayer, engagement, comment · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: Need prayer? Comment below

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.1:y=ih*0.15:w=iw*0.8:h=ih*0.08:color=0x0B0B0B@0.75:t=fill:replace=1,drawbox=x=iw*0.1:y=ih*0.15:w=iw*0.8:h=ih*0.08:color=$[color]:t=3:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.028:x=(w-tw)/2:y=h*0.175,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.amen-stamp: Amen Stamp

- Pack: sermon-essentials · Tags: amen, stamp, worship · Default duration: 1.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 1.5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); din [0.05-0.6, 0.25 s]
- Preview text: AMEN

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize='h*0.16*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x=(w-tw)/2:y=(h-th)/2:borderw=6:bordercolor=0x0B0B0B,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.cinematic-title: Cinematic Film Title

- Pack: cinematic · Tags: cinematic, film, letterbox · Default duration: 4 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]
- Preview text: PEACE, BE STILL / A BROTHER NEWMAN FILM
- Note: SonduckFilm pairing: Anton title + Poppins subtitle. 'Wide' tracking = engine inserts U+2009 between glyphs (drawtext has no letter-spacing).

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=0:y=0:w=iw:h=ih*0.12:color=black:t=fill:replace=1,drawbox=x=0:y=ih*0.88:w=iw:h=ih*0.12:color=black:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.06:x=(w-tw)/2:y=(h-th)/2,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.022:x=(w-tw)/2:y=h*0.56,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.split-title: Split Slide Title

- Pack: shorts-energy · Tags: split, slide, kinetic · Default duration: 3 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); din [0.1-1.2, 0.45 s]
- Preview text: PEACE, / BE STILL

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.07:x='(w-tw)/2-w*(1-(1-pow(1-min(1,t/$[din]),3)))':y=h*0.4,drawtext=fontfile='$[FONT2]':textfile='$[TF2]':expansion=none:fontcolor=white:fontsize=h*0.07:x='(w-tw)/2+w*(1-(1-pow(1-min(1,t/$[din]),3)))':y=h*0.48,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.neon: Neon Glow Title

- Pack: light-film · Tags: neon, glow · Default duration: 4 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A); glow [2-40, 14 px]
- Replaces: Neon verse
- Preview text: PEACE
- V-Effects gap: needs a blur/glow layer effect

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.07:x=(w-tw)/2:y=(h-th)/2,split[t1][t2];[t2]gblur=sigma=$[glow][g];[g][t1]overlay=format=auto,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.write-on: Handwritten Write-On

- Pack: cinematic · Tags: handwritten, script, signature · Default duration: 3 s · Mobile: M2 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-10, 3 s]; din [0.3-4, 1.4 s]
- Preview text: Be still
- Note: Soft left-to-right reveal of a script font (Caveat / Great Vibes). Stroke-order write-on needs glyph outlines: not in v1. Crop the layer to the text box before geq.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.09:x=(w-tw)/2:y=(h-th)/2,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*clip((W*min(1,T/$[din])-X)/(W*0.04),0,1)',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.testimony-tag: Testimony Tag

- Pack: sermon-essentials · Tags: testimony, tag, label · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 4 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: TESTIMONY

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.06:y=ih*0.07:w=iw*0.38:h=ih*0.05:color=$[color]:t=fill:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0x0B0B0B:fontsize=h*0.028:x=w*0.08:y=h*0.08,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.series-part: Series Part Badge

- Pack: sermon-essentials · Tags: series, part, badge · Default duration: 5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [1-15, 5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; color (color, default #F0D05A)
- Preview text: PART 2

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.72:y=ih*0.06:w=iw*0.22:h=ih*0.05:color=0x0B0B0B@0.8:t=fill:replace=1,drawbox=x=iw*0.72:y=ih*0.06:w=iw*0.22:h=ih*0.05:color=$[color]:t=2:replace=1,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=$[color]:fontsize=h*0.024:x=w*0.745:y=h*0.072,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### ti.video-in-text: Video Inside Text

- Pack: cinematic · Tags: video in text, track matte, title · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [1-10, 2.5 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; size [0.08-0.3, 0.18]; dim [0-1, 0.9]
- Preview text: PEACE
- Note: SonduckFilm track-matte trick: the clip plays inside the letters over a darkened frame. Use a heavy font (Anton / Archivo Black) and 1-2 words.

~~~
color=c=black:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=gray,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*$[size]:x=(w-tw)/2:y=(h-th)/2[mask];[0:v]split[base][fill];[fill]trim=start=$[AT]:duration=$[LEN],setpts=PTS-STARTPTS,format=rgba[f2];[f2][mask]alphamerge,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[txt];[base]drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@$[dim]:t=fill:enable='between(t,$[AT],$[AT]+$[LEN])'[dark];[dark][txt]overlay=eof_action=pass:format=auto[v]
~~~

### 7.3 Text animations: 26 items

#### an.fade-in: Fade In

- Pack: motion-text · Tags: in · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.rise: Rise Up

- Pack: motion-text · Tags: in, slide · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2+h*0.06*(1-(1-pow(1-min(1,t/$[din]),3)))':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.drop: Drop In

- Pack: motion-text · Tags: in, slide · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2-h*0.06*(1-(1-pow(1-min(1,t/$[din]),3)))':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.slide-left: Slide In Left

- Pack: motion-text · Tags: in, slide · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2-w*0.6*(1-(1-pow(1-min(1,t/$[din]),3)))':y='(h-th)/2':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.slide-right: Slide In Right

- Pack: motion-text · Tags: in, slide · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2+w*0.6*(1-(1-pow(1-min(1,t/$[din]),3)))':y='(h-th)/2':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.pop: Pop

- Pack: motion-text · Tags: in, scale, trending · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]
- Note: Sonduck 'animated subtitles' curve: 0 -> 110% -> 100%; EBACK overshoot gives the same shape.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x='(w-tw)/2':y='(h-th)/2':alpha='1',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.zoom-settle: Zoom Settle

- Pack: motion-text · Tags: in, scale, zoom · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08*(1+0.8*pow(1-min(1,t/$[din]),3))':x='(w-tw)/2':y='(h-th)/2':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.bounce: Bounce In

- Pack: motion-text · Tags: in, bounce, fun · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2-h*0.15*abs(cos(3*PI*min(1,t/$[din])))*pow(1-min(1,t/$[din]),2)':alpha='1',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.slam: Slam In

- Pack: motion-text · Tags: in, scale, impact, kinetic · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]
- Note: Scales from 2.2x down to 1x with ease-in; pairs with fx.impact. SonduckFilm 'stretch letters' (non-uniform scale) is mobile/desktop-native in v2.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08*(1+1.2*pow(1-min(1,t/$[din]),2))':x='(w-tw)/2':y='(h-th)/2':alpha='min(1,t/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.wipe-reveal: Wipe Reveal

- Pack: motion-text · Tags: in, wipe, reveal · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(X,W*min(1,T/$[din]))',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.mask-rise: Mask Rise

- Pack: motion-text · Tags: in, mask, rise, cinematic · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]
- Note: Text rises from behind an invisible baseline (Sonduck track-matte reveal).

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y='(h-th)/2+th*1.2*(1-(1-pow(1-min(1,t/$[din]),3)))',geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(Y,H/2+H*0.045)',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.blur-in: Blur In

- Pack: motion-text · Tags: in, blur, soft · Default duration: 2.5 s · Mobile: M1 · V-Effects: partial
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]
- V-Effects gap: needs a blur layer effect

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2:alpha='min(1,t/$[din])',gblur=sigma=18:enable='lt(t,$[din]/3)',gblur=sigma=8:enable='between(t,$[din]/3,2*$[din]/3)',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.glitch-in: Glitch In

- Pack: motion-text · Tags: in, glitch, tech · Default duration: 2.5 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]
- V-Effects gap: needs an RGB-split layer effect (position jitter alone is native)

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x='(w-tw)/2+lt(t,$[din])*rand(-1,1)*w*0.03':y=(h-th)/2:alpha='if(lt(t,$[din]),gt(rand(0,1),0.3),1)',rgbashift=rh=-8:bh=8:enable='lt(t,$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.flicker-in: Flicker In

- Pack: motion-text · Tags: in, flicker, neon · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2':alpha='if(lt(t,$[din]),gt(rand(0,1),0.5),1)',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.typewriter: Typewriter

- Pack: motion-text · Tags: in, typewriter, type-on · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: cps [5-60, 22]
- Note: Generator emits one drawtext per prefix k of TF1 (own textfile), enable='between(t,AT+k/cps,AT+(k+1)/cps)', final full text after; cursor = drawtext text='|' alpha='lt(mod(t,0.8),0.4)'. Cap 200 chars. Reuses the existing 'Type-on quote' graphic.

~~~
GENERATED
~~~

#### an.word-by-word: Word by Word

- Pack: motion-text · Tags: in, kinetic, word · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: wps [1-8, 3]
- Note: Generator: one drawtext per word, x from FreeType advance widths (same font/size), enable from caption word timings (or uniform wps); each word gets Pop (EBACK) on its own start.

~~~
GENERATED
~~~

#### an.fade-out: Fade Out

- Pack: motion-text · Tags: out · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2':alpha='1-max(0,1-($[LEN]-t)/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.slide-out-up: Slide Out Up

- Pack: motion-text · Tags: out, slide · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2-h*0.08*pow(max(0,1-($[LEN]-t)/$[din]),2)':alpha='1-max(0,1-($[LEN]-t)/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.zoom-away: Zoom Away

- Pack: motion-text · Tags: out, scale · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08*(1+0.6*max(0,1-($[LEN]-t)/$[din]))':x='(w-tw)/2':y='(h-th)/2':alpha='1-max(0,1-($[LEN]-t)/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.drop-out: Drop Out

- Pack: motion-text · Tags: out, gravity · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2+h*0.3*pow(max(0,1-($[LEN]-t)/$[din]),2)':alpha='1-max(0,1-($[LEN]-t)/$[din])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.wipe-out: Wipe Out

- Pack: motion-text · Tags: out, wipe · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*gt(X,W*max(0,1-($[LEN]-T)/$[din]))',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.pulse: Pulse

- Pack: motion-text · Tags: loop, pulse, heartbeat · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]; amp [0.01-0.3, 0.06]; hz [0.2-4, 1.2 Hz]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08*(1+$[amp]*sin(2*PI*t*$[hz]))':x='(w-tw)/2':y='(h-th)/2':alpha='1',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.float: Float

- Pack: motion-text · Tags: loop, float, calm · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]; amp [0.002-0.05, 0.012]; hz [0.1-2, 0.5 Hz]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2+h*$[amp]*sin(2*PI*t*$[hz])':alpha='1',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.wiggle: Wiggle

- Pack: motion-text · Tags: loop, wiggle, shake · Default duration: 2.5 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]; amp [0.001-0.03, 0.006]; hz [0.5-8, 2 Hz]
- Note: After Effects wiggle(2,50) equivalent: incommensurate sines per axis.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2+w*$[amp]*sin(2*PI*t*$[hz])*cos(PI*t*1.7*$[hz])':y='(h-th)/2+h*$[amp]*sin(2*PI*t*1.3*$[hz])':alpha='1',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.shimmer: Shimmer

- Pack: motion-text · Tags: loop, shimmer, glow · Default duration: 2.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]; hz [0.2-4, 1.5 Hz]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='h*0.08':x='(w-tw)/2':y='(h-th)/2':alpha='0.75+0.25*sin(2*PI*t*$[hz])',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### an.light-sweep: Light Sweep

- Pack: motion-text · Tags: loop, sweep, shine, gold · Default duration: 2.5 s · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 2.5 s]; din [0.05-2, 0.45 s]; speed [0.2-2, 0.7]
- Note: CC Light Sweep equivalent on the text layer only.
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0xF0D05A:fontsize=h*0.09:x=(w-tw)/2:y=(h-th)/2,geq=r='min(255,r(X,Y)+180*exp(-pow((X+0.4*Y-mod(T*$[speed],1.6)*W+0.3*W)/(W*0.05),2)))':g='min(255,g(X,Y)+180*exp(-pow((X+0.4*Y-mod(T*$[speed],1.6)*W+0.3*W)/(W*0.05),2)))':b='min(255,b(X,Y)+180*exp(-pow((X+0.4*Y-mod(T*$[speed],1.6)*W+0.3*W)/(W*0.05),2)))':a='alpha(X,Y)',setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

### 7.4 Caption styles (new; the 6 existing presets stay): 12 items

#### cap.bold-impact: Bold Impact

- Pack: captions-plus · Tags: captions, font:Anton, anim:pop · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 8 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Anton", "fill": "white", "active": "#F0D05A + 1.15x pop", "outline": 8, "box": null, "anim": "pop"}
- Note: Active word: #F0D05A + 1.15x pop. All caps, 1-3 words per page.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.one-word: One Word

- Pack: captions-plus · Tags: captions, font:Bebas Neue, anim:pop · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 6 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Bebas Neue", "fill": "white", "active": "#F0D05A", "outline": 6, "box": null, "anim": "pop"}
- Note: Active word: #F0D05A. One word per page at 0.09H.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.sermon-serif: Sermon Serif

- Pack: captions-plus · Tags: captions, font:Playfair Display, anim:fade · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 2 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Playfair Display", "fill": "0xF5EBD7", "active": "gold underline bar", "outline": 2, "box": null, "anim": "fade"}
- Note: Active word: gold underline bar. Sentence case, 2 lines max.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=0xF5EBD7:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.minimal: Minimal Clean

- Pack: captions-plus · Tags: captions, font:Inter, anim:none · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 0 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Inter", "fill": "white", "active": "bold weight", "outline": 0, "box": null, "anim": "none"}
- Note: Active word: bold weight. Soft shadow (shadowx=2:shadowy=2) instead of outline.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.highlighter: Highlighter

- Pack: captions-plus · Tags: captions, font:Montserrat, anim:box · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 0 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Montserrat", "fill": "0x0B0B0B", "active": "gold box behind active word", "outline": 0, "box": "white@0.95", "anim": "box"}
- Note: Active word: gold box behind active word. Line in a white box; active word redrawn with box=1 boxcolor=0xF0D05A at its measured x.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=0x0B0B0B:borderw=$[outline]:bordercolor=black:box=1:boxcolor=white@0.95:boxborderw=12:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.black-box: Black Box

- Pack: captions-plus · Tags: captions, font:Montserrat, anim:none · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 0 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Montserrat", "fill": "white", "active": "#F0D05A", "outline": 0, "box": "black@0.75", "anim": "none"}
- Note: Active word: #F0D05A. Broadcast-style line box.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:box=1:boxcolor=black@0.75:boxborderw=12:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.neon: Neon

- Pack: captions-plus · Tags: captions, font:Righteous, anim:glow · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 0 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Righteous", "fill": "0xF0D05A", "active": "white", "outline": 0, "box": null, "anim": "glow"}
- Note: Active word: white. Glow = blurred copy under the text (same graph as ti.neon).
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=0xF0D05A:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.typewriter: Typewriter Caption

- Pack: captions-plus · Tags: captions, font:Space Mono, anim:typewriter · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 4 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Space Mono", "fill": "white", "active": "type-on", "outline": 4, "box": null, "anim": "typewriter"}
- Note: Active word: type-on. Uses the an.typewriter generator per caption page.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.stacked-pop: Stacked Pop

- Pack: captions-plus · Tags: captions, font:Poppins ExtraBold, anim:pop · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 7 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Poppins ExtraBold", "fill": "white", "active": "#F0D05A 1.22x pop", "outline": 7, "box": null, "anim": "pop"}
- Note: Active word: #F0D05A 1.22x pop. Two stacked lines; active line larger.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.scripture: Scripture Gold

- Pack: captions-plus · Tags: captions, font:Cinzel, anim:fade · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 3 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Cinzel", "fill": "0xF0D05A", "active": "white", "outline": 3, "box": null, "anim": "fade"}
- Note: Active word: white. For verses read aloud; pairs with ti.verse-lower.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=0xF0D05A:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.marker: Marker

- Pack: captions-plus · Tags: captions, font:Permanent Marker, anim:bounce · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 5 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Permanent Marker", "fill": "white", "active": "#F0D05A", "outline": 5, "box": null, "anim": "bounce"}
- Note: Active word: #F0D05A. Hand-made feel (Apache-2.0 font).
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### cap.karaoke-sweep: Karaoke Sweep

- Pack: captions-plus · Tags: captions, font:Montserrat, anim:sweep · Default duration: clip length · Mobile: M1 · V-Effects: n/a
- Params: fs [0.025-0.09, 0.05]; ypos [0.15-0.75, 0.62]; outline [0-12, 6 px]; AT [0-0, 0 s]; LEN [0-0, 3 s]
- Caption preset: {"font": "Montserrat", "fill": "white", "active": "gold fill sweeps across the active word", "outline": 6, "box": null, "anim": "sweep"}
- Note: Active word: gold fill sweeps across the active word. Active word drawn twice; gold copy clipped with geq alpha X < x0 + w*progress on a layer cropped to the word.
- V-Effects gap: captions stay on the ViralCaptions renderer (word timings); veffect has no word-timing binding yet

~~~
[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor=white:borderw=$[outline]:bordercolor=black:x=(w-tw)/2:y=h*$[ypos]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

### 7.5 Video effects: 31 items

#### fx.zoom-punch: Zoom Punch

- Pack: shorts-energy · Tags: zoom, punch, beat, trending · Default duration: 0.6 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amt [0.05-0.6, 0.2 x]; decay [1-20, 5]
- Replaces: Zoom Punch (transition)

~~~
[0:v]zoompan=z='1+$[amt]*gte(it,$[AT])*exp(-(it-$[AT])*$[decay])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][v]
~~~

#### fx.punch-hold: Punch-In Hold

- Pack: shorts-energy · Tags: zoom, jump cut, talking head, trending · Default duration: 2 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amt [0.04-0.5, 0.15 x]; yc [0.2-0.8, 0.4]
- Note: The most-used Shorts move: StoryCut measured 4-25% punch-ins held 2-5 s. Auto Edit can place these on sentence starts.

~~~
[0:v]zoompan=z='if(between(it,$[AT],$[AT]+$[LEN]),1+$[amt],1)':x='iw/2-iw/zoom/2':y='ih*$[yc]-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][v]
~~~

#### fx.slow-push: Slow Push-In

- Pack: cinematic · Tags: ken burns, calm, push · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0 s]; LEN [0.5-60, 4 s]; amt [0.02-0.4, 0.1 x]

~~~
[0:v]zoompan=z='1+$[amt]*min(1,max(0,it-$[AT])/$[LEN])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][v]
~~~

#### fx.pull-out: Slow Pull-Out

- Pack: cinematic · Tags: ken burns, pull · Default duration: 4 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0 s]; LEN [0.5-60, 4 s]; amt [0.02-0.4, 0.1 x]

~~~
[0:v]zoompan=z='1+$[amt]*(1-min(1,max(0,it-$[AT])/$[LEN]))':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][v]
~~~

#### fx.heartbeat: Heartbeat Zoom

- Pack: shorts-energy · Tags: pulse, beat, music · Default duration: 2 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amt [0.02-0.3, 0.06 x]; bpm [40-180, 90]

~~~
[0:v]zoompan=z='1+$[amt]*pow(max(0,sin(2*PI*it*$[bpm]/60)),8)*between(it,$[AT],$[AT]+$[LEN])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][v]
~~~

#### fx.shake: Camera Shake

- Pack: shorts-energy · Tags: shake, wiggle, energy · Default duration: 1 s · Mobile: M1 · V-Effects: native · SonduckFilm technique
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amp [2-80, 18 px]; hz [1-20, 6 Hz]
- Note: SonduckFilm: wiggle(2,50) on Motion Tile with mirror edges; overscan by 2*amp replaces mirror edges.

~~~
[0:v]scale=w='trunc(iw*(1+2*$[amp]/$[H])/2)*2':h=-2,crop=$[W]:$[H]:x='(iw-ow)/2+between(t,$[AT],$[AT]+$[LEN])*$[amp]*(sin(t*2*PI*$[hz])*0.6+sin(t*2*PI*$[hz]*2.3)*0.4)':y='(ih-oh)/2+between(t,$[AT],$[AT]+$[LEN])*$[amp]*(cos(t*2*PI*$[hz]*1.3)*0.6+sin(t*2*PI*$[hz]*3.1)*0.4)'[v]
~~~

#### fx.impact: Impact Shake

- Pack: shorts-energy · Tags: shake, impact, hit · Default duration: 0.5 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amp [4-100, 30 px]; decay [2-20, 7]

~~~
[0:v]scale=w='trunc(iw*(1+2*$[amp]/$[H])/2)*2':h=-2,crop=$[W]:$[H]:x='(iw-ow)/2+gte(t,$[AT])*$[amp]*sin((t-$[AT])*83)*exp(-(t-$[AT])*$[decay])':y='(ih-oh)/2+gte(t,$[AT])*$[amp]*cos((t-$[AT])*67)*exp(-(t-$[AT])*$[decay])'[v]
~~~

#### fx.handheld: Handheld Drift

- Pack: cinematic · Tags: handheld, documentary · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: amp [1-30, 8 px]

~~~
[0:v]scale=w='trunc(iw*(1+2*$[amp]*1.5/$[H])/2)*2':h=-2,crop=$[W]:$[H]:x='(iw-ow)/2+$[amp]*(sin(t*0.9)+0.5*sin(t*2.3))':y='(ih-oh)/2+$[amp]*(cos(t*0.7)+0.5*sin(t*1.9))'[v]
~~~

#### fx.rgb-split: RGB Split

- Pack: retro · Tags: rgb, chromatic, glitch · Default duration: 0.6 s · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; split [1-40, 10 px]; vsplit [0-20, 0 px]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]rgbashift=rh=-$[split]:bh=$[split]:rv=$[vsplit]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### fx.glitch: Digital Glitch

- Pack: retro · Tags: glitch, tech, trending · Default duration: 0.6 s · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; shift [0-160, 60 px]; split [0-30, 8 px]; band [4-120, 24 px]; rate [2-40, 18 Hz]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]format=gbrp,geq=r='r(X+if(lt(mod(floor(Y/$[band])*7+floor(T*$[rate]),11),2),$[shift]*sin(T*97+Y),0)+$[split],Y)':g='g(X+if(lt(mod(floor(Y/$[band])*7+floor(T*$[rate]),11),2),$[shift]*sin(T*97+Y),0),Y)':b='b(X+if(lt(mod(floor(Y/$[band])*7+floor(T*$[rate]),11),2),$[shift]*sin(T*97+Y),0)-$[split],Y)':enable='between(t,$[AT],$[AT]+$[LEN])',noise=alls=18:allf=t:enable='between(t,$[AT],$[AT]+$[LEN])',format=yuv420p[v]
~~~

#### fx.vhs: VHS Tape

- Pack: retro · Tags: vhs, retro, 90s · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: none
- Replaces: VHS (look)
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]chromashift=cbh=6:crh=-6,gblur=sigma=1.2,colortemperature=temperature=5200,noise=c0s=14:allf=t,drawgrid=w=iw:h=4:t=1:c=black@0.22[v]
~~~

#### fx.blur: Gaussian Blur

- Pack: minimal · Tags: blur, censor · Default duration: 1 s · Mobile: M1 · V-Effects: gap
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; sigma [0.5-60, 12 px]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]gblur=sigma=$[sigma]:enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### fx.motion-blur: Motion Blur

- Pack: cinematic · Tags: motion blur, smooth · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: frames [2-9, 4]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]tmix=frames=$[frames][v]
~~~

#### fx.light-trails: Light Trails

- Pack: light-film · Tags: trails, echo, worship, concert · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: decay [0.8-0.99, 0.93]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]lagfun=decay=$[decay][v]
~~~

#### fx.flash: White Flash

- Pack: shorts-energy · Tags: flash, beat · Default duration: 0.2 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.06-1, 0.2 s]

~~~
color=c=white:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,fade=t=in:st=0:d=$[HL]:alpha=1,fade=t=out:st=$[HL]:d=$[HL]:alpha=1,setpts=PTS+$[AT]/TB[f];[0:v][f]overlay=eof_action=pass:format=auto[v]
~~~

#### fx.strobe: Strobe

- Pack: shorts-energy · Tags: strobe, beat, energy · Default duration: 1 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; hz [2-20, 8 Hz]
- Note: Photosensitivity: UI shows a warning and caps rate at 3 Hz unless the user confirms.

~~~
[0:v]lutyuv=y=val*0.25:enable='between(t,$[AT],$[AT]+$[LEN])*lt(mod(t*$[hz],1),0.5)'[v]
~~~

#### fx.freeze: Freeze Frame

- Pack: shorts-energy · Tags: freeze, pause, emphasis · Default duration: 1.0 s · Mobile: M1 · V-Effects: partial
- Params: AT [0-600, 0.5 s]; frames [6-180, 30]
- Note: Timeline length grows by frames/FPS; the editor inserts the hold and ripples; audio gets matching silence.
- V-Effects gap: timeRemap is reserved for Phase 2

~~~
[0:v]loop=loop=$[frames]:size=1:start=$[AT]*$[FPS],setpts=N/$[FPS]/TB[v]
~~~

#### fx.speed-ramp: Speed Ramp

- Pack: shorts-energy · Tags: speed ramp, slow motion, trending · Default duration: 1 s · Mobile: M1 · V-Effects: partial · SonduckFilm technique
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; slow [1.5-8, 3 x]
- Note: Video only; audio is remapped with chained atempo (each 0.5-2.0) or muted in the ramp. Desktop option: minterpolate=mi_mode=blend for smoother slow motion.
- V-Effects gap: timeRemap is reserved for Phase 2

~~~
[0:v]setpts='(if(lt(T,$[AT]),T,if(lt(T,$[AT]+$[LEN]),$[AT]+(T-$[AT])*$[slow],$[AT]+$[LEN]*$[slow]+(T-$[AT]-$[LEN]))))/TB',fps=$[FPS][v]
~~~

#### fx.rewind: Rewind

- Pack: retro · Tags: rewind, reverse, vhs · Default duration: 1.5 s · Mobile: M2 · V-Effects: partial
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]
- Note: reverse buffers every frame: cap LEN at 5 s.
- V-Effects gap: timeRemap is reserved for Phase 2

~~~
[0:v]trim=start=$[AT]:duration=$[LEN],setpts=PTS-STARTPTS,reverse,setpts=N/$[FPS]/TB,rgbashift=rh=-4:bh=4,noise=alls=12:allf=t[v]
~~~

#### fx.mirror: Mirror

- Pack: minimal · Tags: mirror, symmetry · Default duration: clip length · Mobile: M1 · V-Effects: partial
- Params: none
- V-Effects gap: needs non-uniform scale (scale is one number) to flip a layer

~~~
[0:v]crop=iw/2:ih:0:0,split[l][r];[r]hflip[rf];[l][rf]hstack[v]
~~~

#### fx.pixelate: Pixelate

- Pack: retro · Tags: pixel, censor, retro · Default duration: 1 s · Mobile: M1 · V-Effects: gap
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; block [4-64, 20 px]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]split[o][p];[p]scale=w='trunc(iw/$[block])':h=-2,scale=$[W]:$[H]:flags=neighbor[pp];[o][pp]overlay=enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### fx.lens-warp: Lens Warp

- Pack: cinematic · Tags: lens, fisheye, warp · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: k1 [-0.6-0.6, -0.15]; k2 [-0.6-0.6, 0.02]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]lenscorrection=k1=$[k1]:k2=$[k2][v]
~~~

#### fx.wave: Wave Warp

- Pack: shorts-energy · Tags: wave, liquid, dream · Default duration: 1 s · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: AT [0-600, 0.5 s]; LEN [0.1-600, 1.0 s]; amp [1-60, 12 px]; wl [5-200, 40 px]; spd [0-20, 6]
- Replaces: Distort: Wave
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]format=gbrp,geq=r='r(X+$[amp]*sin(Y/$[wl]+T*$[spd]),Y)':g='g(X+$[amp]*sin(Y/$[wl]+T*$[spd]),Y)':b='b(X+$[amp]*sin(Y/$[wl]+T*$[spd]),Y)':enable='between(t,$[AT],$[AT]+$[LEN])',format=yuv420p[v]
~~~

#### fx.dream-glow: Dream Glow

- Pack: light-film · Tags: glow, dream, heaven, worship · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: radius [4-60, 24 px]; amount [0.1-1, 0.45]
- Replaces: Soft glow (look)
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]format=gbrp,split[a][b];[b]gblur=sigma=$[radius][g];[a][g]blend=all_mode=screen:all_opacity=$[amount],format=yuv420p[v]
~~~

#### fx.bloom: Highlight Bloom

- Pack: light-film · Tags: bloom, glow, stage lights · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: thr [120-235, 180]; radius [4-80, 30 px]; amount [0.1-1, 0.6]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]split[a][b];[b]lutyuv=y='if(gt(val,$[thr]),val,16)':u=128:v=128,format=gbrp,gblur=sigma=$[radius][g];[a]format=gbrp[a2];[a2][g]blend=all_mode=screen:all_opacity=$[amount],format=yuv420p[v]
~~~

#### fx.tilt-shift: Tilt Shift

- Pack: cinematic · Tags: tilt shift, miniature · Default duration: clip length · Mobile: M2 · V-Effects: gap
- Params: sigma [2-30, 10 px]; focus [0.1-0.9, 0.45]; band [0.05-0.5, 0.18]
- Note: Static mask: render once to PNG and loop it instead of per-frame geq.
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]format=yuv420p,split[a][b];[b]gblur=sigma=$[sigma][bl];nullsrc=s=$[W]x$[H]:r=$[FPS],format=yuv420p,geq=lum='255*min(1,pow(abs(Y/H-$[focus])/$[band],2))':cb=128:cr=128[m];[a][bl][m]maskedmerge=planes=1[v]
~~~

#### fx.sketch: Sketch

- Pack: retro · Tags: sketch, art · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: none
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]edgedetect=mode=colormix:high=0.2:low=0.05[v]
~~~

#### fx.invert-hit: Invert Hit

- Pack: shorts-energy · Tags: invert, hit, beat · Default duration: 0.12 s · Mobile: M1 · V-Effects: gap
- Params: AT [0-600, 0.5 s]; LEN [0.04-0.5, 0.12 s]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]negate=enable='between(t,$[AT],$[AT]+$[LEN])'[v]
~~~

#### fx.vignette: Vignette Focus

- Pack: cinematic · Tags: vignette, focus · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: angle [0.1-1.2, 0.55 rad]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]vignette=angle=$[angle][v]
~~~

#### fx.sharpen: Sharpen

- Pack: minimal · Tags: sharpen, detail · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: amount [0.1-2.5, 0.8]
- V-Effects gap: needs a per-layer 'effects' stack (blur, rgbSplit, noise, lut, lens, glow, pixelate, invert, sharpen)

~~~
[0:v]unsharp=lx=5:ly=5:la=$[amount][v]
~~~

#### fx.split-2: Split Screen, Stacked

- Pack: shorts-energy · Tags: split screen, reaction, compare · Default duration: clip length · Mobile: M2 · V-Effects: native · Inputs: 2 · SonduckFilm technique
- Params: ya [0-0.5, 0.25]; yb [0-0.5, 0.25]; line [0-12, 4 px]; color (color, default #F0D05A)
- Note: Second input = the clip on the track above (or a picked clip). SonduckFilm: dominant shot first, crop both to clean halves.

~~~
[0:v]crop=iw:ih/2:0:ih*$[ya][t];[1:v]crop=iw:ih/2:0:ih*$[yb][b];[t][b]vstack,drawbox=x=0:y=ih/2-$[line]/2:w=iw:h=$[line]:color=$[color]:t=fill[v]
~~~

### 7.6 Color looks (generated .cube, §10): 22 items

#### lk.sanctuary-gold: Sanctuary Gold

- Pack: sermon-essentials · Tags: warm, gold, worship · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.25], ["split", [0.35, 0.25, 0.15], 0.1, [1.0, 0.85, 0.5], 0.18], ["contrast", 3.0], ["sat", 1.05]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.sanctuary-gold.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.morning-light: Morning Light

- Pack: sermon-essentials · Tags: soft, warm, bright · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["lift", [0.04, 0.03, 0.02]], ["gamma", [1.08, 1.05, 1.0]], ["temp", 0.12], ["sat", 0.95]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.morning-light.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.sunday-warm: Sunday Warm

- Pack: sermon-essentials · Tags: warm, clean · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.18], ["contrast", 2.5], ["sat", 1.1]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.sunday-warm.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.ember: Ember

- Pack: cinematic · Tags: orange, fire, dramatic · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.35], ["split", [0.3, 0.08, 0.02], 0.15, [1.0, 0.7, 0.35], 0.12], ["contrast", 4.0], ["sat", 1.15]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.ember.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.teal-gold: Teal and Gold

- Pack: cinematic · Tags: teal, gold, blockbuster · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["split", [0.0, 0.45, 0.5], 0.22, [1.0, 0.8, 0.35], 0.2], ["contrast", 4.0], ["sat", 1.1]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.teal-gold.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.cine-teal-orange: Cinematic Teal-Orange

- Pack: cinematic · Tags: teal, orange, film · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["split", [0.0, 0.35, 0.45], 0.28, [1.0, 0.6, 0.3], 0.22], ["contrast", 5.0], ["sat", 1.15]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.cine-teal-orange.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.bleach-bypass: Bleach Bypass

- Pack: cinematic · Tags: desaturated, gritty · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["mixmono", 0.5], ["contrast", 7.0], ["gamma", [0.95, 0.95, 0.95]]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.bleach-bypass.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.faded-matte: Faded Matte

- Pack: minimal · Tags: matte, faded, indie · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["fade", 0.08], ["cap", 0.92], ["sat", 0.85], ["contrast", 1.5]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.faded-matte.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.vivid-memory: Vivid Memory

- Pack: retro · Tags: vivid, film, saturated · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["contrast", 5.0], ["sat", 1.35], ["split", [0.2, 0.15, 0.35], 0.1, [1.0, 0.9, 0.6], 0.1]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.vivid-memory.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.silver-screen: Silver Screen

- Pack: cinematic · Tags: black and white, classic · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["mono", [0.25, 0.6, 0.15]], ["contrast", 7.0]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.silver-screen.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.sepia-soft: Soft Sepia

- Pack: retro · Tags: sepia, old, memory · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["mono", [0.3, 0.59, 0.11]], ["tintmono", [1.0, 0.87, 0.68]], ["fade", 0.05]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.sepia-soft.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.noir: Noir

- Pack: cinematic · Tags: black and white, noir, dramatic · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["mono", [0.3, 0.59, 0.11]], ["gamma", [0.8, 0.8, 0.8]], ["contrast", 9.0]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.noir.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.blue-hour: Blue Hour

- Pack: cinematic · Tags: cool, blue, night · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", -0.3], ["split", [0.1, 0.2, 0.5], 0.2, [0.7, 0.8, 1.0], 0.1], ["sat", 0.95]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.blue-hour.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.moonlight: Moonlight

- Pack: cinematic · Tags: cool, night, calm · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", -0.45], ["gamma", [0.9, 0.9, 0.95]], ["sat", 0.6], ["fade", 0.04]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.moonlight.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.desert-dust: Desert Dust

- Pack: retro · Tags: dusty, warm, faded · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.25], ["sat", 0.75], ["fade", 0.06], ["split", [0.4, 0.3, 0.2], 0.15, [1.0, 0.9, 0.7], 0.1]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.desert-dust.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.forest: Forest

- Pack: cinematic · Tags: green, nature, outdoor · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["split", [0.05, 0.3, 0.2], 0.2, [0.85, 1.0, 0.7], 0.08], ["sat", 0.95], ["contrast", 3.0]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.forest.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.pastel: Pastel

- Pack: minimal · Tags: pastel, soft, light · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["fade", 0.1], ["sat", 0.7], ["gamma", [1.1, 1.08, 1.12]], ["contrast", -1.5]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.pastel.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.punchy-pop: Punchy Pop

- Pack: shorts-energy · Tags: punchy, vivid, shorts · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["contrast", 5.0], ["sat", 1.4], ["gamma", [1.03, 1.03, 1.03]]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.punchy-pop.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.seventies: Seventies

- Pack: retro · Tags: 70s, vintage, warm · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["split", [0.4, 0.35, 0.1], 0.25, [1.0, 0.85, 0.6], 0.15], ["fade", 0.07], ["sat", 0.9]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.seventies.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.cross-process: Cross Process

- Pack: retro · Tags: cross process, fashion · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["chan_gamma", [0.77, 1.11, 1.43]], ["contrast", 4.0], ["sat", 1.2]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.cross-process.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.revival: Revival

- Pack: sermon-essentials · Tags: revival, warm, high contrast · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.1], ["contrast", 6.0], ["sat", 1.2], ["split", [0.15, 0.1, 0.05], 0.1, [1.0, 0.9, 0.7], 0.1]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.revival.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

#### lk.clean-skin: Clean Skin

- Pack: minimal · Tags: natural, skin, talking head · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: strength [0-1, 0.85]
- Look ops (§10): [["temp", 0.12], ["gamma", [1.07, 1.04, 1.0]], ["sat", 0.96], ["contrast", 1.5]]
- Note: At strength 1.0 the engine drops split/blend and uses lut3d alone.
- V-Effects gap: needs an adjustment layer with a 'lut' effect (today's adjustment layer is a fixed gold screen)

~~~
[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/lk.clean-skin.cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]
~~~

### 7.7 Overlays (procedural): 21 items

#### ov.leak-warm: Light Leak, Warm Drift

- Pack: light-film · Tags: light leak, film, warm · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.05-1, 0.45]; speed [0.002-0.05, 0.012]; seed [1-999, 11]
- Replaces: Light leak, warm
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
gradients=s=$[W]x$[H]:c0=0xFFB060:c1=0xFF4A10:c2=black:nb_colors=3:type=radial:speed=$[speed]:seed=$[seed]:r=$[FPS],format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.leak-gold: Light Leak, Gold Sweep

- Pack: light-film · Tags: light leak, film, gold · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.05-1, 0.35]; speed [0.002-0.05, 0.012]; seed [1-999, 11]
- Replaces: Light leak, gold
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
gradients=s=$[W]x$[H]:c0=0xFFE7A0:c1=0xD08A10:c2=black:nb_colors=3:type=linear:speed=$[speed]:seed=$[seed]:r=$[FPS],format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.leak-rose: Light Leak, Rose

- Pack: light-film · Tags: light leak, film, pink · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.05-1, 0.45]; speed [0.002-0.05, 0.012]; seed [1-999, 11]
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
gradients=s=$[W]x$[H]:c0=0xFFB0C0:c1=0xD0306A:c2=black:nb_colors=3:type=radial:speed=$[speed]:seed=$[seed]:r=$[FPS],format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.leak-blue: Light Leak, Blue

- Pack: light-film · Tags: light leak, film, cool · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.05-1, 0.45]; speed [0.002-0.05, 0.012]; seed [1-999, 11]
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
gradients=s=$[W]x$[H]:c0=0xA0D8FF:c1=0x2050D0:c2=black:nb_colors=3:type=radial:speed=$[speed]:seed=$[seed]:r=$[FPS],format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.grain-fine: Film Grain, Fine

- Pack: light-film · Tags: grain, film · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: amount [2-40, 10]
- Replaces: Film grain (look)
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
[0:v]noise=c0s=$[amount]:c0f=t+u[v]
~~~

#### ov.grain-16mm: Film Grain, 16mm

- Pack: retro · Tags: grain, 16mm, film · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: amount [10-120, 60]
- Note: Half-res grain upscaled gives 16mm-size clumps; added to luma only, chroma untouched.
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='128+$[amount]*(random(1)-0.5)*2',scale=$[W]:$[H]:flags=bilinear,format=yuv420p[g];[0:v]format=yuv420p[m];[m][g]blend=c0_expr='clip(A+(B-128)*0.6,0,255)':c1_expr='A':c2_expr='A':shortest=1[v]
~~~

#### ov.dust: Dust and Scratches

- Pack: retro · Tags: dust, scratches, old film · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: amount [0.2-4, 1]
- Replaces: Dust and scratches
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='255*(lt(random(1),0.0006*$[amount])+lt(abs(X-W*(0.5+0.35*sin(floor(T*3)*12.9898))),0.8)*gt(sin(floor(T*3)*78.233),0.3))',gblur=sigma=0.7,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=0.7:shortest=1,format=yuv420p[v]
~~~

#### ov.bokeh-gold: Bokeh, Gold

- Pack: light-film · Tags: bokeh, gold, worship · Default duration: clip length · Mobile: M1 · V-Effects: partial
- Params: opacity [0.1-1, 0.5]
- Replaces: Bokeh, gold
- Note: Quarter-res render, upscaled; four soft discs drifting.
- V-Effects gap: ellipse shapes are native; the soft edge needs a blur effect

~~~
nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='255*min(1,exp(-(pow(X-W*(0.2+0.05*sin(T*0.5)),2)+pow(Y-H*0.3,2))/(W*W*0.004))+exp(-(pow(X-W*0.7,2)+pow(Y-H*(0.5+0.05*cos(T*0.4)),2))/(W*W*0.006))+exp(-(pow(X-W*(0.45+0.04*cos(T*0.3)),2)+pow(Y-H*0.75,2))/(W*W*0.003))+exp(-(pow(X-W*0.85,2)+pow(Y-H*(0.15+0.03*sin(T*0.6)),2))/(W*W*0.002)))',format=gbrp,colorchannelmixer=rr=1:gg=0.82:bb=0.45,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.letterbox: Letterbox 2.39

- Pack: cinematic · Tags: letterbox, cinematic, bars · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: bar [0.02-0.3, 0.12]
- Note: Static alpha: render one PNG and loop it in production.

~~~
color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*bitor(lt(Y,H*$[bar]),gt(Y,H*(1-$[bar])))'[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.letterbox-in: Letterbox Slide In

- Pack: cinematic · Tags: letterbox, intro · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: bar [0.02-0.3, 0.12]; din [0.2-3, 0.8 s]
- Note: Production: two black colour strips overlaid with y expressions (cheaper than geq).

~~~
color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*bitor(lt(Y,H*$[bar]*min(1,T/$[din])),gt(Y,H*(1-$[bar]*min(1,T/$[din]))))'[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.gold-frame: Gold Frame

- Pack: sermon-essentials · Tags: frame, gold, border · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: inset [0.01-0.1, 0.035]; th [1-20, 5 px]
- Replaces: Gold frame

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawbox=x=iw*$[inset]:y=ih*$[inset]:w=iw*(1-2*$[inset]):h=ih*(1-2*$[inset]):color=0xF0D05A:t=$[th]:replace=1[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.scanlines: Scanlines

- Pack: retro · Tags: scanlines, crt, vhs · Default duration: clip length · Mobile: M1 · V-Effects: partial
- Params: gap [2-12, 4 px]; dark [0.05-0.8, 0.3]
- V-Effects gap: possible as many thin shape layers, but a shader/pattern fill is the sane route

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawgrid=w=iw:h=$[gap]:t=1:c=black@$[dark]:replace=1[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.rec-frame: Camera REC Frame

- Pack: retro · Tags: camera, rec, vlog · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: none

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawbox=x=iw*0.06:y=ih*0.05:w=iw*0.12:h=4:color=white:t=fill:replace=1,drawbox=x=iw*0.06:y=ih*0.05:w=4:h=iw*0.12:color=white:t=fill:replace=1,drawbox=x=iw*0.82:y=ih*0.95-4:w=iw*0.12:h=4:color=white:t=fill:replace=1,drawbox=x=iw*0.94-4:y=ih*0.95-iw*0.12:w=4:h=iw*0.12:color=white:t=fill:replace=1,drawtext=fontfile='$[SYMFONT]':text='● REC':fontcolor=red:fontsize=h*0.03:x=w*0.7:y=h*0.06:alpha='lt(mod(t,1),0.6)',drawtext=fontfile='$[FONT]':text='%{pts\:hms}':fontcolor=white:fontsize=h*0.022:x=w*0.06:y=h*0.92[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.vhs-osd: VHS Play Screen

- Pack: retro · Tags: vhs, 90s, osd · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: none
- Preview text: JAN. 04 2027
- Note: Font VT323 (OFL). TF1 = date text, default today like 'JAN. 04 2027'.

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawtext=fontfile='$[FONT]':text='PLAY':fontcolor=white:fontsize=h*0.035:x=w*0.07:y=h*0.07:shadowx=3:shadowy=0:shadowcolor=0x00FFFF@0.6,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.03:x=w*0.07:y=h*0.9[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

#### ov.snow: Gentle Snow

- Pack: light-film · Tags: snow, winter, christmas · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: amount [0.2-4, 1]
- Note: scroll keeps moving frame 1's random field, so flakes drift instead of flickering.
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='255*lt(random(1),0.0015*$[amount])',gblur=sigma=1.2,scroll=vertical=-0.004:horizontal=0.001,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=0.9:shortest=1,format=yuv420p[v]
~~~

#### ov.confetti: Confetti

- Pack: shorts-energy · Tags: confetti, celebrate, new year, baptism · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: none
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W3]x$[H3]:r=$[FPS],format=gbrp,geq=r='255*lt(random(1),0.003)':g='255*lt(random(1),0.003)':b='255*lt(random(1),0.003)',scroll=vertical=-0.01,scale=$[W]:$[H]:flags=neighbor[c];[0:v]format=gbrp[bg];[bg][c]blend=all_mode=lighten:shortest=1,format=yuv420p[v]
~~~

#### ov.god-rays: God Rays

- Pack: light-film · Tags: rays, heaven, light, worship · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.1-1, 0.45]; ox [0-1, 0.5]; oy [-0.3-0.5, -0.05]; rays [4-30, 14]
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='255*pow(max(0,sin(atan2(Y-H*$[oy],X-W*$[ox])*$[rays]+T*0.3)),6)*exp(-hypot(X-W*$[ox],Y-H*$[oy])/(W*0.9))',gblur=sigma=2,format=gbrp,colorchannelmixer=rr=1:gg=0.93:bb=0.75,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.haze: Stage Haze

- Pack: light-film · Tags: haze, fog, stage, worship · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: opacity [0.05-0.8, 0.3]; seed [1-99, 5]
- Replaces: Stage haze
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
gradients=s=$[W]x$[H]:c0=0x999999:c1=black:type=radial:speed=0.005:seed=$[seed]:r=$[FPS],gblur=sigma=40,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.light-sweep: Light Sweep

- Pack: light-film · Tags: sweep, shine · Default duration: clip length · Mobile: M1 · V-Effects: gap · SonduckFilm technique
- Params: opacity [0.1-1, 0.5]; speed [0.2-3, 0.8]
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='255*exp(-pow((X+0.5*Y-mod(T*$[speed],2)*W+0.5*W)/(W*0.06),2))',gblur=sigma=3,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=$[opacity]:shortest=1,format=yuv420p[v]
~~~

#### ov.sparkles: Sparkles

- Pack: light-film · Tags: sparkle, magic, gold · Default duration: clip length · Mobile: M1 · V-Effects: gap
- Params: none
- V-Effects gap: procedural texture: needs a 'shader' layer (SkSL runtime effect) or an 'effects' stack

~~~
nullsrc=s=$[W3]x$[H3]:r=$[FPS],format=gray,geq=lum='255*lt(random(1),0.0008)',gblur=sigma=0.8,lagfun=decay=0.85,format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity=0.9:shortest=1,format=yuv420p[v]
~~~

#### ov.vignette-dark: Dark Vignette

- Pack: minimal · Tags: vignette · Default duration: clip length · Mobile: M1 · V-Effects: native
- Params: amount [0.1-1, 0.7]
- Note: Static alpha: render once.

~~~
color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*$[amount]*min(1,pow(hypot((X-W/2)/(W/2),(Y-H/2)/(H/2))/1.3,2.2))'[ov];[0:v][ov]overlay=format=auto:shortest=1[v]
~~~

### 7.8 Stickers and shapes: 6 items

#### st.arrow: Pointer Arrow

- Pack: shorts-energy · Tags: arrow, pointer · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[SYMFONT]':text='➜':fontcolor=0xF0D05A:fontsize=h*0.1:x='w*0.55+w*0.02*sin(2*PI*t*2)':y=h*0.45:borderw=4:bordercolor=black,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### st.check: Check Mark

- Pack: shorts-energy · Tags: check, yes · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; din [0.05-0.6, 0.25 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[SYMFONT]':text='✔':fontcolor=0x35C759:fontsize='h*0.12*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x=(w-tw)/2:y=(h-th)/2,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### st.x-mark: Red X

- Pack: shorts-energy · Tags: no, wrong · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; din [0.05-0.6, 0.25 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[SYMFONT]':text='✘':fontcolor=0xFF3B30:fontsize='h*0.12*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x=(w-tw)/2:y=(h-th)/2,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### st.cross: Cross

- Pack: sermon-essentials · Tags: cross, faith · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[SYMFONT]':text='✝':fontcolor=0xF0D05A:fontsize=h*0.14:x=(w-tw)/2:y=h*0.2:borderw=3:bordercolor=black@0.5,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### st.heart-pop: Heart Pop

- Pack: sermon-essentials · Tags: heart, love · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]; din [0.05-0.6, 0.3 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawtext=fontfile='$[SYMFONT]':text='❤':fontcolor=0xFF2D55:fontsize='h*0.12*(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))':x=(w-tw)/2:y=(h-th)/2,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

#### st.underline: Underline Swipe

- Pack: shorts-energy · Tags: underline, highlight · Default duration: 3 s · Mobile: M1 · V-Effects: native
- Params: AT [0-600, 0.3 s]; LEN [0.5-15, 3 s]; fin [0.05-1.5, 0.35 s]; fout [0.05-1.5, 0.35 s]

~~~
color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,drawbox=x=iw*0.15:y=ih*0.62:w=iw*0.7:h=ih*0.012:color=0xF0D05A:t=fill:replace=1,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(X,W*0.15+W*0.7*min(1,T/0.35))',fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]
~~~

## 8. Mobile implementation (iOS and Android)

Primary path: the V-Effects Skia compositor (PR #115) renders every **native** item on both phones; the phone export composes Skia-drawn RGBA layers over the video.
- **iOS** (`IosExport.cs` today uses `AVAssetExportSession`): move to a custom `AVVideoCompositing` (`AVMutableVideoComposition.CustomVideoCompositorClass`) that receives source `CVPixelBuffer`s, wraps them as Skia images and draws the veffect stack. Two-track compositions handle overlap transitions (A and B on alternating tracks, exactly as the timeline already lays them out). Until the effects stack lands, looks can use Core Image: `CIColorCube` (load the same .cube data), `CIGaussianBlur`, `CIPageCurlTransition` for tr.page-turn, `CIDissolveTransition`, `CIBarsSwipeTransition`.
- **Android** (Media3 Transformer 1.5.1): `OverlayEffect` with a `BitmapOverlay` that draws the Skia frame (the pattern `TimedTextOverlay` already uses); `MatrixTransformation` for zoom/shake (time-varying via `getGlMatrixArray(presentationTimeUs)`); `SingleColorLut.createFromCube` for looks; custom `GlShaderProgram` for gap items later. Media3 1.5 has no built-in overlap transitions: ship **cut-based** transitions first (`overlap: false` items and the whip/zoom/spin/flash/glitch family implemented as A-out + B-in effects on each side of a hard cut), and overlap transitions once the multi-sequence compositor is wired (Media3 `Composition` with two `EditedMediaItemSequence`s). Until then the mobile gallery hides overlap-only transitions rather than faking them.
- Mobile tiers in §7: **M1** = 189 items for the first mobile release, **M2** = 7 later (tr.ink-bleed, tr.squeeze, tr.luma-reveal, ti.write-on, fx.rewind, fx.tilt-shift, fx.split-2). The phone gallery filters by tier; desktop shows everything.

## 9. UI integration (Direction B Card Gallery)

Follows the selected design (Page df789ba1, tokens in `EffectsTokens.cs`): 70 px icon rail, 640 px library, 166x93 cards (radius 12), inspector 340 px, pack store, gold focus ring, reduced-motion fallbacks.
- **Cards.** Each card shows the effect applied to the **user's selected clip** (WPF already binds `LibPreview.BindFootage`); hover plays a 2 s loop, horizontal mouse position scrubs it (existing `ScrubCard`). Titles render the user's own text when a clip has a transcript line selected. No clip selected: use the build-time preview from a Ryan-owned clip (§11.3). Badges: "2 clips" for transitions, "Mobile later" hidden on phones.
- **Favorites and recents.** Existing star + `LibraryFavorites`/`LibraryRecents` settings; add item ids, keep `legacyIds` so old favorites resolve.
- **Apply.** Desktop: drag onto a clip (effect, look, title at drop time), onto a cut (transition; the cut highlights gold while dragging), or onto the title track; double-click applies to the selection or at the playhead. Multi-select applies to every selected clip; "Apply to all cuts" for transitions. Mobile: tap a card to preview on the clip in the viewer, tap "Apply"; transitions show a white square between clips like CapCut.
- **Parameter sheet.** Built from `params` (slider for number/seconds with the unit, colour swatch row with gold default + brand colours, text field with live wrap preview, font picker limited to bundled fonts, segmented control for enums). Desktop: in the inspector. Mobile: bottom sheet at 45% height with "Reset" and "Apply to all".
- **Avalonia.** Port `EffectsGalleryUi`'s layout to an Avalonia `UserControl` in `CutPro.Desktop` (rail, library, inspector) reading the same `EffectsCatalog` + pack JSON; previews via the V-Effects compositor (Skia) instead of WPF bitmaps.
- **WPF.** Keep `EffectsGalleryUi.cs`; swap its data source to the new catalog; render previews through `EffectTemplate` (ffmpeg) or, once PR #115 lands, the Skia compositor for native items.
- **Search, chips, packs.** §4. Pack store shows the 9 free packs as "Installed".
- **Accessibility.** Keep the existing self-checks (contrast, ring, reduce motion); strobe and flash items show a photosensitivity note and cap strobe at 3 Hz unless confirmed.

## 10. Color look math (exact)

Each look is a list of ops applied in order to normalised RGB (0-1), clamped to [0,1] after every op, sampled on a 33^3 grid with R varying fastest, written as a `.cube` with `DOMAIN_MIN 0 0 0 / DOMAIN_MAX 1 1 1` and applied with `lut3d=interp=tetrahedral` (desktop), `CIColorCube` (iOS), `SingleColorLut` (Android) or a Skia LUT effect. The ops per look are in §7.6 and `catalog.json` (`lutOps`). Reference implementation (`luts.py`, port to C# `LookLut.Generate(ops, 33)` and unit-test 10 fixed samples per look against this script):

~~~python
# Exact math for V-Edit procedural looks. Output: 33^3 .cube, R fastest, domain 0..1.
import os
def clamp(x): return 0.0 if x < 0 else 1.0 if x > 1 else x
def luma(r,g,b): return 0.2126*r + 0.7152*g + 0.0722*b
def sig(z):
    import math
    return 1/(1+math.exp(-z))
def apply(ops, r, g, b):
    c = [r,g,b]
    for op in ops:
        k = op[0]
        if k == "temp":
            t = op[1]; c = [c[0]*(1+0.18*t), c[1]*(1+0.04*t), c[2]*(1-0.18*t)]
        elif k == "split":
            S, a_s, Hh, a_h = op[1], op[2], op[3], op[4]
            L = luma(*c); ws = (1-L)**2; wh = L**2
            ms = sum(S)/3; mh = sum(Hh)/3
            c = [c[i] + a_s*ws*(S[i]-ms) + a_h*wh*(Hh[i]-mh) for i in range(3)]
        elif k == "contrast":
            kk = op[1]
            if kk > 1e-3:
                lo, hi = sig(-kk/2), sig(kk/2)
                c = [(sig(kk*(x-0.5))-lo)/(hi-lo) for x in c]
            elif kk < -1e-3:
                c = [x + (0.5-x)*(-kk)*0.05 for x in c]
        elif k == "sat":
            L = luma(*c); c = [L + op[1]*(x-L) for x in c]
        elif k == "lift":
            c = [c[i] + op[1][i]*(1-c[i]) for i in range(3)]
        elif k in ("gamma", "chan_gamma"):
            c = [max(c[i],0)**(1/op[1][i]) for i in range(3)]
        elif k == "fade":
            c = [op[1] + x*(1-op[1]) for x in c]
        elif k == "cap":
            c = [x*op[1] for x in c]
        elif k == "mono":
            w = op[1]; m = w[0]*c[0]+w[1]*c[1]+w[2]*c[2]; c = [m,m,m]
        elif k == "mixmono":
            L = luma(*c); c = [x + (L-x)*op[1] for x in c]
        elif k == "tintmono":
            c = [c[i]*op[1][i] for i in range(3)]
        else:
            raise ValueError(k)
        c = [clamp(x) for x in c]
    return c
def write_cube(path, title, ops, n=33):
    with open(path, "w") as f:
        f.write('TITLE "%s"\nLUT_3D_SIZE %d\nDOMAIN_MIN 0 0 0\nDOMAIN_MAX 1 1 1\n' % (title, n))
        for bi in range(n):
            for gi in range(n):
                for ri in range(n):
                    o = apply(ops, ri/(n-1), gi/(n-1), bi/(n-1))
                    f.write("%.6f %.6f %.6f\n" % tuple(o))
if __name__ == "__main__":
    import sys; sys.path.insert(0, os.path.dirname(__file__))
    from catalog import ITEMS
    os.makedirs("luts", exist_ok=True)
    for it in ITEMS:
        if it["category"] == "color-look":
            write_cube("luts/%s.cube" % it["id"], it["name"], it["lutOps"])
    print("ok")

~~~

## 11. Performance and previews

### 11.1 Desktop
Measured on the build box (FFmpeg 7.1, 540x960, 3 s, including x264 ultrafast): median 0.29 s per item; slowest fx.sketch 3.9 s, an.light-sweep 3.7 s, ov.vignette-dark 2.1 s, ov.letterbox-in 1.8 s, st.underline 1.8 s, ti.write-on 1.8 s (all geq). Rules: segment rendering (§6.3); static alpha masks (letterbox, vignette, tilt-shift) rendered once to PNG and looped; geq layers cropped to the text box; procedural overlays rendered at 1/2-1/4 resolution and upscaled (already in the templates). At 1080x1920 expect roughly 4x these times for the geq items only.

### 11.2 Mobile
Preview: draw at viewer resolution (about 540x960) and at most 30 fps; effects with `mobile: M2` or gap status are hidden. Export: full resolution through the platform pipeline (§8); Skia layers are cached per frame when static (`VEffectCache`). Budget: a 60 s 1080x1920 Short with captions, one look, 6 punch-ins and 4 transitions should export in under 1.5x real time on an iPhone 15 Pro and under 3x on a mid Android; measure in the device CI job and fail above 2x/4x.

### 11.3 Preview generation (real footage only)
Build-time job renders every item to `previews/<id>.mp4` (360x640, 2 s, H.264 CRF 28, no audio, about 60-120 KB) plus a JPG poster, from a **Ryan-owned clip** with no bystanders (see decision 1), and uploads them with the pack (about 15-20 MB for 196). The app streams a preview on first hover/tap and caches it. Once a user has a clip selected, previews render live from that clip instead (desktop ffmpeg or Skia; mobile Skia only for native items, poster fallback otherwise).

## 12. Build plan

Order (each a PR, auto-merged when CI is green):
1. **Core data** (`CutPro.Core/Effects`): `EffectDef` + `effects.json` loader, `EffectTemplate` (tokens, lint, FreeType wrap), `LookLut` generator, import `catalog.json` as the 9 built-in packs, `legacyIds`, search/synonyms. Port `eq` out of `Looks.cs`/`Toon.cs`/`NodeComp.cs`. CI: render check (§13) on Linux and on macOS with the bundled LGPL ffmpeg.
2. **V-Effects alignment** (after PR #115 merges): write the 102 native items as `.veffect` files (generator from `catalog.py`, starting from the 9 samples), add `clipA/clipB` sources and `kind`, then the effects stack + LUT + shader layer proposals (gaps 1-3) so looks and overlays move to Skia too.
3. **Avalonia Card Gallery** (Mac + Windows): rail, library, inspector, parameter sheet, drag to clip/cut/track, favorites/recents, live previews via Skia.
4. **WPF Card Gallery**: switch `EffectsGalleryUi` to the new catalog, keep its UI; exporter uses `EffectTemplate`; remap old cards.
5. **Mobile**: Effects button opens the B gallery as a bottom sheet (3-column cards), M1 items only; iOS custom compositor + Android OverlayEffect/Matrix/LUT; cut-based transitions first; then overlap transitions on Android.
6. **Previews + pack hosting**: render/upload preview MP4s, pack zips and `catalog.json` v2 to the releases blob.

## 13. Test plan

1. **Render every item in CI** (`tools/effects/validate.py`, ported or called from `CutPro.Core.Check`): two real 3 s 540x960 clips (Ryan-owned; PR #115 already commits `tests/veffects/short-portrait.mp4` and `tbs-clip.mp4`, reuse them), every item at default params with its preview text. Fail on non-zero exit or **any** stderr line at `-v error`.
2. **Frame checks per item** at 3 sample times inside the effect window (transitions at 30/50/70% of D): output must differ from the input at the same time (mean absolute RGB difference > 0.6 at 270x480; for transitions from both A and B), must not be black (mean luma > 12) and must not be flat (luma SD > 6) in at least one sample. Current result: 196/196 pass.
3. **Lint**: forbidden-filter list (§6.5), `drawbox/drawgrid` on RGBA layers have `replace=1`, no `st(/ld(` in xfade expressions, screen/lighten blends preceded by `format=gbrp`, unknown `$[tokens]`.
4. **Mac LGPL job**: run step 1 with `/Applications/V-Edit.app/Contents/MacOS/ffmpeg` from the built DMG (the mac-beta smoke test already builds it). All 43 filters were confirmed present in FFmpeg 9.1 on Jan 2.
5. **Skia vs ffmpeg parity** for native items: render both, compare at 3 times; PSNR > 28 dB (fonts and antialiasing differ slightly), and the V-Effects self-test loads every `.veffect`.
6. **LUT tests**: 10 fixed RGB samples per look equal `luts.py` within 1e-5; identity look round-trips.
7. **Generator tests**: typewriter and word-by-word emit the right drawtext count and enable windows; FreeType wrap keeps every verse line <= box width.
8. **Contact sheets** (`sheets.py`) attached to the CI run for a human look. Sheets for this spec: `sheet0.png`-`sheet4.png` beside it.
9. **UI tests**: existing `EffectsSelfCheck` updated (item count >= 190, every item in a free pack, search synonyms, legacy id resolution), Avalonia/WPF gallery screenshot tests in Black and Gold light/dark, mobile gallery screenshot tests on iPhone SE and Pro Max and Android.

## 14. Decisions for Ryan

1. **Preview and CI footage.** Previews must come from real footage. The park clips used for validation show members of the public (an adult and a child). Pick a Ryan-owned clip without bystanders (him speaking, a sanctuary or outdoor scene) to publish in the repo and the preview packs, or approve the two clips PR #115 already committed.
2. **Text behind subject** (SonduckFilm's Rotobrush trick): needs on-device person segmentation (Apple Vision, ML Kit, or an ONNX model on desktop) and the reserved `cutout` layer. Recommended as the first V-Effects Phase-2 feature; needs a mockup choice first per Ryan's rule for new UI.
3. **Premium packs**: deferred by Ryan; the format is ready (`tier`).
4. No other item needs a mockup: all of them slot into the already chosen Card Gallery.
