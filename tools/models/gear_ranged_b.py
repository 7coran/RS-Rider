"""The four best sets of the archer, each with a shape of its own: python3 gear_ranged_b.py OUT [m|f|mf] [names, by commas]

    hide14, hood14, bow14   blue dragonhide:  small scales, webbed fins at the head, the shoulders and the arms, a coat with a tail split like a swallow's
    hide15, hood15, bow15   red dragonhide:   great keeled plates, a spine of them down the back, horns, claws for clasps
    hide16, hood16, bow16   black dragonhide: smooth long plates edged in gold, a high collar, a mask, wings folded at the hips
    hide17, hood17, bow17   hellhide:         the pelt of a hellhound, its head over the brow and its paws on the shoulders, still burning in the seams

Everything small is laid on a surface that knows its own points and weights (Round, Sheet, Cap), so it bends with what is under it.
"""
import sys, math
import numpy as np
import gear, paint
from gear import *
from gear import skin as skin_of
from kit import BVHTree, Vector

def ringed(g, b, bone, *a): g.hang(bone); return gear.ringed(g, b, bone, *a)
rad, sin, cos, pi = math.radians, math.sin, math.cos, math.pi


# ---- surfaces: at(a, v) is a point, the way out and the weights there; a across, v down

class Round:
    """a piece round an axis: a in degrees from ahead (to the right on a trunk, to the outside on a limb), v from 0 to 1 along the axis"""
    def __init__(s, p, a, e, ahead=(0, 0, 1), out=(1, 0, 0), side=0, reach=.40):
        A = p.at; T = p.tris
        if side: T = T[(A[T].mean(1)[:, 0] * side) > 0]
        s.tree = BVHTree.FromPolygons([Vector(q) for q in A], [tuple(t) for t in T.tolist()]); use = np.unique(T); s.kd = cKDTree(A[use]); s.W = p.W[use]; s.N = p.normals()[use]
        s.a, s.e = np.array(a, float), np.array(e, float); d = unit(s.e - s.a); s.long = np.linalg.norm(s.e - s.a); f = np.array(ahead, float); s.f = unit(f - d * (f @ d)); o = np.array(out, float); o = o - d * (o @ d); s.o = unit(o - s.f * (o @ s.f)); s.reach = reach
    def way(s, a): return s.f * cos(rad(a)) + s.o * sin(rad(a))
    def at(s, a, v):
        o = s.a + (s.e - s.a) * v; d = s.way(a); h = s.tree.ray_cast(Vector(o + d * s.reach), Vector(-d), s.reach * .97)
        if h[0] is None: return None
        P = np.array(h[0]); r, i = s.kd.query(P, 5); w = 1 / (r + 1e-3); w /= w.sum(); n = unit((s.N[i] * w[:, None]).sum(0)); return P, n, w @ s.W[i]
    def wide(s, a, v): q = s.at(a, v); return .1 * pi / 180 if q is None else max(.02, np.linalg.norm(q[0] - s.a - (s.e - s.a) * v)) * pi / 180
class Sheet:
    """rows of points from above down; a and v from 0 to 1"""
    def __init__(s, R, W, out=None):
        s.R = np.array(R, float); n, m = s.R.shape[:2]; s.W = np.broadcast_to(np.asarray(W, float), (n, m, 21)); gx, gy = np.gradient(s.R, axis=0), np.gradient(s.R, axis=1); s.N = unit(np.cross(gx, gy)); c = np.array(out, float) if out is not None else s.R.reshape(-1, 3).mean(0); s.N *= np.sign((s.N * (s.R - c)).sum()); s.long = np.linalg.norm(np.diff(s.R, axis=0), axis=2).sum(0).mean()
    def at(s, a, v):
        n, m = s.R.shape[:2]
        if not (-.6 <= a <= 1.6): return None
        i, j = np.clip(v, 0, 1) * (n - 1), np.clip(a, 0, 1) * (m - 1); i0, j0 = min(int(i), n - 2), min(int(j), m - 2); f, g = i - i0, j - j0; mix = lambda M: (M[i0, j0] * (1 - f) + M[i0 + 1, j0] * f) * (1 - g) + (M[i0, j0 + 1] * (1 - f) + M[i0 + 1, j0 + 1] * f) * g
        P = mix(s.R); over = max(0, v - 1); P = P + (s.R[-1, j0] - s.R[-2, j0]) * over * (n - 1); return P, unit(mix(s.N)), mix(s.W)
    def wide(s, a, v): i = int(np.clip(v, 0, 1) * (len(s.R) - 1)); return np.linalg.norm(np.diff(s.R[i], axis=0), axis=1).sum()
class Cap:
    """a dome of gear.py, looked at along the limb: a in metres to the front, v in metres down the limb"""
    long = 1.0
    def __init__(s, at, out, along, size, down, w):
        s.c = np.array(at, float); s.z = unit(np.array(out, float)); y = np.array(along, float); s.y = unit(y - s.z * (y @ s.z)); s.x = np.cross(s.y, s.z); s.x *= np.sign(s.x @ np.array(down, float)); s.s = size; s.w = w
    def at(s, a, v):
        w, l, h = s.s; q = 1 - (v / w) ** 2 - (a / l) ** 2
        if q < 0: k = 1 / math.sqrt(1 - q); a, v, q = a * k, v * k, 0
        z = math.sqrt(q); return s.c + s.x * v + s.y * a + s.z * z * h, unit(s.x * v / w ** 2 + s.y * a / l ** 2 + s.z * max(z, .02) / h), s.w
    def wide(s, a, v): return 1.0

# (how far down, half as wide, how far off the ground)
FORMS = dict(small=[(0, .46, .15), (.60, .52, .85), (1, .15, 1)], fire=[(0, .46, .10), (.42, .50, .62), (.64, .15, .85), (1.08, .02, 1)], scale=[(0, .46, .12), (.50, .53, .70), (.82, .36, .95), (1, .10, 1)], kite=[(0, .44, .12), (.35, .53, .60), (.70, .34, .95), (1, .02, 1)], scute=[(0, .48, .15), (.55, .50, .85), (1, .40, 1)], lock=[(0, .46, .10), (.50, .50, .70), (1, .03, 1)], leaf=[(0, .20, .2), (.35, .5, .8), (.75, .34, 1), (1, .02, .9)])
def tile(g, S, a, v, wide, long, form='scale', mat='hide', lift=.006, keel=.002, tint=(.66, 1.0), tip=None, lean=0.0, cols=(-1, 0, 1), sag=0.0, back=False):
    """one scale, plate or lock of fur, its root at (a, v); tip: another material for its last part; back: with an underside, for what stands off"""
    rows = FORMS[form]; ww = S.wide(a, v); P, N, W, U, T = [], [], [], [], []
    for t, hw, up in rows:
        for c in cols:
            du = c * hw * wide + lean * t * t * long; dv = t * long - sag * c * c * t; q = S.at(a + du / ww, v + dv / S.long)
            if q is None: return
            P.append(q[0] + q[1] * (lift * up + keel * (1 - abs(c)) * min(1, up * 1.5))); N.append(q[1]); W.append(q[2]); U.append((du, dv)); T.append(tint[0] + (tint[1] - tint[0]) * t)
    P, N, W, T = np.array(P), np.array(N), np.array(W), np.array(T)[:, None] * np.ones(3); n, m = len(rows), len(cols); I = np.arange(n * m).reshape(n, m); f = lambda r0, r1: np.concatenate([np.stack([I[r0:r1 - 1, :-1], I[r0:r1 - 1, 1:], I[r0 + 1:r1, 1:]], -1).reshape(-1, 3), np.stack([I[r0:r1 - 1, :-1], I[r0 + 1:r1, 1:], I[r0 + 1:r1, :-1]], -1).reshape(-1, 3)])
    t = f(0, n); fl = (np.cross(P[t[:, 1]] - P[t[:, 0]], P[t[:, 2]] - P[t[:, 0]]) * N[t].mean(1)).sum() < 0; g0 = g.g
    if tip: g.add(P, U, f(0, n - 1), mat, T, fl, W); g.g = g0; g.add(P, U, f(n - 2, n), tip, np.ones_like(T) * .95, fl, W)
    else: g.add(P, U, t, mat, T, fl, W)
    if back:
        J_ = I[:, [0, -1]]; t = np.concatenate([np.stack([J_[:-1, 0], J_[:-1, 1], J_[1:, 1]], 1), np.stack([J_[:-1, 0], J_[1:, 1], J_[1:, 0]], 1)]); g.add(P, U, t, mat, T * .55, not fl, W); return
    # its edge, down to the ground
    e = np.r_[I[:, 0], I[-1, 1:], I[-2::-1, -1]]; k = len(e); h = np.maximum(.001, np.array([lift * r[2] for r in rows])[e // m])[:, None]; A = np.concatenate([P[e], P[e] - N[e] * (h + .0015)]); q = np.array([x for i in range(k - 1) for x in ((i, i + 1, k + i + 1), (i, k + i + 1, k + i))]); c = P.mean(0); fl = (np.cross(A[q[:, 1]] - A[q[:, 0]], A[q[:, 2]] - A[q[:, 0]]) * (A[q].mean(1) - c)).sum() < 0
    g.add(A, A[:, :2], q, tip or mat, np.concatenate([T[e] * .85, T[e] * .45]), fl, np.concatenate([W[e]] * 2))
def rows(g, S, a0, a1, v0, v1, wide, step, long, vary=.10, seed=1, skip=None, **k):
    """tiles in rows, every other one shifted by half; v0 to v1 are where roots lie; skip(a, v): none here"""
    r = np.random.default_rng(seed); n = max(1, int(round((v1 - v0) * S.long / step)) + 1); lo, hi = k.pop('tint', (.66, 1.0))
    for i, v in enumerate(np.linspace(v0, v1, n)):
        span = abs(a1 - a0) * S.wide((a0 + a1) / 2, v); m = max(1, int(round(span / wide)))
        for j in range(m + i % 2):
            a = a0 + (a1 - a0) * (j + .5 - .5 * (i % 2)) / m
            if skip and skip(a, v): continue
            q = 1 - vary * r.uniform(0, 1); tile(g, S, a, v, wide * 1.04, long, tint=(lo * q, hi * q), **k)
def lame(g, S, a0, a1, v, long, mat='hide', trim='hide_trim', slant=lambda a: 0, lift=.007, m=9, tint=(.62, 1.0), narrow=0.0):
    """a long plate round what is under it, with an edge of another colour; slant: how much further down it lies at a (metres)"""
    R, W, T = [], [], []; band_ = ((0, .1), (.45, .75), (.86, 1.0), (.865, 1.25), (1, 1.2), (1.0, 0))
    for t, up in band_:
        for a in np.linspace(a0, a1, m):
            q = S.at(a, v + (slant(a) + t * long * (1 - narrow * abs(2 * (a - a0) / (a1 - a0) - 1) ** 2)) / S.long)
            if q is None: return
            R.append(q[0] + q[1] * lift * up); W.append(q[2]); T.append(q[1])
    P, W, N = np.array(R), np.array(W), np.array(T); n = len(band_); I = np.arange(n * m).reshape(n, m); U = np.stack([np.tile(np.linspace(0, 1, m) * abs(a1 - a0) * S.wide((a0 + a1) / 2, v), n), np.repeat([b_[0] * long for b_ in band_], m)], 1)
    def f(r0, r1): return np.concatenate([np.stack([I[r0:r1, :-1], I[r0:r1, 1:], I[r0 + 1:r1 + 1, 1:]], -1).reshape(-1, 3), np.stack([I[r0:r1, :-1], I[r0 + 1:r1 + 1, 1:], I[r0 + 1:r1 + 1, :-1]], -1).reshape(-1, 3)])
    t = f(0, 2); fl = (np.cross(P[t[:, 1]] - P[t[:, 0]], P[t[:, 2]] - P[t[:, 0]]) * N[t].mean(1)).sum() < 0; sh = np.repeat([tint[0], (tint[0] + tint[1]) / 2, tint[1], 1, 1, .6], m)[:, None] * np.ones(3); g.add(P, U, t, mat, sh, fl, W); g.add(P, U, f(2, 5), trim, sh, fl, W); up = np.repeat([b_[1] for b_ in band_], m)[:, None] * lift + .001
    for j in (0, m - 1):
        e = I[:, j]; A = np.concatenate([P[e], P[e] - N[e] * up[e]]); q = np.array([x for i in range(n - 1) for x in ((i, i + 1, n + i + 1), (i, n + i + 1, n + i))]); c = P[I[:, 1 if j == 0 else m - 2]].mean(0); fl = (np.cross(A[q[:, 1]] - A[q[:, 0]], A[q[:, 2]] - A[q[:, 0]]) * (A[q].mean(1) - c)).sum() < 0; g.add(A, A[:, :2], q, mat, .6, fl, np.concatenate([W[e]] * 2))
def line_on(g, S, pts, thick, mat, up=.001, prof=ROUND(5), steps=3, tint=1.0):
    """a seam, a cord or a crack along points (a, v) of a surface"""
    q = curve([V(a, v, 0) for a, v in pts], steps) if steps > 1 else [V(a, v, 0) for a, v in pts]; at, w = [], []
    for a, v, _ in q:
        h = S.at(a, v)
        if h is None: continue
        at.append(h[0] + h[1] * up); w.append(h[2])
    if len(at) < 3: return
    s = np.array(thick, float); n = len(at); i0 = len(g.at); g.sweep(at, prof, s, mat, side=None, tint=tint); at, w = np.array(at), np.array(w)
    for i in range(i0, len(g.at)): g.w[i] = w[cKDTree(at).query(g.at[i])[1]]
def fin(g, roots, tips, web, rib, thick=.007, bow=(0, 0, 0), cut=.30, w=None, rows_=4, sub=3, root=1.0, tint=1.0):
    """a web between ribs, scalloped between their ends; w: weights a row from root to tip"""
    R0, T0 = np.array(roots, float), np.array(tips, float); n = len(R0); bow = np.array(bow, float); t = np.linspace(0, 1, rows_); line = lambda i, u: R0[i] + (T0[i] - R0[i]) * u + bow * 4 * u * (1 - u); W_ = [g.now] * rows_ if w is None else [w(u) for u in t]
    G = []
    for u in t:
        row = []
        for i in range(n - 1):
            for j in range(sub): f = j / sub; k = 1 - cut * math.sin(f * pi) * u; row.append(line(i, u * k) * (1 - f) + line(i + 1, u * k) * f)
        row.append(line(n - 1, u)); G.append(row)
    G = np.array(G); keep = g.now; cloth(g, G, np.array([[x] * G.shape[1] for x in W_]), web, .003, tint=np.repeat(np.linspace(.62, 1, rows_), G.shape[1]) * tint)
    for i in range(n):
        us = np.linspace(-.06, 1.10, 5); at = [line(i, min(u, 1)) + (T0[i] - R0[i]) * max(0, u - 1) for u in us]; i0 = len(g.at); g.sweep(at, ROUND(6), [thick * root * 1.25, thick * root * 1.1, thick * .9, thick * .65, .0012], rib, side=None)
        if w is not None:
            for q in range(i0, len(g.at)): u = np.clip((g.at[q] - R0[i]) @ (T0[i] - R0[i]) / ((T0[i] - R0[i]) @ (T0[i] - R0[i])), 0, 1); g.w[q] = np.array([w(x) for x in u])
    g.now = keep
def horn(g, way, thick, mat='bone', n=9, steps=4, ring=0, ringmat=None, flat=1.0):
    """a horn or claw through points, ringed near its root"""
    p = curve(way, steps); k = len(p); s = [thick * ((1 - (i / (k - 1)) ** 1.6) * .96 + .04) for i in range(k)]
    if ring: s = [x * (1 + .07 * (i % 2) * (i < k * .6)) for i, x in enumerate(s)]
    g.sweep(p, ROUND(n), [(x, x * flat) for x in s], mat, side=None, tint=np.tile(np.interp(np.arange(k), [0, k * .35, k - 1], [.55, .92, 1.0])[:, None, None], (1, n + 1, 3)).reshape(-1, 3), ends=False)
    if ringmat: d = unit(p[1] - p[0]); g.lathe([(thick * .50, -thick * .15), (thick * .62, 0), (thick * .62, thick * .22), (thick * .50, thick * .34)], p[0] + d * thick * .10, d, 12, ringmat)
def panel(b, a0, a1, top, long, grow=.014, wide=.05, follow=.5, rows_=8, m=9, wave=.0, drift=0.0, side=1):
    """cloth or hide that hangs from the hips between two angles (degrees from ahead) of one side; long(f): how far down at f from 0 to 1 across; the front goes with the thigh, the back a little"""
    hip = b.joints[0][1]; R, W_ = [], []; s = 'L' if side < 0 else 'R'
    for t in np.linspace(0, 1, rows_):
        row, w = [], []
        for f in np.linspace(0, 1, m):
            yy = hip + top - t * long(f); r = b_round(b, max(yy, hip - .06), grow); q = (a0 + (a1 - a0) * f) * side / 5; i = int(math.floor(q)); k = q - i; P = r[i % 72] * (1 - k) + r[(i + 1) % 72] * k; o = unit(V(P[0], 0, P[2] - b.joints[0][2])); d = math.degrees(math.atan2(abs(P[0]), P[2] - b.joints[0][2])); hold = np.clip((130 - d) / 60, .22, 1) * follow * 1.6; k = np.clip(.10 + hold * t * 1.3, 0, .95) * min(1, abs(P[0]) / .045)
            row.append(V(P[0], yy, P[2]) + o * (wide * t ** 1.3 + wave * sin(f * 9 + 1) * t) + V(0, 0, drift * t)); w.append(on('Hips', 1 - k) + on('UpperLeg.' + s, k))
        R.append(row); W_.append(w)
    return np.array(R), np.array(W_)
def b_round(b, y, grow):
    k = (round(y, 3), grow); d = b.__dict__.setdefault('rounds', {})
    if k not in d: d[k] = round_at(b, k[0], grow, 72)
    return d[k]
def hung(g, b, mat, trim, *a, thick=.005, sides=True, **k):
    R, W_ = panel(b, *a, **k); flip = k.get('side', 1) < 0; cloth(g, R[:, ::-1] if flip else R, W_[:, ::-1] if flip else W_, mat, thick); S = Sheet(R, W_, V(0, b.joints[0][1], b.joints[0][2]))
    if trim: v = [(0, x) for x in np.linspace(.04, .97, 5)] + [(x, 1.0) for x in np.linspace(.03, .97, R.shape[1])] + [(1, x) for x in np.linspace(.97, .04, 5)]; line_on(g, S, v, .0098, trim, .004, ROUND(4), 1)
    return S
def surf_trunk(b, p): J = b.joints; return Round(p, V(0, J[3][1], J[2][2] + .012), V(0, J[0][1] + .045, J[2][2] + .012))
def surf_limb(b, p, bone, ahead, out): i = B[bone]; sx = -1 if bone.endswith('L') else 1; return Round(p, b.joints[i], b.ends[i], ahead, out, sx, .15)
def arm_ways(b, s):
    """the back of the forearm (what one sees over the bars) and its outside"""
    i = B['LowerArm.' + s]; d = unit(b.ends[i] - b.joints[i]); up = V(0, 1, 0); up = unit(up - d * (up @ d)); return up, unit(V(-1 if s == 'L' else 1, 0, 0) - d * (d[0] * (-1 if s == 'L' else 1)))

def dressed(g, b, arms, legs, glove, shoe, high=.90):
    """what lies under every set: sleeves and neck in one, trousers drawn well up under the coat, gloves, shoes; returns the pieces to lay things on"""
    x, y, z = b.at.T; J = b.joints; ta, _ = limb(b, 'UpperArm'); hand = b.weight('Hand.L', 'Hand.R'); neck = J[3][1]; arm = b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R', 'UpperArm.L', 'UpperArm.R') > .35
    collar = neck + .014 - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar); sh = abs(J[B['UpperArm.L']][0])
    p = b.cut(collar, .5 - hand, np.where(arm | (np.abs(x) > sh * .80), .1, y - (neck - .075)), np.where(b.weight('UpperLeg.L', 'UpperLeg.R', 'Hips') > .3, -.1, .1), np.where(b.weight('LowerArm.L', 'LowerArm.R') > .5, np.abs(limb(b, 'LowerArm')[0] - .56) - .20, .1)); p.relax(10, .5); p.push(.0050 + .0020 * scatter(p.at / [1, .5, 1], 4, .06)); outside(b, p, .004); g.fit(p, arms)
    tl, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine', 'Foot.L', 'Foot.R') > .5; q = b.cut(np.where(leg, .2, -.2), high - tl, J[0][1] + .07 - y); q.relax(10, .5); q.push(.0070 + .0018 * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, .0062); g.fit(q, legs)
    gloves(g, b, glove); boots(g, b, shoe); return p, q
def laid(g, at, out, along, size, down, mat, trim, w, n=16):
    """a dome of gear.py and the surface over it"""
    g.hang(w); dome(g, at, out, along, size, mat, trim, n); return Cap(at, out, along, size, down, g.now)
def shoulder(b, s, i=0, push=0.0, tilt=0.0):
    sx = -1 if s == 'L' else 1; a, e = b.joints[B['UpperArm.' + s]], b.ends[B['UpperArm.' + s]]; d = unit(e - a); o = unit(V(sx, .75, 0)); w = W(**{'Shoulder_' + s: max(.1, .45 - .15 * i), 'UpperArm_' + s: min(.9, .55 + .15 * i)}); return sx, a + d * (.004 + .028 * i) - o * (.022 - push), unit(o + d * (.18 + .30 * i + tilt)), d, w
def lined(b, p, deep):
    """closes what a flared cuff leaves open round the limb"""
    for ring in p.loops():
        if len(ring) < 6: continue
        P = p.at[ring]; c = P.mean(0); o = unit(P - c); p.rim(ring, [-o * deep * .5, -o * deep * .5], 0)
    return p


# ---- bodies

def blue(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; web, belly = 'cloth#6FA9D8', 'leather#D9C99C'; arms, legs = dressed(g, b, 'leather#34466B', 'leather#2B3347', 'dark_leather', 'hide', .34)
    p = trunk(b, hip + .035, J[3][1] - .004, .009, relax=45, folds=.0010); edge(b, p, .0035, .010, .008); g.fit(p, 'hide', 'hide'); S = surf_trunk(b, p)
    rows(g, S, 24, 336, .20, .93, .048, .036, .054, seed=2, form='small', skip=lambda a, v: v < .42 and (60 < a < 120 or 240 < a < 300))
    # a dragon's belly ahead, between two cords
    for i, v in enumerate(np.linspace(.13, .93, 13)): tile(g, S, 0, v, .076 + .020 * v, .040, 'scute', belly, .007, .002, (.70, 1), cols=(-1, -.5, 0, .5, 1), sag=-.006)
    for s in (-1, 1): line_on(g, S, [(s * (15 + 3 * v), v) for v in np.linspace(.08, 1.0, 9)], .009, 'hide_trim', .003, steps=2)
    # a coat that ends in two points behind, like a swallow
    for s in (-1, 1):
        F = hung(g, b, 'hide', 'hide_trim', 5, 96, .050, lambda f: .165 + .03 * f, side=s, wide=.035, follow=.62, m=9, rows_=7); rows(g, F, .06, .94, .10, .70, .048, .037, .054, seed=5 + s, form='small')
        T = hung(g, b, 'hide', 'hide_trim', 92, 176, .050, lambda f: .180 + .160 * smooth(0, .75, f) - .06 * max(0, f - .8) * 5, side=s, wide=.040, follow=.40, m=11, rows_=10, wave=.004); rows(g, T, .05, .95, .06, .84, .048, .037, .054, seed=8 + s, form='small')
    w = W(Hips=.7, Spine=.3); band(g, b, hip + .054, .040, .022, 'dark_leather', .008, w=w); band(g, b, hip + .054, .010, .0265, 'hide_trim', .004, w=w); g.hang(w); buckle(g, b, hip + .054, .030, 'gold', (.050, .046)); q = b_round(b, hip + .054, .032)[0]; g.ball(q + V(0, 0, .004), (.013, .015, .007), 'plain#7CC4F2', n=10)
    for s, sx in (('L', -1), ('R', 1)):
        # a quiver's worth of small things at the hip
        q = b_round(b, hip + .02, .036)[(20 * sx) % 72]; g.hang(W(Hips=.8, **{'UpperLeg_' + s: .2})); g.box((.028, .060, .062), q, 'leather', bevel=.010); g.box((.034, .026, .066), q + UP * .024, 'dark_leather', bevel=.008); g.rivet(q + V(sx * .018, .014, 0), (sx, 0, 0), .006, 'gold')
        # shoulders: scales over scales, and a fin
        for i in (1, 0): sx, at, out, d, w = shoulder(b, s, i, .004); sz = ((.064, .080, .072), (.060, .072, .064))[i]; C = laid(g, at, out, V(0, 0, 1), sz, d, 'hide', 'hide_trim', w); [tile(g, C, a, v, .036, .040, 'small', 'hide', .005, .002, (.70, 1)) for v, k in ((-.030, 3), (-.002, 4), (.022, 3)) for a in (np.arange(k) - (k - 1) / 2) * .034 if i == 0 or v > 0]
        sx, at, out, d, w = shoulder(b, s, 0, .004); C = Cap(at, out, V(0, 0, 1), (.064, .080, .072), d, w); g.hang(w); R = [C.at(z, x)[0] for z, x in zip(np.linspace(.050, -.056, 6), np.linspace(-.036, .030, 6))]; T = [r + unit(out * .8 + UP * .45 + V(0, 0, -.35 - .16 * i)) * L for i, (r, L) in enumerate(zip(R, (.040, .074, .098, .108, .100, .074)))]; fin(g, R, T, web, 'bone', .009, bow=out * .004)
        # forearms: a bracer with scales, and a fin along its outer edge
        up, side = arm_ways(b, s)
    q = sleeve(b, 'LowerArm', .22, .88, .009, 10, .003, .010, (.004, .002)); g.fit(q, 'hide', 'hide_trim'); r = sleeve(b, 'LowerLeg', .24, .90, .011, 14, .004, .014, (.007, .002)); g.fit(r, 'hide', 'hide_trim')
    for s, sx in (('L', -1), ('R', 1)):
        up, side = arm_ways(b, s); A = surf_limb(b, q, 'LowerArm.' + s, up, side); rows(g, A, -58, 58, .30, .66, .032, .030, .040, seed=3, form='small'); g.hang('LowerArm.' + s); R = [A.at(84, v)[0] for v in np.linspace(.32, .78, 5)]; D = unit(b.joints[B['LowerArm.' + s]] - b.ends[B['LowerArm.' + s]]); fin(g, R, [x + unit(A.way(84) + D * .8) * L for x, L in zip(R, (.050, .050, .044, .034, .022))], web, 'bone', .007)
        K = surf_limb(b, r, 'LowerLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); rows(g, K, -46, 70, .32, .70, .046, .044, .058, seed=4, form='small'); rows(g, K, 146, 246, .32, .70, .046, .044, .058, seed=7, form='small'); g.hang('LowerLeg.' + s); R = [K.at(128, v)[0] for v in np.linspace(.30, .66, 5)]; fin(g, R, [x + unit(K.way(128) + UP * .5) * L for x, L in zip(R, (.046, .046, .040, .030, .018))], web, 'bone', .007)
        for f in (.34, .80): ringed(g, b, 'LowerArm.' + s, f, .0120, .009, 'dark_leather')
        e = b.ends[B['UpperLeg.' + s]]; laid(g, e + V(0, .004, .010), V(sx * .1, .05, 1), UP, (.046, .056, .048), UP, 'hide', 'hide_trim', on('UpperLeg.' + s)); g.ball(e + V(sx * .006, .006, .060), (.012, .014, .006), 'hide_trim', n=8)
        L = surf_limb(b, legs, 'UpperLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); rows(g, L, 34, 128, .40, .72, .048, .040, .055, seed=6)
    return g

def red(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; belly, dark = 'leather#E0BE8C', 'leather#3A211C'; arms, legs = dressed(g, b, 'leather#5A2A22', dark, 'dark_leather', 'hide', .34)
    p = trunk(b, hip + .035, J[3][1] - .004, .010, relax=45, folds=.0010); edge(b, p, .0035, .012, .008, .010); g.fit(p, 'hide', 'hide'); S = surf_trunk(b, p)
    rows(g, S, 34, 326, .20, .84, .064, .052, .080, seed=2, form='kite', lift=.010, keel=.007, skip=lambda a, v: 148 < a < 212 or v < .42 and (58 < a < 122 or 238 < a < 302))
    # a dragon's own spine: great plates over one another from below the neck to the belt, and on over the seat
    for i, v in enumerate(np.linspace(.12, .86, 7)): tile(g, S, 180, v, .128 + .014 * sin(i * .5), .092, 'kite', 'leather#4E1310', .020, .022, (.62, 1), 'hide_trim', cols=(-1, -.5, 0, .5, 1))
    # the belly, held shut by claws
    for i, v in enumerate(np.linspace(.12, .92, 10)): tile(g, S, 0, v, .108 + .02 * v, .052, 'scute', belly, .008, .003, (.66, 1), cols=(-1, -.5, 0, .5, 1), sag=-.010)
    for v in (.26, .46, .66):
        for s in (-1, 1):
            q = [S.at(s * a, v + dv) for a, dv in ((30, -.020), (22, -.030), (13, -.012), (3, .022))]; g.hang(q[1][2]); horn(g, [x[0] + x[1] * u for x, u in zip(q, (.010, .022, .022, .010))], .024, ring=0, n=8, steps=3, ringmat='hide_trim')
    for s in (-1, 1):
        F = hung(g, b, dark, 'hide_trim', 6, 92, .050, lambda f: .120 + .02 * f, side=s, wide=.028, follow=.62, m=8, rows_=6)
        T = hung(g, b, dark, 'hide_trim', 90, 150, .050, lambda f: .165 - .02 * f, side=s, wide=.034, follow=.45, m=8, rows_=6)
        for X, seed in ((F, 1), (T, 2)): rows(g, X, .04, .96, .02, .62, .062, .055, .082, seed=seed, form='kite', lift=.010, keel=.006)
    # the tail: it lies over the back of the saddle
    R, W_ = [], []; Z = b_round(b, hip - .035, .022)[36][2]
    for t in np.linspace(0, 1, 8): yy = hip + .050 - .30 * t; z0 = min(b_round(b, max(yy, hip - .04), .020)[36][2], Z if t > .2 else 9) - .050 * t; h = .058 * (1 - t) ** .7 + .012; R.append([V(-h * u, yy, z0 + .012 * u * u) for u in np.linspace(-1, 1, 5)]); W_.append([on('Hips')] * 5)
    cloth(g, R, np.array(W_), dark, .010, 'hide_trim', False); Q = Sheet(R, np.array(W_), V(0, hip, .05))
    for i, v in enumerate(np.linspace(0, .74, 6)): tile(g, Q, .5, v, .124 * (1 - v) ** .75 + .026, .078 - .02 * v, 'kite', 'leather#4E1310', .013, .014, (.62, 1), 'hide_trim', cols=(-1, -.5, 0, .5, 1))
    w = W(Hips=.7, Spine=.3); band(g, b, hip + .054, .044, .022, 'dark_leather', .009, w=w); g.hang(w); [g.rivet(b_round(b, hip + .054, .027)[i % 72], unit(b_round(b, hip + .054, .027)[i % 72] * [1, 0, 1] - V(0, 0, J[0][2])), .009, 'hide_trim') for i in list(range(8, 30, 4)) + list(range(44, 66, 4))]
    q = b_round(b, hip + .054, .030)[0]; g.lathe([(.034, -.006), (.036, .002), (.030, .008), (.022, .006), (0, .006)], q, (0, 0, 1), 18, 'gold'); [horn(g, [q + V(x * .022, .022, .008), q + V(x * .013, .004, .015), q + V(x * .004, -.018, .010)], .013, n=7, steps=3) for x in (-1, 0, 1)]
    q = sleeve(b, 'LowerArm', .18, .88, .010, 10, .004, .012, (.024, .003)); lined(b, q, .022); g.fit(q, 'hide', 'hide_trim'); r = sleeve(b, 'LowerLeg', .20, .90, .012, 14, .004, .016, (.022, .003)); lined(b, r, .020); g.fit(r, 'hide', 'hide_trim')
    for s, sx in (('L', -1), ('R', 1)):
        for i, sz in ((2, (.062, .076, .066)), (1, (.070, .086, .074)), (0, (.076, .094, .082))):
            sx, at, out, d, w = shoulder(b, s, i, .006); C = laid(g, at, out, V(0, 0, 1), sz, d, 'hide', 'hide_trim', w)
            if i: [tile(g, C, a, .010, .046, .050, 'kite', 'hide', .008, .005, (.66, 1)) for a in (-.046, 0, .046)]
        for a, v in ((-.045, -.030), (0, -.034), (.045, -.030), (-.022, 0), (.022, 0)): tile(g, C, a, v, .050, .058, 'kite', 'hide', .010, .007, (.66, 1))
        # a horn of its own
        g.hang(w); c = C.at(-.012, -.022)[0]; horn(g, [c - out * .020, c + out * .032 + UP * .006, c + out * .062 + UP * .032 - V(0, 0, .010), c + out * .066 + UP * .074 - V(0, 0, .030)], .040, ring=1, ringmat='hide_trim', n=10); c = C.at(.040, -.016)[0]; horn(g, [c - out * .015, c + out * .022 + UP * .004, c + out * .036 + UP * .026], .022, ringmat='hide_trim', n=8, steps=3); c = C.at(-.062, -.012)[0]; horn(g, [c - out * .015, c + out * .020 + UP * .002 - V(0, 0, .010), c + out * .030 + UP * .022 - V(0, 0, .026)], .022, ringmat='hide_trim', n=8, steps=3)
        up, side = arm_ways(b, s); A = surf_limb(b, q, 'LowerArm.' + s, up, side); [tile(g, A, 18, v, w_, .078, 'kite', 'hide', .012, .010, (.62, 1), 'hide_trim', cols=(-1, -.5, 0, .5, 1)) for v, w_ in ((.24, .084), (.42, .076), (.60, .064))]; ringed(g, b, 'LowerArm.' + s, .84, .0130, .010, 'dark_leather')
        K = surf_limb(b, r, 'LowerLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); [tile(g, K, 10, v, w_, .100, 'kite', 'hide', .014, .012, (.62, 1), 'hide_trim', cols=(-1, -.5, 0, .5, 1)) for v, w_ in ((.24, .092), (.41, .084), (.58, .072))]; [tile(g, K, 178, v, w_, .100, 'kite', 'hide', .012, .010, (.62, 1)) for v, w_ in ((.24, .096), (.44, .080))]; [ringed(g, b, 'LowerLeg.' + s, f, .0150, .012, 'dark_leather') for f in (.80,)]
        e = b.ends[B['UpperLeg.' + s]]; C = laid(g, e + V(0, .006, .010), V(sx * .1, .05, 1), UP, (.050, .062, .052), UP, 'hide', 'hide_trim', on('UpperLeg.' + s)); c = e + V(sx * .006, .010, .060); horn(g, [c - V(0, 0, .012), c + V(0, .004, .014), c + V(0, .020, .030)], .026, ringmat='hide_trim', n=8, steps=3)
        L = surf_limb(b, legs, 'UpperLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); rows(g, L, 10, 126, .42, .66, .066, .056, .084, seed=6, form='kite', lift=.010, keel=.006)
        f = J[B['Foot.' + s]]; c = K.at(180, .86); g.hang('LowerLeg.' + s); horn(g, [c[0] - c[1] * .006, c[0] + c[1] * .022 + UP * .004, c[0] + c[1] * .040 + UP * .024], .022, ringmat='hide_trim', n=7, steps=3); g.hang('Toe.' + s); [horn(g, [V(f[0] + x, .034, .150 - abs(x) * .5), V(f[0] + x * 1.1, .036, .178 - abs(x) * .5), V(f[0] + x * 1.15, .012, .200 - abs(x) * .5)], .018, n=7, steps=3) for x in (-.026, 0, .026)]
    return g

WINE = 'cloth#5B1C34'
def black(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; arms, legs = dressed(g, b, 'leather#2A2530', 'leather#221F27', 'leather#1B191E', 'hide', .34)
    p = trunk(b, hip + .035, J[3][1] - .004, .009, relax=60, folds=0); edge(b, p, .0035, .010, .008, .004); g.fit(p, 'hide', 'hide'); S = surf_trunk(b, p)
    # long plates that fall from the flanks to the middle, before and behind
    for v in np.linspace(.86, .16, 8):
        for s in (-1, 1):
            hi = v < .44; f = lambda a: .040 * (1 - abs(a) / 90) ** 1.0 if abs(a) < 90 else .055 * (abs(a) - 90) / 90
            lame(g, S, s * 1.5, s * (56 if hi else 90), v, .054, slant=f, lift=.009, m=7); lame(g, S, s * 178.5, s * (122 if hi else 90), v, .054, slant=f, lift=.009, m=7)
    line_on(g, S, [(180, v) for v in np.linspace(.10, 1.0, 9)], .012, 'hide_trim', .009, SQUARE(.4), 1); line_on(g, S, [(0, v) for v in np.linspace(.10, 1.0, 9)], .010, 'hide_trim', .009, SQUARE(.4), 1)
    # a collar that stands up round the jaw, open ahead
    R, W_ = [], []
    for t in np.linspace(0, 1, 9): R.append([V(sin(a) * (.070 + .030 * t), J[3][1] - .020 + t * (.050 + .034 * (.5 - .5 * cos(a))), J[3][2] + cos(a) * (.066 + .022 * t) - .004) for a in np.radians(np.linspace(26, 334, 25))]); W_.append([on('Chest', 1 - .45 * t) + on('Neck', .45 * t)] * 25)
    cloth(g, R, np.array(W_), 'hide', .007, 'hide_trim', True)
    # hips: a short skirt of the same plates ahead, a wing folded back on each side
    for s, sx in (('L', -1), ('R', 1)):
        F = hung(g, b, 'leather#221F27', 'hide_trim', 6, 100, .050, lambda f: .10 + .085 * f, side=sx, wide=.030, follow=.62, m=9, rows_=7)
        for v in (.62, .36, .10): lame(g, F, .03, .97, v, .056, lift=.009, m=8)
        T = hung(g, b, 'leather#221F27', 'hide_trim', 98, 172, .050, lambda f: .185 - .05 * f, side=sx, wide=.030, follow=.40, m=9, rows_=7)
        for v in (.62, .36, .10): lame(g, T, .03, .97, v, .056, lift=.009, m=8)
        c = b_round(b, hip + .030, .040)[(21 * sx) % 72]; h = lambda t: on('Hips', 1 - .22 * t) + on('UpperLeg.' + s, .22 * t); R = [c + V(sx * .004, -.004 * i, -.012 * i) for i in range(5)]; tips = [c + V(sx * x, -y, -z) for x, y, z in ((.050, .350, .040), (.100, .425, .120), (.150, .405, .185), (.190, .320, .235), (.205, .205, .250))]; fin(g, R, tips, WINE, 'hide', .017, bow=V(sx * .030, .010, -.010), cut=.24, w=h, rows_=6, sub=3)
        g.hang('Hips'); g.lathe([(.030, -.006), (.032, .004), (.024, .012), (0, .014)], c + V(sx * .006, .002, -.022), (sx, .1, -.1), 14, 'hide_trim'); horn(g, [c + V(sx * .010, .000, -.022), c + V(sx * .030, .016, -.024), c + V(sx * .036, .044, -.034)], .018, n=7, steps=3)
    w = W(Hips=.7, Spine=.3); band(g, b, hip + .056, .034, .021, 'dark_leather', .008, w=w); g.hang(w); q = b_round(b, hip + .056, .028)[0]; g.plate([(0, -.040), (.030, .004), (.020, .022), (0, .014), (-.020, .022), (-.030, .004)], .008, 'gold', at=q + V(0, 0, .002), bulge=.004); g.ball(q + V(0, -.004, .009), (.009, .012, .006), 'plain#A3264E', n=10)
    q = sleeve(b, 'LowerArm', .20, .90, .008, 10, .003, .008, (.006, .001)); g.fit(q, 'hide', 'hide_trim'); r = sleeve(b, 'LowerLeg', .16, .90, .010, 14, .003, .010, (.008, .001)); g.fit(r, 'hide', 'hide_trim')
    for s, sx in (('L', -1), ('R', 1)):
        # shoulders: three blades over one another, each drawn out to a point behind
        for i, sz in ((2, (.054, .072, .062)), (1, (.060, .080, .070)), (0, (.064, .088, .078))):
            sx, at, out, d, w = shoulder(b, s, i, .004); C = laid(g, at, out, V(0, 0, 1), sz, d, 'hide', 'hide_trim', w); c = C.at(-.030, .018)[0]; T = c + out * (.040 - .006 * i) + d * .020 + V(0, .010, -.082 + .012 * i); g.sweep(curve([C.at(.050, .010)[0] - out * .002, C.at(.010, .016)[0] + out * .008, c + out * .016, T], 4), SQUARE(.6), [(.004, .004), (.026, .010), (.040, .012), (.036, .011), (.022, .008), (.002, .002)], 'hide', side=d); g.sweep(curve([C.at(.050, .024)[0] + out * .001, C.at(.010, .034)[0] + out * .010, c + out * .017 + d * .017, T], 4), ROUND(5), [.004, .006, .006, .001], 'hide_trim', side=None)
        up, side = arm_ways(b, s); A = surf_limb(b, q, 'LowerArm.' + s, up, side); [lame(g, A, -62, 74, v, .044, slant=lambda a: .022 * (1 - abs(a - 6) / 68), lift=.008, m=7) for v in (.62, .44, .26)]; g.hang('LowerArm.' + s); D = unit(b.joints[B['LowerArm.' + s]] - b.ends[B['LowerArm.' + s]])
        for v, L in ((.30, .062), (.46, .048), (.62, .034)): c = A.at(62, v)[0]; n = A.way(62); g.sweep(curve([c - D * .024 - n * .004, c + n * .010, c + n * L * .5 + D * L * .8], 3), SQUARE(.6), [(.020, .008), (.018, .007), (.001, .001)], 'hide_trim', side=np.cross(n, D) if False else n)
        h_, ah, ac, pm = b.palm[s]; K = surf_limb(b, r, 'LowerLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); [lame(g, K, -70, 100, v, .058, slant=lambda a: .030 * (1 - abs(a - 15) / 85), lift=.009, m=7) for v in (.66, .50, .34, .18)]; [lame(g, K, 104, 286, v, .058, slant=lambda a: .030 * (1 - abs(a - 195) / 91), lift=.009, m=7) for v in (.66, .50, .34, .18)]
        e = b.ends[B['UpperLeg.' + s]]; C = laid(g, e + V(0, .006, .010), V(sx * .1, .05, 1), UP, (.046, .064, .048), UP, 'hide', 'hide_trim', on('UpperLeg.' + s)); c = e + V(sx * .006, .020, .054); g.sweep([c - UP * .040 + V(0, 0, .004), c + V(0, 0, .010), c + UP * .044 + V(0, 0, .014)], SQUARE(.6), [(.004, .004), (.020, .012), (.001, .001)], 'hide_trim', side=(1, 0, 0))
        L = surf_limb(b, legs, 'UpperLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); [lame(g, L, -8, 134, v, .062, slant=lambda a: .034 * (1 - abs(a - 63) / 71), lift=.009, m=7) for v in (.66, .52, .38)]
    return g

CHAR = ('fur#2B2322', 'fur#3C2C28', 'fur#1D1919', 'fur#54342A')
def fur(g, S, a0, a1, v0, v1, wide, step, long, seed=1, glow=.0, hem=0, lift=.016, fan=0.0, mats=CHAR, skip=None, tips=0.0):
    """locks over one another, some of them still glowing at their ends"""
    r = np.random.default_rng(seed); n = max(1, int(round((v1 - v0) * S.long / step)) + 1)
    for i, v in enumerate(np.linspace(v0, v1, n)):
        m = max(1, int(round(abs(a1 - a0) * S.wide((a0 + a1) / 2, v) / wide)))
        for j in range(m + i % 2):
            f = (j + .5 - .5 * (i % 2) + r.uniform(-.2, .2)) / m; a = a0 + (a1 - a0) * f
            if skip and skip(a, v): continue
            q = r.uniform(.8, 1); tile(g, S, a, v + r.uniform(-.3, .3) * step / S.long, wide * r.uniform(1.25, 1.6), long * r.uniform(.85, 1.2), 'fire' if (hot := i >= n - hem and r.uniform() < .8 or r.uniform() < glow) else 'lock', mats[r.choice(len(mats), p=(.42, .28, .18, .12))], lift * r.uniform(.7, 1.3), .005, (.55 * q, q), 'ember' if hot else None, lean=(f - .5) * fan + r.uniform(-.25, .25), back=True)
def crack(g, S, pts, thick, mat='ember'):
    """a seam that glows: fire between two charred lips"""
    n = len(pts) * 2 - 1; k = [(.25 + .9 * math.sin(pi * min(1, max(0, (i + .3) / (n - .4)))) ** .7) for i in range(n)]; line_on(g, S, pts, [(x * thick * 1.9, x * thick * .8) for x in k], 'plain#17100F', .0, ROUND(6), 2); line_on(g, S, pts, [x * thick for x in k], mat, thick * .30, ROUND(5), 2)
def paw(g, way, thick, mats, claw=.034, spread=.030, n=4, side=(0, 0, 1)):
    """a foreleg of the pelt, its toes and claws"""
    fur_, dark = mats; p = curve(way, 4); g.sweep(p, ROUND(12), np.interp(np.linspace(0, 1, len(p)), [0, .4, .75, 1], [thick, thick * .82, thick * .80, thick * 1.0]), fur_, side=None); e = p[-1]; d = unit(p[-1] - p[-3]); x = np.array(side, float); x = unit(x - d * (x @ d)); up = np.cross(d, x)
    return e, d, x, up
def hell(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; char, burnt = 'hidebody#3A2522', 'hidebody#241B1B'; arms, legs = dressed(g, b, burnt, burnt, 'leather#1C1616', burnt, .34)
    p = trunk(b, hip + .035, J[3][1] - .004, .010, relax=45, folds=.0025); edge(b, p, .003, .010, .008, .006); g.fit(p, 'hide', burnt); S = surf_trunk(b, p); rnd = np.random.default_rng(3)
    # the fire still runs along its ribs, and down the breastbone and the spine
    for s in (-1, 1):
        for i, v in enumerate((.34, .47, .60, .73, .86)): z = lambda: rnd.uniform(-.012, .012); crack(g, S, [(s * 9, v + .030), (s * 26, v - .004 + z()), (s * 44, v + .022 + z()), (s * 62, v - .010), (s * 80, v + .010)], .015); i and crack(g, S, [(s * 170, v + .030), (s * 154, v + .004 + z()), (s * 136, v + .020 + z()), (s * 116, v - .012), (s * 98, v - .004)], .016)
    crack(g, S, [(180 + 3 * (-1) ** i, v) for i, v in enumerate(np.linspace(.30, .97, 8))], .019, 'hot'); crack(g, S, [(3 * (-1) ** i, v) for i, v in enumerate(np.linspace(.24, .97, 8))], .019, 'hot')
    # bones of its breast, sewn on over the fire
    for i, v in enumerate((.40, .53, .66)):
        for s in (-1, 1): q = [S.at(s * a, v + dv) for a, dv in ((12, .035), (24, .000), (40, -.012), (54, .004))]; g.hang(q[1][2]); g.sweep(curve([x[0] + x[1] * u for x, u in zip(q, (.007, .012, .011, .003))], 3), ROUND(7), [.012, .014, .012, .003], 'bone', side=None)
    # a kilt of fur, longer behind, parted for the saddle
    for s, sx in (('L', -1), ('R', 1)):
        F = hung(g, b, burnt, None, 5, 96, .050, lambda f: .135 + .03 * f, side=sx, wide=.030, follow=.62, m=8, rows_=6, sides=False); fur(g, F, .03, .97, .02, .72, .045, .046, .094, 11 + sx, hem=1)
        T = hung(g, b, burnt, None, 94, 175, .050, lambda f: .165 + .13 * smooth(0, .8, f), side=sx, wide=.034, follow=.40, m=9, rows_=8, sides=False); fur(g, T, .03, .97, .02, .82, .048, .050, .108, 15 + sx, .03, hem=1)
    w = W(Hips=.7, Spine=.3); band(g, b, hip + .056, .042, .024, 'dark_leather', .009, w=w); g.hang(w)
    for i in list(range(7, 32, 5)) + list(range(45, 70, 5)): q = b_round(b, hip + .056, .030)[i % 72]; o = unit(V(q[0], 0, q[2] - J[0][2])); horn(g, [q + UP * .016, q + o * .008, q - UP * .026 + o * .004], .014, n=6, steps=2)
    # the buckle: a small skull with fire in it
    q = b_round(b, hip + .056, .032)[0]; g.ball(q + V(0, .006, .002), (.026, .023, .016), 'bone', n=12); g.box((.026, .020, .018), q + V(0, -.018, .006), 'bone', bevel=.005); [g.ball(q + V(x * .010, .003, .014), (.006, .007, .005), 'hot', n=8) for x in (-1, 1)]; [g.tube(q + V(x * .008, -.026, .012), q + V(x * .009, -.040, .012), .007, 'bone', .001, n=6) for x in (-1, 0, 1)]
    # the pelt over the shoulders
    R, W_ = [], []; sh = abs(J[B['UpperArm.L']][0]); c0 = V(0, J[3][1] + .012, J[3][2] - .004); n = 45
    for t in np.linspace(0, 1, 8):
        row, ww = [], []
        for a in np.radians(np.linspace(-180, 180, n)):
            d = V(sin(a), 0, cos(a)); rx, rz = .060 + (sh + .028 - .060) * t ** .8, .062 + (.082 if d[2] > 0 else .076) * t ** .8; side = min(1, abs(d[0]) / .7); drop = .014 + (.070 + .075 * max(0, -d[2]) ** 1.5 + .012 * max(0, d[2])) * t ** 1.7; row.append(c0 + V(d[0] * rx, -drop + .034 * max(0, abs(d[0]) - .35) * t, d[2] * rz + .006)); q = row[-1]; on_back = S.tree.ray_cast(Vector((q[0], q[1], -.6)), Vector((0, 0, 1)), 1.0) if d[2] < -.35 and abs(q[0]) < .125 and t > .2 else (None,); q[2] = q[2] * (1 - min(1, t * 2)) + (on_back[0][2] - .012) * min(1, t * 2) if on_back[0] is not None else q[2]; f = np.clip((abs(d[0]) * rx - sh * .50) / (sh * .6), 0, 1); s = 'L' if d[0] < 0 else 'R'; ww.append(on('Chest', 1 - f) + on('Shoulder.' + s, f * .6) + on('UpperArm.' + s, f * .4))
        R.append(row); W_.append(ww)
    cloth(g, R, np.array(W_), CHAR[2], .008); M = Sheet(R, np.array(W_), c0 - UP * .15); fur(g, M, .0, 1.0, .10, .95, .049, .046, .112, 21, .0, 1, .016, skip=lambda a, v: .42 < a < .58 and v < .5)
    # its paws hold on to the shoulders
    for s, sx in (('L', -1), ('R', 1)):
        sx, at, out, d, w = shoulder(b, s, 0, .012); g.hang(w); C = Cap(at, out, V(0, 0, 1), (.080, .088, .088), d, w); A = C.at(-.020, -.060)[0]; way = [A + V(-sx * .050, .004, -.055), A + out * .010 + V(-sx * .010, .010, -.020), C.at(0, -.010)[0] + out * .014, C.at(.004, .034)[0] + out * .010]; e, dd, x, up = paw(g, way, .074, ('fur#54342A', CHAR[0]))
        g.ball(e, (.048, .050, .034), 'fur#54342A', n=14, m=np.stack([x, dd, out], 1))
        for i, f in enumerate(np.linspace(.0, .86, 9)):
            p_ = curve(way, 4); c = p_[int(f * (len(p_) - 1))]; o = unit(out + x * (-.9, .1, .9)[i % 3]); horn(g, [c + o * .020 - dd * .012, c + o * .040 + dd * .016, c + o * .034 + dd * .056], .036, (CHAR[0], CHAR[1], 'fur#6A4334')[i % 3], n=5, steps=2, flat=.4)
        for k in (-1.5, -.5, .5, 1.5): t0 = e + x * k * .021 + dd * (.030 - .005 * abs(k)); g.ball(t0, (.016, .024, .018), 'fur#6A4334', n=9, m=np.stack([x, dd, out], 1)); horn(g, [t0 + dd * .006 + out * .006, t0 + dd * .032 + out * .012, t0 + dd * .062 - out * .008], .024, n=7, steps=3); g.ball(t0 + dd * .017 + out * .006, (.010, .006, .010), 'ember', n=7, m=np.stack([x, dd, out], 1))
    q = sleeve(b, 'LowerArm', .24, .88, .009, 10, .003, .010, (.003, .002)); g.fit(q, 'hide', burnt); r = sleeve(b, 'LowerLeg', .22, .90, .011, 14, .004, .012, (.004, .002)); g.fit(r, 'hide', burnt)
    for s, sx in (('L', -1), ('R', 1)):
        up, side = arm_ways(b, s); A = surf_limb(b, q, 'LowerArm.' + s, up, side); fur(g, A, -180, 180, .20, .28, .040, .034, .074, 31, 0, 1, .018); crack(g, A, [(-20, .50), (6, .60), (-6, .70), (12, .82)], .015); crack(g, A, [(48, .46), (60, .58), (44, .70), (58, .80)], .014); g.hang('LowerArm.' + s); D = unit(b.ends[B['LowerArm.' + s]] - b.joints[B['LowerArm.' + s]])
        for k in (-28, 20, 66): c = A.at(k, .66); horn(g, [c[0] - c[1] * .004, c[0] + c[1] * .016 + D * .014, c[0] + c[1] * .014 + D * .052], .022, n=8, steps=3)
        K = surf_limb(b, r, 'LowerLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); fur(g, K, -180, 180, .16, .30, .046, .048, .100, 41, 0, 1, .020); crack(g, K, [(6, .46), (-8, .56), (8, .66), (-4, .78), (4, .86)], .019, 'hot'); crack(g, K, [(80, .46), (68, .58), (84, .70), (74, .82)], .015); crack(g, K, [(150, .46), (162, .58), (148, .70), (158, .82)], .015)
        L = surf_limb(b, legs, 'UpperLeg.' + s, V(0, 0, 1), V(sx, 0, 0)); crack(g, L, [(64, .34), (76, .46), (62, .58), (78, .70), (66, .84)], .019); crack(g, L, [(20, .44), (32, .56), (18, .68), (28, .80)], .015); crack(g, L, [(118, .40), (128, .54), (114, .66), (124, .80)], .015)
        f = J[B['Foot.' + s]]; g.hang('Toe.' + s)
        for x in (-.028, 0, .028): c = V(f[0] + x, .036, .150 - abs(x) * .5); g.ball(c, (.017, .017, .024), CHAR[1], n=9); horn(g, [c + V(0, .004, .010), c + V(0, .004, .038), c + V(0, -.022, .058)], .018, n=7, steps=3)
    return g


# ---- hoods

def cowl(h, grow=.020, lo=-.030, high=.026, face=62, front=.022, arch=.066, n=22, peak=0.0, narrow=.22, brow=.4):
    """a hood in level rings from below up, open for the face: rows, and the point that shuts it"""
    y0 = h.eye[1] + h.r * brow; yb = h.eye[1] + h.r * 1.4; top = h.top + high; ys = list(np.linspace(h.chin + lo, y0, 6)) + [y0 + arch * u for u in (.30, .58, .80, .93, 1.0)]; ys += list(np.linspace(ys[-1], top, 6)[1:-1]); R = []
    for y in ys:
        a0 = face * (.62 + .38 * smooth(0, .75, (y - ys[0]) / (y0 - ys[0]))) if y <= y0 else face * math.sqrt(max(0, 1 - ((y - y0) / arch) ** 2)); t = np.clip((y - yb) / (top - yb), 0, 1); f = math.sqrt(max(.02, 1 - t ** 2.4)); low = np.clip((h.eye[1] - y) / (h.eye[1] - h.chin - lo), 0, 1); row = []
        for a in np.radians(np.linspace(a0, 360 - a0, n + 1)): c, s = cos(a), sin(a); X, Z = (h.x + grow) * (1 - .10 * low), h.d + grow; z = c * Z * (1 - narrow * low if c < 0 else 1) + front * max(0, c) ** 1.5 * (1 - .4 * low); row.append(V(s * X * f, y, h.z + z * f + peak * max(0, c) ** 3 * (1 - t)))
        R.append(row)
    return np.array(R), V(0, top + .002, h.z - .006)
def worn(g, b, h, R, top, mat, trim=None, thick=.007, edge_=.013):
    """the hood as a shell; its lowest rows go with the neck. Returns its surface, v from the crown down"""
    k = len(g.at); shell(g, R, mat, thick, closed=False, top=top); J = b.joints; y1 = h.chin + .030; f = lambda y: np.clip((y1 - y) / .07, 0, 1)[:, None]
    for i in range(k, len(g.at)): q = f(g.at[i][:, 1]) * .55; g.w[i] = on('Head') * (1 - q) + on('Neck') * q
    way = np.concatenate([R[:, 0], R[:, -1][::-1]]); _, keep = np.unique(np.round(way, 4), axis=0, return_index=True); way = way[np.sort(keep)]
    if trim: k = len(g.at); g.sweep(way, ROUND(7), edge_, trim, side=None); g.w[k:] = [on('Head') * (1 - f(a[:, 1]) * .55) + on('Neck') * f(a[:, 1]) * .55 for a in g.at[k:]]
    G = R[::-1]; w = np.array([[on('Head', 1 - q) + on('Neck', q)] * R.shape[1] for q in np.clip((y1 - G[:, 0, 1]) / .07, 0, 1) * .55]); return Sheet(G, w, h.c)
def drape(g, b, wide=(.128, .104), drop=.085, mat='hide', trim=None, points=0, deep=.020, n=29, up=.030, thick=.005):
    """the hood's own cape round the root of the neck"""
    J = b.joints; c0 = V(0, J[3][1] + up, J[3][2]); R, w = [], []
    for t in np.linspace(0, 1, 7): k = min(1, t * 1.4); R.append([c0 + V(sin(a) * (.062 + (wide[0] - .062) * t), -.010 - drop * t ** 1.4 - .014 * t * abs(cos(a)) - (deep * (.5 + .5 * cos(a * points)) * t ** 3 if points else 0), cos(a) * (.064 + (wide[1] - .064 + (.014 if cos(a) < 0 else 0)) * t) + .004) for a in np.radians(np.linspace(180, 540, n))]); w.append([on('Neck', .55 - .55 * k) + on('Chest', .45 + .55 * k)] * n)
    cloth(g, R, np.array(w), mat, thick, trim); return Sheet(R, np.array(w), c0 - UP * .1)
def mask(g, h, mat, off=.0, high=1.3, nose=.018, wide=78):
    g.hang('Head'); eye, r = h.eye[1], h.r; shell(g, [h.ring(y, gr + off, 20, -wide, wide, 1, fr) for y, gr, fr in ((h.chin - .012, .000, .000), (h.chin + .010, .006, .006), (eye - r * 3.6, .007, nose * .9), (eye - r * 2.4, .0065, nose), (eye - r * high, .005, nose * .5))], mat, .004, closed=False)
def hood_blue(b):
    g = Suit(b); h = Skull(b); g.hang('Head'); R, top = cowl(h, .019, high=.022, front=.026, peak=.006); H = worn(g, b, h, R, top, 'hide', 'hide_trim'); D = drape(g, b, points=8, deep=.018); rows(g, D, .01, .99, .22, .66, .042, .030, .042, seed=2, form='small'); mask(g, h, 'leather#2B3347')
    rows(g, H, .10, .90, .30, .84, .056, .045, .060, seed=3, form='small', skip=lambda a, v: v > .6 and (a < .16 or a > .84))
    # a frill on each side, as the lizard spreads it, and a low one over the crown
    g.hang('Head'); r = h.r; web = 'cloth#6FA9D8'
    for s in (-1, 1):
        roots = [H.at(.5 - s * .285 * k, v)[0] for k, v in ((1.0, .40), (1.02, .49), (1.04, .58), (1.06, .67), (1.07, .76))]; roots = [V(abs(p[0]) * s, p[1], p[2]) for p in roots]; tips = [p + unit(V(s * .80, y, -z)) * L for p, y, z, L in zip(roots, (.95, .55, .15, -.25, -.60), (.75, .80, .80, .75, .65), (.074, .092, .092, .074, .050))]; fin(g, roots, tips, web, 'bone', .010, bow=V(s * .006, 0, .004), cut=.26)
    q = [H.at(.5, 0)] ; crest = [V(0, y, z) for y, z in ((h.top + .018, h.z + .070), (h.top + .024, h.z + .030), (h.top + .021, h.z - .012), (h.top + .002, h.z - .058), (h.top - .036, h.z - .094))]; fin(g, crest, [p + unit(V(0, y, -z)) * L for p, y, z, L in zip(crest, (1, 1, .9, .6, .25), (.55, .7, .9, 1, 1), (.022, .040, .050, .046, .030))], web, 'bone', .009, cut=.26)
    return g
def hood_red(b):
    g = Suit(b); h = Skull(b); g.hang('Head'); R, top = cowl(h, .021, high=.024, front=.030, peak=.018); H = worn(g, b, h, R, top, 'hide', 'hide_trim', edge_=.015); D = drape(g, b, (.132, .108), .080, points=0); rows(g, D, .01, .99, .20, .52, .068, .042, .068, seed=2, form='kite', lift=.009, keel=.006); mask(g, h, 'leather#3A211C')
    # plates from the brow over the crown and down behind, and at the cheeks
    g.hang('Head')
    for i, v in enumerate((.02, .15, .28, .42, .56, .70)): tile(g, H, .5, v, .082 - .004 * i, .066, 'kite', 'hide', .011, .010, (.62, 1), 'hide_trim', cols=(-1, -.5, 0, .5, 1))
    for s in (-1, 1): [tile(g, H, .5 + s * d, v, .058, .064, 'kite', 'hide', .008, .006, (.66, 1)) for d, v in ((.17, .34), (.17, .52), (.17, .70), (.30, .44), (.30, .62))]
    y1 = h.top; z1 = h.z + h.d
    p = V(0, y1 + .006, h.z + .072); tileless = [V(0, h.eye[1] + h.r * 3.8, z1 + .058), V(0, h.top - .010, z1 + .032), V(0, h.top + .018, h.z + .060)]; g.sweep(curve(tileless, 4), SQUARE(.5), [(.030, .012), (.044, .016), (.040, .014)], 'hide_trim', side=(1, 0, 0))
    for s in (-1, 1):                # the horns of its first owner, swept back
        p = V(s * h.x * .66, h.top - .010, h.z + .048); horn(g, [p, p + V(s * .028, .030, -.012), p + V(s * .058, .050, -.060), p + V(s * .066, .046, -.122), p + V(s * .050, .066, -.178)], .046, ring=1, ringmat='hide_trim', n=10, steps=4)
        p = V(s * (h.x + .008), h.eye[1] + h.r * 1.0, h.z - .010); horn(g, [p, p + V(s * .026, .000, -.016), p + V(s * .040, -.002, -.056)], .026, ringmat='hide_trim', n=8, steps=3); p = V(s * (h.x + .006), h.eye[1] - h.r * 2.4, h.z - .004); horn(g, [p, p + V(s * .020, -.004, -.012), p + V(s * .030, -.010, -.042)], .020, ringmat='hide_trim', n=8, steps=3)
        q = V(s * .030, h.eye[1] + h.r * 3.0, z1 + .040); g.sweep(curve([q + V(-s * .022, -.008, .016), q + V(s * .008, .006, .006), q + V(s * .040, .018, -.034)], 4), SQUARE(.5), [(.012, .014), (.018, .020), (.006, .008)], 'hide', side=UP)
    return g
def hood_black(b):
    g = Suit(b); h = Skull(b); g.hang('Head'); R, top = cowl(h, .016, high=.018, front=.022, peak=.030, arch=.060, face=58, narrow=.28); H = worn(g, b, h, R, top, 'hide', 'hide_trim', edge_=.010); mask(g, h, 'hide', .003, 1.15, .024)
    # smooth plates sweep back from the brow; the edge of the uppermost runs out into a point
    for v in (.74, .58, .42, .26):
        for s in (-1, 1): lame(g, H, .5, .5 + s * (.40 if v < .5 else .36), v, .050, slant=lambda a: .026 * (1 - abs(a - .5) / .40), lift=.008, m=8)
    g.hang('Head'); z1 = h.z + h.d; g.sweep(curve([V(0, h.eye[1] + h.r * 2.4, z1 + .070), V(0, h.eye[1] + h.r * 4.0, z1 + .056), V(0, h.top + .004, z1 + .004), V(0, h.top + .022, h.z - .010), V(0, h.top + .004, h.z - .074), V(0, h.top - .012, h.z - .140)], 4), SQUARE(.6), [(.006, .006), (.024, .014), (.030, .018), (.030, .020), (.022, .018), (.002, .002)], 'hide', side=(1, 0, 0)); g.sweep(curve([V(0, h.eye[1] + h.r * 2.3, z1 + .074), V(0, h.eye[1] + h.r * 4.0, z1 + .064), V(0, h.top + .012, z1 + .006), V(0, h.top + .031, h.z - .010), V(0, h.top + .012, h.z - .076), V(0, h.top - .012, h.z - .144)], 4), ROUND(5), [.004, .008, .008, .008, .006, .001], 'hide_trim', side=None)
    for s in (-1, 1):                # blades beside the ears, and a slit of gold down the mask
        for y, L, u in ((1.9, .128, .030), (.2, .104, .012), (-1.6, .076, -.002)): p = V(s * (h.x + .010), h.eye[1] + h.r * y, h.z + .028); g.sweep(curve([p, p + V(s * .014, u * .3, -.030), p + V(s * .022, u, -L)], 4), SQUARE(.6), [(.018, .006), (.026, .009), (.001, .001)], 'hide', side=(s * .3, 1, 0)); g.sweep(curve([p + V(s * .004, .008, .002), p + V(s * .018, u * .3 + .011, -.030), p + V(s * .022, u, -L)], 3), ROUND(5), [.005, .005, .001], 'hide_trim', side=None)
        for i in range(3): p = h.ring(h.eye[1] - h.r * (3.0 + .8 * i), .012, 1, s * (24 + 3 * i), s * (24 + 3 * i), 1, .018)[0]; g.box((.022, .0035, .004), p, 'hide_trim', turn(UP, s * 32) @ turn((0, 0, 1), s * 16), .001)
    return g
def hood_hell(b):
    """the hound's own head: its upper jaw shades the brow, its eyes still burn"""
    g = Suit(b); h = Skull(b); g.hang('Head'); R, top = cowl(h, .022, high=.030, front=.016, face=74, arch=.030, brow=1.7); H = worn(g, b, h, R, top, CHAR[2]); r = h.r; z1 = h.z + h.d; eye = h.eye[1]; y0 = eye + r * 2.6; skin_, black_ = 'hidebody#4A2C26', 'hidebody#241A1A'
    fur(g, H, .02, .98, .34, .96, .066, .058, .110, 5, .02, 0, .017)
    g.hang('Head')
    # skull and muzzle: one shape from the nape to the nose
    way = [V(0, y0 + .036, h.z - .040), V(0, y0 + .052, h.z + .020), V(0, y0 + .050, h.z + .072), V(0, y0 + .036, z1 + .010), V(0, y0 + .022, z1 + .058), V(0, y0 + .014, z1 + .100), V(0, y0 + .010, z1 + .118)]; q = curve(way, 2); size = np.array([(.120, .080), (.176, .110), (.164, .104), (.110, .078), (.082, .056), (.070, .046), (.040, .026)]); sz = np.stack([np.interp(np.arange(len(q)) / 2, np.arange(7), size[:, i]) for i in (0, 1)], 1); g.sweep(q, ROUND(16), sz, skin_, side=(1, 0, 0))
    g.ball(V(0, y0 + .022, z1 + .118), (.024, .018, .016), 'plain#120C0C', n=10); [g.ball(V(s * .011, y0 + .019, z1 + .131), (.006, .005, .004), 'ember', n=6) for s in (-1, 1)]
    for i in range(3): g.sweep(curve([V(-.026 + .002 * i, y0 + .036 + .004 * i, z1 + .084 - .020 * i), V(0, y0 + .043 + .005 * i, z1 + .088 - .020 * i), V(.026 - .002 * i, y0 + .036 + .004 * i, z1 + .084 - .020 * i)], 3), ROUND(5), .006, black_, side=None)        # a snarl
    for s in (-1, 1):
        # lips, teeth, eyes under heavy brows, ears laid back, horns
        lip = curve([V(s * .012, y0 - .010, z1 + .110), V(s * .036, y0 - .006, z1 + .086), V(s * .046, y0 + .000, z1 + .044), V(s * .062, y0 - .002, z1 - .006), V(s * .080, y0 - .010, z1 - .052)], 4); g.sweep(lip, ROUND(6), .013, black_, side=None)
        for i, (k, L) in enumerate(((1, .018), (3, .044), (5, .020), (7, .024), (9, .026), (11, .030), (13, .024))): p = lip[k]; horn(g, [p + UP * .004, p - UP * L * .55 + V(s * .002, 0, .002), p - UP * L], .013 if L < .04 else .018, n=6, steps=2)
        e = V(s * .044, y0 + .062, z1 + .012); g.ball(e, (.014, .010, .013), 'eyeglow', n=10); g.sweep(curve([e + V(-s * .026, -.002, .022), e + V(0, .015, .008), e + V(s * .026, .022, -.022)], 3), SQUARE(.6), [(.012, .014), (.020, .018), (.008, .008)], black_, side=None); g.sweep(curve([e + V(0, -.012, .006), e + V(s * .006, -.024, -.004), e + V(s * .012, -.030, -.022)], 3), ROUND(5), [.007, .006, .002], 'ember', side=None)
        p = V(s * .064, y0 + .078, h.z + .034); ear = turn(UP, s * 34) @ turn((1, 0, 0), -34) @ turn((0, 0, 1), -s * 24); q = Shape(); wedge_(q, .120, .036, .026); g.put(q, ear, p)
        p = V(s * .036, y0 + .094, h.z + .056); horn(g, [p, p + V(s * .012, .030, -.012), p + V(s * .022, .052, -.050), p + V(s * .012, .078, -.086)], .028, ring=1, n=8, steps=3)
    # a mane from between the ears down the nape, its ends alight
    for i, t in enumerate(np.linspace(0, 1, 8)):
        p, o, _ = H.at(.5, .02 + .80 * t); p = p + (V(0, .034, .012) if i == 0 else o * .018); o = unit(o + UP * (.9 if t > .3 else .2) - V(0, 0, .5 if t < .3 else 0)); L = .064 + .018 * sin(t * pi)
        for x, m, k in ((0, 'fire', 1.0), (-.017, 'ember', .78), (.017, 'ember', .78)): horn(g, [p + V(x, 0, 0) - o * .016, p + V(x * 1.3, 0, 0) + o * L * .5 * k, p + V(x * 1.4, .010, -.012) + o * L * k], .031 if m[0] in 'ef' else .032, m, n=5, steps=2, flat=.55)
    return g
def wedge_(q, L, wide, deep):
    from looks_hats import wedge
    return wedge(q, L, wide, deep, ('hidebody#241A1A', 'hidebody#6B2A1C', 'hidebody#241A1A'), n=7)


# ---- bows: the grip, the tips and the string lie as those of gear.py

TIP = {14: (.440, -.118), 15: (.445, -.112), 16: (.450, -.116), 17: (.450, -.110)}
def limbs(s, way, size, mat, prof=SQUARE(.45), steps=4, **k):
    out = []
    for sy in (-1, 1): w = curve([V(0, y * sy, z) for y, z in way], steps); s.sweep(w, prof, size, mat, side=(1, 0, 0), **k); out.append((sy, w))
    return out
def bound(s, w, i, wide, mat, long=.010): d = unit(w[i + 1] - w[i]); s.sweep([w[i] - d * long, w[i] + d * long], SQUARE(.4), [wide], mat, side=(1, 0, 0))
def bow_new(b, k, string=True):
    s = Shape(); Y, Z = TIP[k]; s.sweep([(0, -.055, 0), (0, 0, .004), (0, .055, 0)], ROUND(10), [(.021, .027), (.021, .028), (.021, .027)], {14: 'leather#2B3347', 15: 'dark_leather', 16: 'leather#5B1C34', 17: 'leather#1C1616'}[k], side=(1, 0, 0))
    for i in range(5): s.lathe([(.0130, -.002), (.0148, 0), (.0130, .002)], (0, -.040 + .020 * i, .003), UP, 9, {14: 'hide', 15: 'hide', 16: 'hide_trim', 17: 'ember'}[k])
    if k == 14:                      # a recurve of yew and blue hide, with a fin where the limb begins
        for sy, w in limbs(s, [(.05, 0), (.13, .016), (.25, -.018), (.36, -.084), (.425, -.122), (.462, -.116), (.485, -.092)], [(.026, .030), (.034, .020), (.030, .016), (.024, .014), (.017, .013), (.014, .012), (.006, .006)], 'dark_wood'):
            s.sweep(w[2:15] + V(0, 0, .009), SQUARE(.4), [(.026, .006), (.024, .006), (.014, .005)], 'hide', side=(1, 0, 0)); [bound(s, w, i, (.040, .026), 'hide_trim') for i in (1, 9)]; bound(s, w, 16, (.022, .018), 'hide_trim', .007); R = [w[i] + V(0, 0, .012) for i in (3, 5, 7)]; q = Suit(b); fin(q, R, [r + V(0, sy * y, z) for r, y, z in zip(R, (.010, .022, .030), (.030, .034, .024))], 'cloth#6FA9D8', 'bone', .007); s.put(q)
    elif k == 15:                    # two horns, ringed as they grew, on a heart of red hide
        for sy, w in limbs(s, [(.05, 0), (.12, .024), (.24, .008), (.35, -.058), (.43, -.108), (.468, -.104), (.500, -.066)], [(.034, .036), (.036, .034), (.032, .030), (.026, .024), (.018, .018), (.014, .014), (.002, .002)], 'bone', ROUND(10)):
            [s.lathe([(r * .9, -.004), (r * 1.10, 0), (r * .9, .004)], w[i], unit(w[i + 1] - w[i]), 10, 'bone', tint=.72) for i, r in ((5, .0170), (7, .0160), (9, .0150), (11, .0140), (13, .0125))]; bound(s, w, 1, (.044, .044), 'hide_trim', .009); bound(s, w, 16, (.025, .025), 'hide_trim', .007)
            M = basis(V(0, 0, 1)); [s.plate([(-.018, -.026), (.018, -.026), (.020, .004), (0, .036), (-.020, .004)], .008, 'hide', np.stack([V(1, 0, 0), V(0, sy, 0), V(0, 0, 1)], 1), w[i] + V(0, 0, .018), .002, bulge=.005) for i in (2,)]; horn(s, [w[4] + V(0, 0, .008), w[4] + V(0, sy * .010, .034), w[4] + V(0, sy * .034, .050)], .018, n=7, steps=3, ringmat='hide_trim')
    elif k == 16:                    # many thin layers, black scales outside, gold between, corners like a wing's
        for sy, w in limbs(s, [(.05, 0), (.11, .034), (.23, .020), (.31, -.030), (.40, -.100), (.455, -.122), (.515, -.108)], [(.028, .032), (.040, .020), (.034, .017), (.030, .016), (.022, .014), (.016, .012), (.002, .002)], 'hide'):
            s.sweep(w[1:21] - V(0, 0, .007), SQUARE(.3), [(.043, .004), (.036, .004), (.025, .003), (.016, .003)], 'hide_trim', side=(1, 0, 0))
            for i in range(2, 18, 2): d = unit(w[i + 1] - w[i]); o = unit(np.cross(V(1, 0, 0), d)); o = o * np.sign(o[2]); r = .046 - .0012 * i; s.plate([(-r / 2, -.012), (r / 2, -.012), (r * .46, .008), (0, .026), (-r * .46, .008)], .005, 'hide', np.stack([V(1, 0, 0), d, o], 1) @ turn((1, 0, 0), -9), w[i] + o * .011, .0012, tint=.75 + .25 * (i / 2 % 2), bulge=.003)
            for i, L in ((3, .056), (8, .044)): horn(s, [w[i] + V(0, 0, .010), w[i] + V(0, sy * .012, L * .6), w[i] + V(0, sy * .046, L)], .017, 'hide_trim', n=6, steps=3, flat=.5)
            bound(s, w, 19, (.025, .020), 'hide_trim', .007)
    else:                            # the two halves of a jaw, their teeth outwards, fire where they were broken
        for sy, w in limbs(s, [(.05, 0), (.12, .030), (.24, .022), (.35, -.044), (.43, -.104), (.468, -.106), (.505, -.070)], [(.040, .044), (.034, .040), (.030, .038), (.026, .032), (.020, .022), (.015, .016), (.002, .002)], 'bone', ROUND(9)):
            for i, L in ((3, .058), (5, .034), (7, .040), (10, .034), (13, .026)): d = unit(w[i + 1] - w[i - 1]); o = np.cross(V(1, 0, 0), d); o = o * np.sign(o[2]); horn(s, [w[i] + o * .008, w[i] + o * (.012 + L * .5), w[i] + o * (.012 + L) + d * L * .35], .017 if L > .05 else .014, n=6, steps=2); s.ball(w[i] + o * .015, (.0095, .008, .006), 'ember', n=6, m=basis(o))
            for x in (-1, 1): s.sweep([w[i] + V(x * .0150 * (1 - .035 * i), .003 * (-1) ** i, -.002) for i in range(1, 17)], ROUND(4), [.006, .015, .013, .010, .003], 'hot', side=None)
            bound(s, w, 1, (.050, .054), 'leather#1C1616', .014); bound(s, w, 17, (.025, .025), 'leather#1C1616', .008); [horn(s, [w[17] + V(x * .010, 0, .006), w[17] + V(x * .020, sy * .018, .018), w[17] + V(x * .014, sy * .044, .024)], .010, 'ember', n=5, steps=2) for x in (-1, 1)]
    if string:
        for sy in (-1, 1): s.tube(V(0, sy * Y, Z - .004), V(0, 0, Z - .004), .0035, 'string', n=5)
    return s
_old = gear.bow
gear.bow = lambda b, k, string=True: bow_new(b, k, string) if k in TIP else _old(b, k, string)
gear.TIPS.update(TIP)

MAKE = {**{f'{n}{k}': f for n, all_ in dict(hide=(blue, red, black, hell), hood=(hood_blue, hood_red, hood_black, hood_hell)).items() for k, f in zip(TIP, all_)}, **{f'bow{k}{e}': weapon('bow', k, bool(e)) for k in TIP for e in ('', '_back')}, **{f'bow{k}_drawn': drawn(k) for k in TIP}}
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; return who, name, MAKE[name](b).save(f'{to}/gear/{name}/rider_{who}.glb')
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; who = sys.argv[2] if len(sys.argv) > 2 else 'mf'; only = sys.argv[3].split(',') if len(sys.argv) > 3 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain', 'bark'): paint.pictures(m)
    with Pool(2) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
