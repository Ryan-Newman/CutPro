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
