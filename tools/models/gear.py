"""What the rider wears and wields: python3 gear.py OUT [m|f] [names, by commas]. Three shapes for each way of fighting, in the colours of eight tiers.

    gear/plate1..3, helm1..3, sword1..3      melee:  tiers 0-2, 3-5, 6-7
    gear/hide1..3,  hood1..3, bow1..3        archery
    gear/robe1..3,  hat1..3,  staff1..3      magic
    gear/cape                                 one shape, coloured by the game
    gear/NAME_back                            weapons as they are carried

Materials called tier, tier_trim, hide, hide_trim, robe, robe_trim and jewel take the colour of the tier worn (Game/Dresser.cs). All pieces are cut from, or measured on, the
rider's own body, so each has one file a body. Everything from the neck down is one piece: it stands in for the plain clothes of all slots below the head.
"""
import sys, os, math
import numpy as np
import kit, paint
from scipy.spatial import cKDTree
from kit import Shape, ROUND, SQUARE, V, basis, turn, curve
import person
from person import B, Body, unit, smooth, scatter, skeleton, TURNED, AROUND, tube, Piece
from rider import WHO, TONE, hands, shoes, scalp
from glb import Model

UP = V(0, 1, 0)
def W(**k): return sum(np.eye(21)[B[n.replace('_', '.')]] * v for n, v in k.items())
def on(name, v=1.0): return np.eye(21)[B[name]] * v


class Suit(Shape):
    """a shape whose every corner hangs on bones"""
    def __init__(self, b): super().__init__(); self.b, self.w, self.now = b, [], on('Hips')
    def hang(self, w): self.now = on(w) if isinstance(w, str) else np.asarray(w, float); return self
    def add(self, at, uv, tris, mat, tint=1.0, flip=False, w=None):
        super().add(at, uv, tris, mat, tint, flip); self.w.append(np.broadcast_to(self.now if w is None else w, (len(self.at[-1]), 21))); return self
    def put(self, other, m=None, at=(0, 0, 0), scale=1.0, mirror=False, w=None):
        super().put(other, m, at, scale, mirror); self.w.append(np.broadcast_to(self.now, (len(self.at[-1]), 21)) if w is None else w); return self
    def fit(self, p, mat, trim=None, tint=1.0):
        """a piece cut from the body; its rows with a mark are the trim"""
        q = p.quads; e = np.linalg.norm(p.at[q[:, 1]] - p.at[q[:, 0]], axis=1); u = np.linalg.norm(p.uv[:, 1] - p.uv[:, 0], axis=1); k = np.median(e[u > 1e-6] / u[u > 1e-6]); marked = p.tag[q].min(1) > .5
        for m, name in ((~marked, mat), (marked, trim or mat)):
            if not m.any(): continue
            f, uv = q[m], p.uv[m] * k; c = np.concatenate([f[:, [0, 1, 2]].ravel(), f[:, [0, 2, 3]].ravel()]); U = np.concatenate([uv[:, [0, 1, 2]].reshape(-1, 2), uv[:, [0, 2, 3]].reshape(-1, 2)]); t = np.asarray(tint, float); t = t[c][:, None] * np.ones(3) if t.ndim == 1 and len(t) == len(p.at) else tint
            self.add(p.at[c], U, np.arange(len(c)).reshape(-1, 3), name, t, True, p.W[c]); self.g -= 1
        self.g += 1; return self
    def save(self, file, more=None, body=None, **how):
        """more: further parts, made by a function of the model"""
        how = dict(dict(smooth=50, reach=.07, rays=32, dark=.6, wear=.25), **how); parts = self.made(**how); w = np.concatenate(self.w); M = Model('engine'); skeleton(M, self.b)
        for p in parts:
            i = p.pop('of'); j = np.argsort(-w[i], 1)[:, :4]; x = np.take_along_axis(w[i], j, 1); p.update(at=p['at'] * AROUND, normal=p['normal'] * AROUND, joints=j, weights=x / x.sum(1, keepdims=True), material=paint.material(M, p.pop('mat')))
        name = os.path.basename(file)[:-4]; parts += more(M) if more else []; M.place(M.mesh(parts), name=name, **(dict(body=f'rider_{self.b.who}') if body is None else {})); os.makedirs(os.path.dirname(file), exist_ok=True); M.save(file); return sum(len(p['tris']) for p in parts)


# ---- cutting from the body

def skin(b):
    """the body's own points, without the helpers the base mesh carries: a mask, the points, which way each looks"""
    if not hasattr(b, 'own'): ids = np.unique(b.quads[:, :, 0]); on_ = np.zeros(len(b.at), bool); on_[ids] = True; p = b.piece(on_); b.own = on_; b.shown = (cKDTree(p.at), p.at, p.normals())
    return b.own
def outside(b, p, off, rounds=3):
    """what was smoothed until it sank in is lifted out again, at least so far off the skin"""
    skin(b); tree, P, N = b.shown; rim = np.zeros(len(p.at), bool)
    for ring in p.loops(): rim[ring] = True
    for q in range(rounds):
        d, i = tree.query(p.at, 6, workers=-1); w = 1 / (d + 1e-4); w /= w.sum(1, keepdims=True); n = unit((N[i] * w[..., None]).sum(1)); deep = np.max(np.sum((P[i] - p.at[:, None]) * n[:, None], 2) * (d < d[:, :1] + .012) + np.where(d < d[:, :1] + .012, 0, -9), 1); p.at = p.at + n * np.maximum(0, off + deep)[:, None]
        if q < rounds - 1: p.relax(4, .5)
    return p
def limb(b, kind):
    x = b.at[:, 0]; return np.where(x < 0, b.along(kind + '.L'), b.along(kind + '.R')), b.weight(kind + '.L', kind + '.R')
SIDE = {'UpperArm': ('Shoulder', 'UpperArm', 'LowerArm'), 'LowerArm': ('UpperArm', 'LowerArm', 'Hand'), 'UpperLeg': ('Hips', 'UpperLeg', 'LowerLeg'), 'LowerLeg': ('UpperLeg', 'LowerLeg', 'Foot')}
def sleeve(b, kind, a, z, push, relax=10, rim=.004, wide=.010, flare=(0, 0), hard=True, folds=0.0):
    """a tube round a limb from a to z along it (0 its joint, 1 the next); flare: how far each end stands off"""
    t, _ = limb(b, kind); near = b.weight(*[k + s for k in SIDE[kind] for s in ('.L', '.R') if k != 'Hips'], *(['Hips'] if kind == 'UpperLeg' else [])); arm = near > .5
    if kind in ('UpperArm', 'LowerArm'): arm &= np.abs(b.at[:, 0]) > abs(b.joints[B['UpperArm.L']][0]) * .92
    else: arm &= b.at[:, 1] < b.joints[0][1] + .05
    p = b.cut(np.where(arm, .2, -.2), t - a, z - t); p.relax(relax, .5); u = np.clip((p.of(t) - a) / (z - a), 0, 1); p.push(push + flare[0] * (1 - u) ** 3 + flare[1] * u ** 3 + (folds * scatter(p.at / [1, .5, 1], 4, .06) if folds else 0)); outside(b, p, push * .85 + .001)
    for ring in p.loops():
        if len(ring) < 6: continue
        c = p.at[ring].mean(0); s = 'L' if c[0] < 0 else 'R'; i = B[f'{kind}.{s}']; ax = unit(b.ends[i] - b.joints[i]); far = np.dot(c - b.joints[i], ax) / np.linalg.norm(b.ends[i] - b.joints[i]) > (a + z) / 2; ax = ax if far else -ax; o = p.at[ring] - c; o = unit(o - (o @ ax)[:, None] * ax); p.even(ring, 6)
        p.rim(ring, [o * rim * .6, ax * wide * .15 + o * rim * .4, ax * wide * .85, -o * rim, -ax * wide - o * (push * .75 + rim)], 1)
    if hard:                         # a plate bends nowhere: each side hangs on its one bone
        for s in 'LR': p.W[(p.at[:, 0] < 0) == (s == 'L')] = on(f'{kind}.{s}')
    return p
def trunk(b, low, high, push, arm=.5, relax=40, seed=1, folds=0.0, inside=1.0):
    """round the chest from a height to the neck, without arms"""
    x, y, z = b.at.T; J = b.joints; sh = abs(J[B['UpperArm.L']][0]); neck = J[3][1]; w = b.weight('UpperArm.L', 'UpperArm.R', 'LowerArm.L', 'LowerArm.R', 'Hand.L', 'Hand.R')
    collar = high - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar)
    p = b.cut(y - low, collar, np.minimum(sh * inside - np.abs(x), (arm - w) * .2)); p.relax(6, .5); p.relax(relax, .5, p.of(y) < low + .02); p.push(push + (folds * scatter(p.at / [1, .55, 1], seed, .10) if folds else 0)); return outside(b, p, push * .8 + .001)
def edge(b, p, out=.004, wide=.010, inwards=.012, collar=0.0):
    """rolled rims round the neck, the arms and the waist"""
    for ring in p.loops():
        if len(ring) < 8: continue
        c = p.at[ring].mean(0); p.even(ring, 8 if abs(c[0]) < .03 else 16)
        P = p.at[ring]; c = P.mean(0)
        if abs(c[0]) > .05: ax = V(np.sign(c[0]), 0, 0)
        else: ax = UP if c[1] > b.joints[2][1] else -UP
        o = P - c; o = unit(o - (o @ ax)[:, None] * ax); up = collar if ax[1] > 0 else 0
        p.rim(ring, [o * out * .7, ax * wide * .2 + o * out * .3, ax * (wide * .8 + up) + o * up * .25, -o * out, -ax * (wide + up) - o * inwards], 1)
    return p


# ---- shared: what is under it, gloves, boots, belts

def under(g, b, mat='under', arms=1.0, legs=1.0, push=.0035, gap=None):
    """a close layer from neck to wrist and ankle, so that no joint shows skin"""
    x, y, z = b.at.T; J = b.joints; ta, wa = limb(b, 'LowerArm'); tl, wl = limb(b, 'LowerLeg'); hand = b.weight('Hand.L', 'Hand.R'); foot = b.weight('Foot.L', 'Foot.R', 'Toe.L', 'Toe.R'); neck = J[3][1]
    collar = neck + .012 - .30 * (z - J[3][2]) - y + 1.6 * np.maximum(0, np.hypot(x, np.minimum(z - J[3][2], 0)) - .072); collar = np.where(y > neck + .035, neck - y, collar)
    arm = b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R', 'UpperArm.L', 'UpperArm.R') > .4; out = [] if gap is None else [np.where(arm, .1, np.maximum(gap[0] - y, y - gap[1]))]
    p = b.cut(collar, .5 - hand, np.where(foot > .3, y - .085, .1), *out); p.relax(10, .5); p.push(push); return g.fit(p, mat)
def gloves(g, b, mat, push=.003, trim=None):
    p = hands(b); p.push(push); p.tag[:] = 0; return g.fit(p, mat, trim)
def boots(g, b, mat, push=.002, sole='dark_leather'):
    p, info = shoes(b); p.push(push); y = p.at[p.quads][:, :, 1]; low = y.max(1) < .016; q = Piece(p.at, p.quads[~low], p.uv[~low], p.W); q.tag = np.zeros(len(p.at)); g.fit(q, mat); r = Piece(p.at, p.quads[low], p.uv[low], p.W); r.tag = np.zeros(len(p.at)); return g.fit(r, sole)
def round_at(b, y, grow=0.0, n=28):
    """the trunk's outline at a height: n points, from ahead round by the right"""
    near = skin(b) & (np.abs(b.at[:, 1] - y) < .02) & (b.weight('Hips', 'Spine', 'Chest', 'UpperLeg.L', 'UpperLeg.R') > .6); P = b.at[near][:, [0, 2]]; c = np.array([0, (P[:, 1].min() + P[:, 1].max()) / 2]); a = np.arange(n) * 2 * math.pi / n; d = np.stack([np.sin(a), np.cos(a)], 1)
    r = np.array([((P - c) @ v).max() for v in d]); r = np.convolve(np.r_[r[-2:], r, r[:2]], [.1, .2, .4, .2, .1], 'valid') + grow; Q = c + d * r[:, None] / np.maximum(1, 1); return np.stack([Q[:, 0], np.full(n, y), Q[:, 1]], 1)
def band(g, b, y, high, grow, mat, thick=.006, trim=None, w=None, dip=0.0, part=None, tilt=0.0):
    """a belt or a hoop round the trunk; part: only these degrees, 0 ahead"""
    n = 40; at = round_at(b, y, grow, n); a = np.arange(n) * 360 / n; at[:, 1] -= dip * np.cos(np.radians(a)); closed = part is None
    if not closed: k = [i for i in range(-n, n) if part[0] <= i * 360 / n <= part[1]]; at = at[k]
    g.hang(on('Hips') if w is None else w); c = at.mean(0); c[1] = y; prof = SQUARE(.15); X = [unit((p - V(0, p[1] - y, 0)) - c) for p in at]
    ring = []; m = len(prof)
    for p, o in zip(at, X): t = unit(o * math.cos(tilt) + UP * math.sin(tilt)); u = unit(UP * math.cos(tilt) - o * math.sin(tilt)); ring.append(p + t * prof[:, :1] * thick / 2 + u * prof[:, 1:] * high / 2)
    A = np.array(ring + ring[:1] if closed else ring); k = len(A); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(A.mean(1), axis=0), axis=1))]; U = np.r_[0, np.cumsum(np.linalg.norm(np.diff(np.r_[prof, prof[:1]] * [thick / 2, high / 2], axis=0), axis=1))]; A = np.concatenate([A, A[:, :1]], 1); T = []
    for i in range(k - 1):
        for j in range(m): q = i * (m + 1) + j; T += [(q, q + 1, q + m + 2), (q, q + m + 2, q + m + 1)]
    uv = np.stack([np.broadcast_to(L[:, None], (k, m + 1)), np.broadcast_to(U[None], (k, m + 1))], -1); T = np.array(T); a, bb, cc = A.reshape(-1, 3)[T[0]]; flip = np.dot(np.cross(bb - a, cc - a), A[0, 0] - A[0].mean(0)) < 0; g.add(A.reshape(-1, 3), uv.reshape(-1, 2), T, mat, 1.0, flip)
    if not closed:
        for e in (0, k - 1): P = A[e, :m]; f = [(0, j, j + 1) for j in range(1, m - 1)]; o = np.cross(P[1] - P[0], P[2] - P[0]) @ (A[e].mean(0) - A[1 if e == 0 else k - 2].mean(0)); g.add(P, P[:, :2], f, mat, 1.0, o < 0)
    return at
def buckle(g, b, y, grow, mat='tier_trim', size=(.040, .034)):
    p = round_at(b, y, grow, 28)[0]; w, h = size; g.sweep([p + V(x * w / 2, q * h / 2, .004) for x, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .007, mat, side=(0, 0, 1), closed=True); g.box((.006, h * .8, .005), p + V(0, 0, .007), mat, bevel=.001)
def dome(g, at, out, along, size, mat, trim, n=16, part=.5, spikes=0):
    """a shoulder or knee plate: a bent shield round `out`, long axis `along`"""
    q = Shape(); w, l, h = size; R, T, U_ = 9, n, []
    for i in range(R):
        f = i / (R - 1) * part * math.pi
        for j in range(T + 1): a = 2 * math.pi * j / T; U_.append((math.sin(f) * math.cos(a) * w, math.sin(f) * math.sin(a) * l, math.cos(f) * h))
    A = np.array(U_); t = []
    for i in range(R - 1):
        for j in range(T): k = i * (T + 1) + j; t += [(k, k + T + 2, k + 1), (k, k + T + 1, k + T + 2)]
    t = np.array(t); a, b_, c = A[t[T * 2 + 2]]; q.add(A, A[:, :2], t, mat, 1.0, np.dot(np.cross(b_ - a, c - a), a) < 0); q.add(A * .93, A[:, :2], t, mat, .45, np.dot(np.cross(b_ - a, c - a), a) > 0); rim = A[(R - 1) * (T + 1):][:-1]; q.sweep(rim, ROUND(6), .009, trim, side=None, closed=True)
    z = unit(np.array(out, float)); y = np.array(along, float); y = unit(y - z * (y @ z)); m = np.stack([np.cross(y, z), y, z], 1); return g.put(q, m, at)


# ---- plate

def plate(b, k):
    g = Suit(b); J = b.joints; hip = J[0][1]; under(g, b, 'mail' if k < 3 else 'under', push=.004, gap=(hip - .135, hip + .045) if k < 3 else None); chest = J[2][1]; sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T
    # what one sits on is padded cloth, drawn tight over the seat
    if k < 3:
        seat = b.cut(hip + .058 - y, y - (hip - .15), .5 - b.weight('Hand.L', 'Hand.R', 'LowerArm.L', 'LowerArm.R')); seat.relax(12, .5); q = seat.at; d = np.abs(q[:, 0]); back = q[:, 2] < J[0][2] - .02
        for i in np.nonzero(back & (d < .045))[0]: near = back & (np.abs(q[:, 1] - q[i, 1]) < .012) & (d > .035) & (d < .060); q[i, 2] = min(q[i, 2], q[near, 2].min() + .10 * max(0, .045 - d[i])) if near.any() and q[i, 1] > hip - .10 else q[i, 2]
        seat.relax(10, .5); seat.push(.0085); g.fit(seat, 'cloth#34343C')
    # breast and back: ridge and swell ahead
    p = trunk(b, hip + .055, J[3][1] - .012, .013, relax=70, inside=.97); f = smooth(.0, .06, p.at[:, 2]) * smooth(hip + .05, chest, p.at[:, 1]); q = np.abs(p.at[:, 0]); p.at[:, 2] += f * (.010 * np.exp(-(q / .05) ** 2) + (.007 if k > 1 else .003) * np.maximum(0, 1 - q / .018)); edge(b, p, .0045, .012, .014, .010 * (k - 1)); g.fit(p, 'tier', 'tier_trim')
    g.hang(W(Chest=.7, Spine=.3)); front = lambda yy, xx: p.at[np.argmin(np.hypot(p.at[:, 0] - xx, p.at[:, 1] - yy) - p.at[:, 2] * .5)]
    if k == 2:                       # a chevron
        for s in (-1, 1): g.sweep([front(chest + .13 - .5 * u, s * u) + V(0, 0, .004) for u in np.linspace(.004, sh * .62, 6)], SQUARE(.3), (.015, .005), 'tier_trim', side=(0, 0, 1))
    if k == 3:                       # ribs of the beast, and its eye
        for i in range(4):
            for s in (-1, 1): h = chest + .105 - i * .038; g.sweep(curve([front(h, s * .010) + V(0, 0, .005), front(h - .008, s * .045) + V(0, 0, .007), front(h + .016, s * (.088 - i * .008)) + V(0, 0, .004)], 4), ROUND(6), [.013, .011, .003], 'tier_trim', side=None)
        g.ball(front(chest + .125, 0) + V(0, 0, .008), (.018, .022, .010), 'tier_trim', n=12)
    # hoops below it, then a plate for each thigh
    for i in range(2 + (k > 1)): band(g, b, hip + .058 - i * .026, .034, .013 + .004 * i, 'tier', .006, w=W(Hips=.8, Spine=.2) if i == 0 else on('Hips'), tilt=-.18)
    band(g, b, hip + .070, .024, .017, 'dark_leather', .007, w=W(Hips=.5, Spine=.5)); g.hang(W(Hips=.5, Spine=.5)); buckle(g, b, hip + .070, .021)
    for s, sx in (('L', -1), ('R', 1)):
        a, e = J[B['UpperLeg.' + s]], b.ends[B['UpperLeg.' + s]]; d = unit(e - a); r = .078 * b.k / .0945; out = unit(V(sx * .35, 0, 1)); g.hang(on('UpperLeg.' + s)); L = np.linalg.norm(e - a)
        # knee: a cup with a wing on the outside
        dome(g, e + V(0, .004, .012), V(sx * .12, .05, 1), d, (.053, .058, .052), 'tier', 'tier_trim'); g.hang(W(**{'UpperLeg_' + s: .5, 'LowerLeg_' + s: .5})); dome(g, e + V(sx * .044, 0, -.004), V(sx, 0, .1), d, (.030, .034, .016), 'tier_trim', 'tier')
        # shoulder: plates over one another
        a, e = J[B['UpperArm.' + s]], b.ends[B['UpperArm.' + s]]; d = unit(e - a); o = unit(V(sx, .75, 0)); big = 1 + .13 * (k - 1); n = 2 + (k > 1)
        for i in range(n)[::-1]: g.hang(W(**{'Shoulder_' + s: .45 - .2 * i, 'UpperArm_' + s: .55 + .2 * i})); dome(g, a + d * (.004 + .030 * i) - o * .022 + UP * .004, unit(o + d * (.18 + .30 * i)), V(0, 0, 1), (.062 * big * (1 - .06 * i), .078 * big * (1 - .05 * i), .070 * big), 'tier', 'tier_trim')
        if k == 3:
            g.hang(W(**{'Shoulder_' + s: .45, 'UpperArm_' + s: .55}))
            for i, zz in enumerate((-.040, 0, .040)): c = a - o * .022 + unit(o + d * .1 + V(0, 0, zz * 12)) * .078; g.sweep(curve([c - o * .02, c + o * .035, c + o * .070 + UP * .022 - V(0, 0, 0)], 4), ROUND(8), [.026, .018, .002], 'tier_trim', side=None)
        elif k == 2: g.hang(W(**{'Shoulder_' + s: .45, 'UpperArm_' + s: .55})); g.ball(a + o * .056 + d * .006, .013, 'tier_trim', n=10)
        a, e = J[B['LowerArm.' + s]], b.ends[B['LowerArm.' + s]]; g.hang(W(**{'UpperArm_' + s: .5, 'LowerArm_' + s: .5})); back = unit(np.cross(np.cross(unit(e - a), unit(J[B['UpperArm.' + s]] - a)), unit(e - a)) * -1 + V(sx * .5, 0, -.8)); dome(g, a + back * .006, back, unit(e - a), (.038, .040, .040), 'tier', 'tier_trim')
        h, ah, ac, pm = b.palm[s]; g.hang('Hand.' + s); dome(g, h + ah * .040 - pm * .012, -pm, ah, (.034, .042, .016), 'tier', 'tier_trim', 12)
        # boots of plates
        if k > 1: a, bl = J[B['Foot.' + s]], J[B['Toe.' + s]]; g.hang('Foot.' + s); [dome(g, V(a[0], .046 - i * .006, 0) + (V(0, 0, a[2]) * (1 - f) + V(0, 0, bl[2]) * f) + V((bl[0] - a[0]) * f, 0, 0), V(0, 1, .35), V(0, .0, 1), (.040, .030, .026), 'tier', 'tier_trim', 12) for i, f in enumerate((.25, .60, .95))]
    g.fit(sleeve(b, 'UpperArm', .30, .80, .008), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerArm', .20, .84, .008, flare=(.004, .002)), 'tier', 'tier_trim'); g.fit(sleeve(b, 'UpperLeg', .22, .84, .009, 16), 'tier', 'tier_trim'); g.fit(sleeve(b, 'LowerLeg', .14, .84, .008, flare=(.004, .004)), 'tier', 'tier_trim')
    gloves(g, b, 'dark_leather'); boots(g, b, 'tier'); return g


# ---- leather

def hide(b, k):
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'under', push=.004); sh = abs(J[B['UpperArm.L']][0]); x, y, z = b.at.T
    t, _ = limb(b, 'UpperArm'); g.fit(sleeve(b, 'UpperArm', .06, .92, .0055, 6, .0025, .006, hard=False, folds=.0018), 'white_cloth' if k == 1 else 'under', 'hide')
    p = trunk(b, hip + .045, J[3][1] - .004, .008, relax=40, folds=.0012, inside=1.0); edge(b, p, .003, .008, .008, .010 if k > 1 else 0); g.fit(p, 'hide', 'hide_trim'); g.hang(W(Chest=.7, Spine=.3)); front = lambda yy, xx: p.at[np.argmin(np.hypot(p.at[:, 0] - xx, p.at[:, 1] - yy) - p.at[:, 2] * .5)]
    # laced ahead
    for i in range(5):
        h = chest + .13 - i * .036
        for s in (-1, 1): g.sweep([front(h, s * .014) + V(0, 0, .003), front(h - .014, 0) + V(0, 0, .006), front(h - .028, -s * .014) + V(0, 0, .003)], ROUND(5), .004, 'rope', side=None); g.rivet(front(h, s * .017) + V(0, 0, .001), (0, 0, 1), .0045, 'brass')
    if k > 1:                        # scales in rows over the chest and the back, few and large
        at = [(q, n) for q, n in zip(p.at, p.normals())]; P, N = np.array([a for a, _ in at]), np.array([n for _, n in at])
        for r in range(4 if k == 2 else 5):
            h = chest + .105 - r * .040
            for a in np.arange(0, 360, 24) + 12 * (r % 2):
                d = V(math.sin(math.radians(a)), 0, math.cos(math.radians(a)))
                if abs(d[2]) < .45 or d[2] > .97: continue
                m = np.abs(P[:, 1] - h) < .02; i = np.nonzero(m)[0][np.argmax((P[m] - [0, 0, J[2][2]]) @ d)]; c, n = P[i], N[i]
                if abs(c[0]) > sh * .80: continue
                M = basis(n, np.cross(UP, n)); g.plate([(-.018, .016), (-.018, -.006), (0, -.030), (.018, -.006), (.018, .016)][::-1], .005, 'hide_trim' if k == 3 and r == 0 else 'hide', M @ turn((1, 0, 0), -10), c + n * .003 + UP * .0, .0015, tint=.80 + .2 * ((a / 24 + r) % 3 / 2), bulge=.003)
    # belt, skirt of strips, pouches
    for i, a in enumerate(np.linspace(-150, 150, 11) if True else []):
        q = round_at(b, hip + .030, .012, 72)[int(round(a / 5)) % 72]; d = unit(V(q[0], 0, q[2] - J[0][2])); s = 'L' if q[0] < 0 else 'R'; f = .30 + .45 * max(0, d[2]) * min(1, abs(q[0]) / .05); g.hang(on('Hips', 1 - f) + on('UpperLeg.' + s, f)); L = .105 + .02 * (k - 1); M = basis(d, np.cross(UP, d))
        g.sweep([q + UP * .018, q - UP * L * .5 + d * .012, q - UP * L * .92 + d * .016, q - UP * L + d * .016], SQUARE(.12), [(.044, .006), (.047, .006), (.043, .006), (.020, .005)], 'hide', side=np.cross(UP, d), tint=.86 + .14 * (i % 2)); g.rivet(q - UP * L * .72 + d * .019, d, .006, 'hide_trim' if k > 1 else 'brass')
    band(g, b, hip + .052, .034, .016, 'dark_leather', .008, w=W(Hips=.7, Spine=.3)); buckle(g, b, hip + .052, .021, 'brass')
    for s, sx in (('L', -1), ('R', 1)):
        q = round_at(b, hip + .035, .026, 72)[(18 * sx) % 72] + V(0, 0, -.02); g.hang(W(Hips=.75, **{'UpperLeg_' + s: .25})); g.box((.030, .055, .060), q, 'leather', turn(UP, 0), .010); g.box((.034, .024, .064), q + UP * .022, 'dark_leather', bevel=.008); g.rivet(q + V(sx * .018, .012, 0), (sx, 0, 0), .006, 'brass')
        a, e = J[B['UpperArm.' + s]], b.ends[B['UpperArm.' + s]]; d = unit(e - a); o = unit(V(sx, .75, 0))
        for i in range(k)[::-1]: g.hang(W(**{'Shoulder_' + s: .45 - .15 * i, 'UpperArm_' + s: .55 + .15 * i})); dome(g, a + d * (.004 + .026 * i) - o * .022, unit(o + d * (.2 + .3 * i)), V(0, 0, 1), (.054 + .004 * k, .066 + .004 * k, .062), 'hide', 'hide_trim')
        if k == 3: g.hang(W(**{'Shoulder_' + s: .45, 'UpperArm_' + s: .55})); [g.sweep(curve([a + o * .030 + V(0, 0, zz), a + o * .058 + V(0, 0, zz * 1.2), a + o * .078 + V(0, .012, zz * 1.2 - .012)], 3), ROUND(7), [.018, .012, .002], 'bone', side=None) for zz in (-.030, .004, .036)]
        e = b.ends[B['UpperLeg.' + s]]; g.hang(on('UpperLeg.' + s)); (dome(g, e + V(0, .004, .008), V(sx * .1, .05, 1), UP, (.044, .050, .046), 'hide', 'hide_trim') if k > 1 else None)
    # trousers with folds, tall boots, bracers with straps
    tl, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), .55 - tl, hip + .07 - y); q.relax(10, .5); q.push(.0070 + .0020 * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, .0062); g.fit(q, 'leather' if k == 1 else 'dark_leather')
    g.fit(sleeve(b, 'LowerLeg', .26, .86, .010, 14, .004, .014, (.006, 0)), 'hide', 'hide_trim'); g.fit(sleeve(b, 'LowerArm', .28, .88, .007, 10, .0025, .008), 'hide', 'hide_trim')
    for s in 'LR':
        i = B['LowerArm.' + s]; d = b.ends[i] - b.joints[i]; g.hang('LowerArm.' + s)
        for f in (.42, .72): ringed(g, b, 'LowerArm.' + s, f, .0095, .010, 'dark_leather')
        for f in (.45, .72): g.hang('LowerLeg.' + s); ringed(g, b, 'LowerLeg.' + s, f, .0125, .012, 'dark_leather')
    gloves(g, b, 'dark_leather'); boots(g, b, 'hide'); return g
def ringed(g, b, bone, f, off, wide, mat, n=18):
    """a strap round a limb"""
    i = B[bone]; a, e = b.joints[i], b.ends[i]; d = unit(e - a); c = a + (e - a) * f; near = skin(b) & (np.abs((b.at - c) @ d) < .024) & (b.W[:, i] > .5); P = b.at[near]; m = P.mean(0); s = unit(np.cross(d, (0, 0, 1))); u = np.cross(s, d); an = np.arange(n) * 2 * math.pi / n; way = []
    for q in an: v = s * math.cos(q) + u * math.sin(q); way.append(m + v * (((P - m) @ v).max() + off))
    ring = np.array(way); prof = SQUARE(.2); A = []
    for p in ring: o = unit(p - m - d * ((p - m) @ d)); A.append(p + o * prof[:, :1] * .0035 + d * prof[:, 1:] * wide / 2)
    A = np.array(A + A[:1]); A = np.concatenate([A, A[:, :1]], 1); k = len(prof); T = [t for x in range(n) for j in range(k) for t in ((x * (k + 1) + j, x * (k + 1) + j + 1, (x + 1) * (k + 1) + j + 1), (x * (k + 1) + j, (x + 1) * (k + 1) + j + 1, (x + 1) * (k + 1) + j))]; F = A.reshape(-1, 3); a0, b0, c0 = F[T[0][0]], F[T[0][1]], F[T[0][2]]; out = np.dot(np.cross(b0 - a0, c0 - a0), F[T[0][0]] - A[0].mean(0)) < 0
    g.add(F, np.stack([np.repeat(np.arange(n + 1) * .012, k + 1), np.tile(np.arange(k + 1) * .004, n + 1)], 1), T, mat, 1.0, out)


# ---- robes

def cloth(g, rows, w, mat, thick=.004, trim=None, sides=False, tint=None):
    """a sheet given as rows of points (n x m x 3), with a back of its own and a border below, and beside it with sides; w: n x m x 21"""
    R = np.array(rows, float); n, m = R.shape[:2]; w = np.asarray(w, float); many = w.shape[-1] if w.ndim else 1; w = np.broadcast_to(w, (n, m, many)); gx, gy = np.gradient(R, axis=0), np.gradient(R, axis=1); N = unit(np.cross(gx, gy)); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).mean(1))]; U = np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).mean(0))]
    uv = np.stack(np.broadcast_arrays(U[None], L[:, None]), -1); I = np.arange(n * m).reshape(n, m); f = lambda r0, r1: np.concatenate([np.stack([I[r0:r1 - 1, :-1], I[r0:r1 - 1, 1:], I[r0 + 1:r1, 1:]], -1).reshape(-1, 3), np.stack([I[r0:r1 - 1, :-1], I[r0 + 1:r1, 1:], I[r0 + 1:r1, :-1]], -1).reshape(-1, 3)])
    t = f(0, n); a, b, c = R.reshape(-1, 3)[t[0]]; s = np.sign(np.dot(np.cross(b - a, c - a), N[0, 0])); Tn = np.ones((n * m, 3)) if tint is None else np.repeat(np.asarray(tint).reshape(-1, 1), 3, 1); cut = n - 2 if trim else n
    for side in (1, -1):
        every = f(0, n); col = np.tile(np.tile(np.arange(m - 1), n - 1), 2); row = np.tile(np.repeat(np.arange(n - 1), m - 1), 2); border = (row >= cut - 1) | (sides & ((col == 0) | (col == m - 2)))
        for few, k in ((every[~border], mat), (every[border], trim)):
            if k and len(few): g.add((R + N * side * thick / 2).reshape(-1, 3), uv.reshape(-1, 2), few, k, Tn if side > 0 else Tn * .72, (side * s) < 0, w.reshape(-1, many))
    rim = np.r_[I[0], I[1:, -1], I[-1, -2::-1], I[-2:0:-1, 0]]; P = R.reshape(-1, 3)[rim]; Q = N.reshape(-1, 3)[rim]; k = len(rim); A = np.concatenate([P + Q * thick / 2, P - Q * thick / 2]); T = [q for i in range(k) for q in ((i, (i + 1) % k, k + (i + 1) % k), (i, k + (i + 1) % k, k + i))]; a, b, c = A[T[0][0]], A[T[0][1]], A[T[0][2]]
    g.add(A, A[:, :2], T, trim or mat, 1.0, False, np.concatenate([w.reshape(-1, many)[rim]] * 2))
def robe(b, k):
    g = Suit(b); J = b.joints; hip = J[0][1]; chest = J[2][1]; under(g, b, 'under', push=.004); x, y, z = b.at.T
    p = trunk(b, hip + .03, J[3][1] + .002, .010, relax=50, folds=.0030, seed=6); f = smooth(hip + .12, hip + .03, p.at[:, 1]); p.push(.006 * f); edge(b, p, .003, .010, .008, .012 * k); g.fit(p, 'robe', 'robe_trim'); front = lambda yy, xx: p.at[np.argmin(np.hypot(p.at[:, 0] - xx, p.at[:, 1] - yy) - p.at[:, 2] * .5)]
    g.hang(W(Chest=.6, Spine=.4)); 
    for s in (-1, 1): g.sweep([front(h, s * .012) + V(0, 0, .003) for h in np.linspace(J[3][1] - .030, hip + .075, 9)], SQUARE(.2), (.018, .005), 'robe_trim', side=(1, 0, 0))
    # wide sleeves
    g.fit(sleeve(b, 'UpperArm', .04, .98, .010, 14, .002, .004, hard=False, folds=.0025), 'robe', 'robe')
    for s, sx in (('L', -1), ('R', 1)):
        i = B['LowerArm.' + s]; a, e = b.joints[i], b.ends[i]; d = unit(e - a); L = np.linalg.norm(e - a); u = unit(np.cross(d, V(1, 0, 0))); v = np.cross(u, d); down = unit(V(0, -1, 0) - d * (-d[1])); rows = []; n = 21
        for f, r in ((-.10, .043), (.15, .041), (.40, .046), (.62, .054), (.78, .061), (.86, .064), (.90, .065)):
            rows.append([a + d * L * f + (u * math.cos(q) + v * math.sin(q)) * r * (1 + .05 * math.sin(q * 5) * f) + down * (r - .040) * 1.3 for q in np.linspace(0, 2 * math.pi, n)])
        cloth(g, rows, np.array([[on('UpperArm.' + s, .5) + on('LowerArm.' + s, .5) if j == 0 else on('LowerArm.' + s)] for j in range(7)]), 'robe', .004, 'robe_trim')
    # the skirt: two panels before the thighs, long tails behind, open at the sides for the saddle
    for s, sx in (('L', -1), ('R', 1)):
        rows, w = [], []
        for j, t in enumerate(np.linspace(0, 1, 7)):
            yy = hip + .045 - t * .225; r = round_at(b, max(yy, hip - .06), .014 + .018 * t, 72); K = [int(q) % 72 for q in np.linspace(1, 17, 7) * sx]; row = [V(r[q][0], yy, r[q][2]) for q in K]; rows.append(row if sx > 0 else row[::-1]); f = min(.96, .35 + 1.0 * t); w.append([on('Hips', 1 - f) + on('UpperLeg.' + s, f)] * 7)
        cloth(g, rows, np.array(w), 'robe', .004, 'robe_trim')
        rows, w = [], []
        for j, t in enumerate(np.linspace(0, 1, 9)):
            yy = hip + .045 - t * (.36 + .03 * k); r = round_at(b, max(yy, hip - .05), .014 + .030 * t, 72); K = [int(q) % 72 for q in np.linspace(19, 35.5, 7) * sx]; row = [V(r[q][0] * (1 + .15 * t), yy, r[q][2] - .035 * t + .006 * math.sin(q * 1.3 + t * 3) * t) for q in K]; rows.append(row if sx > 0 else row[::-1]); f = .28 * t; w.append([on('Hips', 1 - f) + on('UpperLeg.' + s, f)] * 7)
        cloth(g, rows, np.array(w), 'robe', .004, 'robe_trim')
    band(g, b, hip + .058, .036, .021, 'robe_trim', .008, w=W(Hips=.6, Spine=.4)); g.hang(W(Hips=.6, Spine=.4)); buckle(g, b, hip + .058, .026, 'gold', (.044, .040)); q = round_at(b, hip + .058, .026, 28)[2]; g.sweep(curve([q, q - UP * .05 + V(0, 0, .008), q - UP * .11 + V(.004, 0, .010)], 4), ROUND(6), .009, 'rope', side=None); g.ball(q - UP * .118 + V(.004, 0, .010), (.010, .016, .010), 'rope', n=8)
    # mantle over the shoulders
    n = 41; rows, w = [], []; sh = abs(J[B['UpperArm.L']][0]); c0 = V(0, J[3][1] + .008, J[3][2] - .004)
    for j, t in enumerate(np.linspace(0, 1, 7 if k > 1 else 6)):
        row, ww = [], []
        for a in np.linspace(-172, 172, n) * math.pi / 180:
            d = V(math.sin(a), 0, math.cos(a)); rx, rz = .058 + (sh * 1.02 + .035 - .058) * t ** .8, .060 + (.070 + .012 * k) * t ** .8; drop = (.020 + (.075 + .018 * k) * t ** 1.8) * (1 if abs(d[0]) < .7 else .92) + (.022 * abs(math.cos(a)) + .010 * (k > 1) * math.cos(a * 8)) * t; lift = .012 * max(0, abs(d[0]) - .3) * t
            row.append(c0 + V(d[0] * rx, -drop + lift, d[2] * rz + .006)); f = np.clip((abs(d[0]) * rx - sh * .55) / (sh * .6), 0, 1); s = 'L' if d[0] < 0 else 'R'; ww.append(on('Chest', 1 - f) + on('Shoulder.' + s, f * .6) + on('UpperArm.' + s, f * .4))
        rows.append(row); w.append(ww)
    cloth(g, rows, np.array(w), 'robe' if k < 3 else 'robe', .005, 'robe_trim'); g.hang('Chest'); q = c0 + V(0, -.040, .075); g.ball(q + V(0, -.004, .002), (.016, .018, .009), 'jewel' if k > 1 else 'gold', n=12); g.lathe([(.020, -.002), (.024, 0), (.024, .005), (.017, .007)], q + V(0, -.004, 0), (0, 0, 1), 16, 'gold')
    if k == 3:
        for s, sx in (('L', -1), ('R', 1)):
            a = J[B['UpperArm.' + s]]; g.hang(W(**{'Shoulder_' + s: .6, 'UpperArm_' + s: .4})); o = unit(V(sx, .9, 0)); [g.sweep(curve([a + o * .040 + V(0, 0, zz), a + o * .075 + V(0, .010, zz * 1.3), a + o * .095 + V(0, .045, zz * 1.4)], 4), SQUARE(.5), [(.020, .012), (.015, .009), (.002, .002)], 'gold', side=(0, 0, 1)) for zz in (-.028, .010)]; g.ball(a + o * .052 + V(0, 0, -.008), .014, 'jewel', n=10)
    tl, _ = limb(b, 'LowerLeg'); leg = b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R', 'LowerLeg.L', 'LowerLeg.R', 'Spine') > .5; q = b.cut(np.where(leg, .2, -.2), .84 - tl, hip + .06 - y); q.relax(12, .5); q.push(.0065 + .0022 * scatter(q.at / [1, .45, 1], 8, .07)); outside(b, q, .0062); g.fit(q, 'robe', None, .62)
    g.fit(sleeve(b, 'LowerLeg', .45, .90, .011, 12, .003, .010, (.004, 0)), 'robe_trim' if k == 3 else 'leather', 'robe_trim'); gloves(g, b, 'robe_trim' if k > 1 else 'leather', .002); boots(g, b, 'leather' if k == 1 else 'dark_leather'); return g


# ---- on the head

class Skull:
    """measures of the head: its middle at the brow, half its width, half its depth, its crown"""
    def __init__(self, b):
        eye = (b.eyes['L'][0] + b.eyes['R'][0]) / 2; self.eye, self.r = eye, b.eyes['L'][1]; P = b.at[(b.weight('Head') > .8)]; P = P[np.isfinite(P[:, 0])]; skin = np.unique(b.quads[:, :, 0]); P = b.at[skin][b.weight('Head')[skin] > .8]; top = P[P[:, 1] > eye[1] + .01]; self.top = P[:, 1].max(); self.x = np.abs(top[:, 0]).max(); self.z0, self.z1 = top[:, 2].min(), top[:, 2].max(); self.z = (self.z0 + self.z1) / 2; self.d = (self.z1 - self.z0) / 2; self.chin = P[(np.abs(P[:, 0]) < .02) & (P[:, 2] > self.z)][:, 1].min(); self.c = V(0, eye[1], self.z)
    def ring(self, y, grow, n=32, a0=0, a1=360, squeeze=1.0, front=0.0):
        """an oval at a height; grow in metres beyond the skull at the brow"""
        return [V(math.sin(a) * (self.x + grow) * squeeze, y, self.z + math.cos(a) * (self.d + grow) * (squeeze if math.cos(a) < 0 else squeeze) + front * max(0, math.cos(a)) ** 2) for a in np.radians(np.linspace(a0, a1, n + 1))]
def shell(g, rows, mat, thick=.006, tint=1.0, closed=True, top=None):
    """rows of points from below up, with an inner side; top: a point that closes it"""
    R = np.array(rows, float)
    if top is not None: R = np.concatenate([R, np.broadcast_to(np.asarray(top, float), (1, *R.shape[1:]))])
    n, m = R.shape[:2]; c = R.reshape(-1, 3).mean(0); gx, gy = np.gradient(R, axis=0), np.gradient(R, axis=1); N = np.cross(gx, gy)
    if top is not None: N[-1] = V(0, 1, 0) * np.sign((N[1] * (R[1] - c)).sum())
    N = unit(N); N *= np.sign((N * (R - c)).sum()); I = np.arange(n * m).reshape(n, m); t = np.concatenate([np.stack([I[:-1, :-1], I[:-1, 1:], I[1:, 1:]], -1).reshape(-1, 3), np.stack([I[:-1, :-1], I[1:, 1:], I[1:, :-1]], -1).reshape(-1, 3)]); P = R.reshape(-1, 3); Q = N.reshape(-1, 3)
    s = np.sign((np.cross(P[t[:, 1]] - P[t[:, 0]], P[t[:, 2]] - P[t[:, 0]]) * Q[t].mean(1)).sum()); U = np.stack(np.broadcast_arrays(np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=1), axis=2).max(0))][None], np.r_[0, np.cumsum(np.linalg.norm(np.diff(R, axis=0), axis=2).max(1))][:, None]), -1).reshape(-1, 2)
    g.add(P, U, t, mat, tint, s < 0); g.add(P - Q * thick, U, t, mat, np.asarray(tint) * .5, s > 0)
    e = [I[0]] + ([] if closed else [np.r_[I[:, 0]], np.r_[I[:, -1]]]) + ([] if top is not None else [I[-1]])
    for r in e:
        k = len(r); A = np.concatenate([P[r], P[r] - Q[r] * thick]); T = np.array([q for i in range(k - 1) for q in ((i, i + 1, k + i + 1), (i, k + i + 1, k + i))]); other = P[I[min(1, n - 1)]] if r is e[0] else P; f = np.cross(A[T[:, 1]] - A[T[:, 0]], A[T[:, 2]] - A[T[:, 0]]); out = (f @ np.ones(3) * 0 + np.einsum('ij,ij->i', f, A[T].mean(1) - c)).sum(); g.add(A, A[:, :2], T, mat, tint, out < 0)
def bowl(g, h, mat, grow=.016, low=.010, a=0, n=36, ridge=0.0, high=.018):
    """a cap from above the brow to the crown"""
    y0 = h.eye[1] + h.r + low; rows = []; top = h.top + high
    for t in np.linspace(0, .94, 9): f = math.sqrt(max(0, 1 - t ** 2.4)); rows.append([p + V(0, 0, 0) for p in h.ring(y0 + (top - y0) * t, 0, n)]); rows[-1] = [V(p[0] * (h.x + grow) / h.x * f, p[1], h.z + (p[2] - h.z) * (h.d + grow) / h.d * f) for p in rows[-1]]
    shell(g, rows, mat, top=V(0, top, h.z)); return y0, top
def helm(b, k):
    g = Suit(b); h = Skull(b); g.hang('Head'); r = h.r; eye = h.eye[1]; X, D = h.x + .016, h.d + .016
    y0, top = bowl(g, h, 'tier', .017, .004 if k > 1 else .008); g.sweep([p for p in h.ring(y0 + .008, .019, 36)[:-1]], SQUARE(.3), (.022, .010) if False else .014, 'tier_trim', side=UP, closed=True)
    arc = lambda a0, a1, off, n=12: [V(0, y0 + (top - y0) * math.sin(q) + off * math.sin(q), h.z + (D + off) * math.cos(q)) for q in np.radians(np.linspace(a0, a1, n))]
    if k == 1:                       # open at the front, with a nose guard and cheeks
        g.sweep(arc(4, 176, .002), SQUARE(.3), (.016, .008), 'tier_trim', side=(1, 0, 0)); g.sweep([V(0, y0 + .01, h.z1 + .020), V(0, eye - r * .5, h.z1 + .026), V(0, eye - r * 2.6, h.z1 + .030)], SQUARE(.3), [(.018, .006), (.014, .006), (.022, .006)], 'tier', side=(1, 0, 0))
        rows = [h.ring(y, gr, 24, 62, 298) for y, gr in ((eye - r * 5.2, .008), (eye - r * 3.2, .012), (eye - r * 1.2, .015), (y0 + .006, .017))]; shell(g, rows, 'tier', closed=False)
        for a in (78, 104, 256, 282): g.rivet(h.ring(y0 + .008, .024, 1, a, a)[0], V(math.sin(math.radians(a)), 0, math.cos(math.radians(a))), .006, 'tier_trim')
    else:                            # closed: a face plate with a slit and breaths
        slit0, slit1 = eye - r * .55, eye + r * .75; cheek = [(h.chin - .030, .010), (h.chin - .006, .014), (eye - r * 2.6, .017), (slit0 - r * .5, .018), (slit0, .019)]; nose = .020 if k == 2 else .034
        rows = [h.ring(y, gr, 36, 0, 360, 1, nose * (1 if i > 1 else .75)) for i, (y, gr) in enumerate(cheek)]; shell(g, rows, 'tier'); rows = [h.ring(y, .016, 24, 58, 302) for y in (slit0 - .004, (slit0 + slit1) / 2, slit1 + .012)]; shell(g, rows, 'tier', closed=False)
        dark_ = [h.ring(y, .006, 16, -64, 64, 1, .010) for y in (slit0 - .012, slit1 + .016)]; shell(g, dark_, 'soot', closed=False); g.sweep(h.ring(slit0, .020, 24, -62, 62, 1, nose), SQUARE(.3), .010, 'tier_trim', side=UP); g.sweep([V(0, y0 + .012, h.z1 + .026), V(0, eye, h.z1 + .036 + nose * .4), V(0, slit0 + .002, h.z1 + .020 + nose), V(0, h.chin - .020, h.z1 + .012 + nose * .8)], SQUARE(.3), [(.020, .008), (.012, .008), (.014, .008), (.018, .008)], 'tier_trim', side=(1, 0, 0))
        for s in (-1, 1):
            for i in range(3): p = h.ring(eye - r * (2.0 + 1.0 * i), .0195, 1, s * 26, s * 26, 1, nose)[0]; g.box((.022, .005, .004), p, 'soot', turn(UP, s * 34), .001)
            p = V(s * (X + .002), eye + r * .8, h.z + .004); g.lathe([(.020, 0), (.020, .006), (.010, .010), (0, .010)], p, (s, 0, 0), 16, 'tier_trim')
        if k == 2:                   # a crest of hair
            for i, a in enumerate(np.linspace(38, 165, 15)): q = math.radians(a); p = V(0, y0 + (top - y0) * math.sin(q), h.z + D * math.cos(q)); o = unit(V(0, math.sin(q), math.cos(q) * .8)); L = .050 + .018 * math.sin(i / 14 * math.pi); g.sweep([p, p + o * L * .6 + V(0, 0, -.004), p + o * L + V(0, 0, -.018)], SQUARE(.4), [(.020, .024), (.024, .030), (.008, .020)], 'red_cloth', side=(1, 0, 0), tint=.80 + .2 * (i % 2))
            g.sweep(arc(24, 172, .003), SQUARE(.3), (.018, .010), 'tier_trim', side=(1, 0, 0))
        else:                        # horns and a crown of spikes
            for s in (-1, 1): p = V(s * (X - .004), y0 + .030, h.z + .010); g.sweep(curve([p - V(s * .012, 0, 0), p + V(s * .040, .010, -.004), p + V(s * .070, .045, -.012), p + V(s * .068, .105, .000), p + V(s * .046, .150, .022)], 5), ROUND(10), [.040, .036, .028, .018, .002], 'bone', side=None); g.lathe([(.026, -.004), (.027, .008), (.021, .011)], p + V(s * .002, 0, 0), V(s, .25, 0), 16, 'tier_trim')
            for i, a in enumerate((52, 80, 108, 136)): q = math.radians(a); p = V(0, y0 + (top - y0) * math.sin(q), h.z + D * math.cos(q)); o = V(0, math.sin(q), math.cos(q)); g.sweep([p - o * .008, p + o * .020, p + o * (.046 - .005 * i) + V(0, 0, -.016)], SQUARE(.5), [(.014, .034), (.010, .022), (.001, .002)], 'tier_trim', side=(1, 0, 0))
    collar(g, b, 'mail'); return g
def collar(g, b, mat, push=.007):
    """round the neck, below whatever is worn on the head"""
    J = b.joints; x, y, z = b.at.T; neck = b.weight('Neck', 'Head') > .3; h = Skull(b); q = b.cut(np.where(neck, .1, -.1), h.chin - .004 - y - .55 * (z - J[4][2] - .01), y - J[3][1] + .012); q.relax(10, .5); q.push(push); return g.fit(q, mat)
def hood(b, k):
    g = Suit(b); h = Skull(b); g.hang('Head'); eye, r = h.eye[1], h.r; n = 32; rows = []
    # open round the face: rings from the face's edge over the back of the head
    top = h.top + (.012 if k == 1 else .020); lo = h.chin - .020
    if k == 1:                       # a cap with ear flaps and a feather
        y0, tp = bowl(g, h, 'hide', .013, .002, high=.012); g.sweep(h.ring(y0 + .006, .016, 36)[:-1], ROUND(8), .016, 'hide_trim', side=None, closed=True)
        for s in (-1, 1): q = V(s * (h.x + .010), eye + r * .8, h.z - .006); g.sweep([q + UP * .012, q - UP * .030, q - UP * .062 - V(s * .008, 0, -.006), q - UP * .078 - V(s * .014, 0, -.010)], SQUARE(.3), [(.062, .009), (.058, .009), (.034, .008), (.010, .006)], 'hide', side=(0, 0, 1))
        p = V(h.x + .014, y0 + .012, h.z - .01); g.sweep(curve([p, p + V(.018, .050, -.020), p + V(.024, .095, -.060), p + V(.018, .118, -.110)], 5), SQUARE(.5), [(.008, .004), (.026, .004), (.026, .004), (.002, .002)], 'red_cloth', side=(0, 0, 1)); collar(g, b, 'under', .004); return g
    for i, f in enumerate(np.linspace(0, 1, 8)):
        q = f * math.pi * .5; z_ = h.z + (h.d + .026) * math.cos(q * 1.0) * (1 if True else 0) - .0 - (h.d + .040) * (1 - math.cos(q)) * .0; back = h.z1 + .020 - (h.d * 2 + .040) * math.sin(q) ** 1.1; s = math.sqrt(max(.0, 1 - max(0, f - .35) ** 2 * 2.0)) if f < 1 else .30; row = []
        for a in np.radians(np.linspace(-158, 158, n + 1)): u, v = math.sin(a), math.cos(a); cy = eye - r * .8; hi = top + .010 - cy if v > 0 else cy - lo; row.append(V(u * (h.x + .020 - (.012 if v < 0 else 0) * -v) * (s * .25 + .75 if v < -.2 else s), cy + v * hi * (s if v > 0 else .85 + .15 * s) + (.012 * (1 - abs(u)) if v > 0 and i < 3 else 0), back + (.026 if i == 0 and v > .2 else 0) * v))
        rows.append(row)
    shell(g, rows, 'hide', closed=False, top=V(0, eye + .010, rows[-1][n // 2][2] - .004)); g.sweep([p + V(0, 0, .002) for p in rows[0]], ROUND(7), .012, 'hide_trim', side=None)
    # its cape round the shoulders' root, and the mask
    J = b.joints; c0 = V(0, J[3][1] + .030, J[3][2]); R, w = [], []
    for t in np.linspace(0, 1, 6):
        R.append([c0 + V(math.sin(a) * (.064 + .062 * t), -.012 - .070 * t ** 1.4 - .014 * t * abs(math.cos(a)), math.cos(a) * (.066 + .034 * t) + .004) for a in np.radians(np.linspace(0, 360, 33))]); w.append([on('Neck', .55 - .55 * min(1, t * 1.4)) + on('Chest', .45 + .55 * min(1, t * 1.4))] * 33)
    cloth(g, R, np.array(w), 'hide', .005, 'hide_trim'); g.hang('Head'); shell(g, [h.ring(y, gr, 18, -78, 78, 1, fr) for y, gr, fr in ((h.chin - .012, .000, .000), (h.chin + .010, .006, .006), (eye - r * 3.0, .007, .018), (eye - r * 1.35, .006, .010))], 'under' if k == 2 else 'hide_trim', .004, closed=False)
    if k == 3:
        for s in (-1, 1): p = V(s * h.x * .62, h.top + .006, h.z + .030); g.sweep(curve([p - UP * .02, p + V(s * .016, .030, -.014), p + V(s * .030, .052, -.052), p + V(s * .034, .054, -.104)], 5), ROUND(9), [.030, .024, .016, .002], 'bone', side=None)
        for i, f in enumerate((.15, .4, .65)): p = rows[0][n // 2] + (rows[4][n // 2] - rows[0][n // 2]) * f + UP * .010; g.sweep([p - UP * .012, p + UP * .014, p + V(0, .030, -.014)], SQUARE(.5), [(.012, .026), (.008, .018), (.001, .002)], 'hide_trim', side=(1, 0, 0))
    return g
def fringe(g, b, y):
    """the hair that shows below a hat"""
    q = b.cut(scalp(b)[0] - .02, y - b.at[:, 1]); q.relax(3, .5); q.push(.0055 + .0015 * np.sin(np.arctan2(q.at[:, 0], q.at[:, 2]) * 34)); q.W[:] = on('Head'); return g.fit(q, 'hair_' + b.who)
def hat(b, k):
    g = Suit(b); h = Skull(b); g.hang('Head'); eye, r = h.eye[1], h.r; y0 = eye + r * 2.1; fringe(g, b, y0 + .012); c = lambda t: V(0, 0, 0); n = 36
    if k < 3:
        # a cone that has been sat on: rings that wander off
        H = .27 if k == 1 else .31; ways = [(0, .014, 0, 0), (.10, .010, 0, 0), (.25, -.010, 0, -.004), (.42, -.030, .004, -.016), (.58, -.045, .008, -.036), (.73, -.058, .010, -.066), (.86, -.068, .008, -.100), (.96, -.075, .004, -.128)]; rows = [[p + V(dx, 0, dz) for p in h.ring(y0 + H * t * (1 - .20 * t), gr, n)] for t, gr, dx, dz in ways]; rows = [[V(p[0], p[1] + .022 * math.sin(math.atan2(p[0], p[2] - h.z) * 3 + i) * (1 if 1 < i < 6 else 0) * .35 - max(0, i - 3) * .010 * (h.z - p[2]) / .06, p[2]) for p in row] for i, row in enumerate(rows)]
        tip = np.mean(rows[-1], 0) + V(0, .010, -.020); shell(g, rows, 'robe', top=tip); g.ball(tip, .010 if k == 1 else .015, 'robe_trim' if k == 1 else 'jewel', n=10)
        brim = [[V(math.sin(a) * (h.x + o), y0 + .004 - dr * (1 + .55 * math.cos(2 * a)) + .006 * math.sin(3 * a + 1) * (o > .04), h.z + math.cos(a) * (h.d + o)) for a in np.radians(np.linspace(0, 360, 41))] for o, dr in ((.008, 0), (.030, .002), (.055, .008), (.075, .016), (.083, .018))]
        g.hang('Head'); cloth(g, brim, on('Head'), 'robe', .006, 'robe_trim'); g.sweep(h.ring(y0 + .016, .0165, 36)[:-1], SQUARE(.2), (.026, .008) if False else .022, 'robe_trim', side=UP, closed=True); p = h.ring(y0 + .016, .027, 1, 0, 0)[0]
        g.sweep([p + V(x * .017, q * .016, 0) for x, q in ((-1, -1), (1, -1), (1, 1), (-1, 1))], SQUARE(.3), .006, 'gold', side=(0, 0, 1), closed=True)
        if k == 2:
            for a in (-150, -100, -55, 55, 100, 150): p = h.ring(y0 + .070, -.002, 1, a, a)[0]; d = V(math.sin(math.radians(a)), .35, math.cos(math.radians(a))); g.plate([(math.cos(q) * (.013 if j % 2 == 0 else .0055), math.sin(q) * (.013 if j % 2 == 0 else .0055)) for j, q in enumerate(np.arange(8) * math.pi / 4)], .003, 'gold', basis(d), p + unit(d) * .004, .0008)
    else:                            # a crown with wings of cloth, tall behind
        rows = [h.ring(y, gr, n) for y, gr in ((y0 - .006, .014), (y0 + .020, .016), (y0 + .042, .012), (y0 + .064, .000), (y0 + .078, -.026))]; shell(g, rows, 'robe', top=V(0, y0 + .084, h.z)); ring = h.ring(y0 + .004, .018, 40); g.sweep(ring[:-1], SQUARE(.3), .018, 'gold', side=UP, closed=True)
        for i in range(-4, 5):
            a = i * 32; p = h.ring(y0 + .012, .019, 1, a, a)[0]; d = V(math.sin(math.radians(a)), 0, math.cos(math.radians(a))); L = .118 - .013 * abs(i); g.sweep(curve([p - UP * .006, p + UP * L * .5 + d * .012, p + UP * L + d * (.004)], 4), SQUARE(.4), [(.022, .008), (.016, .007), (.002, .002)], 'gold', side=np.cross(UP, d))
            if i % 2 == 0: g.ball(p + UP * .026 + d * .010, (.008, .011, .008), 'jewel', n=10)
        J = b.joints
        for s in (-1, 1):
            R = [[V(s * (h.x + .014 - .010 * t) , y0 + .006 - .20 * t, h.z + .020 - u * .050 - .012 * t) + V(s * .010 * math.sin(u * 3.1), 0, 0) for u in np.linspace(0, 1.4, 6)] for t in np.linspace(0, 1, 7)]; cloth(g, R if s > 0 else [q[::-1] for q in R], np.array([[on('Head', 1 - .5 * max(0, t - .5)) + on('Chest', .5 * max(0, t - .5))] * 6 for t in np.linspace(0, 1, 7)]), 'robe', .005, 'robe_trim')
        R = [[V(math.sin(a) * (h.x + .012 + .006 * t), y0 + .004 - .165 * t, h.z + math.cos(a) * (h.d + .012 + .010 * t)) for a in np.radians(np.linspace(112, 248, 15))] for t in np.linspace(0, 1, 7)]; cloth(g, R, np.array([[on('Head', 1 - .6 * max(0, t - .4)) + on('Chest', .6 * max(0, t - .4))] * 15 for t in np.linspace(0, 1, 7)]), 'robe', .005, 'robe_trim')
    return g


# ---- in the hand

def grip(b, side='R'):
    """the middle of a closed fist, the way a handle runs through it (towards the thumb), and the way the knuckles look"""
    h, ahead, across, palm = b.palm[side]; return h + ahead * .066 * 1.08 + palm * .026, across, ahead
def held(g, b, shape, side='R'):
    """a shape along +y, its handle's middle at 0, its edge towards +z"""
    at, y, z = grip(b, side); z = unit(z - y * (z @ y)); m = np.stack([np.cross(y, z), y, z], 1); g.hang('Hand.' + side); return g.put(shape, m, at)
def carried(g, b, shape, at, tilt, turned=0):
    """on the back"""
    g.hang('Chest'); m = turn((0, 0, 1), tilt) @ turn((0, 1, 0), turned); return g.put(shape, m, at)
def back_at(b, dx=0, y=.0): J = b.joints; near = skin(b) & (np.abs(b.at[:, 1] - J[2][1] - .08 - y) < .02) & (np.abs(b.at[:, 0] - dx) < .03) & (b.weight('Chest', 'Spine') > .5); return V(dx, J[2][1] + .08 + y, b.at[near][:, 2].min())
def blade(outline, thick, mat, m=None):
    """a flat outline in (z, y) with a ridge: thin at its edge, thick in the middle"""
    s = Shape(); p = np.array(outline, float); n = len(p) // 2; L, R = p[:n], p[n:][::-1]; mid = (L + R) / 2; A = []
    for sx in (-1, 1): A += [[(0, y, z) for z, y in L], [(sx * thick / 2 * (1 if i < n - 1 else 0), y, z) for i, (z, y) in enumerate(mid)], [(0, y, z) for z, y in R]]
    for q in (0, 3):
        P = np.array(A[q:q + 3]).reshape(-1, 3); T = []
        for r in range(2):
            for i in range(n - 1): a = r * n + i; T += [(a, a + 1, a + n + 1), (a, a + n + 1, a + n)]
        T = np.array(T); f = np.cross(P[T[:, 1]] - P[T[:, 0]], P[T[:, 2]] - P[T[:, 0]])[:, 0].sum(); s.add(P, P[:, [2, 1]], T, mat, 1.0, (f > 0) != (q == 3)); s.g -= 1
    s.g += 1; return s
def sword(b, k):
    s = Shape(); H = .046
    s.sweep([(0, -H - .004, 0), (0, 0, 0), (0, H, 0)], ROUND(10), [(.020, .024), (.018, .025), (.020, .024)], 'dark_leather', side=(1, 0, 0))
    for i in range(5): s.lathe([(.0125, -.0016), (.0138, 0), (.0125, .0016)], (0, -H + .010 + i * .018, 0), UP, 10, 'leather')
    if k == 1:
        s.ball((0, -H - .014, 0), (.014, .013, .017), 'tier_trim', n=12); s.box((.018, .014, .110), (0, H + .006, 0), 'tier_trim', bevel=.004); y = np.array([0, .10, .28, .40, .455]); w = np.array([.021, .020, .0185, .015, .001]); s.put(blade([(-a, H + .012 + q) for a, q in zip(w, y)] + [(a, H + .012 + q) for a, q in zip(w, y)][::-1], .010, 'tier'))
    elif k == 2:
        s.lathe([(0, -.014), (.014, -.010), (.019, 0), (.014, .010), (0, .014)], (0, -H - .018, 0), (1, 0, 0), 14, 'tier_trim'); [s.sweep(curve([(0, H + .006, 0), (0, H + .008, z * .035), (0, H + .026, z * .066), (0, H + .032, z * .080)], 4), SQUARE(.4), [(.018, .018), (.014, .014), (.010, .010), (.002, .002)], 'tier_trim', side=(1, 0, 0)) for z in (-1, 1)]; s.box((.024, .022, .040), (0, H + .010, 0), 'tier_trim', bevel=.006); s.ball((0, H + .010, 0), (.016, .008, .010), 'jewel', n=10)
        y = np.array([0, .04, .09, .20, .36, .48, .545]); w = np.array([.017, .017, .024, .0225, .022, .017, .001]); s.put(blade([(-a, H + .018 + q) for a, q in zip(w, y)] + [(a, H + .018 + q) for a, q in zip(w, y)][::-1], .011, 'tier')); s.box((.0135, .22, .004), (0, H + .16, 0), 'tier_trim', bevel=.001)
    else:
        s.sweep(curve([(0, -H, 0), (0, -H - .022, .004), (0, -H - .040, .020)], 4), ROUND(8), [.022, .018, .002], 'tier_trim', side=None); s.box((.028, .030, .046), (0, H + .012, 0), 'tier_trim', bevel=.008); s.ball((0, H + .014, 0), (.019, .011, .013), 'jewel', n=10)
        for z in (-1, 1): s.sweep(curve([(0, H + .010, z * .018), (0, H + .004, z * .052), (0, H + .024, z * .082), (0, H + .062, z * .092)], 4), ROUND(8), [.020, .017, .012, .001], 'tier_trim', side=None)
        y = np.linspace(0, 1, 13) * .60; e = np.array([.020, .026, .021, .030, .023, .031, .024, .030, .022, .026, .018, .014, .001]); f = np.array([.020, .024, .028, .024, .031, .025, .031, .024, .028, .021, .020, .011, .001]); bend = .018 * np.sin(np.linspace(0, 1, 13) * 2.6); s.put(blade([(-a + o, H + .022 + q) for a, q, o in zip(e, y, bend)] + [(a + o, H + .022 + q) for a, q, o in zip(f, y, bend)][::-1], .013, 'tier')); s.sweep([(0, H + .04 + q, .018 * math.sin(q / .60 * 2.6)) for q in np.linspace(0, .44, 7)], SQUARE(.4), [(.0155, .007)] * 6 + [(.004, .002)], 'tier_trim', side=(1, 0, 0))
    return s
TIPS = {1: (.40, -.109), 2: (.43, -.116), 3: (.45, -.112)}
def bow(b, k, string=True):
    """stands along y, the archer's side towards -z; its string at rest"""
    s = Shape(); L = (.40, .47, .50)[k - 1]; mat = 'light_wood' if k == 1 else 'dark_wood' if k == 2 else 'bone'; s.sweep([(0, -.055, 0), (0, 0, .004), (0, .055, 0)], ROUND(10), [(.020, .026), (.021, .028), (.020, .026)], 'hide', side=(1, 0, 0))
    for sy in (-1, 1):
        if k == 1: way = [(0, .05, 0), (0, .16, -.010), (0, .28, -.044), (0, L, -.105)]; size = [(.020, .024), (.019, .020), (.016, .015), (.009, .009)]
        elif k == 2: way = [(0, .05, 0), (0, .15, .006), (0, .27, -.028), (0, .37, -.085), (0, .43, -.112), (0, L, -.098)]; size = [(.022, .026), (.028, .017), (.026, .015), (.020, .013), (.014, .012), (.008, .008)]
        else: way = [(0, .05, 0), (0, .13, .022), (0, .25, .004), (0, .37, -.062), (0, .45, -.108), (0, L, -.076)]; size = [(.026, .030), (.034, .022), (.030, .020), (.022, .018), (.016, .014), (.003, .003)]
        w = curve([V(*p) * V(1, sy, 1) for p in way], 5); s.sweep(w, SQUARE(.45), size, mat, side=(1, 0, 0)); s.lathe([(.017, -.006), (.0185, 0), (.017, .006)], V(0, sy * .062, .001), UP, 12, 'hide_trim'); tip = V(0, sy * way[-2 if k > 1 else -1][1], way[-2 if k > 1 else -1][2] - .004)
        for f in (.42, .66) if k > 1 else (.55,): q = w[int(f * (len(w) - 1))]; d = unit(w[int(f * (len(w) - 1)) + 1] - q); s.sweep([q - d * .012, q + d * .012], SQUARE(.45), [(.034, .023)] if k > 1 else [(.021, .020)], 'hide_trim', side=(1, 0, 0))
        if k == 3: [s.sweep([w[i], w[i] + V(0, sy * .014, .030), w[i] + V(0, sy * .034, .040)], ROUND(6), [.014, .009, .001], 'hide_trim', side=None) for i in (7, 12)]
        if string: s.tube(tip, V(0, 0, tip[2]), .0035, 'string', n=5)
    return s
def arrow(tier=True):
    s = Shape(); s.tube((0, -.22, 0), (0, .20, 0), .007, 'light_wood', n=7); s.ball((0, .203, 0), (.0115, .009, .0055), 'tier' if tier else 'steel', n=8); s.put(blade([(-.010, .20), (-.011, .212), (-.006, .235), (0, .258), (0, .258), (.006, .235), (.011, .212), (.010, .20)], .008, 'tier' if tier else 'steel'))
    for a in (0, 120, 240): s.put(Shape().plate([(.002, -.205), (.016, -.212), (.016, -.165), (.002, -.145)], .0015, 'white_cloth', bevel=.0004), turn(UP, a))
    return s
def quiver(b):
    s = Shape(); s.sweep([(0, -.15, 0), (0, -.14, 0), (0, .10, 0), (0, .115, 0)], ROUND(14), [(.050, .040), (.060, .048), (.074, .060), (.078, .064)], 'hide', side=(1, 0, 0)); [s.lathe([(r, -.007), (r + .003, 0), (r, .007)], (0, y, 0), UP, 14, 'hide_trim') for r, y in ((.031, -.13), (.0375, .105))]
    for i in range(6): a = i * 1.05; q = Shape(); q.put(arrow(), turn((1, 0, 0), 180)); s.put(q, turn((0, 0, 1), math.sin(a) * 4) @ turn((1, 0, 0), math.cos(a) * 4), (math.cos(a) * .018, .02, math.sin(a) * .014))
    return s
def staff(b, k):
    s = Shape(); L0, L1 = -.52, .62; r = np.random.default_rng(k); n = 14; t = np.linspace(0, 1, n); wob = (.004, .003, .010)[k - 1]; way = np.stack([wob * np.sin(t * 9), L0 + (L1 - L0) * t, wob * np.cos(t * 7)], 1); way[np.abs(way[:, 1]) < .08] *= V(.2, 1, .2); s.sweep(way, ROUND(9), [.019, .021, .024, .022, .023, .022, .024, .026], ('wood', 'dark_wood', 'soot')[k - 1], side=(1, 0, 0)); s.lathe([(0, -.032), (.006, -.03), (.014, 0), (.0145, .03), (.011, .031)], (way[0][0], L0, way[0][2]), UP, 10, 'robe_trim' if k > 1 else 'brass'); s.sweep([(0, -.055, 0), (0, .055, 0)], ROUND(10), .027, 'dark_leather', side=(1, 0, 0)); e = way[-1]
    if k == 1:
        for i in range(3): a = i * 2.1; d = V(math.cos(a), 0, math.sin(a)); s.sweep(curve([e - UP * .03, e + d * .030 + UP * .012, e + d * .036 + UP * .050, e + d * .014 + UP * .082], 4), ROUND(7), [.018, .016, .012, .003], 'wood', side=None)
        s.ball(e + UP * .042, .026, 'jewel', n=14)
    elif k == 2:
        s.lathe([(.013, -.03), (.022, -.015), (.016, 0), (.024, .014), (.012, .022)], e, UP, 14, 'gold'); a = np.radians(np.linspace(-215, 35, 18)); s.sweep([e + UP * .080 + V(0, math.sin(q), math.cos(q)) * .062 for q in a], SQUARE(.4), [(.006, .004), (.014, .014), (.018, .022), (.018, .024), (.018, .022), (.014, .014), (.004, .003)], 'gold', side=(1, 0, 0)); s.ball(e + UP * .080, (.020, .030, .020), 'jewel', n=12, cut=8); [s.tube(e + UP * .080 + V(0, y * .028, 0), e + UP * .080 + V(0, y * .058, 0), .004, 'gold', n=6) for y in (-1,)]
        for y in (.30, .44): s.lathe([(.0125, -.012), (.0155, -.008), (.0155, .008), (.0125, .012)], (0, y, 0), UP, 12, 'robe_trim')
    else:
        for i in range(4): a = i * math.pi / 2 + .4; d = V(math.cos(a), 0, math.sin(a)); s.sweep(curve([e - UP * .05, e + d * .036 + UP * .005, e + d * .062 + UP * .060, e + d * .046 + UP * .118, e + d * .018 + UP * .160], 5), SQUARE(.45), [(.018, .018), (.018, .016), (.014, .012), (.010, .009), (.001, .001)], 'gold', side=None)
        s.sweep([e + UP * y for y in (.022, .060, .090, .128)], ROUND(6), [.001, .040, .034, .001], 'jewel', side=(1, 0, 0)); 
        for i in range(3): a = i * 2.1; s.sweep([e + UP * .165 + V(math.cos(a) * .004, 0, math.sin(a) * .004), e + UP * .182 + V(math.cos(a), 0, math.sin(a)) * .004, e + UP * .198], ROUND(5), [.001, .010, .001], 'jewel', side=(1, 0, 0))
        s.sweep([V(math.cos(q * 9) * .015, -.35 + q * .85, math.sin(q * 9) * .015) for q in np.linspace(0, 1, 50)], ROUND(5), .006, 'robe_trim', side=None)
    return s


def cape(b):
    """from both shoulders to the calves, wider below, with a border and a clasp"""
    g = Suit(b); J = b.joints; sh = abs(J[B['UpperArm.L']][0]); n, m = 15, 19; rows, w = [], []; top = J[3][1] - .002; near = lambda y, xx: b.at[skin(b) & (np.abs(b.at[:, 1] - y) < .025) & (np.abs(b.at[:, 0] - xx) < .035) & (b.weight('Chest', 'Spine', 'Hips', 'Shoulder.L', 'Shoulder.R', 'Neck') > .5)][:, 2]
    long = top - J[0][1] * .36; Z = J[3][2] - .040
    for t in np.linspace(0, 1, n):
        y = top - long * t; half = (sh * .80 + (sh * .55) * t ** .7) ; row = []
        q = near(max(y, J[0][1] - .06), 0); Z = min(Z, (q.min() if len(q) else Z) - .034) if t > .03 else Z
        for u in np.r_[-1, np.linspace(-.90, .90, m - 2), 1]: z = Z - .055 * t * t + .012 * (1 - t) * abs(u) ** 2 + (.012 * t ** .6) * math.cos(u * 9.4) + .030 * smooth(.12, 0, t) * abs(u); row.append(V(u * half, y - .010 * abs(u) * (1 - t) + .008 * t * math.cos(u * 9.4), z))
        rows.append(row); f = np.clip((t - .10) / .35, 0, 1); k = np.clip((t - .45) / .3, 0, 1); w.append([(on('Chest', 1 - f) + on('Spine', f)) * (1 - k) + on('Hips', k)] * m)
    cloth(g, rows, np.array(w), 'cape', .005, 'cape_trim', True); g.hang('Chest')
    # a fur roll at the neck, and the skill's mark on the back
    g.sweep([V(math.sin(a) * (.066 + .020 * abs(math.sin(a))), J[3][1] - .004 - .010 * math.cos(a), J[3][2] + math.cos(a) * .072 - .004) for a in np.radians(np.linspace(35, 325, 17))], ROUND(9), [.018, .030, .034, .036, .034, .030, .018], 'cape_trim', side=None)
    c = np.array(rows)[5, m // 2] + V(0, 0, -.016); g.hang(W(Spine=.7, Chest=.3)); g.lathe([(.052, 0), (.055, .003), (.049, .006), (.046, .003), (0, .003)], c, (0, 0, -1), 28, 'cape_trim'); g.plate([(math.cos(a) * q, math.sin(a) * q) for a, q in zip(np.arange(10) * math.pi / 5 + math.pi / 2, (.036, .015) * 5)], .006, 'cape_trim', turn(UP, 180), c - V(0, 0, .005), .0015)
    return g


def weapon(kind, k, back):
    def make(b):
        g = Suit(b); s = dict(sword=sword, bow=bow, staff=staff)[kind](b, k)
        if not back: return held(g, b, s, 'L' if kind == 'bow' else 'R')
        z = back_at(b)
        if kind == 'sword':
            # in its sheath, with a mouth and a tip of metal
            w, L, bow_ = ((.050, .475, 0), (.058, .570, 0), (.072, .632, .016))[k - 1]; H = .060; at = lambda u: V(0, H + (L - H) * u, bow_ * math.sin(u * 2.6)); s.sweep([at(u) for u in np.linspace(0, 1, 9)], SQUARE(.5), [(.022, w * c) for c in (1, 1, 1, .99, .97, .94, .88, .74, .40)], 'dark_leather', side=(1, 0, 0))
            for u0, u1, c in ((0, .06, 1.10), (.30, .34, 1.08), (.84, .90, .92), (.90, 1.01, .66)): s.sweep([at(u0), at(u1)], SQUARE(.5), [(.027, w * c), (.025, w * (c if c > .9 else .30))], 'tier_trim', side=(1, 0, 0))
            carried(g, b, s, z + V(-.075, .155, -.045), 180 - 38, 90)
        elif kind == 'bow': carried(g, b, s, z + V(0, .01, -.060), 32, 90); carried(g, b, quiver(b), z + V(.045, .040, -.075), -24)
        else: carried(g, b, s, z + V(0, .02, -.048), 34)
        if kind != 'bow':            # a strap over the chest
            pass
        return g
    return make


def drawn(k):
    """the bow with an arrow on its string: string and arrow go from fist to fist, however far those are apart"""
    def make(b):
        g = Suit(b); held(g, b, bow(b, k, False), 'L'); at, y, z = grip(b, 'L'); z = unit(z - y * (z @ y)); m = np.stack([np.cross(y, z), y, z], 1); R = grip(b, 'R')[0]; L_, z_ = TIPS[k]; ends = [at + m @ V(0, sy * L_, z_) for sy in (-1, 1)]; to = at + y * .016 + z * .05
        def between(a, c, thick, mat):
            n0 = len(g.at); g.hang('Hand.L'); g.tube(a, c, thick, mat, n=5)
            for i in range(n0, len(g.at)): t = np.clip((g.at[i] - a) @ (c - a) / ((c - a) @ (c - a)), 0, 1)[:, None]; g.w[i] = on('Hand.R', 1 - t) + on('Hand.L', t)
        for e in ends: between(R, e, .0035, 'string')
        between(R, to, .007, 'light_wood'); g.hang('Hand.L'); q = Shape(); q.put(arrow(), at=(0, -.20, 0)); q2 = Shape(); q2.put(blade([(-.010, 0), (-.011, .012), (-.006, .035), (0, .058), (0, .058), (.006, .035), (.011, .012), (.010, 0)], .008, 'tier')); g.put(q2, np.stack([m[:, 0], z, -y], 1), to)
        return g
    return make
def full(b): g = Suit(b); carried(g, b, quiver(b), back_at(b) + V(.045, .040, -.075), -24); return g
def shots():
    """what flies: an arrow, a spell, the edge of a blow; all go towards +z from their middle"""
    a = Shape(); a.put(arrow(), turn((1, 0, 0), 90)); s = Shape(); s.ball((0, 0, 0), (.075, .075, .095), 'jewel', n=14); [s.sweep(curve([V(math.cos(q) * .05, math.sin(q) * .05, -.02), V(math.cos(q + .9) * .07, math.sin(q + .9) * .07, -.18), V(math.cos(q + 2.0) * .03, math.sin(q + 2.0) * .03, -.42)], 6), ROUND(6), [.045, .034, .002], 'jewel', side=None) for q in (0, 2.1, 4.2)]
    e = Shape(); q = np.radians(np.linspace(-72, 72, 15)); w = np.cos(np.linspace(-1, 1, 15) * math.pi / 2) ** .7; e.sweep([V(math.sin(x) * .62, 0, math.cos(x) * .62 - .45) for x in q], SQUARE(.45), [(.10 * v + .002, .014 * v + .001) for v in w], 'slash', side=None); return dict(shot_bow=a, shot_staff=s, shot_sword=e)
def tones():
    """nothing to look at: it carries the colours of all tiers"""
    g = Shape()
    for t in range(8): [g.box((.01, .01, .01), (t * .02, i * .02, 0), n) for i, n in enumerate((f'hide_{t}', f'hide_{t}_trim', f'robe_{t}', f'robe_{t}_trim', f'jewel_{t}'))]
    for t in range(len(paint.CAPE)): [g.box((.01, .01, .01), (t * .02, .2 + i * .02, 0), n) for i, n in enumerate((f'cape_{t}', f'cape_{t}_trim'))]
    return g
MAKE = {**{f'{n}{k}': (lambda b, f=f, k=k: f(b, k)) for n, f in dict(plate=plate, hide=hide, robe=robe, helm=helm, hood=hood, hat=hat).items() for k in (1, 2, 3)}, 'cape': cape, **{f'{n}{k}{e}': weapon(n, k, bool(e)) for n in ('sword', 'bow', 'staff') for k in (1, 2, 3) for e in ('', '_back')}, **{f'bow{k}_drawn': drawn(k) for k in (1, 2, 3)}, 'quiver': full}
def one(a):
    to, who, name = a; b = Body(**WHO[who]); b.who, b.man = who, who == 'm'; return who, name, MAKE[name](b).save(f'{to}/gear/{name}/rider_{who}.glb')
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; who = sys.argv[2] if len(sys.argv) > 2 else 'mf'; only = sys.argv[3].split(',') if len(sys.argv) > 3 else None
    for m in ('metal', 'leather', 'wood', 'rope', 'cloth', 'stone', 'mail', 'plain', 'bark', 'rings', 'rubber'): paint.pictures(m)
    if not only: [g.save(f'{to}/things/{n}/{n}.glb') for n, g in shots().items()]; tones().save(f'{to}/gear/tones/tones.glb')
    with Pool(4) as p:
        for r in p.imap(one, [(to, w, n) for w in who for n in MAKE if not only or n in only]): print(*r, flush=True)
