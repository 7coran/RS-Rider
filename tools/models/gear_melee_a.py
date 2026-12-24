"""Armour with a shape of its own for the first four metals: python3 gear_melee_a.py OUT [m|f|mf] [names, by commas]

    gear/plate10 helm10 sword10   bronze:   a beginner's: a small beaten breastplate strapped over a mail shirt, one good shoulder, a patch, a nose guard
    gear/plate11 helm11 sword11   iron:     heavy and plain: a long hauberk under a yoke of thick plate, a kettle hat with a bucket below it
    gear/plate12 helm12 sword12   steel:    the first true knight: fluted cuirass, hoops and tassets, a slit in the shape of a T
    gear/plate13 helm13 sword13   mithril:  light and elegant: leaves with scalloped edges over blue cloth, a swept crest with its plume
    gear/swordNN_back             in its sheath

Made with the tools of gear.py. What is new here: Over (points on a finished plate, to lay ribs, straps and rivets on it), slab and hem (a plate of any outline cut from the body, with a rolled edge),
fall (a skirt or a tasset round the hips that goes along with the thighs), scute (a shoulder plate with an outline of its own). Under the plates there is one layer only, so nothing is drawn twice."""
import sys
from gear import *
from mathutils import Vector
from mathutils.bvhtree import BVHTree

D = lambda a: V(math.sin(math.radians(a)), 0, math.cos(math.radians(a)))        # a way round the body: 0 ahead, 90 to the right
def away(a): return abs((a + 180) % 360 - 180)                                  # degrees from straight ahead
def mix(a, b, t): return a * (1 - t) + b * t


# ---- cut from the body

class Frame(Body):
    """the same body; a cut leaves no lone points behind, which could not be evened out"""
    def cut(self, *fields): p = super().cut(*fields); keep, back = np.unique(p.quads, return_inverse=True); p.at, p.W, p.ids, p.by, p.tag = p.at[keep], p.W[keep], p.ids[keep], p.by[keep], p.tag[keep]; p.quads = back.reshape(-1, 4); return p

def sleeve_at(b):
    """how far down the arm each point is: 0 the shoulder, 1 the elbow, 2 the wrist; and whether it is arm at all"""
    tu, tl = limb(b, 'UpperArm')[0], limb(b, 'LowerArm')[0]; arm = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R'); return np.where((tl > 0) & (arm > .5), 1 + tl, tu), arm
def neckline(b, high):
    """above 0 below a neck opening at this height"""
    x, y, z = b.at.T; J = b.joints; c = high - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); return np.where(y > J[3][1] + .035, J[3][1] - y, c)
def shirt(b, low, end, push, folds=0.0, seed=3, neck=.012, bare=None, wide=.62):
    """from the neck to a height and down the arms to `end`, in one piece. bare: (from, to) heights where a plate lies over it and nothing is needed"""
    s, arm = sleeve_at(b); x, y, z = b.at.T; sh = abs(b.joints[B['UpperArm.L']][0]); more = [] if bare is None else [np.maximum(np.maximum(bare[0] - y, y - bare[1]), np.maximum(np.abs(x) - sh * wide, (arm - .25) * .2))]
    p = b.cut(np.where(arm > .5, 1., y - low), neckline(b, b.joints[3][1] + neck), np.where(arm < .02, .1, end - s), *more); p.relax(8, .5); p.push(push + (folds * scatter(p.at / [1, .5, 1], seed, .08) if folds else 0)); return outside(b, p, push * .8, 2)
def arms(b, start, end, push, folds=0.0):
    s, arm = sleeve_at(b); p = b.cut(np.minimum((arm - .5) * .2, np.minimum(s - start, end - s))); p.relax(8, .5); p.push(push + (folds * scatter(p.at / [1, .5, 1], 4, .06) if folds else 0)); return outside(b, p, push * .8, 2)
def trousers(b, high, end, push, folds=0.0, tight=.045):
    """hips and legs, drawn over the cleft as cloth is by who sits on it"""
    t, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; hip = b.joints[0][1]; p = b.cut(np.where(leg, .2, -.2), end - t, high - b.at[:, 1]); p.relax(10, .5); q = p.at; d = np.abs(q[:, 0]); back = q[:, 2] < b.joints[0][2] - .02; z = q[:, 2].copy()
    for i in np.nonzero(back & (d < tight) & (q[:, 1] > hip - .10))[0]:
        near = back & (np.abs(q[:, 1] - q[i, 1]) < .012) & (d > tight - .010) & (d < tight + .015)
        if near.any(): z[i] = min(z[i], q[near, 2].min() + .10 * max(0, tight - d[i]))
    q[:, 2] = z; p.relax(6, .5); p.push(push + (folds * scatter(p.at / [1, .45, 1], 8, .07) if folds else 0)); return outside(b, p, push * .85, 2)
def ankles(b, push=.005, start=.80):
    t, _ = limb(b, 'LowerLeg'); w = b.weight('LowerLeg.L', 'LowerLeg.R', 'Foot.L', 'Foot.R') > .5; p = b.cut(np.where(w, .2, -.2), t - start, b.at[:, 1] - .070); p.relax(6, .5); return p.push(push)
def slab(b, push, *fields, relax=30):
    """a plate: the skin where every field is above 0, evened out and lifted off"""
    p = b.cut(*fields); p.relax(6, .5); p.relax(relax, .5); p.push(push); return outside(b, p, push * .8 + .001)
def hem(p, thick=.0045, wide=.010, inwards=.008, even=8, least=8):
    """a rolled rim along every edge, lying on the plate's own surface; the second material goes there"""
    for ring in p.loops():
        if len(ring) < least: continue
        p.even(ring, even); mid = np.zeros_like(p.at); n = np.zeros(len(p.at)); c = p.at[p.quads].mean(1)
        for k in range(4): np.add.at(mid, p.quads[:, k], c); np.add.at(n, p.quads[:, k], 1)
        P = p.at[ring]; N = p.normals()[ring]; N = unit(N + .5 * (np.roll(N, 1, 0) + np.roll(N, -1, 0))); t = unit(np.roll(P, -1, 0) - np.roll(P, 1, 0)); o = np.cross(t, N); o *= np.sign(np.sum(o * (P - mid[ring] / n[ring][:, None]), 1))[:, None]; o = unit(o + .5 * (np.roll(o, 1, 0) + np.roll(o, -1, 0)))
        p.rim(ring, [N * thick, o * wide * .3 + N * thick * .25, o * wide * .7 - N * thick * .25, -N * thick, -o * wide * .5 - N * inwards], 1)
    return p
def bent(p, f, much):
    """pushes a finished plate out where f (of its points) says so"""
    p.push(much * f(p.at)); return p


# ---- laid on top

class Over:
    """a finished plate as something to lay things on: a place is (point, way out, bones)"""
    def __init__(self, *ps):
        A, T, N, W, k = [], [], [], [], 0
        for p in ps: A.append(p.at); T.append(p.tris[:, ::-1] + k); N.append(p.normals()); W.append(p.W); k += len(p.at)
        self.A, self.T, self.N, self.W = np.concatenate(A), np.concatenate(T), np.concatenate(N), np.concatenate(W); self.tree = BVHTree.FromPolygons([Vector(v) for v in self.A], [tuple(t) for t in self.T.tolist()])
    def _at(self, h):
        if h[0] is None: return None
        t = self.T[h[2]]; q = np.array(h[0]); a, b, c = self.A[t]; m = np.linalg.lstsq(np.stack([a - c, b - c], 1), q - c, rcond=None)[0]; w = np.clip([m[0], m[1], 1 - m[0] - m[1]], 0, 1); w /= w.sum(); return q, unit(w @ self.N[t]), w @ self.W[t]
    def ray(self, o, d):
        d = unit(np.asarray(d, float)); return self._at(self.tree.ray_cast(Vector(o), Vector(d))) or self._at(self.tree.find_nearest(Vector(np.asarray(o) + d * .8)))
    def front(self, x, y): return self.ray(V(x, y, .8), (0, 0, -1))
    def back(self, x, y): return self.ray(V(x, y, -.8), (0, 0, 1))
    def about(self, a, y, z=.02): return self._at(self.tree.ray_cast(Vector(V(0, y, z)), Vector(D(a)))) or self._at(self.tree.find_nearest(Vector(V(0, y, z) + D(a) * .13)))        # from within, or an arm would be in the way
def ribbon(g, places, wide, thick, mat, lift=0.0, closed=False, round_=False, tint=1.0):
    """a strap or a rib along places on a plate, flat on it. wide, thick: one number, or some along the way"""
    P, N, W = (np.array([q[i] for q in places]) for i in range(3)); n = len(P); at = lambda v: np.interp(np.linspace(0, 1, n), np.linspace(0, 1, np.size(v)), np.atleast_1d(v))[:, None]; wide, thick = at(wide), at(thick)
    t = np.roll(P, -1, 0) - np.roll(P, 1, 0) if closed else np.gradient(P, axis=0); t = unit(t); s = unit(np.cross(N, t)); N = np.cross(t, s); prof = np.array([(math.cos(a), max(-.3, math.sin(a))) for a in np.radians((-20, 25, 65, 115, 155, 200))]) if round_ else np.array([(1, -.6), (1, .5), (.75, 1), (-.75, 1), (-1, .5), (-1, -.6)])
    A = (P + N * lift)[:, None] + s[:, None] * prof[None, :, :1] * wide[:, None] / 2 + N[:, None] * prof[None, :, 1:] * thick[:, None]; m = len(prof)
    if closed: A, W = np.concatenate([A, A[:1]]), np.concatenate([W, W[:1]])
    k = len(A); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(A.mean(1), axis=0), axis=1))]; U = np.r_[0, np.cumsum(np.linalg.norm(np.diff(prof * [wide.mean() / 2, thick.mean()], axis=0), axis=1))]; I = np.arange(k * m).reshape(k, m); a, b_, c, e = (x.ravel() for x in (I[:-1, :-1], I[:-1, 1:], I[1:, :-1], I[1:, 1:])); T = np.concatenate([np.stack([a, b_, e], 1), np.stack([a, e, c], 1)]); F = A.reshape(-1, 3)
    f = np.cross(F[T[:, 1]] - F[T[:, 0]], F[T[:, 2]] - F[T[:, 0]]); mid = np.repeat(A.mean(1), m, 0); flip = np.sum(f * (F[T].mean(1) - mid[T].mean(1))) < 0; g.add(F, np.stack(np.broadcast_arrays(U[None], L[:, None]), -1).reshape(-1, 2), T, mat, tint, flip, np.repeat(W, m, 0)); g.g -= 1
    if not closed:
        for r, w, z in ((A[0], W[0], -t[0]), (A[-1], W[-1], t[-1])): f = [(0, j, j + 1) for j in range(1, m - 1)]; q = sum(np.cross(r[j] - r[0], r[j + 1] - r[0]) for j in range(1, m - 1)); g.add(r, r[:, :2], f, mat, tint, q @ z < 0, np.repeat(w[None], m, 0)); g.g -= 1
    g.g += 1; return g
def studs(g, places, r, mat, uneven=0.0, seed=1, n=8, lift=0.0):
    rng = np.random.default_rng(seed)
    for p, o, w in places: s = 1 + uneven * rng.uniform(-1, 1); g.hang(w); q = rng.normal(size=3) * uneven * .006; g.rivet(p + q - o * (q @ o) + o * lift, unit(o + rng.normal(size=3) * uneven * .3), r * s, mat, n)
    return g
def scute(g, at, out, way, size, mat, trim, part=.5, reach=lambda a: 1, ridge=lambda a, r: 0, rim=.0075, n=20, rows=7, tint=1.0, inner=False):
    """a bent plate round `out`, its long side along `way`. reach: how far it goes at an angle (0 along way, 90 to its side); ridge: metres it stands higher; inner: its other side can be seen"""
    w, l, h = size; z = unit(np.asarray(out, float)); y = np.asarray(way, float); y = unit(y - z * (y @ z)); M = np.stack([np.cross(y, z), y, z], 1); a = np.arange(n) * 2 * math.pi / n; deg = np.degrees(a)
    A = [[(math.sin(f * part * math.pi * reach(d)) * math.sin(q) * w, math.sin(f * part * math.pi * reach(d)) * math.cos(q) * l, math.cos(f * part * math.pi * reach(d)) * h + ridge(d, f)) for q, d in zip(a, deg)] for f in np.linspace(0, 1, rows)]; A = np.array(A); A = np.concatenate([A, A[:, :1]], 1); F = A.reshape(-1, 3); k = n + 1; T = []
    for i in range(rows - 1):
        for j in range(n): c = i * k + j; T += [(c, c + 1, c + k + 1), (c, c + k + 1, c + k)] if i else [(c, c + k + 1, c + k)]
    T = np.array(T); f = np.cross(F[T[:, 1]] - F[T[:, 0]], F[T[:, 2]] - F[T[:, 0]]); flip = f[:, 2].sum() < 0; q = Shape(); q.add(F, F[:, :2], T, mat, tint, flip); inner and q.add(F * [.95, .95, .93] - [0, 0, .001], F[:, :2], T, mat, tint * .45, not flip); q.sweep(A[-1][:-1], ROUND(5), rim, trim, side=None, closed=True); g.put(q, M, at); return M
def follows(t, a, much=1.0):
    """how much of a skirt, t down from the belt, goes along with the thigh: all of it ahead, little behind, where one sits on it"""
    f = float(smooth(158, 104, away(a))); return mix(.12 * t, min(.96, .30 + .95 * t), f) * much
def fall(g, b, y0, long, a0, a1, grow, flare, mat, trim=None, follow=follows, n=7, m=9, thick=.004, border=.008, hug=.07, wave=0.0, seed=0, sides=None, side=None):
    """a sheet round the hips from angle a0 to a1, hanging from a height. long: metres, or a function of 0..1 across; border: how wide the second material runs along its edge"""
    dy = np.linspace(-hug, .10, 9); hip = b.joints[0][1]; b.outlines = getattr(b, 'outlines', {})
    if hug not in b.outlines: b.outlines[hug] = np.array([round_at(b, hip + q, 0, 72) for q in dy])
    R = b.outlines[hug]; size = abs(math.radians(a1 - a0)) * .13; e = min(.24, border / size) if sides is not False and trim else 0; u = np.r_[0, np.linspace(e, 1 - e, m - 2 if e else m)[(0 if e else 1):(None if e else -1)], 1]; L = long if callable(long) else (lambda q: long); rows, ww = [], []
    ts = np.linspace(0, 1, n)
    for j, t in enumerate(ts):
        row, w = [], []
        for q in u:
            l = L(q); d = l * t if not trim else (l - border) * j / (n - 3) if j < n - 2 else l - border * (n - 1 - j) / 2; a = mix(a0, a1, q); y = y0 - d; i = np.interp(max(y - hip, -hug), dy, np.arange(len(dy))); i0 = min(int(i), len(dy) - 2); f = i - i0; k = (a % 360) / 5; k0 = int(k) % 72; kf = k - int(k); at = lambda r: r[k0] * (1 - kf) + r[(k0 + 1) % 72] * kf; p = at(R[i0]) * (1 - f) + at(R[i0 + 1]) * f; tt = d / max(l, 1e-6)
            o = D(a) * (grow + flare * tt + wave * math.sin(q * 23 + seed + tt * 2) * tt); row.append(V(p[0], y, p[2]) + o); f = follow(tt, a); r = float(smooth(-.045, .045, p[0])) if side is None else side; w.append(on('Hips', 1 - f) + on('UpperLeg.R', f * r) + on('UpperLeg.L', f * (1 - r)))
        rows.append(row); ww.append(w)
    P = np.array(rows); ww = np.array(ww); skin(b); own = np.nonzero(b.own & (b.weight('Hips', 'Spine', 'UpperLeg.L', 'UpperLeg.R') > .9))[0]; k = own[cKDTree(b.at[own]).query(P.reshape(-1, 3), 12)[1]]; seat = b.W[k].mean(1).reshape(ww.shape); f = (smooth(108, 145, np.degrees(np.abs(np.arctan2(P[..., 0], P[..., 2] - .01)))) * smooth(hip + .06, hip - .01, P[..., 1]) * .8)[..., None]; ww = ww * (1 - f) + seat * f if follow is not None else ww
    cloth(g, rows, np.array(ww), mat, thick, trim, bool(e)); return P, ww
def cling(g, b, first):
    """everything laid from `first` on moves as the skin below it does; the first of them bends, the others stay in shape"""
    skin(b); own = np.nonzero(b.own & (b.weight('Hips', 'Spine', 'Chest', 'UpperLeg.L', 'UpperLeg.R') > .9))[0]; tree = cKDTree(b.at[own])
    for i in range(first, len(g.at)): w = b.W[own[tree.query(g.at[i] if i == first else g.at[i].mean(0)[None], 40)[1]]].mean(1); g.w[i] = np.broadcast_to(w, (len(g.at[i]), 21))
def coarse(g, by=.62):
    """larger rings for the mail laid last"""
    g.uv[-1] = g.uv[-1] * by; return g
def lace(g, b, bone, fs, off, wide=.013, mat='dark_leather', metal=None, out=None):
    """straps round a limb, each with its buckle"""
    for f in fs:
        g.hang(bone); ringed(g, b, bone, f, off, wide, mat, 14)
        if metal: i = B[bone]; a, e = b.joints[i], b.ends[i]; d = unit(e - a); c = a + (e - a) * f; o = unit(out - d * (out @ d)); near = skin(b) & (np.abs((b.at - c) @ d) < .024) & (b.W[:, i] > .5); m = b.at[near].mean(0); r = ((b.at[near] - m) @ o).max() + off + .002; q = np.cross(d, o); h = wide * .75; g.sweep([m + o * r + q * x * h + d * y * h for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .0045, metal, side=o, closed=True)
def each(b):
    for s, sx in (('L', -1), ('R', 1)): yield s, sx, {n: (b.joints[B[f'{n}.{s}']], b.ends[B[f'{n}.{s}']]) for n in ('UpperArm', 'LowerArm', 'UpperLeg', 'LowerLeg', 'Foot', 'Toe')}
def both(s, a, b_, t=.5): return W(**{f'{a}_{s}': 1 - t, f'{b_}_{s}': t})
def elbow_out(limbs, sx):
    a, e = limbs['LowerArm']; u = limbs['UpperArm'][0]; return unit(-np.cross(np.cross(unit(e - a), unit(u - a)), unit(e - a)) + V(sx * .5, 0, -.8))
def fist(g, b, s, mat, trim, size=(.034, .042, .016), **k): h, ah, ac, pm = b.palm[s]; g.hang('Hand.' + s); scute(g, h + ah * .040 - pm * .012, -pm, ah, size, mat, trim, n=12, rows=5, **k)
def shod(g, limbs, s, mat, trim, fs, size=(.030, .040, .026), **k):
    """plates over the foot, each over the next"""
    a, t = limbs['Foot'][0], limbs['Toe'][0]; g.hang('Foot.' + s)
    for i, f in enumerate(fs): scute(g, V(mix(a[0], t[0], f), .046 - .006 * i, mix(a[2], t[2], f)), V(0, 1, .35), V(0, 0, 1), size, mat, trim, n=12, rows=5, rim=.006, **k)


# ---- bronze

def bronze(b):
    g = Suit(b); J = b.joints; hip, chest, neck = J[0][1], J[2][1], J[3][1]; sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T; quilt, wool = 'cloth#A08A5E', 'cloth#6E4B2E'
    g.fit(trousers(b, hip + .07, .34, .0065, .0020), wool); g.fit(arms(b, .62, 1.9, .0060, .0012), quilt); m = shirt(b, hip + .03, .70, .0095, .0022); hem(m, .002, .006, .004, 3, 16); g.fit(m, 'mail', 'mail'); coarse(g); body = Over(m)
    c = b.cut(neckline(b, neck + .026), y - neck + .022, .10 - np.hypot(x, z - J[3][2])); c.relax(4, .5); c.push(.013); hem(c, .003, .006, .004, 6); g.fit(c, quilt, 'leather')
    # the shirt's skirt, with a dagged hem of leather
    dag = lambda q: .118 + .020 * abs(math.sin(q * math.pi * 9))
    fall(g, b, hip + .058, dag, 4, 176, .012, .014, 'mail', 'leather', m=28, n=6, border=.012); fall(g, b, hip + .058, dag, -176, -4, .012, .014, 'mail', 'leather', m=28, n=6, border=.012)
    # a small beaten breastplate, and a round plate behind where the straps cross
    zm = J[2][2] + .052; yc = chest + .165; front = np.minimum((1 - (np.abs(x) / .112) ** 3.2 - np.abs((y - yc) / .118) ** 3.0) * .06, z - .02); neck_ = np.hypot(x / 1.0, (y - (yc + .150)) / .9) - .070; p = slab(b, .019, front, neck_, relax=60); b.man or p.relax(40, .5).push(.004); bent(p, lambda a: np.exp(-((a[:, 0] / .075) ** 2 + ((a[:, 1] - yc + .035) / .07) ** 2)), .010); hem(p, .005, .011, .010); g.fit(p, 'tier', 'tier_trim'); P = Over(p)
    # a mended place: a patch that nearly fits
    q = P.front(.046, yc + .022); M = basis(q[1], (1, .25, 0)); pts = [(-.024, -.019), (.020, -.024), (.027, .014), (-.018, .021)]; g.plate(pts, .004, 'tier_trim', M, q[0] + q[1] * .0015, .001); studs(g, [(q[0] + M @ V(u * .72, v * .70, .003), q[1], q[2]) for u, v in pts], .0042, 'tier', .35, 2)
    studs(g, [P.front(math.sin(a) * .088, yc - .004 - math.cos(a) * .092) for a in np.radians((-78, -48, -15, 18, 49, 80))], .0060, 'tier_trim', .3, 5)
    disc = V(0, chest + .150, 0); q = body.back(0, disc[1]); g.hang(q[2]); M = basis(q[1]); g.put(Shape().lathe([(.066, -.012), (.069, 0), (.064, .006), (.050, .010), (.030, .019), (0, .022)], (0, 0, 0), (0, 0, 1), 24, 'tier'), M, q[0] + q[1] * .010); g.sweep([q[0] + q[1] * .013 + M @ V(math.cos(a) * .066, math.sin(a) * .066, 0) for a in np.arange(24) * math.pi / 12], ROUND(6), .010, 'tier_trim', side=None, closed=True); g.ball(q[0] + q[1] * .031, (.013, .013, .009), 'tier_trim', n=10, m=M); studs(g, [(q[0] + q[1] * .018 + M @ V(math.cos(a) * .051, math.sin(a) * .051, 0), q[1], q[2]) for a in np.arange(7) * math.pi * 2 / 7 + .3], .0052, 'tier_trim', .3, 9)
    allover = Over(m, c)
    for s in (-1, 1):
        # over the shoulder, and round the ribs, to the plate behind
        way = [P.front(s * .080, yc + .074)] + [allover.ray(V(s * mix(.084, .066, t), neck + .35, .02) + V(0, 0, mix(.055, -.085, t)), (0, -1, 0)) for t in np.linspace(.15, .85, 6)] + [body.back(s * mix(.072, .040, t), mix(neck - .075, disc[1] + .045, t)) for t in np.linspace(0, 1, 4)]; ribbon(g, way, .024, .0045, 'leather', .002); studs(g, [way[0], way[-1]], .006, 'tier_trim', .2, lift=.005)
        way = [body.about(s * a, mix(yc - .050, disc[1] - .050, (a - 60) / 100)) for a in range(58, 162, 11)] + [body.back(s * .040, disc[1] - .048)]; ribbon(g, way, .022, .0045, 'leather', .002); q = way[4]; g.hang(q[2]); M = basis(q[1]); g.sweep([q[0] + q[1] * .007 + M @ V(u * .013, v * .017, 0) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .006, 'tier_trim', side=q[1], closed=True)
    # a belt with a round clasp and a pouch, its end hanging
    first = len(g.at); band(g, b, hip + .058, .036, .020, 'leather', .009, w=W(Hips=.6, Spine=.4)); q = round_at(b, hip + .058, .026, 72); g.hang(W(Hips=.6, Spine=.4)); g.lathe([(.027, -.004), (.029, .002), (.022, .006), (.018, .003), (0, .004)], q[0], (0, 0, 1), 18, 'tier_trim'); g.box((.007, .044, .005), q[0] + V(0, 0, .005), 'tier', turn((0, 0, 1), 70), .001)
    cling(g, b, first); g.hang(W(Hips=.5, UpperLeg_L=.5)); g.sweep(curve([q[68] + V(0, .006, .002), q[67] + V(0, -.030, .006), q[67] + V(-.004, -.085, .010)], 3), SQUARE(.2), [(.024, .005), (.024, .005), (.015, .005)], 'leather', side=(1, 0, 0))
    first = len(g.at); a = 112; p_ = round_at(b, hip + .03, .032, 72)[int(a / 5)]; o = D(a); g.hang(W(Hips=.85, UpperLeg_R=.15)); M = basis(o); g.box((.058, .054, .028), p_ + o * .006, 'leather', M, .010); g.box((.062, .028, .033), p_ + o * .007 + UP * .018, 'dark_leather', M, .008); g.rivet(p_ + o * .026 + UP * .008, o, .007, 'tier_trim'); w = b.W[skin(b)][cKDTree(b.at[skin(b)]).query(p_, 40)[1]].mean(0); g.w[first:] = [np.broadcast_to(w, v.shape) for v in g.w[first:]]
    for s, sx, L in each(b):
        a, e = L['UpperArm']; d = unit(e - a); o = unit(V(sx, .75, 0)); g.hang(both(s, 'Shoulder', 'UpperArm', .55))
        if s == 'L':        # one good shoulder, of two plates
            g.hang(both(s, 'Shoulder', 'UpperArm', .75)); scute(g, a + d * .036 - o * .018, unit(o + d * .5), V(0, 0, 1), (.062, .074, .070), 'tier', 'tier_trim', .46, inner=True); g.hang(both(s, 'Shoulder', 'UpperArm', .55)); M = scute(g, a - o * .020 + UP * .004, unit(o + d * .12), V(0, 0, 1), (.080, .092, .090), 'tier', 'tier_trim', .5, inner=True, rim=.011); c = a - o * .020 + UP * .004; k = unit(o + d * .12); g.lathe([(.024, 0), (.024, .004), (.012, .010), (0, .011)], c + k * .088, k, 14, 'tier_trim'); w = both(s, 'Shoulder', 'UpperArm', .55); studs(g, [(c + M @ V(math.sin(r) * .070, math.cos(r) * .080, .046), unit(M @ V(math.sin(r) * .8, math.cos(r) * .8, .6)), w) for r in np.arange(8) * math.pi / 4 + .2], .0062, 'tier_trim', .3, 4)
        else:               # the other is leather, stitched
            g.hang(both(s, 'Shoulder', 'UpperArm', .75)); scute(g, a + d * .034 - o * .020, unit(o + d * .5), V(0, 0, 1), (.056, .068, .062), 'leather', 'dark_leather', .46, inner=True); g.hang(both(s, 'Shoulder', 'UpperArm', .55)); scute(g, a - o * .022 + UP * .002, unit(o + d * .15), V(0, 0, 1), (.062, .074, .066), 'leather', 'dark_leather', .5, inner=True); k = unit(o + d * .15); g.rivet(a - o * .022 + k * .063, k, .009, 'tier_trim')
        out = elbow_out(L, sx); lace(g, b, 'LowerArm.' + s, (.34, .72), .0135, .014, 'dark_leather', 'tier_trim', V(sx, .3, .2))
        a, e = L['UpperLeg']; g.hang('UpperLeg.' + s); scute(g, e + V(0, .006, .010), V(sx * .12, .05, 1), e - a, (.054, .060, .054), 'tier', 'tier_trim'); lace(g, b, 'UpperLeg.' + s, (.86,), .011, .014, 'leather'); lace(g, b, 'LowerLeg.' + s, (.24, .70), .0145, .014, 'leather', 'tier_trim', V(sx, 0, -.2)); fist(g, b, s, 'leather', 'dark_leather', (.031, .036, .013)); shod(g, L, s, 'tier', 'tier_trim', (.95,), (.038, .040, .026))
    g.fit(hem(slab(b, .0065, *halfpipe(b, 'LowerArm', .22, .86), relax=8), .003, .007, .004, 5), 'leather', 'dark_leather'); g.fit(hem(slab(b, .0095, *halfpipe(b, 'LowerLeg', .16, .80), relax=16), .004, .009, .007, 5), 'tier', 'tier_trim')
    gloves(g, b, 'leather'); boots(g, b, 'leather', .003); g.fit(ankles(b, .007, .74), 'leather'); return g
def halfpipe(b, kind, a, z, back=None):
    """the fields of a tube round a limb; back: leaves its inner side open"""
    t, _ = limb(b, kind); w = b.weight(*[k + s for k in SIDE[kind] for s in ('.L', '.R') if k != 'Hips'], *(['Hips'] if kind == 'UpperLeg' else [])); ok = np.where(w > .5, .2, -.2)
    if 'Arm' in kind: ok = np.where(np.abs(b.at[:, 0]) > abs(b.joints[B['UpperArm.L']][0]) * .92, ok, -.2)
    else: ok = np.where(b.at[:, 1] < b.joints[0][1] + .05, ok, -.2)
    return [ok, (t - a) * .3, (z - t) * .3] + ([] if back is None else [back])


# ---- iron

def iron(b):
    g = Suit(b); J = b.joints; hip, chest, neck = J[0][1], J[2][1], J[3][1]; sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T; mail = 'mail#6A655F'
    g.fit(trousers(b, hip + .07, .30, .0070, .0006), mail); coarse(g); m = shirt(b, hip + .03, 1.86, .0105, .0020); hem(m, .002, .006, .004, 3, 14); g.fit(m, mail, mail); coarse(g)
    low = lambda q: .165
    for s in (-1, 1): fall(g, b, hip + .062, low, *((3, 177) if s > 0 else (-177, -3)), .014, .024, mail, 'tier', m=22, n=7, border=.012, wave=.003); g.uv[-4] = g.uv[-4] * .62
    # a yoke of thick plate over chest, shoulders and back, with great rivets
    n0 = V(0, neck - .012, J[3][2] - .006); q = (b.at - n0) / [1.12, 1.30, .92]; r = np.linalg.norm(q, axis=1); s_, arm = sleeve_at(b); p = slab(b, .020, .150 - r, neckline(b, neck - .006), (.55 - arm) * .2, relax=60); hem(p, .006, .013, .012); g.fit(p, 'tier', 'tier_trim'); Y = Over(p); body = Over(m)
    studs(g, [Y.front(v * .088, neck - .118 + .30 * abs(v * .088)) for v in (-1, -.35, .35, 1)] + [Y.back(v * .088, neck - .128 + .30 * abs(v * .088)) for v in (-1, -.35, .35, 1)], .0095, 'tier_trim', .05)
    # a plate before the belly and one behind, hung from it on straps
    for ahead in (1, -1):
        side = (z - .03) if ahead > 0 else (-.012 - z); yc = chest + .055; p = slab(b, .018, np.minimum((1 - (np.abs(x) / .100) ** 4 - np.abs((y - yc) / .082) ** 4) * .05, side + .02), relax=50); hem(p, .005, .012, .010); g.fit(p, 'tier', 'tier_trim'); O = Over(p); at = O.front if ahead > 0 else O.back; up = Y.front if ahead > 0 else Y.back; ba = body.front if ahead > 0 else body.back
        for v in (-.060, .060): way = [at(v, yc + .050), at(v, yc + .068), ba(v, yc + .096), up(v, neck - .118 + (0 if ahead > 0 else -.004)), up(v, neck - .100)]; ribbon(g, way, .026, .005, 'dark_leather', .004); studs(g, [way[0], way[-1]], .0075, 'tier_trim', lift=.008)
        studs(g, [at(u, yc + v) for u, v in ((-.074, -.052), (.074, -.052), (-.080, .014), (.080, .014))], .0085, 'tier_trim'); ribbon(g, [at(0, yc + v) for v in np.linspace(-.066, .066, 8)], .026, .004, 'tier_trim', .000)
    for s in (-1, 1):
        way = [body.about(s * a, yc + .012) for a in range(50, 131, 10)]; ribbon(g, way, .030, .005, 'dark_leather', .002)
    # a broad belt with plates
    first = len(g.at); band(g, b, hip + .062, .052, .023, 'dark_leather', .010, w=W(Hips=.6, Spine=.4)); w = W(Hips=.6, Spine=.4); g.hang(w)
    for a in np.arange(12) * 30: o = D(a); c = round_at(b, hip + .062, .029, 72)[a // 5]; big = a == 0; g.box((.062 if big else .034, .050 if big else .036, .008), c + o * (.002 if big else 0), 'tier', basis(o), .003); [g.rivet(c + o * .005 + UP * v, o, .005, 'tier_trim') for v in (-.010, .010)] if not big else [g.sweep([c + o * .007 + V(u * .020, v * .015, 0) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .008, 'tier_trim', side=o, closed=True)]
    cling(g, b, first)
    for s, sx, L in each(b):
        # great plain shoulders: one bell over another
        a, e = L['UpperArm']; d = unit(e - a); o = unit(V(sx, .75, 0)); g.hang(both(s, 'Shoulder', 'UpperArm', .85)); scute(g, a + d * .056 - o * .016, unit(o + d * .75), V(0, 0, 1), (.082, .092, .084), 'tier', 'tier_trim', .46, inner=True, rim=.011); g.hang(both(s, 'Shoulder', 'UpperArm', .55)); c = a - o * .016 + d * .008 + UP * .010; k = unit(o + d * .10); M = scute(g, c, k, V(0, 0, 1), (.100, .110, .106), 'tier', 'tier_trim', .5, inner=True, rim=.013, n=24)
        studs(g, [(c + M @ V(math.sin(r) * .091, math.cos(r) * .100, .045), unit(M @ V(math.sin(r) * .85, math.cos(r) * .85, .5)), both(s, 'Shoulder', 'UpperArm', .55)) for r in np.radians((0, 60, 120, 180, 240, 300))], .0092, 'tier_trim')
        out = elbow_out(L, sx); a, e = L['LowerArm']; g.hang(both(s, 'UpperArm', 'LowerArm')); scute(g, a + out * .008, out, e - a, (.042, .046, .042), 'tier', 'tier_trim', rim=.009); fist(g, b, s, 'tier', 'tier_trim', (.037, .044, .018))
        a, e = L['UpperLeg']; g.hang('UpperLeg.' + s); f = V(sx * .16, .05, 1); scute(g, a + (e - a) * .56 + V(sx * .008, 0, .044), f, e - a, (.070, .100, .056), 'tier', 'tier_trim', .46, lambda q: 1 / max(abs(math.cos(math.radians(q))), abs(math.sin(math.radians(q)))) ** .55, rim=.010); lace(g, b, 'UpperLeg.' + s, (.42, .70), .0125, .018, 'dark_leather')
        scute(g, e + V(0, .004, .014), V(sx * .12, .05, 1), e - a, (.056, .060, .056), 'tier', 'tier_trim', rim=.010, reach=lambda q: 1 / max(abs(math.cos(math.radians(q))), abs(math.sin(math.radians(q)))) ** .5); g.rivet(e + V(sx * .009, .004, .068), V(sx * .12, .05, 1), .010, 'tier_trim')
        shod(g, L, s, 'tier', 'tier_trim', (.25, .62, .98), (.034, .044, .028)); lace(g, b, 'LowerLeg.' + s, (.30, .66), .0160, .018, 'dark_leather', 'tier_trim', V(sx, 0, .1)); lace(g, b, 'LowerArm.' + s, (.50,), .0150, .018, 'dark_leather', 'tier_trim', V(sx, .3, .2))
    g.fit(hem(slab(b, .0115, *halfpipe(b, 'LowerArm', .24, .88), relax=10), .004, .010, .006, 6), 'tier', 'tier_trim'); g.fit(hem(slab(b, .0125, *halfpipe(b, 'LowerLeg', .13, .86), relax=16), .005, .012, .008, 6), 'tier', 'tier_trim')
    gloves(g, b, 'dark_leather'); boots(g, b, 'dark_leather', .003); g.fit(ankles(b, .006), 'dark_leather'); return g


# ---- steel

def steel(b):
    g = Suit(b); J = b.joints; hip, chest, neck = J[0][1], J[2][1], J[3][1]; sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T; red = 'cloth#7C1F22'
    g.fit(trousers(b, hip + .07, .30, .0060, .0006), 'mail'); coarse(g); m = shirt(b, hip + .03, 1.34, .0075, .0010, bare=(hip + .08, neck - .07), wide=.80); g.fit(m, 'mail'); coarse(g); g.fit(arms(b, 1.84, 1.98, .0045), 'mail'); coarse(g)
    # cuirass: a keel ahead, and flutes that fan out from the waist, before and behind
    p = trunk(b, hip + .066, neck - .010, .0165, relax=80, inside=.97); bent(p, lambda a: smooth(.02, .09, a[:, 2]) * smooth(hip + .06, chest + .03, a[:, 1]) * np.exp(-(a[:, 0] / .055) ** 2), .012); waist = smooth(.05, .0, np.abs(p.at[:, 1] - hip - .085)); p.push(.004 * waist); q = p; hem(q, .0055, .012, .013); g.fit(q, 'tier', 'tier_trim'); O = Over(q)
    for at, y1 in ((O.front, chest + .195), (O.back, chest + .215)):
        for k in range(-3, 4): h = y1 - .012 * abs(k) ** 1.5; ribbon(g, [at(k * mix(.013, .031, t ** .8), mix(hip + .115, h, t)) for t in np.linspace(0, 1, 7)], [.004, .013, .015, .014, .003], [.002, .0065, .0075, .0065, .002], 'tier', .0015, round_=True, tint=1.15)
    # a lower plate that rises to a point
    for ahead in (1, -1): side = (z - .02) if ahead > 0 else (-.005 - z); p = slab(b, .0215, (chest + .070 - .62 * np.abs(x) - y) * .7, y - hip - .072, side + .035, relax=60); bent(p, lambda a: (a[:, 2] > .02) * np.exp(-(a[:, 0] / .055) ** 2), .009 if ahead > 0 else 0); hem(p, .004, .009, .010); g.fit(p, 'tier', 'tier_trim')
    # hoops, each over the next, then tassets on the thighs and three hoops more behind
    for i in range(3): fall(g, b, hip + .078 - .030 * i, .042, -180, 180, .018 + .0035 * i, .007, 'tier', 'tier_trim', lambda t, a: 0, n=5, m=33, border=.007, sides=False)
    for i in range(3, 6):
        for s in (-1, 1): fall(g, b, hip + .078 - .028 * i, .040, s * 122, s * 179, .018 + .0008 * i, .004, 'tier', 'tier_trim', lambda t, a, i=i: .06 * (i - 2), n=5, m=10, border=.007, sides=False)
    first = len(g.at); band(g, b, hip + .086, .026, .027, 'cloth#7C1F22', .007, w=W(Hips=.5, Spine=.5)); g.hang(W(Hips=.5, Spine=.5)); buckle(g, b, hip + .086, .033, 'tier_trim', (.036, .032)); cling(g, b, first)
    for s, sx, L in each(b):
        for i in range(4): fall(g, b, hip + .002 - .032 * i, (lambda q: .046) if i < 3 else (lambda q: .046 + .034 * math.sin(q * math.pi) ** .8), sx * (16 + i), sx * (96 - 5 * i), .024 + .003 * i, .009, 'tier', 'tier_trim', lambda t, a, i=i: min(.95, .36 + .20 * (i + t)), n=5, m=9, border=.007, side=(sx + 1) / 2)
        w = on('Hips', .6) + on('UpperLeg.' + s, .4); r = round_at(b, hip + .012, .036, 72); g.hang(w); [g.sweep([r[(sx * a) % 72] + UP * .026 - D(sx * a * 5) * .002, r[(sx * a) % 72] - UP * .016 + D(sx * a * 5) * .002], SQUARE(.2), (.018, .006), 'leather', side=np.cross(UP, D(sx * a * 5))) for a in (7, 15)]
        # shoulders of four plates, a ridge along the uppermost
        a, e = L['UpperArm']; d = unit(e - a); o = unit(V(sx, .75, 0)); ridge = lambda q, f: .008 * math.exp(-(abs((q + 90) % 180 - 90) / 24) ** 2) * math.sin(f * math.pi) * 0 + .006 * max(0, 1 - abs(((q + 90) % 180) - 90) / 22) * f
        for i in range(4)[::-1]: g.hang(both(s, 'Shoulder', 'UpperArm', min(1, .55 + .16 * i))); scute(g, a + d * (.002 + .025 * i) - o * .020 + UP * .004, unit(o + d * (.12 + .30 * i)), V(0, 0, 1), (.086 * (1 - .06 * i), .102 * (1 - .06 * i), .092 - .004 * i), 'tier', 'tier_trim', .5 if i == 0 else .47, lambda q: 1 + .12 * math.cos(math.radians(2 * q)), ridge if i == 0 else (lambda q, f: 0), rim=.008, rows=7 if i == 0 else 4, n=20 if i == 0 else 16, inner=i in (0, 3))
        g.hang(both(s, 'Shoulder', 'UpperArm', .35)); c = a + V(-sx * .012, -.022, .064); g.lathe([(.032, -.004), (.034, .001), (.029, .005), (.012, .008), (.008, .014), (0, .015)], c, V(sx * .25, .05, 1), 20, 'tier'); g.sweep([c + basis(V(sx * .25, .05, 1)) @ V(math.cos(q) * .033, math.sin(q) * .033, .001) for q in np.arange(20) * math.pi / 10], ROUND(5), .006, 'tier_trim', side=None, closed=True)
        # elbows and knees with a fan on the outer side
        out = elbow_out(L, sx); a, e = L['LowerArm']; g.hang(both(s, 'UpperArm', 'LowerArm')); scute(g, a + out * .008, out, e - a, (.040, .046, .042), 'tier', 'tier_trim', ridge=lambda q, f: .005 * max(0, 1 - abs(((q) % 180) - 90) / 30) * f); side = unit(np.cross(unit(e - a), out)) ; side *= np.sign(side @ V(sx, .4, .2)); scute(g, a + side * .040, side, e - a, (.032, .038, .012), 'tier', 'tier_trim', reach=lambda q: 1 + .10 * math.cos(math.radians(q * 5)), n=20, rows=3, rim=.006)
        fist(g, b, s, 'tier', 'tier_trim', (.036, .044, .018)); h, ah, ac, pm = b.palm[s]; [scute(g, h + ah * f - pm * .013, unit(-pm + ah * .5), ac, (.012, .034, .010), 'tier', 'tier_trim', n=10, rows=3, rim=.004) for f in (.078, .094)]
        a, e = L['UpperLeg']; g.hang('UpperLeg.' + s); scute(g, e + V(0, .004, .014), V(sx * .12, .05, 1), e - a, (.054, .064, .056), 'tier', 'tier_trim', reach=lambda q: 1 + .07 * math.cos(math.radians(2 * q)), ridge=lambda q, f: .006 * max(0, 1 - abs(((q + 90) % 180) - 90) / 30) * f); g.hang(both(s, 'UpperLeg', 'LowerLeg')); scute(g, e + V(sx * .050, 0, -.006), V(sx, 0, .1), e - a, (.042, .042, .016), 'tier', 'tier_trim', reach=lambda q: 1 + .12 * math.cos(math.radians(q * 6)), n=20, rows=3, rim=.006)
        shod(g, L, s, 'tier', 'tier_trim', (.10, .38, .66, .94), (.032, .036, .028))
    C = b.cut(neckline(b, neck + .032), y - neck + .030, .115 - np.hypot(x, z - J[3][2])); C.relax(4, .5); C.push(.0175); hem(C, .004, .008, .006, 8); g.fit(C, 'tier', 'tier_trim')
    g.fit(hem(slab(b, .0105, *halfpipe(b, 'UpperArm', .52, .86), relax=8), .003, .008, .005, 6), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerArm', .20, .66, .0085, flare=(.004, 0)), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerArm', .60, .93, .0110, 8, flare=(.012, 0)), 'tier', 'tier_trim')
    g.fit(sleeve(b, 'UpperLeg', .30, .86, .0105, 16), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerLeg', .13, .88, .0095, flare=(.005, .004)), 'tier', 'tier_trim')
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); g.fit(ankles(b, start=.84), 'mail'); return g


# ---- mithril

def leaf(q, point=.6):
    """how long a leaf is across its width: a point in the middle, shoulders beside it"""
    v = abs(2 * q - 1); return 1 - v ** 1.5 * point
def mithril(b):
    g = Suit(b); J = b.joints; hip, chest, neck = J[0][1], J[2][1], J[3][1]; sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T; blue, deep = 'cloth#27418F', 'cloth#1C2C62'
    g.fit(trousers(b, hip + .07, .30, .0055, .0012), deep); m = shirt(b, hip + .03, 1.38, .0080, .0022, bare=(hip + .09, neck - .07), wide=.80); g.fit(m, blue); g.fit(arms(b, 1.78, 1.98, .0045), blue)
    # a cuirass drawn in at the waist, its lower edge in scallops, and a second skin over breast and shoulder blades
    a = np.degrees(np.arctan2(x, z - .02)); edge_ = hip + .072 + .010 * np.cos(np.radians(a * 8)); p = trunk(b, hip + .070, neck - .012, .0130, relax=80, inside=.96); hem(p, .0045, .010, .012); g.fit(p, 'tier', 'tier_trim')
    f_ = chest + .085 + .055 * np.minimum(1, np.abs(x) / .10) ** 1.2 - .018 * np.abs(np.sin(x * math.pi / .066)); b_ = chest + .055 + .110 * np.minimum(1, np.abs(x) / .11) - .016 * np.abs(np.sin(x * math.pi / .066)); s_, arm = sleeve_at(b); p = slab(b, .0185, (y - np.where(z > .012, f_, b_)) * .7, neckline(b, neck - .024), np.minimum(sh * .93 - np.abs(x), (.5 - arm) * .2), relax=60); bent(p, lambda q: smooth(.02, .09, q[:, 2]) * np.exp(-(q[:, 0] / .05) ** 2), .008); hem(p, .0045, .009, .012); g.fit(p, 'tier', 'tier_trim'); O = Over(p)
    # silver drawn on it: a stem with curling leaves ahead, a pair of wings behind
    ribbon(g, [O.front(0, h) for h in np.linspace(chest + .100, chest + .235, 8)], [.002, .010, .007, .003], .003, 'tier_trim', .001)
    for s in (-1, 1):
        for h, r, w in ((chest + .125, .052, 1), (chest + .172, .064, 1)): c = curve([V(0, h, 0), V(s * r * .45, h + .010, 0), V(s * r, h + .026, 0), V(s * r * 1.08, h + .046, 0), V(s * r * .84, h + .050, 0), V(s * r * .82, h + .036, 0)], 3); ribbon(g, [O.front(*q[:2]) for q in c], [.003, .008, .007, .006, .004, .002], .003, 'tier_trim', .001)
        for i in range(4): t0 = V(s * .010, chest + .118 + .024 * i, 0); c = curve([t0, t0 + V(s * (.030 + .008 * i), .016, 0), t0 + V(s * (.060 + .010 * i), .046 + .004 * i, 0)], 4); ribbon(g, [O.back(*q[:2]) for q in c], [.003, .014, .013, .002], [.001, .0045, .004, .001], 'tier_trim', .000, round_=True)
    q = O.front(0, chest + .245); g.hang(q[2]); g.lathe([(.016, -.002), (.018, .003), (.013, .006)], q[0], q[1], 14, 'tier_trim'); g.ball(q[0] + q[1] * .004, (.012, .012, .008), 'jewel', n=10, m=basis(q[1])); q = O.back(0, chest + .175); g.hang(q[2]); g.lathe([(.013, -.002), (.015, .003), (.010, .006)], q[0], q[1], 14, 'tier_trim'); g.ball(q[0] + q[1] * .004, (.0095, .013, .007), 'jewel', n=10, m=basis(q[1]))
    # blue cloth from the belt, split at the sides and behind, and leaves of metal over it
    for s in (-1, 1):
        fall(g, b, hip + .066, lambda q: .205 - .030 * q, s * 4, s * 92, .012, .020, blue, 'cloth#C9CFE0', m=12, n=8, border=.010, wave=.004); fall(g, b, hip + .066, lambda q: .215 - .035 * q, s * 178, s * 88, .013, .030, blue, 'cloth#C9CFE0', m=12, n=8, border=.010, wave=.005, seed=2)
    for a in np.arange(12) * 30 + 15:
        a = a if a < 180 else a - 360; k = away(a); fall(g, b, hip + .070, lambda q, L=(.118 if k < 100 else .104): L * leaf(q, .42), a - 13.5, a + 13.5, .022, .012, 'tier', 'tier_trim', n=6, m=9, border=.007, side=1. if a > 0 else 0.)
    for a in np.arange(12) * 30:
        a = a if a <= 180 else a - 360; fall(g, b, hip + .072, lambda q: .066 * leaf(q, .45), a - 11.5, a + 11.5, .029, .010, 'tier', 'tier_trim', lambda t, a: .4 * follows(t, a), n=6, m=7, border=.006)
    first = len(g.at); band(g, b, hip + .078, .026, .031, 'tier_trim', .007, w=W(Hips=.5, Spine=.5)); r = round_at(b, hip + .078, .035, 72); g.hang(W(Hips=.5, Spine=.5)); [(g.lathe([(.017, -.002), (.019, .003), (.013, .007)], r[i], D(i * 5), 14, 'tier_trim'), g.ball(r[i] + D(i * 5) * .004, (.013, .013, .009), 'jewel', n=10, m=basis(D(i * 5)))) for i in (0, 36)]; cling(g, b, first)
    for s, sx, L in each(b):
        # shoulders like folded wings: three leaves, their points outward and down
        a, e = L['UpperArm']; d = unit(e - a); o = unit(V(sx, .75, 0))
        for i in range(3)[::-1]:
            c = a + d * (.002 + .030 * i) - o * .020 + UP * .004; k = unit(o + d * (.10 + .34 * i)); up = np.cross(V(0, 0, 1), k); down = 90 if up @ d > 0 else 270
            g.hang(both(s, 'Shoulder', 'UpperArm', min(1, .55 + .2 * i))); scute(g, c, k, V(0, 0, 1), (.084 * (1 - .05 * i), .098 * (1 - .07 * i), .092 - .003 * i), 'tier', 'tier_trim', .46, lambda q, down=down: 1 + .30 * max(0, math.cos(math.radians(q - down))) ** 4 + .05 * math.cos(math.radians(q * 8)), lambda q, f, down=down, i=i: (.040 - .008 * i) * max(0, math.cos(math.radians(q - down))) ** 5 * f ** 2.2, n=20, rows=5, rim=.007, inner=i in (0, 2))
        # and three feathers swept back from the outer edge
        g.hang(both(s, 'Shoulder', 'UpperArm', .55)); c = a - o * .020 + unit(o + d * .10) * .086
        for i, (up, bk, wd) in enumerate(((.030, .110, .030), (.054, .092, .030), (.070, .062, .028))): q = c + V(sx * .006, -.012 + .004 * i, .030 - .012 * i); g.sweep(curve([q - V(sx * .004, 0, -.012), q + V(sx * .014, up * .42, -bk * .40), q + V(sx * .022, up * .90, -bk * .80), q + V(sx * .020, up * 1.25, -bk * 1.08)], 3), SQUARE(.4), [(.007, wd * .8), (.007, wd * 1.15), (.006, wd * .9), (.002, .002)], 'tier_trim' if i != 1 else 'tier', side=(1, 0, 0))
        k = unit(o + d * .10); g.lathe([(.019, -.004), (.021, .003), (.014, .008)], c + V(sx * .010, -.004, .032), V(sx, .5, .2), 14, 'tier_trim'); g.ball(c + V(sx * .014, 0, .033), (.012, .013, .012), 'jewel', n=8)
        out = elbow_out(L, sx); a, e = L['LowerArm']; ax = unit(e - a); g.hang(both(s, 'UpperArm', 'LowerArm')); scute(g, a + out * .008, unit(out - ax * .25), -ax, (.038, .046, .044), 'tier', 'tier_trim', .46, lambda q: 1 + .45 * max(0, math.cos(math.radians(q))) ** 5, n=20, rim=.006); fist(g, b, s, 'tier', 'tier_trim', (.032, .044, .015), reach=lambda q: 1 + .15 * math.cos(math.radians(2 * q)))
        a, e = L['UpperLeg']; ax = unit(e - a); g.hang('UpperLeg.' + s); scute(g, e + V(0, .002, .013), V(sx * .12, .05, 1), -ax, (.048, .058, .052), 'tier', 'tier_trim', .46, lambda q: 1 + .55 * max(0, math.cos(math.radians(q))) ** 5 + .10 * max(0, -math.cos(math.radians(q))) ** 3, lambda q, f: .006 * max(0, math.cos(math.radians(q))) ** 8 * f, n=24, rim=.007); shod(g, L, s, 'tier', 'tier_trim', (.20, .55, .92), (.030, .042, .026), reach=lambda q: 1 + .18 * max(0, math.cos(math.radians(q))) ** 4)
    C = b.cut(neckline(b, neck + .030), y - neck + .030, .110 - np.hypot(x, z - J[3][2])); C.relax(4, .5); C.push(.0140); hem(C, .003, .007, .006, 8); g.fit(C, 'tier', 'tier_trim')
    g.fit(sleeve(b, 'LowerArm', .26, .86, .0070, flare=(.007, .001)), 'tier', 'tier_trim'); g.fit(sleeve(b, 'UpperLeg', .40, .84, .0085, 16), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerLeg', .15, .88, .0080, flare=(.004, .003)), 'tier', 'tier_trim'); G = Over(sleeved(b, 'LowerLeg', .15, .88, .0080))
    for s, sx, L in each(b):
        a, e = L['LowerLeg']; ribbon(g, [G.ray(a + (e - a) * t + V(sx * .02, 0, .5), (0, 0, -1)) for t in np.linspace(.24, .80, 7)], [.002, .012, .008, .002], .004, 'tier_trim', .001)
    gloves(g, b, deep); boots(g, b, 'tier'); g.fit(ankles(b), deep); return g
def sleeved(b, kind, a, z, push): p = b.cut(*halfpipe(b, kind, a, z)); p.relax(10, .5); p.push(push); return p


# ---- helms

def crown(h, y0, top, grow, shape=2.4, back=0.0, n=36, high=.94, k=9):
    """rings from the brow to the crown; back: how far the top leans"""
    out = []
    for t in np.linspace(0, high, k): f = max(0, 1 - t ** shape) ** .5; out.append([V(p[0] * (h.x + grow) / h.x * f, p[1], h.z + (p[2] - h.z) * (h.d + grow) / h.d * f - back * t * t) for p in h.ring(y0 + (top - y0) * t, 0, n)])
    return out
def over(h, y0, top, grow, off, a0, a1, n=12, shape=2.4, back=0.0, x=0.0):
    """from the brow over the crown to the nape"""
    out = []
    for q in np.radians(np.linspace(a0, a1, n)): t = math.sin(q); out.append(V(x, y0 + (top + off - y0) * t, h.z + math.copysign(max(0, 1 - t ** shape) ** .5, math.cos(q)) * (h.d + grow + off) - back * t * t))
    return out
def helm_bronze(b):
    """a cap of four plates with a point, nose guard and cheeks; the chin is free"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r, eye = h.r, h.eye[1]; y0, top = eye + r * 1.6, h.top + .034; R = crown(h, y0, top, .018, 1.75, n=32); shell(g, R, 'tier', top=V(0, top, h.z)); g.lathe([(.020, -.012), (.020, -.004), (.010, .004), (.008, .010), (.012, .016), (.009, .024), (0, .026)], V(0, top, h.z), UP, 12, 'tier_trim')
    ring = h.ring(y0 + .006, .0205, 36)[:-1]; g.sweep(ring, SQUARE(.3), (.010, .026), 'tier_trim', side=None, closed=True)
    rng = np.random.default_rng(4)
    for a in (0, 90, 180, 270):         # the bands that hold the four plates
        way = [R[i][int(a / 360 * 32)] + (D(a) * .0025 + UP * .001) for i in range(len(R))] + [V(0, top + .003, h.z)]; g.sweep(way, SQUARE(.3), (.022, .007), 'tier_trim', side=np.cross(UP, D(a)))
        for i in (2, 4, 6): p = way[i]; o = unit(p - V(0, y0 - .02, h.z)); g.rivet(p + o * .003 + rng.normal(size=3) * .0008, o, .0058 * rng.uniform(.75, 1.25), 'tier', 7)
    for a in range(20, 360, 40): p = h.ring(y0 + .006 + rng.uniform(-.002, .002), .0265, 1, a, a)[0]; g.rivet(p, D(a), .0062 * rng.uniform(.75, 1.25), 'tier', 7)
    g.lathe([(.013, -.001), (.010, .0015), (0, .002)], R[4][5] + unit(R[4][5] - V(0, y0, h.z)) * .0005, unit(R[4][5] - V(0, y0, h.z)), 9, 'tier', tint=.7)
    nose = [V(0, y0 + .012, h.z1 + .024), V(0, eye + r * .2, h.z1 + .029), V(0, eye - r * 1.6, h.z1 + .036), V(0, eye - r * 2.7, h.z1 + .035)]; g.sweep(nose, SQUARE(.3), [(.030, .008), (.017, .008), (.020, .008), (.028, .008)], 'tier', side=(1, 0, 0)); [g.rivet(nose[0] + V(x, .002, .004), (0, .1, 1), .005, 'tier_trim', 7) for x in (-.008, .008)]
    # cheek plates on leather, and mail behind
    for s in (-1, 1):
        rows = [h.ring(y, gr, 6, *((a0, 102) if s > 0 else (-102, -a0))) for y, gr, a0 in ((eye - r * 4.4, .010, 74), (eye - r * 3.7, .012, 60), (eye - r * 2.4, .015, 60), (eye - r * .9, .0175, 66), (y0 - .002, .018, 70))]; shell(g, rows, 'tier', .005, closed=False); g.sweep([rows[i][0 if s > 0 else -1] for i in range(5)] , ROUND(5), .007, 'tier_trim', side=None); p = h.ring(eye - r * 1.7, .0185, 1, s * 86, s * 86)[0]; g.rivet(p, V(s, 0, 0), .009, 'tier_trim')
    J = b.joints; rows, w = [], []
    for t in np.linspace(0, 1, 7):
        y = y0 - (y0 - J[3][1] - .018) * t; rows.append([p + V(0, 0, -.004) + D(a) * .012 * max(0, t - .6) * 2 for p, a in zip(h.ring(y, .013 - .010 * math.sin(min(1, t * 1.2) * math.pi) * .6, 20, 96, 264), np.linspace(96, 264, 21))]); f = max(0, t - .55) * .9; w.append([on('Head', 1 - f) + on('Chest', f)] * 21)
    cloth(g, rows, np.array(w), 'mail', .005, 'mail'); return g
def helm_iron(b):
    """a kettle hat grown together with a bucket: nothing of the face shows"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r, eye = h.r, h.eye[1]; y0, top = eye + r * 2.5, h.top + .024; R = crown(h, y0, top, .022, 3.0, n=28, k=7); shell(g, R, 'tier', top=V(0, top, h.z))
    brim = [[V(math.sin(a) * (h.x + o), y0 + .002 - dr + (.008 * max(0, math.cos(a)) - .006 * math.cos(2 * a)) * (o > .03), h.z + math.cos(a) * (h.d + o)) for a in np.radians(np.linspace(0, 360, 33))] for o, dr in ((.018, -.006), (.030, .002), (.052, .014), (.068, .026))]; cloth(g, brim, on('Head'), 'tier', .006); g.sweep(brim[-1][:-1], ROUND(6), .012, 'tier_trim', side=None, closed=True)
    g.sweep(h.ring(y0 + .016, .0245, 28)[:-1], SQUARE(.3), (.010, .024), 'tier_trim', side=None, closed=True); [g.rivet(h.ring(y0 + .016, .0290, 1, a, a)[0], D(a), .0070, 'tier') for a in range(0, 360, 45)]
    for way, sd in ((over(h, y0, top, .022, .003, 12, 168, 13, 3.0), (1, 0, 0)), ([V(math.copysign(max(0, 1 - math.sin(q) ** 3.0) ** .5, math.cos(q)) * (h.x + .025), y0 + (top + .003 - y0) * math.sin(q), h.z) for q in np.radians(np.linspace(12, 168, 13))], (0, 0, 1))): g.sweep(way, SQUARE(.3), (.026, .008), 'tier_trim', side=sd); [g.rivet(way[i] + unit(way[i] - V(0, y0, h.z)) * .004, way[i] - V(0, y0, h.z), .0068, 'tier') for i in (3, 5, 7, 9)]
    # the bucket: a slit under the brim, breaths, a seam ahead
    s0, s1 = eye - r * .45, eye + r * .80; nose = .022; rows = [h.ring(y, gr, 24, 0, 360, 1, nose * f) for y, gr, f in ((h.chin - .036, .008, .7), (h.chin - .030, .014, .75), (eye - r * 2.6, .0175, 1), (s0, .019, 1))]; shell(g, rows, 'tier'); shell(g, [h.ring(y, .0165, 22, 62, 298) for y in (s0 - .004, y0 + .008)], 'tier', closed=False); shell(g, [h.ring(y, gr, 14, -66, 66, 1, nose * f) for y, gr, f in ((s1 + .001, .0190, .85), (y0 + .010, .0185, .45))], 'tier', closed=False); shell(g, [h.ring(y, .006, 14, -68, 68, 1, .010) for y in (s0 - .012, y0 + .004)], 'soot', closed=False)
    g.sweep(h.ring(s0 - .001, .0205, 24, -66, 66, 1, nose), SQUARE(.3), .012, 'tier_trim', side=UP); g.sweep([V(0, s0, h.z1 + .022 + nose), V(0, eye - r * 2.6, h.z1 + .020 + nose), V(0, h.chin - .032, h.z1 + .012 + nose * .75)], SQUARE(.3), [(.024, .009), (.024, .009), (.028, .009)], 'tier_trim', side=(1, 0, 0)); g.sweep(h.ring(h.chin - .030, .015, 24, 0, 360, 1, nose * .75)[:-1], SQUARE(.3), .013, 'tier_trim', side=UP, closed=True)
    for q in (eye - r * 1.6, eye - r * 3.6, eye - r * 5.2): g.rivet(V(0, q, h.z1 + .025 + nose * (.98 if q > eye - r * 3 else .86) - max(0, eye - r * 2.6 - q) * .10), (0, 0, 1), .006, 'tier')
    for s in (-1, 1):
        for i in range(3):
            for j in range(3 - (i == 2)): p = h.ring(eye - r * (1.9 + 1.05 * i), .0185, 1, s * (20 + 10 * j + 4 * (i % 2)), s * (20 + 10 * j + 4 * (i % 2)), 1, nose)[0]; g.lathe([(.0046, -.001), (.0046, .0014), (0, .0014)], p, D(s * (20 + 10 * j) * .8), 6, 'soot')
        p = V(s * (h.x + .019), eye - r * .1, h.z); g.lathe([(.019, -.002), (.019, .005), (.011, .009), (0, .009)], p, (s, 0, 0), 14, 'tier_trim')
    collar(g, b, 'mail#6A655F', .011); return g
def slit(h, r, eye, top_, wide, narrow, low, nose, grow, n=30):
    """rows of a face plate open in the shape of a T: how far from the middle each row begins"""
    out = []; draw = lambda y: 1 - .13 * smooth(eye - r * 1.2, low, y)
    for y, gr, a0, f in ((low, grow - .008, narrow * .9, .70), (low + .008, grow - .003, narrow, .78), (eye - r * 3.6, grow, narrow, .95), (eye - r * 2.0, grow + .001, narrow, 1), (eye - r * .75, grow + .001, narrow * 1.15, 1), (eye - r * .50, grow + .001, wide * .92, 1), (eye + r * .1, grow, wide, .9), (eye + r * .72, grow, wide * .94, .6), (top_, grow, wide * .92, .3)): out.append((h.ring(y, gr, n, a0, 360 - a0, draw(y), nose * f), a0))
    return [q for q, _ in out]
def helm_steel(b):
    """a barbute: one sheet from crown to chin, open only in a T, with plates down the nape"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r, eye = h.r, h.eye[1]; y0, top = eye + r * 1.15, h.top + .028; grow = .019; R = crown(h, y0, top, grow, 2.2, .010, n=36); shell(g, R, 'tier', top=V(0, top, h.z - .010)); nose = .026
    F = slit(h, r, eye, y0 + .006, 56, 7, h.chin - .026, nose, grow); shell(g, F, 'tier', .006, closed=False); shell(g, [h.ring(y, .007, 16, -72, 72, 1 - .13 * smooth(eye - r * 1.2, h.chin - .026, y), f) for y, f in ((h.chin - .016, .004), (eye - r * 3, .016), (eye - r, .018), (y0 + .010, .006))], 'soot', closed=False)
    brow = [h.ring(y0 + .001, grow + .002, 16, -52, 52, 1, nose * .3)]; edge_ = [q[0] for q in F]; g.sweep([p + V(0, 0, .001) for p in edge_] + brow[0][::-1][1:-1] + [q[-1] + V(0, 0, .001) for q in F][::-1], ROUND(6), .0085, 'tier_trim', side=None)
    # a comb from brow to nape, and a ridge beside it on each side
    ways = over(h, y0, top, grow, .002, 10, 172, 17, 2.2, .010); lift = np.sin(np.linspace(.15, math.pi - .1, 17)) ** .7; g.sweep([p + unit(p - V(0, y0, h.z)) * .010 * k for p, k in zip(ways, lift)], np.array([(1, -1), (.35, .2), (.15, 1), (-.15, 1), (-.35, .2), (-1, -1)]), [(.024, .008 + .030 * k) for k in lift], 'tier_trim', side=(1, 0, 0))
    for s in (-1, 1):
        g.sweep([V(s * .034 * math.sin(q) ** .5, 0, 0) + p * [0, 1, 1] - V(0, .006 * math.sin(q), 0) for q, p in zip(np.radians(np.linspace(24, 160, 9)), over(h, y0, top, grow, .001, 24, 160, 9, 2.2, .010))], ROUND(6), [.002, .007, .008, .007, .002], 'tier', side=None)
        for i in range(4): p = h.ring(eye - r * (2.1 + .85 * i), grow + .0008, 1, s * 27, s * 27, 1 - .13 * smooth(eye - r * 1.2, h.chin - .026, eye - r * (2.1 + .85 * i)), nose * .97)[0]; g.box((.024 - .003 * i, .0050, .004), p, 'soot', turn(UP, s * 32) @ turn((0, 0, 1), s * 8), .001)
        p = V(s * (h.x + grow - .001), eye + r * .3, h.z - .004); g.lathe([(.021, -.002), (.022, .004), (.015, .007), (.008, .012), (0, .013)], p, (s, 0, 0), 16, 'tier_trim')
    g.sweep(h.ring(h.chin - .025, grow - .007, 28, 6, 354, .87, nose * .70), ROUND(6), .010, 'tier_trim', side=None)
    for i in range(3): shell(g, [[p + D(a) * o for p, a in zip(h.ring(y, grow, 13, 108, 252), np.linspace(108, 252, 14))] for y, o in ((eye - r * (3.5 + 1.45 * i), .013 + .007 * i), (eye - r * (1.7 + 1.45 * i), .003 + .004 * i))], 'tier', .004, closed=False); g.sweep([p + D(a) * (.013 + .007 * i) for p, a in zip(h.ring(eye - r * (3.5 + 1.45 * i), grow, 13, 108, 252), np.linspace(108, 252, 14))], ROUND(5), .007, 'tier_trim', side=None)
    collar(g, b, 'mail', .009); return g
def helm_mithril(b):
    """drawn back like a bird's head: wings at the temples, a crest swept over the nape, and a long plume"""
    g = Suit(b); h = Skull(b); g.hang('Head'); r, eye = h.r, h.eye[1]; y0, top = eye + r * 1.25, h.top + .022; grow = .016; back = .022; R = crown(h, y0, top, grow, 2.2, back, n=24, k=7); shell(g, R, 'tier', top=V(0, top, h.z - back)); nose = .034
    # the face: two almond eyes and a narrow opening below them
    draw = lambda y: 1 - .19 * smooth(eye - r * 1.0, h.chin - .030, y); rows = [h.ring(y, gr, 24, a0, 360 - a0, draw(y), nose * f) for y, gr, a0, f in ((h.chin - .034, .006, 4, .95), (h.chin - .008, .012, 5, .95), (eye - r * 2.4, .0155, 5, 1), (eye - r * .85, .0165, 8, 1), (eye - r * .35, .0165, 40, .95), (eye + r * .35, .0165, 57, .8), (eye + r * .75, .016, 60, .6), (y0 + .006, .016, 50, .4))]; shell(g, rows, 'tier', .0055, closed=False); shell(g, [h.ring(y, .006, 14, -70, 70, draw(y), f) for y, f in ((h.chin - .016, .006), (eye - r * 3, .020), (eye - r, .022), (y0 + .010, .006))], 'soot', closed=False)
    brow = h.ring(y0 + .001, grow + .002, 14, -46, 46, 1, nose * .4); brow = [p - UP * .012 * max(0, 1 - abs(p[0]) / .035) for p in brow]; g.sweep([q[0] for q in rows] + brow[::-1] + [q[-1] for q in rows][::-1], ROUND(6), .0070, 'tier_trim', side=None); g.sweep([V(0, y0 + .020, h.z1 + .020), V(0, y0 - .010, h.z1 + .031), V(0, eye - r * .4, h.z1 + .046)], SQUARE(.4), [(.024, .007), (.014, .007), (.003, .004)], 'tier_trim', side=(1, 0, 0)); g.sweep(h.ring(h.chin - .033, .0075, 24, 4, 356, .81, nose * .95), ROUND(5), .008, 'tier_trim', side=None)
    # the crest: a thin blade that leaves the nape
    way = curve([V(0, y0 + .016, h.z1 + .012), V(0, top - .014, h.z + h.d * .62), V(0, top + .024, h.z - .012), V(0, top + .024, h.z0 - .030), V(0, top - .006, h.z0 - .082)], 4); n = len(way); tall = np.interp(np.linspace(0, 1, n), [0, .3, .6, .85, 1], [.008, .034, .046, .030, .004]); g.sweep(way, np.array([(1, -.8), (.8, .8), (0, 1), (-.8, .8), (-1, -.8)]), np.stack([np.interp(np.linspace(0, 1, n), [0, .5, 1], [.010, .012, .003]), tall], 1), 'tier_trim', side=(1, 0, 0))
    # its plume, in locks
    tail = [V(0, top - .008, h.z + h.d * .50), V(0, top + .030, h.z + .012), V(0, top + .038, h.z0 - .006), V(0, top + .004, h.z0 - .064), V(0, top - .068, h.z0 - .094), V(0, top - .155, h.z0 - .092)]; lock = lambda pts, size, mat, tint=1.: g.sweep(curve(pts, 2), ROUND(6), size, mat, side=(1, 0, 0), tint=tint); white, azure = 'cloth#EDEFF6', 'cloth#3A5CC0'
    lock(tail, [(.010, .016), (.034, .044), (.050, .058), (.050, .058), (.034, .044), (.002, .004)], white)
    for sx in (-1, 1):
        for i, (a, e, mat) in enumerate(((0, 0, azure), (.010, -.030, white), (-.008, .034, azure))): lock([p + V(sx * (.010 + .013 * math.sin(k * .62)), .012 * (1 - i) + a, 0) + (V(sx * .010 * i, e * .6, -.5 * abs(e)) if k == len(tail) - 1 else 0) for k, p in enumerate(tail)][i // 2:], [(.006, .008), (.020, .024) if i < 2 else (.004, .006), (.026, .028), (.024, .026), (.018, .020), (.001, .002)][i // 2:], mat, .88 + .06 * i)
    # wings of three feathers at the temples, and scalloped plates down the neck
    for s in (-1, 1):
        c = V(s * (h.x + grow + .001), eye + r * .4, h.z + .010)
        for i, (up, bk, w) in enumerate(((.020, .098, .020), (.044, .088, .022), (.066, .066, .022))): g.sweep(curve([c + V(0, .004 * i, .012), c + V(s * .010, up * .40, -bk * .40), c + V(s * .012, up * .95, -bk * .82), c + V(s * .010, up * 1.25, -bk * 1.08)], 4), SQUARE(.4), [(.007, w * .8), (.007, w * 1.15), (.006, w), (.002, .002)], 'tier_trim' if i != 1 else 'tier', side=(1, 0, 0))
        g.lathe([(.015, -.002), (.017, .006), (.011, .010)], c, (s, 0, 0), 14, 'tier_trim'); g.ball(c + V(s * .007, 0, 0), (.007, .010, .010), 'jewel', n=8)
    for i in range(2):
        A = np.linspace(104, 256, 17); dip = np.abs(np.sin(np.radians((A - 104) / 152 * 180 * 4))) * .008; low = [p + D(a) * (.010 + .010 * i) - UP * d for p, a, d in zip(h.ring(eye - r * (3.9 + 1.7 * i), grow - .004, 16, 104, 256), A, dip)]; shell(g, [low, [p + D(a) * .002 for p, a in zip(h.ring(eye - r * (1.7 + 1.7 * i), grow, 16, 104, 256), A)]], 'tier', .004, closed=False); g.sweep(low, ROUND(5), .006, 'tier_trim', side=None)
    collar(g, b, 'cloth#27418F', .009); return g


# ---- swords. The grip as in gear.py: its middle at 0, half its length H

H = .046
def edge_of(y, w, thick, y0, mat='tier'): return blade([(-a, y0 + q) for a, q in zip(w, y)] + [(a, y0 + q) for a, q in zip(w, y)][::-1], thick, mat)
def handle(s, mat, wire, n=5, r=.024, low=0.0):
    s.sweep([(0, -H - .004 - low, 0), (0, -low * .5, 0), (0, H, 0)], ROUND(10), [(r * .84, r), (r * .76, r * 1.04), (r * .84, r)], mat, side=(1, 0, 0)); [s.lathe([(r * .52, -.0016), (r * .58, 0), (r * .52, .0016)], (0, -H + .010 + i * (2 * H - .02) / (n - 1), 0), UP, 10, wire) for i in range(n)]
def sword_bronze(s):
    """short, with a leaf's waist, a wooden knob and a notch from its first fight"""
    handle(s, 'leather', 'rope', 6); s.ball((0, -H - .016, 0), (.018, .015, .018), 'light_wood', n=12); s.rivet((0, -H - .030, 0), (0, -1, 0), .006, 'tier_trim'); s.sweep([(0, H + .004, -.036), (0, H + .008, 0), (0, H + .004, .036)], SQUARE(.35), [(.016, .012), (.022, .018), (.016, .012)], 'tier_trim', side=(1, 0, 0)); [s.ball((0, H + .004, z), (.009, .009, .009), 'tier_trim', n=8) for z in (-.038, .038)]
    y = np.array([0, .05, .12, .20, .27, .278, .286, .33, .372, .40]); w = np.array([.020, .0175, .0165, .0215, .0255, .0255, .0255, .0225, .012, .001]); q = edge_of(y, w, .011, H + .012); 
    for a in q.at: a[(np.abs(a[:, 1] - (H + .012 + .278)) < .001) & (a[:, 2] > .02), 2] -= .006
    s.put(q); s.sweep([(0, H + .014, 0), (0, H + .20, 0), (0, H + .30, 0)], SQUARE(.4), [(.0125, .008), (.0125, .007), (.004, .002)], 'tier_trim', side=(1, 0, 0)); return [(0, .023), (.45, .022), (.70, .0275), (.90, .019), (1, .006)], .425, 'leather'
def sword_iron(s):
    """a slab with an edge: broad, straight, blunt at the end"""
    handle(s, 'dark_leather', 'leather', 5, .026); s.lathe([(0, -.012), (.022, -.012), (.025, -.006), (.025, .006), (.022, .012), (0, .012)], (0, -H - .020, 0), (1, 0, 0), 8, 'tier_trim'); s.box((.026, .022, .150), (0, H + .010, 0), 'tier_trim', bevel=.005); [s.box((.030, .028, .018), (0, H + .010, z), 'tier_trim', bevel=.004) for z in (-.070, .070)]
    y = np.array([0, .10, .28, .44, .485, .515]); w = np.array([.033, .033, .032, .031, .022, .001]); s.put(edge_of(y, w, .014, H + .020)); s.box((.0165, .34, .014), (0, H + .19, 0), 'tier_trim', bevel=.002); [s.rivet((x * .012, H + .034, z), (x, 0, 0), .005, 'tier') for x in (-1, 1) for z in (-.018, .018)]; return [(0, .037), (.85, .036), (.95, .028), (1, .010)], .555, 'dark_leather'
def sword_steel(s):
    """the longsword of a knight: a cross, a wheel, a long fuller"""
    handle(s, 'cloth#7C1F22', 'tier_trim', 6, .023, .018); s.lathe([(0, -.011), (.012, -.011), (.015, -.006), (.022, -.005), (.023, 0), (.022, .005), (.015, .006), (.012, .011), (0, .011)], (0, -H - .044, 0), (1, 0, 0), 16, 'tier_trim')
    for z in (-1, 1): s.sweep([(0, H + .008, 0), (0, H + .008, z * .050), (0, H + .011, z * .082), (0, H + .012, z * .094)], SQUARE(.4), [(.018, .018), (.013, .012), (.015, .018), (.016, .024)], 'tier_trim', side=(1, 0, 0))
    s.box((.025, .026, .032), (0, H + .010, 0), 'tier_trim', bevel=.006); s.plate([(-.014, 0), (.014, 0), (.010, .030), (0, .042), (-.010, .030)], .015, 'tier_trim', np.stack([V(0, 0, 1), UP, V(-1, 0, 0)], 1), (0, H + .016, 0), .002)
    y = np.array([0, .10, .28, .44, .54, .590]); w = np.array([.0235, .0225, .0205, .0175, .0120, .001]); s.put(edge_of(y, w, .012, H + .016)); s.sweep([(0, H + .05, 0), (0, H + .30, 0), (0, H + .40, 0)], SQUARE(.4), [(.0125, .008), (.0125, .007), (.007, .002)], 'tier_trim', side=(1, 0, 0)); return [(0, .028), (.5, .025), (.85, .020), (1, .006)], .625, 'cloth#5A1A1E'
def sword_mithril(s):
    """slim and long, a swept guard like two wings, a drop of blue in the hilt"""
    handle(s, 'cloth#27418F', 'tier_trim', 7, .021); s.sweep(curve([(0, -H, 0), (0, -H - .016, 0), (0, -H - .034, .006), (0, -H - .046, .020)], 3), ROUND(8), [.018, .026, .018, .002], 'tier_trim', side=None); s.ball((0, -H - .017, 0), (.015, .010, .010), 'jewel', n=10)
    for z in (-1, 1): s.sweep(curve([(0, H + .006, 0), (0, H + .004, z * .030), (0, H + .016, z * .062), (0, H + .046, z * .080), (0, H + .066, z * .070)], 3), SQUARE(.4), [(.016, .016), (.013, .018), (.011, .016), (.008, .010), (.002, .002)], 'tier_trim', side=(1, 0, 0)); s.sweep(curve([(0, H + .010, z * .010), (0, H + .034, z * .026), (0, H + .062, z * .020)], 3), SQUARE(.4), [(.012, .012), (.010, .010), (.002, .002)], 'tier_trim', side=(1, 0, 0))
    s.ball((0, H + .012, 0), (.013, .015, .012), 'jewel', n=10); y = np.array([0, .06, .14, .30, .46, .56, .635]); w = np.array([.0120, .0150, .0165, .0150, .0135, .0105, .001]); s.put(edge_of(y, w, .010, H + .014)); s.sweep(curve([(0, H + .07, 0), (0, H + .13, .003), (0, H + .19, -.003), (0, H + .25, .003), (0, H + .31, -.003), (0, H + .37, 0)], 3), SQUARE(.4), [(.0108, .003), (.0108, .005), (.0108, .004), (.004, .002)], 'tier_trim', side=(1, 0, 0)); return [(0, .021), (.5, .019), (.85, .015), (1, .004)], .672, 'cloth#27418F'
SWORDS = [sword_bronze, sword_iron, sword_steel, sword_mithril]
def sheath(s, t, shape, end, mat):
    """over the blade, from the guard to its point: thick enough for the blade in it, with a mouth, a locket and a tip"""
    u, w = zip(*shape); y0 = H + (.022, .024, .024, .018)[t]; y = lambda q: mix(y0, H + end, q); at = lambda q: float(np.interp(q, u, w)); n = 11; T = .024 if t == 1 else .020; s.sweep([(0, y(q), 0) for q in np.linspace(0, 1, n)], SQUARE(.45), [(T * (1 if q < .9 else .7), 2 * at(q)) for q in np.linspace(0, 1, n)], mat, side=(1, 0, 0))
    def cuff(a, e, more=.005): s.sweep([(0, y(q), 0) for q in np.linspace(a, e, 4)], SQUARE(.4), [(T + .005, 2 * at(q) + more) for q in np.linspace(a, e, 4)], 'tier_trim', side=(1, 0, 0))
    cuff(0, .075)
    if t == 0: cuff(.93, 1.01); [s.sweep([(0, y(q) + d, 0) for d in (-.008, .008)], SQUARE(.4), (T + .006, 2 * at(q) + .006), 'dark_leather', side=(1, 0, 0)) for q in (.32, .40)]; [s.lathe([(.0035, 0), (.002, .001)], (x * T / 2, y(q), z), (x, 0, 0), 5, 'rope') for x in (-1, 1) for q in np.linspace(.50, .88, 7) for z in (-.013, .013)]
    if t == 1: cuff(.30, .35); cuff(.60, .65); cuff(.90, 1.01, .006); [s.rivet((x * (T / 2 + .003), y(q), 0), (x, 0, 0), .007, 'tier') for x in (-1, 1) for q in (.035, .325, .625, .95)]
    if t == 2: cuff(.24, .29); cuff(.82, 1.01, .005); s.sweep([(0, y(.30), 0), (0, y(.81), 0)], SQUARE(.4), (T + .004, .006), 'tier_trim', side=(1, 0, 0)); s.ball((0, y(1.01), 0), (.009, .009, .009), 'tier_trim', n=8)
    if t == 3: cuff(.26, .285); cuff(.72, 1.01, .004); [s.sweep(curve([(x * (T / 2 + .001), y(.30), 0), (x * (T / 2 + .001), y(.40), z * .010), (x * (T / 2 + .001), y(.55), -z * .008), (x * (T / 2 + .001), y(.71), 0)], 4), ROUND(5), .004, 'tier_trim', side=None) for x in (-1, 1) for z in (-1, 1)]
    for q in (.10, .36): s.box((T + .008, .020, 2 * at(q) + .008), (0, y(q), 0), 'dark_leather', bevel=.003)
def weapon_a(t, back):
    def make(b):
        g = Suit(b); s = Shape(); case = SWORDS[t](s)
        if not back: return held(g, b, s)
        sheath(s, t, *case); return carried(g, b, s, back_at(b) + V(-.075, .155, -(.060, .058, .054, .056)[t]), 180 - 38, 90)
    return make

MAKE = {**{f'plate1{t}': f for t, f in enumerate((bronze, iron, steel, mithril))}, **{f'helm1{t}': f for t, f in enumerate((helm_bronze, helm_iron, helm_steel, helm_mithril))}, **{f'sword1{t}{e}': weapon_a(t, bool(e)) for t in range(4) for e in ('', '_back')}}
def one(a):
    to, who, name = a; b = Frame(**WHO[who]); b.who, b.man = who, who == 'm'; g = MAKE[name](b); return who, name, g.save(f'{to}/gear/{name}/rider_{who}.glb'), [q for q in g.behind() if q[2] > .08 and q[1] != 'soot']
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; who = sys.argv[2] if len(sys.argv) > 2 else 'mf'; only = sys.argv[3].split(',') if len(sys.argv) > 3 else [*MAKE]
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain'): paint.pictures(m)
    with Pool(2) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in only]): print(*r, flush=True)
