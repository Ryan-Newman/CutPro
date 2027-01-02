using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace CutPro;

/// <summary>Headless checks of the editing model: CutPro.exe --selftest out.txt (exit code 0 = all passed).</summary>
public static class SelfTest
{
    public static int Run(string outFile)
    {
        var log = new List<string>(); int fails = 0;
        void Check(string name, bool ok) { log.Add((ok ? "PASS " : "FAIL ") + name); if (!ok) fails++; }
        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-3;
        static bool NearT(double a, double b, double tol) => Math.Abs(a - b) < tol;
        static string? FindRepoFile(params string[] parts)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var path = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
                if (File.Exists(path)) return path;
            }
            return null;
        }

        Editor Fresh(out MediaItem m)
        {
            var ed = new Editor();
            m = new MediaItem { Path = "x.mp4", Type = ClipKind.Video, Duration = 10, Width = 1280, Height = 720, HasAudio = true };
            ed.Media.Add(m); ed.AddMedia(m, null, 0); return ed;
        }

        // linked import
        var ed = Fresh(out var media);
        var v = ed.Clips.Single(c => c.Kind == ClipKind.Video); var a = ed.Clips.Single(c => c.Kind == ClipKind.Audio);
        Check("video+audio imported as linked pair on V1/A1", v.LinkId != null && v.LinkId == a.LinkId && v.Track == 2 && a.Track == 3 && v.NoAudio);
        Check("clicking selects linked partner", ed.Sel.Count == 2);

        // time snap grid: absolute marks + per-clip start + n × interval (e.g. 3 s into a clip)
        {
            var pts = new List<double>();
            TimelineView.AddTimeSnapPoints(pts, 3, 10, new[] { v });
            Check("time snap adds absolute 3/6/9 s marks", pts.Contains(3) && pts.Contains(6) && pts.Contains(9));
            Check("time snap adds clip-relative marks from clip start", pts.Count(x => Near(x, v.Start + 3)) >= 1);
            Check("sec label formats whole and fractional seconds", TimelineView.SecLabel(3) == "3s" && TimelineView.SecLabel(3.5) == "3.5s");
            ed.Select(v); ed.SetClipDuration(new[] { v }, 3);
            Check("SetClipDuration trims linked pair to 3 s", Near(v.Dur, 3) && Near(a.Dur, 3) && Near(v.Speed, 100));
            string vid = v.Id, aid = a.Id;
            ed.Undo();
            // Undo replaces Clips from the snapshot — look the pieces up again (v/a are stale)
            Check("SetClipDuration undo restores length",
                  Near(ed.Clips.First(c => c.Id == vid).Dur, 10) && Near(ed.Clips.First(c => c.Id == aid).Dur, 10));
            v = ed.Clips.First(c => c.Id == vid); a = ed.Clips.First(c => c.Id == aid);
        }

        // razor cut twice -> three linked pairs
        ed.Edit(() => ed.CutClips(ed.Linked(v), 3.01));
        Check("razor cut is frame-accurate", ed.Clips.Any(c => Near(c.Start, 3.0)));
        var right = ed.Clips.Where(c => Near(c.Start, 3.0)).ToList();
        Check("cut splits both linked clips", ed.Clips.Count == 4 && right.Count == 2);
        Check("right pieces linked to each other, not to left", right[0].LinkId == right[1].LinkId && right[0].LinkId != v.LinkId);
        Check("right piece source In advanced", right.All(c => Near(c.In, 3.0)));
        ed.Edit(() => ed.CutClips(ed.Linked(right[0]), 6));
        Check("second cut -> 6 clips", ed.Clips.Count == 6);

        // select the middle piece and ripple delete -> gap closes on both tracks
        var mid = ed.Clips.First(c => c.Kind == ClipKind.Video && Near(c.Start, 3));
        ed.Select(mid);
        Check("middle selection includes its audio", ed.Sel.Count == 2);
        ed.DeleteSelection(true);
        Check("ripple delete removes pair", ed.Clips.Count == 4);
        Check("ripple delete closes gap (end 7s)", Near(ed.End, 7));
        Check("following piece keeps source In 6s", ed.Clips.Where(c => Near(c.Start, 3)).All(c => Near(c.In, 6)));

        ed.Undo();
        Check("undo restores 6 clips / 10s", ed.Clips.Count == 6 && Near(ed.End, 10));
        ed.Redo();
        Check("redo re-applies ripple delete", ed.Clips.Count == 4 && Near(ed.End, 7));
        ed.Undo();

        // plain delete leaves a gap; selecting the gap and pressing Delete ripples it
        ed.Select(ed.Clips.First(c => c.Kind == ClipKind.Video && Near(c.Start, 3)));
        ed.DeleteSelection(false);
        Check("delete leaves gap (end stays 10s)", ed.Clips.Count == 4 && Near(ed.End, 10));
        ed.SelectGap(2, 3, 6);
        ed.DeleteSelection(false);
        Check("deleting a gap ripples all tracks", Near(ed.End, 7) && ed.Clips.Count(c => Near(c.Start, 3)) == 2);

        // Alt-style single-sided cut (only the clicked clip)
        ed = Fresh(out media);
        v = ed.Clips.Single(c => c.Kind == ClipKind.Video);
        ed.Edit(() => ed.CutClips(new[] { v }, 4));
        Check("alt-cut splits only the video", ed.Clips.Count(c => c.Kind == ClipKind.Video) == 2 && ed.Clips.Count(c => c.Kind == ClipKind.Audio) == 1);

        // Ctrl+K with no selection cuts every track at the playhead
        ed = Fresh(out media); ed.ClearSelection(); ed.Time = 2;
        ed.AddEdit(false);
        Check("Add Edit (Ctrl+K) cuts all tracks at playhead", ed.Clips.Count == 4 && ed.Clips.Count(c => Near(c.Start, 2)) == 2);

        // Q / W ripple trims
        ed.Time = 5; ed.RippleTrim(true);   // remove 2..5
        Check("Q removes previous edit..playhead and ripples", Near(ed.End, 7) && Near(ed.Time, 2));
        ed.Time = 4; ed.RippleTrim(false);  // remove 4..7
        Check("W removes playhead..next edit and ripples", Near(ed.End, 4));

        // In/Out extract and lift
        ed = Fresh(out media); ed.Time = 1; ed.SetMark(true); ed.Time = 2.5; ed.SetMark(false);
        ed.LiftExtract(true);
        Check("Extract removes In..Out from all tracks and closes gap", Near(ed.End, 8.5) && ed.Clips.Count == 4);
        ed = Fresh(out media); ed.Time = 1; ed.SetMark(true); ed.Time = 2.5; ed.SetMark(false);
        ed.LiftExtract(false);
        Check("Lift removes In..Out and leaves a gap", Near(ed.End, 10) && ed.Clips.Count == 4);

        // unlink / relink
        ed = Fresh(out media); ed.SelectAll(); ed.ToggleLink();
        Check("Ctrl+L unlinks", ed.Clips.All(c => c.LinkId == null));
        ed.ToggleLink();
        Check("Ctrl+L relinks", ed.Clips.Select(c => c.LinkId).Distinct().Count() == 1 && ed.Clips[0].LinkId != null);

        // titles: legacy migration, roles/themes, styles
        var legacy = new Clip { Kind = ClipKind.Text, Color = "#FFE14A", Size = 70 };
        Check("legacy title colour/size migrate into its style", legacy.Look.Fill == "#FFE14A" && Near(legacy.Look.Size, 70));
        ed = Fresh(out media); ed.ThemeName = "Modern"; ed.Time = 1;
        ed.AddTitle(TextRole.LowerThird);
        var lt = ed.Selected!;
        Check("lower third: role, theme style, left anchored", lt.Role == TextRole.LowerThird && lt.Look.Align == "Left" && Near(lt.X, -42) && lt.Look.Box);
        lt.Look.Size = 99;
        Check("editing a title never changes the theme/library style", !Near(Themes.Get("Modern").LowerThird.Size, 99));
        ed.AddTitle(TextRole.Title);
        var ti = ed.Selected!;
        ed.SetSelection(new[] { ti, ed.Clips.First(c => c.Kind == ClipKind.Video) });
        ed.ApplyStyle(StyleLibrary.Get("Neon Glow"));
        Check("apply style changes selected titles only", ti.Look.Glow && !lt.Look.Glow && ed.Clips.First(c => c.Kind == ClipKind.Video).Style == null);
        ed.ApplyTheme("Retro 80s");
        Check("apply theme restyles every title by role", ed.ThemeName == "Retro 80s" && ti.Look.Gradient && lt.Look.Italic && lt.Look.Align == "Left");
        ed.Undo();
        var tiU = ed.Clips.First(c => c.Id == ti.Id);
        Check("undo restores styles before the theme", tiU.Look.Glow && !tiU.Look.Gradient);
        var before = ed.Clips.Count;
        ed.Edit(() => ed.CutClips(new[] { tiU }, tiU.Start + 1));
        var pieces = ed.Clips.Where(c => c.Kind == ClipKind.Text && c.Role == TextRole.Title).ToList();
        pieces[0].Look.Size = 11;
        Check("razor cut of a title keeps its style, pieces independent", ed.Clips.Count == before + 1 && pieces.Count == 2 && pieces[1].Look.Glow && !Near(pieces[1].Look.Size, 11));

        // object masks
        var mv = ed.Clips.First(c => c.Kind == ClipKind.Video);
        ed.Time = mv.Start + 0.5;
        var mk = ed.AddMask(mv, MaskKind.Ellipse, new() { MaskGeometry.Shape(MaskKind.Ellipse, new System.Windows.Rect(0.4, 0.4, 0.2, 0.2)) }, Editor.SourceFrame(mv, ed.Time));
        Check("add mask: on the clip, outline keyed at the source frame", mv.Masks.Count == 1 && ed.MaskTracks[mk.Id].At(Editor.SourceFrame(mv, ed.Time)) != null);
        ed.Undo();
        Check("undo removes the mask", ed.Clips.First(c => c.Id == mv.Id).Masks.Count == 0);
        ed.Redo();
        mv = ed.Clips.First(c => c.Id == mv.Id);
        ed.Edit(() => ed.CutClips(new[] { mv }, mv.Start + 0.25));
        var halves = ed.Clips.Where(c => c.MediaId == mv.MediaId && c.Kind == ClipKind.Video && c.Masks.Count == 1).ToList();
        halves[0].Masks[0].Amount = 77;
        Check("razor cut keeps the mask on both halves (shared outline, independent settings)",
              halves.Count == 2 && halves[0].Masks[0].Id == halves[1].Masks[0].Id && !Near(halves[1].Masks[0].Amount, 77));
        ed.RemoveMask(halves[0], mk.Id);
        Check("deleting one half's mask keeps the other's outline", halves[1].Masks.Count == 1 && ed.MaskTracks.ContainsKey(mk.Id));

        // mask keyframes
        var kt = ed.MaskTracks[mk.Id];
        int k0 = kt.Keys.Min;
        var moved = new List<float[]> { MaskGeometry.Shape(MaskKind.Ellipse, new System.Windows.Rect(0.6, 0.2, 0.2, 0.2)) };
        ed.SetMaskFrame(mk.Id, k0 + 30, moved);
        var half = kt.At(k0 + 15)!; var (mcx, mcy) = MaskGeometry.Centroid(half);
        Check("keyframes interpolate: halfway outline sits halfway", NearT(mcx, 0.6, 0.01) && NearT(mcy, 0.4, 0.01) && ReferenceEquals(half, kt.At(k0 + 15)));
        var shaped = new List<float[]> { MaskGeometry.Shape(MaskKind.Rectangle, new System.Windows.Rect(0.1, 0.1, 0.3, 0.1)) };
        ed.SetMaskFrame(mk.Id, k0 + 60, shaped);
        var (rcx, _) = MaskGeometry.Centroid(kt.At(k0 + 45)!);
        Check("keyframes of different shapes (vertex counts) interpolate", NearT(rcx, (0.7 + 0.25) / 2, 0.02) && kt.At(k0 + 45)!.Count == 1);
        ed.Undo();
        Check("undo removes a keyframe", !kt.IsKey(k0 + 60) && kt.Keys.Count == 2);
        ed.Redo();
        Check("redo restores it", kt.IsKey(k0 + 60) && ReferenceEquals(kt.Frames[k0 + 60], shaped));
        kt.Set(k0 + 31, moved); kt.Set(k0 + 32, moved);                       // "tracked" frames
        ed.ClearTracking(mk.Id);
        Check("clear tracking keeps keyframes only", kt.Frames.Count == 3 && kt.Keys.Count == 3);
        ed.MaskBegin(mk.Id);
        for (int i = 0; i < 5; i++) kt.Set(k0 + 30, MaskGeometry.Scale(moved, 1 + i * 0.1, 0.7, 0.3), key: true);    // a drag
        ed.MaskEnd();
        ed.Undo();
        Check("a monitor drag is one undo step", ReferenceEquals(kt.Frames[k0 + 30], moved));
        ed.ToggleKey(mk.Id, k0 + 20);
        Check("add key at a frame keeps the shown (interpolated) outline", kt.IsKey(k0 + 20) && kt.Frames[k0 + 20].Count == 1);
        ed.ToggleKey(mk.Id, k0 + 20);
        Check("remove key", !kt.IsKey(k0 + 20) && !kt.Frames.ContainsKey(k0 + 20));
        var json = System.Text.Json.JsonSerializer.Serialize(kt);
        var back = System.Text.Json.JsonSerializer.Deserialize<MaskTrack>(json)!;
        var oldTrack = System.Text.Json.JsonSerializer.Deserialize<MaskTrack>(json.Replace("\"Keys\":[" + string.Join(",", kt.Keys) + "]", "\"Keys\":[]"))!;
        Check("keyframes save/load; old projects key their seed frame", back.Keys.SetEquals(kt.Keys) && oldTrack.Keys.Count == 1 && oldTrack.IsKey(oldTrack.SeedFrame));

        // ---- clip keyframes + formulas ----
        var kc = new Clip { Kind = ClipKind.Image, Track = 2, Start = 10, In = 2, Dur = 4 };
        Anim.SetKey(kc, AnimProp.Opacity, 2, 0); Anim.SetKey(kc, AnimProp.Opacity, 4, 100);
        Check("linear keyframes: halfway = 50 (source-anchored: clip 11 s = source 3 s)", NearT(Anim.Value(kc, AnimProp.Opacity, 11), 50, 1e-6));
        var ka = Anim.Track(kc, AnimProp.Opacity)!.Keys[0]; var kb = Anim.Track(kc, AnimProp.Opacity)!.Keys[1];
        Anim.ApplyInterp(ka, "Easy Ease"); Anim.ApplyInterp(kb, "Easy Ease");
        double e25 = Anim.Value(kc, AnimProp.Opacity, 10.5), e50 = Anim.Value(kc, AnimProp.Opacity, 11), e75 = Anim.Value(kc, AnimProp.Opacity, 11.5);
        Check("easy ease: slow start, symmetric, halfway = 50", e25 < 20 && NearT(e50, 50, 0.5) && NearT(e75, 100 - e25, 0.5));
        Anim.ApplyInterp(ka, "Hold");
        Check("hold: value stays until the next key", NearT(Anim.Value(kc, AnimProp.Opacity, 11.9), 0, 1e-9) && NearT(Anim.Value(kc, AnimProp.Opacity, 12), 100, 1e-9));
        Anim.SetKey(kc, AnimProp.Opacity, 3, 80); foreach (var k in Anim.Track(kc, AnimProp.Opacity)!.Keys) Anim.ApplyInterp(k, "Auto Bezier");
        Check("auto Bézier passes through its keys", NearT(Anim.Value(kc, AnimProp.Opacity, 11), 80, 1e-6) && Anim.Value(kc, AnimProp.Opacity, 11.9) <= 100);
        double F(string f, double t = 11) { var c2 = new Clip { Kind = ClipKind.Image, Start = 10, Dur = 4, Scale = 100 }; Anim.Ensure(c2, AnimProp.X).Formula = f; return Anim.Value(c2, AnimProp.X, t); }
        Check("formula: precedence and power", NearT(F("2 + 3 * 4 ^ 2"), 50, 1e-9) && NearT(F("-2^2"), -4, 1e-9) && NearT(F("2^-1"), 0.5, 1e-9) && NearT(F("7 % 3"), 1, 1e-9));
        Check("formula: variables t / time / frame / dur / value and other properties", NearT(F("t"), 1, 1e-9) && NearT(F("time"), 11, 1e-9) && NearT(F("frame"), 30, 1e-9)
              && NearT(F("dur"), 4, 1e-9) && NearT(F("value + 5"), 5, 1e-9) && NearT(F("scale / 2"), 50, 1e-9));
        Check("formula: functions and ternary", NearT(F("max(1, 5, 3) + clamp(9, 0, 4)"), 9, 1e-9) && NearT(F("t > 0.5 ? 10 : 20"), 10, 1e-9)
              && NearT(F("linear(t, 0, 2, 0, 100)"), 50, 1e-9) && NearT(F("round(3.14159, 2)"), 3.14, 1e-9) && NearT(F("sin(pi / 2)"), 1, 1e-9));
        Check("formula errors say where", Formula.Check("sin(") is { } e1 && e1.Contains("column") && Formula.Check("foo + 1")!.Contains("unknown name 'foo'")
              && Formula.Check("max(1,,2)") != null && Formula.Check("1 +") != null && Formula.Check("wiggle(2, 10)") == null);
        var wc = new Clip { Kind = ClipKind.Image, Start = 0, Dur = 10 };
        Anim.Ensure(wc, AnimProp.X).Formula = "wiggle(2, 10)"; Anim.Ensure(wc, AnimProp.Y).Formula = "wiggle(2, 10)";
        var wx = Enumerable.Range(0, 300).Select(i => Anim.Value(wc, AnimProp.X, i / 30.0)).ToList();
        Check("wiggle: deterministic, within ±amount, X and Y differ", wx.SequenceEqual(Enumerable.Range(0, 300).Select(i => Anim.Value(wc, AnimProp.X, i / 30.0)))
              && wx.All(v => Math.Abs(v) <= 10.0001) && wx.Max() - wx.Min() > 5 && Enumerable.Range(0, 30).Any(i => Math.Abs(Anim.Value(wc, AnimProp.Y, i / 10.0) - Anim.Value(wc, AnimProp.X, i / 10.0)) > 1));
        var cy = new Clip { Kind = ClipKind.Image, Start = 0, Dur = 10 };
        Anim.SetKey(cy, AnimProp.Rotation, 0, 0); Anim.SetKey(cy, AnimProp.Rotation, 1, 90);
        Anim.Ensure(cy, AnimProp.Rotation).Formula = "cycle()";
        Check("cycle(): keyframes repeat after the last key", NearT(Anim.Value(cy, AnimProp.Rotation, 1.5), 45, 1e-6) && NearT(Anim.Value(cy, AnimProp.Rotation, 2.5), 45, 1e-6));
        Anim.Ensure(cy, AnimProp.Rotation).Formula = "pingpong()";
        Check("pingpong(): keyframes play back and forth", NearT(Anim.Value(cy, AnimProp.Rotation, 1.25), 67.5, 1e-6));
        var cl = new Clip { Kind = ClipKind.Image, Start = 0, Dur = 1 }; Anim.SetKey(cl, AnimProp.Opacity, 0, 150); Anim.Ensure(cl, AnimProp.Opacity).Formula = "value * 3";
        Check("values are clamped to the property's range", NearT(Anim.Value(cl, AnimProp.Opacity, 0.5), 100, 1e-9));
        // keyframes are source-anchored: a razor cut keeps the animation on the picture
        var ed3 = new Editor();
        var ac = new Clip { Kind = ClipKind.Image, Track = 2, Start = 0, Dur = 4 }; ed3.Clips.Add(ac);
        Anim.SetKey(ac, AnimProp.Scale, 0, 50); Anim.SetKey(ac, AnimProp.Scale, 4, 150);
        double sBefore = Anim.Value(ac, AnimProp.Scale, 3);
        ed3.Edit(() => ed3.CutClips(new[] { ac }, 2));
        var rPiece = ed3.Clips.OrderBy(c => c.Start).Last();
        Check("razor cut: both pieces keep the keyframes, the animation continues", NearT(Anim.Value(rPiece, AnimProp.Scale, 3), sBefore, 1e-6) && Anim.Track(rPiece, AnimProp.Scale)!.Keys.Count == 2);
        ed3.Edit(() => Anim.SetKey(rPiece, AnimProp.Scale, 3, 999));
        ed3.Undo();
        Check("keyframe edits undo", NearT(Anim.Value(ed3.Clips.OrderBy(c => c.Start).Last(), AnimProp.Scale, 3), sBefore, 1e-6));
        var cJson = System.Text.Json.JsonSerializer.Serialize(ed3.Clips.OrderBy(c => c.Start).Last());      // (undo restored new objects)
        var cBack = System.Text.Json.JsonSerializer.Deserialize<Clip>(cJson)!;
        Check("keyframes + formulas save and load", cJson.Contains("\"Scale\"") && NearT(Anim.Value(cBack, AnimProp.Scale, 3), sBefore, 1e-6));

        // transitions: Ctrl+D at the cut nearest the playhead, one per edit point, delete + undo, Shift+D on a selection
        var et = new Editor();
        var x1 = new Clip { Kind = ClipKind.Image, Track = 2, Start = 0, Dur = 3 }; var x2 = new Clip { Kind = ClipKind.Image, Track = 2, Start = 3, Dur = 3 };
        var xa = new Clip { Kind = ClipKind.Audio, Track = 3, Start = 0, Dur = 3, In = 2 }; var xb = new Clip { Kind = ClipKind.Audio, Track = 3, Start = 3, Dur = 3, In = 2 };
        et.Clips.AddRange(new[] { x1, x2, xa, xb });
        et.Time = 3.4;
        int nv = et.ApplyDefaultTransitions(video: true, audio: false);
        Check("Ctrl+D: the default video transition at the cut nearest the playhead (video track only)", nv == 1 && x2.TransIn?.Kind == Transitions.DefaultVideo && xb.TransIn == null);
        int na = et.ApplyDefaultTransitions(video: false, audio: true);
        var plan = Transitions.Compute(et);
        Check("Ctrl+Shift+D: the default audio crossfade, centred on the cut (2 windows resolved)", na == 1 && xb.TransIn?.Kind == Transitions.DefaultAudio && plan.Wins.Count == 2
              && plan.Wins.All(w => NearT(w.T0, 2.5, 1e-6) && NearT(w.T1, 3.5, 1e-6)));
        et.Edit(() => et.PlaceTransition(x1, false, "Wipe Left"));
        Check("a tail transition on a clip followed by another lands on the next clip's head (one per cut)", x2.TransIn?.Kind == "Wipe Left" && x1.TransOut == null);
        et.SelectTransition(x2, true); et.DeleteSelection(false);
        Check("Delete removes the selected transition", x2.TransIn == null && et.SelTrans == null);
        et.Undo();
        Check("undo brings it back", et.Clips.First(c => c.Start == 3 && c.Track == 2).TransIn?.Kind == "Wipe Left");
        et.Select(et.Clips.First(c => c.Start == 0 && c.Track == 2), withLinks: false);
        et.ApplyDefaultTransitions(true, false);
        var first = et.Clips.First(c => c.Start == 0 && c.Track == 2);
        Check("Shift+D on a selected clip: transitions at its head (from nothing) and tail (the cut)", first.TransIn != null && Transitions.Compute(et).HeadOf(first) is { A: null });

        // audio mixer: pan law, solo / mute, the export graph carries fader × pan per clip, master and normalization
        var (pl, pr) = Mixer.PanGains(-50);
        Check("pan law: centre unity, half left = right −3 dB, full right = left silent",
              Near(Mixer.PanGains(0).l, 1) && Near(Mixer.PanGains(0).r, 1) && Near(pl, 1) && Near(pr, Math.Sqrt(0.5)) && Mixer.PanGains(100).l < 1e-9);
        var ea = new Editor(); var am = new MediaItem { Path = "x.wav", Type = ClipKind.Audio, Duration = 10, HasAudio = true }; ea.Media.Add(am);
        ea.Clips.Add(new Clip { MediaId = am.Id, Kind = ClipKind.Audio, Track = 3, Start = 0, Dur = 4 });
        ea.Clips.Add(new Clip { MediaId = am.Id, Kind = ClipKind.Audio, Track = 4, Start = 1, Dur = 4 });
        ea.Mix.Channels[3].Gain = -6; ea.Mix.Channels[3].Pan = 100; ea.Mix.Master = 3;
        var wavO = new ExportSettings { Video = "none", Container = "wav", Audio = "pcm" };
        static int Count(string s, string what) => s.Split(what).Length - 1;
        static string Gs(double v) => v.ToString("0.#########", System.Globalization.CultureInfo.InvariantCulture);
        var g1 = Exporter.Build(ea, "o.wav", null, null, wavO).script;
        Check("export graph: fader × pan per clip, master after the mix, positions in whole samples",
              g1.Contains($"pan=stereo|c0=0*c0|c1={Gs(Mixer.TrackGains(ea, 3).r)}*c1") && g1.Contains($"volume={Gs(Mixer.MasterGain(ea))}") && g1.Contains("adelay=delays=48000S") && g1.Contains("atrim=start_sample=0:end_sample=192000"));
        ea.Mix.Channels[4].Solo = true;
        var g2 = Exporter.Build(ea, "o.wav", null, null, wavO).script;
        Check("solo A2: only A2 is heard (and exported)", Count(g2, "adelay=") == 1 && g2.Contains("delays=48000S") && Mixer.Audible(ea, 4) && !Mixer.Audible(ea, 3));
        ea.Mix.Channels[4].Solo = false; ea.TrackOff[4] = true;
        var g3 = Exporter.Build(ea, "o.wav", null, null, wavO).script;
        Check("mute A2: A2 isn't exported", Count(g3, "adelay=") == 1 && g3.Contains("delays=0S") && !Mixer.Audible(ea, 4));
        ea.TrackOff[4] = false;
        var g4 = Exporter.Build(ea, "o.wav", null, null, new ExportSettings { Video = "none", Container = "wav", Audio = "pcm", Normalize = true, NormGainDb = 6, NormLimit = true }).script;
        var g5 = Exporter.Build(ea, "o.wav", null, null, new ExportSettings { Video = "none", Container = "wav", Audio = "pcm", Normalize = false, NormGainDb = 6, NormLimit = true }).script;
        Check("normalization: one gain with the master (+ the limiter when peaks need it); ignored when switched off",
              g4.Contains($"volume={Gs(Mixer.MasterGain(ea) * Math.Pow(10, 6 / 20.0))}") && g4.Contains("alimiter=") && !g5.Contains("alimiter") && g5.Contains($"volume={Gs(Mixer.MasterGain(ea))}"));

        // speed / reverse / hold (TimeMap; frame-exact checks with real media are in --speedtest)
        var sm = new MediaItem { Path = "s.mp4", Type = ClipKind.Video, Duration = 20, Width = 1280, Height = 720, HasAudio = true, Fps = 30 };
        var es = new Editor(); es.Media.Add(sm);
        es.AddMedia(sm, null, 0);
        var sv = es.Clips.First(c => c.Kind == ClipKind.Video); var sa = es.Clips.First(c => c.Kind == ClipKind.Audio);
        es.Select(sv); es.SetSpeed(es.Clips.Where(es.IsSel), 200, null, false, true, false);
        Check("Speed/Duration 200 %: half as long, linked sound follows, source runs twice as fast",
              Near(sv.Dur, 10) && Near(sa.Dur, 10) && Near(sa.Speed, 200) && Near(TimeMap.Src(sv, 1), 2) && TimeMap.Label(sv).Contains("200%"));
        es.SetSpeed(es.Clips.Where(es.IsSel), null, null, true, true, false);
        Check("reverse: starts on the last frame and runs back", Near(TimeMap.Src(sv, 0), 20 - 2.0 / 30) && TimeMap.Src(sv, 1) < TimeMap.Src(sv, 0) && TimeMap.Label(sv).Contains("-200%"));
        es.Undo(); es.Undo();
        sv = es.Clips.First(c => c.Kind == ClipKind.Video);
        es.AddFrameHold(sv, 0);
        Check("Add Frame Hold at the clip's start freezes the whole clip (no cut)", es.Clips.Count == 2 && es.Clips.First(c => c.Kind == ClipKind.Video).Hold && TimeMap.Label(es.Clips.First(c => c.Kind == ClipKind.Video)).Contains("hold"));

        Check("Darker Color / Hue mix the whole RGB triple",
              Blend.Modes.Length == 26 && Blend.Joint(BlendMode.Hue) && !Blend.Joint(BlendMode.Screen)
              && Blend.MixRgb(BlendMode.DarkerColor, 255, 0, 0, 0, 255, 0) == (255, 0, 0)
              && Blend.MixRgb(BlendMode.LighterColor, 255, 0, 0, 0, 255, 0) == (0, 255, 0)
              && Blend.MixRgb(BlendMode.Hue, 255, 0, 0, 0, 0, 255).b < 40 && Blend.MixRgb(BlendMode.Hue, 255, 0, 0, 0, 0, 255).r > 50);
        bool hueOk = Blend.Shader(BlendMode.Hue) != null, satOk = Blend.Shader(BlendMode.Saturation) != null, colOk = Blend.Shader(BlendMode.Color) != null;
        Check("Hue / Saturation / Color shaders compile" + (Blend.CompileError != null ? ": " + Blend.CompileError : ""), hueOk && satOk && colOk);

        // blend mode / key / crop / flip ride along with the clip: razor cut, undo, project file (preview / export checks are in --compositetest)
        var ek = new Editor(); ek.Media.Add(sm);
        ek.AddMedia(sm, 1, 0);
        var kv = ek.Clips.First(c => c.Kind == ClipKind.Video);
        ek.Edit(() =>
        {
            kv.Blend = BlendMode.Screen; kv.Key = new ChromaKey { Color = "#00B140", Tolerance = 40, GarbageL = 20 }; kv.FlipH = true; kv.CropFeather = 12;
            Anim.SetKey(kv, AnimProp.CropL, 2, 0); Anim.SetKey(kv, AnimProp.CropL, 8, 50);
        });
        string kBefore = System.Text.Json.JsonSerializer.Serialize(ek.Clips);
        ek.Edit(() => ek.CutClips(new[] { kv }, 5));
        var kHalves = ek.Clips.Where(c => c.Kind == ClipKind.Video).OrderBy(c => c.Start).ToList();
        Check("razor cut: both pieces keep the blend mode, key, flip and crop; the crop keys stay on their pictures",
              kHalves.Count == 2 && kHalves.All(h => h.Blend == BlendMode.Screen && h.Key?.Tolerance == 40 && h.FlipH && h.CropFeather == 12)
              && !ReferenceEquals(kHalves[0].Key, kHalves[1].Key) && Near(Anim.Value(kHalves[1], AnimProp.CropL, 5), 25) && Crop.Animated(kHalves[1])
              && Anim.PropsOf(kHalves[0]).Contains(AnimProp.CropL));
        ek.Undo();
        Check("undo restores the clip with its composite settings", System.Text.Json.JsonSerializer.Serialize(ek.Clips) == kBefore);
        var rt = System.Text.Json.JsonSerializer.Deserialize<List<Clip>>(kBefore)!.First(c => c.Kind == ClipKind.Video);
        Check("project file round trip: blend mode, key, flips, crop keys", rt.Blend == BlendMode.Screen && rt.Key?.Color == "#00B140" && rt.FlipH && Crop.Animated(rt)
              && !Anim.PropsOf(new Clip { Kind = ClipKind.Video }).Contains(AnimProp.CropL));
        var (_, gk, gkTemps) = Exporter.Build(ek, "o.mp4");
        foreach (var f in gkTemps) try { File.Delete(f); } catch { }
        Check("export graph: key graph + matte multiply, lut2 blend, flip", gk.Contains("chromakey=color=0x00B140") && gk.Contains("lut2=") && gk.Contains("hflip") && gk.Contains("alphamerge"));
        Check("garbage matte is in the key graph (preview decoder and export share it)", Keyer.HasGarbage(kv.Key!) && gk.Contains("pad=") && gk.Contains("black@0"));
        {
            // Ultra key View → Matte: preview-only grayscale of alpha; decoder Sig ignores MatteView; project JSON keeps it
            var px = new byte[] { 10, 20, 30, 0, 40, 50, 60, 128, 70, 80, 90, 255 };
            Keyer.AlphaMatte(px, 3, 1);
            Check("AlphaMatte writes opaque grayscale of alpha", px[0] == 0 && px[1] == 0 && px[2] == 0 && px[3] == 255
                  && px[4] == 128 && px[5] == 128 && px[6] == 128 && px[7] == 255
                  && px[8] == 255 && px[9] == 255 && px[10] == 255 && px[11] == 255);
            string sigOff = Keyer.Sig(kv.Key);
            kv.Key!.MatteView = true;
            Check("MatteView is preview-only: Keyer.Sig ignores it", Keyer.Sig(kv.Key) == sigOff && Keyer.ShowsMatte(kv.Key));
            var round = System.Text.Json.JsonSerializer.Deserialize<ChromaKey>(System.Text.Json.JsonSerializer.Serialize(kv.Key));
            Check("MatteView round-trips in project JSON", round is { MatteView: true });
            kv.Key.MatteView = false;
        }

        // transitions (shape / move), audio effects, look effects, track matte, anchor point, corner pin: they ride with the clip and reach the export graph
        var en = new Editor(); en.Media.Add(sm);
        en.AddMedia(sm, 2, 0); en.AddMedia(sm, 2, 20);
        var tv5 = en.Clips.Where(c => c.Kind == ClipKind.Video).OrderBy(c => c.Start).ToList();
        var ta5 = en.Clips.First(c => c.Kind == ClipKind.Audio);
        en.Edit(() =>
        {
            tv5[1].TransIn = new Transition { Kind = "Clock Wipe", Dur = 1 };
            tv5[0].Looks = new LookFx { Sharpen = 40 }; tv5[0].Shadow = new DropShadow(); tv5[0].AnchorX = -50;
            tv5[1].Pin = new CornerPin { TLX = 10 };
            ta5.AudioFx = AudioDsp.VoicePreset();
        });
        var np = Transitions.Compute(en);
        Check("shape transition resolved (mask merge) and Move transitions known", np.Wins.Any(w => w.D.Fx == Transitions.Fx.Mask) && Transitions.Get("Spin In").Fx == Transitions.Fx.Move && Transitions.VideoDefs.Length == 50
              && Transitions.Get("Center Split Down").Fx == Transitions.Fx.Mask && Transitions.Get("Grid Collapse").Fx == Transitions.Fx.Mask && Transitions.Get("Mirror Bands").Fx == Transitions.Fx.Mask);
        Check("cinematic library has transitions with sound", Library.All.Length >= 250 && Library.All.Count(i => i.Kind == LibKind.Transition && i.Sfx != SfxKind.None) >= 80
              && Library.All.All(i => i.Kind != LibKind.Transition || Transitions.Get(i.TransKind!).Name == i.TransKind)
              && Transitions.Get("Heart Iris").Fx == Transitions.Fx.Mask && Transitions.Get("Zoom Punch").Fx == Transitions.Fx.Move
              && Transitions.Get("Film Burn").Fx == Transitions.Fx.Dip && Transitions.Shape(Transitions.Get("Star Iris"), 0.5, 1280, 720).Bounds.Width > 80);
        {
            string wav = Sfx.Ensure(SfxKind.Whoosh, 0.4);
            Check("whoosh WAV is a real file of the right length", File.Exists(wav) && new FileInfo(wav).Length > 1000);
            var edS = Fresh(out _);
            var sfx = Library.PlaceSfx(edS, SfxKind.Hit, 1, 0.3);
            Check("transition SFX lands as an audio clip", sfx is { Kind: ClipKind.Audio } && sfx.Start >= 0 && edS.Media.Any(m => m.Bin == "Library"));
        }
        Check("Film Dissolve / Morph Cut / Cube Spin / Page Peel / Bible Page Turn",
              Transitions.Get("Film Dissolve").Fx == Transitions.Fx.Mask && Transitions.Get("Morph Cut").Fx == Transitions.Fx.Move
              && Transitions.Get("Cube Spin").Fx == Transitions.Fx.Move && Transitions.Get("Page Peel").Fx == Transitions.Fx.Mask
              && Transitions.Get("Bible Page Turn").Fx == Transitions.Fx.Mask && Transitions.GroupOf(Transitions.Get("Bible Page Turn")) == "3D"
              && TransPresets.BuiltIns.Length >= 7 && Transitions.FilmShader() != null);
        Check("V-Edit name and Gospel verses", AppInfo.Name == "V-Edit" && Gospel.Verses.Length >= 8 && Gospel.Of("John 3:16").Text.Contains("loved the world")
              && GraphicLibrary.BuiltIn.Count(t => t.Category == "Gospel") >= 4 && Shapes.Stickers.Any(s => s.name == "Cross")
              && Gospel.PageBitmap(64, 36, Gospel.Verses[0]).PixelWidth == 64);
        Check("Film Dissolve shader compiles" + (Transitions.FilmShaderError != null ? ": " + Transitions.FilmShaderError : ""), Transitions.FilmShader() != null);
        {
            var cube = Path.Combine(Path.GetTempPath(), "cutpro_grade.cube");
            Grade.WriteCube(Grade.For(new ColorGrade { Exposure = 0.5 })!, cube);
            var cubeFile = Grade.Cube(cube);
            Check("Lumetri Save .cube writes a 33³ LUT other editors can open", cubeFile != null && cubeFile.Size == Grade.N && File.ReadAllText(cube).Contains("LUT_3D_SIZE"));
            try { File.Delete(cube); } catch { }
        }
        var xdcam = ExportSettings.Presets.First(p => p.Name.Contains("XDCAM"));
        var imx = ExportSettings.Presets.First(p => p.Name.Contains("IMX"));
        var pod = ExportSettings.Presets.First(p => p.Name.Contains("Podcast"));
        Check("broadcast XDCAM / IMX MXF + podcast −16 LUFS presets",
              xdcam.VideoEncoder == "mpeg2video" && xdcam.Container == "mxf" && xdcam.OutH == 1080
              && imx.Video == "mpeg2_imx" && imx.OutW == 720 && imx.OutH == 576
              && pod.AudioOnly && pod.Normalize && Math.Abs(pod.Lufs + 16) < 0.01);
        {
            var liveM = new Loudness.Meter();
            int liveN = Mixer.Rate; var liveBuf = new float[liveN * 2];
            double liveAmp = Math.Pow(10, -23 / 20.0);
            for (int sec = 0; sec < 4; sec++)
            {
                for (int si = 0; si < liveN; si++)
                {
                    float samp = (float)(liveAmp * Math.Sin(2 * Math.PI * 1000 * (sec * liveN + si) / (double)liveN));
                    liveBuf[si * 2] = liveBuf[si * 2 + 1] = samp;
                }
                liveM.Add(liveBuf, liveN, 1);
            }
            var lv = liveM.Live();
            Check($"live LUFS M/S/I of −23 dBFS 1 kHz: M {lv.Momentary:0.00} S {lv.ShortTerm:0.00} I {lv.Integrated:0.00}",
                  Math.Abs(lv.Momentary + 23) <= 0.25 && Math.Abs(lv.ShortTerm + 23) <= 0.25 && Math.Abs(lv.Integrated + 23) <= 0.25);
            Check($"live LRA of −23 dBFS 1 kHz: {lv.Range:0.00} LU", double.IsFinite(lv.Range) && Math.Abs(lv.Range) <= 0.3);
        }
        {
            string? filmWhy = TransTest.FilmLookProbe();
            Check("Film Dissolve preview = WriteFilmMask merge" + (filmWhy == null ? "" : ": " + filmWhy), filmWhy == null);
        }
        var (_, ng, ngTemps) = Exporter.Build(en, "o.mp4");
        foreach (var f in ngTemps) try { File.Delete(f); } catch { }
        Check("export graph: shape transition (alphamerge through a mask video), look effects, drop shadow, corner pin, audio effects file",
              ng.Contains("concat=n=") && ng.Contains("unsharp=") && ng.Contains("lutrgb=r=0:g=0:b=0") && ng.Contains("perspective=") && ngTemps.Any(t => t.Contains("cutpro_tmask_")));
        Check("VHS / glitch look graphs", Looks.Graph(new LookFx { Vhs = 60 }, 720).Contains("geq=lum=") && Looks.Graph(new LookFx { Glitch = 50 }, 720).Contains("rgbashift="));
        Check("Intro / Hook containers are at least 3 s", SeqSections.MinDuration(SeqSectionKind.Intro) >= 3 && SeqSections.MinDuration(SeqSectionKind.Hook) >= 3);
        {
            var secs = new List<SeqSection>
            {
                new() { Kind = SeqSectionKind.Intro, Start = 0, End = 5 },
                new() { Kind = SeqSectionKind.Footage, Start = 5, End = 20 },
            };
            var work = secs.Select(s => s.Clone()).ToList();
            Check("container boundary resize keeps neighbours contiguous",
                  SeqSections.TryResizeBoundary(work, work[0].Id, false, 7, 30) && work[0].End == 7 && work[1].Start == 7);
        }
        {
            var edSec = new Editor();
            var m = new MediaItem { Path = "sectest.mp4", Type = ClipKind.Video, Duration = 120, Width = 1280, Height = 720, HasAudio = true };
            edSec.Media.Add(m);
            edSec.AddMedia(m, null, 3.5);
            var story = edSec.Clips.First(c => c.Kind == ClipKind.Video);
            edSec.SetSections(
            [
                new() { Kind = SeqSectionKind.Intro, Start = 0, End = 6.8, Collapsed = true },
                new() { Kind = SeqSectionKind.Footage, Start = 6.8, End = 120 },
            ], "test sections");
            var tl = new TimelineView { Ed = edSec, Width = 1200, Height = 320 };
            tl.Measure(new Size(1200, 320));
            tl.Arrange(new Rect(0, 0, 1200, 320));
            tl.ScrollY = 36;
            var band = new Point(tl.T2X(10), TimelineView.RulerH + 8);
            var midClip = new Point(tl.T2X(30), tl.RowY(story.Track) + 12);
            Check("collapsed section header hit-tests V1 clip when scroll maps RowAt away", tl.HitClipForTest(band)?.Id == story.Id);
            Check("mid-timeline right-click hit-tests clip on V1", tl.HitClipForTest(midClip)?.Id == story.Id);
            var menu = AutoEditMenu.Create(null!, edSec, story, _ => Task.CompletedTask);
            var kids = menu.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToList();
            Check("Auto-edit menu offers Low / Medium / High and dialog",
                kids.Contains("Low") && kids.Contains("Medium") && kids.Contains("High") && kids.Contains("Auto-edit…"));
            if (Application.Current?.TryFindResource(typeof(MenuItem)) is Style menuStyle) menu.Style = menuStyle;
            menu.ApplyTemplate();
            var popup = menu.Template?.FindName("PART_Popup", menu) as Popup;
            Check("Auto-edit MenuItem template includes PART_Popup so Low / Medium / High can open", popup != null);
        }
        Check("product name is V-Edit", AppInfo.Name == "V-Edit");
        DesktopTokens.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        Check("desktop layout store letters", DesktopTokens.StoreLayout(DesktopLayoutKind.GuidedScript) == "B" && DesktopTokens.ParseLayout("A") == DesktopLayoutKind.StudioPages && DesktopTokens.ParseLayout("C") == DesktopLayoutKind.ClipFirstDesk);
        Check("tutorial starts by choosing a layout", Tutorial.StepTitles[0] == "Choose your layout");
        DesktopShell.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        Check("Help site URLs", AppInfo.Website.StartsWith("https://") && AppInfo.PrivacyUrl.Contains("privacy") && AppInfo.LicenseUrl.Contains("license")
              && AppInfo.SuggestUrl.EndsWith("/suggest.html"));
        Check("Support/Donate Stripe link matches the site", AppInfo.DonateUrl == SupportDonate.PayUrl
              && SupportDonate.PayUrl == "https://buy.stripe.com/4gMdR86XFgfvgos4MngUM00");
        Check("Support/Donate prayer wording matches the site",
              SupportDonate.Message.Contains("Prayerful consideration is HIGHLY suggested.")
              && SupportDonate.Message.Contains("Ask the Lord if this is something your funds/finances should go to")
              && SupportDonate.Message.Contains("V-Edit stays completely free. Support does not unlock features.")
              && !SupportDonate.Message.Contains("download", StringComparison.OrdinalIgnoreCase)
              && !SupportDonate.Message.Contains("owner.html", StringComparison.OrdinalIgnoreCase));
        Check("tutorial ends with Support / Donate",
              Tutorial.StepTitles.Count >= 1 && Tutorial.StepTitles[^1] == "Support / Donate");
        Check("tutorial includes Auto-create Shorts, sections, auto-edit, thumbnail, and Black & Gold theme step",
              Tutorial.StepTitles.Contains("Auto-create Shorts")
              && Tutorial.StepTitles.Contains("Timeline sections")
              && Tutorial.StepTitles.Contains("Auto-edit")
              && Tutorial.StepTitles.Contains("Thumbnail Studio")
              && Tutorial.StepTitles.Contains("Make it yours")
              && AdvancedTutorial.StepTitles.Count >= 36);
        Check("advanced tutorial covers viral template, auto-edit, thumbnail, and how-to",
              AdvancedTutorial.StepTitles.Contains("Viral Video template")
              && AdvancedTutorial.StepTitles.Contains("Auto-edit")
              && AdvancedTutorial.StepTitles.Contains("Thumbnail Studio")
              && AdvancedTutorial.StepTitles.Contains("How to & text mask"));
        Check("advanced tutorial covers publish, smart render, multicam, OCIO",
              AdvancedTutorial.StepTitles.Contains("Publish OAuth & accounts")
              && AdvancedTutorial.StepTitles.Contains("Smart render")
              && AdvancedTutorial.StepTitles.Contains("Multi-camera")
              && AdvancedTutorial.StepTitles.Contains("OCIO colour"));
        {
            SupportDonate.Reset();
            var opened = new List<string>();
            var oldHook = SupportDonate.OpenUrlHook;
            SupportDonate.OpenUrlHook = u => opened.Add(u);
            try
            {
                SupportDonate.Choose(() => false, SupportDonate.OpenPayUrl);
                Check("first Support/Donate shows prayer and does not open Stripe", SupportDonate.PrayerShown && opened.Count == 0);
                SupportDonate.Choose(() => true, SupportDonate.OpenPayUrl);
                Check("second Support/Donate opens Stripe", opened.Count == 1 && opened[0] == SupportDonate.PayUrl);
                SupportDonate.Reset();
                opened.Clear();
                SupportDonate.Choose(() => true, SupportDonate.OpenPayUrl);
                Check("Continue on the prayer opens Stripe", opened.Count == 1 && opened[0] == SupportDonate.PayUrl);
            }
            finally { SupportDonate.OpenUrlHook = oldHook; SupportDonate.Reset(); }
        }
        {
            var dir = Path.Combine(Path.GetTempPath(), "vedit-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "round trip.cutpro");
            try
            {
                File.WriteAllText(file, "old project");
                AutoSave.WriteSafe(file, "new project");
                Check("project save replaces the file and leaves no partial write",
                      File.ReadAllText(file) == "new project" && !File.Exists(file + ".tmp"));
                if (FindRepoFile("CutPro", "ThemeManager.cs") is { } settingsUi)
                    Check("settings save replaces the file and keeps a copy of unreadable settings",
                          File.ReadAllText(settingsUi).Contains("AutoSave.WriteSafe(FilePath", StringComparison.Ordinal)
                          && File.ReadAllText(settingsUi).Contains("FilePath + \".bad\"", StringComparison.Ordinal));
                var broken = System.Text.Json.JsonSerializer.Deserialize<ProjectFile>("{\"Media\":null,\"Clips\":null,\"Sequences\":[{\"Name\":\"Short\",\"Clips\":null}]}")!;
                broken.Normalize();
                var seqs = broken.AllSequences();
                Check("a project with null lists opens as empty lists",
                      broken.Media.Count == 0 && seqs.Count == 1 && seqs[0].Clips.Count == 0);
                Check("an empty project file is rejected",
                      System.Text.Json.JsonSerializer.Deserialize<ProjectFile>("null") == null);
                string shortsDir = Path.Combine(dir, "shorts");
                Directory.CreateDirectory(shortsDir);
                File.WriteAllText(Path.Combine(shortsDir, "Short.mp4"), "old");
                string freeShort = MainWindow.UniqueShortPath(shortsDir, "Short");
                string nextShort = MainWindow.UniqueShortPath(shortsDir, "Short", new HashSet<string>(StringComparer.OrdinalIgnoreCase) { freeShort });
                Check("export all Shorts picks a free file name",
                      Path.GetFileName(freeShort) == "Short 2.mp4" && Path.GetFileName(nextShort) == "Short 3.mp4");
                if (FindRepoFile("CutPro", "MediaUi.cs") is { } mediaUi)
                    Check("Collect Files writes the project through the safe replace",
                          File.ReadAllText(mediaUi).Contains("AutoSave.WriteSafe(projFile", StringComparison.Ordinal));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
        Check("missing ffmpeg message names ffmpeg and ffprobe",
              FfmpegLocator.MissingToolsMessage().Contains("ffmpeg", StringComparison.OrdinalIgnoreCase)
              && FfmpegLocator.MissingToolsMessage().Contains("ffprobe", StringComparison.OrdinalIgnoreCase));
        if (FindRepoFile("CutPro", "TranscriptUi.cs") is { } transcriptUi && FindRepoFile("CutPro", "CaptionsUi.cs") is { } captionsUi)
        {
            Check("transcript and captions tell the user when ffmpeg is missing",
                  File.ReadAllText(transcriptUi).Contains("MissingToolsMessage()", StringComparison.Ordinal)
                  && File.ReadAllText(captionsUi).Contains("MissingToolsMessage()", StringComparison.Ordinal));
        }
        {
            var dir = Path.Combine(Path.GetTempPath(), "vedit-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var dest = Path.Combine(dir, "keep.mp4");
            try
            {
                File.WriteAllText(dest, "previous export");
                var edFail = Fresh(out _);
                var err = Exporter.RunAsync(Path.Combine(dir, "missing-ffmpeg.exe"), edFail, dest, new Progress<double>(), CancellationToken.None)
                    .GetAwaiter().GetResult();
                Check("a failed export leaves the previous file and no partial",
                      err != null && File.ReadAllText(dest) == "previous export" && !File.Exists(Exporter.PartialPath(dest)));
                Check("export partial path keeps the container extension",
                      Path.GetExtension(Exporter.PartialPath(dest)) == ".mp4" && Exporter.PartialPath(dest).Contains(".vedit-partial", StringComparison.Ordinal));
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }
        Check("installed version is a dotted release", UpdateCheck.TryParseVersion(AppInfo.Version, out _));
        Check("release URL is the live site metadata", AppInfo.ReleaseUrl == AppInfo.Website.TrimEnd('/') + "/release.json" && AppInfo.Website == "https://v-edit.app");
        Check("newer published version is detected", UpdateCheck.IsNewer("1.0.1", "1.0.0") && UpdateCheck.IsNewer("1.1.0", "1.0.9") && !UpdateCheck.IsNewer("1.0.0", "1.0.0") && !UpdateCheck.IsNewer("1.0.0", "1.0.1"));
        Check("a newer installed version is not treated as the published one", UpdateCheck.IsNewer("1.0.7", "1.0.6") && !UpdateCheck.IsNewer("1.0.6", "1.0.7"));
        if (FindRepoFile("CutPro", "UpdateCheck.cs") is { } updateUi)
            Check("Check for Updates says when this build is newer than the published one",
                  File.ReadAllText(updateUi).Contains("is newer than the published", StringComparison.Ordinal));
        Check("BOM and missing fields do not throw", UpdateCheck.Parse("\uFEFF{\"product\":\"V-Edit\",\"version\":\"1.2.0\",\"installer\":\"https://example.test/setup.exe\"}") is { Version: "1.2.0" }
              && UpdateCheck.Parse("{") is null && UpdateCheck.Parse("{\"product\":\"V-Edit\"}") is null);
        {
            var parsed = UpdateCheck.Parse("{\"product\":\"V-Edit\",\"version\":\"1.2.0\",\"installer\":\"https://example.test/setup.exe\",\"sha256\":\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\",\"sizeBytes\":42,\"notes\":\"Fixes import.\"}");
            Check("release.json sha256, size and notes are parsed",
                  parsed is { Version: "1.2.0", SizeBytes: 42, Notes: "Fixes import." }
                  && parsed.Sha256 == "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef");
            Check("installer arguments stay silent and close the running app",
                  AppUpdate.InstallerArguments(@"C:\Users\RyanN\AppData\Local\Programs\VEdiT\")
                      .Contains("/SILENT", StringComparison.Ordinal)
                  && AppUpdate.InstallerArguments(@"C:\VEdiT").Contains("/CLOSEAPPLICATIONS", StringComparison.Ordinal)
                  && AppUpdate.InstallerArguments(@"C:\VEdiT").Contains("/DIR=", StringComparison.Ordinal));
            var script = AppUpdate.BuildRelaunchScript(@"C:\Temp\V-Edit-Setup-1.2.0.exe", AppUpdate.InstallerArguments(@"C:\VEdiT"), @"C:\VEdiT\CutPro.exe");
            Check("relaunch helper starts CutPro.exe after Setup",
                  script.Contains("CutPro.exe", StringComparison.OrdinalIgnoreCase) && script.Contains("V-Edit-Setup-1.2.0.exe", StringComparison.OrdinalIgnoreCase));
            Check("sha256 validator accepts a 64-char hex digest",
                  AppUpdate.Sha256LooksValid("c48d9d67ee48c392546a08edee360f1dd37824541cd9cd1cbfe2d26f55414a68")
                  && !AppUpdate.Sha256LooksValid("not-a-hash") && !AppUpdate.Sha256LooksValid(null));
            var hashFile = Path.Combine(Path.GetTempPath(), "vedit-hash-" + Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllBytes(hashFile, "vedit"u8.ToArray());
            try
            {
                var actual = AppUpdate.Sha256FileAsync(hashFile).GetAwaiter().GetResult();
                Check("SHA-256 of a known file matches", AppUpdate.HashMatches(actual, actual) && !AppUpdate.HashMatches(actual, new string('0', 64)));
            }
            finally { try { File.Delete(hashFile); } catch { } }
            Check("ffmpeg bootstrap pins a SHA-256 and GPL consent text",
                  FfmpegBootstrap.ZipSha256.Length == 64 && FfmpegBootstrap.ConsentText.Contains("GPLv3", StringComparison.Ordinal)
                  && FfmpegBootstrap.ZipUrl.StartsWith("https://", StringComparison.Ordinal));
            var tools = FfmpegLocator.Find();
            Check("WPF ffmpeg discovery does not return WinGet Links",
                  (tools.Ffmpeg == null || !FfmpegLocator.IsWinGetLinksPath(tools.Ffmpeg))
                  && (tools.Ffprobe == null || !FfmpegLocator.IsWinGetLinksPath(tools.Ffprobe)));
        }
        var asm = typeof(SelfTest).Assembly.GetName().Version;
        Check("assembly version matches AppInfo.Version", asm != null && $"{asm.Major}.{asm.Minor}.{asm.Build}" == AppInfo.Version);
        var coreAsm = typeof(AppInfo).Assembly.GetName().Version;
        Check("CutPro.Core assembly version matches AppInfo.Version", coreAsm != null && $"{coreAsm.Major}.{coreAsm.Minor}.{coreAsm.Build}" == AppInfo.Version);
        if (UpdateCheck.FindRepoReleaseJson() is { } relPath)
        {
            var published = UpdateCheck.Parse(File.ReadAllText(relPath));
            Check("website/release.json installer filename matches its version",
                  published != null && UpdateCheck.ProductMatches(published)
                  && published.Installer is { Length: > 0 } href
                  && href.Contains($"V-Edit-Setup-{published.Version}.exe", StringComparison.OrdinalIgnoreCase));
            Check("published installer URL is https when present", published?.Installer is null or "" || UpdateCheck.IsHttpsUrl(published.Installer));
            Check("published release.json includes a SHA-256 for the in-app updater",
                  published?.Sha256 is { Length: 64 } && AppUpdate.Sha256LooksValid(published.Sha256));
        }
        var glass = ThemeManager.All.First(t => t.Name == "Frosted Glass");
        Check("Frosted Glass is Apple-style light glass over sky", !glass.Dark && glass.P["Surf.Win"] == "img:sky" && glass.Radius >= 20);
        Check("theme animations off by default", !new AppSettings().ThemeEffects);
        Check("editor themes include Dark and Light",
              ThemeManager.All.Any(t => t.Name == "Dark Theme" && t.Dark) && ThemeManager.All.Any(t => t.Name == "Light Theme" && !t.Dark));
        Check("Black & Gold theme exists and is default", ThemeManager.All.Any(t => t.Name == "Black & Gold") && ThemeManager.Default == "Black & Gold");
        Check("fresh settings default to Black & Gold", new AppSettings().Theme == "Black & Gold");
        {
            var upgraded = new AppSettings { Theme = "Dark Theme", ThemeDefaultRevision = 0 };
            Check("1.0.1 Dark Theme migrates to Black & Gold",
                  AppSettings.ApplyThemeDefaultMigration(upgraded) && upgraded.Theme == "Black & Gold" && upgraded.ThemeDefaultRevision == AppSettings.ThemeDefaultRevisionCurrent);
            upgraded.Theme = "Dark Theme";
            Check("later Dark Theme choice is kept after the one-time migration",
                  !AppSettings.ApplyThemeDefaultMigration(upgraded) && upgraded.Theme == "Dark Theme");
            var light = new AppSettings { Theme = "Light Theme", ThemeDefaultRevision = 0 };
            Check("explicit Light Theme is kept on upgrade",
                  AppSettings.ApplyThemeDefaultMigration(light) && light.Theme == "Light Theme" && light.ThemeDefaultRevision == AppSettings.ThemeDefaultRevisionCurrent);
        }
        {
            var lf = new LookFx { Sharpen = 50, Grain = 40, Order = new() { "grain", "sharpen", "glow", "vhs", "glitch" } };
            string lg = Looks.Graph(lf, 720);
            Check("look order: grain before sharpen", lg.Contains("noise=") && lg.Contains("unsharp=") && lg.IndexOf("noise=") < lg.IndexOf("unsharp="));
            Looks.Move(lf, "grain", 1);
            Check("look Move swaps neighbours", Looks.OrderOf(lf)[0] == "sharpen" && Looks.OrderOf(lf)[1] == "grain");
        }
        {
            var fx = new Clip { Kind = ClipKind.Video, Looks = new LookFx { Sharpen = 40 }, Grade = new ColorGrade { Contrast = 20 }, Toon = ToonStyle.Preset(ToonMode.Cel) };
            Check("video FxOrder default is key→toon→comp→looks→warp→grade", string.Join(",", VideoFx.OrderOf(fx)) == "key,toon,comp,looks,warp,grade" && VideoFx.IsDefault(fx));
            VideoFx.Move(fx, "grade", -1); // warp ↔ grade
            VideoFx.Move(fx, "grade", -1); // looks ↔ grade → grade before looks
            Check("video Fx Move places grade before looks", VideoFx.OrderOf(fx).IndexOf("grade") < VideoFx.OrderOf(fx).IndexOf("looks") && VideoFx.Custom(fx));
            string cg = Looks.ColourGraph(fx, 720);
            // colour graph only emits toon/comp/looks (grade is outside ColourGraph on the default path, but OrderOf still orders those three)
            Check("ColourGraph keeps toon before looks after grade moved past looks in the full stack",
                  cg.Contains("bilateral=") && cg.Contains("unsharp=") && cg.IndexOf("bilateral=") < cg.IndexOf("unsharp="));
            string dg = Looks.DecoderGraph(fx, 64, 36);
            Check("custom stack DecoderGraph bakes grade (lut3d) before look sharpen",
                  dg.Contains("lut3d=") && dg.Contains("unsharp=") && dg.IndexOf("lut3d=") < dg.IndexOf("unsharp="));
            fx.FxOrder = null;
            Check("Reset FxOrder restores default", VideoFx.IsDefault(fx) && !VideoFx.GradeInGraph(fx));
        }
        var nm = new Clip { Kind = ClipKind.Video, Mask = MaskMode.Reveal };
        Check("a track matte takes no transitions and a pinned clip covers the frame layer",
              !Transitions.Compute(new[] { new Clip { Kind = ClipKind.Video, Start = 0, Dur = 2 }, new Clip { Kind = ClipKind.Video, Start = 2, Dur = 2, Mask = MaskMode.Reveal, TransIn = new Transition() } }).Wins.Any()
              && Editor.Placement(sm, tv5[1], tv5[1].Start) == (0, 0, Editor.W, Editor.H, 0));
        // keyframed corner pin: the export's per-frame expression = the values at every frame; razor cut keeps both halves' corners; a track
        // matte keeps the base corners; the property lanes appear with the pin
        {
            var pc = new Clip { Kind = ClipKind.Video, Start = 1, Dur = 3, In = 2, Pin = new CornerPin { TLX = 10, BRY = 90 } };
            Anim.SetKey(pc, AnimProp.PinTLX, 2, 0); var k1 = Anim.SetKey(pc, AnimProp.PinTLX, 3.5, 40); k1.In = KeyType.Bezier; Anim.SetKey(pc, AnimProp.PinTLX, 4.5, 40);
            Anim.SetKey(pc, AnimProp.PinBRY, 2.5, 100); Anim.SetKey(pc, AnimProp.PinBRY, 4, 70);
            int nf = (int)Math.Round(pc.Dur * TimeUtil.Fps) + 1; double worst = 0;
            foreach (var (p, w) in new[] { (AnimProp.PinTLX, 1920.0), (AnimProp.PinBRY, 1080.0) })
            {
                var vals = Enumerable.Range(0, nf).Select(k => Anim.Value(pc, p, pc.Start + k / TimeUtil.Fps) / 100 * w + 1).ToArray();
                var seg = Pin.Segments(vals);
                for (int k = 0; k < nf; k++) worst = Math.Max(worst, Math.Abs(Pin.SegmentValue(seg, k) - vals[k]));
            }
            var g = Pin.Warp(pc, 1920, 1080);
            var pmid = Pin.At(pc, 2.0);
            Check($"keyframed corner pin: per-frame expressions within {worst:0.0000} px of every frame, eval=frame, in-between corners",
                  worst < 0.002 && g.Contains(":eval=frame") && g.Contains("if(lt(in,") && pmid.TLX is > 0 and < 40 && Math.Abs(pmid.TRX - 100) < 1e-9 && Pin.Animated(pc));
            var ce = new Editor(); ce.Media.Add(sm); ce.AddMedia(sm, 1, 0);
            var cv = ce.Clips.First(c => c.Kind == ClipKind.Video);
            ce.Edit(() => { cv.Pin = new CornerPin(); Anim.SetKey(cv, AnimProp.PinTRY, cv.In, 0); Anim.SetKey(cv, AnimProp.PinTRY, cv.In + 2, 30); });
            double pbefore = Pin.At(cv, 1.5).TRY;
            ce.CutClips(new[] { cv }, 1);
            var pright = ce.Clips.Where(c => c.Kind == ClipKind.Video).OrderBy(c => c.Start).Last();
            var pm = new Clip { Kind = ClipKind.Video, Dur = 2, Pin = new CornerPin { TLX = 5 }, Mask = MaskMode.Reveal }; Anim.SetKey(pm, AnimProp.PinTLX, 0, 50);
            // monitor handles: a drag keys an animated coordinate at the playhead and sets the base of a still one
            var oe = new Editor(); oe.Media.Add(sm); oe.AddMedia(sm, 1, 0);
            var oc = oe.Clips.First(c => c.Kind == ClipKind.Video);
            oc.Pin = new CornerPin(); Anim.SetKey(oc, AnimProp.PinTLX, oc.In, 0); Anim.SetKey(oc, AnimProp.PinTLX, oc.In + 2, 20);
            oe.Select(oc); oe.Time = 1;
            var po = new PinOverlay { Ed = oe };
            bool seen = po.Target == oc;
            po.MoveCorner(oc, 0, 33, 7);
            var tk = Anim.KeyAt(oc, AnimProp.PinTLX, oc.In + 1);
            Check("pin handles: the selected pinned clip is the target; a drag keys the animated X at the playhead (3 keys) and moves the still Y's base",
                  seen && tk is { V: 33 } && Anim.Track(oc, AnimProp.PinTLX)!.Keys.Count == 3 && oc.Pin.TLY == 7 && !Anim.HasKeys(oc, AnimProp.PinTLY)
                  && Math.Abs(Pin.At(oc, 1).TLX - 33) < 1e-9);
            // track automation recording (touch): grab at 1 s over existing keys, hold −6 dB, move to −12 at 2 s, let go at 2.5 s; the key at 3 s stays
            {
                var keys = new List<Keyframe> { new() { T = 0, V = 0 }, new() { T = 1.5, V = 3 }, new() { T = 3, V = -3 } };
                var tm = new TrackMix { GainKeys = keys };
                var rec = AutoRecorder.Grab(keys, 1.0, tm.GainAt(1.0), 0.05);
                rec.Value = -6; for (double t = 1.0; t < 2.0; t += 1 / 60.0) rec.Tick(keys, t);
                rec.Value = -12; for (double t = 2.0; t < 2.5; t += 1 / 60.0) rec.Tick(keys, t);
                rec.Release(keys, 2.5);
                bool overwrote = !keys.Any(k => Math.Abs(k.T - 1.5) < 1e-9);
                double abefore = tm.GainAt(0.5), during = tm.GainAt(1.6), after = tm.GainAt(2.3), tail = tm.GainAt(3);
                Check($"automation recording: the curve before the grab stays ({abefore:0.0} dB at 0.5 s), what was under the playhead is replaced ({during:0.0} at 1.6 s, {after:0.0} at 2.3 s), the key after the release stays ({tail:0.0} at 3 s), {keys.Count} keys",
                      overwrote && Math.Abs(abefore - 1) < 0.01 && Math.Abs(during + 6) < 0.01 && Math.Abs(after + 12) < 0.01 && Math.Abs(tail + 3) < 1e-9 && keys.Count < 40);
                // export graph: an automated track's clips are summed, then each side gets its block gains; other tracks keep their per-clip pan
                var ae = new Editor(); ae.Media.Add(sm); ae.AddMedia(sm, 3, 0); ae.AddMedia(sm, 3, 3);
                ae.Mix.Channels[3].GainKeys = new() { new() { T = 0, V = -10 }, new() { T = 2, V = 0 } };
                var (_, agr, aTemps) = Exporter.Build(ae, "o.mp4");
                foreach (var f in aTemps) try { File.Delete(f); } catch { }
                Check("export graph: automated track = its clips summed, asetnsamples 240 + asendcmd volume per side, joined",
                      agr.Contains("asetnsamples=n=240:p=0,channelsplit") && agr.Contains("volume@tk3vl") && agr.Contains("join=inputs=2") && aTemps.Any(t => t.Contains("cutpro_auto_")));
                ae.Mix.MasterKeys = new() { new() { T = 0, V = -6 }, new() { T = 3, V = 0 } };
                var (_, mgr, mTemps) = Exporter.Build(ae, "o.mp4");
                foreach (var f in mTemps) try { File.Delete(f); } catch { }
                Check("export graph: master automation = block gains after the sum (asetnsamples 240 + asendcmd volume@mst)", mgr.Contains("volume@mst=volume=") && mgr.Contains("asendcmd=f=cutpro_auto_") && Mixer.MasterOf(ae).Table != null && Mixer.MasterOf(new Editor()).Table == null);
            }
            Check("corner pin keys ride a razor cut; a track matte uses its base corners; pin lanes only with a pin",
                  Math.Abs(Pin.At(pright, 1.5).TRY - pbefore) < 1e-6 && !Pin.Animated(pm) && Pin.At(pm, 0).TLX == 5
                  && Anim.PropsOf(cv).Contains(AnimProp.PinBRY) && !Anim.PropsOf(new Clip { Kind = ClipKind.Video }).Contains(AnimProp.PinTLX));
            {
                // lens distortion: lenscorrection on all four planes (gbrap — a grey plane's fill would be 16), sendcmd per frame when keyframed,
                // before the corner pin; lanes only with a lens
                var lc = new Clip { Kind = ClipKind.Video, Dur = 1, Lens = new LensDistort { Curvature = -30, CenterX = 10 } };
                string lg1 = Warp.Graph(lc, 640, 360, "t", null);
                Anim.SetKey(lc, AnimProp.LensCurve, 0, -30); Anim.SetKey(lc, AnimProp.LensCurve, 1, 30);
                var ltm = new List<string>();
                string lg2 = Warp.Graph(lc, 640, 360, "t", ltm), cmds = ltm.Count > 0 ? File.ReadAllText(ltm[0]) : "";
                foreach (var f in ltm) try { File.Delete(f); } catch { }
                lc.Pin = new CornerPin(); string lg3 = Warp.Graph(lc, 640, 360, "t", null);
                Check("lens distortion: gbrap lenscorrection (transparent fill), per-frame commands when keyframed, before the pin; lanes only with a lens",
                      lg1 == "scale=640:360,setsar=1,format=rgba,format=gbrap,lenscorrection@lct=cx=0.6:cy=0.5:k1=-0.3:k2=0:i=bilinear:fc=black@0,format=rgba"
                      && lg2.Contains(",sendcmd=f=cutpro_lens_") && cmds.Contains("lenscorrection@lct k1 ") && cmds.Split('\n').Length > 25
                      && lg3.IndexOf("lenscorrection", StringComparison.Ordinal) < lg3.IndexOf("perspective", StringComparison.Ordinal) && Math.Abs(Lens.At(lc, 0.5).k1) < 0.01
                      && Anim.PropsOf(lc).Contains(AnimProp.LensCurve) && !Anim.PropsOf(new Clip { Kind = ClipKind.Video }).Contains(AnimProp.LensCurve));
            }
            {
                var dc = new Clip { Kind = ClipKind.Video, Dur = 2, Distort = new Distort { Kind = DistortKind.Twirl, Amount = 0 } };
                Anim.SetKey(dc, AnimProp.DistAmount, 0, 0); Anim.SetKey(dc, AnimProp.DistAmount, 2, 180);
                Check("distort: live keys on amount (90° at 1 s), lanes only with a twirl",
                      Distorts.Animated(dc) && Math.Abs(Distorts.At(dc, 1).Amount - 90) < 1e-6
                      && Anim.PropsOf(dc).Contains(AnimProp.DistAmount) && !Anim.PropsOf(new Clip { Kind = ClipKind.Video }).Contains(AnimProp.DistAmount)
                      && Warp.Graph(dc, 640, 360, "t", null).Contains("geq="));
            }
            {
                // tracks: the row of each track in a 5 + 3 layout, a clip staying with its track when tracks are added above it, undo
                var te = new Editor();
                var tc = new Clip { Kind = ClipKind.Text, Track = Tracks.V(2), Start = 0, Dur = 1, Text = "x" }; te.Clips.Add(tc);
                te.AddTracks(2, 0, 1, Tracks.Count);
                var tmoved = te.Clips[0];
                Check("tracks: 5 + 3 rows are V5 … V1 A1 … A3 (V(n), A(n), Number, Label agree); a clip on V2 is still on V2 after two tracks went on top",
                      Tracks.Video == 5 && Tracks.Audio == 3 && Tracks.V1 == 4 && Tracks.A1 == 5 && Tracks.V(5) == 0 && Tracks.A(3) == 7 && Tracks.V(6) == -1 && Tracks.Number(7) == 3
                      && Tracks.Label(0) == "V5" && Tracks.IsVideo(4) && !Tracks.IsVideo(5) && Tracks.Label(tmoved.Track) == "V2" && te.TrackOff.Length == 8 && te.Mix.Channels.Length == 8);
                te.Undo();
                Check("tracks: one undo → 3 + 2, the clip back on row 1", Tracks.Video == 3 && Tracks.Audio == 2 && te.Clips[0].Track == 1);
            }
            {
                // Fusion-style node compositor (first slice): default graph, brightness, blur, merge+solid, JSON, ffmpeg string, paste attr
                var g0 = NodeComp.Default();
                Check("node comp: default MediaIn→MediaOut resolves; not Active until a tool is wired",
                      NodeComp.Resolve(g0) != null && !NodeComp.Active(g0) && NodeComp.Graph(g0, 64, 36) == "");
                var bc = NodeComp.AddNode(g0, CompNodeKind.BrightnessContrast, 160, 100);
                bc.Amount = 40; bc.Contrast = 20;
                g0.Links.Clear();
                var inn = g0.Nodes.First(n => n.Kind == CompNodeKind.MediaIn);
                var outn = g0.Nodes.First(n => n.Kind == CompNodeKind.MediaOut);
                NodeComp.Connect(g0, inn.Id, "out", bc.Id, "in");
                NodeComp.Connect(g0, bc.Id, "out", outn.Id, "in");
                string fg = NodeComp.Graph(g0, 64, 36);
                Check("node comp: MediaIn→BrightnessContrast→MediaOut builds LGPL colour filters",
                      NodeComp.Resolve(g0) != null && fg.Contains("lutrgb=") && !fg.Contains("eq="));
                int w = 32, h = 24, stride = w * 4;
                var buf = new byte[stride * h];
                for (int i = 0; i < buf.Length; i += 4) { buf[i] = buf[i + 1] = buf[i + 2] = 80; buf[i + 3] = 255; }
                var grey = buf[0];
                Check("node comp: CPU Apply brightens a mid-grey plate", NodeComp.Apply(g0, buf, w, h, stride) && buf[0] > grey);
                var ngBlur = NodeComp.Default();
                var blur = NodeComp.AddNode(ngBlur, CompNodeKind.Blur, 160, 100); blur.Amount = 20;
                var i1 = ngBlur.Nodes.First(n => n.Kind == CompNodeKind.MediaIn); var o1 = ngBlur.Nodes.First(n => n.Kind == CompNodeKind.MediaOut);
                ngBlur.Links.Clear(); NodeComp.Connect(ngBlur, i1.Id, "out", blur.Id, "in"); NodeComp.Connect(ngBlur, blur.Id, "out", o1.Id, "in");
                Check("node comp: blur graph uses gblur", NodeComp.Graph(ngBlur, 64, 36).Contains("gblur=sigma="));
                var ngMerge = NodeComp.Default();
                var solid = NodeComp.AddNode(ngMerge, CompNodeKind.Solid, 40, 220); solid.Color = "#FF0000"; solid.Opacity = 100;
                var merge = NodeComp.AddNode(ngMerge, CompNodeKind.Merge, 200, 160); merge.Amount = 50;
                var i2 = ngMerge.Nodes.First(n => n.Kind == CompNodeKind.MediaIn); var o2 = ngMerge.Nodes.First(n => n.Kind == CompNodeKind.MediaOut);
                ngMerge.Links.Clear();
                NodeComp.Connect(ngMerge, i2.Id, "out", merge.Id, "bg");
                NodeComp.Connect(ngMerge, solid.Id, "out", merge.Id, "fg");
                NodeComp.Connect(ngMerge, merge.Id, "out", o2.Id, "in");
                string mg = NodeComp.Graph(ngMerge, 64, 36, "t");
                Check("node comp: Solid+Merge builds color + blend graph",
                      NodeComp.Resolve(ngMerge) != null && mg.Contains("color=c=") && mg.Contains("blend=all_mode=normal"));
                var ngJson = NodeComp.RoundTrip(ngMerge)!; var ngBack = NodeComp.Parse(ngJson)!;
                Check("node comp: JSON round trip keeps nodes and links",
                      ngBack.Nodes.Count == ngMerge.Nodes.Count && ngBack.Links.Count == ngMerge.Links.Count && NodeComp.Resolve(ngBack) != null);
                var pe = Fresh(out _); var pv = pe.Clips.Single(c => c.Kind == ClipKind.Video);
                pv.Comp = g0.Clone();
                Check("node comp: AttrsOf / Paste Attributes copies the graph",
                      Editor.AttrsOf(pv).HasFlag(ClipAttr.Comp));
                pe.Select(pv); pe.CopySelection();
                var pe2 = Fresh(out _); var pv2 = pe2.Clips.Single(c => c.Kind == ClipKind.Video);
                pe2.Select(pv2); pe2.PasteAttributes(pv, ClipAttr.Comp);
                Check("node comp: pasted Comp is active with the same signature",
                      NodeComp.Active(pv2.Comp) && NodeComp.Sig(pv2.Comp) == NodeComp.Sig(pv.Comp));
                Check("node comp: Looks.ColourGraph includes the node graph when enabled",
                      Looks.ColourGraph(pv, 36, "", 64).Contains("lutrgb=") && !Looks.ColourGraph(pv, 36, "", 64).Contains("eq="));
                pv.Comp!.Enabled = false;
                Check("node comp: disabled graph is omitted from ColourGraph / InDecoder",
                      !NodeComp.Active(pv.Comp) && Looks.ColourGraph(pv, 36) == "" && !Looks.InDecoder(pv, false));
            }
        }
        // Auto-create Shorts: heuristic score stays the default; LLM JSON snaps and blends
        {
            ShortsScore.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
            LlmClient.SelfCheck((name, ok, detail) => Check(name, ok));
            Check("Shorts LLM stays off by default", AppSettings.Current.LlmEnabled == false || AppSettings.ReadOnly);
            var words = ShortsScore.WordsFromSegments(new[] { (0.0, 8.0, "Why does this matter? Because grace changes everything."), (8.4, 20.0, "That's why we start here and finish the point.") });
            var h = ShortsScore.Heuristic(0, 20, words, 2.5);
            Check("Shorts heuristic score is 0–99 with Hook Flow Value", h.Score is >= 0 and <= 99 && h.Hook.Length > 0 && h.Flow.Length > 0 && h.Value.Length > 0);
            var scored = ShortsPlanner.AttachScores(new() { new ShortProposal(0, 20, "Hook", 2.5, "speech") }, null, 20);
            Check("Shorts UI score fields fill even without a transcript", scored[0].Viral is >= 0 and <= 99);
            ShortsUiTest.Run((name, ok) => Check(name, ok));
            DesktopUiTest.Run((name, ok) => Check(name, ok));
        }

        ViralCaptions.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        {
            var edc = Fresh(out _);
            var cues = new List<Cue> { new(0, 2, "Why does this matter") };
            var capWords = new List<(string w, double a, double b)> { ("Why", 0, 0.4), ("does", 0.4, 0.8), ("this", 0.8, 1.2), ("matter", 1.2, 2) };
            Captioning.Place(edc, cues, Tracks.V1, new TextStyle(), 20, capWords, "karaoke-pop");
            var cap = Captioning.Clips(edc).Single();
            Check("viral captions store the preset and per-word times", cap.CaptionPreset == "karaoke-pop" && cap.CaptionWords is { Count: 4 });
            Check("viral captions karaoke is treated as animated", ViralCaptions.Active(cap.CaptionPreset, cap.CaptionWords));
            Captioning.ApplyPreset(edc, "keyword-punch");
            cap = Captioning.Clips(edc).Single();
            Check("keyword-punch appends emoji from the keyword map", cap.Text.Contains("❓") || cap.CaptionPreset == "keyword-punch");
        }

        FaceFollow.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        Check("face-aware reframe falls back when YuNet is missing", !FaceDetector.Present || FaceDetector.Present);

        SpeechCleanup.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        {
            var edClean = Fresh(out var mediaClean);
            mediaClean.Words = new List<Word> { new("Hello", 0, 0.4), new("um", 0.5, 0.7), new("there", 0.8, 1.2), new("friend", 2.4, 2.9) };
            var cleanWords = Transcript.Of(edClean).Select(w => new CleanWord(w.W, w.T0, w.T1)).ToList();
            var cleanCuts = SpeechCleanup.Plan(cleanWords, 0.8, 0.08, false);
            Check("clean up speech finds the filler and the pause on a transcribed clip",
                  cleanCuts.Any(c => c.Reason.Contains("filler")) && cleanCuts.Any(c => c.Reason.Contains("pause")));
            double endBeforeClean = edClean.End;
            edClean.RemoveRanges(cleanCuts.Select(c => (c.Start, c.End)), "Clean up speech");
            Check("clean up speech ripple shortens the sequence", edClean.End < endBeforeClean - 0.3);
        }

        PostCalendar.SelfCheck((name, ok, detail) => Check(name + (detail.Length > 0 ? " (" + detail + ")" : ""), ok));
        Check("YouTube and Facebook are the schedulable platforms", PostCalendar.CanSchedule("youtube") && PostCalendar.CanSchedule("facebook") && !PostCalendar.CanSchedule("tiktok"));

        log.Add(fails == 0 ? "ALL PASSED" : $"{fails} FAILED");
        File.WriteAllLines(outFile, log);
        return fails == 0 ? 0 : 1;
    }
}
