"""Shapes for RS Rider's own models, from numbers alone: swept tubes, turned pieces, plates, stones. Axes are the engine's: x right, y up, z ahead, metres.

    g = Shape(); g.sweep([(0,0,0),(0,1,0)], ROUND(12), 0.05, 'metal'); g.save('OUT/props/pole/pole.glb')

Every corner gets its shading worked out: the angle decides what is round, rays decide how dark a corner is, and edges are rubbed lighter, as painters of
low models do it by hand. Materials and their painted pictures are in paint.py.
"""
import math, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # before mathutils
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import tessellate_polygon
from glb import Model
import paint

V = lambda *a: np.array(a, float)
unit = lambda v: v / max(np.linalg.norm(v), 1e-12)


def ROUND(n): a = np.arange(n) * 2 * math.pi / n; return np.stack([np.cos(a), np.sin(a)], 1)
def SQUARE(b=0.25): c = 1 - b; return np.array([(1, -c), (1, c), (c, 1), (-c, 1), (-1, c), (-1, -c), (-c, -1), (c, -1)], float)
def WING(n=14, nose=0.0):
    """long and thin, sharp behind: u across, v from the nose (+1) to the tail (-1)"""
    t = np.linspace(0, 1, n // 2 + 1); y = 1 - 2 * t; w = 1.6 * np.sqrt(np.clip(t, 0, 1)) * (1 - t) ** 0.8 + 0.06 * (1 - t) + 0.10 * t
    w = w / w.max(); r = np.stack([w, y], 1); l = np.stack([-w, y], 1)[1:-1][::-1]; return np.concatenate([r[::-1], l[::-1]])
def curve(points, steps=8):
    """smooth through all of them"""
    p = np.array(points, float); out = []
    for i in range(len(p) - 1):
        a, b, c, d = p[max(i - 1, 0)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        for t in np.arange(steps) / steps: out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return np.array(out + [p[-1]])
def turn(axis, degrees):
    a = unit(np.array(axis, float)); t = math.radians(degrees); K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]]); return np.eye(3) + math.sin(t) * K + (1 - math.cos(t)) * K @ K
def basis(ahead, side=(1, 0, 0)):
    """columns: side, up, ahead"""
    z = unit(np.array(ahead, float)); x = np.array(side, float); x = x - z * (x @ z)
    if np.linalg.norm(x) < 1e-6: x = np.cross((0, 1, 0), z) if abs(z[1]) < 0.9 else V(1, 0, 0) - z * z[0]
    x = unit(x); return np.stack([x, np.cross(z, x), z], 1)


class Shape:
    def __init__(self): self.at, self.uv, self.tris, self.mat, self.tint, self.group, self.n, self.g = [], [], [], [], [], [], 0, 0
    def add(self, at, uv, tris, mat, tint=1.0, flip=False):
        at, uv, tris = np.asarray(at, float).reshape(-1, 3), np.asarray(uv, float).reshape(-1, 2), np.asarray(tris, int).reshape(-1, 3)
        if flip: tris = tris[:, ::-1]
        self.at.append(at); self.uv.append(uv); self.tris.append(tris + self.n); self.mat += [mat] * len(tris); self.group += [self.g] * len(tris); self.n += len(at); self.g += 1
        t = np.asarray(tint, float); self.tint.append(np.broadcast_to(t if t.ndim else t[None], (len(at), 3)) if t.ndim < 2 else t); return self
    def put(self, other, m=None, at=(0, 0, 0), scale=1.0, mirror=False):
        """another shape, turned and moved"""
        m = np.eye(3) if m is None else np.asarray(m, float); S = np.diag(np.broadcast_to(np.asarray(scale, float), 3)).astype(float)
        if mirror: S = np.diag([-1.0, 1, 1]) @ S
        F = m @ S; first = self.n; kinds = {}
        A = np.concatenate(other.at) @ F.T + np.asarray(at, float); T = np.concatenate(other.tris)
        if np.linalg.det(F) < 0: T = T[:, ::-1]
        self.at.append(A); self.uv.append(np.concatenate(other.uv)); self.tint.append(np.concatenate(other.tint)); self.tris.append(T + first); self.mat += other.mat; self.group += [self.g + g for g in other.group]; self.g += other.g; self.n += len(A); return self

    def sweep(self, way, prof, size, mat, side=(1, 0, 0), closed=False, ends=True, tint=1.0, twist=0.0, stretch=1.0, dome=0.0):
        """A section carried along a line. size: one number, one a point, or (across, along the plane) a point; read evenly along the way when there are fewer."""
        way = np.array(way, float); n = len(way); prof = np.array(prof, float); m = len(prof)
        s = np.array(size, float); s = np.stack([s, s], -1) if s.ndim < 2 and not (s.ndim == 1 and len(s) == 2 and n != 2) else s
        if s.ndim == 1: s = s[None]
        if len(s) != n: k = np.linspace(0, len(s) - 1, n); s = np.stack([np.interp(k, np.arange(len(s)), s[:, i]) for i in (0, 1)], 1)
        s = s / 2
        d = np.roll(way, -1, 0) - np.roll(way, 1, 0) if closed else np.gradient(way, axis=0)
        ring, length = [], np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(np.concatenate([way, way[:1]]) if closed else way, axis=0), axis=1))]); X = V(1, 0, 0) if side is None else np.array(side, float); fixed = side is not None and len(np.shape(side)) == 1
        for i in range(n):
            z = unit(d[i]); x = X - z * (X @ z)
            if np.linalg.norm(x) < 0.15: x = basis(z)[:, 0]
            x = unit(x); X = np.array(side, float) if fixed and np.linalg.norm(np.cross(np.array(side, float), z)) > 0.3 else x
            y = np.cross(z, x); a = math.radians(twist * i / max(n - 1, 1)); p = prof @ np.array([[math.cos(a), math.sin(a)], [-math.sin(a), math.cos(a)]]) if twist else prof
            ring.append(way[i] + x * p[:, :1] * s[i, 0] + y * p[:, 1:] * s[i, 1])
        round_ = np.linalg.norm(np.diff(np.concatenate([prof, prof[:1]]) * s.mean(0), axis=0), axis=1); u = np.concatenate([[0], np.cumsum(round_)])
        k = n + 1 if closed else n; A = np.stack(ring + ring[:1] if closed else ring); A = np.concatenate([A, A[:, :1]], 1); w = m + 1
        L = np.broadcast_to(length[:k, None], (k, w)) * stretch; U = np.broadcast_to(u[None], (k, w)); T = []
        i, j = np.meshgrid(np.arange(k - 1), np.arange(m), indexing='ij'); a = (i * w + j).ravel(); b, c, e = a + 1, a + w, a + w + 1
        area = np.sum(prof[:, 0] * np.roll(prof[:, 1], -1) - prof[:, 1] * np.roll(prof[:, 0], -1))
        T = np.concatenate([np.stack([a, b, e], 1), np.stack([a, e, c], 1)]); flip = area < 0
        self.add(A.reshape(-1, 3), np.stack([U, L], -1).reshape(-1, 2), T, mat, tint, flip); self.g -= 1
        if ends and not closed:
            for e_, r, z in ((0, ring[0], -unit(d[0])), (1, ring[-1], unit(d[-1]))):
                c = r.mean(0); rows = [r] if not dome else [c + (r - c) * math.cos(q) + z * dome * math.sin(q) * np.linalg.norm(r - c, axis=1).mean() for q in (0, 0.5, 1.0)]
                P = np.concatenate(rows + [(c + z * dome * np.linalg.norm(r - c, axis=1).mean())[None]]); tt = []
                for q in range(len(rows) - 1):
                    for j in range(m): h = (j + 1) % m; tt += [(q * m + j, q * m + h, q * m + m + h), (q * m + j, q * m + m + h, q * m + m + j)]
                q = (len(rows) - 1) * m; tt += [(q + j, q + (j + 1) % m, len(P) - 1) for j in range(m)]
                self.add(P, (P - c) @ basis(z)[:, :2], tt, mat, tint, flip != (e_ == 0)); self.g -= 1
        self.g += 1; return self
    def tube(self, a, b, thick, mat='metal', end=None, n=10, **k): return self.sweep([a, b], ROUND(n), [thick, thick if end is None else end] if end is not None else thick, mat, **k)
    def lathe(self, prof, at=(0, 0, 0), axis=(1, 0, 0), n=24, mat='metal', part=1.0, tint=1.0, side=(0, 1, 0)):
        """prof: (radius, height along the axis) from one end to the other"""
        p = np.array(prof, float); B = basis(axis, side); a = np.linspace(0, 2 * math.pi * part, n + 1); ring = np.stack([np.cos(a), np.sin(a)], 1)
        A = np.asarray(at, float) + (ring[None] * p[:, None, :1]) @ B[:, :2].T + p[:, 1][:, None, None] * B[:, 2]
        l = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]); r = max(p[:, 0].max(), 1e-6)
        uv = np.stack(np.broadcast_arrays(a[None] * r, l[:, None]), -1); i, j = np.meshgrid(np.arange(len(p) - 1), np.arange(n), indexing='ij'); w = n + 1; a_ = (i * w + j).ravel()
        T = np.concatenate([np.stack([a_, a_ + 1, a_ + w + 1], 1), np.stack([a_, a_ + w + 1, a_ + w], 1)]); return self.add(A.reshape(-1, 3), uv.reshape(-1, 2), T, mat, tint)
    def plate(self, poly, thick, mat, m=None, at=(0, 0, 0), bevel=0.003, tint=1.0, bulge=0.0, holes=()):
        """An outline, counterclockwise, given a thickness along its third axis; edges are cut. m: 3x3, columns its x, y and z."""
        m = np.eye(3) if m is None else np.asarray(m, float); loops = [np.array(poly, float)] + [np.array(h, float) for h in holes]; A, T, h = [], [], thick / 2; n0 = 0; tops, bots = [], []
        for q, p in enumerate(loops):
            area = np.sum(p[:, 0] * np.roll(p[:, 1], -1) - p[:, 1] * np.roll(p[:, 0], -1))
            if (area < 0) != (q > 0): p = p[::-1]
            e = np.roll(p, -1, 0) - p; e /= np.maximum(np.linalg.norm(e, axis=1, keepdims=True), 1e-9); nn = np.stack([e[:, 1], -e[:, 0]], 1); mid = nn + np.roll(nn, 1, 0); mid /= np.maximum(np.sum(mid * nn, 1, keepdims=True), 0.4); inner = p - mid * bevel; k = len(p)
            for z, r in ((-h, inner), (-h + bevel, p), (h - bevel, p), (h, inner)): A.append(np.concatenate([r, np.full((k, 1), z)], 1))
            for r in range(3):
                for j in range(k): a, b = n0 + r * k + j, n0 + r * k + (j + 1) % k; T += [(a, b, b + k), (a, b + k, a + k)]
            tops.append((n0 + 3 * k, k)); bots.append((n0, k)); n0 += 4 * k
        P = np.concatenate(A); idx = [i for f, k in tops for i in range(f, f + k)]; low = [i for f, k in bots for i in range(f, f + k)]
        for t in tessellate_polygon([[Vector((*P[i][:2], 0)) for i in range(f, f + k)] for f, k in tops]):
            a, b, c = (P[idx[i]][:2] for i in t); s = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]); t = t if s > 0 else t[::-1]
            T.append([idx[i] for i in t]); T.append([low[i] for i in t[::-1]])
        if bulge: c = loops[0].mean(0); r = np.linalg.norm(P[:, :2] - c, axis=1); P[:, 2] += bulge * (1 - (r / r.max()) ** 2) * (P[:, 2] > 0)
        return self.add(P @ m.T + np.asarray(at, float), P[:, :2] + P[:, 2:] * 0.7, T, mat, tint, np.linalg.det(m) < 0)
    def box(self, size, at=(0, 0, 0), mat='wood', m=None, bevel=0.006, tint=1.0):
        x, y, z = np.array(size, float) / 2; m = np.eye(3) if m is None else np.asarray(m, float)
        # the longest side runs along the grain: v of the picture
        o = int(np.argmax(size)); o = {0: (1, 2, 0), 1: (2, 0, 1), 2: (0, 1, 2)}[o]; P = np.eye(3)[:, list(o)]; s = np.array([x, y, z])[list(o)]; b = min(bevel, s.min() * 0.9)
        way = np.array([[0, 0, -s[2]], [0, 0, -s[2] + b], [0, 0, s[2] - b], [0, 0, s[2]]]); q = Shape(); c = np.array([[1, -1], [1, 1], [-1, 1], [-1, -1]], float); S = s[:2]
        prof = np.array([(S[0], -S[1] + b), (S[0], S[1] - b), (S[0] - b, S[1]), (-S[0] + b, S[1]), (-S[0], S[1] - b), (-S[0], -S[1] + b), (-S[0] + b, -S[1]), (S[0] - b, -S[1])]); k = 1 - b / S
        q.sweep(way, prof, np.array([k, [1, 1], [1, 1], k]) * 2, mat, tint=tint); return self.put(q, m @ P, at)
    def ball(self, at, r, mat, n=12, m=None, tint=1.0, rough=0.0, seed=0, cut=0):
        """r: one number or three. rough: lumps, as a share of the size; cut: that many flat faces, for stones."""
        a = np.linspace(0, math.pi, n // 2 + 1); q = Shape(); q.lathe(np.stack([np.sin(a), -np.cos(a)], 1), axis=(0, 1, 0), n=n, mat=mat, tint=tint); p = q.at[0]; g = np.random.default_rng(seed)
        if rough:
            f = g.normal(size=(6, 3)) * 2.2; ph = g.uniform(0, 6.3, 6); p *= 1 + rough * np.sin(p @ f.T + ph).mean(1)[:, None] * 1.6
        for _ in range(cut):
            d = unit(g.normal(size=3)); h = g.uniform(0.62, 0.88); over = np.maximum(p @ d - h, 0); p -= over[:, None] * d
        q.at[0] = p; w = p * np.array(r, float); q.uv[0] = q.uv[0] * np.mean(r); q.at[0] = w; return self.put(q, m, at)
    def rivet(self, at, axis, r=0.004, mat='steel', n=8): return self.lathe([(r * 1.05, -r * 0.3), (r, r * 0.25), (r * 0.62, r * 0.68), (0, r * 0.85)], at, axis, n, mat)

    def bend(self, f):
        """every point through a function"""
        self.at = [f(a) for a in self.at]; return self

    def behind(self, rays=30000):
        """pieces seen from their back, which the engine doesn't draw: [(piece, material, share of looks)]"""
        A, T, g = np.concatenate(self.at), np.concatenate(self.tris), np.array(self.group); tree = BVHTree.FromPolygons([Vector(p) for p in A], [tuple(t) for t in T.tolist()]); lo, hi = A.min(0), A.max(0); c, r = (lo + hi) / 2, np.linalg.norm(hi - lo) / 2; rng = np.random.default_rng(5); seen = np.zeros((g.max() + 1, 2))
        f = np.cross(A[T[:, 1]] - A[T[:, 0]], A[T[:, 2]] - A[T[:, 0]]); big = np.linalg.norm(f, axis=1); pick = rng.choice(len(T), rays, p=0.5 * big / big.sum() + 0.5 / len(T)); d = rng.normal(size=(rays, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True)
        for t, w in zip(pick, d):
            p = A[T[t]].mean(0); h = tree.ray_cast(Vector(p + w * r * 3), Vector(-w))
            if h[0] is not None: seen[g[h[2]], int(np.dot(f[h[2]], w) < 0)] += 1
        first = {q: i for i, q in reversed(list(enumerate(self.group)))}; return [(int(q), self.mat[first[q]], round(b / (a + b), 2)) for q, (a, b) in enumerate(seen) if b > 2 and b > 0.02 * (a + b)]

    def made(self, smooth=38, dark=0.55, reach=0.12, rays=40, wear=0.22, ground=False, solid=None):
        A, UV, T, tint, g = np.concatenate(self.at), np.concatenate(self.uv), np.concatenate(self.tris), np.concatenate(self.tint), np.array(self.group); mat = np.array(self.mat)
        f = np.cross(A[T[:, 1]] - A[T[:, 0]], A[T[:, 2]] - A[T[:, 0]]); big = np.linalg.norm(f, axis=1); ok = big > 1e-12; T, f, g, mat, big = T[ok], f[ok], g[ok], mat[ok], big[ok]; n = f / big[:, None]
        # corners at one place in one piece share their shading if the faces lean less than this
        key = np.concatenate([np.round(A / 2e-5), np.zeros((len(A), 1))], 1); _, weld = np.unique(key[:, :3], axis=0, return_inverse=True); weld = weld.ravel(); W = weld[T]; c = math.cos(math.radians(smooth))
        corner = np.zeros((len(T), 3, 3)); order = np.argsort(W.ravel() * (g.max() + 1) + np.repeat(g, 3), kind='stable'); kk = (W.ravel() * (g.max() + 1) + np.repeat(g, 3))[order]; start = np.concatenate([[0], np.nonzero(np.diff(kk))[0] + 1, [len(kk)]]); worn = np.zeros((len(T), 3)); N = corner.reshape(-1, 3); wr = worn.ravel()
        for s, e in zip(start[:-1], start[1:]):
            o = order[s:e]; F = o // 3; nn = n[F]; D = nn @ nn.T; N[o] = (D > c).astype(float) @ (nn * big[F][:, None]); cen = nn.mean(0)
            # an edge that sticks out: neighbours lean away from each other
            if D.min() < 0.8: mid = A[T[F]].mean(1); out = np.sum((A[T[F[0], o[0] % 3]] - mid) * unit(cen + 1e-9), 1).mean(); wr[o] = min(1, max(0, out / 0.004)) * min(1, (1 - D.min()))
        N /= np.maximum(np.linalg.norm(N, axis=1, keepdims=True), 1e-12); I = T.ravel(); P = A[I]
        tree = BVHTree.FromPolygons([Vector(p) for p in A], [tuple(t) for t in T.tolist()]); rng = np.random.default_rng(1); d = rng.normal(size=(rays, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True)
        look, back = np.unique(np.round(np.concatenate([P / 1e-4, N * 20], 1)), axis=0, return_inverse=True); back = back.ravel(); first = np.zeros(len(look), int); first[back] = np.arange(len(back)); light = np.zeros(len(look))
        for q, i in enumerate(first):
            nn = N[i]; dd = d + nn * 1.02; dd /= np.linalg.norm(dd, axis=1, keepdims=True); o = Vector(P[i] + nn * 6e-4); hit = 0.0
            for r in dd:
                h = tree.ray_cast(o, Vector(r), reach)
                if h[0] is not None: hit += 1 - (h[3] / reach) ** 0.7
                elif ground and r[1] < -0.02 and P[i][1] / -r[1] < reach * 3: hit += 0.6
            light[q] = 1 - hit / rays
        ao = light[back]; shade = (1 - dark) + dark * np.clip(ao, 0, 1) ** 1.2; shade = shade * (1 + wear * worn.ravel()); C = np.clip(tint[I] * shade[:, None], 0, .995)      # a part that is white all over would lose its colours when baked
        parts = []
        for m in dict.fromkeys(mat.tolist()):
            s = np.repeat(mat == m, 3); a, nn, u, col = P[s], N[s], UV[I][s], C[s]; k = np.concatenate([np.round(a, 5), np.round(nn, 2), np.round(u, 4), np.round(col, 2)], 1); _, fi, bk = np.unique(k, axis=0, return_index=True, return_inverse=True)
            parts.append(dict(at=a[fi], normal=nn[fi], uv=u[fi] / paint.TILE.get(m, paint.TILE.get(m.split('#')[0], 0.25)), colour=col[fi], tris=bk.ravel().reshape(-1, 3)[:, ::-1], mat=m, of=I[s][fi]))
        return parts
    def save(self, file, name=None, **how):
        M = Model('engine'); parts = self.made(**how); seen = {}
        for p in parts:
            m = p.pop('mat'); p.pop('of'); p['material'] = seen.setdefault(m, None) or paint.material(M, m); seen[m] = p['material']
        name = name or os.path.basename(file)[:-4]; M.place(M.mesh(parts), name=name); os.makedirs(os.path.dirname(file), exist_ok=True); M.save(file); return sum(len(p['tris']) for p in parts)
