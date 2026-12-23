"""Beasts of RS Rider with four legs, and how they move: python3 creatures.py OUT [hellhound,green_dragon,black_dragon]
Writes creatures/NAME/NAME.glb with the clips stand, walk, run, attack, attack_2, windup, hit and death. Their flesh is one skin round a few dozen soft blobs, so nothing has a seam; every blob hangs on a bone, and
that is all there is to weights. In `windup` the blow lands at 4.0 s: that is how long the game warns ahead (Rules/Fight.cs, Warned). No Blender scene, no sculpting: numbers only."""
import math, os, sys
import numpy as np
import paint
from glb import Model
from kit import *
import gear
from gear import AROUND

UP = np.array([0., 1, 0])
def rx(a): c, s = math.cos(a), math.sin(a); return np.array([[1, 0, 0], [0, c, -s], [0, s, c]])
def ry(a): c, s = math.cos(a), math.sin(a); return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
def rz(a): c, s = math.cos(a), math.sin(a); return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]])
def between(a, b):
    a, b = unit(np.asarray(a, float)), unit(np.asarray(b, float)); v = np.cross(a, b); c = a @ b
    if c < -.9999: return rx(math.pi)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]]); return np.eye(3) + k + k @ k / (1 + c)
def ease(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)

class Rig:
    """bones by name: (parent, place). Legs are four bones each: upper, lower, shank, paw."""
    def __init__(self, bones): self.names = list(bones); self.i = {n: k for k, n in enumerate(bones)}; self.parent = {n: p for n, (p, _) in bones.items()}; self.at = {n: np.array(a, float) for n, (_, a) in bones.items()}
    def w(self, **k):
        a = np.zeros(len(self.names))
        for n, v in k.items(): a[self.i[n.replace('_', '.')]] = v
        return a / a.sum()
    LEGS = [f'{a}{{}}.{s}' for a in 'FH' for s in 'LR']
    def pose(self, turns, off=(0, 0, 0), feet=None):
        """turns: {bone: 3x3 in the parent's frame}; feet: {'F.L': (move of the paw, pitch of shank)}; gives a matrix for every bone"""
        R, P = {}, {}
        for n in self.names:
            p = self.parent[n]; leg = n[0] in 'FH' and n[1] in 'ULSP' and '.' in n
            if leg: continue
            t = turns.get(n, np.eye(3)); R[n] = t if p is None else R[p] @ t; P[n] = self.at[n] + off if p is None else P[p] + R[p] @ (self.at[n] - self.at[p])
        for a in 'FH':
            for s in 'LR':
                U, L, S, Q = (f'{a}{k}.{s}' for k in 'ULSP'); p = self.parent[U]; move, pitch, flat = (feet or {}).get(f'{a}.{s}', ((0, 0, 0), 0, 0)); H = P[p] + R[p] @ (self.at[U] - self.at[p]); foot = self.at[Q] + move; Rs = rx(pitch); hock = foot - Rs @ (self.at[Q] - self.at[S]); a_, b_ = self.at[L] - self.at[U], self.at[S] - self.at[L]; la, lb = np.linalg.norm(a_), np.linalg.norm(b_); d = hock - H; l = np.clip(np.linalg.norm(d), abs(la - lb) + .01, (la + lb) * .998); d = unit(d); x = (la * la - lb * lb + l * l) / (2 * l); y = math.sqrt(max(0, la * la - x * x)); rest = self.at[S] - self.at[U]; bend = a_ - unit(rest) * (a_ @ unit(rest)); bend = R[p] @ bend; bend = unit(bend - d * (bend @ d)); knee = H + d * x + bend * y; hock = H + d * l
                R[U] = between(R[p] @ a_, knee - H) @ R[p]; P[U] = H; R[L] = between(R[U] @ b_, hock - knee) @ R[U]; P[L] = knee; R[S] = Rs; P[S] = hock; R[Q] = rx(flat); P[Q] = hock + Rs @ (self.at[Q] - self.at[S])
        m = np.tile(np.eye(4), (len(self.names), 1, 1))
        for n, k in self.i.items(): m[k, :3, :3] = R[n]; m[k, :3, 3] = P[n]
        return m

class Hide(gear.Suit):
    def __init__(self, rig): Shape.__init__(self); self.rig = rig; self.w = []; self.now = rig.w(**{rig.names[0]: 1})
    def on(self, *bones, **k): self.now = self.rig.w(**k) if k else self.rig.w(**{bones[0]: 1}); return self
    def add(self, at, uv, tris, mat, tint=1.0, flip=False, w=None): Shape.add(self, at, uv, tris, mat, tint, flip); self.w.append(np.broadcast_to(self.now if w is None else w, (len(self.at[-1]), len(self.rig.names)))); return self
    def put(self, other, m=None, at=(0, 0, 0), scale=1.0, mirror=False, w=None): Shape.put(self, other, m, at, scale, mirror); self.w.append(np.broadcast_to(self.now if w is None else w, (len(self.at[-1]), len(self.rig.names)))); return self
    def flesh(self, blobs, mat, tint, step=.02, soft=.03, loose=.028):
        """blobs: (bone, a, b, ra, rb, flat): flat squeezes it sideways. mat(at, normal) names the material of a face, tint(at, normal) its shade"""
        from skimage.measure import marching_cubes
        A = np.array([b[1] for b in blobs], float); E = np.array([b[2] for b in blobs], float); ra, rb = np.array([b[3] for b in blobs]), np.array([b[4] for b in blobs]); fl = np.array([b[5] if len(b) > 5 else 1. for b in blobs]); who = np.array([self.rig.i[b[0]] for b in blobs]); big = max(ra.max(), rb.max()) + .08; lo, hi = np.minimum(A, E).min(0) - big, np.maximum(A, E).max(0) + big; n = np.ceil((hi - lo) / step).astype(int) + 1; X = np.stack(np.meshgrid(*[lo[k] + np.arange(n[k]) * step for k in range(3)], indexing='ij'), -1).reshape(-1, 3)
        def far(X):
            D = np.empty((len(blobs), len(X)), np.float32)
            for k in range(len(blobs)):
                s = np.array([1 / fl[k], 1, 1]); a, d = A[k], E[k] - A[k]; t = np.clip(((X - a) @ d) / max(d @ d, 1e-9), 0, 1); D[k] = np.linalg.norm((X - a - t[:, None] * d) * s, axis=1) - (ra[k] + (rb[k] - ra[k]) * t)
            return D
        def whole(D): m = D.min(0); return m - soft * np.log(np.exp(-(D - m) / soft).sum(0))
        F = whole(far(X)).reshape(n); at, tri, *_ = marching_cubes(F, 0.0, spacing=(step,) * 3); at = at + lo; h = 1e-3
        for _ in range(2): g = np.stack([whole(far(at + h * e)) - whole(far(at - h * e)) for e in np.eye(3)], 1) / (2 * h); at = at - unit(g) * whole(far(at))[:, None]
        N = unit(g); D = far(at); W = np.zeros((len(at), len(self.rig.names)))
        for k in range(len(blobs)): W[:, who[k]] = np.maximum(W[:, who[k]], np.exp(-np.maximum(0, D[k] - D.min(0)) / loose))
        W[W < .02] = 0; W /= W.sum(1, keepdims=True); f = np.cross(at[tri[:, 1]] - at[tri[:, 0]], at[tri[:, 2]] - at[tri[:, 0]]); f *= np.sign((f * N[tri].mean(1)).sum()); axis = np.abs(unit(f)).argmax(1); names = np.array(mat(at[tri].mean(1), unit(f))); shade = tint(at, N); c = tri.ravel(); P = at[c]; ax = np.repeat(axis, 3); uv = np.where((ax == 0)[:, None], P[:, [2, 1]], np.where((ax == 1)[:, None], P[:, [0, 2]], P[:, [0, 1]])); out = (np.cross(at[tri[:, 1]] - at[tri[:, 0]], at[tri[:, 2]] - at[tri[:, 0]]) * N[tri].mean(1)).sum() < 0
        for name in dict.fromkeys(names.tolist()): m = np.repeat(names == name, 3); self.add(P[m], uv[m], np.arange(m.sum()).reshape(-1, 3), name, shade[c][m][:, None] * np.ones(3), out, W[c][m]); self.g -= 1
        self.g += 1; self.skin = (at, N, W); return self
    def on_skin(self, p, d):
        """the skin's point in a direction d from p, and what it hangs on"""
        at, N, W = self.skin; o = at - p; d = unit(np.asarray(d, float)); t = o @ d; k = np.argmin(np.linalg.norm(o - t[:, None] * d, axis=1) + 1e3 * (t < 0) - .1 * t); return at[k], N[k], W[k]
    def save(self, file, clips, **how):
        how = dict(dict(smooth=70, reach=.14, rays=24, dark=.6, wear=.2), **how); parts = self.made(**how); w = np.concatenate(self.w); M = Model('engine'); rows = []
        for n in self.rig.names: m = np.eye(4); m[:3, 3] = self.rig.at[n] * AROUND; rows.append((n, self.rig.parent[n], m))
        M.skeleton(rows)
        for p in parts: i = p.pop('of'); j = np.argsort(-w[i], 1)[:, :4]; x = np.take_along_axis(w[i], j, 1); p.update(at=p['at'] * AROUND, normal=p['normal'] * AROUND, joints=j, weights=x / x.sum(1, keepdims=True), material=paint.material(M, p.pop('mat')))
        name = os.path.basename(file)[:-4]; M.place(M.mesh(parts), name=name, body=name); half = np.diag([*AROUND, 1.])
        for c, (frames, how) in clips.items(): M.clip(c, 30, half @ np.array(frames) @ half, **how)
        os.makedirs(os.path.dirname(file), exist_ok=True); M.save(file); return sum(len(p['tris']) for p in parts)

# ---- how a beast on four legs moves; lengths in shares of `tall`, the height of its shoulder

BODY = dict(x=0, y=0, z=0, pitch=0, yaw=0, roll=0, chest=0, bend=0, neck=0, neckY=0, head=0, headY=0, headZ=0, jaw=0, tail=0, tailY=0, lift=0, open=0, sag=0)
class Moves:
    def __init__(self, rig, tall, tails, wings=False, calm=1.0): self.rig, self.tall, self.tails, self.wings, self.calm = rig, tall, tails, wings, calm
    def frame(self, p, feet=None):
        p = {**BODY, **p}; T = {'Hips': ry(p['yaw']) @ rx(p['pitch']) @ rz(p['roll']), 'Spine': rx(p['chest'] * .5) @ ry(p['bend'] * .5), 'Chest': rx(p['chest'] * .5) @ ry(p['bend'] * .5), 'Neck1': ry(p['neckY'] * .5) @ rx(p['neck'] * .5), 'Neck2': ry(p['neckY'] * .5) @ rx(p['neck'] * .5), 'Head': ry(p['headY']) @ rx(p['head']) @ rz(p['headZ']), 'Jaw': rx(p['jaw'])}
        for i in range(self.tails): T[f'Tail{i + 1}'] = ry(p['tailY'] * (.6 + .3 * i) * math.cos(i * .9 - p.get('wave', 0))) @ rx(p['tail'] / self.tails)
        for e in ('Ear.L', 'Ear.R'): T[e] = rx(p.get('ear', 0)) @ rz(p.get('flick', 0) * (e == 'Ear.L'))
        if self.wings:
            for s, x in (('L', -1), ('R', 1)): T['W1.' + s] = rz(x * p['lift']) @ ry(x * p['open']); T['W2.' + s] = rz(x * p['lift'] * -.35 + x * p['sag']) @ ry(x * p['open'] * -.9); T['W3.' + s] = rz(x * p['lift'] * .25) @ ry(x * p['open'] * .9)
        k = self.tall; off = np.array([p['x'], p['y'], p['z']]) * k; all_ = {}
        for f in ('F.L', 'F.R', 'H.L', 'H.R'): m = (feet or {}).get(f, p.get(f, (0, 0, 0))); m = tuple(m) + (0,) * (5 - len(m)); all_[f] = (np.array(m[:3]) * k, m[3], m[4])
        return self.rig.pose(T, off, all_)
    def keys(self, seconds, keys, more=None):
        """keys: [(second, {what: value})]; what a key doesn't name goes on from the one before"""
        full, last = [], {}
        for t, k in keys: last = {**last, **k}; full.append((t, dict(last)))
        names = {n for _, k in full for n in k}; out = []
        for f in range(int(round(seconds * 30)) + 1):
            t = f / 30; i = max(0, sum(a <= t for a, _ in full) - 1); a, b = full[i], full[min(i + 1, len(full) - 1)]; u = ease((t - a[0]) / max(b[0] - a[0], 1e-6)) if b[0] > a[0] else 0; p = {}
            for n in names: va, vb = (np.array(q[1].get(n, (0, 0, 0, 0, 0) if n in ('F.L', 'F.R', 'H.L', 'H.R') else BODY.get(n, 0)), float) for q in (a, b)); 
            for n in names:
                va, vb = (q[1].get(n, (0,) * 5 if n[1:2] == '.' else BODY.get(n, 0)) for q in (a, b))
                if n[1:2] == '.': va, vb = (np.array(tuple(v) + (0,) * (5 - len(v)), float) for v in (va, vb))
                p[n] = va + (vb - va) * u
            if more: 
                for n, v in more(t).items(): p[n] = p.get(n, BODY.get(n, 0)) + v
            out.append(self.frame(p))
        return out
    def gait(self, seconds, phases, stride, duty, lift, body):
        """feet by phase: on the ground for a share `duty` of the round, then through the air"""
        n = int(round(seconds * 30)); out = []
        for f in range(n + 1):
            t = f / n; feet = {}
            for leg, ph in phases.items():
                u = (t + ph) % 1
                if u < duty: z = stride * (.5 - u / duty); y = 0; pitch = .45 * max(0, (u / duty - .65) / .35) ** 2 * (1 if leg[0] == 'H' else .8); flat = pitch * .8
                else: v = (u - duty) / (1 - duty); z = stride * (-.5 + ease(v)); y = lift * math.sin(math.pi * v) ** .8; pitch = .45 * (1 - v) ** 2 + .9 * math.sin(math.pi * v) * (.7 if leg[0] == 'H' else 1); flat = pitch * 1.0
                feet[leg] = (0, y, z, pitch, flat)
            out.append(self.frame(body(t * 2 * math.pi), feet))
        return out, dict(loop=True, metres=stride * self.tall / duty)
    def all(self, hound):
        s, c = math.sin, math.cos; k = self.calm; breath = lambda t: dict(chest=.012 * s(t * 2.1), neck=.03 * s(t * 2.1 + .5), jaw=.05 + .03 * s(t * 2.1), tailY=.10 * s(t * 1.05), lift=.04 * s(t * 1.05)); two = 2 * math.pi / 1.05
        clips = {}; fold = dict(lift=-.55, open=.55) if self.wings else {}
        clips['stand'] = (self.keys(two / 1, [(0, fold)], lambda t: {**breath(t), 'headY': .18 * s(t * 1.05), 'y': -.006 * s(t * 2.1)}), dict(loop=True))
        clips['walk'] = self.gait(1.15 / k, {'H.L': 0, 'F.L': .75, 'H.R': .5, 'F.R': .25}, .62, .64, .13, lambda a: {**fold, 'y': -.02 + .012 * c(2 * a), 'roll': .035 * s(a), 'bend': .06 * s(a), 'neck': .05 * c(2 * a), 'tailY': .16 * s(a), 'wave': a, 'headY': -.05 * s(a), 'jaw': .06})
        if hound: clips['run'] = self.gait(.50, {'H.L': 0, 'H.R': .10, 'F.L': .52, 'F.R': .62}, 1.05, .34, .30, lambda a: dict(y=-.05 + .055 * s(a + .6), pitch=.13 * c(a + .3), chest=-.30 * c(a - .3), neck=.16 + .12 * c(a + .4), head=-.12 - .1 * c(a), jaw=.25 + .1 * s(a), tail=-.5 + .25 * s(a), tailY=.06 * s(a)))
        else: clips['run'] = self.gait(.80, {'H.L': 0, 'F.R': .03, 'H.R': .5, 'F.L': .53}, 1.0, .42, .26, lambda a: dict(y=-.03 + .035 * c(2 * a), roll=.05 * s(a), pitch=.03 * c(2 * a), bend=.10 * s(a), neck=.22 + .07 * c(2 * a), head=-.12, jaw=.12, tailY=.20 * s(a), wave=a, lift=-.10 + .40 * s(2 * a), open=.15, sag=-.2 * c(2 * a)))
        spread = dict(lift=.35, open=-.12) if self.wings else {}; up = dict(pitch=-.20, y=.05, z=-.12, neck=-.45, head=.35, jaw=.35)
        # a bite: back on the haunches, forward with everything, and back
        bite = [(0, dict(fold, jaw=.05)), (.28, dict(z=-.16, y=-.06, pitch=-.08, neck=-.40, head=.30, jaw=.30, **spread)), (.44, dict(z=.26, y=-.05, pitch=.10, neck=.50, head=-.30, jaw=.75)), (.52, dict(jaw=-.02)), (.66, dict(headZ=.25, headY=.2)), (1.0, dict(z=0, y=0, pitch=0, neck=0, head=0, jaw=.05, headZ=0, headY=0, **fold))]
        clips['attack'] = (self.keys(1.0, bite), dict(loop=False, events=[dict(at=.48, name='hit')]))
        # a paw across
        paw = [(0, dict(fold, jaw=.05)), (.32, {**up, **spread, 'yaw': -.16, 'F.R': (.16, .55, .10, .9, .5), 'roll': .06}), (.48, {'yaw': .22, 'pitch': .06, 'y': -.05, 'z': .14, 'neck': .15, 'head': -.05, 'jaw': .5, 'F.R': (-.26, .10, .62, -.1, 0)}), (.60, {'F.R': (-.30, 0, .45, 0, 0)}), (1.05, {'yaw': 0, 'pitch': 0, 'y': 0, 'z': 0, 'neck': 0, 'head': 0, 'jaw': .05, 'roll': 0, 'F.R': (0, 0, 0, 0, 0), **fold})]
        clips['attack_2'] = (self.keys(1.1, paw), dict(loop=False, events=[dict(at=.48, name='hit')]))
        # the big one: rears up, holds it shaking, and comes down on both paws, mouth open; dragons breathe in for it, hounds howl
        rear = {'pitch': -.62 if hound else -.42, 'y': .14, 'z': -.20, 'chest': -.15, 'neck': -.55, 'head': .05 if hound else .75, 'jaw': .55, 'F.L': (0, .85, .05, 1.0, .6), 'F.R': (0, .72, .12, 1.1, .6), 'tail': .35, **(dict(lift=.75, open=-.30) if self.wings else {})}
        shake = lambda t: {} if t < .8 or t > 3.7 else dict(roll=.018 * s(t * 26) * ease((t - .8) / 2.5), headZ=.05 * s(t * 21) * ease((t - .8) / 2.5), lift=.06 * s(t * 9))
        clips['windup'] = (self.keys(4.9, [(0, dict(fold, jaw=.05)), (.45, dict(y=-.12, z=-.10, pitch=.05, neck=.25, head=-.1, jaw=.1)), (1.15, rear), (3.68, {**rear, 'pitch': rear['pitch'] * 1.12, 'neck': -.65, 'jaw': .30}), (4.0, {'pitch': .12, 'y': -.14, 'z': .22, 'chest': .10, 'neck': .45, 'head': -.25, 'jaw': .80, 'F.L': (.04, 0, .20, 0, 0), 'F.R': (-.04, 0, .26, 0, 0), 'tail': -.35, **(dict(lift=-.65, open=.1) if self.wings else {})}), (4.3, dict(y=-.12)), (4.9, {'pitch': 0, 'y': 0, 'z': 0, 'chest': 0, 'neck': 0, 'head': 0, 'jaw': .05, 'F.L': (0, 0, 0), 'F.R': (0, 0, 0), 'tail': 0, **fold})], shake), dict(loop=False, events=[dict(at=4.0, name='hit')]))
        clips['hit'] = (self.keys(.5, [(0, dict(fold, jaw=.05)), (.10, dict(z=-.10, y=-.05, pitch=-.06, neck=-.30, neckY=.30, head=.2, headZ=-.25, jaw=.5)), (.5, dict(z=0, y=0, pitch=0, neck=0, neckY=0, head=0, headZ=0, jaw=.05))]), dict(loop=False))
        # a hound falls onto its side; a dragon sinks onto its belly, neck along the ground and wings spread out
        if self.wings:
            low = -(self.rig.at['Hips'][1] / self.tall) + .30; out = {'F.L': (-.28, 0, .22, .9, .1), 'F.R': (.30, 0, .10, .9, .1), 'H.L': (-.30, 0, .30, .9, .1), 'H.R': (.28, 0, .22, .9, .1)}
            fall = [(0, dict(fold, jaw=.05)), (.40, dict(pitch=-.16, neck=-.60, head=.5, jaw=.7, y=.02, **spread)), (1.0, {'pitch': .10, 'y': low * .55, 'neck': -.1, 'head': .1, 'lift': .2, **{k: tuple(.5 * x for x in v) for k, v in out.items()}}), (1.5, {'pitch': 0, 'roll': -.10, 'y': low, 'neck': 1.0, 'neckY': .25, 'head': -.75, 'headZ': .25, 'jaw': .35, 'tail': -.12, 'lift': -.36, 'open': .10, 'sag': -.06, **out}), (1.64, dict(neck=.92, y=low + .015)), (1.85, dict(neck=1.02, y=low)), (2.2, {})]
        else:
            low = -(self.rig.at['Hips'][1] / self.tall) + .24; out = {'F.L': (.28, .20, .22, -.6, -.5), 'F.R': (.55, .06, .30, -.6, -.5), 'H.L': (.28, .20, .15, -.6, -.5), 'H.R': (.55, .06, .05, -.6, -.5)}
            fall = [(0, dict(jaw=.05)), (.30, dict(pitch=-.14, neck=-.60, head=.5, jaw=.7, y=.02)), (.75, {'pitch': .16, 'y': -.30, 'neck': .2, 'head': 0, 'F.L': (.05, 0, -.10, .4, .3), 'F.R': (.1, 0, .1, .4, .3)}), (1.25, {'pitch': 0, 'roll': -1.25, 'y': low, 'x': -.05, 'neck': .10, 'headZ': -.1, 'jaw': .45, 'tail': -.1, **out}), (1.42, dict(y=low + .02, neck=0)), (1.65, dict(y=low, neck=.12)), (1.9, {})]
        clips['death'] = (self.keys(fall[-1][0], fall), dict(loop=False))
        return clips

def leg(front, x, pts): U, L, S, P = pts; a = 'F' if front else 'H'; p = 'Chest' if front else 'Hips'; return {f'{a}{k}.{s}': (p if i == 0 else f'{a}{"ULSP"[i - 1]}.{s}', (sx * q[0], q[1], q[2])) for s, sx in (('L', -1), ('R', 1)) for i, (k, q) in enumerate(zip('ULSP', pts))}
def sides(blobs):
    """what is named with .R, on both sides"""
    out = []
    for b in blobs: out.append(b); 
    for b in blobs:
        if b[0].endswith('.R'): m = lambda p: (-p[0], p[1], p[2]); out.append((b[0][:-1] + 'L', m(b[1]), m(b[2]), *b[3:]))
    return out

def hellhound():
    rig = Rig({'Hips': (None, (0, .86, -.42)), 'Spine': ('Hips', (0, .88, -.14)), 'Chest': ('Spine', (0, .88, .12)), 'Neck1': ('Chest', (0, .95, .40)), 'Neck2': ('Neck1', (0, 1.07, .54)), 'Head': ('Neck2', (0, 1.17, .66)), 'Jaw': ('Head', (0, 1.115, .725)), 'Tail1': ('Hips', (0, .90, -.58)), 'Tail2': ('Tail1', (0, .84, -.76)), 'Tail3': ('Tail2', (0, .74, -.94)), **leg(True, 1, [(.13, .80, .30), (.155, .55, .17), (.135, .25, .27), (.135, .075, .29)]), **leg(False, 1, [(.115, .82, -.44), (.150, .56, -.28), (.135, .31, -.55), (.135, .075, -.47)])})
    J = rig.at; g = Hide(rig); r2 = np.random.default_rng(4)
    blobs = sides([('Chest', (0, .80, .30), (0, .82, .02), .205, .195, .86), ('Chest', (0, .92, .30), (0, .96, .12), .13, .13), ('Spine', (0, .84, .02), (0, .87, -.22), .185, .130, .85), ('Hips', (0, .88, -.22), (0, .87, -.48), .130, .135, .95), ('Neck1', (0, .92, .34), (0, 1.05, .52), .185, .150, .9), ('Neck2', (0, 1.06, .52), (0, 1.15, .64), .148, .118, .95), ('Head', (0, 1.180, .67), (0, 1.185, .74), .118, .104, 1.18), ('Head', (0, 1.165, .80), (0, 1.140, .955), .070, .054, 1.12), ('Head.R'[:4], (0, 1.225, .77), (0, 1.19, .84), .045, .03), ('Head', (.075, 1.13, .70), (.055, 1.13, .78), .060, .040), ('Head', (-.075, 1.13, .70), (-.055, 1.13, .78), .060, .040),
        ('Jaw', (0, 1.075, .74), (0, 1.000, .915), .046, .032, 1.30), ('Tail1', J['Tail1'], J['Tail2'], .062, .044), ('Tail2', J['Tail2'], J['Tail3'], .044, .032), ('Tail3', J['Tail3'], (0, .66, -1.10), .032, .012),
        ('Chest', (.09, .84, .30), (.13, .74, .27), .115, .105, .75), ('FU.R', (.135, .78, .28), J['FL.R'], .098, .060, .8), ('FL.R', J['FL.R'], J['FS.R'], .058, .038, .95), ('FS.R', J['FS.R'], J['FP.R'], .038, .036), ('FP.R', (.135, .050, .30), (.135, .042, .38), .050, .046, 1.15),
        ('Hips', (.075, .84, -.44), (.115, .78, -.42), .115, .115, .8), ('HU.R', (.125, .78, -.42), J['HL.R'], .120, .070, .72), ('HL.R', J['HL.R'], J['HS.R'], .064, .034, .9), ('HS.R', J['HS.R'], J['HP.R'], .034, .034), ('HP.R', (.135, .048, -.46), (.135, .042, -.38), .048, .044, 1.15)])
    dark, black = 'hidebody#4A2C26', 'hidebody#241A1A'; soot = lambda P: P[:, 1] + .05 * paintnoise(P, 3)
    g.flesh(blobs, lambda P, N: np.where((soot(P) < .34) | ((P[:, 2] > .90) & (P[:, 1] > .9)) | (soot(P) > .99) & (P[:, 2] < .5), black, dark), lambda P, N: np.clip(.92 + .22 * N[:, 1] + .10 * paintnoise(P, 5), .5, 1.25), .0175, .022, .026)
    # what burns in it: cracks along the ribs, the shoulders and the thighs, and a mane of fire down its back
    def crack(p, d, way, n, wide):
        q = np.array(p, float); pts, ws = [], []
        for i in range(n): a, N_, w = g.on_skin(q, d); pts.append(a + N_ * .001); ws.append(w); q = q + np.array(way) + r2.normal(0, .016, 3) * [0, 1, 1]
        k = len(pts); at = np.array(pts); g.sweep(at, SQUARE(.4), [(wide * math.sin(math.pi * (i + .4) / k) + .002, .008) for i in range(k)], 'fire', side=None, w=None) if False else [(g.hang(ws[i]), g.sweep([at[i], at[i + 1]], ROUND(5), [wide * (.4 + .6 * math.sin(math.pi * (i + .5) / k)), wide * (.4 + .6 * math.sin(math.pi * min(k - 1, i + 1.5) / k))], 'ember', side=None)) for i in range(k - 1)]
    for s in (-1, 1):
        for z in (.26, .16, .06, -.04, -.13): crack((0, .96, z), (s, .15, 0), (0, -.045, -.018), 6, .014)
        for y, z in ((.82, .34), (.76, -.40), (.70, -.36)): crack((0, y, z), (s, 0, 0), (0, -.045, .012), 4, .016)
        crack((0, 1.10, .50), (s, 0, 0), (0, -.03, -.03), 4, .013)
    spine = [('Neck2', 1.17, .56), ('Neck1', 1.12, .46), ('Neck1', 1.09, .36), ('Chest', 1.09, .26), ('Chest', 1.09, .15), ('Chest', 1.07, .04), ('Spine', 1.04, -.07), ('Spine', 1.02, -.18), ('Hips', 1.01, -.29), ('Hips', 1.0, -.40), ('Hips', .98, -.51)]
    for i, (b, y, z) in enumerate(spine):
        g.on(b); size = .13 - .006 * i; top, _, _ = g.on_skin(np.array([0, y - .15, z]), UP)
        for x, k, m in ((0, 1, 'fire'), (-.030, .7, 'ember'), (.030, .7, 'ember'), (0, .55, 'fire_core')): o = np.array([x, 0, .012 if m == 'fire_core' else 0]); g.sweep(curve([top + o - UP * .02, top + o + np.array([x * .5, size * .55 * k, -size * .15]), top + o + np.array([x * .3, size * 1.15 * k, -size * .75 * k])], 4), SQUARE(.7), [(.040 * k, .062 * k)] * 2 + [(.036 * k, .052 * k), (.028 * k, .040 * k), (.024 * k, .034 * k), (.016 * k, .022 * k), (.010 * k, .012 * k), (.005, .006), (.001, .001)], m, side=(1, 0, 0))
    g.on('Tail3'); [g.sweep(curve([np.array([x, .70, -1.03]), np.array([x * 2, .72, -1.14]), np.array([x, .80, -1.26 + abs(x)])], 4), SQUARE(.7), [(.03, .04), (.045, .06), (.045, .06), (.04, .05), (.035, .045), (.025, .03), (.015, .02), (.008, .01), (.001, .001)], m, side=(1, 0, 0)) for x, m in ((0, 'fire'), (.018, 'ember'), (-.018, 'ember'))]
    # the head
    g.on('Head')
    for s in (-1, 1):
        e = g.on_skin(np.array([0, 1.195, .76]), (s * .75, .22, .75))[0]; g.ball(e, (.021, .015, .019), 'eyeglow', n=12); g.sweep(curve([e + [-s * .034, .000, .030], e + [0, .022, .010], e + [s * .034, .034, -.030]], 4), SQUARE(.6), [(.014, .016), (.024, .022), (.010, .010)], black, side=None); g.sweep(curve([(s * .060, 1.25, .69), (s * .115, 1.33, .62), (s * .135, 1.37, .52)], 4), SQUARE(.5), [(.062, .030), (.056, .024), (.044, .018), (.03, .012), (.002, .002)], black, side=(1, 0, 0)); g.sweep(curve([(s * .040, 1.27, .72), (s * .070, 1.35, .64), (s * .055, 1.41, .54)], 5), ROUND(9), [.036, .026, .002], 'bone', side=None)
        g.ball((s * .016, 1.150, 1.010), (.009, .007, .006), 'plain#0A0707', n=8)
        for i in range(6): z = .985 - i * .026; g.sweep([(s * (.022 + i * .0055), 1.112 + i * .003, z), (s * (.023 + i * .006), 1.072 + (.012 if i != 1 else -.012), z + .002)], ROUND(6), [.013 if i != 1 else .018, .001], 'bone', side=None)
    g.ball((0, 1.156, .998), (.028, .022, .020), 'plain#120C0C', n=12); g.on('Jaw')
    for s in (-1, 1): [g.sweep([(s * (.022 + i * .005), 1.018 + i * .011, .925 - i * .028), (s * (.024 + i * .005), 1.060 + i * .011 + (.016 if i == 0 else 0), .935 - i * .028)], ROUND(6), [.012 if i else .016, .001], 'bone', side=None) for i in range(5)]
    g.sweep(curve([(0, 1.105, .76), (0, 1.075, .85), (0, 1.035, .93)], 3), SQUARE(.6), [(.040, .012), (.042, .012), (.03, .010), (.01, .006)], 'ember', side=(1, 0, 0))
    for a in 'FH':
        for s, sx in (('L', -1), ('R', 1)): g.on(f'{a}P_{s}'); z = J[f'{a}P.R'][2]; [g.sweep(curve([(sx * .135 + u * .034, .045, z + .110 - abs(u) * .02), (sx * .135 + u * .038, .046, z + .145 - abs(u) * .02), (sx * .135 + u * .038, .012, z + .170 - abs(u) * .02)], 3), ROUND(7), [.020, .015, .002], 'bone', side=None) for u in (-1, -.35, .35, 1)]
    return g, Moves(rig, .80, 3).all(True)

def paintnoise(P, seed): from person import scatter; return scatter(P, seed, .10)

def dragon(body, belly, wing, horn, eye='eyeglow'):
    rig = Rig({'Hips': (None, (0, 1.18, -.58)), 'Spine': ('Hips', (0, 1.24, -.15)), 'Chest': ('Spine', (0, 1.24, .25)), 'Neck1': ('Chest', (0, 1.40, .78)), 'Neck2': ('Neck1', (0, 1.72, 1.12)), 'Head': ('Neck2', (0, 2.02, 1.36)), 'Jaw': ('Head', (0, 1.93, 1.47)), 'Tail1': ('Hips', (0, 1.18, -1.00)), 'Tail2': ('Tail1', (0, 1.00, -1.48)), 'Tail3': ('Tail2', (0, .74, -1.98)), 'Tail4': ('Tail3', (0, .52, -2.46)),
        **leg(True, 1, [(.27, 1.12, .52), (.36, .74, .32), (.335, .36, .52), (.335, .12, .56)]), **leg(False, 1, [(.25, 1.14, -.60), (.37, .78, -.32), (.335, .42, -.74), (.335, .12, -.62)]), **{f'W{i}.{s}': ('Chest' if i == 1 else f'W{i - 1}.{s}', (sx * q[0], q[1], q[2])) for s, sx in (('L', -1), ('R', 1)) for i, q in ((1, (.17, 1.56, .36)), (2, (.72, 2.12, .10)), (3, (1.28, 2.20, .50)))}})
    J = rig.at; g = Hide(rig); r2 = np.random.default_rng(5)
    blobs = sides([('Chest', (0, 1.14, .46), (0, 1.16, .12), .345, .355, .84), ('Chest', (0, 1.36, .40), (0, 1.38, .16), .20, .20), ('Spine', (0, 1.16, .10), (0, 1.17, -.30), .350, .300, .84), ('Hips', (0, 1.18, -.30), (0, 1.18, -.72), .285, .260, .88), ('Neck1', (0, 1.30, .62), (0, 1.66, 1.06), .235, .155, .85), ('Neck2', (0, 1.68, 1.08), (0, 1.98, 1.33), .152, .122, .88), ('Head', (0, 2.045, 1.40), (0, 2.04, 1.52), .130, .118, 1.02), ('Head', (0, 2.000, 1.60), (0, 1.945, 1.88), .086, .066, 1.18), ('Head', (0, 1.985, 1.86), (0, 1.975, 1.88), .046, .040, 1.3),
        ('Jaw', (0, 1.885, 1.50), (0, 1.800, 1.79), .064, .044, 1.35), ('Tail1', J['Tail1'] + [0, 0, .1], J['Tail2'], .205, .140, .9), ('Tail2', J['Tail2'], J['Tail3'], .138, .095, .92), ('Tail3', J['Tail3'], J['Tail4'], .094, .058), ('Tail4', J['Tail4'], (0, .42, -2.90), .056, .018),
        ('Chest', (.18, 1.18, .50), (.25, 1.06, .48), .20, .18, .8), ('FU.R', (.27, 1.10, .50), J['FL.R'], .170, .102, .82), ('FL.R', J['FL.R'], J['FS.R'], .100, .070, .95), ('FS.R', J['FS.R'], J['FP.R'], .070, .068), ('FP.R', (.335, .080, .57), (.335, .064, .72), .084, .066, 1.35),
        ('Hips', (.15, 1.16, -.60), (.24, 1.06, -.56), .21, .21, .8), ('HU.R', (.28, 1.06, -.55), J['HL.R'], .225, .125, .74), ('HL.R', J['HL.R'], J['HS.R'], .118, .066, .9), ('HS.R', J['HS.R'], J['HP.R'], .066, .066), ('HP.R', (.335, .078, -.61), (.335, .064, -.46), .082, .064, 1.35), ('Chest', (.10, 1.44, .36), (.17, 1.55, .36), .12, .08)])
    def under(P, N): low = np.interp(P[:, 2], [-2.9, -1.0, -.6, .5, .78, 1.12, 1.36], [-.2, 1.02, .98, 1.0, 1.22, 1.58, 1.88]); return (np.abs(P[:, 0]) < np.interp(P[:, 2], [-2, -1, -.5, .5, 1.1, 1.4], [.03, .10, .18, .19, .11, .07])) & (N[:, 1] * .8 + N[:, 2] * np.interp(P[:, 2], [.4, .8], [0, .9]) * 1 < (-.25 if True else 0)) & (P[:, 2] < 1.42) | (np.abs(P[:, 0]) < np.interp(P[:, 2], [.4, .6, 1.4], [0, .16, .06])) & (N[:, 2] > .25) & (P[:, 2] > .45) & (P[:, 2] < 1.40) & (P[:, 1] > .85)
    g.flesh(blobs, lambda P, N: np.where(under(P, N), belly, body), lambda P, N: np.clip(.92 + .24 * N[:, 1] + .09 * paintnoise(P * .5, 5), .45, 1.25), .032, .042, .05)
    # belly plates: bands across the chest and the throat
    for y, z, b, wide in [(0, z, 'Spine' if z < .05 else 'Chest', .20) for z in np.linspace(-.50, .44, 8)]:
        p, N_, w = g.on_skin(np.array([0, 1.15, z]), -UP); g.hang(w); g.sweep(curve([p + [-wide, .05, -.02], p + [-wide * .5, -.004, 0], p + [0, -.010, .012], p + [wide * .5, -.004, 0], p + [wide, .05, -.02]], 4), SQUARE(.6), [(.05, .012), (.11, .024), (.12, .028), (.11, .024), (.05, .012)], belly, side=(0, 0, 1))
    for t in np.linspace(.05, .95, 9):
        c = np.array([0, 1.22, .66]) * (1 - t) + np.array([0, 1.94, 1.36]) * t; d = unit(np.array([0, -.62, 1.0])); p, N_, w = g.on_skin(c, d); wd = .15 - .07 * t; g.hang(w); g.sweep(curve([p + [-wd, .0, -.05], p + [-wd * .5, 0, -.008], p + d * .010, p + [wd * .5, 0, -.008], p + [wd, .0, -.05]], 4), SQUARE(.6), [(.04, .010), (.080, .020), (.085, .024), (.080, .020), (.04, .010)], belly, side=unit(np.array([0, 1., .7])))
    # spikes from the brow to the end of the tail
    way = curve([(0, 2.16, 1.36), (0, 1.90, 1.08), (0, 1.62, .74), (0, 1.56, .36), (0, 1.52, -.1), (0, 1.46, -.6), (0, 1.36, -1.0), (0, 1.13, -1.48), (0, .83, -1.98), (0, .58, -2.46), (0, .45, -2.8)], 3); n = len(way)
    for i, c in enumerate(way):
        c = np.array(c); T_ = unit(np.array(way[min(i + 1, n - 1)]) - np.array(way[max(i - 1, 0)])); up = unit(UP - T_ * (T_ @ UP)); p, N_, w = g.on_skin(c - up * .10, up); size = np.interp(i / n, [0, .15, .4, .7, 1], [.11, .15, .19, .14, .05]); g.hang(w); g.sweep(curve([p - up * .03, p + up * size * .5 + T_ * size * .16, p + up * size * .95 + T_ * size * .55], 3), SQUARE(.75), [(.032, size * .62), (.026, size * .5), (.020, size * .36), (.013, size * .22), (.007, size * .1), (.001, .001)], horn, side=(1, 0, 0))
    g.on('Tail4'); [g.sweep(curve([(0, .43, -2.80), (s * .10, .42, -2.92), (s * .03, .40, -3.16)], 4), SQUARE(.7), [(.03, .05), (.03, .12), (.028, .13), (.02, .08), (.002, .002)], horn, side=UP) for s in (-1, 1)]
    # the head: horns, brows, nostrils, teeth, a beard of spines on the jaw
    g.on('Head')
    for s in (-1, 1):
        g.sweep(curve([(s * .070, 2.13, 1.38), (s * .115, 2.25, 1.24), (s * .150, 2.33, 1.02), (s * .120, 2.44, .82)], 5), ROUND(10), [.066, .054, .036, .002], horn, side=None); g.sweep(curve([(s * .110, 2.00, 1.36), (s * .185, 2.01, 1.24), (s * .215, 2.06, 1.10)], 4), ROUND(8), [.044, .030, .002], horn, side=None); g.sweep(curve([(s * .105, 1.92, 1.40), (s * .165, 1.88, 1.30), (s * .180, 1.89, 1.18)], 4), ROUND(8), [.034, .022, .002], horn, side=None)
        e = g.on_skin(np.array([0, 2.05, 1.53]), (s, .30, .38))[0]; g.ball(e, (.026, .026, .034), eye, n=14); g.box((.010, .040, .010), e + [s * .021, 0, .010], 'plain#080606', bevel=.002); g.sweep(curve([e + [-s * .040, .006, .080], e + [s * .010, .036, .020], e + [s * .018, .050, -.060], e + [s * .030, .075, -.120]], 4), SQUARE(.6), [(.020, .024), (.040, .034), (.036, .030), (.004, .004)], body, side=None, tint=.8)
        g.ball((s * .040, 1.985, 1.925), (.015, .012, .010), 'plain#0A0706', n=8); g.sweep(curve([(s * .055, 1.955, 1.94), (s * .100, 1.965, 1.78), (s * .118, 1.985, 1.62)], 4), ROUND(7), [.012, .020, .012], body, side=None, tint=.85)
        for i in range(10): z = 1.920 - i * .034; big = .060 if i in (1, 4) else .038; x = np.interp(z, [1.6, 1.85, 1.93], [.092, .068, .040]); g.sweep([(s * x, 1.920 + (1.92 - z) * .06, z), (s * x * 1.02, 1.920 + (1.92 - z) * .06 - big, z + .004)], ROUND(6), [.022 if big > .05 else .016, .001], 'bone', side=None)
    g.on('Jaw')
    for s in (-1, 1): [g.sweep([(s * np.interp(z, [1.55, 1.8, 1.86], [.074, .056, .030]), 1.840 + (1.85 - z) * .28, z - .02), (s * np.interp(z, [1.55, 1.8, 1.86], [.078, .060, .032]), 1.884 + (1.85 - z) * .28 + (.016 if i == 0 else 0), z - .010)], ROUND(6), [.016, .001], 'bone', side=None) for i, z in enumerate(np.linspace(1.85, 1.58, 8))]; [g.sweep(curve([(s * .05, 1.80 + (1.74 - z) * .28, z), (s * .075, 1.755 + (1.74 - z) * .28, z - .03), (s * .080, 1.73 + (1.74 - z) * .28, z - .10)], 3), ROUND(6), [.024, .016, .001], horn, side=None) for z in (1.74, 1.64, 1.54)]
    g.sweep(curve([(0, 1.925, 1.52), (0, 1.885, 1.66), (0, 1.845, 1.80)], 3), SQUARE(.6), [(.07, .02), (.07, .02), (.05, .016), (.012, .008)], 'cloth#A3323A', side=(1, 0, 0))
    for a in 'FH':
        for s, sx in (('L', -1), ('R', 1)):
            z = J[f'{a}P.R'][2]; g.on(f'{a}P_{s}'); [g.sweep(curve([(sx * .335 + u * .075, .075, z + .165 - abs(u) * .04), (sx * .335 + u * .085, .080, z + .235 - abs(u) * .04), (sx * .335 + u * .085, .014, z + .290 - abs(u) * .04)], 3), ROUND(8), [.044, .034, .002], horn, side=None) for u in (-1, 0, 1)]; [g.ball((sx * .335 + u * .070, .062, z + .130 - abs(u) * .04), (.044, .046, .070), body, n=12) for u in (-1, 0, 1)]
    # wings: an arm, a thumb, four fingers and the skin between them
    for s, sx in (('L', -1), ('R', 1)):
        m = np.array([sx, 1, 1.]); S_, E_, H_ = J['W1.R'], J['W2.R'], J['W3.R']; tips = [np.array(q, float) for q in ((2.35, 2.02, .02), (2.18, 1.50, -.62), (1.66, 1.18, -1.06), (1.02, 1.14, -1.08))]; w1, w2, w3 = (rig.w(**{f'W{i}_{s}': 1}) for i in (1, 2, 3)); ch = rig.w(Chest=1)
        g.hang(w1); g.sweep([S_ * m, (S_ * .5 + E_ * .5 + [0, .03, 0]) * m, E_ * m], ROUND(12), [.150, .105, .085], body, side=None); g.ball(E_ * m, .050, body, n=10); g.hang(w2); g.sweep([E_ * m, (E_ + H_) / 2 * m, H_ * m], ROUND(12), [.082, .072, .066], body, side=None); g.hang(w3); g.ball(H_ * m, .042, body, n=10); g.sweep(curve([H_ * m, (H_ + [.06, .10, .08]) * m, (H_ + [.03, .20, .12]) * m], 4), ROUND(8), [.05, .034, .002], horn, side=None)
        mid = lambda a, b, up: [a, (a + b) / 2 + np.array([0, up, 0]), b]; ribs = [curve(mid(S_ + [-.05, -.06, -.02], np.array([.22, 1.34, -.62]), -.02), 6), curve(mid(E_, np.array([.62, 1.22, -.92]), .06), 6)] + [curve(mid(H_, t, .13), 6) for t in tips[::-1]]
        for t in ribs[2:]: g.sweep([p * m for p in t], ROUND(8), [.046 - .038 * i / 12 for i in range(len(t))], body, side=None)
        hang = [lambda v: ch * (.3 + .5 * v) + w1 * (.7 - .5 * v), lambda v: w1 * (.5 - .0 * v) + w2 * .5 if v < .3 else w1 * .4 + w2 * .6, *[lambda v: w3] * 4]; rows, W = [], []
        for i in range(len(ribs) - 1):
            for u in np.linspace(0, 1, 7)[: 7 if i == len(ribs) - 2 else 6]:
                row, ww = [], []
                for j, v in enumerate(np.linspace(0, 1, 13)): a, b = np.array(ribs[i][j]), np.array(ribs[i + 1][j]); pull = 1 - .20 * math.sin(math.pi * u) * v ** 2; a0, b0 = np.array(ribs[i][0]), np.array(ribs[i + 1][0]); p = (a0 + (a - a0) * pull) * (1 - u) + (b0 + (b - b0) * pull) * u; p = p - UP * .05 * math.sin(math.pi * u) * math.sin(math.pi * v); row.append(p * m); ww.append(hang[i](v) * (1 - u) + hang[i + 1](v) * u)
                rows.append(row if sx > 0 else row[::-1]); W.append(ww if sx > 0 else ww[::-1])
        gear.cloth(g, rows, np.array(W), wing, .008, None)
    return g, Moves(rig, 1.18, 4, True, .8).all(False)

ALL = dict(hellhound=hellhound, green_dragon=lambda: dragon('scales#5C8240', 'scales#D2BE78', 'leather#8DB35A', 'bone'), black_dragon=lambda: dragon('scales#3A3944', 'scales#8E5A4E', 'leather#5A3444', 'plain#1E1B20', 'eyeglow'))
def one(a): n, to = a; g, clips = ALL[n](); return n, g.save(f'{to}/creatures/{n}/{n}.glb', clips)
if __name__ == '__main__':
    from multiprocessing import Pool
    to = sys.argv[1]; only = sys.argv[2].split(',') if len(sys.argv) > 2 else list(ALL)
    for m in ('metal', 'leather', 'cloth', 'plain', 'scales', 'stone'): paint.pictures(m)
    with Pool(min(3, len(only))) as p:
        for r in p.imap(one, [(n, to) for n in only]): print(*r, flush=True)
