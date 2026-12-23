"""People of our own: a body from MakeHuman's open base mesh (CC0) on the 21 named bones of Engine/Motion, cut into pieces that can be swapped, and a painter that lays colour on in dabs.

    MH=/tmp/mh/data/anny/data/mpfb2/   the open data: 3dobjs, targets, rigs, textures (the anny package on PyPI carries it)

Axes are the engine's: x right, y up, z ahead; .L is where x is negative. rider.py shows how to use it."""
import functools, gzip, json, math, os
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree

MH = os.environ.get('MH', '/tmp/mh/data/anny/data/mpfb2/'); PICTURES = '/tmp/rider-models/pictures/'
BONES = ['Hips', 'Spine', 'Chest', 'Neck', 'Head', 'Shoulder.L', 'UpperArm.L', 'LowerArm.L', 'Hand.L', 'Shoulder.R', 'UpperArm.R', 'LowerArm.R', 'Hand.R', 'UpperLeg.L', 'LowerLeg.L', 'Foot.L', 'Toe.L', 'UpperLeg.R', 'LowerLeg.R', 'Foot.R', 'Toe.R']
PARENT = [-1, 0, 1, 2, 3, 2, 5, 6, 7, 2, 9, 10, 11, 0, 13, 14, 15, 0, 17, 18, 19]; B = {n: i for i, n in enumerate(BONES)}
def unit(v): return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)
def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def rot(axis, a):
    x, y, z = unit(np.asarray(axis, float)); c, s = math.cos(a), math.sin(a); C = 1 - c
    return np.array([[c + x * x * C, x * y * C - z * s, x * z * C + y * s], [y * x * C + z * s, c + y * y * C, y * z * C - x * s], [z * x * C - y * s, z * y * C + x * s, c + z * z * C]])


@functools.lru_cache(None)
def base():
    """points, uv and the quads of each group: rows of (point, uv)"""
    V, VT, G, g = [], [], {}, None
    for l in open(MH + '3dobjs/base.obj'):
        if l.startswith('v '): V.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): VT.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('g '): g = l.split()[1]
        elif l.startswith('f '): G.setdefault(g, []).append([[int(y or 0) - 1 for y in x.split('/')[:2]] for x in l.split()[1:5]])
    return np.array(V), np.array(VT), {k: np.array(v) for k, v in G.items()}
@functools.lru_cache(None)
def target(n):
    i, d = [], []
    for l in gzip.open(MH + 'targets/' + n + '.target.gz', 'rt'):
        q = l.split()
        if len(q) == 4 and q[0].isdigit(): i.append(int(q[0])); d.append([float(x) for x in q[1:]])
    return np.array(i, int), np.array(d, float).reshape(-1, 3)
def shaped(male=1., old=.1, muscle=.6, weight=.5, folk='caucasian', **s):
    """points of the base mesh for a set of sliders; names like 'nose/nose-hump': -1..1, 'lr-' stands for both sides"""
    V = base()[0].copy()
    def add(n, w):
        if abs(w) > 1e-6: i, d = target(n); V[i] += d * w
    three = lambda v: [('min', max(0, 1 - 2 * v)), ('average', 1 - abs(2 * v - 1)), ('max', max(0, 2 * v - 1))]
    for g, wg in (('male', male), ('female', 1 - male)):
        for a, wa in (('young', 1 - old), ('old', old)):
            add(f'macrodetails/{folk}-{g}-{a}', wg * wa)
            for x, wx in three(muscle):
                for y, wy in three(weight): add(f'macrodetails/universal-{g}-{a}-{x}muscle-{y}weight', wg * wa * wx * wy)
    for k, w in s.items():
        for side in (('l-', 'r-') if os.path.basename(k)[:3] == 'lr-' else ('',)):
            n = k.replace('lr-', side); ends = ('-incr', '-up', '-out', '-forward', '-convex', '') if w >= 0 else ('-decr', '-down', '-in', '-backward', '-concave')
            pick = next((n + e for e in ends if os.path.exists(MH + 'targets/' + n + e + '.target.gz')), None)
            if pick is None: raise KeyError(k)
            add(pick, abs(w))
    return V


class Body:
    """at: points; W: points x 21 weights; joints: 21 x 3; quads and their uv; eyes"""
    def __init__(self, tall, head=1.0, hands=1.0, curl=1.0, **sliders):
        V = shaped(**sliders); _, self.VT, self.G = base(); rig = json.load(open(MH + 'rigs/standard/rig.game_engine.json')); rig = rig.get('bones', rig); raw = json.load(open(MH + 'rigs/standard/weights.game_engine.json'))['weights']
        self.quads = self.G['body']; skin = np.unique(self.quads[:, :, 0]); lo, hi = V[skin, 1].min(), V[skin, 1].max(); self.k = tall / (hi - lo)
        V = (V - [0, lo, 0]) * self.k; V[:, 0] *= -1; cube = lambda n: V[np.unique(self.G[n][:, :, 0])].mean(0)
        joint = {n: cube(b['head']['cube_name']) for n, b in rig.items() if b['head'].get('cube_name')}; tip = {n: cube(b['tail']['cube_name']) for n, b in rig.items() if b['tail'].get('cube_name')}
        w = {n: np.zeros(len(V)) for n in raw}
        for n, rows in raw.items():
            for i, x in rows: w[n][int(i)] += x
        self.finger = np.zeros(len(V))
        for side in 'lr': V = self._curl(V, w, joint, tip, side, curl, hands)
        W = np.zeros((len(V), 21)); at = np.zeros((21, 3))
        plain = dict(pelvis='Hips', spine_01='Spine', spine_03='Chest', neck_01='Neck', head='Head'); limbs = dict(clavicle='Shoulder', upperarm='UpperArm', lowerarm='LowerArm', hand='Hand', thigh='UpperLeg', calf='LowerLeg', foot='Foot', ball='Toe')
        for a, b in plain.items(): W[:, B[b]] += w[a]; at[B[b]] = joint[a]
        W[:, B['Spine']] += .5 * w['spine_02']; W[:, B['Chest']] += .5 * w['spine_02']; at[B['Chest']] = (joint['spine_02'] + joint['spine_03']) / 2
        for s in 'lr':
            for a, b in limbs.items(): W[:, B[f'{b}.{s.upper()}']] += w[f'{a}_{s}']; at[B[f'{b}.{s.upper()}']] = joint[f'{a}_{s}']
            for n in w:
                if n.endswith('_' + s) and n.split('_')[0] in ('index', 'middle', 'ring', 'pinky', 'thumb'): W[:, B['Hand.' + s.upper()]] += w[n]; self.finger += w[n]
        at[:5, 0] = 0
        for g in ('helper-l-eye', 'helper-r-eye'): i = np.unique(self.G[g][:, :, 0]); W[i] = 0; W[i, B['Head']] = 1
        # a bigger head and neck, from the neck's root on
        if head != 1:
            up = W[:, B['Head']] + .55 * W[:, B['Neck']]; pivot = at[B['Neck']]; V = V + (V - pivot) * (head - 1) * np.clip(up, 0, 1)[:, None]; at[B['Head']] = pivot + (at[B['Head']] - pivot) * head
        self.at, self.W, self.joints = V, W / np.maximum(W.sum(1, keepdims=True), 1e-9), at
        ends = self.ends = np.zeros((21, 3)); child = {}
        for i, p in enumerate(PARENT):
            if p >= 0 and p not in child: child[p] = i
        for i in range(21): ends[i] = at[child[i]] if i in child else at[i]
        ends[B['Head']] = at[B['Head']] + [0, .16, 0]
        for s in 'LR': ends[B['Hand.' + s]] = at[B['Hand.' + s]] + unit(at[B['Hand.' + s]] - at[B['LowerArm.' + s]]) * .09; ends[B['Toe.' + s]] = at[B['Toe.' + s]] + [0, 0, .06]
        self.eyes = {}
        for g, s in (('helper-l-eye', 'L'), ('helper-r-eye', 'R')): e = V[np.unique(self.G[g][:, :, 0])]; self.eyes[s] = ((e.max(0) + e.min(0)) / 2, (e.max(0) - e.min(0))[0] / 2)

    def _curl(self, V, w, joint, tip, side, curl, big):
        """fingers half closed, as round a bar or a hilt; and the hand's size"""
        hand = joint['hand_' + side]; f = 1 if side == 'l' else -1; ahead = unit(joint[f'middle_01_{side}'] - hand); across = unit(joint[f'index_01_{side}'] - joint[f'pinky_01_{side}']); palm = unit(np.cross(ahead, across)) * -f
        self.palm = getattr(self, 'palm', {}); self.palm[side.upper()] = (hand, ahead, across, palm); out = V.copy(); moved = np.zeros_like(V); share = np.zeros(len(V))
        for finger, angles in dict(index=(50, 62, 40), middle=(56, 66, 42), ring=(60, 68, 42), pinky=(62, 68, 42), thumb=(12, 26, 34)).items():
            R, t = np.eye(3), np.zeros(3)
            for k in range(3):
                n = f'{finger}_0{k + 1}_{side}'; d = unit(tip[n] - joint[n]); axis = np.cross(d, palm)
                if finger == 'thumb': axis = np.cross(d, unit(palm * .55 - across * .85 + ahead * .2))
                r = rot(R @ axis, math.radians(angles[k] * curl)); at = R @ joint[n] + t; t = r @ (t - at) + at; R = r @ R
                moved += w[n][:, None] * (V @ R.T + t); share += w[n]
        out = V * (1 - share)[:, None] + moved
        g = np.clip(share + w['hand_' + side], 0, 1)[:, None]; return out + (out - hand) * (big - 1) * g

    def along(self, bone):
        """how far each point is along a bone: 0 at its joint, 1 at its end"""
        a, b = self.joints[B[bone]], self.ends[B[bone]]; d = b - a; return (self.at - a) @ d / (d @ d)
    def weight(self, *names): return sum(self.W[:, B[n]] for n in names)

    def piece(self, keep):
        """the faces whose points all have keep: a Piece on the body's own points"""
        q = self.quads[keep[self.quads[:, :, 0]].all(1)]; ids, inv = np.unique(q[:, :, 0], return_inverse=True); return Piece(self.at[ids].copy(), inv.reshape(-1, 4), self.VT[q[:, :, 1]], self.W[ids].copy(), np.stack([ids, ids], 1), np.zeros(len(ids)))
    def cut(self, *fields):
        """the part of the skin where every field is above 0, cut along a clean line"""
        F = np.stack(fields, 1); some = (F[self.quads[:, :, 0]].max(1) > 0).all(1); q = self.quads[some]; whole = (F[q[:, :, 0]] > 0).all((1, 2)); p = Points(); quads, uvs = [], []
        for f in q[whole]: quads.append([p.of(i, i, 0.) for i in f[:, 0]]); uvs.append(self.VT[f[:, 1]])
        for f in q[~whole]:
            ring = [(np.array([[i, 1.]]), self.VT[u], F[i]) for i, u in f]                              # points as sums of the body's own
            for k in range(F.shape[1]):
                new = []
                for (a, ua, fa), (b, ub, fb) in zip(ring, ring[1:] + ring[:1]):
                    if fa[k] > 0: new.append((a, ua, fa))
                    if (fa[k] > 0) != (fb[k] > 0): t = fa[k] / (fa[k] - fb[k]); t = 0. if t < .12 else 1. if t > .88 else t; new.append((np.r_[a * [1, 1 - t], b * [1, t]], ua * (1 - t) + ub * t, fa * (1 - t) + fb * t))
                ring = new
                if len(ring) < 3: break
            if len(ring) < 3: continue
            i = [p.sum(m) for m, _, _ in ring]; u = [x for _, x, _ in ring]; j = [k for k in range(len(i)) if i[k] != i[k - 1]]; i, u = [i[k] for k in j], [u[k] for k in j]
            for k in range(1, len(i) - 1, 2):
                j = [0, k, k + 1, k + 2] if k + 2 < len(i) else [0, k, k + 1, k + 1]; g = [i[x] for x in j]
                if len(set(g)) > 2: quads.append(g); uvs.append([u[x] for x in j])
        ids, by = np.array(p.pairs), np.array(p.by); mix = lambda v: v[ids[:, 0]] * (1 - by)[:, None] + v[ids[:, 1]] * by[:, None]; return Piece(mix(self.at), np.array(quads), np.array(uvs), mix(self.W), ids, by)

class Points:
    def __init__(self): self.pairs, self.by, self.known = [], [], {}
    def of(self, a, b, t):
        k = (a, b, round(t, 5)); i = self.known.get(k)
        if i is None: i = self.known[k] = len(self.by); self.pairs.append((a, b)); self.by.append(t)
        return i
    def sum(self, m):
        d = {}
        for i, w in m: d[int(i)] = d.get(int(i), 0) + w
        two = sorted(sorted(((w, i) for i, w in d.items() if w > 1e-6), reverse=True)[:2], key=lambda x: x[1])         # corners where two cuts meet are moved a little
        if len(two) == 1: return self.of(two[0][1], two[0][1], 0.)
        t = two[1][0] / (two[0][0] + two[1][0]); return self.of(two[0][1], two[1][1], t)


class Piece:
    """Quads with a uv for each corner. ids: which points of the body they came from. Faces are counterclockwise from outside in MakeHuman's axes, so clockwise in ours."""
    def __init__(self, at, quads, uv, W, ids=None, by=None): self.at, self.quads, self.uv, self.W, self.ids, self.by = at, quads, uv, W, ids, by; self.tag = np.zeros(len(at))
    def of(self, v):
        """a value known for the body's points, at the points of this"""
        return v[self.ids[:, 0]] * (1 - self.by) + v[self.ids[:, 1]] * self.by
    @property
    def tris(self): q = self.quads; return np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]])
    def normals(self):
        t = self.tris; f = -np.cross(self.at[t[:, 1]] - self.at[t[:, 0]], self.at[t[:, 2]] - self.at[t[:, 0]]); n = np.zeros_like(self.at)
        for k in range(3): np.add.at(n, t[:, k], f)
        return unit(n)
    def edges(self): q = self.quads; e = np.concatenate([q[:, [0, 1]], q[:, [1, 2]], q[:, [2, 3]], q[:, [3, 0]]]); return e[e[:, 0] != e[:, 1]]
    def relax(self, rounds=5, by=.5, hold=None):
        """evens out small forms; the rim stays"""
        e = np.sort(self.edges(), 1); e, c = np.unique(e, axis=0, return_counts=True); rim = np.zeros(len(self.at), bool); rim[e[c == 1].ravel()] = True; free = ~rim if hold is None else ~rim & ~hold; n = np.zeros(len(self.at)); np.add.at(n, e.ravel(), 1)
        for _ in range(rounds):
            s = np.zeros_like(self.at); np.add.at(s, e[:, 0], self.at[e[:, 1]]); np.add.at(s, e[:, 1], self.at[e[:, 0]]); self.at[free] += ((by[:, None] if np.ndim(by) else by) * (s / n[:, None] - self.at))[free]
        return self
    def push(self, d): self.at = self.at + self.normals() * (d[:, None] if np.ndim(d) else d); return self
    def loops(self):
        """the open rims, each a ring of point numbers in the order of the faces"""
        e = self.edges(); there = {(a, b) for a, b in e.tolist()}; nxt = {a: b for a, b in there if (b, a) not in there}; out = []
        while nxt:
            a, b = nxt.popitem(); ring = [a]
            while b != a and b in nxt: ring.append(b); b = nxt.pop(b)
            out.append(np.array(ring))
        return out
    def even(self, ring, rounds=30, grow=0.):
        """a rim drawn tight, like a hem over a hollow"""
        P = self.at[ring]; big = np.linalg.norm(P - P.mean(0), axis=1).mean()
        for _ in range(rounds): P = .5 * P + .25 * (np.roll(P, 1, 0) + np.roll(P, -1, 0))
        c = P.mean(0); self.at[ring] = c + (P - c) * (big / np.linalg.norm(P - c, axis=1).mean() + grow)
    def rim(self, ring, steps, tag=None):
        """more rows of faces from a rim on; steps: [(move for each point of the ring, or one for all)]"""
        last = ring; edge = {}; count = len(ring); ends = set(zip(ring.tolist(), np.roll(ring, -1).tolist()))
        for f, u in zip(self.quads.tolist(), self.uv):
            for k in range(4):
                if (f[k], f[(k + 1) % 4]) in ends and f[k] != f[(k + 1) % 4]: edge[f[k]] = (u[k], u[(k + 1) % 4], u.mean(0))
        U = [edge[int(i)] for i in ring]; ua, ub = np.array([x[0] for x in U]), np.array([x[1] for x in U]); long = np.linalg.norm(self.at[np.roll(ring, -1)] - self.at[ring], axis=1); scale = np.median(np.linalg.norm(ub - ua, axis=1) / np.maximum(long, 1e-9)); d = ub - ua; side = unit(np.stack([-d[:, 1], d[:, 0]], 1)); side *= np.sign(np.sum(side * ((ua + ub) / 2 - np.array([x[2] for x in U])), 1))[:, None]; gone = 0.
        for k, mv in enumerate(steps if tag is None else [np.zeros(3), *steps]):                              # a mark of its own starts in a row of its own
            new = np.arange(count) + len(self.at); mv = np.broadcast_to(mv, (count, 3)); self.at = np.concatenate([self.at, self.at[last] + mv]); self.W = np.concatenate([self.W, self.W[last]]); self.tag = np.concatenate([self.tag, self.tag[last] if tag is None else np.full(count, tag)])
            if self.ids is not None: self.ids = np.concatenate([self.ids, self.ids[last]]); self.by = np.concatenate([self.by, self.by[last]])
            a, b = last, np.roll(last, -1); c, e = np.roll(new, -1), new; more = gone + np.linalg.norm(mv, axis=1).mean() * scale
            self.quads = np.concatenate([self.quads, np.stack([b, a, e, c], 1)]); self.uv = np.concatenate([self.uv, np.stack([ub + side * gone, ua + side * gone, ua + side * more, ub + side * more], 1)]); last, gone = new, more
        return last
    def slice(self, field, where=None, keep=()):
        """cuts the faces along the line where field is 0, so that both sides can have a material of their own; where: only faces with such a point. More fields of the points in keep come back with the new points in them"""
        keep = [np.asarray(k, float) for k in (field, *keep)]; f = keep[0]; q = self.quads; side = (f[q] > 0); hit = side.any(1) & ~side.all(1)
        if where is not None: hit &= np.asarray(where)[q].any(1)
        known, new, quads, uvs = {}, [], [], []
        def between(a, b):
            k = (min(a, b), max(a, b))
            if k not in known: known[k] = len(f) + len(new); new.append((*k, f[k[0]] / (f[k[0]] - f[k[1]])))
            return known[k]
        for face, uv in zip(q[hit], self.uv[hit]):
            ring = [(int(face[k]), uv[k]) for k in range(4) if face[k] != face[k - 1]]
            for up in (True, False):
                got = []
                for (a, ua), (b, ub) in zip(ring, ring[1:] + ring[:1]):
                    if (f[a] > 0) == up: got.append((a, ua))
                    if (f[a] > 0) != (f[b] > 0): got.append((between(a, b), ua + (ub - ua) * (f[a] / (f[a] - f[b]))))
                for k in range(1, len(got) - 1, 2): j = [0, k, k + 1, min(k + 2, len(got) - 1)]; quads.append([got[x][0] for x in j]); uvs.append([got[x][1] for x in j])
        if new:
            a, b, t = (np.array(x) for x in zip(*new)); a, b = a.astype(int), b.astype(int); more = lambda v: np.concatenate([v, v[a] + (v[b] - v[a]) * (t[:, None] if v.ndim > 1 else t)])
            self.at, self.W, self.tag, *keep = (more(v) for v in (self.at, self.W, self.tag, *keep)); self.quads = np.concatenate([q[~hit], quads]); self.uv = np.concatenate([self.uv[~hit], uvs]); self.ids = self.by = None
        return keep[1:]
    def middle(self, v): return np.asarray(v, float)[self.quads].mean(1)
    def beside(self, others, high=.06, across=None):
        """more small pieces in the same picture, each in a square of its own over what is there; returns which faces are whose, 0 for this one's own"""
        uv = self.uv.reshape(-1, 2); lo, hi = uv.min(0), uv.max(0); n = len(others); across = across or n; rows = -(-n // across); out, whose = self, [np.zeros(len(self.quads), int)]
        for i, o in enumerate(others):
            u = o.uv.reshape(-1, 2); a, b = u.min(0), u.max(0); size = np.array([(hi[0] - lo[0]) / across, (hi[1] - lo[1]) * high / rows]); o.uv = (o.uv - a) / np.maximum(b - a, 1e-9) * size * .86 + [lo[0] + (i % across + .07) * size[0], hi[1] + (i // across + .25) * size[1]]; out = out + o; whose.append(np.full(len(o.quads), i + 1))
        self.at, self.quads, self.uv, self.W, self.tag = out.at, out.quads, out.uv, out.W, out.tag; self.ids = self.by = None; return np.concatenate(whose)
    def __add__(self, o):
        r = Piece(np.concatenate([self.at, o.at]), np.concatenate([self.quads, o.quads + len(self.at)]), np.concatenate([self.uv, o.uv]), np.concatenate([self.W, o.W])); r.tag = np.concatenate([self.tag, o.tag]); return r


def tube(rows, W, uv=((0, 0), (1, 1)), cap=True):
    """a skin over rings of points: rows x around x 3, each ring running the same way; W: rows x 21"""
    rows = np.asarray(rows, float); r, n = rows.shape[:2]; at = rows.reshape(-1, 3); q, u = [], []; (u0, v0), (u1, v1) = uv
    for i in range(r - 1):
        for k in range(n):
            a, b, c, d = i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k; q.append([a, b, c, d]); x0, x1, y0, y1 = k / n, (k + 1) / n, i / (r - 1), (i + 1) / (r - 1); u.append([(u0 + (u1 - u0) * x, v0 + (v1 - v0) * y) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))])
    W = np.repeat(np.asarray(W, float), n, 0); q, u = np.array(q), np.array(u)
    p = Piece(at, q, u, W); m = at.reshape(r, n, 3).mean(1); f = p.normals(); out = np.sum(f * (at - np.repeat(m, n, 0)), 1).sum()
    if out < 0: p.quads, p.uv = p.quads[:, ::-1], p.uv[:, ::-1]
    return p


# ---- paint

def scatter(P, seed, size):
    """soft lumps in space, about -1..1, size in metres"""
    rng = np.random.default_rng(seed); out = np.zeros(len(P))
    for k in range(9): d = unit(rng.normal(size=3)); out += np.sin(P @ d * (2 * np.pi / size) * rng.uniform(.7, 1.5) + rng.uniform(0, 7))
    return out / 4.2

class Canvas:
    """A piece laid out flat: every texel knows its place on the body. paint(f) asks f for colours at dabs, so that the picture is made of strokes."""
    def __init__(self, piece, size=1024, light=None, box=None):
        self.piece, self.size = piece, size; uv = piece.uv.reshape(-1, 2); lo, hi = (uv.min(0), uv.max(0)) if box is None else (np.array(box[0]), np.array(box[1])); pad = (hi - lo) * .012 + 1e-6; lo, hi = lo - pad, hi + pad; self.lo, self.hi = lo, hi
        q = piece.quads; n = piece.normals(); self.map = np.full((size, size), -1); A = np.concatenate([piece.at, n, piece.tag[:, None], (np.ones(len(n)) if light is None else light)[:, None], piece.W], 1); self.A = np.zeros((size, size, A.shape[1]), np.float32); self.old = np.zeros((size, size, 2), np.float32)
        T = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); U0 = np.concatenate([piece.uv[:, [0, 1, 2]], piece.uv[:, [0, 2, 3]]]); U = (U0 - lo) / (hi - lo) * size
        for f, (t, u, o) in enumerate(zip(T, U, U0)):
            x0, y0 = np.floor(u.min(0) - 1).astype(int).clip(0); x1, y1 = np.ceil(u.max(0) + 1).astype(int).clip(None, size); D = (u[1, 1] - u[2, 1]) * (u[0, 0] - u[2, 0]) + (u[2, 0] - u[1, 0]) * (u[0, 1] - u[2, 1])
            if abs(D) < 1e-9 or x1 <= x0 or y1 <= y0: continue
            gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5); a = ((u[1, 1] - u[2, 1]) * (gx - u[2, 0]) + (u[2, 0] - u[1, 0]) * (gy - u[2, 1])) / D; b = ((u[2, 1] - u[0, 1]) * (gx - u[2, 0]) + (u[0, 0] - u[2, 0]) * (gy - u[2, 1])) / D; c = 1 - a - b
            m = (a >= -.02) & (b >= -.02) & (c >= -.02); k = np.stack([a[m], b[m], c[m]], 1); self.A[y0:y1, x0:x1][m] = k @ A[t]; self.old[y0:y1, x0:x1][m] = k @ o; self.map[y0:y1, x0:x1][m] = f % len(q)
        self.on = self.map >= 0; self.face = self.map[self.on]; a = self.A[self.on]; self.P, self.N, self.tag, self.light, self.W, self.UV = a[:, :3].astype(float), unit(a[:, 3:6].astype(float)), a[:, 6], a[:, 7], a[:, 8:], self.old[self.on]
    def mask(self, name):
        im = np.asarray(Image.open(MH + f'textures/mpfb_{name}.jpg').convert('L'), float) / 255; h, w = im.shape; return im[((1 - self.UV[:, 1]) * (h - 1)).astype(int).clip(0, h - 1), (self.UV[:, 0] * (w - 1)).astype(int).clip(0, w - 1)]
    def paint(self, colour, dab=.006, much=.6, seed=0, play=.05, along=None):
        """colour: texels x 3, 0 to 1 as seen. dab: metres; along: strokes run this way (texels x 3)"""
        rng = np.random.default_rng(seed); n = len(self.P); area = max(np.ptp(self.P, axis=0).max(), .05); k = min(n // 3, int(60 * (area / dab) ** 2 / 10)); pick = rng.choice(n, k, False)
        look = self.P / dab + self.N * .7 + self.tag[:, None] * 50
        if along is not None: look = look - along * np.sum(self.P / dab * along, 1, keepdims=True) * .72
        _, i = cKDTree(look[pick]).query(look + rng.normal(size=look.shape) * .10, workers=-1); d = pick[i]; tone = 1 + play * rng.normal(size=k)[i]
        stay = much * np.exp(-6 * np.abs(colour - colour[d]).max(1))[:, None]; return np.clip((colour * (1 - stay) + colour[d] * stay) * tone[:, None], 0, 1)       # hard edges stay hard
    def save(self, name, colour):
        im = np.zeros((self.size, self.size, 3)); im[self.on] = colour; from scipy.ndimage import distance_transform_edt; _, (y, x) = distance_transform_edt(~self.on, return_indices=True); im = im[y, x]; os.makedirs(PICTURES, exist_ok=True); f = PICTURES + name + '.png'; Image.fromarray((im[::-1] * 255).round().astype('uint8')).save(f); return f


def occlusion(piece, others=(), reach=.12, rays=48):
    """0 dark to 1 open, for each point"""
    import bpy; from mathutils import Vector; from mathutils.bvhtree import BVHTree; A, T, k = [], [], 0
    for p in (piece, *others): A.append(p.at); T.append(p.tris + k); k += len(p.at)
    A, T = np.concatenate(A), np.concatenate(T); tree = BVHTree.FromPolygons([Vector(p) for p in A], [tuple(t) for t in T.tolist()]); rng = np.random.default_rng(1); d = unit(rng.normal(size=(rays, 3))); N = piece.normals(); out = np.ones(len(N))
    for i, (p, n) in enumerate(zip(piece.at, N)):
        hit = 0.
        for r in unit(d + n * 1.03):
            h = tree.ray_cast(Vector(p + n * 2e-3), Vector(r), reach)
            if h[0] is not None: hit += 1 - h[3] / reach
        out[i] = 1 - hit / rays
    return out


AROUND = np.array([-1., 1, -1]); TURNED = np.diag([-1., 1, -1, 1])
def skeleton(M, body):
    """the 21 bones, y along each, z to the front; turned half round, as all people are kept (Engine/FORMAT.md)"""
    rows = []
    for i, n in enumerate(BONES):
        y = unit(body.ends[i] - body.joints[i]); z = np.array([0, 0, 1.]) if abs(y[2]) < .9 else np.array([0, 1., 0]); x = unit(np.cross(y, z)); z = np.cross(x, y); m = np.eye(4); m[:3, 0], m[:3, 1], m[:3, 2], m[:3, 3] = x, y, z, body.joints[i]; m = TURNED @ m; rows.append((n, BONES[PARENT[i]] if PARENT[i] >= 0 else None, m))
    M.skeleton(rows)

def tucked(p, faces, wide=.012, deep=.0035):
    """where another material goes on, some of its faces belong to this one as well and run in under it: far off each material is simplified for itself, and daylight would show between them. Returns the piece with its points sunk, and those faces"""
    faces = np.asarray(faces, bool); _, spot = np.unique(np.round(p.at, 6), axis=0, return_inverse=True); spot = spot.ravel(); q = spot[p.quads]; n = spot.max() + 1
    mine, others = np.zeros(n, bool), np.zeros(n, bool); mine[q[faces]] = True; others[q[~faces]] = True; edge = mine & others
    if not edge.any(): return p, None
    where = np.zeros((n, 3)); where[spot] = p.at; far = cKDTree(where[edge]).query(where)[0]; far[edge] = 0; near = edge.copy(); under = np.zeros(len(q), bool)
    for _ in range(3): under |= ~faces & near[q].any(1) & (far[q].min(1) < wide); near[q[under]] = True
    N = p.normals(); sunk = Piece(p.at - N * np.minimum(deep, far[spot] * .5)[:, None], p.quads, p.uv, p.W); return sunk, under
def part(canvas, material, piece=None, faces=slice(None), normals=None):
    """a piece, or some faces of it, as the GLB writer wants it; uv as the canvas laid it out"""
    p = piece or canvas.piece; n = p.normals() if normals is None else normals; lo, hi = canvas.lo, canvas.hi; q, u = p.quads[faces], p.uv[faces]; c = np.concatenate([q[:, [0, 1, 2]].ravel(), q[:, [0, 2, 3]].ravel()]); uv = (np.concatenate([u[:, [0, 1, 2]].reshape(-1, 2), u[:, [0, 2, 3]].reshape(-1, 2)]) - lo) / (hi - lo)
    f = c.reshape(-1, 3); a = np.linalg.norm(np.cross(p.at[f[:, 1]] - p.at[f[:, 0]], p.at[f[:, 2]] - p.at[f[:, 0]]), axis=1) > 1e-10; c, uv = f[a].ravel(), uv.reshape(-1, 3, 2)[a].reshape(-1, 2)
    key = np.c_[c, np.round(uv * 1e5)]; _, first, back = np.unique(key, axis=0, return_index=True, return_inverse=True); i = c[first]; j = np.argsort(-p.W[i], 1)[:, :4]; w = np.take_along_axis(p.W[i], j, 1)
    t = back.ravel().reshape(-1, 3); return dict(at=p.at[i] * AROUND, normal=n[i] * AROUND, uv=uv[first], tris=t, material=material, joints=j, weights=w)
