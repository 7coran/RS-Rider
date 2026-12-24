"""The first four tiers of magic, each in a shape of its own: python3 gear_magic_a.py OUT [m|f|mf] [names, by commas]

    robe10, hat10, staff10      Apprentice: somebody else's old robe, sleeves rolled up, patched; a hat gone limp; a stick with a crystal tied to it
    robe11, hat11, staff11      Wizard: blue and gold, a cape with a star, bell sleeves, a book at the belt, the tall hat with the wide brim
    robe12, hat12, staff12      Dark: torn black over red, bones and a skull, a crooked hood of a hat, a staff of two twisted roots
    robe13, hat13, staff13      Mystic: broad shoulders, a long panel ahead and behind, a mitre with a gem, a moon on a staff

A robe that lets somebody ride: trousers with wide legs of the same cloth, so that it looks like one robe on foot; a panel over each thigh that goes with it; tails behind that hang from the hips and
lie over the saddle. Ornaments are laid on by projection (Skin, ribbon, decal) and take the bones of the cloth under them, so they stay on it in every pose.
"""
import sys, os, math
import numpy as np
from gear import *
from looks_hats import hair
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from kit import tessellate_polygon

SIDES = (('L', -1), ('R', 1))
star = lambda r, n=5, deep=.42, a0=90: [(math.cos(a) * q, math.sin(a) * q) for a, q in zip(np.radians(a0 + np.arange(2 * n) * 180 / n), (r, r * deep) * n)]
disc = lambda r, n=14, sy=1.0: [(math.cos(a) * r, math.sin(a) * r * sy) for a in np.arange(n) * 2 * math.pi / n]
blend = lambda a, b, t: a * (1 - t) + b * t


# ---- things laid on cloth

class Skin:
    """a surface that others lie on: where it is near a point, which way it looks there, which bones hold it"""
    def __init__(self, at, tris, W, normals=None):
        self.at, self.W = np.asarray(at, float), np.asarray(W, float); tris = np.asarray(tris); self.tris = tris[np.linalg.norm(np.cross(self.at[tris[:, 1]] - self.at[tris[:, 0]], self.at[tris[:, 2]] - self.at[tris[:, 0]]), axis=1) > 1e-10]; self.N, self.axis = normals, None
        self.tree = BVHTree.FromPolygons([Vector(p) for p in self.at], [tuple(t) for t in self.tris.tolist()])
    @classmethod
    def of(cls, p): return cls(p.at, p.tris, p.W, p.normals())
    def __call__(self, P, lift=0.0):
        """the nearest points on it, lifted off; the normals; the weights"""
        P = np.asarray(P, float).reshape(-1, 3); Q, N, W = np.empty_like(P), np.empty_like(P), np.empty((len(P), 21))
        for i, p in enumerate(P):
            q, _, t, _ = self.tree.find_nearest(Vector(p)); q = np.array(q); t = self.tris[t]; d = 1 / (np.linalg.norm(self.at[t] - q, axis=1) + 1e-4); d /= d.sum(); N[i] = unit((self.N[t] * d[:, None]).sum(0)); W[i] = d @ self.W[t]; Q[i] = q
        return Q + N * np.broadcast_to(lift, len(P))[:, None], N, W
    def snap(self, P):
        """points given from afar, brought to it along z, or towards an upright axis if it has one (a hat's middle)"""
        P = np.array(P, float).reshape(-1, 3)
        for i, p in enumerate(P):
            q = self.tree.find_nearest(Vector(p))
            if q[3] < .035: continue
            to = V(0, 0, -np.sign(p[2])) if self.axis is None else unit((self.axis - p) * [1, 0, 1]); h = self.tree.ray_cast(Vector(p), Vector(to)); P[i] = np.array(h[0] if h[0] is not None else q[0])
        return P
    def clear(self, P, off):
        """points moved out until they are so far off it"""
        S = np.shape(P); P = np.array(P, float).reshape(-1, 3)
        for _ in range(2): Q, N, _ = self(P); deep = off - np.sum((P - Q) * N, 1); near = np.linalg.norm(P - Q, axis=1) < .07; P = P + N * (np.clip(deep, 0, .06) * near)[:, None]
        return P.reshape(S)
def facing_out(P, T, N):
    """each triangle turned to look along N, given for every corner"""
    T = np.array(T); f = np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]); wrong = np.sum(f * N[T].mean(1), 1) < 0; T[wrong] = T[wrong][:, ::-1]; return T
def one_way(P, T, N):
    """the same for a sheet whose triangles all run the same way already"""
    T = np.array(T); return T if np.sum(np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]) * N[T].mean(1)) > 0 else T[:, ::-1]
def ribbon(g, skin, way, wide, mat, lift=.002, high=.0035, closed=False, fine=.016, tint=1.0):
    """a strip along points near a surface; wide: one number, or one a point"""
    way = skin.snap(way); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(way, axis=0), axis=1))]; n = max(2, int(math.ceil(L[-1] / fine)) + 1); u = np.unique(np.r_[np.linspace(0, L[-1], n), L[1:-1]]) if len(way) < 9 else np.linspace(0, L[-1], n)
    wide = np.interp(u, L, np.broadcast_to(wide, len(way)) if np.ndim(wide) == 0 or len(wide) == len(way) else np.interp(L / L[-1], np.linspace(0, 1, len(wide)), wide)); way = np.stack([np.interp(u, L, way[:, k]) for k in range(3)], 1); C, N, W = skin(way); n = len(C); d = np.roll(C, -1, 0) - np.roll(C, 1, 0) if closed else np.gradient(C, axis=0); S = unit(np.cross(N, d))
    P = [C + S * (wide * k / 2)[:, None] for k in (-1, -.8, .8, 1)]; A = np.stack([skin(p)[0] + N * (lift + h) for p, h in zip(P, (-.004, high, high, -.004))], 1); m = 4; k = n if closed else n - 1; T = []
    for i in range(k):
        j = (i + 1) % n
        for q in range(3): T += [(i * m + q, i * m + q + 1, j * m + q + 1), (i * m + q, j * m + q + 1, j * m + q)]
    O = np.stack([N - S * 1.4, N, N, N + S * 1.4], 1).reshape(-1, 3); A = A.reshape(-1, 3); uv = np.stack([np.repeat(u, m), np.tile([0, .1, .9, 1], n) * np.repeat(wide, m)], 1); g.add(A, uv, facing_out(A, T, O), mat, tint, False, np.repeat(W, m, 0))
    if not closed:
        for e, s in ((0, -1), (n - 1, 1)): i = np.arange(4) + e * m; P = A[i]; g.add(P, P[:, :2], facing_out(P, [(0, 1, 2), (0, 2, 3)], np.broadcast_to(d[e] * s, (4, 3))), mat, tint, False, np.repeat(W[e:e + 1], 4, 0))
    return g
def decal(g, skin, poly, at, up, mat, lift=.002, high=.003, tint=1.0, rich=1, bulge=0.0):
    """a flat shape round its middle (0, 0), laid on a surface near a point; up: which way its y goes"""
    C, N, _ = skin(skin.snap([at])); z = N[0]; y = unit(np.array(up, float) - z * (np.array(up, float) @ z)); x = np.cross(y, z); p = np.array(poly, float)
    for _ in range(rich - 1): p = np.stack([p, (p + np.roll(p, -1, 0)) / 2], 1).reshape(-1, 2)
    n = len(p); flat = lambda q: C[0] + q[:, :1] * x + q[:, 1:] * y; rings = [(np.zeros((1, 2)), high + bulge), (p * .5, high + bulge * .75), (p * .90, high), (p, -.004)]; A, M, W = [], [], []
    for q, h in rings: a, nn, w = skin(flat(q)); A.append(a + z * (lift + h)); M.append(nn if h != -.004 else nn * .3 + unit(q @ np.stack([x, y]))); W.append(w)
    T = [(0, 1 + j, 1 + (j + 1) % n) for j in range(n)]
    for r in (0, 1):
        for j in range(n): a, b_ = 1 + r * n + j, 1 + r * n + (j + 1) % n; T += [(a, b_, b_ + n), (a, b_ + n, a + n)]
    A = np.concatenate(A); g.add(A, np.concatenate([r[0] for r in rings]), facing_out(A, T, np.concatenate(M)), mat, tint, False, np.concatenate(W)); return g
def stitches(g, skin, way, mat='string', long=.010, gap=.008, wide=.0032, lift=.004, across=0.0):
    """a row of them along a line; across: lying over the line instead, this long"""
    way = skin.snap(way); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(way, axis=0), axis=1))]; at = lambda u: np.array([np.interp(u, L, way[:, k]) for k in range(3)])
    for u in np.arange(gap / 2, L[-1] - long * .5, long + gap):
        a, e = at(u), at(min(L[-1], u + long))
        if across: d = unit(e - a); n = skin([a])[1][0]; s = unit(np.cross(n, d)) * across / 2; a, e = a - s, a + s
        ribbon(g, skin, [a, e], wide, mat, lift, .002, fine=1)
def patch(g, skin, at, up, w, h, mat, lean=0, thread='string', lift=.002, seed=0):
    """a mend: a piece of other cloth, sewn on by somebody in a hurry"""
    r = np.random.default_rng(seed); p = np.array([(-w, -h), (0, -h * 1.06), (w, -h * .94), (w * 1.05, 0), (w, h), (0, h * 1.05), (-w * .96, h * .95), (-w * 1.03, 0)]) / 2 * (1 + .05 * r.normal(size=(8, 1))); a = math.radians(lean); p = p @ np.array([[math.cos(a), math.sin(a)], [-math.sin(a), math.cos(a)]]); decal(g, skin, p, at, up, mat, lift, .0035, rich=2)
    C, N, _ = skin(skin.snap([at])); z = N[0]; y = unit(np.array(up, float) - z * (np.array(up, float) @ z)); x = np.cross(y, z); q = np.r_[p, p[:1]] * .93; stitches(g, skin, C[0] + q[:, :1] * x + q[:, 1:] * y, thread, .004, .014, .0034, lift + .003, across=.017)


# ---- cloth

def sheet(g, R, W, mat, trim=None, low=1, high=0, sides=0, thick=.0045, lining=None, closed=False, out=None, tint=None, pick=None):
    """cloth from rows of points, with a back of its own. low, high, sides: how many rows and columns along those edges are trim; closed: the last column is the first again; pick: a material for each face (row, column) or None; out: a point it looks away from. Returns it as a Skin"""
    R = np.array(R, float); n, m = R.shape[:2]; W = np.asarray(W, float); W = np.broadcast_to(W if W.ndim == 3 else W[:, None], (n, m, 21)); gx = np.gradient(R, axis=0); gy = np.gradient(R, axis=1)
    if closed: gy[:, 0] = gy[:, -1] = (R[:, 1] - R[:, -2]) / 2
    N = unit(np.cross(gx, gy)); c = R.reshape(-1, 3).mean(0) if out is None else np.asarray(out, float); N = N * np.sign(np.sum(N * (R - c) * [1, .2, 1]) or 1); P, Q, w = R.reshape(-1, 3), N.reshape(-1, 3), W.reshape(-1, 21)
    uv = np.stack(np.broadcast_arrays(np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).max(0))][None], np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))][:, None]), -1).reshape(-1, 2); t = np.ones(n * m) if tint is None else np.broadcast_to(tint, (n, m)).ravel(); kinds = {}
    for i in range(n - 1):
        for j in range(m - 1):
            k = pick(i, j) if pick else None; k = k or (trim if trim and (i >= n - 1 - low or i < high or (sides and (j < sides or j >= m - 1 - sides))) else mat); a = i * m + j; kinds.setdefault(k, []).extend([(a, a + 1, a + m + 1), (a, a + m + 1, a + m)])
    every = np.concatenate(list(kinds.values())); g0 = g.g
    for k, T in kinds.items(): g.add(P + Q * thick / 2, uv, one_way(P, T, Q), k, t[:, None] * np.ones(3), False, w); g.g = g0
    g.g = g0 + 1
    if lining: g.add(P - Q * thick / 2, uv, one_way(P, every, -Q), lining, .8, False, w)
    else:
        for k, T in kinds.items(): g.add(P - Q * thick / 2, uv, one_way(P, T, -Q), k, t[:, None] * np.ones(3) * .72, False, w); g.g = g0 + 1
    g.g = g0 + 2; I = np.arange(n * m).reshape(n, m); inner = {0: R[1], n - 1: R[n - 2]}
    I_ = I[1]
    for ids, within in [(I[-1], I[-2]), (I[0], I_)] + ([] if closed else [(I[:, 0], I[:, 1]), (I[:, -1], I[:, -2])]):
        k = len(ids); A = np.concatenate([P[ids] + Q[ids] * thick / 2, P[ids] - Q[ids] * thick / 2]); O = unit(P[ids] - P[within]); T = [x for i in range(k - 1) for x in ((i, i + 1, k + i + 1), (i, k + i + 1, k + i))]; g.add(A, np.stack([np.tile(np.arange(k) * .01, 2), np.repeat([0, thick], k)], 1), one_way(A, T, np.concatenate([O, O])), mat if within is I_ and not high else trim or mat, 1.0, False, np.concatenate([w[ids]] * 2))
    return Skin(P + Q * thick / 2, one_way(P, every, Q), w, Q)
def tunic(g, b, low, reach, mat, push=.010, folds=.0025, seed=6, waist=0.0, neck=0.0, relax=14):
    """the upper body with the sleeves' beginning in one piece, down to a height and out to a share of the upper arm: no joint can open"""
    x, y, z = b.at.T; J = b.joints; t, _ = limb(b, 'UpperArm'); arm = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R'); nk = J[3][1]
    collar = nk - neck - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > nk + .035, nk - y, collar)
    p = b.cut(np.where(arm > .3, .2, y - low), collar, np.where(arm > .3, reach - t, .2)); p.relax(6, .5); p.relax(relax, .5); Y = p.at[:, 1]; w0 = J[0][1] + .062; a = np.arctan2(p.at[:, 0], p.at[:, 2]); near = np.exp(-((Y - w0) / .055) ** 2) * (p.of(arm) < .3)
    p.push(push + folds * scatter(p.at / [1, .5, 1], seed, .09) + near * (.0022 * np.sin(a * 17) - waist)); outside(b, p, push * .7 + .001);
    # under the arms it folds over itself: drawn smooth until it doesn't
    ref = b.shown[2][b.shown[0].query(p.at)[1]]
    for _ in range(12):
        T = p.tris; n = np.cross(p.at[T[:, 1]] - p.at[T[:, 0]], p.at[T[:, 2]] - p.at[T[:, 0]]); wrong = np.sum(-n * ref[T].mean(1), 1) < -1e-9; bad = np.zeros(len(p.at), bool); bad[T[wrong]] = True
        if not bad.any(): break
        for _ in range(2): bad[p.quads[bad[p.quads].any(1)]] = True
        p.relax(4, .5, ~bad)
    q = Piece(p.at, p.quads, p.uv, p.W); g.fit(q, mat); return Skin.of(q)
def neckline(b, off=.010, down=.0, n=33):
    """a ring round the root of the neck, from ahead round by the right"""
    J = b.joints; c = V(0, J[3][1] - down, J[3][2]); near = skin(b) & (np.abs(b.at[:, 1] - J[3][1] - .01) < .015) & (b.weight('Neck', 'Head', 'Chest') > .5); P = b.at[near] - c; out = []
    for a in np.radians(np.linspace(0, 360, n)): d = V(math.sin(a), 0, math.cos(a)); out.append(c + d * (np.percentile(P @ d, 97) + off) + V(0, .014 - .030 * d[2], 0))
    return np.array(out)
def sleeve_line(b, s):
    a, e, h = b.joints[B['UpperArm.' + s]], b.joints[B['LowerArm.' + s]], b.joints[B['Hand.' + s]]; return a, e, h
def bell(b, s, stations, droop, n=25, folds=5, soft=.18, over=None):
    """rows of a sleeve: stations (place, radius), the place 0 at the shoulder, 1 at the elbow, 2 at the wrist; what is wide falls to the back of the arm, which is below when the hands are on the bars"""
    a, e, h = sleeve_line(b, s); R, W = [], []; d0, d1 = unit(e - a), unit(h - e)
    for u, r in stations:
        c = a + (e - a) * u if u < 1 else e + (h - e) * (u - 1); k = smooth(1 - soft, 1 + soft, u); d = unit(d0 * (1 - k) + d1 * k); back = V(0, -.55, -.85); back = unit(back - d * (back @ d)); side = np.cross(d, back); lean = max(0, r - .040); fall = droop * max(0, u - 1) ** 2; row = []
        for q in np.linspace(0, 2 * math.pi, n): x = math.cos(q); row.append(c + (back * x + side * math.sin(q)) * r * (1 + .06 * math.sin(q * folds) * min(1, lean / .02)) + back * lean * .75 + d * fall * (.5 + .5 * x))
        R.append(row); f = smooth(1 - soft * 1.2, 1 + soft * 1.2, u); W.append(on('UpperArm.' + s, 1 - f) + on('LowerArm.' + s, f))
    R = np.array(R)
    if over is not None:             # over whatever is worn below it, and over the arm
        if not hasattr(b, 'bare'): skin(b); b.bare = Skin.of(b.piece(b.own))
        R = over.clear(b.bare.clear(R, .012), .006); R[:, -1] = R[:, 0]
    return R, np.array(W)
def legs(b, s, stations, n=29, folds=7, deep=.0035, turned=0.0):
    """rows of a wide leg: stations (place, how far off the leg), 0 at the hip, 1 at the knee, 2 at the ankle"""
    sx = -1 if s == 'L' else 1; a, k_, f_ = b.joints[B['UpperLeg.' + s]], b.joints[B['LowerLeg.' + s]], b.joints[B['Foot.' + s]]; own = skin(b) & (b.weight('UpperLeg.' + s, 'LowerLeg.' + s, 'Foot.' + s, 'Hips') > .6) & (b.at[:, 0] * sx > .004); P = b.at[own]; R, W = [], []
    for u, off in stations:
        c = a + (k_ - a) * u if u < 1 else k_ + (f_ - k_) * (u - 1); near = np.abs(P[:, 1] - c[1]) < .022; Q = P[near]; m = Q.mean(0); m[1] = c[1]; row = []
        for q in np.linspace(0, 2 * math.pi, n): d = V(math.sin(q), 0, math.cos(q)); r = ((Q - m) @ d).max() + off * (1 - .62 * max(0, -d[0] * sx)) + deep * math.sin(q * folds + u * 1.2 + turned) * min(1, off / .015); p = m + d * r; p[0] = sx * max(.0035, p[0] * sx); row.append(p)
        R.append(row); f = smooth(.80, 1.20, u); up = .25 * smooth(.35, .05, u); W.append((on('UpperLeg.' + s, 1 - f) + on('LowerLeg.' + s, f)) * (1 - up) + on('Hips', up))
    return np.array(R), np.array(W)
def skirt(b, body, a0, a1, m, ys, out, kind, pleats=0, deep=.004, back=0.0, spread=.10, own=None, y0=.050):
    """rows of a hanging panel between two angles round the hips (degrees, 0 ahead, on the right): ys: how far each row lies below the belt; out: how far it stands off, at the top and below.
    kind 'thigh' goes with the leg on its side, down to the shin; 'tail' hangs from the hips; 'both' lies over both thighs"""
    J = b.joints; hip = J[0][1]; A = np.linspace(a0, a1, m); R, W = [], []; long = max(ys); knee = J[B['LowerLeg.L']][1]
    for y in ys:
        t = y / long; yy = hip + y0 - y; ring = round_at(b, max(yy, hip - .06), blend(out[0], out[1], t), 72); row, w = [], []
        for a in A:
            i = (a / 5) % 72; f = i - int(i); p = ring[int(i)] * (1 - f) + ring[(int(i) + 1) % 72] * f; r = V(math.sin(math.radians(a)), 0, math.cos(math.radians(a))); p = p * [1 + spread * t, 0, 1] + V(0, yy, -back * t * t) + r * deep * math.sin(a * math.pi / 180 * pleats) * min(1, t * 2.5)
            row.append(p); s = 'L' if (a % 360) > 180 else 'R'
            if kind == 'tail': f = (.22 + .26 * smooth(140, 92, 180 - abs(a % 360 - 180))) * t; w.append(on('Hips', 1 - f) + on('UpperLeg.' + s, f))
            elif kind == 'both': f = .95 * smooth(-.05, .55, y / .20); r_ = float(np.clip(.5 + p[0] / .16, 0, 1)); w.append(on('Hips', 1 - f) + on('UpperLeg.R', f * r_) + on('UpperLeg.L', f * (1 - r_)))
            else: f = .97 * smooth(-.06, .5, y / .20); q = smooth(knee + .075, knee - .075, yy); w.append(on('Hips', 1 - f) + on('UpperLeg.' + s, f * (1 - q)) + on('LowerLeg.' + s, f * q))
        R.append(row); W.append(w)
    R = np.array(R); return (body.clear(R, .007) if body else R), np.array(W)
def capelet(b, body, low, drop, off=.012, m=73, rows=6, flare=.030, neck=.016, start=0.0, wide=None):
    """cloth from the neck over both shoulders. low: how far below the neck's root it reaches ahead, at the sides and behind; drop(a): a little more, by the angle (radians, 0 ahead). Closed round the body; it is held by what lies under it"""
    J = b.joints; ring = neckline(b, neck, .002, m); sh = abs(J[B['UpperArm.L']][0]); R = []
    A = np.linspace(0, 2 * math.pi, m); c0 = V(0, J[3][1], J[3][2]); front, side, behind = low; wide = wide or sh * 1.02 + .060
    for t in np.linspace(start, 1, rows):
        row = []
        for a, p0 in zip(A, ring):
            d = V(math.sin(a), 0, math.cos(a)); u = abs(d[0]) ** 1.5; z_ = front if d[2] > 0 else behind; down = z_ * (1 - u) + side * u + drop(a); w = abs(d[0]) * wide * (1 + 0 * t); dep = (.130 if d[2] > 0 else .110) + flare * .6; q = V(np.sign(d[0]) * w, 0, d[2] * dep)
            f = t ** .85; row.append(V(p0[0] * (1 - f) + q[0] * f, blend(p0[1], J[3][1] - down, .35 * t + .65 * t * t), p0[2] * (1 - f) + (q[2] + J[3][2]) * f))
        R.append(row)
    R = np.array(R)
    for _ in range(3): R[1:] = body.clear(R[1:], off); s = R.copy(); s[1:-1] = (R[:-2] + R[2:] + 2 * R[1:-1]) / 4; q = s[1:, :-1]; q = (np.roll(q, 1, 1) + np.roll(q, -1, 1) + 2 * q) / 4; s[1:, :-1] = q; s[:, -1] = s[:, 0]; R = s
    R[1:] = body.clear(R[1:], off); W = body(R.reshape(-1, 3))[2].reshape(rows, m, 21)
    for _ in range(4): q = W[:, :-1]; q = (np.roll(q, 1, 1) + np.roll(q, -1, 1) + 2 * q) / 4; W[:, :-1] = q; W[:, -1] = W[:, 0]
    # what hangs over the upper arm goes halfway with it
    return R, W
def torn(R, deep, seed, closed=False):
    """a hem in rags: a few long ends and notches between them, no two alike; the last rows are pulled along the cloth"""
    r = np.random.default_rng(seed); m = R.shape[1]; at, i = [0], 0
    while i < m - 1: i = min(m - 1, i + int(r.integers(1, 4))); at.append(i)
    v = [(r.uniform(.35, 1.0) if k % 2 else -r.uniform(.3, 1.1)) for k in range(len(at))]
    if closed: v[-1] = v[0]
    k = np.interp(np.arange(m), at, v); d = R[-1] - R[-2]; d = d / np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9); R = R.copy(); R[-1] += d * (deep * k)[:, None]; R[-2] += d * (deep * .35 * k)[:, None]
    if closed: R[:, -1] = R[:, 0]
    return R
def girded(g, S, first=None):
    """what was just put round the waist goes wherever the cloth under it goes: from piece number first on"""
    new = range(len(g.at) - 1 if first is None else first, len(g.at)); P = np.concatenate([g.at[i] for i in new]); Q, N, W = S(P); far = np.sum((P - Q) * N, 1); k = np.round(np.degrees(np.arctan2(P[:, 0], P[:, 2] - S.at[:, 2].mean())) / 10).astype(int) % 36
    # and is drawn tight to it: the hollow of the back is left by a hoop
    gap = np.array([np.clip(far[k == q].min() - .002, 0, .05) if (k == q).any() else 0 for q in range(36)]); gap = (np.roll(gap, 1) + 2 * gap + np.roll(gap, -1)) / 4 if first is not None or len(P) > 200 else gap * 0; P = P - N * gap[k][:, None]; n = 0
    for i in new: m = len(g.at[i]); g.at[i] = P[n:n + m]; g.w[i] = W[n:n + m]; n += m
def trousers(g, b, low, mat, tint=1.0, push=.0065, folds=.0022):
    x, y, z = b.at.T; hip = b.joints[0][1]; t, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), low - t, hip + .06 - y); q.relax(12, .5); q.push(push + folds * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, push * .9); g.fit(q, mat, None, tint); return Skin.of(q)
def toes(g, b, mat, long=.030, rise=.028, tip=None):
    """the shoes run out into a curl"""
    for s, sx in SIDES:
        a, t = b.joints[B['Foot.' + s]], b.joints[B['Toe.' + s]]; d = unit((t - a) * [1, 0, 1]); foot = b.at[(b.weight('Toe.' + s, 'Foot.' + s) > .5) & (b.at[:, 1] < .08)]; e = a * [1, 0, 1] + d * ((foot - a) @ d).max(); g.hang('Toe.' + s); w = curve([e - d * .028 + UP * .020, e + d * .006 + UP * .019, e + d * long * .7 + UP * (.022 + rise * .25), e + d * long + UP * (.022 + rise)], 4); g.sweep(w, ROUND(10), [(.052, .036), (.040, .032), (.020, .018), (.006, .006)], mat, side=np.cross(UP, d))
        if tip: g.ball(w[-1], .009, tip, n=8)
def shaft(g, b, a, z, mat, trim, push=.010, flare=(.006, 0), rim=.003, wide=.010): return g.fit(sleeve(b, 'LowerLeg', a, z, push, 12, rim, wide, flare), mat, trim)
def strap(g, b, bone, f, off, wide, mat): g.hang(bone); ringed(g, b, bone, f, off, wide, mat)
def skull(q, r, bone='bone', eyes='soot', jaw=True):
    """a small skull that looks along z, its middle at 0; r: half its width"""
    q.ball((0, r * .25, -r * .1), (r, r * .98, r * 1.05), bone, n=14); q.ball((0, -r * .45, r * .35), (r * .66, r * .55, r * .62), bone, n=10); [q.ball((s * r * .42, r * .02, r * .80), (r * .30, r * .32, r * .20), eyes, n=8) for s in (-1, 1)]; q.ball((0, -r * .32, r * .93), (r * .12, r * .20, r * .10), 'soot', n=6)
    for s in (-1, 1): q.sweep([(s * r * .14, r * .34, r * .93), (s * r * .50, r * .46, r * .80), (s * r * .80, r * .30, r * .50)], ROUND(6), [r * .20, r * .26, r * .14], bone, side=None); q.ball((s * r * .68, -r * .28, r * .45), (r * .24, r * .16, r * .30), bone, n=8)
    if jaw: [q.box((r * .17, r * .30, r * .14), (x * r * .20, -r * .86, r * .82 - abs(x) * r * .07), bone, bevel=r * .03) for x in (-1.5, -.5, .5, 1.5)]
    return q


# ---- robes

def apprentice(b):
    """his master's old one: too wide, too long, mended"""
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'cloth#D9CFB8', push=.004, gap=(.25, hip + .03)); brown, moss, sand = 'cloth#7A5A3A', 'cloth#6B7A4A', 'cloth#B99A63'
    S = tunic(g, b, hip + .02, .95, 'robe', .021, .0062, 3, .006, neck=.016, relax=22)
    # a collar that has lost its shape, laid over at one side, and a slit with a lace
    ring = neckline(b, .017, .014, 41); d = unit((ring - ring.mean(0)) * [1, 0, 1]); a = np.linspace(0, 2 * math.pi, 41); roll = [ring + UP * -.004, ring + UP * .016 + d * .004, ring + UP * .020 + d * .016, ring + d * (.032 + .006 * np.sin(a * 5 + 1))[:, None] + UP * .006, ring + d * (.050 + .010 * np.sin(a * 3 + 2))[:, None] - UP * (.022 + .008 * np.sin(a * 4))[:, None]]; roll = np.array(roll); roll[2:] = S.clear(roll[2:], .008); sheet(g, roll, S(roll.reshape(-1, 3))[2].reshape(5, 41, 21), 'robe', 'robe', tint=.86)
    front = lambda y, x=0: V(x, y, .30); ribbon(g, S, [front(J[3][1] - .035), front(chest + .10)], .008, 'under', .001, .002)
    for i in range(3): y = J[3][1] - .058 - i * .030; ribbon(g, S, [front(y, -.018), front(y - .016, .018)], .005, 'rope', .002, .004); ribbon(g, S, [front(y, .018), front(y - .016, -.018)], .005, 'rope', .003, .004)
    # sleeves rolled up over the elbow in two thick turns
    for s, sx in SIDES:
        R, W = bell(b, s, [(.50, .062), (.72, .070), (.92, .073), (1.08, .072), (1.28, .068)], 0, 25, 4, over=S); sheet(g, R, W, 'robe', closed=True)
        R, W = bell(b, s, [(1.20, .068), (1.18, .078), (1.23, .085), (1.33, .084), (1.39, .076), (1.39, .064), (1.33, .052)], 0, 25, 3); sheet(g, R, W, 'robe', tint=.82, closed=True, out=(J[B['LowerArm.' + s]] * .72 + J[B['Hand.' + s]] * .28)); R, W = bell(b, s, [(1.36, .072), (1.35, .077), (1.40, .081), (1.48, .078), (1.52, .069), (1.51, .056), (1.45, .044)], 0, 25, 4); sheet(g, R, W, sand if s == 'R' else 'robe', tint=1 if s == 'R' else .92, closed=True, out=(J[B['LowerArm.' + s]] * .57 + J[B['Hand.' + s]] * .43))
        strap(g, b, 'LowerArm.' + s, .84, .006, .013, 'dark_leather')
    pants = trousers(g, b, .72, brown, .9, .008, .004)
    # the skirt: one wide thing with an uneven hem, slit for the saddle by himself
    ys = [0, .03, .07, .12, .17, .22, .275, .325, .350]
    for s, sx in SIDES:
        R, W = skirt(b, S, 1 * sx, 86 * sx, 17, [y * 1.16 for y in ys], (.018, .068), 'thigh', 13, .0085); a = np.linspace(0, 1, 17); R[-3:, :, 1] += (.014 * np.sin(a * 7 + sx) + .012 * sx * a)[None] * np.array([.4, .8, 1])[:, None]; F = sheet(g, R, W, 'robe', 'robe', tint=np.r_[np.ones(7), .78, .78][:, None]); stitches(g, F, R[-3], 'string', .012, .010)
        R, W = skirt(b, S, 90 * sx, 179 * sx, 17, [y * 1.09 for y in ys], (.018, .078), 'tail', 13, .0085, .045); R[-3:, :, 1] += (.016 * np.sin(a * 6 + 2 * sx) - .010 * sx * a)[None] * np.array([.4, .8, 1])[:, None]; T = sheet(g, R, W, 'robe', 'robe', tint=np.r_[np.ones(7), .78, .78][:, None]); stitches(g, T, R[-3], 'string', .012, .010)
        if s == 'R': patch(g, T, R[5, 8], UP, .085, .095, moss, 8, seed=2); patch(g, F, R[4, 3] * [1, 1, -1], UP, .06, .06, sand, -12, seed=5)
        else: patch(g, T, R[3, 6], UP, .062, .058, sand, -14, seed=4); ribbon(g, T, [R[5, 11], R[6, 12], R[7, 11]], [.002, .010, .003], 'under', .002, .001); stitches(g, T, [R[5, 11], R[6, 12], R[7, 11]], 'string', .004, .014, .0036, .005, .024)
    # mends: a big one between the shoulders, an elbow, a knee
    zb = lambda y, x: V(x, y, -.25); patch(g, S, zb(chest + .050, .058), UP, .098, .108, brown, 10, seed=1); patch(g, S, zb(chest - .030, -.070), UP, .060, .055, sand, -12, seed=3); ribbon(g, S, [zb(chest + .18, -.035), zb(chest + .11, -.052), zb(chest + .06, -.046)], .003, 'under', .002, .001); stitches(g, S, [zb(chest + .18, -.035), zb(chest + .11, -.052), zb(chest + .06, -.046)], 'string', .004, .013, .0036, .004, .022)
    a_, e_, _ = sleeve_line(b, 'L'); patch(g, S, a_ + (e_ - a_) * .45 + V(-.08, .06, -.05), UP, .056, .062, moss, 6, seed=7); k_ = J[B['LowerLeg.L']]; patch(g, pants, k_ + V(0, -.01, .12), UP, .062, .070, moss, -8, thread='string', seed=8)
    # rope twice round, a knot, two ends of unlike length; a pouch and a rolled spell
    w = W_ = W_belt = on('Hips', .6) + on('Spine', .4); g.hang(w)
    for y, k in ((hip + .062, .023), (hip + .046, .026)): at = round_at(b, y, k, 40); at[:, 1] += .005 * np.sin(np.arange(40) * .5 + y * 90); g.sweep(at, ROUND(8), .017, 'rope', side=None, closed=True); girded(g, S)
    q = round_at(b, hip + .054, .036, 72)[3]; g.ball(q, (.019, .017, .014), 'rope', n=10); g.hang(on('Hips', .4) + on('UpperLeg.R', .6))
    for dx, L in ((-.008, .115), (.014, .165)): v = curve([q, q + V(dx * .8, -L * .3, .016), q + V(dx * 1.4, -L * .75, .014), q + V(dx * 1.6, -L, .012)], 4); g.sweep(v, ROUND(7), .012, 'rope', side=None); g.ball(v[-1], (.011, .013, .011), 'rope', n=8); g.sweep([v[-1], v[-1] - UP * .026], ROUND(6), [.012, .020], 'rope', side=None)
    q = round_at(b, hip + .030, .040, 72)[-16 % 72]; g.hang(on('Hips', .7) + on('UpperLeg.L', .3)); g.sweep(curve([q + UP * .034, q + UP * .018, q - UP * .006, q - UP * .034, q - UP * .046], 4), ROUND(12), [.030, .020, .046, .058, .030], 'leather', side=(0, 0, 1)); g.sweep([q + UP * .020 + V(math.sin(a), 0, math.cos(a)) * .013 for a in np.arange(10) * math.pi / 5], ROUND(5), .006, 'rope', side=None, closed=True)
    q = round_at(b, hip + .036, .040, 72)[20]; g.hang(on('Hips', .75) + on('UpperLeg.R', .25)); d = unit(V(.1, .42, -.9)); g.tube(q - d * .075, q + d * .075, .034, 'paper', n=12); [g.lathe([(.0168, -.006), (.0178, 0), (.0168, .006)], q + d * k, d, 12, 'red_cloth') for k in (-.02, .02)]; [g.lathe([(.017, 0), (.010, .0015), (.006, -.004), (0, -.004)], q + d * k, d * np.sign(k), 12, 'paper', tint=.8) for k in (-.075, .075)]
    gloves(g, b, 'leather', .002); boots(g, b, 'leather'); g.fit(sleeve(b, 'LowerLeg', .62, .93, .0105, 12, .004, .012, (.004, 0)), 'leather', 'dark_leather'); [strap(g, b, 'LowerLeg.' + s, .78, .014, .012, 'dark_leather') for s in 'LR']; return g

def wizard(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'under', push=.004, gap=(.18, hip + .03)); S = tunic(g, b, hip + .02, .74, 'robe', .012, .0030, 6, .004); at = lambda y, x=0: V(x, y, .30)
    trousers(g, b, .5, 'robe', .7)
    # gold down the front, three knots of it
    for s in (-1, 1): ribbon(g, S, [at(y, s * .016) for y in np.linspace(J[3][1] - .02, hip + .075, 9)], .015, 'robe_trim')
    # bell sleeves
    for s, sx in SIDES:
        R, W = bell(b, s, [(.48, .051), (.62, .056), (.80, .057), (1.0, .056), (1.2, .064), (1.42, .078), (1.62, .092), (1.76, .100), (1.80, .102), (1.85, .105)], .055, 29, 5, over=S); F = sheet(g, R, W, 'robe', 'robe_trim', 2, thick=.005, lining='cloth#1B1D33', closed=True); ribbon(g, F, R[-4], .007, 'robe_trim', closed=False)
        for q in (10, 15, 20): decal(g, F, star(.013), (R[5, q] + R[6, q]) / 2, R[4, q] - R[5, q], 'gold')
        R, W = legs(b, s, [(.18, .010), (.45, .024), (.75, .042), (1.0, .056), (1.25, .066), (1.5, .076), (1.70, .082), (1.77, .084)], 31, 8, .006); sheet(g, R, W, 'robe', 'robe_trim', 1, tint=.86, closed=True)
    ys = [0, .03, .07, .115, .165, .215, .265, .31, .352, .372, .398]
    for s, sx in SIDES:
        R, W = skirt(b, S, 3 * sx, 84 * sx, 15, [0, .03, .07, .115, .165, .22, .28, .34, .40, .46, .505, .530, .56], (.015, .078), 'thigh', 9, .005, spread=.04); F = sheet(g, R, W, 'robe', 'robe_trim', 2, 0, 1, .005)
        ribbon(g, F, R[-4][1:-1], .006, 'robe_trim')
        for q, i, n_ in ((3, 8, .017), (7, 7, .011), (11, 8, .017), (6, 5, .010)): decal(g, F, star(n_, 5 if n_ > .012 else 4, .42), R[i, q], UP, 'gold')
        R, W = skirt(b, S, 88 * sx, 178.5 * sx, 17, [y * .99 for y in ys], (.015, .070), 'tail', 11, .005, .055); T = sheet(g, R, W, 'robe', 'robe_trim', 2, 0, 1, .005); ribbon(g, T, R[-4][1:-1], .006, 'robe_trim')
        for q, i, r in ((3, 7, .017), (8, 6, .020), (13, 7, .017), (6, 4, .011), (11, 3, .013), (14, 5, .010)): decal(g, T, star(r, 5 if r > .012 else 4, .42), R[i, q], UP, 'gold')
    # the cape round the shoulders: gold hem in points, on its back the star with a moon round it
    drop = lambda a: .012 * math.cos(a * 8) + (.028 * math.exp(-((abs(a) - math.pi) / .5) ** 2)); R, W = capelet(b, S, (.135, .150, .165), drop, .013, 73, 9); d = R[-1] - R[-2]; R[-2] = R[-1] - d * .5; R[-3] = R[-1] - unit(d) * .024; C = sheet(g, R, W, 'robe', 'robe_trim', 2, closed=True, thick=.005, out=V(0, chest, 0)); mid = V(0, J[3][1] - .105, -.25)
    ribbon(g, C, R[-4], .005, 'robe_trim', .0015, .002, closed=False); decal(g, C, star(.034), mid - UP * .002, UP, 'gold', .003, .004, rich=2, bulge=.003); q = np.radians(np.linspace(215, 505, 19)); ribbon(g, C, [mid + V(math.cos(a) * .050 , math.sin(a) * .050, 0) for a in q], [.002, .009, .013, .015, .013, .009, .002], 'gold', .002, .003, fine=.010)
    for x, y, r in ((-.095, -.075, .013), (.095, -.075, .013), (-.10, -.125, .010), (.10, -.125, .010)): decal(g, C, star(r, 4, .36), V(x, J[3][1] + y, -.25), UP, 'gold')
    # a standing collar with a clasp
    ring = neckline(b, .012, .008, 41); d = unit((ring - ring.mean(0)) * [1, 0, 1]); a = np.linspace(0, 2 * math.pi, 41); h = .020 + .022 * (.5 - .5 * np.cos(a)); K = np.array([ring - UP * .010, ring + d * .002 + UP * (h * .5)[:, None], ring + d * .006 + UP * (h * .8)[:, None], ring + d * .010 + UP * h[:, None]]); sheet(g, K, np.array([on('Chest', 1 - f) + on('Neck', f) for f in (.1, .3, .45, .5)]), 'robe', 'robe_trim', 1, closed=True)
    q = C([at(J[3][1] - .040)], .004)[0][0]; g.hang('Chest'); g.lathe([(0, -.004), (.024, -.004), (.027, 0), (.024, .005), (.017, .007)], q, V(0, .25, 1), 18, 'gold'); g.ball(q + V(0, .001, .006), (.015, .015, .009), 'jewel', n=12)
    # belt, buckle, and the book on its chain
    w = on('Hips', .6) + on('Spine', .4); n0 = len(g.at); band(g, b, hip + .058, .042, .021, 'leather', .009, w=w); [band(g, b, hip + .058 + y, .007, .023, 'gold', .010, w=w) for y in (-.020, .020)]; girded(g, S, n0); g.hang(w); buckle(g, b, hip + .058, .029, 'gold', (.054, .050))
    q = round_at(b, hip - .012, .050, 72)[19]; g.hang(on('Hips', .72) + on('UpperLeg.R', .28)); M = basis(V(1, 0, .12)) @ turn((0, 0, 1), -7); K = Shape(); K.box((.082, .104, .007), (0, 0, .016), 'cloth#7A2A22', bevel=.003); K.box((.082, .104, .007), (0, 0, -.016), 'cloth#7A2A22', bevel=.003); K.box((.074, .096, .026), (-.002, 0, 0), 'paper', bevel=.002); K.sweep([(.041, -.052, 0), (.041, .052, 0)], ROUND(10), (.016, .040), 'cloth#7A2A22', side=(1, 0, 0)); K.box((.090, .014, .044), (0, .0, 0), 'dark_leather', bevel=.003); K.plate(star(.017), .004, 'gold', at=(0, .0, .0235), bevel=.001)
    for x in (-1, 1):
        for y in (-1, 1): K.box((.018, .018, .042), (x * .034, y * .045, 0), 'gold', bevel=.003)
    g.put(K, M, q)
    for x in (-1, 1): p = q + M @ V(x * .026, .052, 0); g.sweep(curve([p, p + V(-.006, .022, 0), round_at(b, hip + .046, .032, 72)[19 - 2 * x]], 3), ROUND(6), .006, 'gold', side=None)
    q = round_at(b, hip + .040, .036, 72)[-15 % 72]; g.hang(on('Hips', .7) + on('UpperLeg.L', .3)); g.lathe([(0, -.040), (.017, -.036), (.021, -.020), (.017, -.004), (.008, .004), (.008, .014), (.010, .016)], q - UP * .010, UP, 12, 'jewel'); g.lathe([(.008, .014), (.007, .028), (0, .030)], q - UP * .012, UP, 8, 'cut_wood')
    gloves(g, b, 'leather', .002, 'gold'); boots(g, b, 'leather'); toes(g, b, 'leather', .034, .030, 'gold'); shaft(g, b, .40, .92, 'leather', 'robe_trim'); return g

def dark(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'under', push=.004, gap=(.12, hip + .03)); S = tunic(g, b, hip + .02, .72, 'robe', .011, .0030, 9, .005); at = lambda y, x=0: V(x, y, .30); trousers(g, b, .62, 'cloth#2A1E22', 1.0, .008, .0035); red, rag = 'robe_trim', 'cloth#241F26'
    # crossed bands over the chest, sewn with red
    for s in (-1, 1): ribbon(g, S, [at(chest + .16, s * .085), at(chest + .06, s * .020), at(hip + .085, -s * .055)], .026, 'dark_leather', .002, .005); ribbon(g, S, [at(chest + .16, s * .085), at(chest + .06, s * .020), at(hip + .085, -s * .055)], .006, red, .007, .002)
    # sleeves torn at the end, red inside, thongs round the forearm
    for i, (s, sx) in enumerate(SIDES):
        R, W = bell(b, s, [(.45, .049), (.60, .054), (.78, .054), (1.0, .055), (1.2, .060), (1.42, .076), (1.62, .092), (1.76, .101), (1.86, .107)], .060, 31, 6, over=S); R = torn(R, .046, 11 + i, True); F = sheet(g, R, W, 'robe', None, thick=.004, lining=red, closed=True); ribbon(g, F, R[4], .010, red); ribbon(g, F, R[4] * .5 + R[3] * .5, .005, red)
        for f in (.30, .45, .60): strap(g, b, 'LowerLeg.' + s, f, .012, .011, 'dark_leather')
        k_ = J[B['LowerLeg.' + s]]; g.hang(on('UpperLeg.' + s, .5) + on('LowerLeg.' + s, .5)); K = skull(Shape(), .030, jaw=False); g.put(K, basis(V(sx * .15, .05, 1)), V(k_[0] + sx * .004, k_[1] + .004, k_[2] + .058)); strap(g, b, 'LowerLeg.' + s, .06, .009, .014, 'dark_leather')
    # tails in rags, longest behind, a red layer showing under the black
    ys = [0, .04, .10, .16, .22, .28, .33]
    for i, (s, sx) in enumerate(SIDES):
        R, W = skirt(b, S, 4 * sx, 80 * sx, 17, [y * 1.10 for y in ys], (.010, .036), 'thigh', 8, .004); sheet(g, torn(R, .050, 21 + i), W, red, tint=.62)
        for a0, a1, L, k in ((5, 40, 1.02, 0), (45, 82, 1.22, 1)): R, W = skirt(b, S, a0 * sx, a1 * sx, 11, [y * L for y in ys], (.017, .056), 'thigh', 7, .005); F = sheet(g, torn(R, .066, 31 + i * 3 + k), W, 'robe', lining=rag)
        R, W = skirt(b, S, 84 * sx, 178 * sx, 21, [y * 1.06 for y in ys], (.012, .056), 'tail', 12, .005, .050); sheet(g, torn(R, .050, 41 + i), W, red, tint=.62)
        for a0, a1, L, k in ((78, 126, 1.0, 0), (132, 178.5, 1.16, 1)): R, W = skirt(b, S, a0 * sx, a1 * sx, 14, [y * L for y in ys], (.020, .074 + .004 * k), 'tail', 9, .006, .055); F = sheet(g, torn(R, .070, 51 + i * 4 + k), W, 'robe', lining=rag); stitches(g, F, R[1:5, 1 if k else -2], red, .012, .010, .005)
    # the cape: red rags under black ones, a sign on its back
    R, W = capelet(b, S, (.150, .185, .215), lambda a: .012 * math.sin(a * 5), .009, 57, 6); R = torn(R, .050, 61, True); sheet(g, R, W, red, closed=True, out=V(0, chest, 0), tint=.75)
    R, W = capelet(b, S, (.115, .150, .175), lambda a: .012 * math.cos(a * 7), .019, 57, 7); R = torn(R, .058, 62, True); C = sheet(g, R, W, 'robe', closed=True, lining=rag, out=V(0, chest, 0)); mid = V(0, J[3][1] - .095, -.25)
    ribbon(g, C, [mid + V(math.cos(a) * .042, math.sin(a) * .042, 0) for a in np.arange(20) * math.pi / 10], .007, red, .005, .002, True, .012); T3 = [mid + V(math.cos(a), math.sin(a), 0) * .062 for a in np.radians((-90, 30, 150))]; [ribbon(g, C, [T3[k], T3[(k + 1) % 3]], .008, red, .0035, .003) for k in range(3)]; decal(g, C, [(-.020, 0), (-.010, .009), (0, .012), (.010, .009), (.020, 0), (.010, -.009), (0, -.012), (-.010, -.009)], mid, UP, 'bone', .003, .003); decal(g, C, [(0, .010), (.0045, 0), (0, -.010), (-.0045, 0)], mid, UP, 'soot', .0065, .002)
    # a high collar, open ahead, red inside
    ring = neckline(b, .018, .012, 61)[6:-6]; d = unit((ring - neckline(b, .018, .012, 61).mean(0)) * [1, 0, 1]); a = np.linspace(-1, 1, len(ring)); h = .046 + .030 * np.abs(a) ** 2; o = .010 + .016 * np.abs(a); K = np.array([ring - UP * .012 + d * .002, ring + UP * (h * .4)[:, None] + d * (o * .3)[:, None], ring + UP * (h * .8)[:, None] + d * (o * .8)[:, None], ring + UP * h[:, None] + d * (o * 1.2)[:, None]]); sheet(g, K, np.array([on('Chest', 1 - f) + on('Neck', f) for f in (0, .15, .25, .3)]), 'robe', None, thick=.006, lining=red, out=V(0, J[3][1], J[3][2]))
    # the skull that holds it, with chains to both sides
    q = C([at(J[3][1] - .058)], .006)[0][0]; g.hang('Chest'); g.put(skull(Shape(), .023, eyes='jewel'), basis(V(0, .12, 1)), q + V(0, 0, .008))
    for s in (-1, 1): e = C([V(s * .100, J[3][1] - .035, .25)], .006)[0][0]; way = curve([q + V(s * .020, .004, .004), (q + e) / 2 + V(0, -.020, .016), e], 6); [g.lathe([(.0040, 0), (.0050, -.0020), (.0062, 0), (.0050, .0020), (.0040, 0)], p, V(s * (i % 2), 1 - i % 2, .3), 7, 'steel') for i, p in enumerate(way)]; g.ball(e, .009, 'steel', n=8)
    # bones on the shoulders, low enough for whatever is on the back
    for s, sx in SIDES:
        a, _, _ = sleeve_line(b, s); g.hang(W_shoulder(s))
        for i, z_ in enumerate((-.030, .004, .038)): p = C([a + V(sx * .045, .080, z_)], .0)[0][0]; o = unit(V(sx, .55, z_ * 5)); g.sweep(curve([p - o * .014, p + o * .022, p + o * (.044 - .006 * abs(i - 1)) + UP * .014], 4), ROUND(8), [.021, .015, .002], 'bone', side=None); g.lathe([(0, -.004), (.0125, -.004), (.014, .001), (.011, .004)], p, o, 10, 'dark_leather')
    # belt of straps, a skull for a buckle, a red vial and keys of bone
    w = on('Hips', .6) + on('Spine', .4); n0 = len(g.at); band(g, b, hip + .060, .040, .021, 'dark_leather', .009, w=w); band(g, b, hip + .040, .016, .028, red, .007, w=w, dip=.012); girded(g, S, n0); g.hang(w); q = round_at(b, hip + .058, .031, 28)[0]; g.lathe([(0, -.004), (.030, -.004), (.032, 0), (.028, .004), (0, .005)], q, V(0, 0, 1), 18, 'steel'); g.put(skull(Shape(), .021), np.eye(3), q + V(0, .002, .010))
    for i in range(12):
        a = 25 + i * 28.2
        if a < 340: p = round_at(b, hip + .060, .0265, 72)[int(a / 5)]; g.rivet(p, unit((p - V(0, p[1], .02))), .006, 'steel'); girded(g, S)
    q = round_at(b, hip + .024, .046, 72)[17]; g.hang(on('Hips', .7) + on('UpperLeg.R', .3)); g.lathe([(0, -.050), (.013, -.046), (.018, -.030), (.013, -.010), (.007, 0), (.007, .010), (.010, .012)], q, UP, 12, 'jewel'); g.lathe([(.007, .010), (.006, .024), (0, .026)], q, UP, 8, 'cut_wood')
    q = round_at(b, hip + .030, .044, 72)[-17 % 72]; g.hang(on('Hips', .7) + on('UpperLeg.L', .3)); [g.sweep(curve([q + V(0, .010, x * .012), q + V(-.003, -.030, x * .017), q + V(0, -.062 - .012 * (x == 0), x * .023)], 3), ROUND(7), [.011, .008, .003], 'bone', side=None) for x in (-1, 0, 1)]
    gloves(g, b, 'dark_leather', .002); boots(g, b, 'dark_leather'); toes(g, b, 'dark_leather', .022, .004); shaft(g, b, .16, .92, 'dark_leather', red, .009, (.008, 0)); return g
W_shoulder = lambda s: on('Shoulder.' + s, .5) + on('UpperArm.' + s, .5)

def mystic(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'under', push=.004, gap=(.18, hip + .03)); S = tunic(g, b, hip + .02, .90, 'robe', .011, .0022, 12, .005); at = lambda y, x=0: V(x, y, .30); zb = lambda y, x=0: V(x, y, -.25); trousers(g, b, .5, 'robe', .7); deep = 'cloth#24506F'; diamond = lambda w, h: [(0, h), (w, 0), (0, -h), (-w, 0)]
    # sleeves in two layers: the outer one ends at the elbow in a point, the inner one close, with a stiff cuff
    for s, sx in SIDES:
        R, W = bell(b, s, [(.75, .044), (.95, .045), (1.15, .044), (1.40, .041), (1.62, .040)], 0, 21, 4, over=S); F = sheet(g, R, W, deep, closed=True)
        R, W = bell(b, s, [(.40, .050), (.60, .056), (.80, .064), (.95, .070), (1.05, .074), (1.10, .076)], .0, 29, 4, over=S); q = np.linspace(0, 2 * math.pi, 29); a, e, h = sleeve_line(b, s); d = unit(h - e); R += d * (np.linspace(0, 1, 6) ** 2 * .040)[:, None, None] * (.5 + .5 * np.cos(q))[None, :, None]; F = sheet(g, R, W, 'robe', 'robe_trim', 1, thick=.005, closed=True); ribbon(g, F, R[-3], .006, 'robe_trim')
        # the cuff flares to the elbow
        R, W = bell(b, s, [(1.30, .066), (1.35, .062), (1.55, .050), (1.75, .042), (1.86, .041), (1.92, .042)], 0, 25, 4); R += d * (np.array([-.030, -.024, -.008, 0, 0, 0]))[:, None, None] * (.5 + .5 * np.cos(q[:25] * 28 / 24))[None, :, None]; F = sheet(g, R, W, 'robe', 'robe_trim', 1, 1, thick=.005, closed=True); m = R[2:4].mean(0); decal(g, F, diamond(.013, .022), m[0], d, 'gold', .003, .003); decal(g, F, diamond(.007, .012), m[0], d, 'jewel', .005, .003, bulge=.002)
        R, W = legs(b, s, [(.18, .010), (.45, .024), (.75, .042), (1.0, .055), (1.25, .064), (1.5, .072), (1.68, .077), (1.77, .079)], 31, 10, .0055); F = sheet(g, R, W, deep, 'robe_trim', 1, closed=True)
    # the skirt: a panel before each thigh, a wide one behind each, between them the long ones that carry the pattern
    ys = [0, .03, .07, .115, .165, .215, .262, .305, .322, .345]
    for s, sx in SIDES:
        R, W = skirt(b, S, 16 * sx, 80 * sx, 12, [0, .03, .08, .14, .20, .26, .32, .38, .43, .455, .485], (.014, .066), 'thigh', 8, .004); R[-3:, :, 1] -= .030 * np.linspace(1, 0, 12) * np.array([.7, .9, 1])[:, None]; F = sheet(g, R, W, 'robe', 'robe_trim', 2, 0, 1, .005); ribbon(g, F, R[-4][1:-1], .005, 'robe_trim')
        R, W = skirt(b, S, 84 * sx, 164 * sx, 15, ys, (.014, .062), 'tail', 9, .004, .050); R[-3:, :, 1] += .030 * np.linspace(0, 1, 15) * np.array([.7, .9, 1])[:, None]; T = sheet(g, R, W, 'robe', 'robe_trim', 2, 0, 1, .005); ribbon(g, T, R[-4][1:-1], .005, 'robe_trim')
    for kind, a0, a1, L, out in (('both', -24, 24, .80, (.024, .060)), ('tail', 153, 207, 1.20, (.022, .078))):
        R, W = skirt(b, S, a0, a1, 11, [y * L for y in ys] , out, kind, 0, 0, .055 if kind == 'tail' else 0, .06); x = np.linspace(-1, 1, 11); R[-3:, :, 1] -= (.034 * (1 - np.abs(x)))[None] * np.array([.7, .9, 1])[:, None]; T = sheet(g, R, W, deep, 'robe_trim', 1, 0, 1, .006, out=V(0, hip, .02)); c = R[:, 5]
        for i in range(1, 8 if kind == 'tail' else 7): m = (R[i, 5] + R[i + 1, 5]) / 2 if i < 7 else R[7, 5]; big = 1 if i % 2 else .62; decal(g, T, diamond(.022 * big, .026 * big), m, UP, 'robe_trim', .003, .003); (decal(g, T, diamond(.011, .014), m, UP, 'jewel', .006, .003, bulge=.003) if i % 2 else None)
        for q in (2.2, 7.8): k = int(q); ribbon(g, T, [R[j, k] * (1 - q + k) + R[j, k + 1] * (q - k) for j in range(9)], .005, 'robe_trim', .003, .002)
    # the same panel over the chest and down the back
    for z_, y1 in ((.30, J[3][1] - .055), (-.25, J[3][1] - .06)):
        for s in (-1, 1): ribbon(g, S, [V(s * .058, y1, z_), V(s * .046, chest + .06, z_), V(s * .040, hip + .075, z_)], .012, 'robe_trim', .002, .004)
        for i, y in enumerate(np.linspace(y1 - .070, hip + .105, 5)): decal(g, S, diamond(*((.021, .026) if i % 2 == 0 else (.012, .015))), V(0, y, z_), UP, 'robe_trim', .002, .003); (decal(g, S, diamond(.011, .014), V(0, y, z_), UP, 'jewel', .005, .003, bulge=.003) if i % 2 == 0 else None)
    # broad shoulders: a stiff collar cape that rises to the outside, two wings over each other
    drop = lambda a: .040 * max(0, math.cos(a)) ** 6 + .050 * max(0, -math.cos(a)) ** 6
    R, W = capelet(b, S, (.085, .070, .085), drop, .016, 73, 8); C = sheet(g, R, W, deep, 'robe_trim', 1, closed=True, thick=.006, out=V(0, chest, 0)); ribbon(g, C, R[-3], .005, 'robe_trim')
    for s, sx in SIDES:
        a, e, _ = sleeve_line(b, s); g.hang(W_shoulder(s)); d = unit(e - a)
        for lay, (out_, up, half, size, base) in enumerate(((.138, .000, .092, .072, -.030), (.120, .052, .084, .066, .000))):
            U = np.linspace(-1, 1, 15); rows = []
            for v in np.linspace(0, 1, 6):
                row = []
                for u in U: bow_ = 1 - .55 * u * u; row.append(a + V(sx * (-.055 + (out_ + .050) * v * (.55 + .45 * bow_)), base + .046 + (.030 * (1 - (v - .45) ** 2 * 3.2) + up * v ** 2) * bow_ - .070 * u * u * (1 - .35 * v) - .020 * v, u * (half + .012 * v) + .002))
                rows.append(row)
            rows = np.array(rows); w = np.array([W_shoulder(s) * (1 - .35 * (1 - v)) + on('Chest', .35 * (1 - v)) for v in np.linspace(0, 1, 6)]); F = sheet(g, rows, w, 'robe' if lay else deep, 'robe_trim', 1, 0, 1, .007, out=a - UP * .10)
        decal(g, F, diamond(.020, .024), rows[3, 7], V(-sx, .3, 0), 'gold', .004, .003); decal(g, F, disc(.013, 12), rows[3, 7], V(-sx, .3, 0), 'jewel', .006, .003, bulge=.007); [ribbon(g, F, [rows[j, k] for j in range(1, 5)], .005, 'robe_trim', .004, .002) for k in (3, 11)]
    # collar of three points and the great gem
    ring = neckline(b, .013, .008, 49); d = unit((ring - ring.mean(0)) * [1, 0, 1]); a = np.linspace(0, 2 * math.pi, 49); h = .022 + .020 * (.5 - .5 * np.cos(a)) ** 1.5; K = np.array([ring - UP * .010, ring + d * .003 + UP * (h * .45)[:, None], ring + d * .008 + UP * (h * .8)[:, None], ring + d * .013 + UP * h[:, None]]); sheet(g, K, np.array([on('Chest', 1 - f) + on('Neck', f) for f in (.1, .3, .45, .5)]), 'robe', 'robe_trim', 1, closed=True)
    q = C([at(J[3][1] - .062)], .004)[0][0]; g.hang('Chest'); M = basis(V(0, .2, 1)); g.plate(diamond(.034, .042), .008, 'gold', M, q, .003); g.ball(q + V(0, 0, .006), (.018, .024, .011), 'jewel', n=12, m=M)
    w = on('Hips', .6) + on('Spine', .4); n0 = len(g.at); band(g, b, hip + .058, .046, .021, 'robe_trim', .008, w=w); band(g, b, hip + .058, .020, .025, deep, .008, w=w); girded(g, S, n0); g.hang(w); q = round_at(b, hip + .058, .029, 28)[0]; g.lathe([(0, -.004), (.030, -.004), (.034, 0), (.029, .005), (.020, .007)], q, V(0, 0, 1), 20, 'gold'); g.ball(q + V(0, 0, .005), (.020, .020, .011), 'jewel', n=12)
    for a in (55, 90, 125, 235, 270, 305): p = round_at(b, hip + .058, .030, 72)[a // 5]; o = unit((p - V(0, p[1], .02))); g.put(Shape().plate(diamond(.010, .014), .004, 'gold', bevel=.001), basis(o), p); girded(g, S)
    gloves(g, b, 'robe_trim', .002); boots(g, b, 'robe'); toes(g, b, 'robe', .030, .012, 'gold'); shaft(g, b, .22, .93, 'robe', 'robe_trim', .010, (.010, 0)); [strap(g, b, 'LowerLeg.' + s, .90, .014, .012, 'robe_trim') for s in 'LR']; return g


# ---- hats

def cone(h, y0, way, n=36, wrinkle=(0, 3, 0), lean=.75, steps=3):
    """rings along a bent way: (side, up, back, how wide as a share of the head's oval at the brim's root)"""
    c = curve([V(*p[:3]) for p in way], steps); r = np.interp(np.arange(len(c)) / steps, np.arange(len(way)), [p[3] for p in way]); d = np.gradient(c, axis=0); rows = []; X, D = h.x, h.d; amount, waves, turn_ = wrinkle
    for i, (p, q) in enumerate(zip(c, r)):
        z = unit(unit(d[i]) * lean + UP * (1 - lean)) if i else UP; x = V(1, 0, 0) if i == 0 else unit(x - z * (z @ x)); y = np.cross(x, z); o = V(0, y0, h.z); f = i / (len(c) - 1); round_ = blend(1, .5 * (1 + X / D), min(1, f * 1.6))
        rows.append([o + p + (x * math.sin(a) * X * q + y * math.cos(a) * D * q * round_) * (1 + amount * math.sin(a * waves + i * turn_) * min(1, f * 4)) + z * amount * .10 * math.sin(a * 2 + i * 1.9) * min(1, f * 4) for a in np.radians(np.linspace(0, 360, n + 1))])
    return np.array(rows)
def crown(g, rows, mat, tip=None, thick=.006, tint=1.0, trim=None):
    """a hat's body as a sheet, closed above"""
    R = np.array(rows); top = R[-1].mean(0) + unit(R[-1].mean(0) - R[-2].mean(0)) * .010 if tip is None else tip; R = np.concatenate([R, np.broadcast_to(top + (R[-1] - R[-1].mean(0)) * .02, (1, *R.shape[1:]))]); n, m = R.shape[:2]; I = np.arange(n * m).reshape(n, m); mid = R.mean(1, keepdims=True); N = unit(np.cross(np.gradient(R, axis=0), np.gradient(R, axis=1))); N = N * np.sign(np.sum((N * (R - mid))[1:4])); N[-1] = unit(R[-1].mean(0) - R[-2].mean(0)); N[0] = N[1]; P, Q = R.reshape(-1, 3), N.reshape(-1, 3)
    T = np.concatenate([np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, 1:], I[1:, :-1]], -1).reshape(-1, 3)]); uv = np.stack(np.broadcast_arrays(np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).max(0))][None], np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))][:, None]), -1).reshape(-1, 2); w = np.broadcast_to(on('Head'), (len(P), 21)); F = T if np.sum(np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]])[:m] * Q[T[:m, 0]]) > 0 else T[:, ::-1]; g.add(P, uv, F, mat, tint, False, w); low = F[F.max(1) < m * 4]; g.add(P - Q * thick, uv, low[:, ::-1], mat, .45, False, w); S = Skin(P, F, w, Q); S.axis = V(0, 0, R[0].mean(0)[2]); return S
def brim(g, h, y0, outs, mat, trim, wave=(0, 3, 0), n=48, tint=1.0, low=1, thick=.006, shape=None):
    """outs: (how far beyond the skull, how much lower); wave: height, how many, where; shape(a): how much of the width, by angle"""
    A = np.radians(np.linspace(0, 360, n + 1)); far = outs[-1][0]; R = np.array([[V(math.sin(a) * (h.x + o * (shape(a) if shape else 1)), y0 - dr + wave[0] * math.sin(a * wave[1] + wave[2]) * (o / far) ** 1.5, h.z + math.cos(a) * (h.d + o * (shape(a) if shape else 1))) for a in A] for o, dr in outs]); N = np.cross(R[1:, 1:] - R[:-1, :-1], R[1:, :-1] - R[:-1, 1:]); return R, sheet(g, R, np.broadcast_to(on('Head'), (*R.shape[:2], 21)), mat, trim, low, closed=True, out=V(0, y0 - 9, h.z), thick=thick, tint=tint)
def start(b, up=2.1): g = Suit(b); h = Skull(b); g.hang('Head'); y0 = h.eye[1] + h.r * up; hair(g, b, y0 + .012); g.hang('Head'); return g, h, y0

def hat_apprentice(b):
    """it stood up once"""
    g, h, y0 = start(b); f = 'robe'; brown, sand = 'cloth#7A5A3A', 'cloth#B99A63'
    C = crown(g, cone(h, y0, [(0, -.004, 0, 1.20), (0, .045, 0, 1.18), (.004, .100, -.006, 1.00), (.002, .152, -.016, .80), (-.022, .196, -.030, .64), (-.070, .212, -.046, .53), (-.118, .184, -.058, .44), (-.146, .128, -.066, .36), (-.152, .070, -.070, .26), (-.146, .024, -.070, .13)], 28, (.055, 3, .9), .92), f); g.ball(V(-.145, y0 + .010, h.z - .070), (.016, .018, .016), sand, n=10)
    R, S = brim(g, h, y0 + .003, [(.010, -.002), (.030, .004), (.056, .016), (.078, .030), (.086, .037)], f, f, (.013, 3, 2.2), 44, low=1, tint=np.r_[1, 1, 1, .8, .8][:, None], shape=lambda a: 1 + .10 * math.sin(a * 2 + 1)); stitches(g, S, R[3], 'string', .012, .012)
    for y, k in ((.014, .0225), (.026, .0215)): g.sweep([p + UP * .003 * math.sin(i * .6) for i, p in enumerate(h.ring(y0 + y, k, 32)[:-1])], ROUND(6), .013, 'rope', side=None, closed=True)
    p = h.ring(y0 + .02, .028, 1, 62, 62)[0]; g.ball(p, (.012, .013, .015), 'rope', n=8); [g.sweep(curve([p, p + V(.012, -.012, z), p + V(.014, -.034, z * 2)], 3), ROUND(5), .008, 'rope', side=None) for z in (-.008, .008)]
    patch(g, C, V(.02, y0 + .082, h.z - .12), UP, .062, .056, brown, 10, seed=2); patch(g, C, V(.05, y0 + .070, h.z + .10), UP, .046, .050, sand, -14, seed=6); return g

def hat_wizard(b):
    g, h, y0 = start(b); C = crown(g, cone(h, y0, [(0, -.004, 0, 1.20), (0, .040, 0, 1.17), (0, .090, -.002, .98), (.002, .145, -.006, .78), (.004, .200, -.012, .59), (.004, .250, -.022, .42), (.000, .292, -.042, .28), (-.006, .318, -.072, .17), (-.010, .322, -.100, .08)], 30, (.028, 4, 1.1), .8), 'robe'); g.ball(V(-.011, y0 + .322, h.z - .112), .013, 'gold', n=10)
    R, S = brim(g, h, y0 + .003, [(.012, 0), (.038, .000), (.068, .006), (.096, .014), (.112, .018), (.124, .019)], 'robe', 'robe_trim', (.012, 2, 1.57), 46, low=1, thick=.007); ribbon(g, S, R[-3], .005, 'robe_trim', .0035, .002)
    rows = [h.ring(y0 + y, k, 36) for y, k in ((.004, .0215), (.008, .0240), (.034, .0205), (.038, .0170))]; sheet(g, rows, np.broadcast_to(on('Head'), (4, 37, 21)), 'robe_trim', closed=True); p = h.ring(y0 + .021, .028, 1, 0, 0)[0]; g.sweep([p + V(x * .021, q * .019, 0) for x, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .007, 'gold', side=(0, 0, 1), closed=True); g.ball(p, (.010, .010, .006), 'jewel', n=10)
    for a, y, r in ((180, .100, .026), (128, .066, .012), (232, .070, .014), (150, .160, .013), (208, .188, .011), (98, .120, .016), (262, .128, .017), (62, .072, .013), (298, .074, .013), (22, .140, .013), (336, .110, .017), (55, .165, .010), (180, .238, .010)): q = math.radians(a); decal(g, C, star(r, 5 if r > .0125 else 4, .42), V(math.sin(q) * .11, y0 + y, h.z + math.cos(q) * .12), UP, 'gold', .0015, .003)
    return g

def hat_dark(b):
    """a hat that something has been at: the crown bends twice, the brim is in rags, and what is left of a hood hangs down behind"""
    g, h, y0 = start(b, 2.0); red = 'robe_trim'; eye, r = h.eye[1], h.r; A = np.linspace(84, 276, 25); rows, w = [], []
    for t in np.linspace(0, 1, 6):
        y = y0 + .010 - t * (y0 + .010 - (h.chin + .006)); rows.append([V(math.sin(a) * (h.x + .017 + .016 * t), y, h.z + math.cos(a) * (h.d + .017 + .014 * t) + .003 * math.sin(a * 9) * t) for a in np.radians(A)]); f = .55 * smooth(.45, 1, t); w.append(on('Head', 1 - f) + on('Neck', f))
    sheet(g, torn(np.array(rows), .034, 74), np.array(w), 'robe', None, thick=.005, lining=red, out=V(0, eye, h.z)); g.hang('Head')
    C = crown(g, cone(h, y0, [(0, -.004, 0, 1.22), (0, .038, 0, 1.20), (.006, .084, -.004, 1.00), (.020, .128, -.012, .80), (.034, .166, -.022, .62), (.026, .204, -.036, .48), (-.006, .236, -.048, .38), (-.048, .252, -.058, .29), (-.090, .240, -.066, .20), (-.112, .208, -.072, .12), (-.116, .180, -.076, .05)], 28, (.05, 5, .7), .9, 2), 'robe')
    outs = [(.010, .000), (.034, .002), (.062, .010), (.086, .020), (.100, .028)]; n = 40; a = np.radians(np.linspace(0, 360, n + 1)); R = np.array([[V(math.sin(q) * (h.x + o), y0 + .002 - dr + (.010 * math.cos(q) - .006) * (o / .1) + .012 * math.sin(3 * q + .6) * (o / .1) ** 1.5, h.z + math.cos(q) * (h.d + o)) for q in a] for o, dr in outs]); S = sheet(g, torn(R, .030, 75, True), np.broadcast_to(on('Head'), (5, n + 1, 21)), 'robe', closed=True, lining=red, thick=.007, out=V(0, y0 - 9, h.z))
    stitches(g, S, R[2], red, .018, .016, .0050, .0045)
    # red scars up the crown, a strap with teeth, a skull ahead
    c = lambda y, q, s: V(math.sin(q) * .16, y0 + y, h.z + math.cos(q) * .18)
    for q in np.radians((172, 262, 55)): w_ = [c(y, q + k, 1) for y, k in ((.046, 0), (.080, .10), (.112, -.04), (.146, .06))]; ribbon(g, C, w_, [.012, .013, .009, .003], red, .0015, .003); stitches(g, C, w_, 'bone', .004, .018, .0040, .005, .026)
    rows = [h.ring(y0 + y, k, 24) for y, k in ((.004, .0205), (.007, .0235), (.030, .0215), (.033, .0165))]; sheet(g, rows, np.broadcast_to(on('Head'), (4, 25, 21)), 'dark_leather', closed=True)
    for q in range(48, 313, 33): p = h.ring(y0 + .020, .0255, 1, q, q)[0]; o = V(math.sin(math.radians(q)), 0, math.cos(math.radians(q))); g.sweep([p - UP * .008, p + o * .004 + UP * .010, p + o * .002 + UP * .030], ROUND(6), [.011, .011, .002], 'bone', side=None)
    g.put(skull(Shape(), .026, eyes='jewel'), basis(V(0, .10, 1)), V(0, y0 + .024, h.z + h.d + .030)); return g

def hat_mystic(b):
    """no brim: it stands straight up out of a band of gold, between two wings of cloth, a great gem ahead and behind"""
    g, h, y0 = start(b); deep = 'cloth#24506F'; C = crown(g, cone(h, y0, [(0, -.004, 0, 1.22), (0, .050, 0, 1.20), (0, .105, -.004, 1.06), (0, .160, -.010, .84), (0, .215, -.016, .56), (0, .265, -.020, .29), (0, .305, -.022, .10)], 30, (.012, 6, 0), .4), 'robe'); at = lambda y, a: V(math.sin(math.radians(a)) * .16, y0 + y, h.z + math.cos(math.radians(a)) * .18)
    for a in range(30, 360, 60): ribbon(g, C, [at(y, a) for y in np.linspace(.030, .245, 7)], [.010, .010, .009, .008, .007, .006, .005], 'robe_trim', .0015, .003)
    ribbon(g, C, [at(.120 + .016 * math.cos(math.radians(a * 6)), a) for a in range(0, 360, 10)], .006, 'robe_trim', .002, .003, True)
    for a in (0, 180): decal(g, C, [(0, .046), (.029, 0), (0, -.040), (-.029, 0)], at(.088, a), UP, 'gold', .002, .006, rich=2); decal(g, C, disc(.018, 12, 1.5), at(.088, a), UP, 'jewel', .007, .003, bulge=.010)
    for a in (60, 120, 240, 300): decal(g, C, [(0, .016), (.010, 0), (0, -.016), (-.010, 0)], at(.072, a), UP, 'gold', .002, .003)
    e = V(0, y0 + .318, h.z - .022); g.lathe([(0, -.016), (.013, -.012), (.009, -.004), (.015, .004), (.006, .012), (0, .012)], e, UP, 12, 'gold'); g.sweep([e + UP * y for y in (.010, .024, .034, .056)], ROUND(6), [.001, .020, .020, .001], 'jewel', side=(1, 0, 0))
    rows = [h.ring(y0 + y, k, 36) for y, k in ((-.008, .017), (-.006, .0245), (.024, .0270), (.028, .019))]; sheet(g, rows, np.broadcast_to(on('Head'), (4, 37, 21)), 'robe_trim', closed=True, thick=.004)
    for a in range(0, 360, 30): p = h.ring(y0 + .009, .0275, 1, a, a)[0]; g.ball(p, (.006, .008, .006), 'jewel' if a % 60 == 0 else 'gold', n=6)
    for s in (-1, 1):
        U = np.linspace(0, 1, 6); L = np.linspace(0, 1, 9); Q = np.array([[V(s * (h.x + .030 + .012 * math.sin(u * 3.1) + .070 * l ** 1.3), y0 - .010 + (.215 - .075 * u) * l + .010 * u, h.z + .052 - .100 * u - .080 * l ** 1.5 + .085 * u * l ** 2) for u in U] for l in L]); Q[-1] = Q[-1].mean(0) + (Q[-1] - Q[-1].mean(0)) * .10; Q[-2] = Q[-2].mean(0) + (Q[-2] - Q[-2].mean(0)) * .60; F = sheet(g, Q, np.broadcast_to(on('Head'), (9, 6, 21)), 'robe', 'robe_trim', 1, 0, 1, .007, lining=deep, out=V(0, y0, h.z)); g.lathe([(0, -.004), (.022, -.004), (.025, 0), (.020, .005), (0, .007)], V(s * (h.x + .042), y0 + .012, h.z + .004), V(s, 0, 0), 14, 'gold'); g.ball(V(s * (h.x + .049), y0 + .012, h.z + .004), (.006, .011, .011), 'jewel', n=8)
        a = np.radians(np.linspace(118, 177, 7)); rows, w = [], []
        for t in np.linspace(0, 1, 7): rows.append([V(s * math.sin(q) * (h.x + .021 + .010 * t), y0 + .002 - t * (y0 - h.chin + .004) - .016 * t * (1 - abs(q - a.mean()) / .5), h.z + math.cos(q) * (h.d + .020 + .010 * t)) for q in a]); f = .5 * smooth(.45, 1, t); w.append(on('Head', 1 - f) + on('Neck', f))
        sheet(g, rows, np.array(w), deep, 'robe_trim', 1, 0, 1, .005, out=V(0, y0, h.z)); g.hang('Head')
    return g


# ---- staves: along y, the grip's middle at 0; -.52 to about .75

def pole(s, way, size, mat, n=9): way = np.array(way, float); way[np.abs(way[:, 1]) < .08] *= V(.2, 1, .2); s.sweep(way, ROUND(n), size, mat, side=(1, 0, 0)); return way
def handle(s, mat='dark_leather', wrap='leather', thick=.027):
    s.sweep([(0, -.058, 0), (0, .058, 0)], ROUND(10), thick, mat, side=(1, 0, 0)); [s.lathe([(thick / 2, -.0035), (thick / 2 + .002, 0), (thick / 2, .0035)], (0, y, 0), UP, 10, wrap) for y in (-.052, -.026, 0, .026, .052)]
def crystal(s, at, r, h, mat='jewel', up=UP, n=6, tint=1.0): u = unit(np.array(up, float)); at = np.array(at, float); return s.sweep([at - u * h * .5, at - u * h * .28, at + u * h * .16, at + u * h * .5], ROUND(n), [.001, r * 1.7, r * 2, .001], mat, side=(1, 0, 0) if abs(u[0]) < .8 else (0, 1, 0), tint=tint)
def staff_apprentice(b):
    s = Shape(); t = np.linspace(0, 1, 16); way = np.stack([.013 * np.sin(t * 8 + .4), -.52 + 1.12 * t, .010 * np.cos(t * 6)], 1); way = pole(s, way, [.022, .026, .024, .029, .025, .027, .025, .031, .026, .030, .024, .022, .017], 'wood'); s.lathe([(0, -.004), (.010, -.002), (.012, .004)], way[0], UP, 9, 'cut_wood')
    for i, a, L in ((4, .6, .030), (11, 3.4, .065), (13, 5.2, .036)): p, d = way[i], V(math.cos(a), .9, math.sin(a)); d = unit(d); s.sweep(curve([p - d * .005, p + d * L * .6, p + d * L + UP * .006], 3), ROUND(7), [.017, .013, .010], 'wood', side=None); s.ball(p + d * L + UP * .006, .0052, 'cut_wood', n=6)
    p = way[11] + unit(V(math.cos(3.4), .9, math.sin(3.4))) * .065; [s.plate([(0, 0), (.010, .014), (0, .040), (-.010, .014)], .0025, 'plain#5E8F35', basis(V(q, .3, .9), (1, 0, 0)) @ turn((0, 0, 1), q * 50), p + UP * .004, .0008) for q in (-1, .6)]
    e = way[-1]; crystal(s, e + V(.004, .044, .020), .021, .118, up=V(.10, 1, .06)); crystal(s, e + V(-.014, .024, .022), .011, .060, up=V(-.45, 1, .2), tint=.85)
    for i, y in enumerate((-.012, .0, .012, .040)): c = e + V(.002, y, .010); s.sweep([c + V(math.cos(a) * .021, .004 * math.sin(a * 1 + i), math.sin(a) * .029) for a in np.arange(12) * math.pi / 6], ROUND(6), .0095, 'rope', side=None, closed=True)
    s.ball(e + V(.022, .006, .018), .010, 'rope', n=8); [s.sweep(curve([e + V(.022, .006, .018), e + V(.034, -.012, .026 + z), e + V(.034, -.050, .024 + 2 * z)], 4), ROUND(5), .006, 'rope', side=None) for z in (-.006, .008)]; s.sweep([(0, -.055, 0), (0, .055, 0)], ROUND(10), .029, 'cloth#8C7752', side=(1, 0, 0)); [s.lathe([(.0145, -.004), (.0158, 0), (.0145, .004)], (0, y, 0), unit(V(.25, 1, .1)), 10, 'cloth#8C7752', tint=.8) for y in (-.044, -.022, 0, .022, .044)]; return s
def staff_wizard(b):
    s = Shape(); pole(s, [(0, y, 0) for y in np.linspace(-.52, .60, 12)], [.020, .023, .024, .024, .024, .026], 'cloth#25336E', 10); s.lathe([(0, -.045), (.007, -.040), (.012, -.014), (.017, -.008), (.017, .010), (.013, .016)], (0, -.50, 0), UP, 12, 'gold'); handle(s, 'leather', 'gold')
    for y in (-.30, .16, .40): s.lathe([(.012, -.016), (.0165, -.012), (.0150, 0), (.0165, .012), (.012, .016)], (0, y, 0), UP, 12, 'gold')
    s.sweep([V(math.cos(q * 14) * .0135, .18 + q * .20, math.sin(q * 14) * .0135) for q in np.linspace(0, 1, 34)], ROUND(4), .006, 'gold', side=None)
    e = V(0, .60, 0); s.lathe([(.012, -.034), (.021, -.028), (.015, -.014), (.017, .002), (.030, .014), (.027, .020), (.010, .020)], e, UP, 14, 'gold'); s.ball(e + UP * .064, .040, 'jewel', n=16)
    for i in range(4): a = i * math.pi / 2 + .4; d = V(math.cos(a), 0, math.sin(a)); s.sweep(curve([e + d * .022 + UP * .012, e + d * .045 + UP * .040, e + d * .046 + UP * .076, e + d * .026 + UP * .106], 4), SQUARE(.45), [(.013, .009), (.012, .009), (.010, .008), (.005, .005)], 'gold', side=None)
    s.lathe([(.030, .100), (.033, .106), (.022, .112), (.008, .120), (.006, .128)], e, UP, 14, 'gold'); s.plate(star(.030), .009, 'gold', turn(UP, 90), e + UP * .152, .003); return s
def staff_dark(b):
    s = Shape()
    for k in (0, math.pi): t = np.linspace(0, 1, 31); r = .0085 + .012 * smooth(.80, 1, t); ph = t * 15 + k; y = -.50 + 1.10 * t; r = np.where(np.abs(y) < .07, .006, r); s.sweep(np.stack([np.cos(ph) * r, y, np.sin(ph) * r], 1), ROUND(6), [.008, .017, .018, .019, .019, .018, .017, .014], 'soot' if k == 0 else 'dark_wood', side=None)
    s.sweep([(0, -.56, 0), (0, -.52, 0), (0, -.46, 0)], ROUND(8), [.001, .013, .022], 'steel'); handle(s, 'dark_leather', 'robe_trim', .030); [s.lathe([(.017, -.007), (.020, 0), (.017, .007)], (0, y, 0), UP, 10, 'steel') for y in (-.075, .075, .42)]
    e = V(0, .60, 0); K = skull(Shape(), .038, eyes='jewel'); s.put(K, basis(V(0, 0, 1)), e + UP * .040); s.lathe([(.016, -.030), (.026, -.020), (.022, -.004), (.030, .004), (.012, .008)], e, UP, 12, 'dark_leather')
    for x in (-1, 1): s.sweep(curve([e + V(x * .026, .058, -.004), e + V(x * .062, .066, -.010), e + V(x * .080, .102, -.008), e + V(x * .066, .142, .004), e + V(x * .034, .164, .010)], 5), ROUND(8), [.024, .021, .016, .010, .002], 'bone', side=None); s.sweep(curve([e + V(x * .034, .010, 0), e + V(x * .044, -.030, .010), e + V(x * .036, -.080, .006)], 3), SQUARE(.4), [(.022, .004), (.022, .004), (.003, .003)], 'robe_trim', side=(0, 0, 1))
    crystal(s, e + UP * .128, .020, .080); return s
def staff_mystic(b):
    s = Shape(); pole(s, [(0, y, 0) for y in np.linspace(-.52, .58, 12)], [.018, .022, .024, .024, .023, .022], 'cloth#DAD3BC', 10); s.lathe([(0, -.050), (.008, -.030), (.015, -.010), (.012, .010), (.016, .016), (.012, .022)], (0, -.50, 0), UP, 12, 'gold'); handle(s, 'robe', 'gold')
    for y in (.13, .30, .47): s.lathe([(.011, -.020), (.017, -.013), (.013, -.004), (.019, 0), (.013, .004), (.017, .013), (.011, .020)], (0, y, 0), UP, 12, 'gold'); [s.ball((math.cos(a) * .018, y, math.sin(a) * .018), .0055, 'jewel', n=6) for a in (0, 2.09, 4.19)]
    e = V(0, .58, 0); c = e + UP * .100; a = np.radians(np.linspace(-236, 56, 27)); w = np.sin(np.linspace(0, 1, 27) * math.pi) ** .8; s.lathe([(.011, -.030), (.024, -.012), (.016, 0), (.026, .014), (.012, .026)], e, UP, 14, 'gold')
    # the moon: thick below, two points above, a rib of cloth colour inside
    s.sweep([c + V(0, math.sin(q) * (.082 - .010 * (1 - u)), math.cos(q) * (.082 - .010 * (1 - u))) for q, u in zip(a, w)], SQUARE(.45), [(.004 + .016 * u, .003 + .034 * u) for u in w], 'gold', side=(1, 0, 0)); s.sweep([c + V(0, math.sin(q) * .076, math.cos(q) * .076) for q in a[5:-5]], SQUARE(.4), [(.004 + .021 * u, .001 + .010 * u) for u in w[5:-5]], 'robe', side=(1, 0, 0))
    for q in np.radians((180, 0, 225, 315)): d = V(0, math.sin(q), math.cos(q)); s.sweep([c + d * .084, c + d * .112], SQUARE(.5), [(.011, .013), (.002, .002)], 'gold', side=(1, 0, 0))
    crystal(s, c + UP * .004, .024, .086); [crystal(s, c + V(math.cos(k) * .012, .066 + .010 * math.sin(k * 2), math.sin(k) * .034), .006, .022) for k in (.6, 2.6, 4.6)]
    s.sweep([c + V(math.cos(q) * .040, .012 * math.sin(q), math.sin(q) * .040) for q in np.arange(20) * math.pi / 10], ROUND(5), .0045, 'gold', side=None, closed=True); return s


STAFF = [staff_apprentice, staff_wizard, staff_dark, staff_mystic]
def weapon_(k, back):
    def make(b):
        g = Suit(b); s = STAFF[k](b); return held(g, b, s) if not back else carried(g, b, s, back_at(b) + V(0, .02, -.062), 34, 90)
    return make
MAKE = {**{f'robe{10 + k}': f for k, f in enumerate((apprentice, wizard, dark, mystic))}, **{f'hat{10 + k}': f for k, f in enumerate((hat_apprentice, hat_wizard, hat_dark, hat_mystic))}, **{f'staff{10 + k}{e}': weapon_(k, bool(e)) for k in range(4) for e in ('', '_back')}}
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; g = MAKE[name](b); return who, name, g.save(f'{to}/gear/{name}/rider_{who}.glb'), [x for x in g.behind() if x[2] > .3 and x[1] != 'under'][:4] if os.environ.get('BEHIND') else ''
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; who = sys.argv[2] if len(sys.argv) > 2 else 'mf'; only = sys.argv[3].split(',') if len(sys.argv) > 3 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain', 'bark', 'rings', 'rubber'): paint.pictures(m)
    with Pool(2) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
