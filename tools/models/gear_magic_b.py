"""The robes, hats and staffs of the upper four tiers of magic: python3 gear_magic_b.py OUT [m|f|mf] [names, by commas]

    gear/robe14, hat14, staff14(_back)    Enchanted   a wood in leaf: vines of gold, a cape of leaves, runes round a wide brim
    gear/robe15, hat15, staff15(_back)    Boundless   pale layers that flow into one another, and the loop without an end
    gear/robe16, hat16, staff16(_back)    Ancestral   a priest of the oldest rite: tall headdress, layered mantle, tabard, amulets, a caged fire
    gear/robe17, hat17, staff17(_back)    Abyssal     what looks back out of the deep: arms for hems and shoulders, a crowned hood, an open eye

Built on gear.py. A sheet of cloth is a Surf: it knows where each of its points is, which way it looks and on which bones it hangs, so whatever is sewn onto it (hems, vines, runes, stones) is laid on by place and
moves with it. Each leg of a skirt hangs on its own thigh, tails on the hips: open for the saddle. All four hats leave the chin free for a beard; hats 14 to 16 show hair below the brim, under hood 17 it stays away."""
import sys
from scipy.ndimage import gaussian_filter, maximum_filter
import gear
from gear import *
from kit import Vector, BVHTree

J_ = lambda b, n: b.joints[B[n]]
SIDES = (('L', -1), ('R', 1))
deg = lambda a: V(math.sin(math.radians(a)), 0, math.cos(math.radians(a)))


# ---- cloth that knows itself

class Surf:
    """a grid of points, normals and weights, asked by u across and v down, both 0 to 1"""
    def __init__(s, R, N, W): s.R, s.N, s.W = np.asarray(R, float), np.asarray(N, float), np.asarray(W, float); s.tall = np.linalg.norm(np.diff(s.R, axis=0), axis=2).sum(0); s.wide = np.linalg.norm(np.diff(s.R, axis=1), axis=2).sum(1)
    def __call__(s, u, v, lift=0.0):
        n, m = s.R.shape[:2]; u, v = np.broadcast_arrays(np.asarray(u, float), np.asarray(v, float)); x, y = np.clip(u, 0, 1) * (m - 1), np.clip(v, 0, 1) * (n - 1); i, j = np.minimum(y.astype(int), n - 2), np.minimum(x.astype(int), m - 2); fy, fx = (y - i)[..., None], (x - j)[..., None]
        mix = lambda A: (A[i, j] * (1 - fx) + A[i, j + 1] * fx) * (1 - fy) + (A[i + 1, j] * (1 - fx) + A[i + 1, j + 1] * fx) * fy
        N = unit(mix(s.N)); return mix(s.R) + N * np.asarray(lift, float)[..., None], N, mix(s.W)
    def high(s, u): return float(np.interp(u, np.linspace(0, 1, len(s.tall)), s.tall))
    def broad(s, v): return float(np.interp(v, np.linspace(0, 1, len(s.wide)), s.wide))

def sheet(g, R, w, mat, hint, thick=.004, lining=None, edge=None, pick=None, tint=1.0, inner=.75):
    """cloth from rows of points, with a side of its own towards the body. hint: which way is out, a vector or one for each point; pick(row, column): another material for a field, or None"""
    R = np.asarray(R, float); n, m = R.shape[:2]; w = np.asarray(w, float); w = np.broadcast_to(w if w.ndim != 2 else w[:, None], (n, m, 21)); gx, gy = np.gradient(R, axis=0), np.gradient(R, axis=1); round_ = np.allclose(R[:, 0], R[:, -1])
    if round_: q = (R[:, 1] - R[:, -2]) / 2; gy[:, 0] = gy[:, -1] = q; q = (gx[:, 0] + gx[:, -1]) / 2; gx[:, 0] = gx[:, -1] = q
    N = unit(np.cross(gx, gy)); flat = np.linalg.norm(np.cross(gx, gy), axis=-1) < 1e-9; N[flat] = 0; N = N * (np.sign((N * hint).sum()) or 1); N[flat] = np.broadcast_to(hint, R.shape)[flat]; N = unit(N); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))]; U = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).max(0))]
    uv = np.stack(np.broadcast_arrays(U[None], L[:, None]), -1).reshape(-1, 2); I = np.arange(n * m).reshape(n, m); f = np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:], I[1:, :-1]], -1); P, Q, S = R.reshape(-1, 3), N.reshape(-1, 3), w.reshape(-1, 21); q = f.reshape(-1, 4)
    fl = np.einsum('ij,ij->', np.cross(P[q[:, 2]] - P[q[:, 0]], P[q[:, 3]] - P[q[:, 1]]), Q[q].mean(1)) < 0; mats = np.array([[(pick(i, j) if pick else None) or mat for j in range(m - 1)] for i in range(n - 1)], object); T0 = np.asarray(tint, float); T0 = np.ones((n * m, 3)) * (T0.reshape(-1, 1) if T0.size > 3 else T0)
    for side in (1, -1):
        for k in dict.fromkeys((mats if side > 0 or not lining else np.array([[lining]])).ravel().tolist()):
            q = f[mats == k] if side > 0 or not lining else f.reshape(-1, 4); t = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); g.add(P + Q * side * thick / 2, uv, t, k, T0 * (1 if side > 0 else inner), fl if side > 0 else not fl, S); g.g -= 1
        g.g += 1
    for ring in ([I[0], I[-1]] if round_ else [np.r_[I[0], I[1:, -1], I[-1, -2::-1], I[-2::-1, 0]]]):
        k = len(ring); A = np.concatenate([P[ring] + Q[ring] * thick / 2, P[ring] - Q[ring] * thick / 2]); t = np.array([x for i in range(k - 1) for x in ((i, i + 1, k + i + 1), (i, k + i + 1, k + i))]); ff = np.cross(A[t[:, 1]] - A[t[:, 0]], A[t[:, 2]] - A[t[:, 0]]); mid = (I[1] if ring is I[0] else I[-2]) if round_ else None
        c = R[n // 2, m // 2] if mid is None else None; out = A[t].mean(1) - (c if mid is None else np.concatenate([P[mid], P[mid]])[t].mean(1)); g.add(A, A[:, :2], t, edge or mat, 1.0, np.einsum('ij,ij->', ff, out) < 0, np.concatenate([S[ring]] * 2))
    return Surf(R + N * thick / 2, N, w)

def ribbon(g, at, wide, mat, thick=.0024, tint=1.0, flat=False, over=0.0):
    """a strip laid on: at = (points, normals, weights); wide: one number or one a point"""
    P, N, S = (np.asarray(x, float) for x in at); n = len(P); d = unit(np.gradient(P, axis=0)); side = unit(np.cross(N, d)); w = np.broadcast_to(np.interp(np.linspace(0, 1, n), np.linspace(0, 1, np.size(wide)), np.ravel(wide)), n)
    prof = np.array([(-1, -.6), (-.72, 1), (.72, 1), (1, -.6)]) if flat else np.array([(-1, -.6), (0, 1.1), (1, -.6)]) if w.max() < .0064 else np.array([(-1, -.6), (-.62, .72), (0, 1.1), (.62, .72), (1, -.6)]); k = len(prof); A = P[:, None] + side[:, None] * (prof[:, 0] * w[:, None] / 2)[..., None] + N[:, None] * (prof[:, 1] * thick + over)[None, :, None]
    L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; uv = np.stack(np.broadcast_arrays(prof[:, 0][None] * w[:, None] / 2, L[:, None]), -1); i, j = np.meshgrid(np.arange(n - 1), np.arange(k - 1), indexing='ij'); a = (i * k + j).ravel(); t = np.concatenate([np.stack([a, a + 1, a + k + 1], 1), np.stack([a, a + k + 1, a + k], 1)]); F = A.reshape(-1, 3)
    ends = [(0, q, q + 1) for q in range(1, k - 1)]; e2 = [(x + (n - 1) * k, y + (n - 1) * k, z + (n - 1) * k) for x, z, y in ends]; f = np.cross(F[t[:, 1]] - F[t[:, 0]], F[t[:, 2]] - F[t[:, 0]]); flip = np.einsum('ij,ij->', f, np.repeat(N, k, 0)[t[:, 0]]) < 0; g.add(F, uv.reshape(-1, 2), t, mat, tint, flip, np.repeat(S, k, 0)); return g
def along(f, pts, steps=4, lift=0.0):
    """a smooth line through places of a surface"""
    q = curve(pts, steps) if steps > 1 else np.array(pts, float); return f(q[:, 0], q[:, 1], lift)
def hem(g, f, wide, mat, where='b', gap=0.0, n=None, thick=.0024, tint=1.0, top=0.0):
    """a border along the edges: b below, l and r at the sides, t above"""
    n = n or f.R.shape[1] * 2 - 1; m = f.R.shape[0] * 2 - 1; o = wide / 2 + gap; dv = lambda u: min(.5, o / f.high(u)); du = lambda v: min(.5, o / max(f.broad(v), 1e-6)); pts = []
    if 'l' in where: pts += [(du(v), v) for v in np.linspace(top, 1 - dv(0), m)]
    if 'b' in where: a, b_ = (du(1) if 'l' in where else 0), (1 - du(1) if 'r' in where else 1); pts += [(u, 1 - dv(u)) for u in np.linspace(a, b_, n)][('l' in where):]
    if 'r' in where: pts += [(1 - du(v), v) for v in np.linspace(1 - dv(1), top, m)][('b' in where):]
    if pts: q = np.array(pts); ribbon(g, f(q[:, 0], q[:, 1]), wide, mat, thick, tint, True)
    if 't' in where: u = np.linspace(0, 1, n); ribbon(g, f(u, [dv(x) for x in u]), wide, mat, thick, tint, True)
    return g
def sprig(g, f, u, v, way, size, mat, wide=.42, metric=None, thick=.0022, tint=1.0):
    """a small leaf laid on: way in degrees on the cloth, 0 down, 90 towards greater u"""
    mu, mv = metric or (1 / f.broad(v), 1 / f.high(u)); d = np.array([math.sin(math.radians(way)) * mu, math.cos(math.radians(way)) * mv]); t = np.linspace(0, 1, 5); q = np.array([u, v]) + d * (t * size)[:, None]; ribbon(g, f(q[:, 0], q[:, 1]), np.array([.12, .8, 1, .62, .02]) * size * wide, mat, thick, tint)
def vine(g, f, pts, wide, mat, leaf=.022, every=5, steps=5, metric=None, leafmat=None, first=1, start=2):
    """a stem with leaves by turns left and right, thinner to its end"""
    q = curve(pts, steps); n = len(q); at = f(q[:, 0], q[:, 1]); ribbon(g, at, np.linspace(wide, wide * .35, n), mat, .0026)
    for k, i in enumerate(range(start, n - 1, every)):
        mu, mv = metric or (1 / f.broad(q[i, 1]), 1 / f.high(q[i, 0])); d = (q[min(i + 1, n - 1)] - q[i - 1]) / [mu, mv]; a = math.degrees(math.atan2(d[0], d[1])); s = first * (1 if k % 2 else -1); sprig(g, f, *q[i], a + 48 * s, leaf * (1 - .35 * i / n), leafmat or mat, metric=(mu, mv))
RUNES = ([(0, 0), (0, 2)], [(0, 2), (1, 1.4), (0, .9)]), ([(0, 0), (.5, 2), (1, 0)], [(.2, .8), (.8, .8)]), ([(0, 0), (0, 2), (1, 0), (1, 2)],), ([(.5, 0), (.5, 2)], [(0, 1.3), (.5, 2), (1, 1.3)]), ([(0, 0), (1, 1), (0, 2)], [(1, 0), (1, 2)]), ([(0, 1), (.5, 2), (1, 1), (.5, 0), (0, 1)],), ([(0, 2), (0, .7), (1, 1.3), (1, 0)],), ([(0, 0), (0, 2), (1, 1.5)], [(0, 1), (1, .5)])
def runes(g, f, at, size, mat, k=0, metric=None, wide=.17, thick=.0026):
    """signs written along places (u, v) of a surface"""
    for i, (u, v) in enumerate(at):
        mu, mv = metric or (1 / f.broad(v), 1 / f.high(u))
        for s in RUNES[(i * 3 + k) % len(RUNES)]: q = np.array([(u + (x - .5) * size * .52 * mu, v - (y - 1) * size * .5 * mv) for x, y in s]); q = np.array([q[0] + (q[1] - q[0]) * t for t in (0, 1)]) if len(q) == 2 else q; ribbon(g, f(q[:, 0], q[:, 1]), size * wide, mat, thick)
def stone(g, at, r, mat='jewel', ring='gold', tall=1.0, turned=None):
    """a set stone: at = (point, normal, weights)"""
    P, N, S = at; g.hang(S); M = basis(N, (1, 0, 0) if abs(N[0]) < .9 else (0, 0, 1)); q = Shape(); q.ball((0, 0, .001), (r, r * tall, r * .55), mat, n=10)
    if ring: q.sweep([V(math.cos(a) * r * 1.12, math.sin(a) * r * 1.12 * tall, .001) for a in np.arange(14) * math.pi / 7], ROUND(6), r * .46, ring, side=None, closed=True)
    return g.put(q, M if turned is None else M @ turn((0, 0, 1), turned), P)
def leaf(g, way, up, wide, mat, trim, w, cup=.25, thick=.004, lining=None, n=9, m=7, rib=True, prof=None, rim=.006, wave=0.0, tint=1.0, veins=0):
    """a leaf that has grown along a line; up: which way its face looks; w: weights, one row for each point of the line or one for all"""
    P = curve(way, 6); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]; P = np.stack([np.interp(np.linspace(0, L[-1], n), L, P[:, i]) for i in range(3)], 1); d = unit(np.gradient(P, axis=0)); t = np.linspace(0, 1, n); up = np.atleast_2d(np.asarray(up, float)); up = np.stack([np.interp(t, np.linspace(0, 1, len(up)), up[:, i]) for i in range(3)], 1); side = unit(np.cross(up, d)); o = unit(np.cross(d, side)); o = o * np.sign((o * up).sum(1, keepdims=True))
    h = (np.interp(t, *prof) if prof else np.sin(np.pi * np.clip(.16 + .84 * t, 0, 1) ** .85) ** .8) * wide / 2; h[-1] = .0008; c = np.linspace(-1, 1, m); R = P[:, None] + side[:, None] * (h[:, None] * c)[..., None] - o[:, None] * (cup * h[:, None] * np.abs(c) ** 1.6 + wave * np.sin(t * 14)[:, None] * np.abs(c))[..., None]; w = np.asarray(w, float); w = w if w.ndim == 1 else np.stack([np.interp(t, np.linspace(0, 1, len(w)), w[:, i]) for i in range(21)], 1)[:, None]
    f = sheet(g, R, np.broadcast_to(w, (n, m, 21)), mat, np.broadcast_to(o[:, None], (n, m, 3)), thick, lining, trim, tint=tint)
    if rim:
        v = np.linspace(.0, .97, n); hh = np.maximum(2 * np.interp(v, t, h), 1e-4); e = np.minimum(.5, rim * .5 / hh); q = np.concatenate([np.stack([e, v], 1), [[.5, .995]], np.stack([1 - e, v], 1)[::-1]]); ribbon(g, f(q[:, 0], q[:, 1]), rim, trim, .0022, 1.0, True)
    if rib: v = np.linspace(.02, .93, n); ribbon(g, f(np.full(n, .5), v), np.linspace(rim * 1.1 + .001, .0015, n), trim, .0028)
    for i in range(veins):
        v = .14 + .62 * i / max(1, veins - 1)
        for s in (-1, 1): ribbon(g, f([.5, .5 + s * .22, .5 + s * .40], [v, v + .07, v + .15]), [.0032, .0026, .0008], trim, .0020)
    return f

def weigh(g, n0, f):
    """what was made since n0 hangs as f says: points in, weights out"""
    for i in range(n0, len(g.at)): g.w[i] = np.asarray(f(g.at[i]), float) * np.ones((len(g.at[i]), 21))
def follow(g, n0, s):
    P = s.R.reshape(-1, 3); W_ = s.W.reshape(-1, 21); t = cKDTree(P); weigh(g, n0, lambda q: W_[t.query(q)[1]])
def arm_of(g, way, thick, mat, w=None, suckers=None, inner=None, n=9, steps=5, flat=1.0, r1=.12, every=2, big=1.0):
    """a tentacle: thick at its root, with suckers along the side that looks towards inner; w: weights at root and tip, or a function of points"""
    P = curve(way, steps); k = len(P); t = np.linspace(0, 1, k); r = thick * ((1 - t) ** .75 * (1 - r1) + r1) ; r[-1] = thick * .03; n0 = len(g.at); g.sweep(P, ROUND(n), np.stack([r, r * flat], 1), mat, side=None)
    if suckers:
        d = unit(np.gradient(P, axis=0)); q = np.broadcast_to(np.asarray(inner, float), P.shape) if np.ndim(inner) < 2 else np.asarray(inner)
        for i in range(2, k - 2, every): o = unit(q[i] - d[i] * (q[i] @ d[i])); a = r[i] * .30 * big; g.lathe([(a * 1.05, -a * .8), (a * 1.1, a * .25), (a * .62, a * .5), (0, a * .12)], P[i] + o * r[i] * .46, o, 7, suckers)
    if callable(w): weigh(g, n0, w)
    elif w is not None:
        w = np.asarray(w, float); w = w if w.ndim == 2 else w[None]; tr = cKDTree(P); W_ = np.stack([np.interp(t, np.linspace(0, 1, len(w)), w[:, i]) for i in range(21)], 1); weigh(g, n0, lambda x: W_[tr.query(x)[1]])
    return P


# ---- measured on the body

class Round:
    """the outside of a piece of clothing, asked by angle (0 ahead, 90 to the right) and height"""
    def __init__(s, p, y0, y1, z, da=5, dy=.012):
        P = np.asarray(p.at); tree = BVHTree.FromPolygons([Vector(q) for q in P], [tuple(t) for t in p.tris.tolist()]); near = cKDTree(P); N0 = p.normals(); s.a = np.arange(0, 361, da); s.y = np.arange(y1, y0 - 1e-6, -dy); R = np.full((len(s.y), len(s.a), 3), np.nan)
        for i, y in enumerate(s.y):
            for j, a in enumerate(s.a):
                d = deg(a); h = tree.ray_cast(Vector(V(0, y, z) + d * .5), Vector(-d), .5)
                if h[0] is not None: R[i, j] = h[0]
        r = np.linalg.norm(R[..., [0, 2]] - [0, z], axis=2)
        for i in range(len(s.y)): ok = np.isfinite(r[i]); r[i] = np.interp(s.a, s.a[ok], r[i][ok], period=360) if ok.any() else r[i - 1]
        r = gaussian_filter(r, (.6, .6), mode=('nearest', 'wrap')); D = np.array([deg(a) for a in s.a]); R = V(0, 0, z) + D[None] * r[..., None]; R[..., 1] = s.y[:, None]; gx, gy = np.gradient(R, axis=0), np.gradient(R, axis=1); N = unit(np.cross(gx, gy)); N *= np.sign((N * D[None]).sum()); s.f = Surf(R, N, p.W[near.query(R.reshape(-1, 3))[1]].reshape(*R.shape[:2], 21)); s.r = r
        s.metric = lambda a, y: (1 / (2 * math.pi * np.interp(y, s.y[::-1], s.r.mean(1)[::-1])) * 360, 1.0)
    def __call__(s, a, y, lift=0.0): return s.f(np.mod(np.asarray(a, float), 360) / 360, (s.y[0] - np.asarray(y, float)) / (s.y[0] - s.y[-1]), lift)
class Flat:
    """a Round read as a sheet: u in metres to the right of an angle, v in metres down from a height"""
    def __init__(s, r, a, y, back=False): s.r, s.a, s.y, s.k = r, a, y, 360 / (2 * math.pi * .13)
    def __call__(s, u, v, lift=0.0): return s.r(s.a + np.asarray(u, float) * s.k, s.y - np.asarray(v, float), lift)
    def broad(s, v): return 1.0
    def high(s, u): return 1.0
class Yoke:
    """the shoulders as a mantle meets them: asked by angle round the neck and by steepness, 80 at the neck to 0 level with the chest"""
    def __init__(s, b, deep=.115):
        J = b.joints; s.q = V(0, J[3][1] - deep, J[3][2] + .004); skin(b); bad = b.weight('Head', 'Neck') > .45; f = b.quads[:, :, 0]; f = f[b.own[f].all(1) & ~bad[f].any(1)]; tree = BVHTree.FromPolygons([Vector(q) for q in b.at], [tuple(t) for t in np.concatenate([f[:, [0, 1, 2]], f[:, [0, 2, 3]]]).tolist()]); s.sh = abs(J_(b, 'UpperArm.L')[0]); s.a, s.e = np.arange(0, 360, 6), np.arange(80, -25, -4); r = np.full((len(s.e), len(s.a)), np.nan)
        for i, e in enumerate(s.e):
            for j, a in enumerate(s.a):
                d = s.way(a, e); h = tree.ray_cast(Vector(s.q + d * .6), Vector(-d), .6); r[i, j] = h[3] if h[0] is None else np.linalg.norm(np.array(h[0]) - s.q) if np.dot(h[1], d) != 0 else np.nan
        r = r.astype(float)
        for j in range(len(s.a)): ok = np.isfinite(r[:, j]) & (r[:, j] > .05); r[:, j] = np.interp(-s.e, -s.e[ok], r[ok, j])
        s.r = np.maximum(r, gaussian_filter(maximum_filter(r, (3, 3), mode=('nearest', 'wrap')), (1.3, 1.6), mode=('nearest', 'wrap')))
    def way(s, a, e): a, e = np.radians(a), np.radians(e); return np.stack([np.sin(a) * np.cos(e), np.sin(e) * np.ones_like(a), np.cos(a) * np.cos(e)], -1)
    def __call__(s, a, e, off=.012):
        a, e = np.broadcast_arrays(np.asarray(a, float), np.asarray(e, float)); i, j = np.clip((80 - e) / 4, 0, len(s.e) - 1.001), np.mod(a, 360) / 6; i0, j0 = i.astype(int), j.astype(int) % 60; fi, fj = i - i0, j - np.floor(j); j1 = (j0 + 1) % 60; r = (s.r[i0, j0] * (1 - fj) + s.r[i0, j1] * fj) * (1 - fi) + (s.r[i0 + 1, j0] * (1 - fj) + s.r[i0 + 1, j1] * fj) * fi
        return s.q + s.way(a, e) * (r + off)[..., None]
    def w(s, P):
        P = np.asarray(P, float); x = P[..., 0]; f = np.clip((np.abs(x) - s.sh * .55) / (s.sh * .6), 0, 1)[..., None]; out = on('Chest') * (1 - f)
        for k, sg in SIDES: out = out + f * (on('Shoulder.' + k) * .6 + on('UpperArm.' + k) * .4) * (x * sg > 0)[..., None]
        return out
def mantle(g, b, y, low, mat, trim, start=60, off=.012, stand=.0, n=8, m=61, a0=0, a1=360, thick=.005, lining=None, fold=(0, 0), border=.010, tint=1.0, sides=False, drop=0.0):
    """round the neck and over the shoulders. low(a): the steepness its hem reaches; stand: how far the hem stands off; drop(a): how far it then hangs straight down"""
    A = np.linspace(a0, a1, m); lo = np.array([low(a) for a in A]); st = np.array([start(a) if callable(start) else start for a in A]); dr = np.array([drop(a) if callable(drop) else drop for a in A]); R = []
    for t in np.linspace(0, 1, n): R.append(y(A, st + (lo - st) * t, off + stand * t ** 2 + fold[0] * t * np.cos(np.radians(A) * fold[1])) - UP * (dr * t ** 2)[:, None])
    R = np.array(R); f = sheet(g, R, y.w(R), mat, R - y.q, thick, lining, trim, tint=tint)
    if border: hem(g, f, border, trim, 'lbr' if sides else 'b', n=m * 2 - 1 if m < 50 else m)
    return f
def panel(g, b, a, span, y0, long, mat, grow=.014, flare=.02, tip=None, follow=(.35, .96), n=8, m=9, thick=.004, lining=None, edge=None, fold=(0, 0), back=.0, tint=1.0, both=False, narrow=None, keep=.02):
    """a piece of a skirt: round the angle a, span degrees wide, from y0 down. tip(u): so much longer at u; narrow(v): its share of the width there; follow: the thigh's share above and below; both: hangs between both thighs; back: how far its hem is pulled behind"""
    hip = b.joints[0][1]; R, w = [], []; us = np.linspace(-1, 1, m)
    for v in np.linspace(0, 1, n):
        row, ww = [], []; k = 1 if narrow is None else narrow(v)
        for u in us:
            L = long + (tip(u) if tip else 0); yy = y0 - v * L; an = a + u * span / 2 * k; r = outline(b, max(yy, hip - .055), an); d = unit(V(r[0], 0, r[2] - b.joints[0][2] * .5)); P = V(r[0], yy, r[2]) + d * (grow + flare * v + fold[0] * v * math.cos(u * fold[1] * math.pi)) - V(0, 0, back * v * v); f = follow[0] + (follow[1] - follow[0]) * min(1, v * 1.25)
            sR = float(smooth(-.05, .05, P[0])) if both else float((math.sin(math.radians(a)) > 0)); row.append(P); ww.append(on('Hips', 1 - f) + on('UpperLeg.R', f * sR) + on('UpperLeg.L', f * (1 - sR)))
        R.append(row); w.append(ww)
    R = np.array(R); w = as_skin(b, R, math.sin(math.radians(a)) > 0) if follow[1] > .9 and not both else np.array(w); return sheet(g, R, w, mat, R - V(0, 0, b.joints[0][2]) * [0, 1, 1] - R * [0, 1, 0], thick, lining, edge, tint=tint)
def as_skin(b, P, right):
    """weights of the skin below, for what lies on one thigh: it bends where that bends"""
    if not hasattr(b, 'low'): skin(b); i = b.own & (b.weight('Hips', 'Spine', 'UpperLeg.L', 'UpperLeg.R') > .7); b.low = cKDTree(b.at[i]), b.W[i]
    d, i = b.low[0].query(P, 12); w = (b.low[1][i] / (d + .01)[..., None]).sum(-2); w /= w.sum(-1, keepdims=True); f = np.clip(w[..., B['UpperLeg.L']] + w[..., B['UpperLeg.R']], 0, 1)[..., None]; q = w[..., B['Spine']][..., None]; return on('Spine') * q + on('UpperLeg.' + ('R' if right else 'L')) * f + on('Hips') * np.clip(1 - f - q, 0, 1)
class Limb:
    """a sheet round one bone of a limb, close to what is worn there: u round it from behind by the right, v along it from t0 to t1"""
    def __new__(cls, b, bone, t0, t1, off, n=24):
        i = B[bone]; a, e = b.joints[i], b.ends[i]; d = unit(e - a); h = unit(V(0, 0, -1) + d * d[2]); q = np.cross(d, h); A = np.linspace(0, 2 * math.pi, n + 1); O = np.array([h * math.cos(x) + q * math.sin(x) for x in A]); T = np.linspace(t0, t1, 9); r = np.array([[reach(b, bone, a + (e - a) * t, d, o, .025) for o in O] for t in T]); r = gaussian_filter(r, (.7, .7), mode=('nearest', 'wrap')); R = np.array([a + (e - a) * t for t in T])[:, None] + O[None] * (r + off)[..., None]; return Surf(R, np.broadcast_to(O[None], R.shape), np.broadcast_to(on(bone), (*R.shape[:2], 21)))
def outline(b, y, a):
    """the trunk's outline at a height, at an angle"""
    c = b.__dict__.setdefault('_outline', {}); k = round(y / .006); T = c.get(k)
    if T is None: T = c[k] = round_at(b, k * .006, 0, 72)
    i = (a / 5) % 72; j = int(i); f = i - j; return T[j] * (1 - f) + T[(j + 1) % 72] * f
def limb_frame(b, up, lo, s):
    A, M, E = J_(b, f'{up}.{s}'), J_(b, f'{lo}.{s}'), b.ends[B[f'{lo}.{s}']]; d0, d1 = unit(M - A), unit(E - M)
    def at(t): k = float(smooth(.80, 1.20, t)); return (A + (M - A) * t if t < 1 else M + (E - M) * (t - 1)), unit(d0 * (1 - k) + d1 * k), k
    return at
def girth(b, bone, t, q=97):
    """half the thickness of a limb at a share of its length"""
    i = B[bone]; a, e = b.joints[i], b.ends[i]; L = np.linalg.norm(e - a); d = (e - a) / L; s = skin(b) & (b.W[:, i] > .4) & (np.abs((b.at - a) @ d / L - t) < .10); P = b.at[s]; return np.percentile(np.linalg.norm(P - a - ((P - a) @ d)[:, None] * d, axis=1), q) if s.sum() > 5 else .04
class Arm:
    """the top of an arm, asked by how far along it (0 the shoulder's joint, 1 the elbow; below 0 towards the neck) and by angle: 0 outside, 90 ahead"""
    def __init__(s, b, Y, side):
        s.b, s.Y, s.side = b, Y, side; s.sx = -1 if side == 'L' else 1; s.A, s.E = J_(b, 'UpperArm.' + side), b.ends[B['UpperArm.' + side]]; s.d = unit(s.E - s.A); s.L = np.linalg.norm(s.E - s.A); s.o = unit(V(s.sx, 1, 0) - s.d * (V(s.sx, 1, 0) @ s.d)); s.c = {}
    def out(s, a): return s.o * math.cos(math.radians(a)) + V(0, 0, 1) * math.sin(math.radians(a))
    def __call__(s, t, a=0, off=.012):
        o = s.out(a); c = s.A + s.d * s.L * t; k = (round(max(t, .12), 2), a)
        if k not in s.c: s.c[k] = reach(s.b, 'UpperArm.' + s.side, s.A + s.d * s.L * k[0], s.d, o)
        return c + o * (s.c[k] + off)
    def w(s, t): f = float(smooth(-.25, .45, t)); return W(**{'Shoulder_' + s.side: (1 - f) * .75, 'UpperArm_' + s.side: f + (1 - f) * .25})
    def leaf(s, g, ts, a, wide, off, mat, trim, start=(55, 34), az=None, lift=0.0, **kw):
        """a leaf or a plate from the neck over the shoulder and down the arm; lift: how far its end stands off"""
        az = (90 - a * .75) if az is None else az; P = [s.Y(s.sx * az, e, off) for e in start] + [s(t, a, off + lift * (max(0, t) / max(ts[-1], .01)) ** 2) for t in ts]; O = [unit(p - s.Y.q) for p in P[:len(start)]] + [s.out(a) for t in ts]; w = [s.Y.w(p) for p in P[:len(start)]] + [s.w(t) for t in ts]; return leaf(g, P, O, wide, mat, trim, w, **kw)
def reach(b, bone, c, d, o, wide=.02):
    """how far a limb goes from a point of its axis towards o"""
    for few in (.4, .2, .02):
        s = skin(b) & (b.W[:, B[bone]] > few) & (np.abs((b.at - c) @ d) < wide)
        if s.any(): return float(((b.at[s] - c) @ o).max())
    return .04
def loose(g, b, s, ts, grow, mat, up='UpperArm', lo='LowerArm', droop=0, hang=V(0, -.45, -.9), n=21, tip=None, fold=(0, 0), thick=.004, lining=None, edge=None, tint=1.0, squash=None, top=None):
    """cloth round a whole limb in one piece, over its joint: ts 0 to 1 the upper part, 1 to 2 the lower. grow(t), droop(t): how loose, how much more on the side that hangs; tip(a): the hem's further way, by the angle from there"""
    at = limb_frame(b, up, lo, s); sx = -1 if s == 'L' else 1; R, w = [], []; gi = lambda t: np.interp(t, [.25, .6, .9, 1.15, 1.45, 1.9], [girth(b, f'{up}.{s}', x) for x in (.25, .6, .9)] + [girth(b, f'{lo}.{s}', x) for x in (.15, .45, .85)])
    for i, t in enumerate(ts):
        c, d, k = at(t); h = unit(hang - d * (hang @ d)); q = np.cross(d, h); r = gi(t) + grow(t); row = []
        for a in np.linspace(0, 2 * math.pi, n): rr = r + (droop(t) if droop else 0) * (.5 + .5 * math.cos(a)) ** 1.5 + fold[0] * min(1, max(0, (t - ts[0]) / (ts[-1] - ts[0]))) * math.cos(a * fold[1]); o = h * math.cos(a) + q * math.sin(a); p = c + o * rr + (d * tip(a) if tip and i == len(ts) - 1 else 0); row.append(squash(p, t) if squash else p)
        R.append(row); u = W(**{f'{up}_{s}': 1 - k, f'{lo}_{s}': k}); w.append(u if top is None or t > .3 else u * (t / .3) + top * (1 - t / .3))
    R = np.array(R); c = np.array([at(t)[0] for t in ts])[:, None]; return sheet(g, R, np.repeat(np.array(w)[:, None], n, 1), mat, R - c, thick, lining, edge, tint=tint)

def thin(p, share):
    """the same piece in fewer triangles, its rims kept"""
    import bpy
    t = p.tris; uv = np.concatenate([p.uv[:, [0, 1, 2]], p.uv[:, [0, 2, 3]]]); ok = (t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 2] != t[:, 0]); t, uv = t[ok], uv[ok]; m = bpy.data.meshes.new('thin'); m.from_pydata(p.at.tolist(), [], t.tolist()); m.uv_layers.new(name='u'); m.uv_layers['u'].data.foreach_set('uv', uv.ravel()); o = bpy.data.objects.new('thin', m); bpy.context.scene.collection.objects.link(o)
    d = o.modifiers.new('d', 'DECIMATE'); d.ratio = share; d.use_collapse_triangulate = True; e = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); A = np.zeros(len(e.vertices) * 3); e.vertices.foreach_get('co', A); A = A.reshape(-1, 3); L = np.zeros(len(e.loops), int); e.loops.foreach_get('vertex_index', L); U = np.zeros(len(e.loops) * 2); e.uv_layers['u'].data.foreach_get('uv', U); q = L.reshape(-1, 3); U = U.reshape(-1, 3, 2); bpy.data.objects.remove(o); bpy.data.meshes.remove(m)
    dd, i = cKDTree(p.at).query(A, 3); w = 1 / (dd + 1e-5); w /= w.sum(1, keepdims=True); r = Piece(A, q[:, [0, 1, 2, 2]], U[:, [0, 1, 2, 2]], (p.W[i] * w[..., None]).sum(1)); r.tag = (p.tag[i] * w).sum(1); return r
def base(g, b, legs='robe', glove='leather', boot='leather', shaft=.45, under_='under', legtint=.62, wrist=True, trim='robe_trim', sole='dark_leather', shaftmat=None, folds=.0022, yoke_=None, tight=False):
    """what lies under everything: neck, forearms, trousers, boots and gloves"""
    J = b.joints; hip = J[0][1]; x, y, z = b.at.T; ta, wa = limb(b, 'LowerArm'); hand = b.weight('Hand.L', 'Hand.R'); neck = J[3][1]; collar = neck + .012 - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar); arm = b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R') > .3
    p = b.cut(collar, y - neck + .07, np.where(arm, -.1, .1)); p.relax(8, .5); p.push(.0035); g.fit(thin(p, .6), under_); ts, _ = limb(b, 'UpperArm'); body = b.weight('Hips', 'Spine', 'Neck', 'Head') < .5; p = b.cut(neck - .02 - y, y - (J[2][1] + .11), .32 - np.where(np.abs(x) > abs(J[6][0]) * .8, ts, 0), np.where(body, .1, -.1)); p.relax(6, .5); p.push(.0060); g.fit(thin(p, .5), yoke_ or legs, None, .7)
    if wrist: g.fit(thin(sleeve(b, 'LowerArm', .10, .97, .0045, 8, .002, .004, hard=False), .45), under_)
    tl, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), .84 - tl, hip + .06 - y); q.relax(12, .5); q.push(.0035 if tight else .0065 + folds * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, .003 if tight else .0062); g.fit(thin(q, .6), legs, None, legtint)
    if shaft: g.fit(thin(sleeve(b, 'LowerLeg', shaft, .90, .011, 12, .003, .010, (.004, 0)), .55), shaftmat or boot, trim)
    p = hands(b); p.push(.002); p.tag[:] = 0; g.fit(thin(p, .40), glove); boots(g, b, boot, sole=sole)
def tunic(g, b, mat, trim, low=.03, push=.010, flare=.006, folds=.0030, seed=6, collar=.0, relax=50):
    """round the trunk; gives the piece and its outside"""
    J = b.joints; hip = J[0][1]; p = trunk(b, hip + low, J[3][1] + .002, push, relax=relax, folds=folds, seed=seed); f = smooth(hip + .12, hip + .03, p.at[:, 1]); p.push(flare * f); edge(b, p, .003, .010, .008, collar); g.fit(thin(p, .58), mat, trim); return p, Round(p, hip + low + .005, J[3][1] - .04, J[2][2] + .035)
def neck_ring(b, rows, a0=0, a1=360, m=33, w=None):
    """rings round the neck: (height over its root, radius across, radius along, how far back)"""
    J = b.joints; c = J[3]; A = np.linspace(a0, a1, m); return np.array([[c + V(math.sin(math.radians(a)) * rx, h(a) if callable(h) else h, math.cos(math.radians(a)) * rz - bk) for a in A] for h, rx, rz, bk in rows])
def hair(g, b, y, push=.007):
    """the hair below a hat, its edge turned in to the skin (as in looks_hats.py)"""
    for d in (0, .002, -.002, .004, -.004, .007):
        q = b.cut(scalp(b)[0] - .02, y + d - b.at[:, 1]); q.relax(3, .5)
        if np.isfinite(q.at[np.unique(q.quads)]).all(): break
    q.at = np.nan_to_num(q.at); n0 = q.normals(); d = cKDTree(q.at[np.concatenate(q.loops())]).query(q.at)[0]; near = push * (.55 + .45 * np.clip(d / .03, 0, 1)); q.push(near)
    for ring in q.loops():
        if len(ring) > 5: q.rim(ring, [-n0[ring] * (near[ring, None] + .004)], 0)
    q.W[:] = on('Head'); return g.fit(thin(q, .55), 'hair_' + b.who)
def head(b): g = Suit(b); h = Skull(b); g.hang('Head'); return g, h, h.eye[1], h.r
def tube_cone(h, y0, H, ways, n=32, wave=0.0):
    """rings of a hat that wander: (share of its height, how much wider than the head, x, z)"""
    rows = []
    for i, (t, gr, dx, dz) in enumerate(ways): rows.append([V(p[0] + dx, p[1] + wave * math.sin(3 * a + i * 1.3) * (0 < i < len(ways) - 1) + lean * p_, p[2] + dz) for p, a, p_, lean in ((p, math.radians(j * 360 / n), (p[2] - h.z) / h.d, -.030 * max(0, t - .35)) for j, p in enumerate(h.ring(y0 + H * t, gr, n)))])
    return np.array(rows)


# ---- Enchanted: a wood in leaf

def robe14(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; k = J[3][1] / 1.356; cream, bark_ = 'cloth#E4DCB4', 'leather#6B4A2C'; base(g, b, 'robe', bark_, bark_, .42, cream, .50); p, r = tunic(g, b, 'robe', 'robe', collar=.004)
    # vines of gold: two climb the breast, a whole tree of them stands on the back
    F = Flat(r, 0, hip + .075); up = lambda pts: [(x, -y * k) for x, y in pts]
    for s in (-1, 1):
        vine(g, F, up([(s * .010, 0), (s * .038, .045), (s * .016, .095), (s * .048, .145), (s * .030, .19), (s * .070, .235)]), .0115, 'robe_trim', .038, 4, 5, first=s)
        vine(g, F, up([(s * .032, .040), (s * .078, .050), (s * .092, .085), (s * .072, .105), (s * .060, .086)]), .0080, 'robe_trim', .030, 5, 4, first=s)
    Bk = Flat(r, 180, hip + .075); ribbon(g, along(Bk, up([(0, 0), (.004, .08), (-.004, .16), (0, .27)]), 6), [.021, .016, .013, .008], 'robe_trim', .0034)
    for s in (-1, 1):
        for y0, x1, y1, q in ((.02, .085, .085, 1), (.085, .100, .170, 1), (.155, .085, .235, .9)): vine(g, Bk, up([(0, y0), (s * x1 * .45, y0 + .018), (s * x1, (y0 + y1) / 2 + .005), (s * x1 * .92, y1), (s * x1 * .62, y1 - .004), (s * x1 * .60, y1 - .026)]), .0115 * q, 'robe_trim', .038, 4, 5, first=-s)
    # skirts: cream below, and over it leaves as long as the thigh
    for s, sx in SIDES:
        f = panel(g, b, sx * 46, 82, hip + .045, .235 * k, cream, .010, .016, tip=lambda u: .012 * math.cos(u * 9), m=11, follow=(.35, .96), tint=.92); hem(g, f, .010, 'robe_trim', 'b')
        f = panel(g, b, sx * 134, 88, hip + .045, .39 * k, cream, .010, .024, fold=(.007, 3), m=13, follow=(0, .28), back=.035, tint=.92); hem(g, f, .010, 'robe_trim', 'b')
        for a, L, wd, fo, bk in ((95, .30, 46, (.22, .52), .012), (22, .235, 40, (.35, .96), 0), (60, .265, 44, (.35, .92), 0), (128, .385, 44, (.03, .26), .035), (162, .425, 40, (0, .26), .040)):
            f = panel(g, b, sx * a, wd, hip + .055, L * k, 'robe', .017 + .003 * (a in (60, 162)), .028, None, fo, 10, 9, .0045, 'cloth#2F5A38', 'robe_trim', back=bk, narrow=lambda v: max(.02, (.80 + .55 * v - .15 * v ** 2) if v < .45 else 1.017 * math.cos((v - .45) / .55 * math.pi / 2) ** .62), tint=(1.0, .86, .93)[int(a) % 3])
            u, v = np.full(9, .5), np.linspace(.04, .93, 9); ribbon(g, f(u, v), np.linspace(.0085, .002, 9), 'robe_trim', .003); v = np.linspace(0, .965, 13); e = lambda x: min(.5, .0036 / max(f.broad(x), 1e-4)); q = np.array([(e(x), x) for x in v] + [(.5, .995)] + [(1 - e(x), x) for x in v[::-1]]); ribbon(g, f(q[:, 0], q[:, 1]), .0072, 'robe_trim', .0024, 1.0, True)
            for i in range(4):
                for t in (-1, 1): v = .16 + .17 * i; ribbon(g, f([.5, .5 + t * .20, .5 + t * .36], [v, v + .055, v + .125]), [.0040, .0032, .001], 'robe_trim', .0020)
        t = Limb(b, 'UpperLeg.' + s, .30, .86, .010); o = .25 if sx > 0 else .75; m = (t.broad(.5) ** -1, t.high(.5) ** -1); [vine(g, t, [(o + sx * e0, 1), (o - sx * .05, .72), (o + sx * .06, .46), (o - sx * .02, .20), (o + sx * .03, .0)], .0085, 'robe_trim', .036, 4, 4, metric=m, first=sx * q) for e0, q in ((.0, 1),)]
    # a girdle of two twigs wound round each other
    c = np.array([outline(b, hip + .060, a) for a in np.arange(0, 360, 5)]); m0 = V(0, hip + .060, c[:, 2].mean())
    for q in (0, math.pi):
        n0 = len(g.at); g.hang(W(Hips=.6, Spine=.4)); g.sweep([m0 + (p_ - m0) * (1 + (.022 + .0055 * math.cos(i * math.pi / 4 + q)) / np.linalg.norm(p_ - m0)) + UP * .009 * math.sin(i * math.pi / 4 + q) for i, p_ in enumerate(c)], ROUND(6), .013, 'robe_trim' if q else bark_, side=UP, closed=True)
    o = outline(b, hip + .060, 0) + V(0, 0, .030); g.hang(W(Hips=.6, Spine=.4)); [g.put(petal(.034, .020, 'robe_trim'), basis(V(0, 0, 1)) @ turn((0, 0, 1), i * 60), o) for i in range(6)]; stone(g, (o + V(0, 0, .004), V(0, 0, 1), W(Hips=.6, Spine=.4)), .0125)
    # sleeves that open like a flower, over cream ones laced with gold
    for s, sx in SIDES:
        f = loose(g, b, s, [.02, .2, .45, .7, .9, 1.05, 1.2, 1.38, 1.55, 1.68], lambda t: .008 + .024 * smooth(1.0, 1.7, t), 'robe', droop=lambda t: .034 * smooth(1.0, 1.7, t), n=25, tip=lambda a: .036 * abs(math.cos(a * 2.5)) ** 1.3 - .008, fold=(.004, 5), lining=cream, edge='robe_trim', top=W(**{'Shoulder_' + s: .5, 'UpperArm_' + s: .5})); hem(g, f, .011, 'robe_trim', 'b')
        for q in (0, .5): vine(g, f, [(q + .02, .97), (q + .10, .80), (q - .03, .62), (q + .07, .45), (q + .0, .30)] if q else [(.98, .92), (.90, .78), (.97, .62), (.88, .45), (.95, .30)], .006, 'robe_trim', .026, 5, 5)
        ringed(g.hang('LowerArm.' + s), b, 'LowerArm.' + s, .86, .008, .012, 'robe_trim'); ringed(g, b, 'LowerArm.' + s, .72, .007, .006, 'robe_trim')
        # boots: leaves turned down over their tops
        a, e = J_(b, 'LowerLeg.' + s), b.ends[B['LowerLeg.' + s]]; d = unit(e - a); g.hang('LowerLeg.' + s); 
        for i in range(6): o = unit(deg(i * 60 + 0) - d * (deg(i * 60) @ d)); q = a + d * .155 * k; rr = reach(b, 'LowerLeg.' + s, q, d, o) + .010; leaf(g, [q + o * (rr - .003), q + o * (rr + .010) - d * .006, q + o * (rr + .014) + d * .030, q + o * (rr + .006) + d * .072], o, .062, 'robe', 'robe_trim', on('LowerLeg.' + s), .18, .003, n=6, m=5, rim=.0045)
    # the cape of leaves: a ruff round the neck, long ones over the arms
    Y = Yoke(b); under_ = mantle(g, b, Y, lambda a: 30 - 16 * abs(math.sin(math.radians(a))) ** 2, 'robe', 'robe_trim', 64, .010, .004, 6, 49, tint=.62, border=0)
    def over(a, e0, e1, wd, off, st, mat='robe', L=0.0, **kw):
        t = np.linspace(0, 1, 5); P = Y(np.full(5, a), e0 + (e1 - e0) * t, off + st * t ** 1.5) - UP * (L * t ** 3)[:, None]; O = unit(P - Y.q); return leaf(g, P, O, wd, mat, 'robe_trim', Y.w(P), **kw)
    for s in 'LR':
        A = Arm(b, Y, s); kw = dict(n=11, m=9, rim=.0075, cup=.16, lining='cloth#2F5A38', thick=.0045, veins=3)
        for a, end, wd, off, li, tn in ((58, .50, .105, .022, .014, .84), (-58, .50, .105, .022, .014, .84), (0, .66, .135, .032, .026, 1.04)): A.leaf(g, (-.05, .18, end * .7, end), a, wd, off, 'robe', 'robe_trim', lift=li, tint=tn, **kw)
    for i in range(12): a = 15 + i * 30; over(a, 66, 34 - 6 * abs(math.cos(math.radians(a))), .068, .036, .010, rim=.005, veins=0, n=7, m=7, tint=1.12, cup=.14, thick=.0035)
    # a collar of three petals a side, open ahead
    for i, a in enumerate((58, 100, 142, 180, 218, 260, 302)): d = deg(a); q = J[3] + V(d[0] * .064, -.006, d[2] * .066); leaf(g, [q, q + UP * .030 + d * .008, q + UP * .058 + d * .026], d, .054, 'robe', 'robe_trim', W(Chest=.6, Neck=.4), -.12, .0035, n=6, m=5, rim=.0045, tint=1.0, lining=cream, prof=([0, .5, 1], [.9, 1, 0]))
    f = Y(0, 47, .040); stone(g, (f, unit(f - Y.q), on('Chest')), .017, tall=1.3)
    return g
def petal(L, wide, mat, thick=.004, n=5):
    """flat, from the middle along +y, looking along +z"""
    q = Shape(); t = np.linspace(0, 1, n); h = np.sin(np.pi * np.clip(.12 + .88 * t, 0, 1)) ** .7 * wide / 2; h[-1] = .0006; q.plate([(x, y * L) for x, y in zip(h, t)] + [(-x, y * L) for x, y in zip(h[::-1], t[::-1])][1:], thick, mat, bevel=.001, bulge=thick * .5); return q
def hat14(b):
    """wide as a tree's shade, its point bent by the wind; the runes round it glow"""
    g, h, y, r = head(b); y0 = y + r * 2.1; hair(g, b, y0 + .010); H = .285; ways = [(-.02, .013, 0, 0), (.06, .013, 0, 0), (.14, .012, 0, 0), (.24, .008, 0, -.001), (.36, -.007, .003, -.008), (.48, -.022, .006, -.020), (.60, -.036, .008, -.040), (.72, -.048, .008, -.070), (.82, -.057, .004, -.104), (.89, -.065, -.004, -.138)]; rows = tube_cone(h, y0, H, ways, 22, .0018); tip = rows[-1].mean(0) + V(-.004, .000, -.034); w = on('Head'); c = rows.mean(1)
    f = sheet(g, rows, w, 'robe', rows - c[:, None], .005); shell(g, rows[-2:], 'robe', .004, top=tip)
    # the brim: broad, rolling, dipped before and behind
    R = np.array([[V(math.sin(a) * (h.x + .006 + o * 1.0), y0 + .003 + .55 * o * (.16 - .52 * math.cos(a) ** 2 - .10 * o / .13) + .010 * math.sin(4 * a + .6) * (o / .125) ** 2, h.z + math.cos(a) * (h.d + .006 + o * 1.02)) for a in np.linspace(0, 2 * math.pi, 37)] for o in (0, .028, .062, .096, .125)]); b_ = sheet(g, R, w, 'robe', UP, .0055, 'cloth#2F5A38', 'robe_trim'); hem(g, b_, .013, 'robe_trim', 'b', n=37); ribbon(g, b_(np.linspace(0, 1, 37), np.full(37, .74)), .004, 'robe_trim', .002, 1, True)
    for i in range(6): vine(g, b_, [(i / 6 + .005, .20), (i / 6 + .05, .52), (i / 6 + .10, .26), (i / 6 + .145, .55)], .0055, 'robe_trim', .022, 4, 3)
    # the band and what is written on it
    band_ = np.array([h.ring(y0 + q, gr, 28) for q, gr in ((.050, .0165), (.046, .0185), (.012, .0195), (.006, .0185))]); s = sheet(g, band_, w, 'cloth#1D3A28', band_ - V(0, y0, h.z), .003); [g.sweep(h.ring(y0 + q, .0195, 28)[:-1], ROUND(5), .0075, 'robe_trim', side=UP, closed=True) for q in (.006, .051)]; runes(g, s, [((i + .5) / 12, .50) for i in range(12)], .030, 'jewel', wide=.19)
    # vines up the cone, and a twig with leaves behind the band
    for q in (.06, .40, .73): vine(g, f, [(q, .20), (q + .09, .36), (q + .02, .52), (q + .11, .68), (q + .05, .82)], .006, 'robe_trim', .022, 4, 5)
    p = V(h.x + .020, y0 + .032, h.z + .014); g.sweep(curve([p + V(0, -.012, .03), p, p + V(.018, .040, -.028), p + V(.030, .092, -.062)], 4), ROUND(6), [.009, .008, .003], 'dark_wood', side=None)
    for o, d, L in ((V(.004, .012, -.006), V(.55, .70, .35), .062), (V(.014, .038, -.024), V(.8, .35, -.5), .066), (V(.022, .064, -.042), V(-.1, .8, .55), .056), (V(.028, .088, -.060), V(.5, .7, -.6), .064)): d = unit(d); q = p + o; leaf(g, [q, q + d * L * .5 + UP * .006, q + d * L], unit(np.cross(d, V(.3, 0, 1))) * 1.0 + V(.4, 0, 0), .034, 'cloth#7FB04A', 'robe_trim', w, .15, .003, n=5, m=3, rim=0)
    for i, a in enumerate((8, 128, 248)): q = tip + deg(a) * .003; leaf(g, [q, q + deg(a) * .012 - UP * .008 + V(0, 0, -.012), q + deg(a) * .010 - UP * .012 + V(0, 0, -.040)], deg(a) + UP * .2, .022, 'robe_trim', 'robe_trim', w, .1, .003, n=5, m=3, rim=0, rib=False)
    g.ball(tip + V(0, -.004, -.018), .0095, 'jewel', n=10); return g
def staff14(b):
    """grown, not made: a living branch that has closed its fingers round a stone"""
    s = Shape(); L0, L1 = -.54, .56; t = np.linspace(0, 1, 15); y = L0 + (L1 - L0) * t; grip_ = 1 - np.exp(-(y / .10) ** 4); way = np.stack([.010 * np.sin(t * 8) * grip_, y, .009 * np.cos(t * 6.5) * grip_], 1); s.sweep(way, ROUND(8), [.010, .018, .021, .020, .024, .021, .022, .026, .030], 'wood', side=(1, 0, 0)); s.sweep([(0, -.055, 0), (0, .055, 0)], ROUND(9), .0275, 'leather#6B4A2C', side=(1, 0, 0)); [s.lathe([(.0135, -.004), (.0165, 0), (.0135, .004)], (0, q, 0), UP, 10, 'robe_trim') for q in (-.058, .058)]; e = way[-1]
    for i, (a, H, o) in enumerate(((0, .160, .058), (2.1, .140, .054), (4.2, .125, .050))): d = V(math.cos(a), 0, math.sin(a)); q = V(-d[2], 0, d[0]); s.sweep(curve([e - UP * .05 + d * .006, e + d * .034 + UP * .004, e + d * o + UP * .050 + q * .012, e + d * o * .72 + UP * H * .72 + q * .020, e + d * .012 + UP * H + q * .010], 4), ROUND(6), [.022, .019, .015, .010, .002], 'wood', side=None)
    s.ball(e + UP * .062, (.027, .034, .027), 'jewel', n=12, cut=7); at = lambda q, r: V(np.interp(q, y, way[:, 0]) + math.cos(q * 26) * r, q, np.interp(q, y, way[:, 2]) + math.sin(q * 26) * r)
    s.sweep([at(q, .014) for q in np.linspace(.09, .58, 42)], ROUND(5), [.008, .007, .004], 'robe_trim', side=None); s.sweep([at(q, .012) for q in np.linspace(-.48, -.09, 26)], ROUND(5), [.003, .007, .006], 'robe_trim', side=None)
    def tuft(p, d, L): d = unit(d); s.put(petal(L, L * .5, 'cloth#6FA544', .004), np.stack([unit(np.cross(d, V(.3, .2, 1))), d, unit(np.cross(unit(np.cross(d, V(.3, .2, 1))), d))], 1), p)
    for q, L in ((.18, .042), (.31, .046), (.44, .050), (-.24, .038)): p = at(q, .016); d = unit(p - V(0, q, 0)) + UP * .8; tuft(p, d, L); tuft(p, d + V(d[2], 0, -d[0]) * 1.1, L * .8)
    for i in range(3): a = i * 2.1 + .8; d = V(math.cos(a), .35, math.sin(a)); tuft(e + V(math.cos(a), 0, math.sin(a)) * .020 - UP * .006, d, .056)
    return s


# ---- Boundless: layers that flow into one another

def loop8(n, w, h): t = np.arange(n) * 2 * math.pi / n; return np.stack([w * np.sin(t), h * np.sin(2 * t), .0 * t], 1)
def long_legs(g, b, s, mat, ts, grow, trim, border, lining=None, fold=(.006, 6), tint=1.0, n=25):
    """a divided robe: loose cloth round one leg, over the knee, close on the side of the bicycle; above it follows the thigh, so that a skirt can lie on it"""
    sx = -1 if s == 'L' else 1; at = limb_frame(b, 'UpperLeg', 'LowerLeg', s); R, w = [], []; A = np.linspace(0, 2 * math.pi, n)
    for t in ts:
        c, d, k = at(t); h = unit(V(0, 0, -1) + d * d[2]); q = np.cross(d, h); O = [h * math.cos(a) + q * math.sin(a) for a in A]; bones = ['UpperLeg'] * (t < 1.15) + ['LowerLeg'] * (t > .85); r = gaussian_filter([max(reach(b, f'{x}.{s}', c, d, o) for x in bones) for o in O[:-1]], 1.5, mode='wrap'); r = np.r_[r, r[:1]]; m = (t - ts[0]) / (ts[-1] - ts[0])
        row = np.array([c + o * (x + .009 + (grow(t) + fold[0] * m * math.cos(a * fold[1])) * (1 if o[0] * sx > -.2 else .25)) for a, o, x in zip(A, O, r)]); f = float(smooth(.62, .85, t)); R.append(row); w.append((as_skin(b, row, sx > 0) if f < 1 else np.zeros((n, 21))) * (1 - f) + W(**{'UpperLeg_' + s: 1 - k, 'LowerLeg_' + s: k}) * f)
    R = np.array(R); c = np.array([at(t)[0] for t in ts])[:, None]; f = sheet(g, R, np.array(w), mat, R - c, .004, lining, trim, tint=tint); hem(g, f, border, trim, 'b'); return f
def robe15(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; k = J[3][1] / 1.356; white, deep, silver = 'cloth#F3EFFA', 'cloth#3C2560', 'polish'; base(g, b, 'robe', white, 'cloth#4A2C78', .40, white, .80, yoke_='robe', tight=True); p, r = tunic(g, b, 'robe', 'robe_trim', folds=.0022); waist = W(Hips=.6, Spine=.4)
    # crossed over the breast; and the sign itself, large, between the shoulder blades
    F = Flat(r, 0, J[3][1] - .035)
    for s, lift in ((1, 0), (-1, .003)): at = along(F, [(-s * .062, 0), (-s * .044, .055), (-s * .004, .130), (s * .052, .215 * k), (s * .085, .275 * k)], 5, lift); ribbon(g, at, .034, 'robe_trim', .003, 1, True); ribbon(g, (at[0] + at[1] * .003, at[1], at[2]), .008, silver, .0022)
    Bk = Flat(r, 180, J[3][1] - .135 * k); q = loop8(44, .098, .064) * [1, 1, 0]; q = np.concatenate([q, q[:2]]); at = Bk(q[:, 0], q[:, 1], .001); ribbon(g, at, .024, 'robe_trim', .0036, 1, True); ribbon(g, (at[0] + at[1] * .0036, at[1], at[2]), .007, silver, .0022); stone(g, tuple(x[0] for x in Bk([0.], [0.], .005)), .013, ring=silver)
    # three layers, each over the next, all of them hemmed; and a divided robe down to the calves
    for s, sx in SIDES:
        q = long_legs(g, b, s, white, [.22, .42, .62, .80, .94, 1.08, 1.24, 1.44, 1.68], lambda t: .002 + .060 * smooth(.6, 1.68, t) ** 1.2, 'robe_trim', .014, deep, (.010, 7)); o = .25 if sx > 0 else .75; [ribbon(g, along(q, [(o, v) for v in (.02, .3, .6, .88)], 4, e), wd, mt, .0028, 1, True) for wd, mt, e in ((.030, 'robe_trim', 0), (.006, silver, .003))]
        for i, (L, L2, gr, mat, tn) in enumerate(((.285, .425, .014, 'robe', .90), (.205, .310, .020, white, 1.0), (.125, .190, .026, 'robe', 1.04))):
            f = panel(g, b, sx * 47, 92, hip + .050, L * k, mat, gr, .030, tip=lambda u, sx=sx: -.030 * u * sx, m=13, n=8, follow=(.35, .96), fold=(.006, 4), lining=deep, edge='robe_trim', tint=tn); hem(g, f, .014 - .002 * i, 'robe_trim', 'b'); hem(g, f, .003, silver, 'b', gap=.019 - .002 * i)
            f = panel(g, b, sx * 135.5, 87, hip + .050, L2 * k, mat, gr, .022, tip=lambda u, sx=sx: .034 * u * sx, m=15, n=9, follow=(.02, .27 * L2 / .425), fold=(.007, 4), back=.014, lining=deep, edge='robe_trim', tint=tn); hem(g, f, .014 - .002 * i, 'robe_trim', 'b'); hem(g, f, .003, silver, 'b', gap=.019 - .002 * i)
    # the sash, tied behind in the same sign
    for i, (y, h_, gr) in enumerate(((.040, .030, .027), (.062, .030, .030), (.084, .028, .027))): band(g, b, hip + y, h_, gr, 'robe_trim', .010, w=waist, tilt=.16 * (i - 1))
    o = outline(b, hip + .062, 0) + V(0, 0, .040); g.hang(waist); g.sweep([o + V(x * .036, y * .018, .003 * math.cos(i * math.pi / 14)) for i, (x, y, _) in enumerate(loop8(28, 1, 1))], ROUND(7), .010, silver, side=None, closed=True); stone(g, (o + V(0, 0, .004), V(0, 0, 1), waist), .010, ring=None)
    o = outline(b, hip + .062, 180) - V(0, 0, .040)
    for sx in (-1, 1):
        R = []; m = 9; w0 = waist
        for i, t in enumerate(np.linspace(0, 1, 15)): a = t * 2 * math.pi; c = o + V(sx * .074 * (1 - math.cos(a)) / 2 * 1.35, -.018 * (1 - math.cos(a)) / 2, 0) + V(0, .030 * math.sin(a), -.002 - .006 * math.sin(a)); wd = .018 + .034 * math.sin(t * math.pi) ** .8; R.append([c + V(0, 0, 1) * wd * q * .55 - V(0, 0, .018 * math.sin(t * math.pi)) for q in np.linspace(-1, 1, 5)])
        R = np.array(R); cc = o + V(sx * .05, -.009, -.02); sheet(g, R, waist, 'robe_trim', R - cc, .005, deep, 'robe_trim')
        P = [o + V(sx * .006, -.006, -.006), o + V(sx * .026, -.09, -.048), o + V(sx * .050, -.20, -.092), o + V(sx * .058, -.33 * k - .03 * (sx > 0), -.126)]; f = leaf(g, P, V(0, .1, -1), .058, 'robe_trim', silver, [on('Hips'), on('Hips', .92) + on('UpperLeg.' + 'LR'[sx > 0], .08), on('Hips', .85) + on('UpperLeg.' + 'LR'[sx > 0], .15), on('Hips', .75) + on('UpperLeg.' + 'LR'[sx > 0], .25)], 0, .0045, deep, n=10, m=5, rib=False, prof=([0, .15, .86, 1], [.35, .62, 1, .85]), rim=.0055, wave=.004)
    g.hang(waist); g.ball(o - V(0, .002, .012), (.018, .022, .014), 'robe_trim', n=12); stone(g, (o - V(0, .002, .025), V(0, 0, -1), waist), .009, ring=silver)
    # wide sleeves; seen from ahead and below, they are the night inside
    Y = Yoke(b)
    for s, sx in SIDES:
        top = W(**{'Shoulder_' + s: .5, 'UpperArm_' + s: .5}); f = loose(g, b, s, [.02, .2, .45, .7, .9, 1.05, 1.2, 1.38, 1.56, 1.76], lambda t: .008 + .030 * smooth(.9, 1.76, t), 'robe', droop=lambda t: .090 * smooth(.8, 1.76, t) ** 1.2, n=27, fold=(.005, 6), lining=deep, edge='robe_trim', top=top); hem(g, f, .016, 'robe_trim', 'b'); hem(g, f, .0035, silver, 'b', gap=.021)
        u = np.linspace(0, 1, 27); ribbon(g, f(u, np.full(27, .36)), .014, 'robe_trim', .0026, 1, True); ringed(g.hang('LowerArm.' + s), b, 'LowerArm.' + s, .88, .0075, .014, 'robe_trim')
        # shoulders like wings, one over the other
        A = Arm(b, Y, s); L = lambda e: [Y(sx * 90, 60, .020 + e), Y(sx * 90, 36, .028 + e), A(.02, 0, .026 + e), A.A + V(sx * (.108 + e), .058 + e * .6, -.004), A.A + V(sx * (.150 + e * 1.5), .092 + e * 1.2, -.010)]; ww = [Y.w(Y(sx * 90, 60, 0)), W(**{'Shoulder_' + s: .6, 'Chest': .4}), W(**{'Shoulder_' + s: .75, 'UpperArm_' + s: .25}), W(**{'Shoulder_' + s: .7, 'UpperArm_' + s: .3}), W(**{'Shoulder_' + s: .7, 'UpperArm_' + s: .3})]
        for e, mat, wd, trim in ((0, 'robe_trim', .205, silver), (.013, 'robe', .165, 'robe_trim')): leaf(g, L(e), [V(sx * .2, 1, 0), V(sx * .3, 1, 0), V(sx * .2, 1, 0), V(-sx * .2, 1, 0), V(-sx * .5, 1, 0)], wd, mat, trim, ww, .42, .005, deep, n=12, m=9, rib=e > 0, prof=([0, .25, .55, .8, 1], [.55, .92, 1, .60, .0]), rim=.0075)
    f = mantle(g, b, Y, lambda a: 33 - 20 * math.cos(math.radians(a)) ** 4, 'robe', 'robe_trim', 64, .017, .006, 6, 61, tint=1.05, lining=deep, border=.013); hem(g, f, .003, silver, 'b', gap=.017, n=61)
    # a high collar, open ahead
    c = neck_ring(b, [(-.022, .072, .074, .004), (.010, .074, .078, .008), (lambda a: .044 + .012 * -math.cos(math.radians(a)), .082, .086, .016), (lambda a: .076 + .026 * -math.cos(math.radians(a)), .098, .100, .030)], 42, 318, 29); ww = np.array([on('Chest', .75 - .1 * i) + on('Neck', .25 + .1 * i) for i in range(4)]); f = sheet(g, c, ww, 'robe', c - (J[3] * [1, 0, 1] + c * [0, 1, 0]), .005, 'robe_trim', silver); hem(g, f, .010, 'robe_trim', 'ltr', n=57)
    q = Y(0, 43, .032); stone(g, (q, unit(q - Y.q), on('Chest')), .016, ring=silver, tall=1.25)
    # soft boots with a turned point
    for s, sx in SIDES: a, e = J_(b, 'LowerLeg.' + s), b.ends[B['LowerLeg.' + s]]; ringed(g.hang('LowerLeg.' + s), b, 'LowerLeg.' + s, .84, .016, .012, silver); ringed(g, b, 'LowerLeg.' + s, .62, .016, .008, silver)
    return g
def hat15(b):
    """a point that goes on for ever, and round it the sign for that"""
    g, h, y, r = head(b); y0 = y + r * 2.1; deep, silver = 'cloth#3C2560', 'polish'; hair(g, b, y0 + .010); w = on('Head'); H = .335; ways = [(-.02, .013, 0, 0), (.05, .013, 0, 0), (.12, .010, 0, 0), (.24, -.003, 0, -.002), (.38, -.018, 0, -.007), (.53, -.033, 0, -.015), (.68, -.046, 0, -.027), (.83, -.058, 0, -.042), (.94, -.066, 0, -.056)]; rows = np.array([[V(p[0] + dx, p[1] + (-.022 * math.cos(a) * max(0, t - .1)), p[2] + dz) for a, p in zip(np.radians(np.linspace(0, 360, 29)), h.ring(y0 + H * t, gr, 28))] for t, gr, dx, dz in ways]); c = rows.mean(1)
    f = sheet(g, rows, w, 'robe', rows - c[:, None], .005); shell(g, rows[-2:], 'robe', .004, top=c[-1] + V(0, .030, -.012))
    for v, wd in ((.40, .010), (.60, .008), (.78, .006)): u = np.linspace(0, 1, 29); ribbon(g, f(u, v + .035 * np.cos(u * 2 * math.pi)), wd, 'robe_trim', .0024, 1, True)
    # the brim: narrow, turned up at both sides
    R = np.array([[V(math.sin(a) * (h.x + .006 + o * (1 - .30 * o / .08)), y0 + .002 + o * (.62 * abs(math.sin(a)) ** 2.5 * (.35 + o / .08) - .20 * abs(math.cos(a)) ** 2), h.z + math.cos(a) * (h.d + .006 + o * (1.12 if math.cos(a) > 0 else 1.0))) for a in np.linspace(0, 2 * math.pi, 41)] for o in (0, .020, .042, .064, .080)]); q = sheet(g, R, w, 'robe', UP, .0055, 'robe_trim', 'robe_trim'); hem(g, q, .010, 'robe_trim', 'b', n=41)
    bd = np.array([h.ring(y0 + e, gr, 32) for e, gr in ((.044, .0145), (.040, .0170), (.010, .0185), (.004, .0175))]); s = sheet(g, bd, w, 'robe_trim', bd - V(0, y0, h.z), .003); [g.sweep(h.ring(y0 + e, .0185, 32)[:-1], ROUND(5), .005, silver, side=UP, closed=True) for e in (.006, .042)]; stone(g, tuple(x[0] for x in s([1.], [.5])), .014, ring=silver, tall=1.2)
    # the loop
    m = c[6] + V(0, .012, -.006); L = [m + V(p[0], p[1] + .016 * abs(p[0]) / .13, .020 * math.sin(i * 2 * math.pi / 40 + math.pi / 2)) for i, p in enumerate(loop8(40, .135, .062))]; g.sweep(L, ROUND(6), .0165, 'robe_trim', side=None, closed=True); g.sweep([p + (p - m) * .055 for p in L], ROUND(5), .0065, silver, side=None, closed=True); [g.ball(m + V(s_ * .080, .009, 0), (.010, .013, .010), 'jewel', n=8) for s_ in (-1, 1)]; [g.tube(m + V(s_ * .080, .009 + q_ * .012, 0), m + V(s_ * .083, .010 + q_ * .050, 0), .003, silver, n=5) for s_ in (-1, 1) for q_ in (-1, 1)]
    # two ribbons down behind
    for s_ in (-1, 1): p = V(s_ * .022, y0 + .020, h.z - h.d - .020); leaf(g, [p, p + V(s_ * .010, -.055, -.020), p + V(s_ * .016, -.12, -.030), p + V(s_ * .030, -.20, -.044 - .006 * s_)], V(0, .1, -1), .030, 'robe_trim', silver, [on('Head'), on('Head', .9) + on('Neck', .1), on('Head', .6) + on('Chest', .4), on('Head', .35) + on('Chest', .65)], 0, .004, n=9, m=3, rib=False, prof=([0, .8, 1], [.55, 1, .75]), rim=0, wave=.004)
    return g
def staff15(b):
    """white and straight; at its head the loop, and a star that never comes to rest in it"""
    s = Shape(); silver, white = 'polish', 'cloth#E9E3F4'; L0, L1 = -.54, .53; s.sweep([(0, q, 0) for q in np.linspace(L0, L1, 9)], ROUND(9), [.012, .019, .021, .021, .021, .021, .021, .022, .024], white, side=(1, 0, 0)); s.sweep([(0, -.056, 0), (0, .056, 0)], ROUND(9), .0265, 'robe_trim', side=(1, 0, 0)); s.lathe([(0, -.050), (.004, -.045), (.012, 0), (.0135, .030), (.010, .032)], (0, L0, 0), UP, 9, silver)
    for q in (-.062, .062, -.30, .26, .44): s.lathe([(.011, -.009), (.0155, -.005), (.0155, .005), (.011, .009)], (0, q, 0), UP, 10, silver)
    s.sweep([(math.cos(q * 22) * .0125, q, math.sin(q * 22) * .0125) for q in np.linspace(.08, .42, 30)], ROUND(5), .005, 'robe_trim', side=None); s.lathe([(.012, -.040), (.022, -.018), (.015, -.002), (.026, .014), (.012, .026)], (0, L1, 0), UP, 12, silver); m = V(0, L1 + .118, 0); P = [m + V(.013 * math.cos(i * 2 * math.pi / 44), x, z) for i, (x, z, _) in enumerate(loop8(44, .098, .056))]
    s.sweep(P, SQUARE(.45), [.018], 'robe_trim', side=None, closed=True); s.sweep([m + (p - m) * 1.085 for p in P], ROUND(5), .007, silver, side=None, closed=True); [s.ball(m + UP * q, (.013, .021, .013), 'jewel', n=8) for q in (-.058, .058)]; s.ball(m, (.021, .021, .021), 'jewel', n=10, cut=6); s.lathe([(.008, 0), (.010, .010), (0, .050)], m + UP * .100, UP, 8, silver); return s


# ---- Ancestral: the oldest rite

def amulet(g, f, u, v0, v1, r, kind=0, cord='rope', gold='gold'):
    """something that hangs on a cord over cloth, and lies on it"""
    v = np.linspace(v0, v1, 6); at = f(np.full(6, u), v, .002); ribbon(g, at, .0055, cord, .003); P, N, S = (x[-1] for x in at); d = unit(at[0][-1] - at[0][-2]); M = np.stack([np.cross(-d, N), -d, N], 1); g.hang(S); c = P + d * r * .9 + N * .005; q = Shape()
    if kind == 0: q.lathe([(0, -.002), (r, -.002), (r * 1.05, .001), (r * .94, .004), (r * .60, .003), (0, .004)], (0, 0, 0), (0, 0, 1), 14, gold); q.ball((0, 0, .003), (r * .42, r * .42, r * .28), 'jewel', n=8)
    elif kind == 1: q.sweep([(0, r * .9, 0), (r * .22, 0, .003), (r * .05, -r * 1.3, .002), (-r * .15, -r * 2.0, 0)], ROUND(7), [r * .75, r * .85, r * .5, .001], 'bone', side=(1, 0, 0)); q.sweep([(0, r * 1.0, 0), (0, r * .55, .001)], ROUND(8), [r * .85, r * .95], gold, side=(1, 0, 0))
    else: q.plate([(0, r * 1.1), (-r * .85, 0), (0, -r * 1.5), (r * .85, 0)], .006, 'cloth#7A1A16', bevel=.0015); q.sweep([(0, r * 1.1, .001), (-r * .85, 0, .001), (0, -r * 1.5, .001), (r * .85, 0, .001)], ROUND(5), .0045, gold, side=None, closed=True); q.ball((0, 0, .004), (r * .28, r * .40, .003), 'jewel', n=6)
    g.put(q, M, c)
def robe16(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; k = J[3][1] / 1.356; red, dark, gold = 'cloth#74201A', 'cloth#4A1512', 'gold'; base(g, b, 'robe', red, red, .36, 'robe', .66, yoke_='robe', trim='gold', tight=True); p, r = tunic(g, b, 'robe', 'robe'); waist = W(Hips=.6, Spine=.4); tri = lambda x: 2 * abs(x % 1 - .5)
    for s, sx in SIDES:
        q = long_legs(g, b, s, 'robe', [.22, .42, .62, .80, .94, 1.08, 1.24, 1.42, 1.62], lambda t: .002 + .048 * smooth(.6, 1.62, t) ** 1.2, 'robe_trim', .024, dark, (.008, 8), .90); o = .25 if sx > 0 else .75; [ribbon(g, along(q, [(o + e * .055, v) for v in (.02, .3, .6, .87)], 4, e_), wd, mt, .0028, 1, True) for e, wd, mt, e_ in ((0, .034, 'robe_trim', 0), (-.85, .005, gold, 0), (.85, .005, gold, 0))]; runes(g, q, [(o, v) for v in (.42, .56, .70, .82)], .036, gold, 3 + (sx > 0), wide=.17, thick=.0066)
        # pleated sides, red pointed panels over them
        f = panel(g, b, sx * 56, 76, hip + .050, .285 * k, 'robe', .015, .030, m=15, n=8, fold=(.006, 6), lining=dark, edge='robe_trim', tint=.94); hem(g, f, .022, 'robe_trim', 'b'); hem(g, f, .004, gold, 'b', gap=.026); amulet(g, f, .25 if sx > 0 else .75, .05, .55, .015, 1)
        f = panel(g, b, sx * 122, 66, hip + .050, .40 * k, 'robe', .015, .036, m=15, n=9, fold=(.007, 5), back=.035, follow=(.04, .27), lining=dark, edge='robe_trim', tint=.94); hem(g, f, .024, 'robe_trim', 'b'); hem(g, f, .004, gold, 'b', gap=.028); amulet(g, f, .5, .05, .36, .017, 0); amulet(g, f, .78 if sx > 0 else .22, .05, .24, .015, 2)
        f = panel(g, b, sx * 84, 30, hip + .054, .25 * k, red, .026, .036, tip=lambda u: .05 * (1 - abs(u)), m=7, n=8, follow=(.2, .60), lining=dark, edge='robe_trim'); hem(g, f, .009, gold, 'lbr'); runes(g, f, [(.5, v) for v in (.30, .50, .70)], .036, 'robe', 2, wide=.16)
    # the tabard before, between both thighs; the other down the back
    for a, L, sp, fo, bk, kk in ((0, .47, 40, (.30, .95), 0, 0), (180, .435, 48, (0, .24), .045, 3)):
        f = panel(g, b, a, sp, hip + .056, L * k, 'robe_trim', .024 if a else .020, .038 if a else .024, tip=lambda u: .045 * (1 - abs(u)), m=9, n=11, follow=fo, both=True, back=bk, lining=dark, edge=gold); hem(g, f, .009, gold, 'lbr'); hem(g, f, .0035, 'robe', 'lbr', gap=.014)
        v0 = .24; P, N, S = (x[0] for x in f([.5], [v0], .001)); q = [(.5 + .20 * math.sin(t), v0 + .20 * math.cos(t) * f.broad(.3) / f.high(.5)) for t in np.linspace(0, 2 * math.pi, 21)]; q = np.array(q); ribbon(g, f(q[:, 0], q[:, 1]), .008, gold, .003); stone(g, (P, N, S), .014, tall=1.0, ring=gold)
        for i in range(8): t = i * math.pi / 4 + .39; e = np.array([(.5 + rr * math.sin(t), v0 + rr * math.cos(t) * f.broad(.3) / f.high(.5)) for rr in (.24, .38)]); ribbon(g, f(e[:, 0], e[:, 1]), [.012, .001], gold, .0028)
        runes(g, f, [(.5, v) for v in (.50, .62, .74, .86)], .040, 'robe', kk, wide=.17)
    # girdle: a red one between two ropes, plates of gold on it
    band(g, b, hip + .062, .036, .034, red, .010, w=waist); [g.sweep(round_at(b, hip + q, .038, 40), ROUND(6), .012, 'rope', side=UP, closed=True, tint=(1.1, .95, .75)) for q in (.042, .083)]
    for a in (0, 40, 80, 120, 180, 240, 280, 320): o = outline(b, hip + .062, a); d = unit(V(o[0], 0, o[2] - J[0][2])); big = 1.35 if a in (0, 180) else 1; M = basis(d, np.cross(UP, d)); o = o + d * .040; g.hang(waist); g.lathe([(0, -.003), (.017 * big, -.003), (.0185 * big, .001), (.015 * big, .005), (0, .005)], o, d, 8, gold); g.ball(o + d * .005, .0075 * big, 'jewel', n=8)
    # sleeves with their cuffs turned back
    Y = Yoke(b)
    for s, sx in SIDES:
        f = loose(g, b, s, [.02, .2, .45, .7, .9, 1.05, 1.2, 1.38, 1.56, 1.74], lambda t: .008 + .028 * smooth(.9, 1.74, t), 'robe', droop=lambda t: .055 * smooth(.8, 1.74, t), n=25, fold=(.004, 6), lining=red, edge=gold, top=W(**{'Shoulder_' + s: .5, 'UpperArm_' + s: .5})); u = np.linspace(0, 1, 25)
        ribbon(g, f(u, np.full(25, .87)), f.high(.5) * .20, 'robe_trim', .0045, 1, True); [ribbon(g, f(u, np.full(25, v), .003), .006, gold, .003) for v in (.765, .972)]; runes(g, f, [((i + .5) / 6, .865) for i in range(6)], .032, 'robe', 1, wide=.16, thick=.0070)
        ringed(g.hang('LowerArm.' + s), b, 'LowerArm.' + s, .88, .0085, .020, gold)
        # boards over the shoulders, three deep, edged with gold
        A = Arm(b, Y, s)
        for i, (end, wd, off, li, mat) in enumerate(((.52, .165, .030, .030, 'robe_trim'), (.34, .175, .044, .030, 'robe'), (.16, .180, .058, .030, 'robe_trim'))): A.leaf(g, (-.05, end * .5, end), 0, wd, off, mat, gold, start=(46, 30), lift=li, cup=.34, lining=dark, thick=.006, n=9, m=9, rib=False, prof=([0, .3, .90, 1], [.55, .90, 1.0, .97]), rim=.009)
        o = A(.08, 0, .074); g.hang(A.w(.0)); g.lathe([(0, -.012), (.026, -.010), (.028, -.002), (.020, .006), (0, .008)], o, A.out(0), 12, gold); g.ball(o + A.out(0) * .007, (.013, .013, .013), 'jewel', n=10)
        # bone on the shins
        a, e = J_(b, 'LowerLeg.' + s), b.ends[B['LowerLeg.' + s]]; ringed(g.hang('LowerLeg.' + s), b, 'LowerLeg.' + s, .84, .016, .014, gold)
    # the mantle: three layers with teeth
    Y2 = Yoke(b, .20)
    for st, lo, off, mat, trim, kk, dr, n_, wd in ((71, -14, .012, 'robe', 'robe_trim', 24, .020, 97, .015), (72, 15, .021, 'robe_trim', gold, 20, .018, 81, .009), (73, 42, .030, 'robe', 'robe_trim', 16, .014, 65, .012)):
        f = mantle(g, b, Y2, lambda a: lo + max(0, 36 - lo) * abs(math.sin(math.radians(a))) ** 3, mat, trim, st, off, .006, 7, n_, lining=dark, drop=lambda a: dr * (1 - tri(a / 360 * kk)), border=0, thick=.0045, tint=1.0); hem(g, f, wd, trim, 'b', n=n_); f0 = f if lo < 0 else f0
    # a collar of gold with stones, and what hangs from it
    c = neck_ring(b, [(-.024, .080, .088, .002), (.000, .073, .078, .004), (.024, .068, .073, .006)], 0, 360, 33); ww = np.array([on('Chest', .8 - .15 * i) + on('Neck', .2 + .15 * i) for i in range(3)]); f = sheet(g, c, ww, 'robe_trim', c - (J[3] * [1, 0, 1] + c * [0, 1, 0]), .006, dark, gold); hem(g, f, .007, gold, 'tb', n=33)
    for a in range(0, 360, 40): stone(g, tuple(x[0] for x in f([a / 360], [.45], .001)), .0085, ring=gold)
    F = Flat(r, 0, J[3][1] - .035); 
    for s in (-1, 1): at = along(F, [(s * .070, .010), (s * .055, .070), (s * .024, .150), (0, .182)], 4, .031); ribbon(g, at, .008, gold, .004)
    P, N, S = (x[0] for x in F([0.], [.205], .030)); g.hang(S); M = basis(N); q = Shape(); q.lathe([(0, -.004), (.032, -.004), (.034, 0), (.030, .005), (.020, .003), (0, .004)], (0, 0, 0), (0, 0, 1), 18, gold); q.ball((0, 0, .004), (.015, .015, .010), 'jewel', n=10); [q.sweep([(math.cos(t) * .033, math.sin(t) * .033, 0), (math.cos(t) * .050, math.sin(t) * .050, 0)], ROUND(5), [.010, .001], gold, side=None) for t in np.arange(8) * math.pi / 4]; g.put(q, M, P); return g
def hat16(b):
    """tall and wider above, as only the first of them wore it; cloths of office down both cheeks and the nape"""
    g, h, y, r = head(b); y0 = y + r * 1.9; red, dark, gold = 'cloth#74201A', 'cloth#4A1512', 'gold'; hair(g, b, y0 + .012); w = on('Head'); n = 32; H = .235; col = np.arange(n)
    ways = [(-.03, .013, 1), (.10, .014, 1), (.30, .016, 1), (.52, .024, 1), (.74, .036, 1), (.92, .049, 1)]; rows = np.array([[p + V(0, 0, -.045 * max(0, t) ** 1.5) for p in h.ring(y0 + H * t, gr, n)] for t, gr, _ in ways] + [[p + V(0, (.034 * abs(math.cos(j * math.pi / 8)) + .040 * max(0, math.cos(j * 2 * math.pi / n)) ** 3), -.052) for j, p in enumerate(h.ring(y0 + H * .96, .054, n))]]); c = rows.mean(1); f = sheet(g, rows, w, 'robe', rows - c[:, None], .006, dark, gold, pick=lambda i, j: 'robe_trim' if j % 8 in (3, 4) else None); hem(g, f, .010, gold, 'b', n=n + 1); hem(g, f, .011, gold, 't', n=n + 1)
    top = [[c[5] * [1, 0, 1] + (p - c[5]) * [k_, 0, k_] + UP * (y0 + H * .80 + z_) for p in rows[5]] for k_, z_ in ((.90, 0), (.80, .050), (.45, .080))]; shell(g, top, red, top=c[5] * [1, 0, 1] + UP * (y0 + H * .80 + .088))
    for j in (3, 5, 11, 13, 19, 21, 27, 29): v = np.linspace(.03, .95, 7); ribbon(g, f(np.full(7, j / n), v), .0045, gold, .0024)
    for j in range(4): runes(g, f, [(((j * 8 + 4) % n) / n, v) for v in ((.34, .56, .78) if j != 3 else (.34, .56, .78))], .032, 'robe', j, wide=.17)
    # the brow: a band, a sun, a stone
    bd = np.array([h.ring(y0 + e, gr, 32) for e, gr in ((.034, .0165), (.030, .020), (.004, .021), (-.002, .0185))]); s = sheet(g, bd, w, gold, bd - V(0, y0, h.z), .003); [stone(g, tuple(x[0] for x in s([a / 360], [.5])), .0085, ring=None) for a in (30, 60, 90, 120, 150, 180, 210, 240, 270, 300, 330)]
    P = np.array(h.ring(y0 + .058, .026, 1, 0, 0)[0]) + V(0, .004, .004); q = Shape(); q.lathe([(0, -.004), (.028, -.004), (.030, .001), (.024, .006), (0, .007)], (0, 0, 0), (0, 0, 1), 16, gold); q.ball((0, 0, .006), (.015, .018, .011), 'jewel', n=10); [q.sweep([(math.sin(t) * .027, math.cos(t) * .027, 0), (math.sin(t) * L, math.cos(t) * L, .004)], SQUARE(.5), [(.012, .006), (.002, .002)], gold, side=(math.cos(t), -math.sin(t), 0)) for t, L in ((0, .098), (.55, .070), (-.55, .070), (1.1, .052), (-1.1, .052), (1.75, .044), (-1.75, .044))]; g.put(q, turn((1, 0, 0), 4), P)
    # lappets at both ears, pleats over the nape
    for sx in (-1, 1): p = V(sx * (h.x + .018), y0 + .006, h.z - .002); f = leaf(g, [p, p + V(sx * .006, -.07, .006), p + V(sx * .012, -.14, .018), p + V(sx * .010, -.205, .044)], [V(sx, 0, .1), V(sx, 0, .1), V(sx, .1, .25), V(sx, .2, .5)], .044, 'robe', gold, [on('Head'), on('Head', .85) + on('Neck', .15), on('Head', .5) + on('Chest', .5), on('Head', .2) + on('Chest', .8)], 0, .0045, dark, n=9, m=5, rib=False, prof=([0, .92, 1], [.72, 1, .85]), rim=.006); ribbon(g, f(np.full(7, .5), np.linspace(.04, .80, 7)), .015, 'robe_trim', .0026, 1, True); stone(g, tuple(x[0] for x in f([.5], [.88])), .009)
    R = [[V(math.sin(a) * (h.x + .016 + .010 * t + .003 * math.cos(j * math.pi)), y0 + .006 - .150 * t, h.z + math.cos(a) * (h.d + .016 + .012 * t + .003 * math.cos(j * math.pi)) - .010 * t) for j, a in enumerate(np.radians(np.linspace(112, 248, 15)))] for t in np.linspace(0, 1, 6)]; R = np.array(R); f = sheet(g, R, np.array([on('Head', 1 - .6 * max(0, t - .4)) + on('Chest', .6 * max(0, t - .4)) for t in np.linspace(0, 1, 6)]), 'robe', R - h.c * [1, 0, 1] - R * [0, 1, 0], .0045, dark, gold, pick=lambda i, j: 'robe_trim' if j % 4 in (1, 2) else None); hem(g, f, .009, gold, 'b', n=15); return g
def staff16(b):
    """a fire that must not get out"""
    s = Shape(); L0, L1 = -.54, .50; gold = 'gold'; s.sweep([(0, q, 0) for q in np.linspace(L0, L1, 9)], ROUND(9), [.013, .020, .021, .022, .022, .022, .023, .024, .025], 'dark_wood', side=(1, 0, 0), tint=(1.25, .7, .65)); s.sweep([(0, -.056, 0), (0, .056, 0)], ROUND(9), .0275, 'cloth#74201A', side=(1, 0, 0)); s.lathe([(0, -.042), (.012, -.030), (.016, 0), (.0165, .040), (.012, .042)], (0, L0, 0), UP, 9, gold)
    for q in (-.064, .064, -.32, .22, .36): s.lathe([(.011, -.011), (.017, -.006), (.017, .006), (.011, .011)], (0, q, 0), UP, 10, gold)
    s.sweep([(math.cos(q * 30) * .0125, q, math.sin(q * 30) * .0125) for q in np.linspace(-.30, -.08, 22)], ROUND(5), .006, 'bone', side=None); s.lathe([(.012, -.030), (.026, -.010), (.040, .004), (.043, .012), (.030, .018), (0, .018)], (0, L1, 0), UP, 12, gold); c = L1 + .018
    for i in range(6): d = V(math.cos(i * math.pi / 3), 0, math.sin(i * math.pi / 3)); s.sweep(curve([d * .036 + UP * c, d * .056 + UP * (c + .045), d * .055 + UP * (c + .095), d * .030 + UP * (c + .140), d * .010 + UP * (c + .158)], 3), ROUND(6), [.013, .012, .011, .010, .008], 'bone', side=None)
    for q, rr in ((.045, .056), (.095, .055)): s.sweep([(math.cos(a) * rr, c + q, math.sin(a) * rr) for a in np.arange(18) * math.pi / 9], ROUND(5), .008, gold, side=UP, closed=True)
    s.lathe([(.030, 0), (.026, .008), (.012, .020), (.016, .030), (.006, .050), (0, .085)], (0, c + .138, 0), UP, 10, gold); s.sweep([(0, c + .010, 0), (.004, c + .045, .003), (-.003, c + .080, -.004), (.004, c + .122, 0)], ROUND(9), [.016, .058, .044, .001], 'fire', side=None); s.sweep([(0, c + .022, 0), (0, c + .050, 0), (0, c + .088, 0)], ROUND(7), [.006, .062, .001], 'jewel', side=None)
    for a, L in ((.5, .050), (2.6, .066), (4.4, .042)): d = V(math.cos(a), 0, math.sin(a)); p = d * .043 + UP * (L1 + .006); s.tube(p, p - UP * L + d * .006, .003, 'rope', n=5); s.lathe([(0, -.0025), (.011, -.0025), (.011, .0025), (0, .0025)], p - UP * (L + .010) + d * .006, d, 8, gold)
    return s


# ---- Abyssal: what looks back

SLIME, LID, INNER, IRON = 'scales#3A1F4C', 'leather#2A1236', 'cloth#5C1648', 'metal#4B3A5C'
def eye(r, lids=True, slit=True, n=14, lid=LID, open_=1.0):
    """an open eye that looks along +z, its corners left and right"""
    q = Shape(); q.ball((0, 0, 0), (r, r, r), 'gem#EBD3DC', n=n, tint=(.95, .86, .92)); c = lambda f, o: V(0, 0, 0) + np.array([0, 0, 1]) * (math.sqrt(max(0, 1 - f * f)) * r + o)
    q.lathe([(r * .66, math.sqrt(1 - .66 ** 2) * r - .0002), (r * .62, math.sqrt(1 - .62 ** 2) * r + r * .05), (r * .40, math.sqrt(1 - .40 ** 2) * r + r * .06), (0, r * 1.05)], (0, 0, 0), (0, 0, 1), 12, 'jewel'); q.lathe([(r * .72, math.sqrt(1 - .72 ** 2) * r - .001), (r * .70, math.sqrt(1 - .70 ** 2) * r + r * .05), (r * .61, math.sqrt(1 - .61 ** 2) * r + r * .055)], (0, 0, 0), (0, 0, 1), 12, 'ink#2A0E30')
    if slit: q.ball((0, 0, r * .93), (r * .13, r * .50, r * .17), 'ink#0A060C', n=8)
    if lids:
        for s in (-1, 1):
            t = np.linspace(-1, 1, 13); P = [V(x * r * 1.28, s * r * (.80 * open_ * (1 - abs(x) ** 2.0) + .02), r * (.72 * math.sqrt(max(0, 1 - (x * .86) ** 2)) + .06)) for x in t]; q.sweep(P, ROUND(7), [(r * (.16 + .40 * (1 - abs(x) ** 2)), r * (.18 + .34 * (1 - abs(x) ** 2))) for x in t], lid, side=None); q.sweep([p + V(0, -s * r * .06 * (1 - x * x), r * .20 * (1 - x * x) ** .5) for p, x in zip(P, t)], ROUND(5), r * .10, 'robe_trim', side=None)
    return q
def robe17(b):
    g = Suit(b); J = b.joints; hip = J[0][1]; k = J[3][1] / 1.356; base(g, b, 'robe', LID, LID, .34, 'leather#241030', .78, yoke_='robe', shaftmat=SLIME); p, r = tunic(g, b, 'robe', 'robe', folds=.0036); waist = W(Hips=.6, Spine=.4); rng = np.random.default_rng(17)
    # hems: torn cloth, and through it what the cloth hides
    for s, sx in SIDES:
        for a, wd, L, fo, bk, gr, tn in ((46, 86, .22, (.35, .96), 0, .012, .95), (134, 90, .34, (.03, .26), .030, .012, .95), (30, 50, .13, (.35, .92), 0, .022, 1.25), (92, 60, .16, (.18, .55), .006, .022, 1.25), (150, 58, .20, (.02, .18), .014, .022, 1.25)):
            f = panel(g, b, sx * a, wd, hip + .052, L * k, 'robe', gr, .028, tip=lambda u, a=a: (.045 + .02 * math.sin(a)) * abs(math.sin(u * 5.2 + a)) ** 1.5, m=15, n=6, follow=fo, back=bk, fold=(.005, 4), lining=INNER, edge='robe_trim', tint=tn); hem(g, f, .006, 'robe_trim', 'b')
            for q in (.2, .5, .8) if gr < .02 else (.35, .7): ribbon(g, along(f, [(q, .98), (q + .04, .80), (q - .03, .62), (q + .02, .44)], 3), [.005, .001], 'robe_trim', .002)
        for i, (a, L, th, f0, f1, bk, sw) in enumerate(((18, .33, .036, .4, .96, 0, 1), (52, .38, .040, .4, .96, 0, -1), (92, .37, .038, .15, .50, .02, -1), (124, .43, .042, .05, .30, .045, 1), (149, .465, .045, .02, .26, .055, -1), (171, .42, .040, 0, .24, .055, 1))):
            L *= k; P, w = [], []
            for v in np.linspace(0, 1, 7): yy = hip + .040 - v * L * (.94 if v < 1 else .90); o = outline(b, max(yy, hip - .055), sx * a); d = unit(V(o[0], 0, o[2] - J[0][2])); sd = np.cross(UP, d); P.append(V(o[0], yy, o[2]) + d * (.018 + .034 * v + (.030 if v == 1 else 0)) + sd * sw * (.014 * math.sin(v * 7) * v + (.030 if v == 1 else 0)) - V(0, 0, bk * v * v)); f = f0 + (f1 - f0) * min(1, v * 1.25); w.append(as_skin(b, P[-1], sx > 0) if f1 > .9 else on('Hips', 1 - f) + on('UpperLeg.' + s, f))
            arm_of(g, P, th, SLIME, w, 'robe_trim', d, n=6, steps=2, every=2, big=1.35, r1=.16)
    # a girdle that is one long arm, and its eye
    P = []
    for i in range(61): a = i * 12 + 14; o = outline(b, hip + .048 + .034 * i / 60, a); d = unit(V(o[0], 0, o[2] - J[0][2])); P.append(o + d * (.028 + .004 * (i > 30)))
    n0 = len(g.at); g.hang(waist); g.sweep(P, ROUND(6), [(.032 - .018 * (i / 60), .030 - .018 * (i / 60)) for i in range(61)], SLIME, side=UP); o = outline(b, hip + .062, 0) + V(0, 0, .040); g.put(eye(.021), at=o)
    # veins of light: from the great eye on the back, and from the one on the breast
    F, Bk = Flat(r, 0, J[3][1] - .035), Flat(r, 180, J[3][1] - .035)
    for f, y0, n_, R0 in ((F, .135 * k, 9, .040), (Bk, .135 * k, 12, .074)):
        for i in range(n_): t = i * 2 * math.pi / n_ + .2; dr = lambda q, e=0: (math.sin(t + e) * q * 1.1, y0 + math.cos(t + e) * q); L = (.070 + .035 * (i % 2)) * (1.15 if f is Bk else .85); s = 1 if i % 2 else -1; ribbon(g, along(f, [dr(R0 * .8), dr(R0 * .8 + L * .4, .16 * s), dr(R0 * .8 + L * .75, -.05 * s), dr(R0 * .8 + L, .12 * s)], 3), [.0110, .0075, .0014], 'robe_trim', .0028); ribbon(g, along(f, [dr(R0 * .8 + L * .4, .16 * s), dr(R0 * .8 + L * .72, .40 * s)], 3), [.0050, .001], 'robe_trim', .0022)
    for f, n_ in ((F, 3), (Bk, 4)):
        for i in range(n_): y0 = (.205 + .022 * i) * k + (.008 if f is Bk else 0); [ribbon(g, along(f, [(sx * .006, y0), (sx * .040, y0 - .010), (sx * (.080 - .008 * i), y0 + .008)], 4), [.0100, .0070, .0014], 'robe_trim', .0028) for sx in (-1, 1)]
    for f, y0, R0 in ((F, .135 * k, .027), (Bk, .135 * k, .055)): P, N, S = (x[0] for x in f([0.], [y0], .0)); g.hang(S); q = eye(R0); g.put(q, basis(N) @ np.diag([1, 1, .52]), P - N * R0 * .16)
    # the mantle: ragged, over it a hide of scales; arms grow out of the shoulders
    Y = Yoke(b); f = mantle(g, b, Y, lambda a: -6 + 26 * abs(math.sin(math.radians(a))) ** 3, 'robe', 'robe_trim', 63, .013, .008, 6, 61, lining=INNER, drop=lambda a: .034 * abs(math.sin(math.radians(a * 7))) ** 1.6, border=0, tint=1.2); hem(g, f, .006, 'robe_trim', 'b', n=61); f = mantle(g, b, Y, lambda a: 24 + 12 * math.sin(math.radians(a)) ** 2, SLIME, 'robe_trim', 66, .020, .008, 5, 49, drop=lambda a: .018 * abs(math.sin(math.radians(a * 5))) ** 1.4, border=0); hem(g, f, .006, 'robe_trim', 'b', n=49)
    for s, sx in SIDES:
        A = Arm(b, Y, s); wA = [A.w(-.2), A.w(-.1), A.w(0)]
        for i, (end, wd, off) in enumerate(((.46, .150, .024), (.28, .160, .034), (.10, .150, .044))): A.leaf(g, (-.05, end * .5, end), 0, wd, off, SLIME, 'robe_trim', start=(44, 30), lift=.016, cup=.42, lining=INNER, thick=.006, n=9, m=9, rib=False, prof=([0, .35, .75, 1], [.45, .95, .95, .30]), rim=.006, tint=(1.0, 1.1, 1.2)[i])
        g.hang(A.w(0)); o = A(.10, 12, .050); g.put(eye(.020), basis(unit(A.out(12) + V(0, -.1, .25)), (0, 0, -sx)), o)
        for zz, up, out, th in ((.050, .085, .125, .042), (-.004, .165, .105, .050), (-.054, .105, .135, .042)):
            c = A(-.02, 0, .020) + V(0, 0, zz); arm_of(g, [c + V(sx * x * out, y * up, zz * z) for x, y, z in ((-.15, -.15, 0), (.50, .10, .4), (1, .45, .8), (1.02, .88, 1.1), (.76, 1.16, 1.3), (.80, 1.42, 1.4), (1.06, 1.46, 1.5))], th, SLIME, A.w(0), 'robe_trim', V(sx, -.3, 0), n=7, steps=2, every=2, r1=.13, big=1.2)
        # sleeves that end in arms
        f = loose(g, b, s, [.02, .2, .45, .7, .9, 1.05, 1.2, 1.38, 1.60], lambda t: .008 + .030 * smooth(.9, 1.6, t), 'robe', droop=lambda t: .050 * smooth(.8, 1.6, t), n=23, tip=lambda a: .030 * abs(math.sin(a * 3.5)) ** 1.4 - .006, fold=(.004, 7), lining=INNER, edge='robe_trim', top=W(**{'Shoulder_' + s: .5, 'UpperArm_' + s: .5}), tint=1.1); hem(g, f, .007, 'robe_trim', 'b')
        for q in (.12, .37, .63, .88): ribbon(g, along(f, [(q, .97), (q + .05, .80), (q - .04, .62), (q + .03, .46)], 3), [.006, .001], 'robe_trim', .0022)
        at = limb_frame(b, 'UpperArm', 'LowerArm', s); c, d, _ = at(1.6)
        for u, L in ((.05, .10), (.21, .075), (.79, .075), (.95, .10)): P0, N, S = (x[0] for x in f([u], [.86], -.004)); arm_of(g, [P0, P0 + d * L * .45 + N * .004, P0 + d * L * .85 + N * .012, P0 + d * L * .95 + N * .032], .017, SLIME, on('LowerArm.' + s), n=6, steps=3)
        ringed(g.hang('LowerArm.' + s), b, 'LowerArm.' + s, .84, .009, .012, 'robe_trim'); ringed(g, b, 'LowerArm.' + s, .68, .009, .006, 'robe_trim')
        t = Limb(b, 'UpperLeg.' + s, .25, .90, .010); o = .25 if sx > 0 else .75; [ribbon(g, along(t, [(o + e, 1), (o + e * .5 + .05, .75), (o + e * .8 - .04, .45), (o + e * 1.3 + .03, .15)], 3), [.0090, .0014], 'robe_trim', .0026) for e in (-.13, 0, .13)]
        # one wound round each shin
        a, e = J_(b, 'LowerLeg.' + s), b.ends[B['LowerLeg.' + s]]; d = unit(e - a); X = unit(np.cross(d, V(0, 0, 1))); Z = np.cross(X, d); P = []
        for i in range(31): t = .32 + .52 * i / 30; c = a + (e - a) * t; q = i / 30 * 2.4 * 2 * math.pi * sx; o = X * math.sin(q) + Z * math.cos(q); P.append(c + o * (reach(b, 'LowerLeg.' + s, c, d, o) + .017))
        g.hang('LowerLeg.' + s); g.sweep(P[::-1], ROUND(5), [(.024 - .018 * i / 30,) * 2 for i in range(31)], SLIME, side=None, tint=1.35); [g.lathe([(.0052, 0), (.0052, .002), (.003, .003), (0, .001)], P[i] + unit(P[i] - (a + d * ((P[i] - a) @ d))) * .0085, unit(P[i] - (a + d * ((P[i] - a) @ d))), 6, 'robe_trim') for i in range(6, 28, 3)]
    # a collar of claws
    for i, a in enumerate((48, 78, 108, 140, 220, 252, 282, 312)): d = deg(a); q = J[3] + V(d[0] * .070, -.026, d[2] * .076); L = .072 + .016 * (abs(a - 180) < 80); g.hang(W(Chest=.7, Neck=.3)); g.sweep(curve([q, q + d * .010 + UP * L * .5, q + d * .030 + UP * L * .92, q + d * .030 + UP * L * 1.12], 3), ROUND(7), [(.034, .018), (.026, .015), (.013, .010), (.001, .001)], IRON, side=np.cross(UP, d)); g.sweep([q + d * .0105 + UP * L * .1, q + d * .0185 + UP * L * .5, q + d * .036 + UP * L * .90], ROUND(5), [.006, .005, .001], 'robe_trim', side=None)
    c = neck_ring(b, [(-.026, .078, .084, .002), (.004, .074, .080, .004), (.026, .076, .084, .008)], 32, 328, 25); sheet(g, c, W(Chest=.65, Neck=.35), 'robe', c - (J[3] * [1, 0, 1] + c * [0, 1, 0]), .005, INNER, 'robe_trim'); return g
def hat17(b):
    """a hood with a crown round it, and in the crown the third eye"""
    g, h, y, r = head(b); y0 = y + r * 2.2; w = on('Head'); J = b.joints; n = 24
    # rings from the edge of the face over the crown and back; open ahead, down to the shoulders
    R = []; lo = h.chin - .034
    for i, f in enumerate(np.linspace(0, 1, 8)):
        q = f * math.pi / 2; back = h.z1 + .004 - (h.d * 2 + .026) * math.sin(q) ** 1.15; k = (1 - max(0, f - .42) ** 2.2 * 2.0) if f < 1 else .30; row = []
        for a in np.radians(np.linspace(-1, 1, n + 1) * (146 + 33 * float(smooth(.3, .8, f)))): u, v = math.sin(a), math.cos(a); cy = y - r * .4; hi = h.top + .022 - cy if v > 0 else cy - lo; row.append(V(math.copysign(abs(u) ** .62, u) * (h.x + .021) * (k if v > -.2 else k * .3 + .7), cy + v * hi * (k if v > 0 else 1) + (.010 * (1 - abs(u)) if v > 0 and i < 2 else 0), back + .012 * v * (i == 0) - .010 * (v < 0) * -v * (i < 3)))
        R.append(row)
    R = np.array(R); f = sheet(g, R, w, 'robe', R - V(0, y, h.z), .006, INNER, 'robe_trim', tint=1.15); shell(g, R[-2:], 'robe', .004, closed=False, top=V(0, y + .012, R[-1][n // 2][2] - .006)); g.sweep([p for p in R[0]], ROUND(6), .011, 'robe_trim', side=None)
    for u in (.30, .5, .70): ribbon(g, f(np.full(8, u), np.linspace(.02, .96, 8)), .005, 'robe_trim', .0024)
    shell(g, [h.ring(y0 + e, gr, 14, -110, 110) for e, gr in ((-.012, .007), (.020, .008), (.046, -.004))], 'leather#241030', .003, closed=False, top=V(0, h.top + .010, h.z))      # no bare head behind the crown
    # its cape, hanging free of the beard
    R = np.array([[J[3] + V(math.sin(a) * (.088 + .040 * t), .062 - .100 * t ** 1.2 - .024 * t * abs(math.sin(a * 4)) ** 1.5, math.cos(a) * (.090 + .034 * t) - .006) for a in np.radians(np.linspace(34, 326, 33))] for t in np.linspace(0, 1, 5)]); q = sheet(g, R, np.array([on('Neck', .6 * (1 - t)) + on('Chest', 1 - .6 * (1 - t)) for t in np.linspace(0, 1, 5)]), 'robe', R - J[3] * [1, 0, 1] - R * [0, 1, 0], .005, INNER, 'robe_trim', tint=1.15); hem(g, q, .006, 'robe_trim', 'b', n=33)
    # the crown
    at = lambda e, gr: h.ring(y0 + e, gr, 22); bd = np.array([at(.026, .024), at(.021, .029), at(-.002, .030), at(-.008, .025)]); bd = bd + V(0, 0, -.004); s = sheet(g, bd, w, IRON, bd - V(0, y0, h.z), .004); [g.sweep([p + V(0, 0, -.004) for p in at(e, .029)[:-1]], ROUND(4), .0055, 'robe_trim', side=UP, closed=True) for e in (-.004, .023)]
    for i in range(12):
        a = i * 30
        if a == 0: continue
        p = np.array(h.ring(y0 + .012, .027, 1, a, a)[0]) + V(0, 0, -.004); d = deg(a); L = (.140 if i % 2 == 0 else .088) * (1.12 if a in (30, 330, 60, 300) else 1.0) + (.020 if a in (30, 330) else 0); g.sweep(curve([p - UP * .010, p + UP * L * .40 + d * .014, p + UP * L * .80 + d * .012, p + UP * L - d * .006], 3), ROUND(6), [(.031, .019), (.026, .017), (.014, .011), (.001, .001)], IRON, side=np.cross(UP, d))
        if i % 2 == 0: g.sweep([p + d * .0095, p + d * .0235 + UP * L * .42, p + d * .019 + UP * L * .78], ROUND(5), [.007, .005, .001], 'robe_trim', side=None)
        else: g.ball(p + d * .004, (.008, .010, .008), 'jewel', n=6)
    P = np.array(h.ring(y0 + .034, .036, 1, 0, 0)[0]); g.put(eye(.026), turn((1, 0, 0), -4), P - V(0, 0, .012)); [arm_of(g, [P + V(s_ * .026, .010, -.012), P + V(s_ * .040, .040, -.004), P + V(s_ * .022, .080, .002), P + V(s_ * .008, .100, .010), P + V(s_ * .016, .112, .016)], .016, SLIME, on('Head'), n=6, steps=2) for s_ in (-1, 1)]; return g
def staff17(b):
    """it was found with the eye already open"""
    s = Shape(); L0, L1 = -.54, .50; t = np.linspace(0, 1, 13); y = L0 + (L1 - L0) * t; q = 1 - np.exp(-(y / .10) ** 4); way = np.stack([.008 * np.sin(t * 11) * q, y, .008 * np.cos(t * 9) * q], 1); s.sweep(way, ROUND(7), [.004, .016, .021, .022, .021, .022, .024, .028], IRON, side=(1, 0, 0)); s.sweep([(0, -.056, 0), (0, .056, 0)], ROUND(8), .0275, LID, side=(1, 0, 0)); c = lambda v: V(np.interp(v, y, way[:, 0]), v, np.interp(v, y, way[:, 2]))
    for ph in (0, math.pi): s.sweep([c(v) + V(math.cos(v * 19 + ph), 0, math.sin(v * 19 + ph)) * .015 for v in np.linspace(.07, .50, 20)], ROUND(5), [.005, .013, .018], SLIME, side=None, tint=1.3)
    s.sweep([c(v) + V(math.cos(v * 24), 0, math.sin(v * 24)) * .013 for v in np.linspace(-.46, -.075, 18)], ROUND(5), [.003, .012, .012], SLIME, side=None, tint=1.3); [s.lathe([(.013, -.005), (.0175, 0), (.013, .005)], (0, v, 0), UP, 9, 'robe_trim') for v in (-.060, .060)]
    e = c(L1); m = e + UP * .092; q = eye(.044, True, True, 12, LID, 1.05); s.put(q, basis((0, 0, 1)), m); r = .044      # it looks where the staff's edge looks
    s.put(eye(.0435, False, n=10), turn(UP, 180), m)
    for i, (a, H, o) in enumerate(((0, .175, .062), (math.pi, .175, .062), (-math.pi / 2, .150, .056))): d = V(math.cos(a), 0, math.sin(a)); z = V(-d[2], 0, d[0]); P = curve([e - UP * .04 + d * .006, e + d * .036 + UP * .018, e + d * o + UP * .072, e + d * o * .86 + UP * .124, e + d * .026 + UP * H, e + d * .036 + UP * (H + .024), e + d * .052 + UP * (H + .018)], 3); s.sweep(P, ROUND(6), [.028, .026, .022, .017, .012, .008, .001], SLIME, side=None, tint=1.3); [s.lathe([(.0052, -.002), (.0052, .001), (.003, .0025), (0, .0005)], P[j] + d * (.0095 - j * .0003), d, 5, 'robe_trim') for j in range(4, 14, 3)]
    return s


# ---- in the hand and on the back
def weapon_(make, back):
    def f(b):
        g = Suit(b); s = make(b)
        if back: return carried(g, b, s, back_at(b) + V(0, .02, -.052), 34)
        return held(g, b, s, 'R')
    return f
def under_cape(g, b):
    """whatever stands off behind, below the shoulder blades, is drawn in until a cape of gear.py has room over it; what lay outside still does"""
    J = b.joints; hip, top = J[0][1], J[3][1] - .002; long = top - hip * .36; P = b.at[skin(b) & (b.weight('Chest', 'Spine', 'Hips') > .5) & (np.abs(b.at[:, 0]) < .035)]; ys = np.linspace(top, hip - .56, 60); back = np.minimum.accumulate([P[np.abs(P[:, 1] - max(y, hip - .06)) < .025][:, 2].min() for y in ys])
    for A in g.at:
        y, d = A[:, 1], np.interp(A[:, 1], ys[::-1], back[::-1]) - A[:, 2]; t = np.clip((top - y) / long, 0, 1); room = .034 + .055 * t ** 2 - .012 * t ** .6 - .006; m = (d > 0) & (y > hip - .55); k = smooth(hip + .24, hip + .10, y); A[m, 2] += (k * (d - room * (1 - np.exp(-d / room))))[m]
    return g
MAKE = {}
for t_ in (14, 15, 16, 17):
    if f'robe{t_}' in globals(): MAKE[f'robe{t_}'] = lambda b, f=globals()[f'robe{t_}']: under_cape(f(b), b); MAKE[f'hat{t_}'] = globals()[f'hat{t_}']; MAKE[f'staff{t_}'] = weapon_(globals()[f'staff{t_}'], False); MAKE[f'staff{t_}_back'] = weapon_(globals()[f'staff{t_}'], True)
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; t = int(name.split('_')[0][-1]); paint.ROBE[0], paint.JEWEL[0] = paint.ROBE[t], paint.JEWEL[t]; return who, name, MAKE[name](b).save(f'{to}/gear/{name}/rider_{who}.glb')
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; who = sys.argv[2] if len(sys.argv) > 2 else 'mf'; only = sys.argv[3].split(',') if len(sys.argv) > 3 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'plain', 'bark', 'scales'): paint.pictures(m)
    with Pool(2) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
