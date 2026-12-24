"""What archers of the first four tiers wear, a shape of its own each: python3 gear_ranged_a.py OUT [m|f|mf] [names, by commas]

    hide10, hood10, bow10     cowhide: a cow, more or less
    hide11, hood11, bow11     hard leather: a moulded cuirass over a linen shirt, a cowl
    hide12, hood12, bow12     studded: bands of dark leather full of studs, over mail
    hide13, hood13, bow13     green dragonhide: scales, and the dragon's belly ahead
    bow1N_back, bow1N_drawn   as gear.py makes them

Cut from the rider's own body as gear.py does it. What is new is Surface: a trunk, a limb, a hood or a hanging panel that can be asked for the point, the way out and the bones at (u, v), so that studs, stitches,
scales, straps and tufts of hair lie on anything and move as it moves.
"""
import sys
from gear import *
from looks_hats import wedge
from mathutils import Vector
from mathutils.bvhtree import BVHTree

COW, SPOT, SHAG, PINK, LINEN, THREAD = 'plain#F3EBDD', 'plain#50342A', 'fur#5E4030', 'leather#D99A8E', 'cloth#CDBE9E', 'plain#D9C79C'
A = lambda *v: np.asarray(v[0] if len(v) == 1 else v, float)


# ---- surfaces: at(u, v, off) gives points, the ways out of them, and their weights; u and v may be lists

class Surface:
    def at(self, u, v, off=0.0):
        u, v = np.broadcast_arrays(A(u), A(v)); u, v = u.ravel(), v.ravel(); du, dv = self.eps; f = lambda x, y: self.spot(x, y); P = f(u, v); n = np.cross(f(u + du, v) - f(u - du, v), f(u, v + dv) - f(u, v - dv)); n = unit(n); n *= np.where(np.sum(n * self.out(u, v, P), 1) < 0, -1, 1)[:, None]
        return P + n * np.reshape(np.broadcast_to(off, u.shape), (-1, 1)), n, self.weights(P, u, v)
    def one(self, u, v, off=0.0): p, n, w = self.at([u], [v], off); return p[0], n[0], w[0]
    def there(self, u, v): return np.ones(len(np.ravel(u)), bool)
def own_skin(b, *bones, least=.5):
    """the body's points and faces that hang on these bones"""
    skin(b); keep = b.own & (b.weight(*bones) > least); p = b.piece(keep); return p.at, p.tris, p.W
TRUNK = ('Hips', 'Spine', 'Chest', 'Neck', 'Shoulder.L', 'Shoulder.R', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R')
class Drum(Surface):
    """round a line: u in degrees, 0 ahead and 90 outwards (the trunk: to the right), v in metres along it (the trunk: the height). draped: below the waist it hangs down instead of following the body in"""
    def __init__(self, P, T, W, a, d, ahead, side, v0, v1, far=.4, draped=False, soft=0, near=6):
        self.a, self.d, self.f, self.s = A(a), unit(A(d)), A(ahead), A(side); self.v0, self.v1, self.eps = v0, v1, (3., .006); nv = max(4, int((v1 - v0) / .010) + 1); self.nv, self.na = nv, 72; tree = BVHTree.FromPolygons([Vector(p) for p in P], [tuple(t) for t in np.asarray(T).tolist()]); R = np.full((nv, 72), np.nan)
        for i, v in enumerate(np.linspace(v0, v1, nv)):
            o = self.a + self.d * v
            for j in range(72): q = math.radians(j * 5); w = self.f * math.cos(q) + self.s * math.sin(q); h = tree.ray_cast(Vector(o + w * far), Vector(-w), far); R[i, j] = far - h[3] if h[0] is not None else np.nan
        self.ok = np.isfinite(R)
        for i in range(nv):
            g = np.nonzero(self.ok[i])[0]
            if len(g): R[i] = np.interp(np.arange(72), np.r_[g - 72, g, g + 72], np.tile(R[i][g], 3))
        good = np.isfinite(R[:, 0]); R = R[np.array([np.nonzero(good)[0][np.argmin(np.abs(np.nonzero(good)[0] - i))] for i in range(nv)])]
        if draped: R = np.maximum.accumulate(R[::-1], 0)[::-1]
        for _ in range(soft): R = .5 * R + .25 * (np.roll(R, 1, 1) + np.roll(R, -1, 1)); R[1:-1] = .5 * R[1:-1] + .25 * (R[2:] + R[:-2])
        self.R, self.tree, self.W, self.near = R, cKDTree(P), W, near
    def grid(self, G, u, v): x = np.mod(u, 360) / 5; y = np.clip((v - self.v0) / (self.v1 - self.v0), 0, 1) * (self.nv - 1); i, j = np.minimum(y.astype(int), self.nv - 2), x.astype(int) % 72; fy, fx = y - i, x - np.floor(x); k = (j + 1) % 72; return (G[i, j] * (1 - fx) + G[i, k] * fx) * (1 - fy) + (G[i + 1, j] * (1 - fx) + G[i + 1, k] * fx) * fy
    def way(self, u): q = np.radians(u); return np.cos(q)[:, None] * self.f + np.sin(q)[:, None] * self.s
    def spot(self, u, v): return self.a + v[:, None] * self.d + self.way(u) * self.grid(self.R, u, v)[:, None]
    def out(self, u, v, P): return self.way(u)
    def weights(self, P, u, v): d, i = self.tree.query(P, self.near); w = 1 / (d + .004); return np.einsum('ij,ijk->ik', w / w.sum(1, keepdims=True), self.W[i])
    def there(self, u, v): u, v = np.broadcast_arrays(A(u), A(v)); return self.grid(self.ok.astype(float), u.ravel(), v.ravel()) > .99
def round_trunk(b, p, v0=None, v1=None, **k): J = b.joints; return Drum(p.at, p.tris, p.W, (0, 0, .5 * (J[0][2] + J[2][2]) + .02), UP, (0, 0, 1), (1, 0, 0), J[0][1] + .03 if v0 is None else v0, J[3][1] - .02 if v1 is None else v1, **k)
def skirted(b): P, T, W = own_skin(b, *TRUNK); J = b.joints; return Drum(P, T, W, (0, 0, .5 * (J[0][2] + J[2][2]) + .02), UP, (0, 0, 1), (1, 0, 0), J[0][1] - .30, J[0][1] + .14, draped=True, soft=2, near=14)
def round_limb(b, bone, p=None, v0=0.0, v1=1.0, off=0.0, ahead=(0, 0, 1)):
    """v goes from the joint (0) towards the hand or the foot, in metres; v0 and v1 are shares"""
    i = B[bone]; a, e = b.joints[i], b.ends[i]; d = unit(e - a); L = np.linalg.norm(e - a); sx = -1 if bone.endswith('L') else 1
    if p is None: P, T, W = own_skin(b, *[k + bone[-2:] for k in SIDE[bone[:-2]] if k != 'Hips'], least=.4)
    else: m = p.at[p.tris][:, :, 0].mean(1) * sx > 0; P, T, W = p.at, p.tris[m], p.W
    f = A(ahead); f = unit(f - d * (f @ d)); s = np.cross(d, f); s = s * np.sign(s[0] * sx); q = Drum(P, T, W, a, d, f, s, L * v0, L * v1, far=.16); q.L = L; return q
class Roof(Surface):
    """over the shoulders: u round the neck, v how far from it; it lies on the body as seen from above"""
    eps = (4., .006)
    def __init__(self, b):
        P, T, W = own_skin(b, 'Chest', 'Spine', 'Neck', 'Shoulder.L', 'Shoulder.R', 'UpperArm.L', 'UpperArm.R'); J = b.joints; self.c = V(0, J[3][1], J[3][2] + .004); self.tree = BVHTree.FromPolygons([Vector(p) for p in P], [tuple(t) for t in T.tolist()]); self.kd, self.W = cKDTree(P), W; self.H = np.zeros((20, 72)); self.r = np.linspace(.045, .235, 20)
        for i, r in enumerate(self.r):
            for j in range(72): x = self.place(math.radians(j * 5), r); h = self.tree.ray_cast(Vector((x[0], self.c[1] + .05, x[1])), Vector((0, -1, 0)), .30); self.H[i, j] = h[0][1] if h[0] is not None else np.nan
        for i in range(20):              # what the rays missed is like its neighbours; a ring that met nothing is like the next one inwards, or outwards where there is none
            row = self.H[i]; g = np.nonzero(np.isfinite(row))[0]
            if len(g): self.H[i] = np.interp(np.arange(72), np.r_[g - 72, g, g + 72], np.tile(row[g], 3))
            elif i and np.isfinite(self.H[i - 1]).all(): self.H[i] = self.H[i - 1] - .02
        first = np.nonzero(np.isfinite(self.H).all(1))[0][0]; self.H[:first] = self.H[first]
        for i in range(1, 20): self.H[i] = np.minimum(self.H[i], self.H[i - 1] - .001)
        for _ in range(4): self.H = .5 * self.H + .25 * (np.roll(self.H, 1, 1) + np.roll(self.H, -1, 1)); self.H[1:-1] = .5 * self.H[1:-1] + .25 * (self.H[2:] + self.H[:-2])
    def place(self, q, r): return np.array([np.sin(q) * r, self.c[2] + np.cos(q) * r * np.where(np.cos(q) > 0, .74, .60)])
    def spot(self, u, v): x, z = self.place(np.radians(u), v); j = np.mod(u, 360) / 5; i = np.clip((v - self.r[0]) / (self.r[-1] - self.r[0]), 0, 1) * 19; from scipy.ndimage import map_coordinates; return np.stack([x, map_coordinates(np.concatenate([self.H, self.H[:, :1]], 1), [i, j], order=1), z], 1)
    def out(self, u, v, P): return np.broadcast_to(UP, P.shape) + .4 * np.stack([np.sin(np.radians(u)), 0 * u, np.cos(np.radians(u))], 1)
    def weights(self, P, u, v): d, i = self.kd.query(P, 10); return self.W[i].mean(1)
class Sheet(Surface):
    """a grid of points and weights: u across, v down, both 0 to 1"""
    eps = (.03, .03)
    def __init__(self, rows, W, middle): self.G, self.g, self.m = A(rows), np.asarray(W, float), A(middle)
    def mix(self, G, u, v): n, m = G.shape[:2]; x, y = np.clip(u, -.2, 1.2) * (m - 1), np.clip(v, -.2, 1.2) * (n - 1); j, i = np.clip(x.astype(int), 0, m - 2), np.clip(y.astype(int), 0, n - 2); fx, fy = (x - j)[:, None], (y - i)[:, None]; return (G[i, j] * (1 - fx) + G[i, j + 1] * fx) * (1 - fy) + (G[i + 1, j] * (1 - fx) + G[i + 1, j + 1] * fx) * fy
    def spot(self, u, v): return self.mix(self.G, u, v)
    def out(self, u, v, P): return P - self.m
    def weights(self, P, u, v): return np.clip(self.mix(self.g, np.clip(u, 0, 1), np.clip(v, 0, 1)), 0, 1)
class Cap(Surface):
    """a shoulder or knee plate as gear.dome draws it: u round it in degrees, v from its top (0) to its rim (1)"""
    eps = (4., .03)
    def __init__(self, g, at, out, along, size, mat, trim, n=16, part=.5):
        dome(g, at, out, along, size, mat, trim, n, part); z = unit(A(out)); y = A(along); y = unit(y - z * (y @ z)); self.m, self.o, self.size, self.part, self.w = np.stack([np.cross(y, z), y, z], 1), A(at), size, part, g.now
    def spot(self, u, v): f, a = v * self.part * math.pi, np.radians(u); w, l, h = self.size; return np.stack([np.sin(f) * np.cos(a) * w, np.sin(f) * np.sin(a) * l, np.cos(f) * h], 1) @ self.m.T + self.o
    def out(self, u, v, P): return P - self.o + self.m[:, 2] * .001
    def weights(self, P, u, v): return np.broadcast_to(self.w, (len(P), 21))
class Cowl(Surface):
    """whatever goes round the head: u from the face (0) round by the right, v from its lowest ring (0) to the crown (1). levels: (height, half width, depth ahead, depth behind, middle's z)"""
    eps = (3., .02)
    def __init__(self, b, h, levels, warp=None, fine=4): self.L = curve(levels, fine); self.h, self.b, self.warp = h, b, warp
    def spot(self, u, v):
        k = np.clip(v, 0, 1) * (len(self.L) - 1); y, x, f, r, z = (np.interp(k, np.arange(len(self.L)), self.L[:, i]) for i in range(5)); q = np.radians(u); c = np.cos(q); P = np.stack([np.sin(q) * x, y, z + c * np.where(c > 0, f, r)], 1); return self.warp(P, u, v) if self.warp else P
    def out(self, u, v, P): return P - self.h.c
    def weights(self, P, u, v): return self.hold(P[:, 1])
    def hold(self, y): J = self.b.joints; t = smooth(self.h.chin + .015, J[3][1] + .012, y); w = np.zeros((len(y), 21)); w[:, B['Head']] = 1 - t; w[:, B['Neck']] = t; return w
    def draw(self, g, mat, open_=lambda v: 0, n=36, thick=.006, tint=1.0, rows=None):
        vs = np.linspace(0, 1, rows or len(self.L)); R = []
        for v in vs: a = open_(v); u = np.linspace(a, 360 - a, n + 1); R.append(self.spot(u, np.full(n + 1, v)))
        n0 = len(g.at); shell(g, R, mat, thick, tint, closed=False)
        for i in range(n0, len(g.at)): g.w[i] = self.hold(g.at[i][:, 1])
        return self


# ---- small things that lie on a surface

def solid(g, P, T, inner, mat, tint=1.0, w=None, uv=None):
    """many little bodies at once: k x m points, faces of one of them; inner: k x 3, a point inside each (or k x faces x 3), so that every face looks out"""
    k, m = P.shape[:2]; F = (np.asarray(T)[None] + np.arange(k)[:, None, None] * m); a, b_, c = (P[np.arange(k)[:, None], np.asarray(T)[None, :, i]] for i in range(3)); bad = np.sum(np.cross(b_ - a, c - a) * ((a + b_ + c) / 3 - (inner if inner.ndim == 3 else inner[:, None])), 2) < 0; F[bad] = F[bad][:, ::-1]
    t = np.asarray(tint, float); t = np.repeat(np.broadcast_to(t, (k, m)).reshape(-1, 1), 3, 1); g.add(P.reshape(-1, 3), (P[..., :2] if uv is None else uv).reshape(-1, 2), F.reshape(-1, 3), mat, t, False, w.reshape(-1, 21))
OUTLINE = dict(round=[(-.5, 0, 0), (.5, 0, 0), (.55, .60, .6), (.32, 1.10, .9), (0, 1.28, 1), (-.32, 1.10, .9), (-.55, .60, .6)], point=[(-.5, 0, 0), (.5, 0, 0), (.56, .52, .55), (.27, 1.04, .85), (0, 1.48, 1), (-.27, 1.04, .85), (-.56, .52, .55)])
def scales(g, s, us, vs, du, dv, mat, lift=.005, ridge=.003, down=-1, shape='point', seed=1, tint=(.82, 1.08), skip=None, every=True):
    """rows of scales, each over the next: us, vs: middles of the first and the last; du, dv: how far apart. They fit the surface, their tips stand off it"""
    U, F = [], []; r = 0; vs_ = np.arange(vs[0], vs[1] + dv * .01, dv) if vs[1] > vs[0] else np.arange(vs[0], vs[1] - dv * .01, -dv)
    for r, v in enumerate(vs_): us_ = np.arange(us[0] + (r % 2) * du / 2, us[1] + 1e-6, du); U += [(u, v) for u in us_]
    U = A(U); U = U[s.there(U[:, 0], U[:, 1])]; U = U if skip is None else U[~skip(U[:, 0], U[:, 1])]
    o = A(OUTLINE[shape] + [(0, .06, .45), (0, .80, 1)]); u = U[:, :1] + o[:, 0] * du; v = U[:, 1:] + down * o[:, 1] * dv; k, m = u.shape; off = o[:, 2] * lift + np.r_[np.zeros(7), ridge, ridge] + .0006; low = [2, 3, 4, 5, 6]; u, v, off = np.c_[u, u[:, low]], np.c_[v, v[:, low]], np.r_[off, off[low] * .15 - .001]
    P, n, w = s.at(u, v, np.broadcast_to(off, u.shape).ravel()); P, w = P.reshape(k, -1, 3), w.reshape(k, -1, 21); c = s.at(U[:, 0], U[:, 1] + down * .6 * dv, -.012)[0]
    T = [(0, 1, 7), (1, 2, 7), (2, 8, 7), (2, 3, 8), (3, 4, 8), (4, 5, 8), (5, 6, 8), (6, 7, 8), (6, 0, 7)] + [t for i in range(4) for t in ((2 + i, 3 + i, 10 + i), (2 + i, 10 + i, 9 + i))]
    rng = np.random.default_rng(seed); one = rng.uniform(*tint, (k, 1)); shade = np.r_[.62, .62, .95, 1.05, 1.12, 1.05, .95, .72, 1.12, [.55] * 5]; x = o[:, 0] * .03; y = o[:, 1] * .03; q = rng.uniform(0, .3, (k, 2)); uv = np.stack([np.r_[x, x[low]] + q[:, :1], np.r_[y, y[low]] + q[:, 1:]], -1); solid(g, P, T, c, mat, one * shade, w, uv); return len(U)
def studs(g, s, spots, r, mat, n=7, high=.7, tint=1.0):
    """round heads; n = 4 gives pyramids"""
    U = A(spots).reshape(-1, 2); U = U[s.there(U[:, 0], U[:, 1])]
    if not len(U): return
    p, nn, w = s.at(U[:, 0], U[:, 1]); a = np.arange(n) * 2 * math.pi / n + math.pi / n; x = unit(np.cross(nn, unit(np.cross(nn, UP) + 1e-6))); y = np.cross(nn, x); d = x[:, None] * np.cos(a)[None, :, None] + y[:, None] * np.sin(a)[None, :, None]
    rings = [(1.0, -.25), (.80, high * .62)] if n > 4 else [(1.0, -.25), (.95, .15)]; P = np.concatenate([p[:, None] + d * r * k + nn[:, None] * r * z for k, z in rings] + [p[:, None] + nn[:, None] * r * high * (1 if n > 4 else 1.4)], 1)
    T = [t for j in range(n) for t in ((j, (j + 1) % n, n + (j + 1) % n), (j, n + (j + 1) % n, n + j), (n + j, n + (j + 1) % n, 2 * n))]; solid(g, P, T, p - nn * r * .3, mat, tint, np.repeat(w[:, None], 2 * n + 1, 1))
def along(s, way, step=None, n=None):
    """points of a surface at even distances along a line of (u, v)"""
    way = A(way); t = np.linspace(0, len(way) - 1, max(40, 12 * len(way))); U = np.stack([np.interp(t, np.arange(len(way)), way[:, i]) for i in (0, 1)], 1); p = s.at(U[:, 0], U[:, 1])[0]; L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]; n = n or max(2, int(round(L[-1] / step)) + 1); x = np.linspace(0, L[-1], n); return np.stack([np.interp(x, L, U[:, i]) for i in (0, 1)], 1)
def ribbon(g, s, way, wide, thick, mat, off=0.0, step=.022, closed=False, tint=1.0, sink=.003):
    """a strap or a seam: way in (u, v)"""
    U = along(s, way, step); p, n, w = s.at(U[:, 0], U[:, 1], off); k = len(p); t = unit(np.gradient(p, axis=0)); x = unit(np.cross(n, t)); wide = np.interp(np.linspace(0, 1, k), np.linspace(0, 1, np.size(wide)), np.ravel(wide)); b_ = min(thick * .6, wide.min() * .3)
    if closed: p[-1], n[-1], x[-1] = p[0], n[0], x[0]
    ring = [p + x * (e * wide / 2 + q)[:, None] + n * z for e, q, z in ((-1, 0, -sink), (-1, 0, thick - b_), (-1, b_, thick), (1, -b_, thick), (1, 0, thick - b_), (1, 0, -sink))]; P = np.stack(ring, 1); m = 6; L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))]; c = np.r_[0, thick, thick + b_, thick + wide.mean(), thick * 2 + wide.mean(), thick * 3 + wide.mean()]
    T = [q for i in range(k - 1) for j in range(m - 1) for q in ((i * m + j, i * m + j + 1, (i + 1) * m + j + 1), (i * m + j, (i + 1) * m + j + 1, (i + 1) * m + j))]; T += [] if closed else [q for i in (0, (k - 1) * m) for q in ((i, i + 1, i + 4), (i, i + 4, i + 5), (i + 1, i + 2, i + 3), (i + 1, i + 3, i + 4))]
    F = np.array(T); Q = P.reshape(-1, 3); inner = np.repeat(p + n * (thick * .3 - sink * .3), m, 0); f = np.cross(Q[F[:, 1]] - Q[F[:, 0]], Q[F[:, 2]] - Q[F[:, 0]]); mid = inner[F].mean(1)
    if not closed: mid[-8:-4] += t[0] * .003; mid[-4:] -= t[-1] * .003
    bad = np.sum(f * (Q[F].mean(1) - mid), 1) < 0; F[bad] = F[bad][:, ::-1]; g.add(Q, np.stack([np.tile(c, k), np.repeat(L, m)], 1), F, mat, tint, False, np.repeat(w, m, 0)); return U
def stitches(g, s, way, mat=THREAD, long=.010, gap=.008, thick=.0034, cross=0.0, off=.0, slant=0.0):
    """a seam's thread: dashes along the way, or, with cross, over it, that long"""
    U = along(s, way, long + gap); p, n, w = s.at(U[:, 0], U[:, 1], off); t = unit(np.gradient(p, axis=0)); x = unit(np.cross(n, t))
    if not cross: p, n, t, x, w = p[:-1] + (p[1:] - p[:-1]) / 2, n[:-1], t[:-1], x[:-1], w[:-1]
    for lean in ((slant, -slant) if cross and slant else (0,)):
        d, y, L = (unit(x + t * lean), unit(t - x * lean), cross / 2) if cross else (t, x, long / 2); P = np.stack([p + d * L * e + y * thick / 2 * q + n * z for e in (-1, 1) for q, z in ((-1, -.0015), (0, thick * .75), (1, -.0015))], 1)
        P[:, 1] -= d * thick * .35 * -1; P[:, 4] -= d * thick * .35; solid(g, P, [(0, 1, 4), (0, 4, 3), (1, 2, 5), (1, 5, 4), (0, 1, 2), (3, 4, 5)], p - n * .002, mat, 1.0, np.repeat(w[:, None], 6, 1))
def tufts(g, s, way, long, mat, wide=.016, step=.011, flare=.35, down=None, seed=3, tint=(.86, 1.05), off=.002, w=None):
    """locks of hair along a line, hanging down (or towards `down`)"""
    U = along(s, way, step); rng = np.random.default_rng(seed); k = len(U); p, n, W_ = s.at(U[:, 0], U[:, 1] , off); d = np.broadcast_to(-UP if down is None else A(down), p.shape); d = unit(d - n * np.sum(d * n, 1, keepdims=True)); x = np.cross(n, d); d = unit(d + x * rng.uniform(-.25, .25, (k, 1))); L = long * rng.uniform(.75, 1.2, (k, 1)); f = flare * rng.uniform(.7, 1.3, (k, 1)); b_ = wide / 2; h = .005; rows = []
    for t, c, z in ((-.12, .8, 0), (.45, 1, .55), (.8, .55, .85)): m = p + d * L * t + n * L * f * z * t; rows += [m - x * b_ * c, m + n * h * c, m + x * b_ * c, m - n * h * c]
    P = np.stack(rows + [p + d * L * 1.05 + n * L * f * .7 + x * rng.uniform(-.006, .006, (k, 1))], 1); T = [t for r in (0, 4) for j in range(4) for t in ((r + j, r + (j + 1) % 4, r + 4 + (j + 1) % 4), (r + j, r + 4 + (j + 1) % 4, r + 4 + j))] + [(8 + j, 8 + (j + 1) % 4, 12) for j in range(4)]
    F = np.asarray(T); mid = np.stack([p + d * L * t + n * L * f * z * t for t, z in ((-.12, 0), (.45, .55), (.8, .85), (1.05, .7 / 1.05))], 1); inner = mid[:, F // 4].mean(2); uv = np.stack([np.tile(np.r_[0, .3, .6, .9, 0, .3, .6, .9, 0, .3, .6, .9, .45] * wide, (k, 1)) + rng.uniform(0, .1, (k, 1)), np.r_[[0] * 4, [.5] * 4, [.8] * 4, 1] * L], -1); c = rng.uniform(*tint, (k, 1)) * np.r_[[.75] * 4, [1] * 8, 1.08]; Wt = np.repeat((W_ if w is None else np.broadcast_to(w, W_.shape))[:, None], 13, 1); solid(g, P, F, inner, mat, c, Wt, uv)
def panel(g, s, us, vs, mat, trim=None, off=(.010, .016), hem=lambda x: 0, thick=.005, n=(7, 7), sides=True, w=None, tint=None, bulge=0.0, taper=0.0):
    """a plate or a flap that hangs before a surface; hem(x), x from -1 to 1: how much its lower edge is raised there. Returns it, to put things on"""
    nv, nu = n; X = np.linspace(0, 1, nu); rows, ws = [], []
    for t in np.linspace(0, 1, nv): x = 2 * X - 1; mid = (us[0] + us[1]) / 2; u = mid + (us[1] - us[0]) / 2 * x * (1 - taper * t); v = vs[0] + (vs[1] - vs[0]) * t + t * np.array([hem(q) for q in x]); P, _, q = s.at(u, v, off[0] + (off[1] - off[0]) * t + bulge * (1 - x ** 2) * math.sin(t * math.pi)); rows.append(P); ws.append(q if w is None else np.array([w(q[i], t, x[i]) for i in range(nu)]))
    ws = np.array(ws); R = np.array(rows); c = R.mean((0, 1)); mid = s.a + s.d * np.mean(vs) if isinstance(s, Drum) else V(0, c[1] - .25, s.c[2]) if isinstance(s, Roof) else c * V(.3, 1, .3); cloth(g, R, ws, mat, thick, trim, sides and trim is not None, tint); q = Sheet(R, ws, mid); q.thick = thick; q.eps = (.5 / nu, .5 / nv); return q
def leaf(g, at, tip, out, wide, mat, trim=None, thick=.010, bend=.0, tint=1.0):
    """a big pointed scale with a ridge, from its root to its tip; out: the way its ridge looks"""
    at, tip, out = A(at), A(tip), unit(A(out)); d = tip - at; out = unit(out - unit(d) * (out @ unit(d))); x = np.cross(unit(d), out); T = [0, .22, .48, .74, 1]; w_ = [.62, .95, 1, .66, .02]; rows = []
    for t, k in zip(T, w_): c = at + d * t + out * bend * math.sin(t * math.pi); e = wide / 2 * k; rows.append([c - x * e, c - x * e * .55 + out * thick * .55 * k, c + out * thick * (k + .1), c + x * e * .55 + out * thick * .55 * k, c + x * e, c - out * thick * .35 * k])
    P = np.array(rows).reshape(1, -1, 3); F = lambda js: [t for i in range(4) for j in js for t in ((i * 6 + j, i * 6 + (j + 1) % 6, i * 6 + 6 + (j + 1) % 6), (i * 6 + j, i * 6 + 6 + (j + 1) % 6, i * 6 + 6 + j))]; inner = (at + tip)[None] / 2 + 0; w = np.broadcast_to(g.now, (1, 30, 21)); uv = np.tile([[j * wide / 5, 0] for j in range(6)], (5, 1)) + np.repeat([[0, t * np.linalg.norm(d)] for t in T], 6, 0)
    mids = np.repeat((at + d * A(T)[:, None] + out * (thick * .2 + bend * np.sin(A(T) * math.pi))[:, None])[:, None], 6, 1).reshape(-1, 3)
    for js, m in (((1, 2, 4, 5), mat), ((0, 3), trim or mat)):
        T_ = np.array(F(js)); Q = P[0]; f = np.cross(Q[T_[:, 1]] - Q[T_[:, 0]], Q[T_[:, 2]] - Q[T_[:, 0]]); bad = np.sum(f * (Q[T_].mean(1) - mids[T_].mean(1)), 1) < 0; T_[bad] = T_[bad][:, ::-1]; g.add(Q, uv, T_, m, tint, False, w[0])


# ---- cut from the body

def rims(b, p, *k):
    """gear.edge, with arm holes that have no sharp corner"""
    for ring in p.loops():
        if len(ring) >= 8 and abs(p.at[ring].mean(0)[0]) > .05: p.even(ring, 45)
    return edge(b, p, *k)
def neck_of(b, up=.012): x, y, z = b.at.T; J = b.joints; neck = J[3][1]; c = neck + up - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); return np.where(y > neck + .035, neck - y, c)
def throat(g, b, mat, push=.0035): p = b.cut(neck_of(b), b.at[:, 1] - b.joints[3][1] + .07, .12 - np.abs(b.at[:, 0])); p.relax(6, .5); p.push(push); return g.fit(p, mat)
def arms(b, push, folds=0.0, end=.89, seed=2, relax=8):
    """both sleeves from under the vest to the wrist, bending with the arm"""
    u = limb(b, 'LowerArm')[0]; w = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R'); p = b.cut(w - .12, np.where(w > .5, end - u, .1)); p.relax(relax, .5); p.push(push + (folds * scatter(p.at / [1, .6, .8], seed, .07) if folds else 0)); return outside(b, p, push * .8)
def trousers(b, push, folds=0.0, end=.9, up=.07, relax=10):
    t = limb(b, 'LowerLeg')[0]; leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), end - t, b.joints[0][1] + up - b.at[:, 1]); q.relax(relax, .5); q.push(push + (folds * scatter(q.at / [1, .45, 1], 8, .07) if folds else 0)); return outside(b, q, push * .85)
def quilted(g, b, us, mat, wide=0):
    """what gives a trouser leg something to look at: seams down it, sewn or laid over with a strip"""
    for s, sx in (('L', -1), ('R', 1)):
        a, e = b.joints[B['UpperLeg.' + s]], b.ends[B['UpperLeg.' + s]]; f = Drum(*own_skin(b, 'UpperLeg.' + s, 'Hips', 'LowerLeg.' + s, least=.35), a, e - a, (0, 0, 1), (sx, 0, 0), .10, np.linalg.norm(e - a), far=.17); L = np.linalg.norm(e - a)
        for u in us:
            if wide: ribbon(g, f, [(u, L * .34), (u, L * .97)], wide, .0025, mat, .0085); stitches(g, f, [(u, L * .34), (u, L * .97)], off=.0105)
            else: stitches(g, f, [(u, L * .34), (u, L * .97)], mat, long=.013, gap=.007, thick=.0045, off=.0090)
def spotted(P, k=1.0, tone=0.0):
    """above 0 where the cow is dark: blots that go on from one piece to the next, set where they show"""
    d = -9.0
    for x, y, z, r in ((.075, 1.17, -.09, .110), (-.090, 1.00, -.09, .090), (-.10, 1.20, .13, .085), (.09, 1.00, .15, .080), (.115, .81, -.06, .085), (-.13, .655, -.05, .090), (.07, .66, .15, .080), (-.17, .62, .08, .090), (-.10, .42, -.05, .070), (.17, .42, .05, .070), (-.16, .24, .06, .060), (.12, .22, -.06, .050), (.27, 1.15, .02, .070), (-.24, 1.17, -.02, .060), (-.34, 1.07, .06, .055), (.38, 1.03, .11, .045)): d = np.maximum(d, 1 - np.linalg.norm((P * k - [x, y, z]) * [1, .82, 1], axis=1) / r)
    return d + .22 * scatter(P, 5, .11) + .10 * scatter(P, 6, .045) + tone
def cow(g, p, trim=None):
    """a piece in white with dark blots, their edges cut clean; its marked rows are the trim"""
    k = 1.57 / (1.57 if g.b.man else 1.44); p.slice(spotted(p.at, k)); dark = spotted(p.at, k)[p.quads].mean(1) > 0; own = p.tag[p.quads].min(1) > .5; n0 = g.g
    for m, mat in ((~dark & ~own, COW), (dark & ~own, SPOT), (own, trim or COW)):
        if m.any(): q = Piece(p.at, p.quads[m], p.uv[m], p.W); q.tag = np.zeros(len(p.at)); g.fit(q, mat); g.g -= 1
    g.g += 1; return g
def buckled(g, s, u, v, size=(.036, .030), mat='brass', off=.006, tongue=True):
    p, n, w = s.one(u, v, off); g.hang(w); M = basis(n, np.cross(UP, n)); x, y = size; g.sweep([p + M @ V(a * x / 2, c * y / 2, 0) for a, c in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .0065, mat, side=n, closed=True)
    if tongue: g.box((x * .75, .0045, .0045), p + n * .003, mat, M, .001)
def pouch(g, s, u, v, size, mat='leather', lid='dark_leather', stud='brass', off=.018, lean=0):
    p, n, w = s.one(u, v, off); n = unit(n * [1, 0, 1]); g.hang(on('Hips', .8) + w * .2); M = basis(n, np.cross(UP, n)) @ turn((0, 0, 1), lean); x, y, z = size; g.box((x, y, z), p, mat, M, .008); g.box((x * 1.08, y * .46, z * 1.12), p + M @ V(0, y * .29, z * .02), lid, M, .006); g.rivet(p + M @ V(0, y * .10, z * .58), n, .0055, stud, 7)
def shoulder(b, s):
    """a, d, o: the joint, the way of the arm, and up and outwards from it"""
    sx = -1 if s == 'L' else 1; a, e = b.joints[B['UpperArm.' + s]], b.ends[B['UpperArm.' + s]]; return a, unit(e - a), unit(V(sx, .75, 0)), sx
def knee(g, b, s, size, mat, trim, n=14):
    """a cup that sits on the knee, however thick the leg"""
    f = round_limb(b, 'UpperLeg.' + s, v0=.8); sx = -1 if s == 'L' else 1; p = f.one(4, f.L * .985)[0]; g.hang(W(**{'UpperLeg_' + s: .6, 'LowerLeg_' + s: .4})); return Cap(g, p + V(sx * .004, .004, .016 - size[2]), V(sx * .1, .05, 1), UP, size, mat, trim, n)
def on_arm(s, k): return W(**{'Shoulder_' + s: 1 - k, 'UpperArm_' + s: k})
def lame(g, b, s, t0, t1, r, spread, mat, trim, k, flare=.010, n=(4, 9), up=1.0, thick=.005, dip=0.0):
    """one of the plates over an upper arm: from t0 to t1 metres along it, spread degrees to either side"""
    a, d, o, sx = shoulder(b, s); o = unit(o - d * (o @ d)); z = V(0, 0, 1); z = unit(z - d * (z @ d)); rows = []
    for t in np.linspace(0, 1, n[0]):
        x = np.linspace(-1, 1, n[1]); q = np.radians(x * spread); R = r + flare * t ** 1.5; rows.append([a + d * (t0 + (t1 - t0) * t + dip * t * (1 - abs(y) ** 1.6)) - o * .016 + o * math.cos(c) * R * up + z * math.sin(c) * R * 1.10 for y, c in zip(x, q)])
    W_ = np.broadcast_to(on_arm(s, k), (*np.shape(rows)[:2], 21)); cloth(g, rows, W_, mat, thick, trim, True); q = Sheet(rows, W_, a + d * t0 - o * .03); q.eps = (.04, .1); q.thick = thick; return q


# ---- cowhide

def hide10(b):
    """Somebody's cow, with belt, bell and tail; sewn together by hand"""
    g = Suit(b); J = b.joints; hip, neck = J[0][1], J[3][1]; throat(g, b, 'white_cloth')
    p = trunk(b, hip + .015, neck - .004, .012, relax=30, folds=.0030); T = round_trunk(b, p); rims(b, p, .003, .008, .008, .006); cow(g, p, 'hide')
    cow(g, arms(b, .0075, .0025, .82)); cow(g, trousers(b, .0090, .0030, .84)); S = skirted(b); roof = Roof(b)
    # its shoulders, a pelt with a ragged edge
    m = panel(g, roof, (14, 346), (.062, .180), SPOT, None, (.026, .021), lambda x: -.020 * (1 - abs(x)) + .010 * math.sin(x * 19), .008, (7, 41), False); tufts(g, m, [(.01, .96), (.99, .96)], .058, SHAG, .024, .013, .30, seed=4, off=-.004); tufts(g, m, [(.0, .90), (.0, .1)], .030, SHAG, .018, .014, .2, seed=5, off=-.002); tufts(g, m, [(1, .1), (1, .90)], .030, SHAG, .018, .014, .2, seed=6, off=-.002)
    tufts(g, m, [(.02, .52), (.98, .52)], .050, 'fur#74503B', .024, .022, .25, seed=14, off=.001)
    # seams, one down the back and one at each side
    top_ = neck - .15
    for u in (180, 92, -92): ribbon(g, T, [(u, hip + .075), (u, top_ - (.07 if u != 180 else 0))], .020, .003, 'hide'); stitches(g, T, [(u, hip + .085), (u, top_ - .01 - (.07 if u != 180 else 0))], 'rope', cross=.030, gap=.008, thick=.0045, off=.003, slant=.45)
    # a wheel burnt into its loin
    ring = [(138 + 12.5 * math.cos(a), hip + .150 + .030 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 17)]; ribbon(g, T, ring, .0075, .0016, 'soot', step=.010, closed=True)
    for a in (.26, 1.31, 2.36): ribbon(g, T, [(138 + 12 * k * math.cos(a), hip + .150 + .029 * k * math.sin(a)) for k in (-1, 0, 1)], .0050, .0014, 'soot', step=.012)
    # belt with its fringe, bell, tail
    tufts(g, T, [(0, hip + .040), (360, hip + .040)], .072, COW, .024, .014, .42, seed=7, off=.001); ribbon(g, T, [(0, hip + .055), (180, hip + .064), (360, hip + .055)], .036, .007, 'hide', closed=True); buckled(g, T, 4, hip + .055, (.044, .044), off=.010); stitches(g, T, [(14, hip + .068), (180, hip + .077), (346, hip + .068)], off=.007); pouch(g, T, 62, hip + .032, (.052, .058, .030), 'hide', 'dark_leather')
    ribbon(g, roof, [(u, .088 + .010 * math.cos(math.radians(u))) for u in range(0, 361, 20)], .020, .006, 'hide', .034, closed=True); q, n, _ = roof.one(0, .098, .042); g.hang('Chest'); c = V(0, q[1] - .052, q[2] + .010); g.lathe([(.022, -.008), (.031, .014), (.036, .014), (.034, .010), (.025, -.012), (.021, -.034), (.016, -.044), (0, -.046)][::-1], c, -UP, 20, 'gold'); g.sweep([c + V(-.010, .040, 0), c + V(-.008, .056, 0), c + V(.008, .056, 0), c + V(.010, .040, 0)], ROUND(6), .006, 'gold', side=None); g.ball(c - UP * .014, (.010, .013, .010), 'black', n=8)
    q, n, _ = T.one(180, hip + .040, .004); g.hang('Hips'); way = curve([q - n * .01, q + V(-.004, .002, -.040), q + V(-.016, -.030, -.074), q + V(-.044, -.085, -.080), q + V(-.088, -.125, -.066), q + V(-.130, -.122, -.056)], 4); g.sweep(way, ROUND(8), [.030, .024, .019, .016, .014, .013], COW, side=None); e, d = way[-1], unit(way[-1] - way[-3]); rng = np.random.default_rng(2)
    for i in range(9): o = unit(rng.normal(size=3) * [.5, 1, 1]); g.sweep([e - d * .012, e + d * .024 + o * .015, e + d * .062 + o * .016 - UP * .010, e + d * (.092 + .012 * (i % 3)) + o * .006 - UP * .026], ROUND(5), [.012, .021, .016, .001], SPOT, side=None, tint=.85 + .05 * (i % 4))
    # what is patched: knees and seat; wrapped wrists; hooves with feathers
    g.fit(sleeve(b, 'LowerArm', .36, .90, .0105, 8, .003, .008, (.003, .001)), 'hide', 'hide_trim'); gloves(g, b, 'hide'); boots(g, b, 'plain#2C2522', sole='black')
    for s, sx in (('L', -1), ('R', 1)):
        f = round_limb(b, 'LowerArm.' + s, v0=.2); L = f.L
        for i in range(4): ribbon(g, f, [(a, L * (.45 + .105 * i + .05 * a / 360)) for a in range(0, 361, 45)], .011, .0055, 'rope', .0150, .03)
        k = round_limb(b, 'UpperLeg.' + s, v0=.45); q = panel(g, k, (-52, 48), (k.L * .74, k.L * .985), 'hide', None, (.0120, .0125), lambda x: .012 * abs(x) ** 3, .005, (6, 9), False)
        for way in ([(.05, .06), (.95, .06)], [(.95, .06), (.95, .92)], [(.05, .06), (.05, .92)], [(.05, .90), (.95, .90)]): stitches(g, q, way, 'rope', cross=.016, gap=.004, thick=.004, off=.002)
        c = round_limb(b, 'LowerLeg.' + s, v0=.4, v1=1); [tufts(g, c, [(0, c.L * t), (360, c.L * t)], h, COW, .022, .012, fl, down=c.d, seed=8 + i, off=.007) for i, (t, h, fl) in enumerate(((.80, .070, .45), (.71, .060, .30)))]
        a, z = J[B['Foot.' + s]], J[B['Toe.' + s]]; g.hang('Toe.' + s); d = unit((z - a) * [1, 0, 1]); x = np.cross(UP, d); [g.ball(V(z[0], .026, z[2]) + d * .024 + x * e * .0215, (.0225, .029, .046), 'plain#2C2522', n=12, m=basis(d, x)) for e in (-1, 1)]
    return g

def crown_of(h, y0, top, x, f, r, z, steps=(.0, .30, .55, .75, .90, .975, 1)): return [(y0 + (top - y0) * t, x * math.sqrt(max(1e-4, 1 - t ** 2.4)), f * math.sqrt(max(1e-4, 1 - t ** 2.4)), r * math.sqrt(max(1e-4, 1 - t ** 2.4)), z) for t in steps]
def arch(brow, deep, wide, throat_=None, power=.5):
    """a face's opening: how far round it goes at a height"""
    return lambda y: wide * np.clip((brow - y) / deep, 0, 1) ** power * (1 if throat_ is None else 1 - (1 - throat_[1]) * smooth(brow - deep * 1.2, throat_[0], y))
def cowl(b, g, mat, levels, open_, trim, n=36, warp=None, edge_=.011, tint=1.0, rows=17, stop=0.0):
    """a hood with an opening for the face and a hem along it"""
    h = Skull(b); s = Cowl(b, h, levels, warp); s.yv = lambda y: np.interp(y, s.L[:, 0], np.linspace(0, 1, len(s.L))); brow = next(y for y in np.linspace(levels[-1][0], levels[0][0], 400) if open_(y) > .5); vs = np.unique(np.round(np.r_[np.linspace(0, 1, rows), s.yv(brow - A([-.002, .001, .004, .010, .019]))], 4))
    R = []
    for v in vs: a = float(open_(np.interp(v, np.linspace(0, 1, len(s.L)), s.L[:, 0]))); R.append(s.spot(np.linspace(a, 360 - a, n + 1), np.full(n + 1, v)))
    n0 = len(g.at); shell(g, R, mat, .006, tint, closed=False); up = [r for v, r in zip(vs, R) if v <= s.yv(brow) + 1e-6]; way = [q for q in [r[-1] for r in up] + [r[0] for r in up[::-1]] if q[1] > stop]
    if trim: g.sweep(way, ROUND(7), edge_, trim, side=None)
    for i in range(n0, len(g.at)): g.w[i] = s.hold(g.at[i][:, 1])
    s.brow, s.open = brow, open_; return s
def drape(g, b, mat, trim, r=(.066, .130), off=(.020, .020), hem=lambda x: 0, u=(0, 360), n=(6, 41), up=.0, **k):
    """what of a hood lies on the shoulders; its inner edge stands up round the neck"""
    f = Roof(b); return panel(g, f, u, r, mat, trim, off, hem, .005, n, False, **k)

def hood10(b):
    """its face over yours, an ear tag still in"""
    g = Suit(b); h = Skull(b); g.hang('Head'); e, r, neck, nz = h.eye[1], h.r, b.joints[3][1], b.joints[3][2]; X, D = h.x + .021, h.d + .021; y0, top = e + r * 2.0, h.top + .024
    lv = [(neck - .030, .084, .078, .086, nz + .006), (neck + .012, .078, .070, .080, nz + .010), (h.chin + .016 + .012, h.x + .012, h.d - .004, h.d + .010, h.z - .006), (e - r * 1.5, h.x + .019, h.d + .012, h.d + .020, h.z), *crown_of(h, y0, top, X, D, D, h.z)]
    c = cowl(b, g, COW, lv, arch(e + r * 2.3, .040, 60, (neck - .02, .50)), SPOT, 26, edge_=.014, rows=8, stop=h.chin - .012); ends = [q for q in (c.spot(A([s * float(c.open(h.chin - .012))]), A([float(c.yv(h.chin - .012))]))[0] for s in (-1, 1))]; g.hang('Head')
    for q in ends: g.ball(q + V(0, -.006, .002), (.0125, .0150, .0125), SHAG, n=8)
    # dark over the ears and down the neck, a white blaze between
    for s in (-1, 1): patch = [[c.spot(A([s * (62 + 52 * math.cos(a) * k)]), A([c.yv(e + r * 2.6 + .047 * math.sin(a) * k)]))[0] for a in np.linspace(0, 2 * math.pi, 17)] for k in (1, .7, .4, .02)]; P = np.array(patch); P += unit(P - h.c) * A([.0006, .0045, .006, .007])[:, None, None]; shell(g, P, SPOT, .003)
    q = np.array([[c.spot(A([180 + 34 * math.cos(a) * k]), A([c.yv(e - .035 + .042 * math.sin(a) * k)]))[0] for a in np.linspace(0, 2 * math.pi, 17)] for k in (1, .7, .4, .02)]); q += unit((q - h.c) * [1, .2, 1]) * A([.0006, .0045, .006, .007])[:, None, None]; shell(g, q, SPOT, .003)
    # muzzle, eyes, horns, ears, forelock
    m = V(0, y0 + .018, h.z + D + .012); g.ball(m, (.047, .025, .034), PINK, n=12); g.ball(m + V(0, .014, -.012), (.036, .024, .030), COW, n=12)
    for s in (-1, 1):
        g.ball(m + V(s * .020, .004, .0290), (.0080, .0062, .005), 'plain#5A2F2C', n=8); y = V(s * .040, y0 + .050, h.z + D * .84); g.ball(y, (.0125, .0135, .010), 'black', n=10); g.ball(y + V(-.003, .004, .0085), .0032, 'plain#FFFFFF', n=6); g.ball(y - V(0, .001, .003), (.0165, .0165, .010), 'plain#F6F0E2', n=10); g.sweep([y + V(-s * .017, .014, .001), y + V(0, .0135, .0075), y + V(s * .018, .001, -.004)], ROUND(6), .012, 'plain#D9B9A8', side=None)
        t = V(s * X * .60, top - .024, h.z + .010); g.sweep(curve([t - V(s * .008, .012, 0), t + V(s * .022, .014, 0), t + V(s * .042, .034, .006), t + V(s * .040, .064, .016)], 4), ROUND(8), [.030, .026, .018, .003], 'bone', side=None); g.lathe([(.018, -.004), (.020, .004), (.015, .009)], t, (s, .55, 0), 10, SPOT)
        q = Shape(); wedge(q, .100, .030, .020, (SPOT if s > 0 else COW, PINK, SPOT if s > 0 else COW), .8, 5); out = unit(V(s, -.16, -.06)); z = unit(V(0, -.35, 1)); z = unit(z - out * (z @ out)); M = np.stack([np.cross(out, z), out, z], 1); at = V(s * (X - .010), y0 + .034, h.z - .004); g.put(q, M, at)
        if s > 0: k = at + out * .062 + z * .010 - UP * .024; g.plate([(-.013, -.016), (.013, -.016), (.013, .012), (.005, .020), (-.005, .020), (-.013, .012)], .004, 'plain#F2B81F', basis(V(.45, 0, 1)), k, .001); [g.box((.0030, .013, .001), k + basis(V(.45, 0, 1)) @ V(x, -.004, .0022), 'black', basis(V(.45, 0, 1)), .0002) for x in (-.006, 0, .006)]
    for i in range(7): x = (i - 3) / 3; o = V(x * .030, top - .010 - .006 * abs(x), h.z + .036); g.sweep(curve([o - V(0, .006, .010), o + V(x * .006, .016, .020), o + V(x * .012, .002, .046 - .010 * abs(x)), o + V(x * .016, -.030 + .010 * (i % 2), .052 - .010 * abs(x))], 2), ROUND(5), [.015, .020, .016, .001], 'fur#7A5540', side=None, tint=.85 + .1 * (i % 3))
    m = drape(g, b, COW, None, (.060, .116), (.030, .028), u=(24, 336), n=(4, 27)); tufts(g, m, [(.0, .95), (1, .95)], .042, COW, .028, .023, .30, seed=9, off=-.002); return g


# ---- hard leather

def boiled(b, p):
    """a chest beaten into the leather, and a back"""
    J = b.joints; hip, neck = J[0][1], J[3][1]; t = (p.at[:, 1] - hip) / (neck - hip); x = np.abs(p.at[:, 0]); k = b.k / .0903; n = p.normals()[:, 2]; ahead, back = smooth(.25, .7, n), smooth(-.25, -.7, n); G = lambda v, m, s: np.exp(-((v - m) / s) ** 2)
    f = .013 * G(x, .058 * k, .036) * smooth(.52, .60, t) * smooth(.86, .72, t) - .0045 * G(t, .535, .022) * smooth(.12, .08, x) - .0050 * G(x, 0, .008) * smooth(.86, .76, t) * smooth(.12, .20, t)
    for m in (.24, .345, .45): f = f + .0060 * G(t, m, .036) * G(x, .028, .020)
    q = .0075 * G(x, .062 * k, .034) * G(t, .66, .11) + .0050 * G(x, .040, .020) * smooth(.46, .36, t) * smooth(.10, .18, t) - .0055 * G(x, 0, .011) * smooth(.88, .78, t); p.push(ahead * f + back * q); return p
def rigid(s, a, z, back=False): return lambda q, t, x: on('Hips', 1 - (a + (z - a) * t)) + on('UpperLeg.' + s, a + (z - a) * t)
def hide11(b):
    """a breastplate for those who cannot pay for metal"""
    g = Suit(b); J = b.joints; hip, neck, chest = J[0][1], J[3][1], J[2][1]; H = neck - hip; throat(g, b, LINEN); S = skirted(b)
    g.fit(arms(b, .0075, .0035, relax=5), LINEN); g.fit(trousers(b, .0085, .0025, .52), 'cloth#5B4A36'); quilted(g, b, (-150, 150), 'dark_leather', .012)
    p = boiled(b, trunk(b, hip + .040, neck - .006, .013, relax=70, inside=.98)); T = round_trunk(b, p, v0=hip + .05); rims(b, p, .0045, .010, .012, .016); g.fit(p, 'hide', 'hide_trim')
    # sewn from four parts: yoke, sides, spine
    yoke = lambda u: neck - .095 - .030 * abs(math.cos(math.radians(u))) ** 3
    for way in ([(u, yoke(u)) for u in range(-62, 63, 6)], [(u, neck - .125 + .020 * abs(math.sin(math.radians(u))) * 2) for u in range(118, 243, 6)]): way = [q for q in way if T.there(*q)[0]]; ribbon(g, T, way, .017, .0035, 'hide_trim'); stitches(g, T, [(u, v + .0135) for u, v in way]); stitches(g, T, [(u, v - .0135) for u, v in way])
    for u in (84, -84): ribbon(g, T, [(u, hip + .075), (u, neck - .21)], .040, .0035, 'hide_trim'); stitches(g, T, [(u, hip + .080), (u, neck - .215)], cross=.028, gap=.006, thick=.0045, off=.003, slant=.6)
    ribbon(g, T, [(180, hip + .080), (180, neck - .125)], .024, .0035, 'hide_trim'); stitches(g, T, [(180, hip + .090), (180, neck - .135)], cross=.030, gap=.007, thick=.0050, off=.003, slant=.55)
    for u in (152, 208): stitches(g, T, [(u, hip + .085), (u + (4 if u < 180 else -4), hip + .20), (u + (-6 if u < 180 else 6), neck - .135)], long=.011)
    # what holds front and back together, and the strap of the quiver
    for sx in (-1, 1):
        for v in (hip + .115, hip + .195): ribbon(g, T, [(sx * 58, v), (sx * 118, v)], .018, .0045, 'dark_leather', .004); buckled(g, T, sx * 62, v, (.022, .026), off=.010)
    way = [(22, neck - .070), (8, chest + .13), (-24, chest + .02), (-62, hip + .10), (-100, hip + .085), (-140, hip + .13), (-172, chest + .045), (-204, chest + .16), (-222, neck - .085)]; ribbon(g, T, way, .030, .005, 'leather', .004); stitches(g, T, [(u, v + .010) for u, v in way], off=.009); buckled(g, T, -8, chest + .072, (.036, .036), off=.012)
    # plates before the thighs, at the sides and behind; a hoop over their upper edges
    for s, sx in (('L', -1), ('R', 1)):
        for a, z, deep, off, k in ((116, 176, -.105, (.013, .026), (.08, .22)), (66, 118, -.130, (.016, .026), (.30, .70)), (7, 64, -.140, (.014, .020), (.40, .96))):
            us = (sx * a, sx * z) if sx > 0 else (sx * z, sx * a); q = panel(g, S, us, (hip + .045, hip + deep), 'hide', 'hide_trim', off, lambda x: .022 * abs(x) ** 2.5, .007, (7, 9), True, rigid(s, *k), bulge=.004)
            for v in (.10,): stitches(g, q, [(.17, v), (.17, .74), (.32, .81), (.5, .83), (.68, .81), (.83, .74), (.83, v)], off=.0035)
            ribbon(g, q, [(.5, -.05), (.5, .34)], .022, .0045, 'dark_leather', .0035); buckled(g, q, .5, .24, (.028, .022), off=.010)
    ribbon(g, T, [(0, hip + .052), (180, hip + .060), (360, hip + .052)], .046, .008, 'hide_trim', .003, closed=True); [stitches(g, T, [(0, hip + v), (180, hip + v + .008), (360, hip + v)], off=.011) for v in (.036, .068)]; buckled(g, T, 0, hip + .052, (.054, .050), off=.015); pouch(g, T, 128, hip + .020, (.060, .062, .034), off=.034); pouch(g, T, -52, hip + .022, (.046, .050, .028), off=.030)
    # the shoulder towards the foe is the thick one
    for s, sx in (('L', -1), ('R', 1)):
        a, d, o, _ = shoulder(b, s)
        if s == 'L':
            for i in (2, 1): g.hang(on_arm(s, .6 + .15 * i)); q = lame(g, b, s, .006 + .031 * i, .062 + .034 * i, .066 - .003 * i, 84, 'hide', 'hide_trim', .62 + .16 * i, .012, dip=.012); stitches(g, q, [(.05, .60), (.95, .60)], off=.003); studs(g, q, [(.08, .3), (.92, .3)], .006, 'brass')
            g.hang(on_arm(s, .55)); c = Cap(g, a + d * .006 - o * .026, unit(o + d * .16), V(0, 0, 1), (.070, .086, .088), 'hide', 'hide_trim', 20); stitches(g, c, [(u, .84) for u in range(0, 361, 20)], off=.001); [ribbon(g, c, [(u, .80), (u, .16)], .012, .003, 'hide_trim') for u in (0, 90, 180, 270)]; studs(g, c, [(0, .02)], .013, 'brass', 8)
        else: g.hang(on_arm(s, .55)); c = Cap(g, a + d * .004 - o * .024, unit(o + d * .22), V(0, 0, 1), (.056, .070, .070), 'hide', 'hide_trim', 18); stitches(g, c, [(u, .80) for u in range(0, 361, 20)], off=.001)
        f = round_limb(b, 'LowerArm.' + s, v0=.15); L = f.L; q = panel(g, f, (-138, 138), (L * .26, L * .90), 'hide', 'hide_trim', (.013, .0105), lambda x: 0, .006, (7, 13)); stitches(g, q, [(.16, .12), (.16, .90)]); stitches(g, q, [(.84, .12), (.84, .90)])
        [ribbon(g, f, [(u, L * v) for u in range(0, 361, 30)], .015, .004, 'dark_leather', .0165, closed=True) for v in (.42, .72)]; [buckled(g, f, 60, L * v, (.020, .022), off=.0225) for v in (.42, .72)]
        c = knee(g, b, s, (.050, .058, .044), 'hide', 'hide_trim'); stitches(g, c, [(u, .74) for u in range(0, 361, 24)], off=.001)
        f = round_limb(b, 'LowerLeg.' + s, v0=.05); L = f.L; q = panel(g, f, (-112, 112), (L * .20, L * .85), 'hide', 'hide_trim', (.015, .013), lambda x: 0, .007, (9, 13), bulge=.002); ribbon(g, q, [(.5, .08), (.5, .92)], .016, .004, 'hide_trim', .003); stitches(g, q, [(.24, .08), (.24, .92)], off=.003); stitches(g, q, [(.76, .08), (.76, .92)], off=.003)
        [ribbon(g, f, [(u, L * v) for u in range(0, 361, 30)], .016, .004, 'dark_leather', .0185, closed=True) for v in (.34, .68)]; [buckled(g, f, 78, L * v, (.022, .024), off=.0245) for v in (.34, .68)]
    g.fit(sleeve(b, 'LowerLeg', .42, .93, .0105, 12, .003, .008), 'leather', 'dark_leather'); gloves(g, b, 'leather'); boots(g, b, 'leather'); return g
def hood11(b):
    """a cowl that ends in a point behind, as foresters have them"""
    g = Suit(b); h = Skull(b); e, r, neck, nz = h.eye[1], h.r, b.joints[3][1], b.joints[3][2]; X, D = h.x + .026, h.d + .026; y0, top = e + r * 2.2, h.top + .026
    def warp(P, u, v): t = smooth(y0 - .02, top, P[:, 1]) ** 1.5; back = np.clip(-np.cos(np.radians(u)), 0, 1); P = P + np.stack([0 * t, .012 * t, -.085 * t], 1); w = smooth(neck, e, P[:, 1]) * (1 - t); return P + np.stack([.004 * np.sin(np.radians(u) * 3 + P[:, 1] * 60) * w, 0 * t, -.016 * back * w], 1)
    lv = [(neck - .042, .094, .088, .096, nz + .006), (neck + .004, .084, .076, .086, nz + .008), (h.chin + .010, h.x + .018, h.d + .000, h.d + .014, h.z - .008), (e - r * 1.5, h.x + .024, h.d + .018, h.d + .024, h.z - .002), *crown_of(h, y0, top, X, D + .010, D, h.z)]
    c = cowl(b, g, 'hide', lv, arch(e + r * 3.5, .060, 64, (neck - .02, .40)), 'hide_trim', warp=warp, edge_=.017, rows=13, stop=neck - .012)
    seam = [(180, v) for v in np.linspace(.05, 1, 12)]; ribbon(g, c, seam, .015, .0035, 'hide_trim'); stitches(g, c, seam[:-1], cross=.026, gap=.007, thick=.0045, off=.003, slant=.4); front = [(0, v) for v in np.linspace(float(c.yv(c.brow)) + .05, .98, 8)]; stitches(g, c, front, cross=.018, gap=.007, thick=.004)
    for s in (-1, 1): stitches(g, c, [(s * (12 + float(c.open(y))), float(c.yv(y))) for y in np.linspace(c.brow - .004, neck + .004, 14)], off=.001)
    m = drape(g, b, 'hide', 'hide_trim', (.066, .146), (.030, .022), lambda x: .020 * math.cos(x * math.pi) ** 1 , n=(7, 41)); stitches(g, m, [(0, .70), (1, .70)], off=.003); q, n, w = m.one(.0, .30, .004); g.hang('Chest'); g.lathe([(.013, -.003), (.015, .002), (.010, .005), (0, .006)], q, n, 12, 'brass'); return g


# ---- studded leather

GAMB = 'cloth#8C7146'
def hide12(b):
    """bands of leather, a stud every inch"""
    g = Suit(b); J = b.joints; hip, neck, chest = J[0][1], J[3][1], J[2][1]; S = skirted(b); throat(g, b, GAMB)
    g.fit(arms(b, .0085, .0015), 'mail'); g.fit(trousers(b, .0085, .0025, .45), 'cloth#5F4A2E'); quilted(g, b, (50, 95, 140, 185, 230), 'cloth#84693F')
    p = trunk(b, hip + .030, neck - .006, .011, relax=50); T = round_trunk(b, p); rims(b, p, .004, .010, .010, .012); g.fit(p, 'hide', 'hide_trim')
    for i in range(9):
        v = hip + .100 + i * .0405 * (neck - hip) / .507; high = lambda u: v + .010 * math.cos(math.radians(u)) ** 2; U = [(u, high(u)) for u in range(0, 361, 6)]; there = T.there([q[0] for q in U], [q[1] for q in U]) & (np.abs(T.at([q[0] for q in U], [q[1] for q in U])[0][:, 0]) < abs(J[B['UpperArm.R']][0]) * .86); whole = there.all()
        runs = [U] if whole else [[q for q, ok in zip(U, there) if ok and lo <= q[0] <= hi_] for lo, hi_ in ((0, 90), (90, 270), (270, 360))]
        for run in runs:
            if len(run) < 3: continue
            ribbon(g, T, run, .032, .0045, 'hide', closed=whole, tint=(1.0, .84)[i % 2]); X = along(T, run, .031); X = X[:-1] + (X[1:] - X[:-1]) * .5 * (i % 2) if whole else X; studs_off(g, T, X, .0080)
    # closed ahead with three straps
    ribbon(g, T, [(0, hip + .080), (0, neck - .040)], .036, .0050, 'dark_leather', .0035); [(ribbon(g, T, [(-17, v), (17, v)], .018, .0045, 'leather', .0085), buckled(g, T, -5, v, (.024, .026), 'steel', .0145)) for v in (hip + .135, chest + .045, chest + .135, chest + .225)]
    # skirt: mail, then leather in six flaps
    for s, sx in (('L', -1), ('R', 1)):
        us = lambda a, z: (sx * a, sx * z) if sx > 0 else (sx * z, sx * a)
        panel(g, S, us(3, 84), (hip + .03, hip - .185), 'mail', None, (.008, .014), n=(7, 6), sides=False, thick=.004); panel(g, S, us(80, 178), (hip + .03, hip - .125), 'mail', None, (.008, .017), n=(5, 7), sides=False, thick=.004, w=rigid(s, .1, .34))
        for a, z, deep, off, k in ((122, 177, -.100, (.013, .027), (.08, .24)), (66, 119, -.140, (.014, .025), (.28, .68)), (8, 63, -.155, (.013, .021), None)):
            q = panel(g, S, us(a, z), (hip + .045, hip + deep), 'hide', 'dark_leather', off, lambda x: 0, .006, (8, 8), True, rigid(s, *k) if k else None); studs(g, q, [((i + .5 + .0 * j) / 4, .22 + .20 * j) for i in range(4) for j in range(4)], .0076, 'hide_trim', 7); studs(g, q, [(x, .945) for x in np.linspace(.07, .93, 6)], .0052, 'steel', 6)
    for v, w_, t in ((.066, .038, 0), (.040, .028, .010)): ribbon(g, T, [(u, hip + v - t * math.sin(math.radians(u))) for u in range(0, 361, 20)], w_, .008, 'dark_leather', .006 if t else .003, closed=True); buckled(g, T, 0 if not t else 14, hip + v, (.044, w_ + .010), 'steel', .017 if t else .013)
    studs(g, T, [(u, hip + .066) for u in range(20, 345, 16)], .0062, 'hide_trim', 7); pouch(g, T, 74, hip + .010, (.054, .060, .032), off=.034, stud='steel'); pouch(g, T, 108, hip + .012, (.046, .052, .030), off=.036, stud='steel'); pouch(g, T, -88, hip + .008, (.070, .064, .034), off=.036, stud='steel')
    for s, sx in (('L', -1), ('R', 1)):
        a, d, o, _ = shoulder(b, s)
        for i in (2, 1): q = lame(g, b, s, .004 + .029 * i, .058 + .032 * i, .064 + .001 * i, 82, 'hide', 'dark_leather', .55 + .17 * i, .012); studs(g, q, [(x, .52) for x in np.linspace(.08, .92, 9)], .0072, 'hide_trim', 7)
        g.hang(on_arm(s, .5)); c = Cap(g, a + d * .002 - o * .030, unit(o + d * .10), V(0, 0, 1), (.076, .088, .090), 'hide', 'dark_leather', 20); [studs(g, c, [(360 * i / n + sh_, f) for i in range(n)], .0076, 'hide_trim', 7) for f, n, sh_ in ((.80, 14, 0), (.50, 9, 10))]; studs(g, c, [(45, .02)], .017, 'hide_trim', 4, 1.0)
        f = round_limb(b, 'LowerArm.' + s, v0=.12); L = f.L; q = panel(g, f, (-150, 150), (L * .24, L * .92), 'hide', 'dark_leather', (.015, .012), lambda x: 0, .006, (6, 13)); studs(g, q, [((i + .5) / 7, .22 + .28 * j) for i in range(7) for j in range(3)], .0068, 'hide_trim', 6); ribbon(g, f, [(u, L * .58) for u in range(0, 361, 30)], .014, .004, 'dark_leather', .0185, closed=True)
        c = knee(g, b, s, (.050, .058, .044), 'hide', 'dark_leather'); studs(g, c, [(i * 45, .62) for i in range(8)], .0062, 'hide_trim', 6); studs(g, c, [(0, .02)], .011, 'hide_trim', 4, 1.0)
        f = round_limb(b, 'LowerLeg.' + s, v0=.05); L = f.L; q = panel(g, f, (-178, 178), (L * .22, L * .42), 'hide', 'dark_leather', (.022, .016), lambda x: .012 * abs(x), .006, (5, 19), False); studs(g, q, [((i + .5) / 11, .45) for i in range(11)], .0072, 'hide_trim', 7); [ribbon(g, f, [(u, L * v) for u in range(0, 361, 30)], .015, .004, 'dark_leather', .0125, closed=True) for v in (.58, .80)]; [buckled(g, f, 82, L * v, (.020, .022), 'steel', .0185) for v in (.58, .80)]
    g.fit(sleeve(b, 'LowerLeg', .30, .94, .0115, 12, .003, .008), 'dark_leather', 'dark_leather'); gloves(g, b, 'dark_leather'); boots(g, b, 'dark_leather'); return g
def studs_off(g, s, U, r, off=.0045, mat='hide_trim'):
    n0 = len(g.at); studs(g, s, U, r, mat, 7); p, n, _ = s.at(U[:, 0], U[:, 1]); g.at[n0] = g.at[n0] + np.repeat(n[s.there(U[:, 0], U[:, 1])], 15, 0) * off
def hood12(b):
    """a coif with ribs of studs, a guard for the neck and flaps for the ears"""
    g = Suit(b); h = Skull(b); g.hang('Head'); e, r, neck, nz = h.eye[1], h.r, b.joints[3][1], b.joints[3][2]; X, D = h.x + .017, h.d + .017; y0, top = e + r * 2.0, h.top + .018
    lv = [(neck + .004, .080, .080, .090, nz + .012), (h.chin + .010, h.x + .013, h.d - .002, h.d + .020, h.z - .008), (e - r * 4, h.x + .013, h.d + .004, h.d + .018, h.z - .004), (e - r * 1.2, h.x + .015, h.d + .013, h.d + .017, h.z), *crown_of(h, y0, top, X, D, D, h.z)]
    c = cowl(b, g, 'hide', lv, arch(e + r * 2.2, .022, 66, (neck, .62)), 'dark_leather', edge_=.011, n=30, rows=12); v0 = float(c.yv(y0 + .004)); g.hang('Head')
    ribbon(g, c, [(u, v0) for u in range(0, 361, 15)], .024, .005, 'hide_trim', .001, closed=True); studs_off(g, c, A([(u, v0) for u in range(0, 360, 24)]), .0062, .006, 'dark_leather')
    for u in (0, 60, 120, 180, 240, 300): way = [(u, v) for v in np.linspace(v0 + .04, .985, 8)]; ribbon(g, c, way, (.019, .010), .0042, 'dark_leather'); U = along(c, way, .021)[:-1]; studs_off(g, c, U, .0072, .004)
    studs(g, c, [(0, 1)], .001, 'hide_trim'); g.lathe([(.022, -.004), (.021, .004), (.012, .010), (.007, .022), (0, .034)], V(0, top - .001, h.z), UP, 10, 'hide_trim')
    for u0 in (88, 200): U = [(u, float(c.yv(y))) for y in (e - r * 1.4, e - r * 4.2) for u in np.linspace(u0, u0 + 72, 5)]; studs_off(g, c, A(U), .0070, .001)
    for s in (-1, 1): p = c.one(s * 78, float(c.yv(e - r * 4.6)), .002)[0]; g.lathe([(.013, -.002), (.0145, .002), (.008, .005), (0, .006)], p, (s, 0, .2), 10, 'hide_trim')
    m = Sheet([[V(math.sin(a) * (h.x + .016 + .022 * t), h.chin + .020 - .070 * t, h.z - .008 + math.cos(a) * (h.d + .020 + .020 * t)) for a in np.radians(np.linspace(104, 256, 15))] for t in np.linspace(0, 1, 5)], np.array([[on('Head', 1 - .8 * t) + on('Neck', .5 * t) + on('Chest', .3 * t)] * 15 for t in np.linspace(0, 1, 5)]), h.c); cloth(g, m.G, m.g, 'hide', .006, 'dark_leather', True); studs(g, m, [(x, .45) for x in np.linspace(.08, .92, 9)], .0072, 'hide_trim', 7); return g


# ---- green dragonhide

def hide13(b):
    """a dragon's back over yours, its belly over yours, and more of it down the arms and legs"""
    g = Suit(b); J = b.joints; hip, neck, chest = J[0][1], J[3][1], J[2][1]; H = neck - hip; S = skirted(b); throat(g, b, 'dark_leather', .005)
    g.fit(arms(b, .0070, .0015), 'dark_leather'); g.fit(trousers(b, .0080, .0020, .55), 'leather')
    p = trunk(b, hip + .030, neck - .006, .011, relax=50); T = round_trunk(b, p); rims(b, p, .004, .010, .010, .014); g.fit(p, 'hide', 'hide_trim', .62)
    belly = lambda v: 27 - 9 * smooth(chest + .02, hip + .05, v); scales(g, T, (30, 330), (neck - .050, hip + .070), 360 / 30, .0260, 'hide', .0070, .0035, skip=lambda u, v: (u < belly(v) + 4) | (u > 356 - belly(v)) | (np.abs(u - 180) < 7))
    for i in range(11):
        v = neck - .052 - i * .0335 * H / .507
        if v < hip + .085: break
        w_ = float(belly(v)) + 2; q = panel(g, T, (-w_, w_), (v + .012, v - .031), 'hide_trim', None, (.0045, .0110), lambda x: .008 * abs(x) ** 2, .005, (4, 9), False, bulge=.002, tint=np.outer([.70, .92, 1.0, 1.06], np.ones(9)))
    for i in range(12):
        v = neck - .070 - i * .0300 * H / .507
        if v < hip + .08: break
        q, n, w = T.one(180, v, .004); g.hang(w); leaf(g, q + UP * .014, q - UP * .030 + n * .009, n, .036, 'hide', 'hide_trim', .013)
    # skirt: a pointed flap for each thigh, and the ends of a tail coat
    for s, sx in (('L', -1), ('R', 1)):
        us = lambda a, z: (sx * a, sx * z) if sx > 0 else (sx * z, sx * a)
        for a, z, deep, off, k, point in ((116, 177, -.120, (.013, .030), (.06, .20), .045), (64, 122, -.115, (.016, .026), (.28, .66), .040), (6, 68, -.175, (.014, .021), None, .060)):
            q = panel(g, S, us(a, z), (hip + .045, hip + deep), 'hide', 'hide_trim', off, lambda x: point * abs(x) ** 1.2, .006, (6, 7), True, rigid(s, *k) if k else None, tint=np.full((6, 7), .72)); scales(g, q, (.15, .87), (.16, .70), .165, .145, 'hide', .0060, .003, down=1, seed=5)
    ribbon(g, T, [(u, hip + .062) for u in range(0, 361, 20)], .040, .008, 'dark_leather', .004, closed=True); [ribbon(g, T, [(u, hip + v) for u in range(0, 361, 20)], .006, .003, 'hide_trim', .012, closed=True) for v in (.048, .076)]; q, n, w = T.one(0, hip + .062, .016); g.hang(w); g.lathe([(.030, -.006), (.031, .002), (.025, .006), (.021, .003), (0, .003)], q, n, 18, 'gold'); g.ball(q + n * .003, (.015, .019, .009), 'plain#3F8F35', n=10); pouch(g, T, 112, hip + .018, (.052, .058, .030), off=.036)
    for s, sx in (('L', -1), ('R', 1)):
        a, d, o, _ = shoulder(b, s)
        q = lame(g, b, s, .034, .102, .060, 84, 'hide', 'hide_trim', .85, .012, dip=.014); scales(g, q, (.12, .88), (.12, .55), .11, .30, 'hide', .006, .003, down=1, seed=8)
        g.hang(on_arm(s, .5)); c = Cap(g, a + d * .006 - o * .028, unit(o + d * .12), V(0, 0, 1), (.072, .086, .084), 'hide', 'hide_trim', 18); scales(g, c, (0, 335), (.22, .82), 360 / 13, .20, 'hide', .0075, .004, down=1, seed=9)
        # fins off the shoulder: the longest behind
        for zz, L, up, k in ((.046, .085, .30, 0), (.004, .112, .42, 0), (-.042, .125, .34, 0)): r0 = a + o * .030 + V(0, 0, zz) + d * .004; dr = unit(V(sx * 1.0, up, -.30 + zz * 2)); leaf(g, r0, r0 + dr * L, unit(V(-sx * .35, 1, .15)), .052, 'hide', 'hide_trim', .014, .010)
        f = round_limb(b, 'LowerArm.' + s, v0=.10); L = f.L; q = panel(g, f, (-140, 140), (L * .24, L * .92), 'hide', 'hide_trim', (.012, .0095), lambda x: 0, .005, (5, 10), tint=np.full((5, 10), .7)); scales(g, q, (.13, .90), (.12, .78), .112, .140, 'hide', .0055, .003, down=1, seed=11)
        [ribbon(g, f, [(u, L * v) for u in range(134, 227, 23)], .014, .004, 'hide_trim', .0085) for v in (.38, .72)]; g.hang('LowerArm.' + s)
        for i, t in enumerate((.36, .54, .72)): r0, n, _ = f.one(118, L * t, .010); leaf(g, r0, r0 + n * (.052 - .008 * i) - f.d * .040, unit(np.cross(n, f.d)), .030, 'hide_trim', None, .010)
        f = Drum(*own_skin(b, 'UpperLeg.' + s, 'Hips', 'LowerLeg.' + s, least=.35), J[B['UpperLeg.' + s]], b.ends[B['UpperLeg.' + s]] - J[B['UpperLeg.' + s]], (0, 0, 1), (sx, 0, 0), .10, .375 * b.k / .0903, far=.17); L = np.linalg.norm(b.ends[B['UpperLeg.' + s]] - J[B['UpperLeg.' + s]])
        q = panel(g, f, (-42, 128), (L * .34, L * .93), 'hide', 'hide_trim', (.0125, .0125), lambda x: .016 * x, .005, (7, 8), tint=np.full((7, 8), .7)); scales(g, q, (.13, .90), (.08, .84), .130, .100, 'hide', .0062, .003, down=1, seed=12); [ribbon(g, f, [(u, L * v) for u in range(124, 322, 22)], .015, .004, 'dark_leather', .0085) for v in (.52, .78)]
        c = knee(g, b, s, (.050, .058, .046), 'hide', 'hide_trim'); e = c.one(0, 0)[0]; leaf(g, e + V(0, -.044, -.012), e + V(sx * .004, .066, .012), V(sx * .1, 0, 1), .046, 'hide_trim', None, .014)
        f = round_limb(b, 'LowerLeg.' + s, v0=.04); L = f.L; q = panel(g, f, (-120, 120), (L * .22, L * .88), 'hide', 'hide_trim', (.015, .013), lambda x: 0, .006, (6, 10), tint=np.full((6, 10), .7)); scales(g, q, (.13, .90), (.09, .82), .124, .112, 'hide', .0062, .003, down=1, seed=13, skip=lambda u, v: np.abs(u - .5) < .07)
        for i in range(6): r0, n, w = q.one(.5, .10 + .145 * i, .003); g.hang(w); leaf(g, r0 - f.d * .014, r0 + f.d * .036 + n * .008, n, .036, 'hide_trim', None, .012)
        z = J[B['Toe.' + s]]; g.hang('Toe.' + s); dd = unit((z - J[B['Foot.' + s]]) * [1, 0, 1]); x = np.cross(UP, dd)
        [leaf(g, V(z[0], .078 - .017 * i, z[2]) + dd * (-.060 + .034 * i), V(z[0], .062 - .015 * i, z[2]) + dd * (-.010 + .034 * i), UP + dd * .4, .056, 'hide', 'hide_trim', .014) for i in (2, 1, 0)]
        for i in (-1, 0, 1): r0 = V(z[0], .030 - .004 * abs(i), z[2]) + dd * (.050 - .010 * abs(i)) + x * i * .021; g.sweep(curve([r0 - dd * .016, r0 + dd * .010 + UP * .004, r0 + dd * .030 - UP * .012], 3), ROUND(7), [.020, .017, .002], 'bone', side=None)
    g.fit(sleeve(b, 'LowerLeg', .42, .94, .0118, 12, .003, .008), 'dark_leather', 'dark_leather'); gloves(g, b, 'dark_leather'); boots(g, b, 'dark_leather'); return g
def hood13(b):
    """the brow, the horns and the crest of whoever gave the hide"""
    g = Suit(b); h = Skull(b); g.hang('Head'); e, r, neck, nz = h.eye[1], h.r, b.joints[3][1], b.joints[3][2]; X, D = h.x + .020, h.d + .020; y0, top = e + r * 2.0, h.top + .020
    lv = [(neck - .036, .090, .084, .094, nz + .004), (neck + .006, .082, .074, .086, nz + .006), (h.chin + .012, h.x + .013, h.d - .002, h.d + .012, h.z - .008), (e - r * 1.5, h.x + .018, h.d + .014, h.d + .019, h.z), *crown_of(h, y0, top, X, D + .004, D, h.z)]
    c = cowl(b, g, 'hide', lv, arch(e + r * 2.3, .034, 60, (neck - .02, .45)), 'hide_trim', 28, edge_=.013, tint=.72, rows=9, stop=neck - .010); Y = lambda y: float(c.yv(y)); g.hang('Head')
    ys = np.linspace(e + r * 6.0, neck + .026, 7); step = Y(ys[1]) - Y(ys[2])
    for i, y in enumerate([None, *ys]):
        a = 36 if y is None else max(48, float(c.open(y)) + 13); dv = .085 if y is None else Y(y) - Y(y - (ys[0] - ys[1])); at = .955 if y is None else Y(y); du = 24 if y is not None else 40; scales(g, c, (a + (du / 2 if i % 2 else 0), 360 - a), (at, at), du, dv, 'hide', .0062, .003, seed=20 + i)
    # the brow: a wedge that shades the eyes, with ridges over them
    m = V(0, y0 + .020, h.z + D + .004); leaf(g, m + V(0, .040, -.034), m + V(0, -.020, .030), V(0, .8, .6), .054, 'hide', 'hide_trim', .016)
    for s in (-1, 1):
        leaf(g, m + V(s * .014, .002, .004), m + V(s * (h.x + .016), .030, -.070), unit(V(s * .4, .7, .6)), .030, 'hide_trim', None, .013, .006); p = V(s * X * .70, y0 + .058, h.z + .004); g.sweep(curve([p - V(s * .012, .010, -.012), p + V(s * .014, .016, -.020), p + V(s * .024, .032, -.062), p + V(s * .022, .058, -.098)], 4), ROUND(8), [.028, .024, .016, .002], 'bone', side=None); g.lathe([(.017, -.004), (.019, .003), (.014, .008)], p + V(s * .002, .004, -.004), (s * .8, .7, -.6), 10, 'hide_trim')
    for i, v in enumerate(np.linspace(0, 1, 6)): q = math.radians(62 + 92 * v); p = V(0, y0 + (top - y0) * math.sin(q), h.z + D * math.cos(q)); o = unit(V(0, math.sin(q), math.cos(q))); L = (.026, .034, .036, .032, .026, .020)[i]; leaf(g, p - o * .006, p + o * L + V(0, 0, -.020), V(1, 0, 0), .030, 'hide_trim', None, .010); leaf(g, p - o * .006, p + o * L + V(0, 0, -.020), V(-1, 0, 0), .030, 'hide_trim', None, .010)
    m = drape(g, b, 'hide', 'hide_trim', (.066, .140), (.028, .022), lambda x: .012 * math.cos(x * math.pi * 7), n=(4, 43), tint=np.full((4, 43), .72)); scales(g, m, (.02, .98), (.24, .62), .040, .26, 'hide', .006, .003, down=1, seed=30); return g


# ---- bows: along y, the archer's side towards -z; how far up and back each one's string is tied

TIE = {10: (.385, -.100), 11: (.500, -.092), 12: (.430, -.118), 13: (.500, -.122)}
def longwood(s, way, size, mat, n=6, prof=None):
    out = []
    for sy in (-1, 1): w = curve([V(*p) * V(1, sy, 1) for p in way], n); s.sweep(w, SQUARE(.45) if prof is None else prof, size, mat, side=(1, 0, 0)); out.append(w)
    return out
def wrap(s, w, f, long, size, mat): i = f * (len(w) - 1); q = w[int(i)] + (w[min(int(i) + 1, len(w) - 1)] - w[int(i)]) * (i % 1); d = unit(w[min(int(i) + 1, len(w) - 1)] - w[int(i)]); s.sweep([q - d * long / 2, q + d * long / 2], SQUARE(.45), [size], mat, side=(1, 0, 0)); return q, d
def bow_of(k, string=True):
    s = Shape(); up, z = TIE[k]
    if k == 10:                      # a branch and a strip of the same cow
        s.sweep([(0, -.062, 0), (0, 0, .003), (0, .062, 0)], ROUND(10), [(.028, .032), (.030, .035), (.028, .032)], COW, side=(1, 0, 0)); s.ball((.0125, .016, .004), (.005, .017, .012), SPOT, n=8); s.ball((-.0125, -.024, .002), (.005, .013, .011), SPOT, n=8)
        for w in longwood(s, [(0, .055, 0), (.003, .16, -.008), (-.003, .28, -.044), (0, .405, -.106)], [(.022, .026), (.021, .023), (.017, .018), (.013, .013)], 'light_wood', prof=ROUND(8)):
            sy = np.sign(w[-1][1]); wrap(s, w, .52, .026, (.025, .024), 'hide'); s.lathe([(.017, -.007), (.019, 0), (.017, .007)], (0, sy * .064, 0), UP, 10, 'rope'); p = w[-3]; s.sweep([p, p + V(.014, sy * .012, .016), p + V(.020, sy * .026, .022)], ROUND(6), [.010, .007, .005], 'wood', side=None)
            for i in range(5): a = i * 1.26; s.sweep([w[-1], w[-1] + V(math.cos(a) * .012, -.018, math.sin(a) * .012), w[-1] + V(math.cos(a) * .010, -.048, math.sin(a) * .010)], ROUND(4), [.008, .013, .001], SPOT, side=None)
    elif k == 11:                    # as tall as its archer allows, straight, bound in leather
        s.sweep([(0, -.066, 0), (0, 0, .003), (0, .066, 0)], ROUND(10), [(.025, .030), (.027, .033), (.025, .030)], 'hide', side=(1, 0, 0)); s.sweep([V(math.cos(q * 22) * .0140, -.062 + .124 * q, .002 + math.sin(q * 22) * .0168) for q in np.linspace(0, 1, 30)], ROUND(4), .0035, THREAD, side=None)
        for w in longwood(s, [(0, .06, 0), (0, .20, -.008), (0, .36, -.040), (0, .47, -.080), (0, .515, -.098)], [(.024, .030), (.023, .027), (.019, .021), (.014, .015), (.012, .012)], 'wood', prof=ROUND(8)):
            sy = np.sign(w[-1][1]); [wrap(s, w, f, .020, sz, 'hide_trim') for f, sz in ((.16, (.030, .036)), (.40, (.027, .031)), (.64, (.023, .024)))]; s.sweep(curve([w[-4], w[-2], w[-1] + V(0, sy * .014, .010), w[-1] + V(0, sy * .030, .026)], 3), ROUND(7), [.017, .017, .013, .003], 'bone', side=None)
    elif k == 12:                    # bent back at its ends, steel at every joint
        s.sweep([(0, -.060, 0), (0, 0, .004), (0, .060, 0)], ROUND(10), [(.024, .031), (.026, .035), (.024, .031)], 'dark_leather', side=(1, 0, 0)); [s.lathe([(.0145, -.002), (.0160, 0), (.0145, .002)], (0, y, .003), UP, 10, 'hide') for y in (-.036, -.012, .012, .036)]
        for w in longwood(s, [(0, .055, 0), (0, .150, .020), (0, .270, -.022), (0, .375, -.092), (0, .430, -.114), (0, .490, -.082), (0, .515, -.052)], [(.026, .034), (.034, .022), (.032, .019), (.026, .016), (.020, .016), (.014, .014), (.006, .008)], 'dark_wood'):
            sy = np.sign(w[-1][1]); s.lathe([(.018, -.010), (.021, -.004), (.021, .004), (.018, .010)], (0, sy * .066, .003), UP, 10, 'hide_trim')
            for f in (.20, .36, .52): q, d = wrap(s, w, f, .022, (.041, .027), 'hide_trim'); [s.rivet(q + np.cross(d, V(1, 0, 0)) * e * .0125 , np.cross(d, V(1, 0, 0)) * e, .0058, 'steel', 6) for e in (-1, 1)]
            wrap(s, w, .69, .016, (.027, .022), 'steel'); s.sweep([w[-5], w[-3], w[-1]], SQUARE(.4), [(.019, .017), (.015, .014), (.005, .006)], 'hide_trim', side=(1, 0, 0))
    else:                            # two ribs of a dragon in its own hide
        s.sweep([(0, -.060, 0), (0, 0, .004), (0, .060, 0)], ROUND(10), [(.025, .032), (.027, .036), (.025, .032)], 'dark_leather', side=(1, 0, 0)); s.sweep([V(math.cos(q * 25) * .0142, -.056 + .112 * q, .003 + math.sin(q * 25) * .0180) for q in np.linspace(0, 1, 30)], ROUND(4), .0040, 'hide_trim', side=None)
        for w in longwood(s, [(0, .055, 0), (0, .135, .034), (0, .255, .012), (0, .390, -.068), (0, .500, -.116), (0, .555, -.092), (0, .575, -.050)], [(.030, .036), (.040, .024), (.036, .022), (.028, .019), (.020, .017), (.015, .014), (.003, .003)], 'bone', 5):
            sy = np.sign(w[-1][1]); s.lathe([(.020, -.010), (.0235, -.004), (.0235, .004), (.020, .010)], (0, sy * .064, .003), UP, 12, 'gold'); s.sweep(w[4:18], SQUARE(.45), [(.0445, .029), (.042, .029), (.039, .029), (.035, .0275), (.030, .025)], 'hide', side=(1, 0, 0), tint=.75)
            for j in range(5, 17, 2): d = unit(w[j + 1] - w[j]); o = np.cross(d, V(1, 0, 0)) * -1; o *= np.sign(o[2] + 1e-9); f = 1 - (j - 5) / 34; s.sweep([w[j] + o * .012 * f + d * .0, w[j] + o * .019 * f + d * .014, w[j] + o * .016 * f + d * .034], SQUARE(.8), [(.036 * f, .006), (.030 * f, .006), (.003, .003)], 'hide', side=(1, 0, 0), tint=.95 + .1 * (j % 4 == 1))
            for j in (8, 12): q = w[j]; s.sweep([q + V(0, 0, .006), q + V(0, sy * .012, .032), q + V(0, sy * .034, .046)], ROUND(6), [.016, .011, .001], 'hide_trim', side=None)
            wrap(s, w, .72, .014, (.030, .025), 'gold')
    if string: [s.tube((0, sy * up, z), (0, 0, z), .0035, 'string', n=5) for sy in (-1, 1)]
    return s
def in_hand(k): return lambda b: held(Suit(b), b, bow_of(k), 'L')
def on_back(k):
    def make(b): g = Suit(b); z = back_at(b); carried(g, b, bow_of(k), z + V(0, .01, -.064), 32, 90); return carried(g, b, quiver(b), z + V(.045, .040, -.080), -24)
    return make
def held(g, b, shape, side='R'):
    at, y, z = grip(b, side); z = unit(z - y * (z @ y)); g.hang('Hand.' + side); return g.put(shape, np.stack([np.cross(y, z), y, z], 1), at)
def bent(k):
    """with an arrow on it: gear.drawn with this bow's own tips"""
    def make(b):
        g = Suit(b); held(g, b, bow_of(k, False), 'L'); at, y, z = grip(b, 'L'); z = unit(z - y * (z @ y)); m = np.stack([np.cross(y, z), y, z], 1); R = grip(b, 'R')[0]; ends = [at + m @ V(0, sy * TIE[k][0], TIE[k][1]) for sy in (-1, 1)]; to = at + y * .016 + z * .05
        def between(a, c, thick, mat):
            n0 = len(g.at); g.hang('Hand.L'); g.tube(a, c, thick, mat, n=5)
            for i in range(n0, len(g.at)): t = np.clip((g.at[i] - a) @ (c - a) / ((c - a) @ (c - a)), 0, 1)[:, None]; g.w[i] = on('Hand.R', 1 - t) + on('Hand.L', t)
        for e in ends: between(R, e, .0035, 'string')
        between(R, to, .007, 'light_wood'); g.hang('Hand.L'); q = Shape(); q.put(blade([(-.010, 0), (-.011, .012), (-.006, .035), (0, .058), (0, .058), (.006, .035), (.011, .012), (.010, 0)], .008, 'tier')); g.put(q, np.stack([m[:, 0], z, -y], 1), to); return g
    return make

MAKE = {**{f'hide{k}': f for k, f in ((10, hide10), (11, hide11), (12, hide12), (13, hide13))}, **{f'hood{k}': f for k, f in ((10, hood10), (11, hood11), (12, hood12), (13, hood13))}, **{f'bow{k}{e}': f(k) for k in (10, 11, 12, 13) for e, f in (('', in_hand), ('_back', on_back), ('_drawn', bent))}}
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; g = MAKE[name](b); n = g.save(f'{to}/gear/{name}/rider_{who}.glb'); return who, name, n, g.behind() if '-check' in sys.argv else ''
if __name__ == '__main__':
    from multiprocessing import Pool
    args = [a for a in sys.argv[1:] if a != '-check']; to = args[0]; who = args[1] if len(args) > 1 else 'mf'; only = args[2].split(',') if len(args) > 2 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain', 'bark'): paint.pictures(m)
    with Pool(2) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
