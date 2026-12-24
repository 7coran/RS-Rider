"""The four best sets of plate, a shape for each: python3 gear_melee_b.py OUT [m|f|mf] [names, by commas]

    14 adamant      thick square slabs, riveted; a great helm; a cleaver of a sword
    15 rune         fluted and keeled, pointed plates with crisp edges, swept fins; a scimitar
    16 dragon       a hide of plates over a ribbed belly, claws and horns; an open helm; a toothed sword
    17 hellforged   torn black iron over a furnace: grates, cracks, chains, horns; a sword still hot

Written as gear/plate14, helm14, sword14, sword14_back and so on. Where gear.py cuts its plates from the body, these are laid on it: `Round` knows for a direction and a height where the surface is, and `panel` lays a
plate of any outline there, with its border. A plate on the trunk takes the bones of what lies under it, one on a limb hangs on that limb alone. The hips are closed all round: mail (or hide) as on the rest, hoops, and
plates over seat and thighs that go with them into the saddle.
"""
from gear import *
from mathutils import Vector
from mathutils.bvhtree import BVHTree

say = lambda f, *a: f(*a) if callable(f) else f
EDGE = np.array([(-1, -1), (.75, -.8), (.75, .8), (-1, 1)], float)                 # a border's section: out of the plate, along it


# ---- surfaces to lay plates on

class Round:
    """a body part seen from its middle line: a direction in degrees and a height give a point, which way it looks, and its bones"""
    def __init__(self, p, mid, look, hold=None, ray=None):
        self.ray = ray or (lambda a, y: (self.mid(y), self.look(math.radians(a))))
        self.at, self.n, self.W, self.mid, self.look, self.hold = p.at, p.normals(), p.W, mid, look, hold; T = p.tris; T = T[(T[:, 0] != T[:, 1]) & (T[:, 1] != T[:, 2]) & (T[:, 0] != T[:, 2])]; self.T = T; self.tree = BVHTree.FromPolygons([Vector(q) for q in p.at], [tuple(t) for t in T.tolist()])
    def pt(self, A, Y):
        A, Y = np.broadcast_arrays(np.asarray(A, float), np.asarray(Y, float)); P, N, Ws, ok = [], [], [], []
        for a, y in zip(A.ravel(), Y.ravel()):
            c, d = self.ray(a, y); h = self.tree.ray_cast(Vector(c + d * .6), Vector(-d)); good = h[0] is not None and (np.array(h[0]) - c) @ d > .015
            if not good: h = self.tree.find_nearest(Vector(c + d * .12))
            q, t = np.array(h[0]), self.T[h[2]]; e = self.at[t]; k = np.maximum(1e-4, np.linalg.norm(np.cross(np.roll(e, -1, 0) - q, np.roll(e, -2, 0) - q), axis=1)); k /= k.sum(); P.append(q); N.append(k @ self.n[t]); Ws.append(k @ self.W[t] if self.hold is None else self.hold); ok.append(good)
        s = A.shape; self.ok = np.array(ok).reshape(s); return np.array(P).reshape(*s, 3), unit(np.array(N)).reshape(*s, 3), np.array(Ws).reshape(*s, 21)
class Pot:
    """round the head: heights below 0 are metres under the brow's line, 0 to 1 the way from there over the crown. more(a, v): metres further out there"""
    def __init__(self, h, y0, top, grow=.017, square=2.2, more=lambda a, v: 0): self.h, self.y0, self.top, self.grow, self.e, self.more = h, y0, top, grow, square, more
    def raw(self, a, v):
        h, r = self.h, np.radians(a); q = np.clip(v, 0, 1) * math.pi / 2; s, c = np.sin(q) ** (2 / self.e), np.cos(q) ** (2 / self.e); g = self.grow + np.vectorize(lambda x, y: float(self.more((x + 180) % 360 - 180, y)))(a, v); return np.stack([np.sin(r) * (h.x + g) * c, self.y0 + np.minimum(v, 0) + (self.top - self.y0) * s, h.z + np.cos(r) * (h.d + g) * c], -1)
    def pt(self, A, Y):
        A, Y = np.broadcast_arrays(np.asarray(A, float), np.asarray(Y, float)); P = self.raw(A, Y); y = np.where(Y > .96, .96, Y); e = np.where(y > 0, .02, .002); n = unit(np.cross(self.raw(A + 1, y) - self.raw(A - 1, y), self.raw(A, y + e) - self.raw(A, y - e))); n *= np.sign(np.sum(n * (P - [0, self.y0 - .05, self.h.z]), -1, keepdims=True)); self.ok = np.ones(A.shape, bool); return P, n, np.broadcast_to(on('Head'), (*A.shape, 21))


# ---- what is laid there

def wound(g, P, N, T, mat, w, tint=1.0, uv=None):
    """triangles turned the way N looks"""
    P, N, T = P.reshape(-1, 3), N.reshape(-1, 3), np.asarray(T); f = np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]]); bad = np.sum(f * N[T].mean(1), 1) < 0; T = np.where(bad[:, None], T[:, ::-1], T); g.add(P, uv if uv is not None else P[:, :2], T, mat, tint, False, *([] if w is None else [w.reshape(-1, 21)]))
def strip(g, P, N, w, size, mat, closed=False, prof=EDGE, tint=1.0):
    """a border along a line on a surface. size: across it and how thick, one pair or one a point"""
    n, m = len(P), len(prof); d = np.roll(P, -1, 0) - np.roll(P, 1, 0) if closed else np.gradient(P, axis=0); d = unit(d); X = unit(np.cross(d, N)); s = np.asarray(size, float); s = np.broadcast_to(s, (n, 2)) if s.ndim == 1 else s
    A = P[:, None] + N[:, None] * prof[None, :, :1] * s[:, None, 1:] / 2 + X[:, None] * prof[None, :, 1:] * s[:, None, :1] / 2; O = A - P[:, None] + 1e-6 * N[:, None]; L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; U = np.arange(m) * .006; uv = np.stack(np.broadcast_arrays(U[None], L[:, None]), -1).reshape(-1, 2); T = []
    k = n if closed else n - 1; i, j = np.meshgrid(np.arange(k), np.arange(m), indexing='ij'); a, b = (i * m + j).ravel(), (i * m + (j + 1) % m).ravel(); c, e = ((i + 1) % n * m + j).ravel(), ((i + 1) % n * m + (j + 1) % m).ravel(); T = np.concatenate([np.stack([a, b, e], 1), np.stack([a, e, c], 1)])
    # every side looks away from the line, not only its corners
    f = np.cross(A.reshape(-1, 3)[T[:, 1]] - A.reshape(-1, 3)[T[:, 0]], A.reshape(-1, 3)[T[:, 2]] - A.reshape(-1, 3)[T[:, 0]]); flip = np.sum(f * O.reshape(-1, 3)[T].mean(1)) < 0; W_ = np.repeat(w, m, 0) if w is not None else None; g.add(A.reshape(-1, 3), uv, T, mat, tint, flip, W_); g.g -= 1
    if not closed:
        for q, z in ((0, -d[0]), (n - 1, d[-1])): t = np.array([(0, x, x + 1) for x in range(1, m - 1)]); wound(g, A[q], np.broadcast_to(z, (m, 3)), t, mat, None if w is None else np.repeat(w[q:q + 1], m, 0), tint); g.g -= 1
    g.g += 1
def grid(S, A, Y, off, n):
    """points of a plate: A its left and right border (each a number or f(u)), Y its lower and upper (f(v)); u runs up, v across, off(u, v) is how far it stands off"""
    U, V_ = np.linspace(0, 1, n[0]), np.linspace(0, 1, n[1]); a = np.array([[say(A[0], u) + (say(A[1], u) - say(A[0], u)) * v for v in V_] for u in U]); y = np.array([[say(Y[0], v) + (say(Y[1], v) - say(Y[0], v)) * u for v in V_] for u in U]); P, N, w = S.pt(a, y); o = np.array([[say(off, u, v) for v in V_] for u in U]); return P + N * o[..., None], N, w
def sheet(g, P, N, w, mat, thick=0.0, tint=1.0):
    n, m = P.shape[:2]; I = np.arange(n * m).reshape(n, m); T = np.concatenate([np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, 1:], I[1:, :-1]], -1).reshape(-1, 3)]); uv = np.stack(np.broadcast_arrays(np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2).max(0))][None], np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2).max(1))][:, None]), -1).reshape(-1, 2); wound(g, P, N, T, mat, w, tint, uv)
    if thick: wound(g, P - N * thick, -N, T, mat, w, .5, uv)
def border(P, N, w, which):
    """the points along an edge of a plate, or round all of it"""
    pick = dict(b=(0, slice(None)), t=(-1, slice(None)), l=(slice(None), 0), r=(slice(None), -1)); f = lambda Q: Q[pick[which]] if which in pick else np.concatenate([Q[0], Q[1:, -1], Q[-1, -2::-1], Q[-2:0:-1, 0]]); return f(P), f(N), f(w)
def panel(g, S, A, Y, off, mat, trim=None, edges='o', n=(5, 9), thick=.005, size=(.009, .006), tint=1.0, rivets=(), stud='tier_trim', r=.0045):
    """a plate with borders: edges o all round, or of t b l r. rivets: (u, v) of each"""
    P, N, w = grid(S, A, Y, off, n); shut = say(A[1], .5) - say(A[0], .5) >= 359.9; sheet(g, P, N, w, mat, thick if edges != 'o' else 0, tint)
    for e in edges if trim else '':
        q = border(P, N, w, e); c = e == 'o' or shut and e in 'tb'; q = [x[:-1] for x in q] if shut and e in 'tb' else q; q = list(q)
        if c: d = np.linalg.norm(np.roll(q[0], -1, 0) - q[0], axis=1); q = [x[d > 1e-5] for x in q]
        strip(g, q[0] - q[1] * thick * .4, *q[1:], size, trim, c)
    for u, v in rivets: i, j = u * (n[0] - 1), v * (n[1] - 1); i0, j0 = min(int(i), n[0] - 2), min(int(j), n[1] - 2); i, j = i - i0, j - j0; mix = lambda Q: (Q[i0, j0] * (1 - i) + Q[i0 + 1, j0] * i) * (1 - j) + (Q[i0, j0 + 1] * (1 - i) + Q[i0 + 1, j0 + 1] * i) * j; g.hang(mix(w)); g.rivet(mix(P), unit(mix(N)), r, stud, 6)
    return P, N, w
def line(g, S, way, off, size, mat, closed=False, steps=1, prof=EDGE, tint=1.0):
    """a raised line through (degrees, height) points of a surface"""
    q = curve([V(*p, 0) for p in way], steps)[:, :2] if steps > 1 else np.array(way, float); P, N, w = S.pt(q[:, 0], q[:, 1]); s = np.asarray(size, float)
    if s.ndim == 2 and len(s) != len(P): k = np.linspace(0, len(s) - 1, len(P)); s = np.stack([np.interp(k, np.arange(len(s)), s[:, i]) for i in (0, 1)], 1)
    strip(g, P + N * np.array([say(off, *x) for x in q])[:, None], N, w, s, mat, closed, prof, tint)
def dress(g, P, w, f):
    """whatever f makes takes, corner by corner, the bones of the nearest of these points"""
    n0 = len(g.at); f(); tree = cKDTree(P.reshape(-1, 3)); w = w.reshape(-1, 21)
    for i in range(n0, len(g.at)): g.w[i] = w[tree.query(g.at[i])[1]]
def cap(g, at, out, along, size, mat, trim, p=2.0, q=2.0, shape=None, ridge=0.0, rows=6, n=20, rim=.009, bend=0.0, tint=1.0, inside=False, cut=1.0):
    """A shield for a joint: half its width, half its length (along), how high it stands. p, q: how square its outline and its section are; shape(angle): how far its outline reaches, 0 towards its side, 90 along; ridge: a keel along it; cut: where it ends, 1 at its foot, less while it still stands high, so that what lies under it shows (a number, or cut(angle))"""
    w, l, h = size; a = np.arange(n + 1) * 2 * math.pi / n; c, s = np.cos(a), np.sin(a); R = 1 / (np.abs(c) ** p + np.abs(s) ** p) ** (1 / p); k = np.array([say(shape, math.degrees(x)) for x in a]) if shape else np.ones(n + 1); A, m = [], []
    end = np.array([math.asin(min(1, say(cut, math.degrees(x)))) for x in a])
    for u in np.linspace(0, 1, rows): f = np.sin(end * u); z = h * (1 - np.minimum(f, 1) ** q) ** (1 / q); x, y = c * R * k * f * w, s * R * k * f * l; A.append(np.stack([x, y, z + ridge * np.maximum(0, 1 - np.abs(x) / (.45 * w)) * (1 - .4 * f) - bend * (np.abs(y) / l) ** 2], 1))
    A = np.array(A); I = np.arange(rows * (n + 1)).reshape(rows, n + 1); T = np.concatenate([np.stack([I[:-1, :-1], I[1:, 1:], I[:-1, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, :-1], I[1:, 1:]], -1).reshape(-1, 3)])
    z = unit(np.array(out, float)); y = np.array(along, float); y = unit(y - z * (y @ z)); M = np.stack([np.cross(y, z), y, z], 1); P = A @ M.T + at; mid = P.reshape(-1, 3).mean(0) - z * h; N = unit(P - mid); g.add(P.reshape(-1, 3), A.reshape(-1, 3)[:, :2], T, mat, tint)
    if inside: g.add((mid + (P - mid) * .94).reshape(-1, 3), A.reshape(-1, 3)[:, :2], T[:, ::-1], mat, .42)
    if trim: E = P[-1, :-1]; strip(g, E, unit(N[-1, :-1] + z * .6), None, (rim, rim), trim, True)
    return lambda x, y_: (lambda f: at + M @ V(x * w, y_ * l, h * max(0, 1 - f ** q) ** (1 / q) + ridge * max(0, 1 - abs(x) / .45) - bend * y_ * y_))(min(1, (abs(x) ** p + abs(y_) ** p) ** (1 / p))), M          # where a point of it lies
def horn(g, way, thick, mat, n=8, steps=4, tint=1.0): g.sweep(curve(way, steps), ROUND(n), thick, mat, side=None, tint=tint)
def chain(g, P, mat='black', size=(.020, .013), wire=.0042):
    """links along a line of points; returns nothing"""
    L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; n = max(2, int(L[-1] / (size[0] * .72))); at = np.stack([np.interp(np.linspace(0, L[-1], n), L, P[:, i]) for i in range(3)], 1); d = unit(np.gradient(at, axis=0)); c, a = P.mean(0), np.arange(6) * math.pi / 3
    for i, (p, t) in enumerate(zip(at, d)): B_ = basis(t, V(0, 1, .2)) @ turn((0, 0, 1), 45 + 90 * (i % 2)); g.sweep([p + B_ @ V(math.sin(x) * size[1] / 2, 0, math.cos(x) * size[0] / 2) for x in a], ROUND(3), wire, mat, side=None, closed=True)


# ---- the body under a set

class Kit:
    """a rider's body and its surfaces. Heights on the trunk are metres above the hips, on a body as tall as the man's; on a limb 0 is its joint and 1 the next"""
    def __init__(k, b, mail, seat=None, push=.004):
        k.g, k.b, k.J = g, b, J = Suit(b), b, b.joints; k.hip, k.H = J[0][1], (J[3][1] - J[0][1]) / .507; k.sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T; k.lining(mail, push); mid = lambda v: V(0, k.y(v), J[2][2] * .5 + .012); look = lambda a: V(math.sin(a), 0, math.cos(a)); arms = b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R', 'UpperArm.L', 'UpperArm.R')
        # hips and trunk in one, the hollow of the seat drawn over
        c = b.cut(y - (k.hip - .20), J[3][1] - .02 - y, .45 - arms); c.relax(10, .5); q = c.at; d = np.abs(q[:, 0]); back = (q[:, 2] < J[0][2] - .02) & (q[:, 1] < k.hip + .10)
        for i in np.nonzero(back & (d < .045))[0]: near = back & (np.abs(q[:, 1] - q[i, 1]) < .012) & (d > .035) & (d < .060); q[i, 2] = min(q[i, 2], q[near, 2].min() + .10 * max(0, .045 - d[i])) if near.any() and q[i, 1] > k.hip - .11 else q[i, 2]
        c.relax(25, .5); outside(b, c, .002, 2); k.core = Round(c, mid, look)
        # what is laid over the seat: one smooth curve from side to side, that stays with the hips when the thighs come up
        e = Piece(c.at.copy(), c.quads, c.uv, c.W.copy()); e.tag = np.zeros(len(e.at)); q = e.at; behind = q[:, 2] < J[0][2]
        for i in np.nonzero(behind & (np.abs(q[:, 0]) < .075) & (q[:, 1] < k.hip + .10))[0]: near = behind & (np.abs(c.at[:, 1] - q[i, 1]) < .014) & (np.abs(c.at[:, 0]) < .095); q[i, 2] = min(q[i, 2], c.at[near, 2].min() - .004)
        e.relax(20, .5); f = smooth(75, 115, np.degrees(np.abs(np.arctan2(q[:, 0], q[:, 2] - J[0][2]))))[:, None]; e.W = e.W * (1 - f) + on('Hips') * f; k.seat = Round(e, mid, look)
        if seat: s = Piece(c.at.copy(), c.quads[(c.at[c.quads][:, :, 1] < k.y(.085)).all(1) & (c.at[c.quads][:, :, 1] > k.hip - .155).all(1)], c.uv[(c.at[c.quads][:, :, 1] < k.y(.085)).all(1) & (c.at[c.quads][:, :, 1] > k.hip - .155).all(1)], c.W); s.tag = np.zeros(len(c.at)); s.push(.0055); g.fit(s, seat)
        k.limbs = {}
        for s, sx in (('L', -1), ('R', 1)):
            for kind in ('UpperArm', 'LowerArm', 'UpperLeg', 'LowerLeg'):
                i = B[f'{kind}.{s}']; a, e = J[i], b.ends[i]; d = unit(e - a); L = np.linalg.norm(e - a); perp = lambda v, d=d: unit(v - d * (v @ d))
                if kind == 'UpperArm': r0, r1 = perp(V(sx, .5, 0)), perp(V(0, 0, 1.))
                elif kind == 'LowerArm': r0 = perp(np.cross(np.cross(d, unit(J[B['UpperArm.' + s]] - a)), d) * -1 + V(sx * .5, 0, -.8)); r1 = unit(np.cross(d, r0)) * -sx
                else: r0, r1 = perp(V(0, 0, 1.)), perp(V(sx, 0, 0.))
                t = b.along(f'{kind}.{s}'); near = b.weight(*[f'{n}.{s}' for n in SIDE[kind] if n != 'Hips'], *(['Hips'] if kind == 'UpperLeg' else [])); p = b.cut(np.where(near > .5, .2, -.2), np.where(x * sx > .004, .2, -.2), t + .22, 1.12 - t); p.relax(12, .5); outside(b, p, .002, 2)
                r = k.limbs[kind, s] = Round(p, lambda y, a=a, v=e - a: a + v * y, lambda q, r0=r0, r1=r1: r0 * math.cos(q) + r1 * math.sin(q), on(f'{kind}.{s}')); r.a, r.e, r.d, r.r0, r.r1, r.L, r.sx, r.s = a, e, d, r0, r1, L, sx, s
    def lining(k, mat, push):
        """mail from neck to ankles, left out where closed plates lie over it anyway"""
        b, J = k.b, k.J; x, y, z = b.at.T; neck = J[3][1]; collar = neck + .012 - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar); hand, foot, arm = b.weight('Hand.L', 'Hand.R'), b.weight('Foot.L', 'Foot.R', 'Toe.L', 'Toe.R'), b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R', 'UpperArm.L', 'UpperArm.R'); holes = [np.where(arm > .3, .1, np.maximum(k.y(.12) - y, y - k.y(.36)))]
        for kind, a, e in (('UpperLeg', .36, .74), ('LowerLeg', .26, .74), ('UpperArm', .45, .72), ('LowerArm', .32, .74)): t, w = limb(b, kind); holes.append(np.where(w > .6, np.maximum(a - t, t - e) * .3, .1))
        p = b.cut(collar, .5 - hand, np.where(foot > .3, y - .085, .1), *holes); p.relax(10, .5); p.push(push); k.g.fit(p, mat)
    def y(k, v): return k.hip + v * k.H
    def cuirass(k, push, low=.055, collar=0.0, mat='tier', trim='tier_trim', wide=.012, open=False):
        """breast and back in one; what follows is laid on it. open: with a rim round the neck, which would stick out of a closed helm"""
        p = trunk(k.b, k.y(low), k.J[3][1] - .026, push, relax=70, inside=.97); edge(k.b, p, .0045, wide, .014, collar); p.tag[np.abs(p.at[:, 0]) > k.sh * .60] *= np.abs(p.at[np.abs(p.at[:, 0]) > k.sh * .60, 1] - k.y(low)) < .03; top = (p.at[p.quads][:, :, 1] > k.J[3][1] - .022).all(1) & (np.abs(p.at[p.quads][:, :, 0]) < .11).all(1); top &= not open; p.quads, p.uv = p.quads[~top], p.uv[~top]; k.g.fit(p, mat, trim); k.chest = Round(p, k.core.mid, k.core.look); c = V(0, k.y(.30), k.J[2][2] * .5 + .012); k.yoke = Round(p, None, None, None, lambda a, e: (c, k.core.look(math.radians(a)) * math.cos(math.radians(e)) + UP * math.sin(math.radians(e)))); return p
    def each(k):
        for s, sx in (('L', -1), ('R', 1)): yield s, sx, *(k.limbs[n, s] for n in ('UpperArm', 'LowerArm', 'UpperLeg', 'LowerLeg'))
    def shoulder(k, s): return lambda i=0: k.g.hang(W(**{'Shoulder_' + s: .45 - .18 * i, 'UpperArm_' + s: .55 + .18 * i}))
    def fist(k, s): return k.b.palm[s]
def lame(k, S, lo, hi, off, mat='tier', trim='tier_trim', flare=.007, front=0.0, n=(3, 37), part=(0, 360), dent=None, size=(.008, .006), edges='b', **how):
    """a hoop that stands off below, over the next one. front: how much its lower edge rises ahead, so that thighs can come up; dent(degrees): more of that"""
    a = lambda v: part[0] + (part[1] - part[0]) * v; rise = lambda v: lo + front * max(0, math.cos(math.radians(a(v)))) ** 1.5 + (dent(a(v)) if dent else 0); return panel(k.g, S, part, (rise, hi), lambda u, v: off + flare * (1 - u), mat, trim, edges, n, .005, size, **how)
def tube_plate(k, S, t0, t1, off, mat='tier', trim='tier_trim', n=(6, 19), more=None, size=(.010, .009), edges='tb', part=(0, 360)):
    """a plate closed round a limb"""
    return panel(k.g, S, part, (t0, t1), lambda u, v: off + (more(u, part[0] + (part[1] - part[0]) * v) if more else 0), mat, trim, edges, n, 0, size)
keel = lambda a, wide, at=0: max(0, 1 - abs((a - at + 180) % 360 - 180) / wide)
wave = lambda a, n, sharp=1: abs(((a * n / 360) % 1) * 2 - 1) ** sharp                  # 0 and 1 in turn, n times round
def lead(g, P, N, w, u, v): n = P.shape; i, j = int(round(u * (n[0] - 1))), int(round(v * (n[1] - 1))); g.hang(w[i, j]); return P[i, j], N[i, j]


# ---- adamant

def plate14(b):
    k = Kit(b, 'mail#59655C'); g, J = k.g, k.J; k.cuirass(.011, .085, .012, wide=.014); T, C = k.chest, k.core
    # breast: one slab with cut corners, thick at its edge; the belly in broad bars
    panel(g, T, (lambda u: -62 + 24 * max(0, u - .45) / .55, lambda u: 62 - 24 * max(0, u - .45) / .55), (.205, .400), lambda u, v: .013 + .004 * keel((v - .5) * 120, 18), 'tier', 'tier_trim', 'o', (7, 13), .010, (.016, .012), rivets=[(.10, v) for v in (.10, .30, .70, .90)] + [(.90, .16), (.90, .84)], r=.0065)
    line(g, T, [(0, t) for t in (.212, .25, .29, .33, .37, .393)], .018, (.026, .014), 'tier_trim')
    P, N, w = T.pt([0], [.322]); g.hang(w[0]); M = basis(N[0]); g.box((.074, .074, .018), P[0] + N[0] * .026, 'tier_trim', M, .005); g.box((.050, .050, .014), P[0] + N[0] * .032, 'tier', M, .004); g.rivet(P[0] + N[0] * .040, N[0], .011, 'tier_trim', 8)
    # the back: two slabs, a yoke over them, and a bar down the middle that lies flat
    for sx in (-1, 1): panel(g, T, (180 - sx * 6, 180 - sx * 58) if sx > 0 else (186, 238), (.200, .306), .011, 'tier', 'tier_trim', 'o', (4, 7), .009, (.013, .010), rivets=[(.13, .15), (.13, .85), (.87, .15), (.87, .85)], r=.0065)
    panel(g, T, (lambda u: 122 + 14 * u, lambda u: 238 - 14 * u), (.318, .386), .008, 'tier', 'tier_trim', 'o', (4, 13), .007, (.012, .008), rivets=[(.5, v) for v in (.10, .30, .70, .90)], r=.0065)
    for i in range(3): lame(k, C, .150 - .045 * i, .208 - .045 * i, .016 + .003 * i, flare=.010, n=(3, 33), size=(.012, .009))
    panel(g, C, (0, 360), (.052, .088), .026, 'dark_leather', 'leather', 'tb', (3, 33), .006, (.006, .005)); P, N, w = C.pt([0], [.070]); g.hang(w[0]); g.box((.075, .056, .014), P[0] + N[0] * .032, 'tier_trim', basis(N[0]), .005); g.box((.046, .030, .012), P[0] + N[0] * .037, 'tier', basis(N[0]), .004)
    # skirt of slabs, higher ahead; over the seat they lie close
    lame(k, C, .004, .060, .018, flare=.012, front=.026, n=(4, 37), size=(.013, .010))
    for i, a in enumerate((-150, -110, -70, 70, 110, 150)): P, N, w = C.pt([a], [.030]); g.hang(w[0]); g.rivet(P[0] + N[0] * .026, N[0], .0065, 'tier_trim', 6)
    for i in (1, 0): panel(g, k.seat, (88, 272), (-.082 + .046 * i, -.026 + .046 * i), lambda u, v, i=i: .012 + .006 * i + .012 * (1 - u), 'tier', 'tier_trim', 'blr', (4, 21), .006, (.012, .009), rivets=[(.35, v) for v in (.06, .28, .5, .72, .94)], r=.006)
    lap(k, -.062, size=(.012, .009))
    foot = feet(k)
    for s, sx, ua, la, ul, ll in k.each():
        # thigh: a square tasset of three bars, the plate under it, a box of a knee
        for i in range(3): t = .10 + .115 * i; panel(g, ul, (-48, 78), (t + .135, t), lambda u, v, i=i: .017 + .010 * (1 - u) + .002 * (2 - i) + .008 * smooth(.5, 1, v) * (i == 0), 'tier', 'tier_trim', 'blr', (3, 8), .006, (.012, .010), rivets=[(.45, .10), (.45, .90)], r=.006)
        tube_plate(k, ul, .24, .84, .009, edges='t', more=lambda u, a: .006 * keel(a, 50) ** .5); tube_plate(k, ll, .13, .85, .009, more=lambda u, a: .008 * keel(a, 40) ** .4 + .004 * (abs(u - .5) > .4), size=(.013, .011))
        panel(g, ll, (-30, 30), (.24, .74), .021, 'tier', 'tier_trim', 'o', (4, 5), .006, (.010, .008), rivets=[(.1, .5), (.9, .5)], r=.006); panel(g, ll, (150, 210), (.20, .70), .012, 'tier', 'tier_trim', 'o', (4, 5), .005, (.009, .007))
        e = ul.e; g.hang('UpperLeg.' + s); cap(g, e + V(0, .004, .006), V(sx * .10, .05, 1), ul.d, (.058, .064, .064), 'tier', 'tier_trim', 4.5, 3.2, rim=.013, rows=5); g.box((.030, .070, .012), e + V(sx * .006, .004, .071), 'tier_trim', basis(V(sx * .1, .05, 1)), .004); g.hang(W(**{'UpperLeg_' + s: .5, 'LowerLeg_' + s: .5})); cap(g, e + V(sx * .048, 0, -.004), V(sx, 0, .1), ul.d, (.036, .040, .016), 'tier', 'tier_trim', 5, 3, rows=4, n=16)
        # shoulder: three slabs like roof tiles, and a wall beside the neck
        hang = k.shoulder(s); a, d = ua.a, ua.d; o = unit(V(sx, .75, 0))
        f, M = pauldron(k, s, ua, (.006, -.004, 0), (.070, .092, .086), ((.14, .40), (.32, .58), (.50, .74)), 4.5, 4.0, .84, rim=.014, off=.026, span=100)
        hang(0); f, M = cap(g, a + d * .006 + o * .006, unit(o + d * .12), V(0, 0, 1), (.052, .066, .086), 'tier', 'tier_trim', 5, 4, rim=.010, rows=5, cut=.9); [g.rivet(f(x, y), M[:, 2], .008, 'tier_trim', 6) for x in (-.62, .62) for y in (-.62, .62)]
        ring = [V(sx * (k.sh * .66 + .012 * math.cos(q)) , a[1] + .050 + .003 * math.cos(q * 2), a[2] + .072 * math.sin(q)) for q in np.radians(np.linspace(-34, 82, 9))]; hang(-.3); P = np.array([[p + V(sx * (.012 * math.sin(h * 2.2)), h * .062 - .012, 0) for p in ring] for h in (0, .5, 1)]); N = np.broadcast_to(V(sx, 0, 0), P.shape); sheet(g, P, N, np.broadcast_to(g.now, (3, 9, 21)), 'tier', .007); q = border(P, N, np.broadcast_to(g.now, (3, 9, 21)), 'o'); strip(g, q[0] - q[1] * .0035, q[1], q[2], (.012, .012), 'tier_trim', True)
        tube_plate(k, ua, .34, .80, .009, n=(4, 17)); tube_plate(k, la, .18, .86, .009, more=lambda u, a: .013 * max(0, .35 - u) / .35 + .005 * keel(a, 60) ** .5, size=(.013, .010), n=(6, 17))
        e, back = la.a, la.r0; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); cap(g, e + back * .008, back, la.d, (.042, .046, .044), 'tier', 'tier_trim', 4.5, 3, rows=5, n=16, rim=.011)
        gauntlet(k, s, sx, (.038, .044, .020), 4.5); sabaton(k, foot[s], off=.007, size=(.011, .010))
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); return g
def pauldron(k, s, ua, at, size, lames=((.12, .36), (.27, .50), (.41, .62)), p=2.0, q=3.0, cut=.82, shape=None, dent=None, off=.021, rim=.010, lean=.12, span=104, mat='tier', trim='tier_trim', n=24, **how):
    """a cap over the joint, and below it lames round the arm, each under the one above. dent(degrees, lame): how much further a lame reaches there (0 outside, 90 ahead, -90 behind)"""
    g, sx = k.g, ua.sx; o = unit(V(sx, .75, 0))
    for i, (t0, t1) in enumerate(lames): panel(g, ua, (-span, span), (lambda v, i=i: t1 + (dent((v * 2 - 1) * span, i) if dent else 0), t0), lambda u, v, i=i: off - .0035 * i + .009 * (1 - u), mat, trim, 'b', (3, 15), .005, (rim * .95, rim * .8))
    k.shoulder(s)(0); return cap(g, ua.a + ua.d * at[0] + o * at[1] + V(0, 0, at[2]), unit(o + ua.d * lean), V(0, 0, 1), (size[0] / cut, size[1] * 1.04, size[2]), mat, trim, p, q, shape, rows=8, n=n, rim=rim, inside=True, cut=lambda t: 1 - (1 - cut) * smooth(-.35, .75, -math.cos(math.radians(t)) * sx) - .02, **how)
def lap(k, lo, off=.010, dent=lambda a: 0, trim='tier_trim', mat='tier', size=(.009, .008)):
    """the plate below the belly, that folds with the thighs"""
    return panel(k.g, k.core, (-84, 84), (lambda v: lo + dent((v - .5) * 168), .045), lambda u, v: off + .004 * u, mat, trim, 'blr' if trim else '', (6, 17), .005, size)
def feet(k):
    """the boots as a surface: 0 on top and 90 outside; 0 below the ankle, 1 the ball, 1.6 the tip"""
    p, _ = shoes(k.b); p.push(.002); out = {}
    for s, sx in (('L', -1), ('R', 1)): m = p.at[p.quads][:, :, 0].mean(1) * sx > 0; q = Piece(p.at, p.quads[m], p.uv[m], p.W); q.tag = np.zeros(len(p.at)); a, e = k.J[B['Foot.' + s]], k.J[B['Toe.' + s]]; out[s] = Round(q, lambda y, a=a, e=e: V(a[0] + (e[0] - a[0]) * y, .026, a[2] + (e[2] - a[2]) * y), lambda t, sx=sx: UP * math.cos(t) + V(sx, 0, 0) * math.sin(t))
    return out
def gauntlet(k, s, sx, size, p, shape=None, knuckle='tier_trim', claw=None):
    """a plate over the back of the hand, a row over the knuckles; claw: what stands out of those"""
    g = k.g; h, ah, ac, pm = k.fist(s); g.hang('Hand.' + s); cap(g, h + ah * .038 - pm * .012, -pm, ah, size, 'tier', 'tier_trim', p, 2.6, shape, rows=4, n=14, rim=.008)
    for i in range(4):
        c = h + ah * (.074 - .004 * abs(i - 1.3)) - pm * .010 + ac * (.026 - .0175 * i); g.ball(c, (.0095, .0095, .012), knuckle, n=8, m=basis(ah))
        if claw: g.sweep([c - pm * .004, c - pm * .016 + ah * .010, c - pm * .020 + ah * .026], ROUND(6), [.013, .009, .001], claw, side=None)
def sabaton(k, S, dent=lambda a: 0, off=.005, size=(.008, .008), toe=.0, rows=((.10, .46), (.38, .76), (.68, 1.06)), mat='tier', trim='tier_trim'):
    """lames over the foot, each over the one ahead of it, and a cap on the toes"""
    panel(k.g, S, (-86, 86), (lambda v: 1.0 + 0 * v, 1.52), lambda u, v: off + toe * keel((v - .5) * 172, 40), mat, trim, 't', (5, 11), .004, size)
    for i, (a, e) in enumerate(rows[::-1]): panel(k.g, S, (-82, 82), (lambda v, e=e: e + dent((v - .5) * 164), a), lambda u, v, i=i: off + .001 + .0022 * i + .005 * (1 - u) + toe * keel((v - .5) * 172, 40), mat, trim, 'b', (3, 11), .004, size)

def frame(g, S, pts, off, mat, size, dark='soot', deep=.0012, n=5):
    """a dark opening, laid on, with a raised border; pts: (degrees, height) of its outline from the left, lower row and upper row of one length"""
    lo, hi = (np.array(x, float) for x in pts); A = np.array([lo[:, 0] + (hi[:, 0] - lo[:, 0]) * t for t in np.linspace(0, 1, 3)]); Y = np.array([lo[:, 1] + (hi[:, 1] - lo[:, 1]) * t for t in np.linspace(0, 1, 3)]); P, N, w = S.pt(A, Y); P = P + N * (off + deep); sheet(g, P, N, w, dark); q = border(P, N, w, 'o'); d = np.linalg.norm(np.roll(q[0], -1, 0) - q[0], axis=1); mat and strip(g, *[x[d > 1e-5] for x in q], size, mat, True)
def helm14(b):
    """a great helm: flat on top, a cross over the face"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r = h.r; y0 = h.eye[1] + r * 1.7; low = h.chin - .034 - y0; S = Pot(h, y0, h.top + .020, .021, 6.5, lambda a, v: .024 * keel(a, 75) ** .8 * (1 if v < .02 else .7) + .006 * (v < -.05)); f = lambda t: t - y0
    panel(g, S, (0, 360), (low, -.004), .0, 'tier', 'tier_trim', 'b', (6, 37), .006, (.016, .012)); P, N, w = grid(S, (0, 360), (0, 1), .001, (9, 37)); sheet(g, P, N, w, 'tier'); line(g, S, [(a, .55) for a in range(0, 360, 12)], .001, (.013, .010), 'tier_trim', True)
    slit0, slit1 = f(h.eye[1] - r * .45), f(h.eye[1] + r * .55)
    for s in (-1, 1): x = np.linspace(7, 66, 7) * s; frame(g, S, ([(a, slit0) for a in x], [(a, slit1) for a in x]), .002, 'tier_trim', (.009, .010))
    line(g, S, [(0, t) for t in (low, low * .6, slit0, slit1, .0, .12, .3)], .004, (.022, .012), 'tier_trim'); line(g, S, [(a, slit0 - .020) for a in range(-84, 85, 12)], .003, (.017, .011), 'tier_trim')
    line(g, S, [(a, -.002) for a in range(0, 360, 10)], .003, (.017, .012), 'tier_trim', True)
    for a in (-150, -120, -90, 90, 120, 150, 180): P, N, _ = S.pt([a], [-.002]); g.rivet(P[0] + N[0] * .008, N[0], .0065, 'tier', 6)
    for s in (-1, 1):
        for i in range(2):
            for j in range(4): a, t = s * (16 + 13 * j), slit0 - .044 - .024 * i; P, N, _ = S.pt([a], [t]); g.box((.009, .013, .003), P[0] + N[0] * .001, 'soot', basis(N[0]), .001)
        P, N, _ = S.pt([s * 90], [slit0 - .020]); g.lathe([(.026, 0), (.026, .008), (.014, .013), (0, .013)], P[0], N[0], 6, 'tier_trim')
    for a in (150, 180, 210): line(g, S, [(a, t) for t in (low, low * .5, -.01)], .002, (.012, .008), 'tier_trim')          # ribs behind
    collar(g, b, 'mail#59655C'); return g


# ---- rune

RUNE = [((-.5, -1), (-.5, 1)), ((-.5, 1), (.5, .35)), ((.5, .35), (-.5, -.15)), ((-.5, -.15), (.5, -1))]
def mark(g, at, M, size, mat='tier_trim', lines=RUNE):
    """a letter of strokes; M: columns right, up, out"""
    for a, e in lines: a, e = (at + M @ V(q[0] * size * .62, q[1] * size * .5, 0) for q in (a, e)); g.sweep([a, e], SQUARE(.3), (size * .16, .006), mat, side=np.cross(M[:, 2], e - a))
def inlay(g, P, N, w, at, size, sx, mat='tier_trim', lines=RUNE):
    """the same laid into a plate: at and size as shares of its height and width"""
    n, m = P.shape[:2]
    def on_(Q, u, v): i, j = u * (n - 1), v * (m - 1); i0, j0 = min(int(i), n - 2), min(int(j), m - 2); i, j = i - i0, j - j0; return (Q[i0, j0] * (1 - i) + Q[i0 + 1, j0] * i) * (1 - j) + (Q[i0, j0 + 1] * (1 - i) + Q[i0 + 1, j0 + 1] * i) * j
    for a, e in lines: q = [(at[0] + size[0] * (a[1] + (e[1] - a[1]) * t) / 2, at[1] + sx * size[1] * (a[0] + (e[0] - a[0]) * t) / 2) for t in np.linspace(0, 1, 5)]; X, Y, Z = (np.array([on_(Q, *x) for x in q]) for Q in (P, N, w)); strip(g, X + unit(Y) * .002, unit(Y), Z, (.0085, .007), mat)
def plate15(b):
    k = Kit(b, 'mail#4F6A74'); g, J = k.g, k.J; k.cuirass(.010, .070, .012, wide=.010); T, C = k.chest, k.core
    # breast: a keel, its lower edge drawn to a point, two lines that sweep from the arms to it
    dip = lambda v: .262 - .070 * keel((v - .5) * 130, 65) ** 1.3
    panel(g, T, (lambda u: -66 + 27 * max(0, u - .4) / .6, lambda u: 66 - 27 * max(0, u - .4) / .6), (dip, .408), lambda u, v: .007 + .016 * keel((v - .5) * 130, 26) * math.sin(math.pi * min(1, .25 + u * .8)), 'tier', 'tier_trim', 'o', (9, 21), .006, (.013, .011))
    for s in (-1, 1): line(g, T, [(s * 40, .388), (s * 32, .345), (s * 17, .305), (s * 5, .262)], lambda a, y: .010 + .016 * keel(a, 26), [(.004, .008), (.011, .010), (.011, .010), (.004, .010)], 'tier_trim', steps=4)
    P, N, w = T.pt([0], [.352]); g.hang(w[0]); g.lathe([(.024, 0), (.024, .006), (.017, .009), (.017, .007), (0, .007)], P[0] + N[0] * .016, N[0], 8, 'tier_trim'); g.ball(P[0] + N[0] * .024, (.015, .015, .009), 'plain#BFF6FF', n=8, m=basis(N[0]))
    # waist: a plackart of three points that overlap downwards
    for i in range(3): lame(k, C, .160 - .040 * i, .222 - .044 * i, .013 + .002 * i, flare=.006, dent=lambda a: -.024 * keel(a, 40) - .018 * keel(a, 36, 180), n=(4, 41), size=(.008, .007))
    # back: two blades of plate, wings folded over the spine
    for sx in (-1, 1):
        a = lambda x, sx=sx: 180 - sx * x; panel(g, T, (a(3), a(60)), (lambda v: .235 - .030 * (1 - v) + .055 * v, lambda v: .384 - .010 * v), lambda u, v: .006 + .005 * math.sin(math.pi * v), 'tier', 'tier_trim', 'o', (7, 9), .006, (.011, .010))
        line(g, T, [(a(7), .250), (a(24), .300), (a(44), .328), (a(54), .362)], .011, [(.003, .007), (.009, .009), (.009, .009), (.003, .007)], 'tier_trim', steps=4)
    panel(g, C, (0, 360), (.066, .090), .023, 'dark_leather', 'tier_trim', 'tb', (2, 33), .005, (.005, .005))
    P, N, w = C.pt([0], [.078]); g.hang(w[0]); g.plate([(0, .034), (-.026, 0), (0, -.040), (.026, 0)][::-1], .012, 'tier_trim', basis(N[0]), P[0] + N[0] * .030, .004); g.plate([(0, .018), (-.013, 0), (0, -.022), (.013, 0)][::-1], .010, 'tier', basis(N[0]), P[0] + N[0] * .034, .003)
    # skirt: two rows of points, longest at the sides and behind
    pts = lambda n, L: (lambda a: -L * (1 - wave(a + 180 / n, n, .8)))
    lap(k, -.070, dent=lambda a: .050 * abs(a / 84) ** 1.5); lame(k, C, .014, .070, .016, flare=.012, front=.022, dent=pts(8, .022), n=(4, 65), size=(.008, .008))
    for sx in (-1, 1):
        a = lambda x, sx=sx: 180 - sx * x; panel(g, k.seat, (88, 272), (lambda v: -.050 - .040 * math.sin(math.pi * v) ** .8 - .012 * keel((v - .5) * 184, 30), .016), lambda u, v: .012 + .012 * (1 - u) + .006 * keel((v - .5) * 184, 26), 'tier', 'tier_trim', 'blr', (6, 25), .005, (.009, .008)) if sx > 0 else None; line(g, k.seat, [(a(34), .012), (a(30), -.052)], .024, (.007, .006), 'tier_trim', steps=5)
    foot = feet(k)
    for s, sx, ua, la, ul, ll in k.each():
        # thigh: a leaf of a tasset with a keel, a fluted plate below it
        P, N, w = panel(g, ul, (lambda u: 14 - 58 * (1 - (1 - u) ** 2.2) ** .5 - 2, lambda u: 14 + 62 * (1 - (1 - u) ** 2.2) ** .5 + 2), (.50, .08), lambda u, v: .015 + .012 * (1 - u) * .6 + .011 * keel((v - .5) * 120, 22), 'tier', 'tier_trim', 'o', (9, 9), .006, (.010, .009)); inlay(g, P, N, w, (.60, .5), (.34, .40), -sx)
        tube_plate(k, ul, .22, .85, .008, edges='t', more=lambda u, a: .010 * keel(a, 24) + .004 * keel(a, 16, 60) + .004 * keel(a, 16, -60), n=(6, 31)); tube_plate(k, ll, .12, .86, .008, more=lambda u, a: .013 * keel(a, 26) + .007 * max(0, u - .8) * 5 * keel(a, 90), n=(7, 31))
        for x in (62, -62, 180): line(g, ll, [(x * .8 if x < 180 else x, .16), (x if x < 180 else x, .45), (x * .5 if x < 180 else x, .80)], .009, (.006, .006), 'tier_trim', steps=4)
        # knee: a keeled cup, a fan of three points on its outside
        e = ul.e; out = V(sx * .10, .05, 1); g.hang('UpperLeg.' + s); f, M = cap(g, e + V(0, .004, .010), out, ul.d, (.050, .072, .056), 'tier', 'tier_trim', 1.7, 2.0, ridge=.012, rows=7, rim=.010); [g.hang('UpperLeg.' + s)]
        for i in (-1, 0, 1): c = e + V(sx * .042, 0, -.002); o = unit(-V(0, 0, 1) * 1.0 + UP * .75 * i + V(sx * .35, 0, 0)); g.sweep([c - o * .008, c + o * .036, c + o * (.080 - .012 * abs(i))], SQUARE(.3), [(.030, .010), (.038, .009), (.003, .004)], 'tier', side=np.cross(o, V(sx, 0, .2)))
        g.lathe([(.020, 0), (.020, .008), (.012, .013), (0, .014)], e + V(sx * .046, 0, -.002), (sx, 0, 0), 12, 'tier_trim')
        # shoulder: round plates that run out behind in a point
        hang = k.shoulder(s); a, d = ua.a, ua.d; o = unit(V(sx, .75, 0)); beak = lambda q: 1 + .42 * keel(q, 38, 180 if False else 270) + .10 * keel(q, 40, 90)
        f, M = pauldron(k, s, ua, (.004, -.006, -.004), (.060, .076, .080), ((.12, .36), (.28, .50), (.42, .63), (.55, .75)), 2.0, 3.0, .82, lambda q: 1 + .34 * keel(q, 40, 270) + .06 * keel(q, 40, 90), lambda a, i: .13 * keel(a, 60, -62) + .05 * keel(a, 50, 40), rim=.010)
        hang(0); f, M = cap(g, a + d * .004 + o * .001, unit(o + d * .12), V(0, 0, 1), (.040, .050, .080), 'tier', 'tier_trim', 1.5, 3, rows=5, n=16, rim=.007, cut=.88); mark(g, f(0, 0) + M[:, 2] * .002, np.stack([M[:, 1] * -sx, unit(np.cross(M[:, 2], M[:, 1] * -sx)), M[:, 2]], 1), .046)
        tube_plate(k, ua, .32, .82, .008, more=lambda u, a: .007 * keel(a, 30), n=(4, 25)); tube_plate(k, la, .16, .87, .008, more=lambda u, a: .009 * keel(a, 30) + .012 * max(0, .3 - u) / .3 * (1 + keel(a, 90)), n=(7, 25)); line(g, la, [(30, .24), (0, .42), (-30, .24)], .017, (.006, .006), 'tier_trim', steps=3)
        e, back = la.a, la.r0; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); cap(g, e + back * .006, back, la.d, (.036, .050, .040), 'tier', 'tier_trim', 1.6, 2, ridge=.010, rows=5, n=18, rim=.008); g.plate([(0, .036), (-.022, .006), (0, -.036), (.022, .006)], .006, 'tier', np.stack([np.cross(la.d, unit(np.cross(back, la.d))), la.d, unit(np.cross(back, la.d)) * 1], 1), e + unit(np.cross(back, la.d)) * -sx * .036, .002) if False else None
        gauntlet(k, s, sx, (.034, .046, .020), 1.8); sabaton(k, foot[s], lambda a: .10 * keel(a, 40), .005, toe=.006)
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); return g
def helm15(b):
    """the full helm: a keel from nape to chin, eyes cut on a slant, fins swept back from the temples"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r = h.r; y0 = h.eye[1] + r * 1.9; low = h.chin - .036 - y0; f = lambda t: t - y0; beak = h.eye[1] - r * 3.0 - y0
    S = Pot(h, y0, h.top + .026, .017, 2.1, lambda a, v: (.016 + .034 * max(0, 1 - abs(v - beak) / .062)) * keel(a, 58) ** 1.1 * (v < .01) + .006 * keel(a, 30) * (v >= .01) + .008 * keel(a, 70, 180) * max(0, -v / .1))
    rim = lambda v: low - .012 * keel((v - .5) * 360, 60) - .014 * keel((v - .5) * 360, 70, 180)
    panel(g, S, (-180, 180), (rim, .0), .0, 'tier', 'tier_trim', 'b', (8, 37), .005, (.012, .011)); P, N, w = grid(S, (-180, 180), (0, 1), .0005, (8, 37)); sheet(g, P, N, w, 'tier')
    # brow: a band that dips to the nose and climbs behind
    line(g, S, [(a, -.004 - .016 * keel(a, 40) + .10 * keel(a, 120, 180) ** 1.5) for a in range(-180, 180, 9)], .003, (.013, .012), 'tier_trim', True)
    e0 = f(h.eye[1])
    for s in (-1, 1):
        x = np.linspace(5, 62, 9); q = (x - 5) / 57; lo = e0 - r * .75 + r * 1.3 * q ** 1.2; hi = lo + r * (1.05 + .25 * np.sin(q * 3.1)) * np.clip(1.25 - q, .22, 1); frame(g, S, (list(zip(s * x, lo)), list(zip(s * x, hi))), .0015, 'tier_trim', (.007, .009))
        for i in range(4): a = s * (13 + 8 * i); t = beak - .006 - .003 * i; line(g, S, [(a, t - .016 + .004 * i), (a + s * 3, t + .010)], .001, (.0055, .004), 'soot')
        line(g, S, [(s * 8, beak + .016), (s * 34, beak + .020), (s * 66, beak + .044), (s * 100, beak + .060)], .001, [(.004, .008), (.009, .010), (.009, .010), (.003, .008)], 'tier_trim', steps=3)
        # the fins: three, each shorter
        for i in range(3):
            P, N, _ = S.pt([s * (86 + 9 * i)], [.010 - .034 * i]); p = P[0]; o = unit(V(s * (.26 + .05 * i), .46 - .30 * i, -1)); L = .165 - .030 * i; way = curve([p - o * .016, p + o * L * .40 + V(s * .012, -.004, 0), p + o * L * .75 + V(s * .012, .004, 0), p + o * L + V(s * .002, .030 - .006 * i, 0)], 3); side = np.cross(o, V(s, 0, .3)); g.sweep(way, SQUARE(.3), [(.036, .009), (.042, .009), (.030, .007), (.002, .003)], 'tier', side=side); g.sweep([q + unit(np.cross(way[-1] - way[0], V(s, 0, .3))) * -np.sign(np.cross(way[-1] - way[0], V(s, 0, .3))[1]) * -e for q, e in zip(way, np.interp(np.linspace(0, 1, len(way)), [0, .33, .66, 1], [.018, .021, .015, .001]))], SQUARE(.3), [(.008, .013)] * (len(way) - 1) + [(.002, .003)], 'tier_trim', side=side)
        line(g, S, [(s * 100, -.030), (s * 128, -.050), (s * 156, -.090), (s * 172, low + .006)], .002, [(.004, .008), (.011, .010), (.011, .010), (.005, .008)], 'tier_trim', steps=2)
        P, N, _ = S.pt([s * 82], [-.018]); g.lathe([(.024, -.002), (.024, .008), (.017, .012), (.010, .010), (0, .013)], P[0], N[0], 16, 'tier_trim')
    keel_ = [(0, t) for t in (.0, .2, .4, .6, .8, .97)] + [(180, t) for t in (.82, .62, .42, .22, .02, low * .4, low * .8)]; P, N, w = S.pt([a for a, _ in keel_], [t for _, t in keel_]); u = np.linspace(0, 1, len(P)); strip(g, P + N * .002, unit(N), w, np.stack([.012 + 0 * u, .014 + .026 * np.sin(np.pi * np.clip(u * 1.15, 0, 1)) ** 1.0], 1), 'tier_trim'); line(g, S, [(0, t) for t in (low * 1.05, low * .8, beak, beak + .02, e0 - r * .6, e0 + r)], .001, [(.012, .010), (.010, .010), (.008, .012), (.010, .010), (.016, .010)], 'tier_trim')
    collar(g, b, 'mail#4F6A74'); return g


# ---- dragon

def scales(g, S, rows, wide, high, off, mat, shade=.18, keep=lambda a, v: True, around=None, lift=.004, seed=0, tip=.55, edge_=None):
    """Rows of pointed plates, each over the one below. rows: heights of their upper edges, from below up; wide, high in degrees and in the surface's own height"""
    rng = np.random.default_rng(seed); lo, hi = around or (0, 360); n = int(round((hi - lo) / wide)); fw = (hi - lo) / n; out = [(-.52, 0), (0, 0), (.52, 0), (-.54, -.5), (0, -.5), (.54, -.5), (-.34, -.80), (0, -.84), (.34, -.80), (0, -1.08)]; T = [(0, 1, 4), (0, 4, 3), (1, 2, 5), (1, 5, 4), (3, 4, 7), (3, 7, 6), (4, 5, 8), (4, 8, 7), (6, 7, 9), (7, 8, 9)]; ring = [0, 3, 6, 9, 8, 5, 2]
    for r, y in enumerate(rows):
        for i in range(n):
            a = lo + fw * (i + .5 * (r % 2) + .25)
            if a > hi or not keep(a, y): continue
            q = np.array(out); P, N, w = S.pt(a + q[:, 0] * fw, y + q[:, 1] * high)
            if not S.ok.all() or np.ptp(P, axis=0).max() > .12: continue
            up = np.array([0, .001, 0, .55, 1, .55, .75, 1.15, .75, 1.0]) * lift; P = P + N * (off + up)[:, None]; t = 1 - shade * rng.random(); tint = np.repeat((t * np.array([.62, .62, .62, .86, .92, .86, 1, 1, 1, 1.05]))[:, None], 3, 1); wound(g, P, N, T, mat, w, np.clip(tint, 0, 1)); e = np.concatenate([P[ring], P[ring] - N[ring] * .006]); k = len(ring); c = P[4]
            wound(g, e, np.concatenate([P[ring] - c] * 2), [t for j in range(k - 1) for t in ((j, j + 1, k + j + 1), (j, k + j + 1, k + j))], edge_ or mat, np.concatenate([w[ring]] * 2), .70)
def plate16(b):
    red, belly = 'tier', 'bone#D8A860'; k = Kit(b, 'scales#6E1712'); g, J = k.g, k.J; k.cuirass(.008, .060, .008, wide=.009, open=True); T, C = k.chest, k.core
    # belly: broad ribs from throat to belt
    for i in range(9):
        t = .090 + .0335 * i; half = 15 + 9 * math.sin(math.pi * min(1, i / 7)) + (6 if i > 5 else 0); panel(g, T, (-half, half), (lambda v, t=t: t - .010 * keel((v - .5) * 2, 1), t + .036), lambda u, v: .004 + .009 * (1 - u) + .004 * math.sin(math.pi * v), belly, None, '', (3, 7), .005, tint=.80 + .035 * i / 1.6)
    for s in (-1, 1): line(g, T, [(s * 17, .080), (s * 24, .150), (s * 28, .240), (s * 34, .320), (s * 26, .385)], .009, (.014, .014), 'tier_trim', steps=4)
    free = lambda a, v: 30 < (a % 360) < 330; scales(g, T, [.105 + .036 * i for i in range(10)], 19, .054, .003, red, keep=lambda a, v: free(a, v) and (v < .37 or abs(a - 180) > 75), lift=.007, seed=1)
    # along the spine a row of low plates
    for i in range(8): t = .085 + .044 * i; P, N, w = T.pt([174, 180, 186, 180, 180], [t + .012, t + .034, t + .012, t - .014, t + .008]); P = P + N * np.array([.006, .008, .006, .018, .017])[:, None]; wound(g, P, N, [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)], 'tier_trim', w)
    # throat: a collar, and a string of teeth
    scales(g, k.yoke, [24, 34, 44, 54, 64], 20, 15, .004, red, lift=.006, seed=11, keep=lambda a, e: abs(a - 180) > 80); scales(g, k.yoke, [28, 40, 52], 20, 16, .0008, red, lift=.003, seed=12, around=(100, 260)); line(g, T, [(-52, .418), (-34, .388), (0, .366), (34, .388), (52, .418)], .015, (.008, .008), 'dark_leather', steps=4)
    for a, y, L in ((-44, .404, .026), (-30, .384, .032), (-15, .370, .040), (0, .365, .050), (15, .370, .040), (30, .384, .032), (44, .404, .026)): P, N, w = T.pt([a], [y]); g.hang(w[0]); q, n_ = P[0] + N[0] * .017, N[0]; t = unit(np.cross(n_, np.cross(-UP, n_))); g.sweep([q - t * .006, q + t * L * .5 + n_ * .003, q + t * L - n_ * .004], ROUND(7), [.016, .013, .001], 'bone', side=None); g.lathe([(.009, -.004), (.0095, .003), (.007, .005)], q, t, 8, 'tier_trim')
    # hips: the hide goes on over the seat, long plates on the thighs
    scales(g, C, [-.100, -.070, -.040, -.010, .020, .050], 20, .054, .008, red, keep=lambda a, v: abs((a + 180) % 360 - 180) > (62 if v < .0 else 40), lift=.008, seed=2); panel(g, k.seat, (90, 270), (lambda v: -.058 - .040 * math.sin(math.pi * v) ** .8, .030), lambda u, v: .013 + .012 * (1 - u), 'scales#8E1F17', 'tier_trim', 'blr', (6, 25), .005, (.008, .007)); scales(g, k.seat, [-.052, -.022, .008, .038], 21, .052, .020, red, lift=.007, seed=12, around=(98, 262))
    panel(g, C, (0, 360), (.054, .084), .018, 'dark_leather', 'tier_trim', 'tb', (2, 33), .005, (.006, .006)); P, N, w = C.pt([0], [.070]); g.hang(w[0]); eye_of(g, P[0] + N[0] * .022, basis(N[0]), .036)
    lap(k, -.066, .009, trim=None, mat='scales#8E1F17'); scales(g, C, [-.022, .008, .038], 21, .052, .011, red, around=(-84, 84), lift=.006, seed=9); lame(k, C, .016, .058, .018, flare=.008, front=.012, part=(-62, 62), dent=lambda a: -.018 * wave(a, 9), n=(3, 28), mat=belly, trim='tier_trim', size=(.007, .007))
    foot = feet(k)
    for s, sx, ua, la, ul, ll in k.each():
        for i, (c, L, wd) in enumerate(((-22, .34, 34), (52, .44, 36), (12, .50, 38))): panel(g, ul, (lambda u, c=c, wd=wd: c - wd * min(1, .06 + 1.5 * u) ** .7, lambda u, c=c, wd=wd: c + wd * min(1, .06 + 1.5 * u) ** .7), (L, .07), lambda u, v, i=i: .012 + .005 * i + .010 * (1 - u) * .8 + .007 * keel((v - .5) * 2, .4), 'tier', 'tier_trim', 'o', (7, 7), .005, (.008, .007))
        tube_plate(k, ul, .20, .86, .007, 'scales#8E1F17', 'tier_trim', edges='t', n=(5, 19)); scales(g, ul, [.80, .70, .60, .50, .40], 40, -.15, .008, red, lift=.007, seed=3, around=(-110, 110)); scales(g, ul, [.76, .62, .48, .34], 40, -.18, .008, red, lift=.006, seed=4, around=(110, 250))
        tube_plate(k, ll, .14, .86, .008, more=lambda u, a: .008 * keel(a, 30), n=(6, 21))
        for i in range(4): t = .22 + .15 * i; panel(g, ll, (-46, 46), (lambda v, t=t: t + .15 + .06 * keel((v - .5) * 2, 1), t), lambda u, v: .012 + .009 * (1 - u) + .009 * keel((v - .5) * 2, .5), belly, 'tier_trim', 'b', (3, 9), .004, (.007, .006))
        # knee: a horned brow
        e = ul.e; out = V(sx * .10, .05, 1); g.hang('UpperLeg.' + s); cap(g, e + V(0, .004, .008), out, ul.d, (.050, .062, .056), 'tier', 'tier_trim', 1.8, 2.2, lambda q: 1 + .25 * keel(q, 40, 270), ridge=.006, rows=6, rim=.010); horn(g, [e + V(0, .012, .052), e + V(sx * .004, .022, .078), e + V(sx * .006, .052, .098)], [.030, .021, .002], 'bone', 8, 3); g.lathe([(.019, -.004), (.019, .006), (.015, .008)], e + V(0, .012, .058), (0, .3, 1), 10, 'tier_trim')
        # shoulder: a beast's brow, three spikes that lean back
        hang = k.shoulder(s); a, d = ua.a, ua.d; o = unit(V(sx, .75, 0))
        f, M = pauldron(k, s, ua, (.004, -.006, 0), (.062, .076, .080), ((.12, .34), (.26, .48), (.40, .61)), 2.0, 3.0, .82, lambda q: 1 + .10 * wave(q + 15, 12, 1.4), lambda a, i: .10 * (1 - wave(a + 104 + 26 * (i % 2), 7)) , rim=.009)
        hang(0)
        for i, (zz, L) in enumerate(((.040, .070), (-.002, .095), (-.044, .080))): c = f(-.10, zz / .076 * .80); u = unit(o * .9 + UP * .25 + V(0, 0, zz * 6)); horn(g, [c - u * .012, c + u * L * .5, c + u * L * .9 + V(0, L * .35, -L * .35)], [.034, .024, .002], 'bone', 8, 4); g.lathe([(.021, -.004), (.021, .007), (.016, .010)], c, u, 10, 'tier_trim')
        tube_plate(k, ua, .30, .84, .006, 'scales#8E1F17', 'tier_trim', n=(4, 17)); scales(g, ua, [.74, .62, .50], 45, -.17, .007, red, lift=.006, seed=5, around=(-120, 120))
        tube_plate(k, la, .18, .87, .008, more=lambda u, a: .006 * keel(a, 30) + .008 * max(0, .3 - u) / .3, n=(6, 19)); [horn(g, [q - n_ * .004, q + n_ * .020 - la.d * .006, q + n_ * .034 - la.d * .026], [.020, .014, .001], 'bone', 7, 3) for t in (.30, .50, .70) for (P, N, _) in [la.pt([0], [t])] for q, n_ in [(g.hang('LowerArm.' + s) and P[0] + N[0] * .012, N[0])]]
        e, back = la.a, la.r0; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); cap(g, e + back * .006, back, la.d, (.037, .046, .040), 'tier', 'tier_trim', 1.8, 2, rows=5, n=16, rim=.008); horn(g, [e + back * .040, e + back * .062 - la.d * .008, e + back * .078 - la.d * .030], [.022, .015, .002], 'bone', 7, 3)
        gauntlet(k, s, sx, (.034, .044, .020), 2.0, None, 'tier', 'bone'); sabaton(k, foot[s], lambda a: .07 * (1 - wave(a + 82, 7)), .005); q = J[B['Toe.' + s]]; g.hang('Toe.' + s)
        for i in (-1, 0, 1): c = V(q[0] + i * .025, .030, q[2] + .040 - .012 * abs(i)); horn(g, [c, c + V(i * .004, .004, .028), c + V(i * .006, -.016, .052)], [.024, .018, .002], 'bone', 7, 3)
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); return g
def eye_of(g, at, M, size):
    """a slit eye in a lid of metal"""
    g.plate([(math.cos(a) * size * 1.05, math.sin(a) * size * .62 * (1 - .25 * abs(math.cos(a)))) for a in np.arange(14) * math.pi / 7], .010, 'tier_trim', M, at, .003); g.ball(at + M @ V(0, 0, .004), (size * .62, size * .40, .010), 'gem#F2A21E', n=12, m=M); g.ball(at + M @ V(0, 0, .011), (size * .09, size * .34, .005), 'black', n=8, m=M)
def helm16(b):
    """the medium helm: an open face under a dragon's brow, two long horns swept back, its hide down the nape. The chin is free"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r = h.r; y0 = h.eye[1] + r * 1.75; f = lambda t: t - y0; S = Pot(h, y0, h.top + .022, .017, 2.1, lambda a, v: .012 * keel(a, 50) * (v < .5) * (1 - max(0, v) * 2) + .004)
    P, N, w = grid(S, (0, 360), (0, 1), 0, (9, 37)); sheet(g, P, N, w, 'tier', .006); brow = lambda a: -.002 + .016 * keel(a, 46, 34) + .016 * keel(a, 46, -34) - .010 * keel(a, 16)
    # crown: three bands of plates to a ridge
    scales(g, S, [.27, .42, .56, .70], 30, .24, .001, 'tier', lift=.006, seed=7, keep=lambda a, v: abs((a + 180) % 360 - 180) > 24)
    line(g, S, [(a, .010 + .8 * brow(a)) for a in range(-180, 180, 9)], .004, (.020, .014), 'tier_trim', True)
    for i, (a, t) in enumerate(((0, .22), (0, .44), (0, .66), (0, .88), (180, .84), (180, .62))): P, N, _ = S.pt([a], [t]); p, n_ = P[0], N[0]; b_ = V(0, 0, -1) - n_ * -n_[2]; b_ = unit(b_); g.sweep([p - n_ * .006 - b_ * .012, p + n_ * .012 + b_ * .004, p + n_ * .022 + b_ * .034], SQUARE(.4), [(.016, .040), (.012, .026), (.001, .003)], 'tier_trim', side=(1, 0, 0))
    # nose guard, cheeks like jaws with teeth, a nape of hide
    P, N, _ = S.pt([0], [.0]); p = P[0]; g.sweep([p + V(0, .010, .002), V(0, h.eye[1] - r * .3, h.z1 + .022), V(0, h.eye[1] - r * 2.0, h.z1 + .034), V(0, h.eye[1] - r * 2.5, h.z1 + .036)], SQUARE(.3), [(.028, .010), (.013, .009), (.018, .009), (.006, .006)], 'tier_trim', side=(1, 0, 0))
    jaw = f(h.chin + .006); low = f(h.chin - .012)
    for s in (-1, 1):
        ch = lambda u, s=s: s * (50 + 20 * (1 - u) ** 2 + 12 * math.sin(u * math.pi)); P, N, w = panel(g, S, (ch, s * 104), (lambda v: jaw + .030 * v, .004), lambda u, v: .002 + .006 * (1 - u) * (1 - v), 'tier', 'tier_trim', 'blr', (8, 6), .005, (.009, .009))
        for i in (2, 4, 6): q, n_ = P[i, 0], N[i, 0]; d = unit(V(-s * .5, -.35, 1)); g.sweep([q - d * .004, q + d * .016], ROUND(6), [.011, .001], 'bone', side=None)
        # the horns
        P, N, _ = S.pt([s * 78], [.16]); p = P[0]; o = V(s, 0, 0); way = [p - o * .010, p + V(s * .030, .010, .002), p + V(s * .056, .034, -.034), p + V(s * .062, .066, -.092), p + V(s * .052, .092, -.156), p + V(s * .034, .124, -.212)]; horn(g, way, [.044, .040, .034, .026, .015, .002], 'bone', 10, 4); c = curve(way, 4)
        for i in (3, 6, 9, 12): d = unit(c[i + 1] - c[i]); g.lathe([(.0225 - .00085 * i, -.004), (.0245 - .0009 * i, 0), (.0225 - .00085 * i, .004)], c[i], d, 12, 'bone', tint=.72)
        g.lathe([(.029, -.006), (.031, .006), (.024, .012)], p, unit(V(s, .15, 0)), 16, 'tier_trim')
    P, N, w = grid(S, (100, 260), (low - .012, .006), 0, (5, 17)); sheet(g, P, N, w, 'scales#7E1A14', .004); scales(g, S, [low * .62, low * .36, low * .06], 20, .050, .003, 'tier', around=(102, 258), lift=.007, seed=8)
    q, _, _ = S.pt([0], [0]); neck(g, b, 'scales#6E1712'); return g
def neck(g, b, mat):
    """as collar(), lower ahead so that a chin and a beard keep their place"""
    J = b.joints; x, y, z = b.at.T; n = b.weight('Neck', 'Head') > .3; h = Skull(b); q = b.cut(np.where(n, .1, -.1), h.chin - .022 - y - .75 * (z - J[4][2] - .01), y - J[3][1] + .012); q.relax(10, .5); q.push(.006); g.fit(q, mat); g.hang('Head')


# ---- hellforged

def crack(g, S, a, y, da, dy, off, n=5, wide=.006, seed=0, twigs=2, mat='hot', near=.5):
    """a glowing tear in the metal: a crooked line that narrows, with twigs"""
    r = np.random.default_rng(seed); u = np.linspace(0, 1, n); side = np.where(np.arange(n) % 2, 1, -1) * r.uniform(.5, 1, n); L = math.hypot(da / 60 * .1, dy) ; way = [(a + da * t + side[i] * abs(dy) * 60 * near * .5 * (0 < i), y + dy * t + side[i] * abs(da) * .0007 * near * (0 < i)) for i, t in enumerate(u)]
    s = [(wide * (1 - t) ** .7 + .0015, .003) for t in u]; line(g, S, way, off, s, mat); line(g, S, way, off - .0009, [(x * 1.5 + .0025, .003) for x, _ in s], 'ember')
    for q in range(twigs): i = 1 + q * (n - 2) // max(1, twigs) ; p = V(*way[i]); d = V(da, dy) * .35 + V(-dy * 300, da * .0016) * (.35 if q % 2 else -.35); line(g, S, [p, p + d * .55 + V(1.5, .004), p + d], off, [(wide * .75, .003), (wide * .5, .003), (.001, .002)], 'ember')
def jag(n, L, seed=0):
    """a torn edge: teeth of all lengths"""
    r = np.random.default_rng(seed).uniform(.35, 1, n + 1); return lambda a: -L * (1 - wave(a, n)) * r[int((a % 360) * n / 360)]
def grate(g, S, A, Y, bars, off, frame_='tier', core='fire', lean=0.0):
    """an opening onto the fire: glowing within, bars before it"""
    y = lambda q: (lambda v: q + lean * v); P, N, w = grid(S, A, (y(Y[0]), y(Y[1])), off, (3, 7)); sheet(g, P, N, w, core); b_ = border(P, N, w, 'o'); strip(g, b_[0] + b_[1] * .003, *b_[1:], (.013, .013), frame_, True)
    for v in np.linspace(0, 1, bars + 2)[1:-1]: a = A[0] + (A[1] - A[0]) * v; line(g, S, [(a, y(Y[0])(v)), (a, y((Y[0] + Y[1]) / 2)(v)), (a, y(Y[1])(v))], off + .005, (.008, .009), frame_)
def plate17(b):
    k = Kit(b, 'mail#3A3335'); g, J = k.g, k.J; k.cuirass(.010, .075, wide=.010); T, C = k.chest, k.core; t = 'tier'; o_ = 'tier_trim'
    # breast: two torn plates over a furnace door
    for s in (-1, 1): panel(g, T, (s * 21, lambda u, s=s: s * (68 - 26 * max(0, u - .4) / .6)), (lambda v: .232 - .020 * wave(v * 360, 3) + .020 * v, lambda v: .412 - .006 * v), lambda u, v: .012 + .007 * math.sin(math.pi * v), t, o_, 'o', (7, 13), .007, (.009, .009))
    grate(g, T, (-19, 19), (.262, .352), 4, .009); panel(g, T, (-21, 21), (lambda v: .366 - .010 * keel((v - .5) * 2, 1), .416), .014, t, o_, 'b', (3, 7), .006, (.008, .008))
    for i, (a, y, da, dy) in enumerate(((58, .275, -28, .090), (-60, .30, 30, .070), (46, .392, -12, -.050))): crack(g, T, a, y, da, dy, .0215, seed=i, wide=.007)
    # belly: lames with torn edges, light between them
    P, N, w = grid(C, (0, 360), (.080, .235), .0125, (4, 25)); sheet(g, P, N, w, 'ember')
    for i in range(4): lame(k, C, .178 - .036 * i, .212 - .036 * i - .006 * (i > 0), .016 + .001 * i, flare=.005, dent=jag(11, .014, i), n=(3, 45), size=(.004, .006), trim=None)
    # back: shoulder blades of iron, three vents a side that look onto the fire, the spine in knuckles
    for sx in (-1, 1):
        a = lambda x, sx=sx: 180 - sx * x; panel(g, T, (a(9), a(62)), (lambda v: .322 + .010 * v - .012 * wave(v * 360, 4), lambda v: .386 - .010 * v), lambda u, v: .007 + .003 * math.sin(math.pi * v), t, o_, 'o', (4, 13), .006, (.008, .007))
        for i in range(3): y = .300 - .032 * i; frame(g, T, ([(a(x), y - .010 - .0006 * x) for x in np.linspace(13, 54 - 5 * i, 6)], [(a(x), y + .009 - .0006 * x - .010 * (q / 5) ** 2) for q, x in enumerate(np.linspace(13, 54 - 5 * i, 6))]), .0015, t, (.011, .013), 'fire'); 
        crack(g, T, a(52), .344, -sx * -30, .030, .0115, seed=9 + sx, wide=.007)
    for i in range(8): y = .225 + .021 * i; P, N, w = T.pt([180], [y]); g.hang(w[0]); g.ball(P[0] + N[0] * .008, (.015 - .0004 * i, .0115, .011), t, n=8, m=basis(N[0]))
    # belt of chain with a skull, torn hoops, plates over the seat
    panel(g, C, (0, 360), (.052, .084), .024, 'dark_leather', None, '', (2, 33), .006)
    A = np.linspace(0, 360, 60); P, N, w = C.pt(A, .068 - .006 * np.cos(np.radians(A))); P = P + N * .034; dress(g, P, w, lambda: chain(g, P, 'black#6B6467', (.040, .024), .0068)); P0, N0, w0 = C.pt([0], [.070]); g.hang(w0[0]); skull(g, P0[0] + N0[0] * .036, basis(N0[0]), .030)
    lap(k, -.060, dent=lambda a: -.020 * (1 - wave(a + 84, 7))); lame(k, C, .008, .062, .018, flare=.012, front=.022, dent=jag(12, .026, 5), n=(4, 49), size=(.007, .008))
    for sx in (-1, 1):
        a = lambda x, sx=sx: 180 - sx * x; panel(g, k.seat, (88, 272), (lambda v: -.062 - .034 * (1 - wave(v * 360, 7)), .018), lambda u, v: .013 + .012 * (1 - u), t, o_, 'blr', (6, 29), .006, (.008, .008)) if sx > 0 else None; crack(g, k.seat, a(20), .000, sx * -30, -.050, .0225, seed=20 + sx, wide=.008)
        A = np.linspace(28, 150, 30); y = .060 - .075 * np.sin(np.radians((A - 28) / 122 * 180)); P, N, w = C.pt(sx * A, y); P = P + N * .034; dress(g, P, w, lambda: chain(g, P, 'black#6B6467', (.040, .024), .0068))       # hangs from the belt round the hip
    foot = feet(k)
    for s, sx, ua, la, ul, ll in k.each():
        for i, (t0, t1, a0, a1) in enumerate(((.30, .52, -40, 70), (.18, .37, -46, 76), (.07, .24, -50, 80))): panel(g, ul, (a0, a1), (lambda v, t1=t1, i=i: t1 - .05 * wave(v * 360 + 40 * i, 3), t0), lambda u, v, i=i: .013 + .004 * i + .009 * (1 - u) + .006 * keel((v - .5) * 2, .5), t, o_, 'blr', (4, 13), .006, (.007, .008))
        crack(g, ul, 40, .13, -30, .10, .031, seed=30 + sx, wide=.008); tube_plate(k, ul, .22, .85, .009, edges='t', more=lambda u, a: .006 * keel(a, 40), n=(6, 21)); crack(g, ul, 150, .38, 40, .36, .0105, seed=33, wide=.009, near=1.0, n=7, twigs=3)
        tube_plate(k, ll, .13, .86, .009, more=lambda u, a: .011 * keel(a, 26), n=(6, 23)); crack(g, ll, 150, .22, 40, .42, .0105, seed=36, wide=.009, near=1.0, n=6, twigs=2); crack(g, ll, 42, .26, -20, .40, .0115, seed=37, wide=.008, n=6)
        for i in range(3): tt = .20 + .19 * i; P, N, w = ll.pt([0], [tt]); g.hang('LowerLeg.' + s); q, n_ = P[0] + N[0] * .016, N[0]; g.sweep([q - ll.d * .020, q + n_ * .010, q + n_ * .024 - ll.d * .026], SQUARE(.4), [(.020, .012), (.016, .012), (.001, .001)], o_ if i == 0 else t, side=ll.r1)
        e = ul.e; g.hang('UpperLeg.' + s); cap(g, e + V(0, .004, .010), V(sx * .10, .05, 1), ul.d, (.054, .070, .058), t, o_, 1.7, 2.2, lambda q: 1 + .22 * keel(q, 30, 270) + .12 * wave(q, 8, 2), ridge=.012, rows=5, n=18, rim=.010)
        for i in (-1, 1): c = e + V(sx * .040, i * .010, .010); horn(g, [c, c + V(sx * .028, i * .006, -.006), c + V(sx * .040, i * .030 + .006, -.030)], [.026, .018, .002], t, 7, 3)
        # shoulder: torn bowls with fire between them, two horns
        hang = k.shoulder(s); a, d = ua.a, ua.d; o = unit(V(sx, .75, 0)); torn = lambda q, sx=sx: 1 + .17 * (1 - wave(q + 8, 9)) * (.6 + .4 * math.sin(q * 2.3))
        f, M = pauldron(k, s, ua, (.004, -.004, 0), (.064, .080, .084), ((.14, .37), (.31, .54), (.48, .68)), 2.3, 3.0, .82, torn, lambda a, i: .09 * (1 - wave(a + 104 + 20 * i, 7)) * (.6 + .4 * math.sin(a * .05 + i * 2)), rim=.009, off=.024, n=22); panel(g, ua, (-96, 96), (.70, .16), .0155, 'ember', None, '', (4, 11))
        for zz, L in ((.036, .100), (-.036, .125)): c = f(-.05, zz / .080 * .82); u = unit(M[:, 2] * .9 + V(sx * .5, 0, zz * 5)); way = [c - u * .014, c + u * L * .45, c + u * L * .75 + UP * L * .32, c + u * L * .70 + UP * L * .85]; horn(g, way, [.044, .034, .022, .002], t, 9, 4); q = curve(way, 4); [g.lathe([(.0205 - .001 * i, -.003), (.0225 - .001 * i, 0), (.0205 - .001 * i, .003)], q[i], unit(q[i + 1] - q[i]), 10, 'hot' if i == 3 else t) for i in (3, 5, 7)]; g.sweep(q[-4:], ROUND(7), [.0155, .011, .006, .001], 'hot', side=None); g.lathe([(.027, -.004), (.027, .006), (.021, .010)], c, u, 10, o_)
        way = [f(x, y) + M[:, 2] * .0015 for x, y in ((-.55, .30), (-.25, .12), (-.10, -.12), (.30, -.05), (.62, -.24))]; Nn = np.array([M[:, 2]] * 5); strip(g, np.array(way), Nn, None, np.array([(.004, .004), (.010, .004), (.007, .004), (.009, .004), (.002, .003)]), 'hot')
        tube_plate(k, ua, .32, .82, .009, n=(4, 17)); tube_plate(k, la, .17, .87, .009, more=lambda u, a: .008 * keel(a, 30) + .011 * max(0, .3 - u) / .3, n=(6, 21)); crack(g, la, 30, .30, -50, .42, .0125, seed=40, wide=.008, n=6, near=.9); g.hang('LowerArm.' + s)
        for i, tt in enumerate((.28, .48, .68)): P, N, _ = la.pt([-14], [tt]); q, n_ = P[0] + N[0] * .012, N[0]; g.sweep([q + la.d * .016, q + n_ * .014, q + n_ * .034 - la.d * .030], SQUARE(.4), [(.020, .010), (.018, .010), (.001, .001)], t if i else o_, side=np.cross(n_, la.d))
        e, back = la.a, la.r0; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); cap(g, e + back * .006, back, la.d, (.040, .048, .042), t, o_, 1.8, 2, lambda q: 1 + .14 * wave(q, 8, 2), rows=5, n=20, rim=.008); horn(g, [e + back * .040, e + back * .064, e + back * .084 - la.d * .026], [.024, .016, .002], t, 7, 3)
        gauntlet(k, s, sx, (.036, .046, .022), 1.8, None, 'hot', t); sabaton(k, foot[s], lambda a: .08 * (1 - wave(a + 82, 5)), .006, toe=.007)
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); return g
def skull(g, at, M, r):
    """somebody who was slower"""
    m = 'bone'; g.ball(at + M @ V(0, r * .25, 0), (r * .85, r * .80, r * .62), m, n=12, m=M); g.box((r * .95, r * .60, r * .60), at + M @ V(0, -r * .55, r * .10), m, M, r * .18)
    for s in (-1, 1): g.ball(at + M @ V(s * r * .36, r * .12, r * .50), (r * .24, r * .22, r * .16), 'eyeglow', n=8, m=M); g.sweep([at + M @ V(s * r * .1, r * .36, r * .66), at + M @ V(s * r * .66, r * .50, r * .44)], ROUND(5), r * .18, m, side=None)
    for i in range(4): g.box((r * .05, r * .34, r * .05), at + M @ V((i - 1.5) * r * .22, -r * .66, r * .41), 'soot', M, .0005)
def helm17(b):
    """closed: a mask that burns inside, with a mouth of iron teeth and a bull's horns"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r = h.r; y0 = h.eye[1] + r * 1.8; f = lambda t: t - y0; low = h.chin - .034 - y0; mouth = h.eye[1] - r * 4.6 - y0; t, o_ = 'tier', 'tier_trim'
    S = Pot(h, y0, h.top + .024, .018, 2.2, lambda a, v: (.018 + .020 * max(0, 1 - abs(v - mouth) / .06)) * keel(a, 70) ** .8 * (v < .01) + .008 * keel(a, 26) * (v >= .01) + .006 * keel(a, 80, 180) * (v < 0)); rim = lambda v: low - .022 * (1 - wave(v * 360 + 180, 9)) - .010 * keel((v - .5) * 360, 50)
    panel(g, S, (-180, 180), (rim, 0), 0, t, o_, 'b', (7, 37), .006, (.008, .009)); P, N, w = grid(S, (-180, 180), (0, 1), .0005, (8, 29)); sheet(g, P, N, w, t); e0 = f(h.eye[1])
    # brow: heavy, frowning; behind it a torn hem
    line(g, S, [(a, .008 - .022 * keel(a, 30) + .010 * keel(a, 50, 62) + .010 * keel(a, 50, -62)) for a in range(-108, 109, 9)], .007, [(.010, .012), (.020, .020), (.022, .024), (.020, .020), (.010, .012)], t); panel(g, S, (100, 260), (lambda v: -.030 - .026 * (1 - wave(v * 360, 5)), .12), lambda u, v: .004 + .008 * (1 - u), t, o_, 'b', (4, 21), .004, (.007, .008))
    for s in (-1, 1):
        x = np.linspace(9, 48, 6); q = (x - 9) / 39; lo = e0 - r * 1.05 + r * .75 * q; hi = e0 + r * (-.15 + 1.0 * q); hi[-1] = lo[-1] + .004; lo[0] = hi[0] - r * .5; frame(g, S, (list(zip(s * x, lo)), list(zip(s * x, hi))), .002, t, (.007, .010), 'eyeglow')
        # cheeks torn open: the fire shows between teeth
        x = np.linspace(0, 46, 6); frame(g, S, (list(zip(s * x, mouth - .017 + .00030 * x)), list(zip(s * x, mouth + .013 + .00040 * x - .00001 * x * x))), .001, None, (.006, .006), 'fire')
        for i in range(5):
            a = s * (5 + 10 * i); y1 = mouth + .017 + .00035 * abs(a); y2 = mouth - .022 + .0003 * abs(a)
            for yy, L in ((y1, -.027), (y2, .024)): aa = a + (s * 5 if L > 0 else 0); P, N, _ = S.pt([aa, aa], [yy, yy + L]); g.sweep([P[0] + N[0] * .003, P[0] * .5 + P[1] * .5 + N[0] * .007, P[1] + N[1] * .005], SQUARE(.4), [(.013, .009), (.010, .009), (.001, .002)], t, side=np.cross(N[0], UP))
        line(g, S, [(s * 60, e0 - .01), (s * 74, mouth + .012), (s * 64, low + .012)], .001, (.007, .007), o_, steps=3); crack(g, S, s * 70, .16, s * 40, .36, .001, seed=50 + s, wide=.007, near=.9)
        # horns: out, down a little, then up and ahead
        P, N, _ = S.pt([s * 82], [.06]); p = P[0]; way = [p - V(s * .012, 0, 0), p + V(s * .040, .004, -.006), p + V(s * .086, .018, -.016), p + V(s * .114, .066, -.010), p + V(s * .108, .122, .014), p + V(s * .082, .160, .044)]; horn(g, way, [.054, .050, .042, .032, .019, .002], t, 9, 4); c = curve(way, 4)
        for i in (3, 6, 9, 12): d = unit(c[i + 1] - c[i]); R = .0278 - .0010 * i; g.lathe([(R - .001, -.004), (R + .0015, 0), (R - .001, .004)], c[i], d, 9, 'hot' if i in (6, 12) else t)
        g.sweep(c[-6:], ROUND(8), [.0205, .017, .012, .007, .001], 'hot', side=None); g.lathe([(.034, -.008), (.036, .004), (.029, .012)], p, unit(V(s, .10, 0)), 14, o_)
    for i, (a, v) in enumerate(((0, .20), (0, .42), (0, .64), (0, .86), (180, .86), (180, .64), (180, .42))): P, N, _ = S.pt([a], [v]); p, n_ = P[0], N[0]; b_ = unit(V(0, 0, -1) + n_ * n_[2]); g.sweep([p - n_ * .006 - b_ * .010, p + n_ * .018, p + n_ * (.044 - .004 * abs(i - 2)) + b_ * .030], SQUARE(.4), [(.016, .034), (.012, .022), (.001, .002)], t if i % 2 else o_, side=(1, 0, 0))
    collar(g, b, 'mail#3A3335'); return g


# ---- in the hand

def ground(outline, thick, mat, core=.62, inner=.46):
    """a blade: a flat that is dark, two bevels that catch the light, and an edge. outline as for blade()"""
    s = Shape(); p = np.array(outline, float); n = len(p) // 2; L, R = p[:n], p[n:][::-1]; mid = (L + R) / 2; l, r_ = mid + (L - mid) * inner, mid + (R - mid) * inner; h = thick / 2 * np.minimum(1, np.linalg.norm(R - L, axis=1) / .022)
    for sx in (-1, 1):
        rows = [[(0, y, z) for z, y in L], [(sx * q, y, z) for q, (z, y) in zip(h, l)], [(sx * q, y, z) for q, (z, y) in zip(h, r_)], [(0, y, z) for z, y in R]]
        for i, t in ((0, 1.0), (1, core), (2, 1.0)): P = np.array(rows[i:i + 2], float); I = np.arange(2 * n).reshape(2, n); T = np.concatenate([np.stack([I[0, :-1], I[0, 1:], I[1, 1:]], 1), np.stack([I[0, :-1], I[1, 1:], I[1, :-1]], 1)]); wound(s, P, np.broadcast_to(V(sx, 0, 0), P.shape), T, mat, None, t, P.reshape(-1, 3)[:, [2, 1]])
    return s

BEND = {14: lambda u: 0 * u, 15: lambda u: -.060 * u ** 2.0 + .012 * np.sin(u * math.pi), 16: lambda u: .014 * np.sin(u * 2.8), 17: lambda u: .010 * np.sin(u * 6.0)}
H = .046
def forged(k, bare=True):
    """a sword along +y, its handle's middle at 0, its edge towards +z; not bare: only what stands out of a sheath"""
    s = Shape(); s.sweep([(0, -H - .004, 0), (0, 0, 0), (0, H, 0)], ROUND(10), [(.020, .024), (.018, .025), (.020, .024)], 'dark_leather', side=(1, 0, 0)); cut = lambda y, l, r: s.put(ground([(a, H + .012 + q) for a, q in zip(l, y)] + [(a, H + .012 + q) for a, q in zip(r, y)][::-1], {14: .017, 15: .011, 16: .014, 17: .015}[k], 'tier')) if bare else None
    for i in range(5): s.lathe([(.0125, -.0016), (.0138, 0), (.0125, .0016)], (0, -H + .010 + i * .018, 0), UP, 8, 'leather' if k < 17 else 'black')
    if k == 14:                      # as wide as a hand, cut off at a slant
        s.box((.034, .026, .040), (0, -H - .016, 0), 'tier_trim', bevel=.007); s.box((.038, .010, .024), (0, -H - .016, 0), 'tier', bevel=.003); s.box((.030, .026, .150), (0, H + .010, 0), 'tier_trim', bevel=.007); [s.box((.036, .034, .026), (0, H + .010, z * .068), 'tier_trim', bevel=.007) for z in (-1, 1)]; s.box((.036, .036, .050), (0, H + .014, 0), 'tier', bevel=.008); s.rivet((.018, H + .014, 0), (1, 0, 0), .009, 'tier_trim'); s.rivet((-.018, H + .014, 0), (-1, 0, 0), .009, 'tier_trim')
        y = np.array([0, .02, .06, .30, .44, .485, .53]); cut(y, [-.030, -.034, -.036, -.037, -.038, -.039, .030], [.030, .034, .036, .038, .040, .040, .036])
        if bare: s.box((.021, .30, .013), (0, H + .19, 0), 'tier_trim', bevel=.003); s.box((.019, .012, .070), (0, H + .045, 0), 'tier_trim', bevel=.003)
    elif k == 15:                    # the scimitar: narrow at the hilt, widest before its point
        s.sweep(curve([(0, -H, 0), (0, -H - .018, .002), (0, -H - .030, .016), (0, -H - .026, .030)], 4), ROUND(8), [.026, .024, .018, .010], 'tier_trim', side=None); s.box((.026, .022, .040), (0, H + .008, 0), 'tier_trim', bevel=.006)
        for z in (-1, 1): s.sweep(curve([(0, H + .008, z * .015), (0, H + .006, z * .040), (0, H + (.018 if z < 0 else -.012), z * .062), (0, H + (.040 if z < 0 else -.034), z * .066)], 4), ROUND(8), [.020, .017, .013, .004], 'tier_trim', side=None); s.ball((z * .012, H + .010, 0), (.005, .008, .008), 'plain#BFF6FF', n=8)
        u = np.linspace(0, 1, 12); y = u * .575; o = BEND[15](u); w = np.interp(u, [0, .15, .45, .72, .86, 1], [.019, .019, .023, .033, .030, .001]); back_ = np.interp(u, [0, .70, .73, .86, 1], [.018, .019, .026, .016, .001]); cut(y, o - back_, o + w)
        if bare: s.sweep([(0, H + .012 + q * .575, BEND[15](q) - .004) for q in np.linspace(.02, .74, 9)], SQUARE(.4), [(.0135, .006)] * 8 + [(.004, .002)], 'tier_trim', side=(1, 0, 0))
    elif k == 16:                    # teeth along both sides
        s.sweep(curve([(0, -H, 0), (0, -H - .022, -.002), (0, -H - .044, .014)], 4), ROUND(8), [.024, .020, .002], 'bone', side=None); s.lathe([(.015, -.004), (.017, 0), (.015, .004)], (0, -H - .002, 0), UP, 12, 'tier_trim'); s.box((.030, .032, .046), (0, H + .010, 0), 'tier_trim', bevel=.008); [s.ball((x * .015, H + .012, 0), (.006, .012, .015), 'gem#F2A21E', n=8) for x in (-1, 1)]
        for z in (-1, 1): s.sweep(curve([(0, H + .008, z * .018), (0, H - .002, z * .050), (0, H + .016, z * .082), (0, H + .054, z * .094)], 4), ROUND(8), [.024, .021, .015, .001], 'bone', side=None); s.lathe([(.013, -.004), (.0145, 0), (.013, .004)], (0, H + .003, z * .036), (0, 0, 1), 10, 'tier_trim')
        u, l, r = [], [], []
        for i in range(8): t = i / 8.6; w = .025 + .006 * math.sin(t * 3); u += [t, t + .085, t + .1]; l += [w * .80, w * 1.42, w * .86]; r += [w * .80, w * 1.42, w * .86]
        u = np.array(u + [1.0]) ; l, r = np.array(l + [.001]), np.array(r + [.001]); l, r = l * np.interp(u, [0, .8, 1], [1, .85, .8]), r * np.interp(u, [0, .8, 1], [1, .85, .8]); u, i = np.unique(np.round(u, 4), return_index=True); cut(u * .60, BEND[16](u) - l[i], BEND[16](u) + r[i])
        if bare: s.sweep([(0, H + .012 + q * .60, BEND[16](q)) for q in np.linspace(.03, .80, 9)], SQUARE(.4), [(.018, .012)] * 8 + [(.004, .003)], 'tier_trim', side=(1, 0, 0))
    else:                            # broken out of the fire: no two teeth alike, and still hot inside
        s.sweep([(0, -H, 0), (0, -H - .014, 0), (0, -H - .036, 0)], ROUND(6), [.022, .030, .002], 'tier', side=None); s.ball((0, -H - .012, 0), (.012, .010, .018), 'hot', n=8); s.box((.034, .034, .050), (0, H + .010, 0), 'tier', bevel=.009); [s.ball((x * .015, H + .012, 0), (.007, .014, .014), 'hot', n=8) for x in (-1, 1)]
        for z in (-1, 1):
            s.sweep(curve([(0, H + .006, z * .018), (0, H + .014, z * .052), (0, H - .006, z * .086), (0, H - .044, z * .098)], 4), ROUND(8), [.026, .024, .016, .001], 'tier', side=None); s.sweep(curve([(0, H + .012, z * .040), (0, H + .034, z * .056), (0, H + .066, z * .056)], 3), ROUND(7), [.018, .013, .001], 'tier_trim', side=None)
        rng = np.random.default_rng(11); u = np.r_[np.sort(np.r_[np.linspace(0, .90, 12), np.linspace(.045, .86, 11)]), 1]; e = np.where(np.arange(len(u)) % 2, 1.45, .92) * rng.uniform(.92, 1.12, len(u)); f = np.where(np.arange(len(u)) % 2, .92, 1.38) * rng.uniform(.92, 1.12, len(u)); w = np.interp(u, [0, .1, .6, .88, 1], [.026, .029, .032, .022, .0005]); o = BEND[17](u); cut(u * .63, o - w * e, o + w * f)
        if bare:
            q = np.linspace(.02, .90, 14); z = BEND[17](q) + np.where(np.arange(14) % 2, 1, -1) * .0055; s.sweep([(0, H + .012 + a * .63, c) for a, c in zip(q, z)], SQUARE(.4), [(.021 - .007 * t, .010 - .004 * t) for t in np.linspace(0, 1, 14)], 'hot', side=(1, 0, 0))
            for i in range(2, 13, 2): [s.sweep([(x * .0085, H + .012 + q[i] * .63, z[i]), (x * .0060, H + .012 + (q[i] + .035) * .63, z[i] + sg * .024)], SQUARE(.4), [(.004, .006), (.002, .001)], 'hot', side=(1, 0, 0)) for x in (-1, 1) for sg in (-1, 1) if (i // 2 + (sg > 0)) % 2]
    return s
def held_(k): return lambda b: (lambda g: held(g, b, forged(k), 'R'))(Suit(b))
def back_(k):
    """across the back in its sheath; the last one has none that would last: it hangs in rings"""
    def make(b):
        g = Suit(b); s = forged(k, k == 17); z = back_at(b); lo = .066; w, L = {14: (.092, .570), 15: (.062, .610), 16: (.076, .640), 17: (.09, .60)}[k]; at = lambda u: V(0, lo + (L - lo) * u, float(BEND[k](np.array(max(0, (lo + (L - lo) * u - H - .012) / (L - H - .012))))))
        if k == 14:
            s.sweep([at(u) for u in (0, .5, 1)], SQUARE(.25), [(.030, w)], 'dark_leather', side=(1, 0, 0))
            for u0, u1, c in ((-.005, .09, 1.10), (.42, .50, 1.08), (.86, 1.01, 1.08)): s.sweep([at(u0), at(u1)], SQUARE(.25), [(.037, w * c)], 'tier_trim', side=(1, 0, 0))
            s.box((.034, .16, .030), at(.68), 'tier', bevel=.004); s.box((.034, .13, .030), at(.26), 'tier', bevel=.004); [s.rivet(at(u) + V(x * .0185, 0, q), (x, 0, 0), .006, 'tier') for x in (-1, 1) for u in (.045, .46, .935) for q in (-.030, .030)]
        elif k == 15:
            u = np.linspace(0, 1, 13); s.sweep([at(x) for x in u], SQUARE(.5), [(.022, w * c) for c in np.interp(u, [0, .5, .8, .93, 1], [.82, .95, 1.08, .80, .30])], 'cloth#17404E', side=(1, 0, 0)); [s.sweep([at(x) + V(x_ * .0112, 0, 0) for x in np.linspace(.16, .74, 8)], SQUARE(.4), [(.002, .003)] + [(.004, .012)] * 6 + [(.002, .003)], 'tier', side=(1, 0, 0)) for x_ in (-1, 1)]
            for u0, u1, c, c1 in ((-.005, .08, .92, .92), (.10, .125, .92, .92), (.80, .84, 1.14, 1.12), (.86, 1.02, 1.04, .30)): s.sweep([at(u0), at((u0 + u1) / 2), at(u1)], SQUARE(.5), [(.028, w * c), (.028, w * (c * .55 + c1 * .45)), (.024, w * c1)], 'tier_trim', side=(1, 0, 0))
        elif k == 16:
            u = np.linspace(0, 1, 11); s.sweep([at(x) for x in u], SQUARE(.5), [(.024, w * c) for c in np.interp(u, [0, .7, .92, 1], [.92, 1, .72, .25])], 'scales#8E1F17', side=(1, 0, 0))
            for u0, u1, c, c1 in ((-.005, .07, 1.02, 1.05), (.36, .41, 1.08, 1.08), (.84, 1.02, .96, .20)): s.sweep([at(u0), at(u1)], SQUARE(.5), [(.030, w * c), (.026, w * c1)], 'tier_trim', side=(1, 0, 0))
            for x in np.linspace(.12, .80, 6):
                for sg in (-1, 1): p = at(x) + V(0, 0, sg * w * .46); s.sweep([p - V(0, 0, sg * .006), p + V(0, .010, sg * .012), p + V(0, .030, sg * .018)], ROUND(6), [.018, .012, .001], 'bone', side=None)
        else:
            for u in (.10, .58):
                p = at(u); a = np.arange(12) * math.pi / 6; s.sweep([p + V(math.cos(x) * .020, 0, math.sin(x) * .056) for x in a], SQUARE(.3), (.012, .020), 'tier', side=UP, closed=True); [s.sweep([p + V(-.004, 0, sg * .054), p + V(-.004, .004, sg * .080)], SQUARE(.4), [(.016, .016), (.002, .002)], 'tier_trim', side=(1, 0, 0)) for sg in (-1, 1)]
        off = {14: V(-.075, .150, -.056), 15: V(-.075, .155, -.050), 16: V(-.075, .155, -.056), 17: V(-.078, .150, -.062)}[k]; carried(g, b, s, z + off, 180 - 38, 90)
        return g
    return make
MAKE = {**{f'plate{t}': f for t, f in ((14, plate14), (15, plate15), (16, plate16), (17, plate17))}, **{f'helm{t}': f for t, f in ((14, helm14), (15, helm15), (16, helm16), (17, helm17))}, **{f'sword{t}': held_(t) for t in (14, 15, 16, 17)}, **{f'sword{t}_back': back_(t) for t in (14, 15, 16, 17)}}
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; g = MAKE[name](b); n = g.save(f'{to}/gear/{name}/rider_{who}.glb'); return who, name, n, (g.behind(12000) if '-behind' in sys.argv else '')
if __name__ == '__main__':
    from multiprocessing import Pool
    a = [x for x in sys.argv[1:] if not x.startswith('-')]; to = a[0]; who = a[1] if len(a) > 1 else 'mf'; only = a[2].split(',') if len(a) > 2 else None
    for m in ('metal', 'leather', 'cloth', 'stone', 'mail', 'plain', 'scales', 'bark'): paint.pictures(m)
    with Pool(2, maxtasksperchild=1) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
