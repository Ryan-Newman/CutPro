# V-Edit effects catalog v1 (source of truth for spec + validation). Tokens are $[NAME]; see TOKENS in the spec.
import json, re
ITEMS = []
def P(key, label, lo, hi, d, unit=""):
    return {"key": key, "label": label, "min": lo, "max": hi, "default": d, "unit": unit}
def add(cat, id, name, pack, tmpl, dur=None, params=(), tags=(), mobile="M1", overlap=None, existing=None, note="", inputs=1, sonduck=False):
    it = {"id": id, "name": name, "category": cat, "pack": pack, "durationDefault": dur, "params": list(params),
          "tags": list(tags), "ffmpeg": tmpl, "mobile": mobile, "inputs": inputs}
    if overlap is not None: it["overlap"] = overlap
    if existing: it["existing"] = existing
    if note: it["note"] = note
    if sonduck: it["sonduckInspired"] = True
    ITEMS.append(it)

FIO = "if(lt(t,$[fin]),t/$[fin],if(gt(t,$[LEN]-$[fout]),max(0,($[LEN]-t)/$[fout]),1))"
LAYER = "color=c=black@0:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba"
PLACE = "setpts=PTS+$[AT]/TB[L];[0:v][L]overlay=eof_action=pass:format=auto[v]"
FADEP = [P("fin","Fade in",0.05,1.5,0.35,"s"), P("fout","Fade out",0.05,1.5,0.35,"s")]
EOUT = "(1-pow(1-min(1,t/$[din]),3))"
EBACK = "(1+2.70158*pow(min(1,t/$[din])-1,3)+1.70158*pow(min(1,t/$[din])-1,2))"
WIN = "between(t,$[AT],$[AT]+$[LEN])"

# ---------------- TRANSITIONS ----------------
def X(id, name, pack, xf, dur, tags, existing=None, mobile="M1", overlap=True, sonduck=False):
    add("transition", id, name, pack, "[0:v][1:v]xfade=transition="+xf+":duration=$[D]:offset=$[OFF][v]", dur,
        [P("D","Duration",0.1,2.5,dur,"s")], tags, mobile, overlap, existing, sonduck=sonduck, inputs=2)
X("tr.dissolve","Cross Dissolve","minimal","fade",0.6,["classic","soft"],existing="Cross Dissolve")
X("tr.dip-black","Dip to Black","sermon-essentials","fadeblack",0.8,["classic","calm"],existing="Dip to Black")
X("tr.dip-white","Dip to White","sermon-essentials","fadewhite",0.6,["classic","heaven","light"],existing="Dip to White")
X("tr.fade-gray","Fade Through Gray","minimal","fadegrays",0.8,["soft","mono"])
X("tr.fade-fast","Quick Fade","minimal","fadefast",0.35,["fast","clean"])
X("tr.ink-bleed","Ink Bleed","cinematic","distance",0.8,["organic","dream"],mobile="M2")
X("tr.wipe-left","Wipe Left","minimal","wipeleft",0.5,["wipe"],existing="Wipe Left")
X("tr.wipe-up","Wipe Up","minimal","wipeup",0.5,["wipe"],existing="Wipe Up")
X("tr.soft-wipe-left","Soft Wipe Left","minimal","smoothleft",0.6,["wipe","soft"])
X("tr.soft-wipe-up","Soft Wipe Up","minimal","smoothup",0.6,["wipe","soft"])
X("tr.diag-tl","Diagonal Wipe","minimal","diagtl",0.6,["wipe"],existing="Diagonal Wipe")
X("tr.radial","Radial Sweep","sermon-essentials","radial",0.7,["clock","reveal"],existing="Clock Wipe")
X("tr.iris-open","Iris Open","sermon-essentials","circleopen",0.7,["iris","reveal"],existing="Iris Round")
X("tr.iris-close","Iris Close","cinematic","circleclose",0.7,["iris","ending"])
X("tr.barn-open","Barn Doors","cinematic","horzopen",0.7,["doors","reveal"],existing="Barn Doors")
X("tr.split-open","Split Open","cinematic","vertopen",0.7,["doors","reveal"])
X("tr.slice-h","Slice Left","shorts-energy","hlslice",0.5,["slice","energy"],sonduck=True)
X("tr.slice-v","Slice Up","shorts-energy","vuslice",0.5,["slice","energy"],sonduck=True)
X("tr.wind-left","Wind Left","shorts-energy","hlwind",0.6,["wind","energy"])
X("tr.wind-up","Wind Up","shorts-energy","vuwind",0.6,["wind","energy"])
X("tr.cover-up","Card Cover Up","shorts-energy","coverup",0.45,["card","swipe"])
X("tr.reveal-down","Card Reveal Down","minimal","revealdown",0.45,["card","swipe"])
X("tr.squeeze","Squeeze","shorts-energy","squeezeh",0.5,["squeeze","fun"],mobile="M2")
X("tr.pixelize","Pixelize","retro","pixelize",0.6,["pixel","retro","glitch"],existing="Pixel Wipe")
X("tr.cover-left","Card Cover Left","shorts-energy","coverleft",0.45,["card","swipe"])
X("tr.hblur","Motion Smear","shorts-energy","hblur",0.5,["blur","whip"])
for d,xf,bx,nm in [("left","slideleft",1,"Whip Pan Left"),("right","slideright",1,"Whip Pan Right"),("up","slideup",0,"Whip Pan Up"),("down","slidedown",0,"Whip Pan Down")]:
    bl = "avgblur=sizeX=$[blur]:sizeY=1" if bx else "avgblur=sizeX=1:sizeY=$[blur]"
    add("transition","tr.whip-"+d,nm,"shorts-energy",
        "[0:v][1:v]xfade=transition="+xf+":duration=$[D]:offset=$[OFF],"+bl+":enable='between(t,$[OFF]+$[D]*0.15,$[OFF]+$[D]*0.85)'[v]",
        0.35,[P("D","Duration",0.15,1,0.35,"s"),P("blur","Blur",4,80,36,"px")],["whip","fast","trending"],"M1",True,
        existing=("Push Left" if d=="left" else None),sonduck=True,inputs=2)
add("transition","tr.zoom-through","Zoom Through","shorts-energy",
    "[0:v]zoompan=z='1+$[amt]*max(0,it-$[OFF])/$[D]':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],gblur=sigma=$[blur]:enable='gte(t,$[OFF]+$[D]*0.4)'[a1];"
    "[1:v]zoompan=z='1+$[amt]*max(0,1-it/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],gblur=sigma=$[blur]:enable='lt(t,$[D]*0.6)'[b1];"
    "[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]",0.45,
    [P("D","Duration",0.2,1.2,0.45,"s"),P("amt","Zoom amount",0.2,2,0.8,"x"),P("blur","Blur",0.5,30,8,"px")],["zoom","warp","trending","fast"],"M1",True,
    existing="Cross Zoom",sonduck=True,inputs=2)
add("transition","tr.zoom-out-through","Zoom Out Through","shorts-energy",
    "[0:v]scale=iw*1.6:ih*1.6,zoompan=z='1.6-0.6*min(1,max(0,it-$[OFF])/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][a1];"
    "[1:v]scale=iw*1.6:ih*1.6,zoompan=z='1+0.6*min(1,it/$[D])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS][b1];"
    "[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]",0.5,[P("D","Duration",0.2,1.2,0.5,"s")],["zoom","pull"],"M1",True,inputs=2,
    note="zoompan cannot zoom below 1x, so clips are pre-scaled 1.6x; A runs 1.6->1 (appears to pull out), B runs 1->1.6.")
add("transition","tr.spin","Spin Blur","shorts-energy",
    "[0:v]scale=iw*1.5:ih*1.5,rotate='$[deg]*PI/180*pow(max(0,t-$[OFF])/$[D],2)':ow=$[W]:oh=$[H]:c=black,gblur=sigma=$[blur]:enable='gte(t,$[OFF]+$[D]*0.3)'[a1];"
    "[1:v]scale=iw*1.5:ih*1.5,rotate='-$[deg]*PI/180*pow(max(0,1-t/$[D]),2)':ow=$[W]:oh=$[H]:c=black,gblur=sigma=$[blur]:enable='lt(t,$[D]*0.7)'[b1];"
    "[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]",0.45,
    [P("D","Duration",0.2,1,0.45,"s"),P("deg","Spin",30,360,180,"deg"),P("blur","Blur",0.5,30,10,"px")],["spin","energy"],"M1",True,existing="Spin In",inputs=2)
GQ = "if(lt(mod(floor(Y/$[band])+floor(T*23),5),1),$[shift]*sin(T*70),0)"
add("transition","tr.glitch-cut","RGB Glitch Cut","retro",
    "[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],format=gbrp,"
    "geq=r='r(X+"+GQ+"+$[split],Y)':g='g(X+"+GQ+",Y)':b='b(X+"+GQ+"-$[split],Y)':enable='between(t,$[OFF]-0.1,$[OFF]+$[D]+0.1)',format=yuv420p[v]",
    0.25,[P("D","Duration",0.1,0.8,0.25,"s"),P("shift","Tear",0,120,48,"px"),P("split","RGB split",0,40,12,"px"),P("band","Band height",8,120,36,"px")],
    ["glitch","rgb","trending","tech"],"M1",True,existing="Block Glitch",sonduck=True,inputs=2,
    note="geq runs only inside the enable window; production trims the graph to the transition segment.")
add("transition","tr.flash-white","Flash Cut","shorts-energy",
    "[0:v][1:v]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(P,0.5),A,B)*abs(2*P-1)+if(eq(PLANE,0),235,128)*(1-abs(2*P-1))'[v]",
    0.25,[P("D","Duration",0.1,0.8,0.25,"s")],["flash","beat","trending"],"M1",True,inputs=2,
    note="No st()/ld() in xfade expressions: xfade evaluates slices on several threads that share the variable registers (caused banding in testing). xfade P runs 1 -> 0 (verified: 10% in, output is 27 dB PSNR to A vs 7.6 dB to B).")
add("transition","tr.dip-gold","Gold Flash","sermon-essentials",
    "[0:v][1:v]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(P,0.5),A*(2*P-1)+if(eq(PLANE,0),191,if(eq(PLANE,1),71,150))*(2-2*P),B*(1-2*P)+if(eq(PLANE,0),191,if(eq(PLANE,1),71,150))*(2*P))'[v]",
    0.5,[P("D","Duration",0.2,1.5,0.5,"s")],["gold","worship","brand"],"M1",True,inputs=2,
    note="191/71/150 = #F0D05A in limited-range BT.709 YUV (engine computes it from the accent colour).")
add("transition","tr.light-leak","Light Leak Burn","light-film",
    "[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF][x];"
    "gradients=s=$[W]x$[H]:c0=0xFFD08A@0.95:c1=0xFF6A1A@0.6:c2=black@0:nb_colors=3:type=radial:speed=$[speed]:seed=$[seed]:d=$[D]:r=$[FPS],"
    "fade=t=in:st=0:d=$[HD]:alpha=1,fade=t=out:st=$[HD]:d=$[HD]:alpha=1,setpts=PTS+$[OFF]/TB[lk];[x][lk]overlay=eof_action=pass:format=auto[v]",
    1.0,[P("D","Duration",0.4,2.5,1.0,"s"),P("speed","Drift",0.005,0.05,0.02),P("seed","Variation",1,99,7)],["light leak","warm","film","worship"],"M1",True,existing="Light Leak",inputs=2,sonduck=True)
add("transition","tr.film-burn","Film Burn","light-film",
    "[0:v][1:v]xfade=transition=fadewhite:duration=$[D]:offset=$[OFF][x];"
    "gradients=s=$[W]x$[H]:c0=0xFFF2C0@1:c1=0xE85A20@0.9:c2=0x5A0A00@0:nb_colors=3:type=radial:x0=$[W4]:y0=$[H2]:x1=$[W]:y1=$[H]:speed=0.04:seed=$[seed]:d=$[D]:r=$[FPS],colorchannelmixer=aa=0.85,"
    "fade=t=in:st=0:d=$[D4]:alpha=1,fade=t=out:st=$[D6]:d=$[D4]:alpha=1,setpts=PTS+$[OFF]/TB[lk];[x][lk]overlay=eof_action=pass:format=auto[v]",
    0.9,[P("D","Duration",0.4,2,0.9,"s"),P("seed","Variation",1,99,3)],["film","burn","retro"],"M1",True,existing="Film Burn",inputs=2)
add("transition","tr.impact-shake","Impact Shake","shorts-energy",
    "[1:v]scale=iw*1.08:ih*1.08,crop=$[W]:$[H]:x='(iw-ow)/2+$[amp]*sin(t*83)*exp(-t*$[decay])':y='(ih-oh)/2+$[amp]*cos(t*67)*exp(-t*$[decay])'[b1];[0:v][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]",
    0.1,[P("D","Cut blend",0.04,0.3,0.1,"s"),P("amp","Shake",4,60,24,"px"),P("decay","Settle speed",2,20,7)],["shake","impact","beat"],"M1",False,existing="Shake Cut",sonduck=True,inputs=2,
    note="Cut-based: only B is processed, so mobile can implement it as an in-effect on B after a hard cut.")
add("transition","tr.punch-cut","Punch-In Cut","shorts-energy",
    "[0:v]settb=AVTB[a1];[1:v]zoompan=z='1+$[amt]*exp(-it*$[decay])':x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS],settb=AVTB[b1];[a1][b1]xfade=transition=fade:duration=$[D]:offset=$[OFF][v]",
    0.08,[P("D","Cut blend",0.04,0.3,0.08,"s"),P("amt","Punch",0.05,0.6,0.25,"x"),P("decay","Settle speed",2,20,8)],["zoom","punch","beat","trending"],"M1",False,existing="Zoom Punch",inputs=2)
add("transition","tr.luma-reveal","Light Through","cinematic",
    "[0:v]format=yuv444p[a4];[1:v]format=yuv444p[b4];[a4][b4]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(gt(a0(X,Y)/255,P),B,A)',format=yuv420p[v]",
    1.0,[P("D","Duration",0.4,2.5,1.0,"s")],["luma","light","cinematic"],"M2",True,inputs=2,
    note="Brightest parts of A give way to B first. Inputs forced to yuv444p so a0(X,Y) lines up on every plane.")
add("transition","tr.blinds","Blinds","minimal",
    "[0:v]format=yuv444p[a4];[1:v]format=yuv444p[b4];[a4][b4]xfade=transition=custom:duration=$[D]:offset=$[OFF]:expr='if(lt(mod(Y,$[band])/$[band],1-P),B,A)',format=yuv420p[v]",
    0.6,[P("D","Duration",0.2,1.5,0.6,"s"),P("band","Slat height",8,160,48,"px")],["blinds","stripes"],"M1",True,existing="Venetian Blinds",inputs=2)
add("transition","tr.blur-dissolve","Blur Dissolve","cinematic",
    "[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],gblur=sigma=$[blur]/2:enable='between(t,$[OFF],$[OFF]+$[D]/3)',gblur=sigma=$[blur]:enable='between(t,$[OFF]+$[D]/3,$[OFF]+2*$[D]/3)',gblur=sigma=$[blur]/2:enable='between(t,$[OFF]+2*$[D]/3,$[OFF]+$[D])'[v]",
    0.7,[P("D","Duration",0.2,2,0.7,"s"),P("blur","Blur",2,40,16,"px")],["blur","soft","dream"],"M1",True,inputs=2)
add("transition","tr.chroma-dissolve","Chromatic Dissolve","retro",
    "[0:v][1:v]xfade=transition=fade:duration=$[D]:offset=$[OFF],rgbashift=rh=-$[split]:bh=$[split]:enable='between(t,$[OFF],$[OFF]+$[D])'[v]",
    0.5,[P("D","Duration",0.2,1.5,0.5,"s"),P("split","RGB split",2,40,14,"px")],["rgb","chromatic"],"M1",True,inputs=2)
add("transition","tr.page-turn","Page Turn","scripture-essentials",
    "[0:v][1:v]xfade=transition=revealleft:duration=$[D]:offset=$[OFF][v]",1.0,[P("D","Duration",0.4,2,1.0,"s")],["page","bible","scripture"],"M1",True,
    existing="Bible Page Turn",inputs=2,note="WPF keeps its existing parchment page engine; Avalonia/Mac use revealleft; iOS uses CIPageCurlTransition.")

# ---------------- TITLES ----------------
def T(id,name,pack,draw,dur=4.0,tags=(),params=(),existing=None,mobile="M1",note="",sonduck=False):
    add("title",id,name,pack,LAYER+","+draw+","+PLACE,dur,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",1,15,dur,"s")]+FADEP+list(params),tags,mobile,existing=existing,note=note,sonduck=sonduck)
def dt(font="$[FONT]", tf="$[TF1]", color="$[color]", rest=""):
    return "drawtext=fontfile='"+font+"':textfile='"+tf+"':expansion=none:fontcolor="+color+":alpha='"+FIO+"':"+rest
COL = [P("color","Accent color","#000000","#FFFFFF","#F0D05A","color")]
T("ti.sermon-title","Sermon Title Card","sermon-essentials",
  "drawbox=x=0:y=0:w=iw:h=ih:color=black@0.45:t=fill,drawbox=x=iw*0.2:y=ih*0.43:w=iw*0.6:h=4:color=$[color]:t=fill,"
  +dt(rest="fontsize=h*0.075:x=(w-tw)/2:y=h*0.45")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.03:x=(w-tw)/2:y=h*0.55"),4,["sermon","title","card"],COL)
T("ti.sermon-title-lower","Sermon Title, Lower","sermon-essentials",
  "drawbox=x=0:y=ih*0.58:w=iw:h=ih*0.15:color=black@0.55:t=fill,"+dt(rest="fontsize=h*0.055:x=w*0.07:y=h*0.595")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.026:x=w*0.07:y=h*0.67"),4,["sermon","lower third"],COL)
T("ti.series-bumper","Series Bumper","sermon-essentials",
  "drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.85:t=fill,"+dt(rest="fontsize=h*0.09:x=(w-tw)/2:y='h*0.42+h*0.03*(1-"+EOUT+")'")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.028:x=(w-tw)/2:y=h*0.54"),3,["series","bumper","intro"],COL+[P("din","Rise time",0.1,1.5,0.6,"s")])
T("ti.point-title","Point Title","sermon-essentials",
  dt(rest="fontsize=h*0.12:x=w*0.08:y=h*0.30:borderw=4:bordercolor=black@0.6")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.04:x=w*0.08:y=h*0.43:borderw=2:bordercolor=black@0.6"),3,["point","outline","sermon"],COL)
T("ti.verse-card","Scripture Verse Card","scripture-essentials",
  "drawbox=x=iw*0.06:y=ih*0.30:w=iw*0.88:h=ih*0.36:color=0x0B0B0B@0.72:t=fill,drawbox=x=iw*0.06:y=ih*0.30:w=6:h=ih*0.36:color=$[color]:t=fill,"
  +dt(color="0xF5EBD7",rest="fontsize=h*0.032:line_spacing=$[LS]:x=w*0.11:y=h*0.33")+","+dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.026:x=w*0.11:y=h*0.60"),6,["scripture","verse","kjv"],COL,
  existing="Scripture card",note="Engine pre-wraps the verse to 0.78*W using FreeType metrics of the same font (max 7 lines) into TF1; reference goes in TF2.")
T("ti.verse-full","Scripture Full Screen","scripture-essentials",
  "drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.8:t=fill,"+dt(color="0xF5EBD7",rest="fontsize=h*0.04:line_spacing=$[LS]:x=(w-tw)/2:y=(h-th)/2")+","+dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.028:x=(w-tw)/2:y=h*0.72"),7,["scripture","verse","full"],COL,existing="Scripture full screen")
T("ti.verse-lower","Scripture Lower Third","scripture-essentials",
  "drawbox=x=iw*0.05:y=ih*0.56:w=iw*0.9:h=ih*0.17:color=0x0B0B0B@0.7:t=fill,drawbox=x=iw*0.05:y=ih*0.56:w=iw*0.9:h=3:color=$[color]:t=fill,"
  +dt(color="white",rest="fontsize=h*0.024:line_spacing=$[LS]:x=w*0.08:y=h*0.575")+","+dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.022:x=w*0.08:y=h*0.695"),6,["scripture","lower third"],COL,existing="Verse lower third")
T("ti.reference-bug","Reference Bug","scripture-essentials",
  "drawbox=x=iw*0.05:y=ih*0.06:w=iw*0.34:h=ih*0.045:color=$[color]@0.95:t=fill,"+dt(color="0x0B0B0B",rest="fontsize=h*0.024:x=w*0.07:y=h*0.071"),5,["scripture","reference","corner"],COL,existing="Reference bug")
T("ti.pastor-tag","Pastor Name Tag","sermon-essentials",
  "drawbox=x=iw*0.06:y=ih*0.62:w=8:h=ih*0.085:color=$[color]:t=fill,drawbox=x=iw*0.06+8:y=ih*0.62:w=iw*0.66:h=ih*0.085:color=0x0B0B0B@0.75:t=fill,"
  +dt(color="white",rest="fontsize=h*0.03:x=w*0.1:y=h*0.628")+","+dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.02:x=w*0.1:y=h*0.668"),4,["name","pastor","lower third"],COL,existing="Lower third — bar")
T("ti.name-minimal","Name, Minimal Line","minimal",
  "drawbox=x=iw*0.08:y=ih*0.685:w=iw*0.25:h=2:color=white@0.9:t=fill,"+dt(color="white",rest="fontsize=h*0.028:x=w*0.08:y=h*0.64")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.018:x=w*0.08:y=h*0.695"),4,["name","minimal","lower third"])
T("ti.location-tag","Location Tag","minimal",
  "drawbox=x=iw*0.06:y=ih*0.08:w=iw*0.5:h=ih*0.045:color=black@0.55:t=fill,"+dt(color="white",rest="fontsize=h*0.022:x=w*0.09:y=h*0.092"),4,["location","place","corner"],existing="Location tag")
T("ti.hook-headline","Hook Headline","shorts-energy",dt(rest="fontsize=h*0.055:x=(w-tw)/2:y=h*0.12:borderw=6:bordercolor=black"),3,["hook","headline","top"],COL)
T("ti.question-hook","Question Hook","shorts-energy",
  "drawbox=x=iw*0.07:y=ih*0.1:w=iw*0.86:h=ih*0.11:color=white@0.95:t=fill,"+dt(color="0x0B0B0B",rest="fontsize=h*0.036:x=(w-tw)/2:y=h*0.135"),3,["hook","question","box"])
T("ti.big-word","Big Word Punch","shorts-energy",dt(rest="fontsize='h*0.14*"+EBACK+"':x=(w-tw)/2:y=(h-th)/2:borderw=8:bordercolor=black"),1.2,["punch","word","emphasis","trending"],COL+[P("din","Pop time",0.05,0.6,0.22,"s")])
T("ti.countdown-321","Countdown 3-2-1","shorts-energy",
  "drawtext=fontfile='$[FONT]':text='%{eif\\:ceil($[LEN]-t)\\:d}':fontcolor=$[color]:fontsize=h*0.22:x=(w-tw)/2:y=(h-th)/2:borderw=8:bordercolor=black",3,["countdown","timer"],COL,sonduck=True)
T("ti.service-countdown","Service Countdown","sermon-essentials",
  "drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.6:t=fill,drawtext=fontfile='$[FONT]':text='%{eif\\:floor(($[LEN]-t)/60)\\:d\\:2}\\:%{eif\\:mod(floor($[LEN]-t),60)\\:d\\:2}':fontcolor=white:fontsize=h*0.11:x=(w-tw)/2:y=(h-th)/2,"
  +dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.03:x=(w-tw)/2:y=h*0.62"),10,["countdown","service","live"],COL,sonduck=True,note="LEN up to 3600 s for pre-service loops; mm:ss zero-padded.")
T("ti.count-up","Count-Up Number","shorts-energy",
  "drawtext=fontfile='$[FONT]':text='%{eif\\:$[target]*"+EOUT.replace(",","\\,")+"\\:d}$[suffix]':fontcolor=$[color]:fontsize=h*0.12:x=(w-tw)/2:y=h*0.35:borderw=6:bordercolor=black,"
  +dt("$[FONT2]","$[TF2]","white","fontsize=h*0.03:x=(w-tw)/2:y=h*0.5"),3,["counter","stats","number"],COL+[P("target","Target number",1,1000000,1000),P("suffix","Suffix","","","+","text"),P("din","Count time",0.3,5,1.6,"s")],sonduck=True,
  note="Commas inside %{eif} must be escaped as \\, because drawtext splits expansion arguments on commas... verified in CI.")
add("title","ti.progress-bar","Progress Bar Timer","shorts-energy",
  "color=c=$[color]:s=$[W]x$[bar]:r=$[FPS]:d=$[LEN][pb];[0:v][pb]overlay=x='-W+W*min(1,(t-$[AT])/$[LEN])':y=0:eof_action=pass[v]",
  None,[P("AT","Start",0,600,0,"s"),P("LEN","Duration",1,180,3,"s"),P("bar","Height",4,30,10,"px")]+COL,["progress","timer","retention"],"M1",note="Default LEN = clip length. Sits at the TOP edge: the bottom edge is covered by the platforms' own scrubber.",sonduck=True)
T("ti.cta-subscribe","Subscribe Call to Action","sermon-essentials",
  "drawbox=x=iw*0.2:y=ih*0.68:w=iw*0.6:h=ih*0.065:color=0xCC0000@0.95:t=fill,"+dt(color="white",rest="fontsize=h*0.03:x=(w-tw)/2:y=h*0.695"),3,["cta","subscribe","end"])
T("ti.end-card","Follow End Card","sermon-essentials",
  "drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@0.88:t=fill,"+dt(rest="fontsize=h*0.05:x=(w-tw)/2:y=h*0.4")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.028:x=(w-tw)/2:y=h*0.5"),4,["cta","end card","follow"],COL,existing="Series end card")
T("ti.quote-card","Quote Card","minimal",
  "drawtext=fontfile='$[FONT]':text='“':fontcolor=$[color]:alpha='"+FIO+"':fontsize=h*0.12:x=w*0.08:y=h*0.26,"+dt(color="white",rest="fontsize=h*0.036:line_spacing=$[LS]:x=w*0.1:y=h*0.36:shadowx=2:shadowy=2:shadowcolor=black@0.7")+","
  +dt("$[FONT2]","$[TF2]","$[color]","fontsize=h*0.024:x=w*0.1:y=h*0.6"),5,["quote","pull quote"],COL,existing="Quote card")
T("ti.chapter","Chapter Marker","cinematic",
  dt(rest="fontsize=h*0.05:x=w*0.08:y=h*0.42")+",drawbox=x=iw*0.08:y=ih*0.49:w=iw*0.3:h=3:color=white@0.9:t=fill,"+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.03:x=w*0.08:y=h*0.51"),3,["chapter","section"],COL)
T("ti.date-stamp","Date Stamp","minimal",dt(color="white",rest="fontsize=h*0.022:x=w-tw-w*0.06:y=h*0.06:shadowx=1:shadowy=1:shadowcolor=black"),4,["date","event"])
T("ti.event-promo","Event Promo","sermon-essentials",
  "drawbox=x=0:y=ih*0.62:w=iw:h=ih*0.2:color=$[color]@0.95:t=fill,"+dt(color="0x0B0B0B",rest="fontsize=h*0.05:x=(w-tw)/2:y=h*0.645")+","+dt("$[FONT2]","$[TF2]","0x0B0B0B","fontsize=h*0.026:x=(w-tw)/2:y=h*0.73"),5,["event","promo","announcement"],COL)
T("ti.prayer-prompt","Prayer Prompt","sermon-essentials",
  "drawbox=x=iw*0.1:y=ih*0.15:w=iw*0.8:h=ih*0.08:color=0x0B0B0B@0.75:t=fill,drawbox=x=iw*0.1:y=ih*0.15:w=iw*0.8:h=ih*0.08:color=$[color]:t=3,"+dt(color="white",rest="fontsize=h*0.028:x=(w-tw)/2:y=h*0.175"),4,["prayer","engagement","comment"],COL)
T("ti.amen-stamp","Amen Stamp","sermon-essentials",dt(rest="fontsize='h*0.16*"+EBACK+"':x=(w-tw)/2:y=(h-th)/2:borderw=6:bordercolor=0x0B0B0B"),1.5,["amen","stamp","worship"],COL+[P("din","Pop time",0.05,0.6,0.25,"s")])
T("ti.cinematic-title","Cinematic Film Title","cinematic",
  "drawbox=x=0:y=0:w=iw:h=ih*0.12:color=black:t=fill,drawbox=x=0:y=ih*0.88:w=iw:h=ih*0.12:color=black:t=fill,"+dt(color="white",rest="fontsize=h*0.06:x=(w-tw)/2:y=(h-th)/2")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.022:x=(w-tw)/2:y=h*0.56"),4,["cinematic","film","letterbox"],sonduck=True,
  note="SonduckFilm pairing: Anton title + Poppins subtitle. 'Wide' tracking = engine inserts U+2009 between glyphs (drawtext has no letter-spacing).")
T("ti.split-title","Split Slide Title","shorts-energy",
  dt(rest="fontsize=h*0.07:x='(w-tw)/2-w*(1-"+EOUT+")':y=h*0.4")+","+dt("$[FONT2]","$[TF2]","white","fontsize=h*0.07:x='(w-tw)/2+w*(1-"+EOUT+")':y=h*0.48"),3,["split","slide","kinetic"],COL+[P("din","Slide time",0.1,1.2,0.45,"s")],sonduck=True)
add("title","ti.neon","Neon Glow Title","light-film",
  LAYER+","+dt(rest="fontsize=h*0.07:x=(w-tw)/2:y=(h-th)/2")+",split[t1][t2];[t2]gblur=sigma=$[glow][g];[g][t1]overlay=format=auto,"+PLACE,
  4,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",1,15,4,"s")]+FADEP+COL+[P("glow","Glow",2,40,14,"px")],["neon","glow"],"M1",existing="Neon verse",sonduck=True)
add("title","ti.write-on","Handwritten Write-On","cinematic",
  LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.09:x=(w-tw)/2:y=(h-th)/2,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*clip((W*min(1,T/$[din])-X)/(W*0.04),0,1)',"+PLACE,
  3,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",1,10,3,"s"),P("din","Write time",0.3,4,1.4,"s")],["handwritten","script","signature"],"M2",sonduck=True,
  note="Soft left-to-right reveal of a script font (Caveat / Great Vibes). Stroke-order write-on needs glyph outlines: not in v1. Crop the layer to the text box before geq.")
T("ti.testimony-tag","Testimony Tag","sermon-essentials",
  "drawbox=x=iw*0.06:y=ih*0.07:w=iw*0.38:h=ih*0.05:color=$[color]:t=fill,"+dt(color="0x0B0B0B",rest="fontsize=h*0.028:x=w*0.08:y=h*0.08"),4,["testimony","tag","label"],COL)
T("ti.series-part","Series Part Badge","sermon-essentials",
  "drawbox=x=iw*0.72:y=ih*0.06:w=iw*0.22:h=ih*0.05:color=0x0B0B0B@0.8:t=fill,drawbox=x=iw*0.72:y=ih*0.06:w=iw*0.22:h=ih*0.05:color=$[color]:t=2,"+dt(rest="fontsize=h*0.024:x=w*0.745:y=h*0.072"),5,["series","part","badge"],COL)

add("title","ti.video-in-text","Video Inside Text","cinematic",
  "color=c=black:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=gray,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*$[size]:x=(w-tw)/2:y=(h-th)/2[mask];"
  "[0:v]split[base][fill];[fill]trim=start=$[AT]:duration=$[LEN],setpts=PTS-STARTPTS,format=rgba[f2];[f2][mask]alphamerge,fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1,setpts=PTS+$[AT]/TB[txt];"
  "[base]drawbox=x=0:y=0:w=iw:h=ih:color=0x0B0B0B@$[dim]:t=fill:enable='"+WIN+"'[dark];[dark][txt]overlay=eof_action=pass:format=auto[v]",
  2.5,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",1,10,2.5,"s")]+FADEP+[P("size","Text size (x height)",0.08,0.3,0.18),P("dim","Background darkness",0,1,0.9)],["video in text","track matte","title"],"M1",sonduck=True,
  note="SonduckFilm track-matte trick: the clip plays inside the letters over a darkened frame. Use a heavy font (Anton / Archivo Black) and 1-2 words.")

# ---------------- TEXT ANIMATIONS ----------------
def A(id,name,kind,tmpl,params=(),tags=(),mobile="M1",note="",sonduck=False,dur=2.5):
    add("text-animation",id,name,"motion-text",tmpl,dur,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",0.5,15,dur,"s"),P("din","Anim time",0.05,2,0.45,"s")]+list(params),[kind]+list(tags),mobile,note=note,sonduck=sonduck)
def DA(xe,ye,ae="1",fs="h*0.08"):
    return LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:borderw=3:bordercolor=black:fontsize='"+fs+"':x='"+xe+"':y='"+ye+"':alpha='"+ae+"',"+PLACE
def LT(extra):
    return LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2,"+extra+","+PLACE
PIN="min(1,t/$[din])"; POUT="max(0,1-($[LEN]-t)/$[din])"
A("an.fade-in","Fade In","in",DA("(w-tw)/2","(h-th)/2",PIN))
A("an.rise","Rise Up","in",DA("(w-tw)/2","(h-th)/2+h*0.06*(1-"+EOUT+")",PIN),tags=["slide"])
A("an.drop","Drop In","in",DA("(w-tw)/2","(h-th)/2-h*0.06*(1-"+EOUT+")",PIN),tags=["slide"])
A("an.slide-left","Slide In Left","in",DA("(w-tw)/2-w*0.6*(1-"+EOUT+")","(h-th)/2",PIN),tags=["slide"])
A("an.slide-right","Slide In Right","in",DA("(w-tw)/2+w*0.6*(1-"+EOUT+")","(h-th)/2",PIN),tags=["slide"])
A("an.pop","Pop","in",DA("(w-tw)/2","(h-th)/2","1","h*0.08*"+EBACK),tags=["scale","trending"],sonduck=True,note="Sonduck 'animated subtitles' curve: 0 -> 110% -> 100%; EBACK overshoot gives the same shape.")
A("an.zoom-settle","Zoom Settle","in",DA("(w-tw)/2","(h-th)/2",PIN,"h*0.08*(1+0.8*pow(1-"+PIN+",3))"),tags=["scale","zoom"])
A("an.bounce","Bounce In","in",DA("(w-tw)/2","(h-th)/2-h*0.15*abs(cos(3*PI*"+PIN+"))*pow(1-"+PIN+",2)"),tags=["bounce","fun"],sonduck=True)
A("an.slam","Slam In","in",DA("(w-tw)/2","(h-th)/2",PIN,"h*0.08*(1+1.2*pow(1-"+PIN+",2))"),tags=["scale","impact","kinetic"],sonduck=True,
  note="Scales from 2.2x down to 1x with ease-in; pairs with fx.impact. SonduckFilm 'stretch letters' (non-uniform scale) is mobile/desktop-native in v2.")
A("an.wipe-reveal","Wipe Reveal","in",LT("geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(X,W*min(1,T/$[din]))'"),tags=["wipe","reveal"])
A("an.mask-rise","Mask Rise","in",LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y='(h-th)/2+th*1.2*(1-"+EOUT+")',geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(Y,H/2+H*0.045)',"+PLACE,tags=["mask","rise","cinematic"],sonduck=True,
  note="Text rises from behind an invisible baseline (Sonduck track-matte reveal).")
A("an.blur-in","Blur In","in",LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x=(w-tw)/2:y=(h-th)/2:alpha='"+PIN+"',gblur=sigma=18:enable='lt(t,$[din]/3)',gblur=sigma=8:enable='between(t,$[din]/3,2*$[din]/3)',"+PLACE,tags=["blur","soft"])
A("an.glitch-in","Glitch In","in",LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.08:x='(w-tw)/2+lt(t,$[din])*rand(-1,1)*w*0.03':y=(h-th)/2:alpha='if(lt(t,$[din]),gt(rand(0,1),0.3),1)',rgbashift=rh=-8:bh=8:enable='lt(t,$[din])',"+PLACE,tags=["glitch","tech"],sonduck=True)
A("an.flicker-in","Flicker In","in",DA("(w-tw)/2","(h-th)/2","if(lt(t,$[din]),gt(rand(0,1),0.5),1)"),tags=["flicker","neon"])
add("text-animation","an.typewriter","Typewriter","motion-text","GENERATED",2.5,[P("cps","Characters per second",5,60,22)],["in","typewriter","type-on"],"M1",
    note="Generator emits one drawtext per prefix k of TF1 (own textfile), enable='between(t,AT+k/cps,AT+(k+1)/cps)', final full text after; cursor = drawtext text='|' alpha='lt(mod(t,0.8),0.4)'. Cap 200 chars. Reuses the existing 'Type-on quote' graphic.")
add("text-animation","an.word-by-word","Word by Word","motion-text","GENERATED",2.5,[P("wps","Words per second (no timings)",1,8,3)],["in","kinetic","word"],"M1",sonduck=True,
    note="Generator: one drawtext per word, x from FreeType advance widths (same font/size), enable from caption word timings (or uniform wps); each word gets Pop (EBACK) on its own start.")
A("an.fade-out","Fade Out","out",DA("(w-tw)/2","(h-th)/2","1-"+POUT))
A("an.slide-out-up","Slide Out Up","out",DA("(w-tw)/2","(h-th)/2-h*0.08*pow("+POUT+",2)","1-"+POUT),tags=["slide"])
A("an.zoom-away","Zoom Away","out",DA("(w-tw)/2","(h-th)/2","1-"+POUT,"h*0.08*(1+0.6*"+POUT+")"),tags=["scale"])
A("an.drop-out","Drop Out","out",DA("(w-tw)/2","(h-th)/2+h*0.3*pow("+POUT+",2)","1-"+POUT),tags=["gravity"])
A("an.wipe-out","Wipe Out","out",LT("geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*gt(X,W*max(0,1-($[LEN]-T)/$[din]))'"),tags=["wipe"])
A("an.pulse","Pulse","loop",DA("(w-tw)/2","(h-th)/2","1","h*0.08*(1+$[amp]*sin(2*PI*t*$[hz]))"),params=[P("amp","Amount",0.01,0.3,0.06),P("hz","Speed",0.2,4,1.2,"Hz")],tags=["pulse","heartbeat"])
A("an.float","Float","loop",DA("(w-tw)/2","(h-th)/2+h*$[amp]*sin(2*PI*t*$[hz])"),params=[P("amp","Amount",0.002,0.05,0.012),P("hz","Speed",0.1,2,0.5,"Hz")],tags=["float","calm"])
A("an.wiggle","Wiggle","loop",DA("(w-tw)/2+w*$[amp]*sin(2*PI*t*$[hz])*cos(PI*t*1.7*$[hz])","(h-th)/2+h*$[amp]*sin(2*PI*t*1.3*$[hz])"),params=[P("amp","Amount",0.001,0.03,0.006),P("hz","Speed",0.5,8,2,"Hz")],tags=["wiggle","shake"],sonduck=True,
  note="After Effects wiggle(2,50) equivalent: incommensurate sines per axis.")
A("an.shimmer","Shimmer","loop",DA("(w-tw)/2","(h-th)/2","0.75+0.25*sin(2*PI*t*$[hz])"),params=[P("hz","Speed",0.2,4,1.5,"Hz")],tags=["shimmer","glow"])
SW = "180*exp(-pow((X+0.4*Y-mod(T*$[speed],1.6)*W+0.3*W)/(W*0.05),2))"
A("an.light-sweep","Light Sweep","loop",LAYER+",drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=0xF0D05A:fontsize=h*0.09:x=(w-tw)/2:y=(h-th)/2,geq=r='min(255,r(X,Y)+"+SW+")':g='min(255,g(X,Y)+"+SW+")':b='min(255,b(X,Y)+"+SW+")':a='alpha(X,Y)',"+PLACE,
  params=[P("speed","Sweep speed",0.2,2,0.7)],tags=["sweep","shine","gold"],sonduck=True,note="CC Light Sweep equivalent on the text layer only.")

# ---------------- CAPTION STYLES ----------------
def C(id,name,font,fill,active,outline,box,anim,notes=""):
    add("caption-style",id,name,"captions-plus",
        "[0:v]drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontsize=h*$[fs]:fontcolor="+fill+":borderw=$[outline]:bordercolor=black"+(":box=1:boxcolor="+box+":boxborderw=12" if box else "")+":x=(w-tw)/2:y=h*$[ypos]:enable='"+WIN+"'[v]",
        None,[P("fs","Size (x height)",0.025,0.09,0.05),P("ypos","Vertical position",0.15,0.75,0.62),P("outline","Outline",0,12,outline,"px"),P("AT","Start",0,0,0,"s"),P("LEN","Duration",0,0,3,"s")],
        ["captions","font:"+font,"anim:"+anim],"M1",note=("Active word: "+active+". "+notes).strip())
    ITEMS[-1]["captionPreset"] = {"font":font,"fill":fill,"active":active,"outline":outline,"box":box,"anim":anim}
C("cap.bold-impact","Bold Impact","Anton","white","#F0D05A + 1.15x pop",8,None,"pop","All caps, 1-3 words per page.")
C("cap.one-word","One Word","Bebas Neue","white","#F0D05A",6,None,"pop","One word per page at 0.09H.")
C("cap.sermon-serif","Sermon Serif","Playfair Display","0xF5EBD7","gold underline bar",2,None,"fade","Sentence case, 2 lines max.")
C("cap.minimal","Minimal Clean","Inter","white","bold weight",0,None,"none","Soft shadow (shadowx=2:shadowy=2) instead of outline.")
C("cap.highlighter","Highlighter","Montserrat","0x0B0B0B","gold box behind active word",0,"white@0.95","box","Line in a white box; active word redrawn with box=1 boxcolor=0xF0D05A at its measured x.")
C("cap.black-box","Black Box","Montserrat","white","#F0D05A",0,"black@0.75","none","Broadcast-style line box.")
C("cap.neon","Neon","Righteous","0xF0D05A","white",0,None,"glow","Glow = blurred copy under the text (same graph as ti.neon).")
C("cap.typewriter","Typewriter Caption","Space Mono","white","type-on",4,None,"typewriter","Uses the an.typewriter generator per caption page.")
C("cap.stacked-pop","Stacked Pop","Poppins ExtraBold","white","#F0D05A 1.22x pop",7,None,"pop","Two stacked lines; active line larger.")
C("cap.scripture","Scripture Gold","Cinzel","0xF0D05A","white",3,None,"fade","For verses read aloud; pairs with ti.verse-lower.")
C("cap.marker","Marker","Permanent Marker","white","#F0D05A",5,None,"bounce","Hand-made feel (Apache-2.0 font).")
C("cap.karaoke-sweep","Karaoke Sweep","Montserrat","white","gold fill sweeps across the active word",6,None,"sweep","Active word drawn twice; gold copy clipped with geq alpha X < x0 + w*progress on a layer cropped to the word.")

# ---------------- VIDEO EFFECTS ----------------
def E(id,name,pack,chain,dur=None,params=(),tags=(),mobile="M1",existing=None,note="",sonduck=False):
    add("effect",id,name,pack,"[0:v]"+chain+"[v]",dur,list(params),tags,mobile,existing=existing,note=note,sonduck=sonduck)
ATP=[P("AT","Start",0,600,0.5,"s"),P("LEN","Length",0.1,600,1.0,"s")]
ZP=":x='iw/2-iw/zoom/2':y='ih/2-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS]"
E("fx.zoom-punch","Zoom Punch","shorts-energy","zoompan=z='1+$[amt]*gte(it,$[AT])*exp(-(it-$[AT])*$[decay])'"+ZP,0.6,ATP+[P("amt","Punch",0.05,0.6,0.2,"x"),P("decay","Settle",1,20,5)],["zoom","punch","beat","trending"],existing="Zoom Punch (transition)")
E("fx.punch-hold","Punch-In Hold","shorts-energy","zoompan=z='if(between(it,$[AT],$[AT]+$[LEN]),1+$[amt],1)':x='iw/2-iw/zoom/2':y='ih*$[yc]-ih/zoom/2':d=1:s=$[W]x$[H]:fps=$[FPS]",2,ATP+[P("amt","Zoom",0.04,0.5,0.15,"x"),P("yc","Focus height",0.2,0.8,0.4)],["zoom","jump cut","talking head","trending"],
  note="The most-used Shorts move: StoryCut measured 4-25% punch-ins held 2-5 s. Auto Edit can place these on sentence starts.")
E("fx.slow-push","Slow Push-In","cinematic","zoompan=z='1+$[amt]*min(1,max(0,it-$[AT])/$[LEN])'"+ZP,4,[P("AT","Start",0,600,0,"s"),P("LEN","Length",0.5,60,4,"s"),P("amt","Zoom",0.02,0.4,0.1,"x")],["ken burns","calm","push"])
E("fx.pull-out","Slow Pull-Out","cinematic","zoompan=z='1+$[amt]*(1-min(1,max(0,it-$[AT])/$[LEN]))'"+ZP,4,[P("AT","Start",0,600,0,"s"),P("LEN","Length",0.5,60,4,"s"),P("amt","Zoom",0.02,0.4,0.1,"x")],["ken burns","pull"])
E("fx.heartbeat","Heartbeat Zoom","shorts-energy","zoompan=z='1+$[amt]*pow(max(0,sin(2*PI*it*$[bpm]/60)),8)*between(it,$[AT],$[AT]+$[LEN])'"+ZP,2,ATP+[P("amt","Amount",0.02,0.3,0.06,"x"),P("bpm","Beats per minute",40,180,90)],["pulse","beat","music"])
SH="scale=w='trunc(iw*(1+2*$[amp]/$[H])/2)*2':h=-2,crop=$[W]:$[H]:"
E("fx.shake","Camera Shake","shorts-energy",SH+"x='(iw-ow)/2+between(t,$[AT],$[AT]+$[LEN])*$[amp]*(sin(t*2*PI*$[hz])*0.6+sin(t*2*PI*$[hz]*2.3)*0.4)':y='(ih-oh)/2+between(t,$[AT],$[AT]+$[LEN])*$[amp]*(cos(t*2*PI*$[hz]*1.3)*0.6+sin(t*2*PI*$[hz]*3.1)*0.4)'",1,ATP+[P("amp","Strength",2,80,18,"px"),P("hz","Speed",1,20,6,"Hz")],["shake","wiggle","energy"],sonduck=True,
  note="SonduckFilm: wiggle(2,50) on Motion Tile with mirror edges; overscan by 2*amp replaces mirror edges.")
E("fx.impact","Impact Shake","shorts-energy",SH+"x='(iw-ow)/2+gte(t,$[AT])*$[amp]*sin((t-$[AT])*83)*exp(-(t-$[AT])*$[decay])':y='(ih-oh)/2+gte(t,$[AT])*$[amp]*cos((t-$[AT])*67)*exp(-(t-$[AT])*$[decay])'",0.5,ATP+[P("amp","Strength",4,100,30,"px"),P("decay","Settle",2,20,7)],["shake","impact","hit"])
E("fx.handheld","Handheld Drift","cinematic",SH.replace("$[amp]","$[amp]*1.5")+"x='(iw-ow)/2+$[amp]*(sin(t*0.9)+0.5*sin(t*2.3))':y='(ih-oh)/2+$[amp]*(cos(t*0.7)+0.5*sin(t*1.9))'",None,[P("amp","Strength",1,30,8,"px")],["handheld","documentary"])
E("fx.rgb-split","RGB Split","retro","rgbashift=rh=-$[split]:bh=$[split]:rv=$[vsplit]:enable='"+WIN+"'",0.6,ATP+[P("split","Horizontal",1,40,10,"px"),P("vsplit","Vertical",0,20,0,"px")],["rgb","chromatic","glitch"],sonduck=True)
GX="if(lt(mod(floor(Y/$[band])*7+floor(T*$[rate]),11),2),$[shift]*sin(T*97+Y),0)"
E("fx.glitch","Digital Glitch","retro","format=gbrp,geq=r='r(X+"+GX+"+$[split],Y)':g='g(X+"+GX+",Y)':b='b(X+"+GX+"-$[split],Y)':enable='"+WIN+"',noise=alls=18:allf=t:enable='"+WIN+"',format=yuv420p",0.6,
  ATP+[P("shift","Tear",0,160,60,"px"),P("split","RGB split",0,30,8,"px"),P("band","Band height",4,120,24,"px"),P("rate","Flicker rate",2,40,18,"Hz")],["glitch","tech","trending"],sonduck=True)
E("fx.vhs","VHS Tape","retro","chromashift=cbh=6:crh=-6,gblur=sigma=1.2,colortemperature=temperature=5200,noise=c0s=14:allf=t,drawgrid=w=iw:h=4:t=1:c=black@0.22",None,[],["vhs","retro","90s"],existing="VHS (look)")
E("fx.blur","Gaussian Blur","minimal","gblur=sigma=$[sigma]:enable='"+WIN+"'",1,ATP+[P("sigma","Blur",0.5,60,12,"px")],["blur","censor"])
E("fx.motion-blur","Motion Blur","cinematic","tmix=frames=$[frames]",None,[P("frames","Frames",2,9,4)],["motion blur","smooth"])
E("fx.light-trails","Light Trails","light-film","lagfun=decay=$[decay]",None,[P("decay","Trail length",0.8,0.99,0.93)],["trails","echo","worship","concert"])
add("effect","fx.flash","White Flash","shorts-energy","color=c=white:s=$[W]x$[H]:r=$[FPS]:d=$[LEN],format=rgba,fade=t=in:st=0:d=$[HL]:alpha=1,fade=t=out:st=$[HL]:d=$[HL]:alpha=1,setpts=PTS+$[AT]/TB[f];[0:v][f]overlay=eof_action=pass:format=auto[v]",
  0.2,[P("AT","Start",0,600,0.5,"s"),P("LEN","Length",0.06,1,0.2,"s")],["flash","beat"])
E("fx.strobe","Strobe","shorts-energy","lutyuv=y=val*0.25:enable='"+WIN+"*lt(mod(t*$[hz],1),0.5)'",1,ATP+[P("hz","Rate",2,20,8,"Hz")],["strobe","beat","energy"],note="Photosensitivity: UI shows a warning and caps rate at 3 Hz unless the user confirms.")
E("fx.freeze","Freeze Frame","shorts-energy","loop=loop=$[frames]:size=1:start=$[AT]*$[FPS],setpts=N/$[FPS]/TB",1.0,[P("AT","Freeze at",0,600,0.5,"s"),P("frames","Hold (frames)",6,180,30)],["freeze","pause","emphasis"],
  note="Timeline length grows by frames/FPS; the editor inserts the hold and ripples; audio gets matching silence.")
E("fx.speed-ramp","Speed Ramp","shorts-energy","setpts='(if(lt(T,$[AT]),T,if(lt(T,$[AT]+$[LEN]),$[AT]+(T-$[AT])*$[slow],$[AT]+$[LEN]*$[slow]+(T-$[AT]-$[LEN]))))/TB',fps=$[FPS]",1,ATP+[P("slow","Slow factor",1.5,8,3,"x")],["speed ramp","slow motion","trending"],sonduck=True,
  note="Video only; audio is remapped with chained atempo (each 0.5-2.0) or muted in the ramp. Desktop option: minterpolate=mi_mode=blend for smoother slow motion.")
E("fx.rewind","Rewind","retro","trim=start=$[AT]:duration=$[LEN],setpts=PTS-STARTPTS,reverse,setpts=N/$[FPS]/TB,rgbashift=rh=-4:bh=4,noise=alls=12:allf=t",1.5,ATP,["rewind","reverse","vhs"],mobile="M2",note="reverse buffers every frame: cap LEN at 5 s.")
E("fx.mirror","Mirror","minimal","crop=iw/2:ih:0:0,split[l][r];[r]hflip[rf];[l][rf]hstack",None,[],["mirror","symmetry"])
E("fx.pixelate","Pixelate","retro","split[o][p];[p]scale=w='trunc(iw/$[block])':h=-2,scale=$[W]:$[H]:flags=neighbor[pp];[o][pp]overlay=enable='"+WIN+"'",1,ATP+[P("block","Block size",4,64,20,"px")],["pixel","censor","retro"])
E("fx.lens-warp","Lens Warp","cinematic","lenscorrection=k1=$[k1]:k2=$[k2]",None,[P("k1","Barrel",-0.6,0.6,-0.15),P("k2","Edge",-0.6,0.6,0.02)],["lens","fisheye","warp"])
WV="$[amp]*sin(Y/$[wl]+T*$[spd])"
E("fx.wave","Wave Warp","shorts-energy","format=gbrp,geq=r='r(X+"+WV+",Y)':g='g(X+"+WV+",Y)':b='b(X+"+WV+",Y)':enable='"+WIN+"',format=yuv420p",1,ATP+[P("amp","Amplitude",1,60,12,"px"),P("wl","Wavelength",5,200,40,"px"),P("spd","Speed",0,20,6)],["wave","liquid","dream"],sonduck=True,existing="Distort: Wave")
E("fx.dream-glow","Dream Glow","light-film","format=gbrp,split[a][b];[b]gblur=sigma=$[radius][g];[a][g]blend=all_mode=screen:all_opacity=$[amount],format=yuv420p",None,[P("radius","Radius",4,60,24,"px"),P("amount","Amount",0.1,1,0.45)],["glow","dream","heaven","worship"],existing="Soft glow (look)",sonduck=True)
E("fx.bloom","Highlight Bloom","light-film","split[a][b];[b]lutyuv=y='if(gt(val,$[thr]),val,16)':u=128:v=128,format=gbrp,gblur=sigma=$[radius][g];[a]format=gbrp[a2];[a2][g]blend=all_mode=screen:all_opacity=$[amount],format=yuv420p",None,[P("thr","Threshold",120,235,180),P("radius","Radius",4,80,30,"px"),P("amount","Amount",0.1,1,0.6)],["bloom","glow","stage lights"],sonduck=True)
E("fx.tilt-shift","Tilt Shift","cinematic","format=yuv420p,split[a][b];[b]gblur=sigma=$[sigma][bl];nullsrc=s=$[W]x$[H]:r=$[FPS],format=yuv420p,geq=lum='255*min(1,pow(abs(Y/H-$[focus])/$[band],2))':cb=128:cr=128[m];[a][bl][m]maskedmerge=planes=1",None,[P("sigma","Blur",2,30,10,"px"),P("focus","Focus line",0.1,0.9,0.45),P("band","Sharp band",0.05,0.5,0.18)],["tilt shift","miniature"],mobile="M2",
  note="Static mask: render once to PNG and loop it instead of per-frame geq.")
E("fx.sketch","Sketch","retro","edgedetect=mode=colormix:high=0.2:low=0.05",None,[],["sketch","art"])
E("fx.invert-hit","Invert Hit","shorts-energy","negate=enable='"+WIN+"'",0.12,[P("AT","Start",0,600,0.5,"s"),P("LEN","Length",0.04,0.5,0.12,"s")],["invert","hit","beat"])
E("fx.vignette","Vignette Focus","cinematic","vignette=angle=$[angle]",None,[P("angle","Strength",0.1,1.2,0.55,"rad")],["vignette","focus"])
E("fx.sharpen","Sharpen","minimal","unsharp=lx=5:ly=5:la=$[amount]",None,[P("amount","Amount",0.1,2.5,0.8)],["sharpen","detail"])

add("effect","fx.split-2","Split Screen, Stacked","shorts-energy",
  "[0:v]crop=iw:ih/2:0:ih*$[ya][t];[1:v]crop=iw:ih/2:0:ih*$[yb][b];[t][b]vstack,drawbox=x=0:y=ih/2-$[line]/2:w=iw:h=$[line]:color=$[color]:t=fill[v]",
  None,[P("ya","Top clip framing",0,0.5,0.25),P("yb","Bottom clip framing",0,0.5,0.25),P("line","Divider",0,12,4,"px"),P("color","Divider color","#000000","#FFFFFF","#F0D05A","color")],["split screen","reaction","compare"],"M2",inputs=2,sonduck=True,
  note="Second input = the clip on the track above (or a picked clip). SonduckFilm: dominant shot first, crop both to clean halves.")

# ---------------- COLOR LOOKS ----------------
LOOKS = {
 "lk.sanctuary-gold": ("Sanctuary Gold","sermon-essentials",[("temp",0.25),("split",(0.35,0.25,0.15),0.10,(1.0,0.85,0.5),0.18),("contrast",3.0),("sat",1.05)],["warm","gold","worship"]),
 "lk.morning-light": ("Morning Light","sermon-essentials",[("lift",(0.04,0.03,0.02)),("gamma",(1.08,1.05,1.0)),("temp",0.12),("sat",0.95)],["soft","warm","bright"]),
 "lk.sunday-warm": ("Sunday Warm","sermon-essentials",[("temp",0.18),("contrast",2.5),("sat",1.1)],["warm","clean"]),
 "lk.ember": ("Ember","cinematic",[("temp",0.35),("split",(0.3,0.08,0.02),0.15,(1.0,0.7,0.35),0.12),("contrast",4.0),("sat",1.15)],["orange","fire","dramatic"]),
 "lk.teal-gold": ("Teal and Gold","cinematic",[("split",(0.0,0.45,0.5),0.22,(1.0,0.8,0.35),0.2),("contrast",4.0),("sat",1.1)],["teal","gold","blockbuster"]),
 "lk.cine-teal-orange": ("Cinematic Teal-Orange","cinematic",[("split",(0.0,0.35,0.45),0.28,(1.0,0.6,0.3),0.22),("contrast",5.0),("sat",1.15)],["teal","orange","film"]),
 "lk.bleach-bypass": ("Bleach Bypass","cinematic",[("mixmono",0.5),("contrast",7.0),("gamma",(0.95,0.95,0.95))],["desaturated","gritty"]),
 "lk.faded-matte": ("Faded Matte","minimal",[("fade",0.08),("cap",0.92),("sat",0.85),("contrast",1.5)],["matte","faded","indie"]),
 "lk.vivid-memory": ("Vivid Memory","retro",[("contrast",5.0),("sat",1.35),("split",(0.2,0.15,0.35),0.1,(1.0,0.9,0.6),0.1)],["vivid","film","saturated"]),
 "lk.silver-screen": ("Silver Screen","cinematic",[("mono",(0.25,0.6,0.15)),("contrast",7.0)],["black and white","classic"]),
 "lk.sepia-soft": ("Soft Sepia","retro",[("mono",(0.3,0.59,0.11)),("tintmono",(1.0,0.87,0.68)),("fade",0.05)],["sepia","old","memory"]),
 "lk.noir": ("Noir","cinematic",[("mono",(0.3,0.59,0.11)),("gamma",(0.8,0.8,0.8)),("contrast",9.0)],["black and white","noir","dramatic"]),
 "lk.blue-hour": ("Blue Hour","cinematic",[("temp",-0.3),("split",(0.1,0.2,0.5),0.2,(0.7,0.8,1.0),0.1),("sat",0.95)],["cool","blue","night"]),
 "lk.moonlight": ("Moonlight","cinematic",[("temp",-0.45),("gamma",(0.9,0.9,0.95)),("sat",0.6),("fade",0.04)],["cool","night","calm"]),
 "lk.desert-dust": ("Desert Dust","retro",[("temp",0.25),("sat",0.75),("fade",0.06),("split",(0.4,0.3,0.2),0.15,(1.0,0.9,0.7),0.1)],["dusty","warm","faded"]),
 "lk.forest": ("Forest","cinematic",[("split",(0.05,0.3,0.2),0.2,(0.85,1.0,0.7),0.08),("sat",0.95),("contrast",3.0)],["green","nature","outdoor"]),
 "lk.pastel": ("Pastel","minimal",[("fade",0.1),("sat",0.7),("gamma",(1.1,1.08,1.12)),("contrast",-1.5)],["pastel","soft","light"]),
 "lk.punchy-pop": ("Punchy Pop","shorts-energy",[("contrast",5.0),("sat",1.4),("gamma",(1.03,1.03,1.03))],["punchy","vivid","shorts"]),
 "lk.seventies": ("Seventies","retro",[("split",(0.4,0.35,0.1),0.25,(1.0,0.85,0.6),0.15),("fade",0.07),("sat",0.9)],["70s","vintage","warm"]),
 "lk.cross-process": ("Cross Process","retro",[("chan_gamma",(0.77,1.11,1.43)),("contrast",4.0),("sat",1.2)],["cross process","fashion"]),
 "lk.revival": ("Revival","sermon-essentials",[("temp",0.1),("contrast",6.0),("sat",1.2),("split",(0.15,0.1,0.05),0.1,(1.0,0.9,0.7),0.1)],["revival","warm","high contrast"]),
 "lk.clean-skin": ("Clean Skin","minimal",[("temp",0.12),("gamma",(1.07,1.04,1.0)),("sat",0.96),("contrast",1.5)],["natural","skin","talking head"]),
}
for lid,(nm,pk,ops,tg) in LOOKS.items():
    add("color-look",lid,nm,pk,"[0:v]split[o][g];[g]lut3d=file='$[LUTDIR]/"+lid+".cube':interp=tetrahedral[l];[o][l]blend=all_expr='A*(1-$[strength])+B*$[strength]'[v]",None,
        [P("strength","Strength",0,1,0.85)],tg,"M1",note="At strength 1.0 the engine drops split/blend and uses lut3d alone.")
    ITEMS[-1]["lutOps"] = ops

# ---------------- OVERLAYS ----------------
def O(id,name,pack,graph,params=(),tags=(),mobile="M1",existing=None,note="",sonduck=False):
    add("overlay",id,name,pack,graph,None,list(params),tags,mobile,existing=existing,note=note,sonduck=sonduck)
def SCR(src, op="$[opacity]"):
    return src+",format=gbrp,scale=$[W]:$[H][o2];[0:v]format=gbrp[bg];[bg][o2]blend=all_mode=screen:all_opacity="+op+":shortest=1,format=yuv420p[v]"
def OVR(src):
    return src+"[ov];[0:v][ov]overlay=format=auto:shortest=1[v]"
for lid,nm,c0,c1,tp,tg in [("ov.leak-warm","Light Leak, Warm Drift","0xFFB060","0xFF4A10","radial",["warm"]),("ov.leak-gold","Light Leak, Gold Sweep","0xFFE7A0","0xD08A10","linear",["gold"]),
                           ("ov.leak-rose","Light Leak, Rose","0xFFB0C0","0xD0306A","radial",["pink"]),("ov.leak-blue","Light Leak, Blue","0xA0D8FF","0x2050D0","radial",["cool"])]:
    O(lid,nm,"light-film",SCR("gradients=s=$[W]x$[H]:c0="+c0+":c1="+c1+":c2=black:nb_colors=3:type="+tp+":speed=$[speed]:seed=$[seed]:r=$[FPS]"),
      [P("opacity","Opacity",0.05,1,0.35 if "gold" in lid else 0.45),P("speed","Drift",0.002,0.05,0.012),P("seed","Variation",1,999,11)],["light leak","film"]+tg,existing=("Light leak, warm" if "warm" in lid else ("Light leak, gold" if "gold" in lid else None)),sonduck=True)
add("overlay","ov.grain-fine","Film Grain, Fine","light-film","[0:v]noise=c0s=$[amount]:c0f=t+u[v]",None,[P("amount","Grain",2,40,10)],["grain","film"],"M1",existing="Film grain (look)")
O("ov.grain-16mm","Film Grain, 16mm","retro","nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='128+$[amount]*(random(1)-0.5)*2',scale=$[W]:$[H]:flags=bilinear,format=yuv420p[g];[0:v]format=yuv420p[m];[m][g]blend=c0_expr='clip(A+(B-128)*0.6,0,255)':c1_expr='A':c2_expr='A':shortest=1[v]",
  [P("amount","Grain",10,120,60)],["grain","16mm","film"],note="Half-res grain upscaled gives 16mm-size clumps; added to luma only, chroma untouched.")
O("ov.dust","Dust and Scratches","retro",SCR("nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='255*(lt(random(1),0.0006*$[amount])+lt(abs(X-W*(0.5+0.35*sin(floor(T*3)*12.9898))),0.8)*gt(sin(floor(T*3)*78.233),0.3))',gblur=sigma=0.7","0.7"),
  [P("amount","Dust",0.2,4,1)],["dust","scratches","old film"],existing="Dust and scratches")
BK="exp(-(pow(X-W*(0.2+0.05*sin(T*0.5)),2)+pow(Y-H*0.3,2))/(W*W*0.004))+exp(-(pow(X-W*0.7,2)+pow(Y-H*(0.5+0.05*cos(T*0.4)),2))/(W*W*0.006))+exp(-(pow(X-W*(0.45+0.04*cos(T*0.3)),2)+pow(Y-H*0.75,2))/(W*W*0.003))+exp(-(pow(X-W*0.85,2)+pow(Y-H*(0.15+0.03*sin(T*0.6)),2))/(W*W*0.002))"
O("ov.bokeh-gold","Bokeh, Gold","light-film",SCR("nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='255*min(1,"+BK+")',format=gbrp,colorchannelmixer=rr=1:gg=0.82:bb=0.45"),
  [P("opacity","Opacity",0.1,1,0.5)],["bokeh","gold","worship"],existing="Bokeh, gold",note="Quarter-res render, upscaled; four soft discs drifting.")
O("ov.letterbox","Letterbox 2.39","cinematic",OVR("color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*bitor(lt(Y,H*$[bar]),gt(Y,H*(1-$[bar])))'"),
  [P("bar","Bar size",0.02,0.3,0.12)],["letterbox","cinematic","bars"],note="Static alpha: render one PNG and loop it in production.")
O("ov.letterbox-in","Letterbox Slide In","cinematic",OVR("color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*bitor(lt(Y,H*$[bar]*min(1,T/$[din])),gt(Y,H*(1-$[bar]*min(1,T/$[din]))))'"),
  [P("bar","Bar size",0.02,0.3,0.12),P("din","Slide time",0.2,3,0.8,"s")],["letterbox","intro"],note="Production: two black colour strips overlaid with y expressions (cheaper than geq).")
O("ov.gold-frame","Gold Frame","sermon-essentials",OVR("color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawbox=x=iw*$[inset]:y=ih*$[inset]:w=iw*(1-2*$[inset]):h=ih*(1-2*$[inset]):color=0xF0D05A:t=$[th]"),
  [P("inset","Inset",0.01,0.1,0.035),P("th","Thickness",1,20,5,"px")],["frame","gold","border"],existing="Gold frame")
O("ov.scanlines","Scanlines","retro",OVR("color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawgrid=w=iw:h=$[gap]:t=1:c=black@$[dark]"),[P("gap","Line gap",2,12,4,"px"),P("dark","Darkness",0.05,0.8,0.3)],["scanlines","crt","vhs"])
O("ov.rec-frame","Camera REC Frame","retro",OVR("color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,"
  "drawbox=x=iw*0.06:y=ih*0.05:w=iw*0.12:h=4:color=white:t=fill,drawbox=x=iw*0.06:y=ih*0.05:w=4:h=iw*0.12:color=white:t=fill,"
  "drawbox=x=iw*0.82:y=ih*0.95-4:w=iw*0.12:h=4:color=white:t=fill,drawbox=x=iw*0.94-4:y=ih*0.95-iw*0.12:w=4:h=iw*0.12:color=white:t=fill,"
  "drawtext=fontfile='$[SYMFONT]':text='● REC':fontcolor=red:fontsize=h*0.03:x=w*0.7:y=h*0.06:alpha='lt(mod(t,1),0.6)',drawtext=fontfile='$[FONT]':text='%{pts\\:hms}':fontcolor=white:fontsize=h*0.022:x=w*0.06:y=h*0.92"),
  [],["camera","rec","vlog"])
O("ov.vhs-osd","VHS Play Screen","retro",OVR("color=c=black@0:s=$[W]x$[H]:r=$[FPS],format=rgba,drawtext=fontfile='$[FONT]':text='PLAY':fontcolor=white:fontsize=h*0.035:x=w*0.07:y=h*0.07:shadowx=3:shadowy=0:shadowcolor=0x00FFFF@0.6,drawtext=fontfile='$[FONT]':textfile='$[TF1]':expansion=none:fontcolor=white:fontsize=h*0.03:x=w*0.07:y=h*0.9"),
  [],["vhs","90s","osd"],note="Font VT323 (OFL). TF1 = date text, default today like 'JAN. 04 2027'.")
O("ov.snow","Gentle Snow","light-film",SCR("nullsrc=s=$[W2]x$[H2]:r=$[FPS],format=gray,geq=lum='255*lt(random(1),0.0015*$[amount])',gblur=sigma=1.2,scroll=vertical=-0.004:horizontal=0.001","0.9"),
  [P("amount","Amount",0.2,4,1)],["snow","winter","christmas"],sonduck=True,note="scroll keeps moving frame 1's random field, so flakes drift instead of flickering.")
O("ov.confetti","Confetti","shorts-energy","nullsrc=s=$[W3]x$[H3]:r=$[FPS],format=gbrp,geq=r='255*lt(random(1),0.003)':g='255*lt(random(1),0.003)':b='255*lt(random(1),0.003)',scroll=vertical=-0.01,scale=$[W]:$[H]:flags=neighbor[c];[0:v]format=gbrp[bg];[bg][c]blend=all_mode=lighten:shortest=1,format=yuv420p[v]",
  [],["confetti","celebrate","new year","baptism"],sonduck=True)
RY="255*pow(max(0,sin(atan2(Y-H*$[oy],X-W*$[ox])*$[rays]+T*0.3)),6)*exp(-hypot(X-W*$[ox],Y-H*$[oy])/(W*0.9))"
O("ov.god-rays","God Rays","light-film",SCR("nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='"+RY+"',gblur=sigma=2,format=gbrp,colorchannelmixer=rr=1:gg=0.93:bb=0.75"),
  [P("opacity","Opacity",0.1,1,0.45),P("ox","Source X",0,1,0.5),P("oy","Source Y",-0.3,0.5,-0.05),P("rays","Rays",4,30,14)],["rays","heaven","light","worship"],sonduck=True)
O("ov.haze","Stage Haze","light-film",SCR("gradients=s=$[W]x$[H]:c0=0x999999:c1=black:type=radial:speed=0.005:seed=$[seed]:r=$[FPS],gblur=sigma=40"),[P("opacity","Opacity",0.05,0.8,0.3),P("seed","Variation",1,99,5)],["haze","fog","stage","worship"],existing="Stage haze")
O("ov.light-sweep","Light Sweep","light-film",SCR("nullsrc=s=$[W4]x$[H4]:r=$[FPS],format=gray,geq=lum='255*exp(-pow((X+0.5*Y-mod(T*$[speed],2)*W+0.5*W)/(W*0.06),2))',gblur=sigma=3"),[P("opacity","Opacity",0.1,1,0.5),P("speed","Speed",0.2,3,0.8)],["sweep","shine"],sonduck=True)
O("ov.sparkles","Sparkles","light-film",SCR("nullsrc=s=$[W3]x$[H3]:r=$[FPS],format=gray,geq=lum='255*lt(random(1),0.0008)',gblur=sigma=0.8,lagfun=decay=0.85","0.9"),[],["sparkle","magic","gold"])
O("ov.vignette-dark","Dark Vignette","minimal",OVR("color=c=black:s=$[W]x$[H]:r=$[FPS],format=rgba,geq=r=0:g=0:b=0:a='255*$[amount]*min(1,pow(hypot((X-W/2)/(W/2),(Y-H/2)/(H/2))/1.3,2.2))'"),[P("amount","Amount",0.1,1,0.7)],["vignette"],note="Static alpha: render once.")

# ---------------- STICKERS / SHAPES ----------------
def S(id,name,chain,tags,params=(),pack="shorts-energy"):
    add("sticker",id,name,pack,LAYER+","+chain+","+PLACE,3,[P("AT","Start",0,600,0.3,"s"),P("LEN","Duration",0.5,15,3,"s")]+FADEP+list(params),tags,"M1")
S("st.arrow","Pointer Arrow","drawtext=fontfile='$[SYMFONT]':text='➜':fontcolor=0xF0D05A:fontsize=h*0.1:x='w*0.55+w*0.02*sin(2*PI*t*2)':y=h*0.45:borderw=4:bordercolor=black:alpha='"+FIO+"'",["arrow","pointer"])
S("st.check","Check Mark","drawtext=fontfile='$[SYMFONT]':text='✔':fontcolor=0x35C759:fontsize='h*0.12*"+EBACK+"':x=(w-tw)/2:y=(h-th)/2:alpha='"+FIO+"'",["check","yes"],[P("din","Pop time",0.05,0.6,0.25,"s")])
S("st.x-mark","Red X","drawtext=fontfile='$[SYMFONT]':text='✘':fontcolor=0xFF3B30:fontsize='h*0.12*"+EBACK+"':x=(w-tw)/2:y=(h-th)/2:alpha='"+FIO+"'",["no","wrong"],[P("din","Pop time",0.05,0.6,0.25,"s")])
S("st.cross","Cross","drawtext=fontfile='$[SYMFONT]':text='✝':fontcolor=0xF0D05A:fontsize=h*0.14:x=(w-tw)/2:y=h*0.2:borderw=3:bordercolor=black@0.5:alpha='"+FIO+"'",["cross","faith"],pack="sermon-essentials")
S("st.heart-pop","Heart Pop","drawtext=fontfile='$[SYMFONT]':text='❤':fontcolor=0xFF2D55:fontsize='h*0.12*"+EBACK+"':x=(w-tw)/2:y=(h-th)/2:alpha='"+FIO+"'",["heart","love"],[P("din","Pop time",0.05,0.6,0.3,"s")],pack="sermon-essentials")
S("st.underline","Underline Swipe","drawbox=x=iw*0.15:y=ih*0.62:w=iw*0.7:h=ih*0.012:color=0xF0D05A:t=fill,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='alpha(X,Y)*lt(X,W*0.15+W*0.7*min(1,T/0.35))'",["underline","highlight"])


# ---------------- post-processing shared by titles / stickers / overlays ----------------
PLACEF = "fade=t=in:st=0:d=$[fin]:alpha=1,fade=t=out:st=$[FOUTST]:d=$[fout]:alpha=1," + PLACE
SAMPLE = {
 "ti.big-word": ("PEACE",), "ti.amen-stamp": ("AMEN",), "ti.reference-bug": ("MARK 4:39",), "ti.series-part": ("PART 2",),
 "ti.location-tag": ("Huntersville, NC",), "ti.date-stamp": ("SUNDAY  JAN 4",), "ti.testimony-tag": ("TESTIMONY",),
 "ti.pastor-tag": ("Ryan Newman", "Brother Newman  Evangelist"), "ti.name-minimal": ("Ryan Newman", "Evangelist"),
 "ti.cta-subscribe": ("SUBSCRIBE FOR MORE",), "ti.prayer-prompt": ("Need prayer? Comment below",), "ti.question-hook": ("Is He still in the boat?",),
 "ti.hook-headline": ("WATCH TILL THE END",), "ti.count-up": ("", "SOULS SAVED THIS YEAR"), "ti.service-countdown": ("", "SERVICE STARTS SOON"),
 "ti.verse-card": ("And he arose, and rebuked the wind,\nand said unto the sea, Peace, be still.\nAnd the wind ceased, and there\nwas a great calm.", "MARK 4:39 KJV"),
 "ti.verse-full": ("And he arose, and rebuked\nthe wind, and said unto the sea,\nPeace, be still.", "MARK 4:39 KJV"),
 "ti.verse-lower": ("And the wind ceased, and there\nwas a great calm.", "MARK 4:39 KJV"),
 "ti.quote-card": ("Peace is the presence of the One\nwho speaks to the storm.", "BROTHER NEWMAN"),
 "ti.sermon-title": ("PEACE, BE STILL", "PART 2  THE STORM"), "ti.sermon-title-lower": ("PEACE, BE STILL", "Mark 4:35-41"),
 "ti.series-bumper": ("THE STORM", "A SERMON SERIES"), "ti.point-title": ("POINT 2", "Your boat is not too small"),
 "ti.event-promo": ("BAPTISM SUNDAY", "JAN 18  10:30 AM"), "ti.end-card": ("FOLLOW FOR MORE", "@brother_newman"),
 "ti.chapter": ("01  THE STORM", "Mark 4:37"), "ti.cinematic-title": ("PEACE, BE STILL", "A BROTHER NEWMAN FILM"), "ti.split-title": ("PEACE,", "BE STILL"),
 "ti.neon": ("PEACE",), "ti.video-in-text": ("PEACE",), "ti.write-on": ("Be still",), "ov.vhs-osd": ("JAN. 04 2027",),
}
def add_replace(g):
    # split on commas / semicolons outside single quotes; append replace=1 to drawbox / drawgrid on alpha layers
    out, buf, q = [], "", False
    for ch in g:
        if ch == "'": q = not q
        if ch in ",;" and not q:
            out.append(buf); out.append(ch); buf = ""
        else: buf += ch
    out.append(buf)
    for i, seg in enumerate(out):
        if (seg.startswith("drawbox=") or seg.startswith("drawgrid=")) and "replace=1" not in seg:
            m = re.search(r"(\[[A-Za-z0-9_]+\])$", seg)
            out[i] = (seg[:m.start()] + ":replace=1" + m.group(1)) if m else seg + ":replace=1"
    return "".join(out)
for it in ITEMS:
    keys = [p["key"] for p in it["params"]]
    if it["category"] in ("title", "sticker") and "fin" in keys and it["ffmpeg"].startswith(LAYER):
        it["ffmpeg"] = it["ffmpeg"].replace(":alpha='" + FIO + "'", "").replace(PLACE, PLACEF)
    if it["category"] in ("title", "sticker", "overlay", "text-animation"):
        it["ffmpeg"] = add_replace(it["ffmpeg"])
    if it["id"] in SAMPLE: it["sampleText"] = list(SAMPLE[it["id"]])

if __name__ == "__main__":
    from collections import Counter
    print(dict(Counter(i["category"] for i in ITEMS)), len(ITEMS), len(set(i["id"] for i in ITEMS)))
