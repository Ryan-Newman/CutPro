# Renders every catalog item on real footage and checks it. Usage: python3 validate.py [id-prefix]
import json, os, re, subprocess, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from catalog import ITEMS
W, H, FPS, CLIP = 540, 960, 30, 3.0
FONTS = {"FONT": "fonts/Anton-Regular.ttf", "FONT2": "fonts/Montserrat-VF.ttf", "SYMFONT": "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"}
FORBIDDEN = {"eq","boxblur","perspective","frei0r","subtitles","ass","hqdn3d","smartblur","zscale","delogo","colormatrix","super2xsai","stereo3d","pp","spp","uspp","fspp","pp7",
             "mpdecimate","owdenoise","sab","cover_rect","find_rect","vaguedenoiser","signature","tinterlace","pullup","phase","repeatfields","mptestsrc","lensfun","vidstabdetect","vidstabtransform","ocr","frei0r_src","interlace","kerndeint","mcdeint","nnedi","w3fdif","qp","geq_gpl"}
os.makedirs("out", exist_ok=True); os.makedirs("tmp", exist_ok=True)
open("tmp/t1.txt","w").write("PEACE, BE STILL"); open("tmp/t2.txt","w").write("Mark 4:39 KJV")
def filters_in(g):
    g = re.sub(r"'[^']*'", "''", g)
    names = []
    for part in re.split(r"[;,]", g):
        part = re.sub(r"^\s*(\[[^\]]*\]\s*)*", "", part)
        m = re.match(r"([a-z0-9_]+)", part)
        if m: names.append(m.group(1))
    return names
def subst(it):
    vals = {"W": W, "H": H, "FPS": FPS, "TF1": "tmp/t1.txt", "TF2": "tmp/t2.txt", "LUTDIR": "luts"}
    vals.update(FONTS)
    for p in it["params"]:
        v = p["default"]
        if isinstance(v, str) and v.startswith("#"): v = "0x" + v[1:]
        vals[p["key"]] = v
    if it["inputs"] == 2 and "D" in vals: vals["OFF"] = round(CLIP - vals["D"], 3)
    vals.setdefault("AT", 0.5); vals.setdefault("LEN", it.get("durationDefault") or 1.0); vals["HL"] = round(vals["LEN"]/2,4)
    vals.update(W2=W//2,H2=H//2,W3=W//3,H3=H//3,W4=W//4,H4=H//4,LS=round(H*0.012))
    if "D" in vals: vals.update(HD=round(vals["D"]/2,4), D4=round(vals["D"]*0.4,4), D6=round(vals["D"]*0.6,4))
    vals.setdefault("din", 0.45); vals.setdefault("fin", 0.35); vals.setdefault("fout", 0.35)
    st = it.get("sampleText") or ["PEACE, BE STILL", "Mark 4:39 KJV"]
    if len(st) < 2: st = st + ["Mark 4:39 KJV"]
    for i, txt in enumerate(st[:2]):
        fn = "tmp/%s-%d.txt" % (it["id"], i + 1); open(fn, "w").write(txt or " "); vals["TF%d" % (i + 1)] = fn
    vals["FOUTST"] = round(vals["LEN"] - vals["fout"], 4)
    g = re.sub(r"\$\[(\w+)\]", lambda m: str(vals[m.group(1)]), it["ffmpeg"])
    return g, vals
def frame(path, t, size="270x480"):
    r = subprocess.run(["ffmpeg","-v","error","-ss",str(t),"-i",path,"-frames:v","1","-vf","scale="+size.replace("x",":"),"-f","rawvideo","-pix_fmt","rgb24","-"], capture_output=True)
    return r.stdout
def mad(a, b):
    n = min(len(a), len(b))
    return sum(abs(a[i]-b[i]) for i in range(0, n, 3)) / max(1, n//3) if n else -1
def stats(a):
    ys = [a[i] for i in range(1, len(a), 3)]
    m = sum(ys)/max(1,len(ys)); v = sum((y-m)**2 for y in ys)/max(1,len(ys))
    return m, v**0.5
res = []; pref = sys.argv[1] if len(sys.argv) > 1 else ""
for it in ITEMS:
    if not it["id"].startswith(pref): continue
    row = {"id": it["id"], "ok": False}
    if it["ffmpeg"] == "GENERATED":
        row.update(ok=True, skipped="generator item; covered by generator unit test"); res.append(row); continue
    bad = [f for f in filters_in(it["ffmpeg"]) if f in FORBIDDEN]
    if bad: row["error"] = "GPL/libass-only filter: " + ",".join(bad); res.append(row); continue
    g, v = subst(it)
    out = "out/%s.mp4" % it["id"]
    cmd = ["ffmpeg","-v","error","-y","-i","a.mp4"] + (["-i","b.mp4"] if it["inputs"] == 2 else []) + ["-filter_complex", g, "-map", "[v]", "-t", str(CLIP), "-c:v","libx264","-preset","ultrafast","-pix_fmt","yuv420p", out]
    t0 = time.time(); r = subprocess.run(cmd, capture_output=True, text=True); row["sec"] = round(time.time()-t0, 2)
    if r.returncode != 0 or r.stderr.strip():
        row["error"] = (r.stderr.strip() or "exit %d" % r.returncode)[-400:]; res.append(row); continue
    if it["inputs"] == 2 and "OFF" in v: ts = [v["OFF"] + v["D"]*f for f in (0.3, 0.5, 0.7)]
    elif it["category"] in ("title","text-animation","sticker"): ts = [v["AT"] + min(v["LEN"], 2.4)*f for f in (0.3, 0.6, 0.9)]
    elif it["category"] == "effect" and "LEN" in [p["key"] for p in it["params"]]: ts = [min(CLIP-0.1, v["AT"] + min(v["LEN"],2.4)*f) for f in (0.1, 0.4, 0.8)]
    else: ts = [0.8, 1.5, 2.4]
    samples = []
    for tm in ts:
        o = frame(out, tm); d = [mad(o, frame("a.mp4", tm))]
        if it["inputs"] == 2: d.append(mad(o, frame("b.mp4", max(0, tm - v.get("OFF", 0)))))
        m, sd = stats(o); samples.append((round(tm,2), round(min(d),2), round(m,1), round(sd,1)))
    row["samples"] = samples
    row["ok"] = any(s[1] > 0.6 and s[2] > 12 and s[3] > 6 for s in samples)
    if not row["ok"]: row["error"] = "frame check failed"
    res.append(row)
json.dump(res, open("validation.json","w"), indent=1)
fails = [r for r in res if not r["ok"]]
print("items", len(res), "pass", len(res)-len(fails), "fail", len(fails), "total sec", round(sum(r.get("sec",0) for r in res),1))
for f in fails: print(" FAIL", f["id"], f.get("error","")[:300].replace("\n"," | "), f.get("samples"))
