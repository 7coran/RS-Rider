"""The people a player can be: characters of the level, put on the rider's bones, so that they ride, fight and wear all gear: python3 locals.py LEVEL_GLBS OUT [man,man_001,...]
LEVEL_GLBS is content/creatures of the level before baking (level/src.tar.zst). Nothing is modelled here. Every man of the level has the same head and every woman too, clothes and hair being light pictures under a
colour, so their hair can be swapped and their colours changed: what a player may colour gets the material "hair", "skin", "jersey" or "shorts", its picture and shading in greys, the colour it came in in the material.
Writes people/NAME (head) and NAME/hair, hair_2..., beard, top, legs, hands, shoes, as rider.py does, and people/riders.json, the list the character page reads."""
import io, json, os, sys
import numpy as np
from PIL import Image
from scipy.spatial import cKDTree
from peek import Glb
from person import Body, B, unit, smooth, skeleton, tube, AROUND, PICTURES
from glb import Model
from rider import WHO, lin

# whose, what the player reads, whose hair they can have (their own first), and whose beard
MEN, WOMEN = ['man', 'man_001', 'thug', 'romeo', 'apothecary'], ['woman_001', 'thessalia', 'aris', 'information_clerk', 'woman']
RIDERS = dict(man=('Townsman', False), man_001=('Farmhand', False), thug=('Thug', False), lowe=('Archer', False), cook=('Cook', False), gunthor_the_brave=('Barbarian', False), woman_001=('Townswoman', True), woman_002=('Dancer', True), katrine=('Rogue', True), aris=('Fortune teller', True), warrior_woman=('Warrior', True))
# what they hold: kind of material, and of its triangles' points: x (without side), y, z
DROP = dict(thug=lambda k, x, y, z: np.isin(k, ('8190', '8191')), katrine=lambda k, x, y, z: np.isin(k, ('8190', '8165')), gunthor_the_brave=lambda k, x, y, z: np.isin(k, ('8189', '8191')) | (k == '8188') & (y.max(1) < .9),
    warrior_woman=lambda k, x, y, z: np.isin(k, ('8194', '7756')) | (k == '8188') & ((np.abs(z).max(1) > .165) | (x.max(1) > .27) | (y.max(1) < .84) & (x.min(1) > .15)))
seen = lambda c: np.where(np.asarray(c) > .0031308, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - .055, np.asarray(c) * 12.92)
V = lambda *a: np.array(a, float)

class Local:
    """a character as it stands in the level, axes as in person.py: x right, y up, z ahead, .L where x is negative"""
    def __init__(self, folder, name):
        g = self.g = Glb(f'{folder}/rs_{name}/rs_{name}.glb'); at, no, uv, col, J, W, tr, mat = ([] for _ in range(8)); n = 0; self.name = name
        for node in g.g['nodes']:
            for p in g.g['meshes'][node['mesh']]['primitives'] if 'mesh' in node else []:
                a = p['attributes']; v = g.read(a['POSITION']); at.append(v); no.append(g.read(a['NORMAL'])); uv.append(g.read(a['TEXCOORD_0']) if 'TEXCOORD_0' in a else np.zeros((len(v), 2)))
                c = g.read(a['COLOR_0'])[:, :3].astype(float) if 'COLOR_0' in a else np.ones((len(v), 3)); col.append(c / 65535 if c.max() > 1.01 else c); J.append(g.read(a['JOINTS_0']).astype(int)); w = g.read(a['WEIGHTS_0']).astype(float); W.append(w / w.sum(1, keepdims=True))
                t = g.read(p['indices']).reshape(-1, 3).astype(int); tr.append(t + n); mat.append(np.full(len(t), p['material'])); n += len(v)
        self.at, self.no, self.uv, self.col, self.J, self.W, self.tr, self.mat = (np.concatenate(x) for x in (at, no, uv, col, J, W, tr, mat)); flip = V(-1, 1, 1); self.at, self.no = self.at * flip, self.no * flip
        self.kind = [m['name'].split('.')[0].split('_')[1] for m in g.g['materials']]; self.piv = np.linalg.inv(g.read(g.g['skins'][0]['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1))[:, :3, 3] * flip
        self.parent = {j: i for i, n in enumerate(g.g['nodes']) for j in n.get('children', [])}; js = g.g['skins'][0]['joints']; self.up = [js.index(self.parent[j]) if self.parent.get(j) in js else -1 for j in js]; self._joints(); self._limbs(); self._drop()
    def picture(self, m):
        p = self.g.g['materials'][m]['pbrMetallicRoughness'].get('baseColorTexture')
        if not p: return None
        v = self.g.g['bufferViews'][self.g.g['images'][self.g.g['textures'][p['index']]['source']]['bufferView']]; return np.asarray(Image.open(io.BytesIO(self.g.b[v.get('byteOffset', 0):][:v['byteLength']])).convert('RGBA'), float) / 255
    def _joints(self, h=1.57):
        """by where people of this build have them"""
        P, p = self.at, self.piv; J = self.joint = {}
        for s, n in ((-1, 'L'), (1, 'R')):
            def level(y, w): m = (abs(P[:, 1] - y * h) < .035 * h) & (P[:, 0] * s > .005) & (P[:, 0] * s < w * h); return P[m].mean(0)
            def near(x, y, r): a = V(s * x * h, y * h, 0); d = p - a; d[:, 2] *= .5; i = np.argmin((d ** 2).sum(1)); return p[i] if np.hypot(*(p[i] - a)[:2]) < r * h else a
            J['ankle' + n], J['knee' + n] = level(.055, .2), level(.28, .17); J['hip' + n] = V(s * .058 * h, .51 * h, .3 * J['knee' + n][2]); J['shoulder' + n], J['elbow' + n], J['wrist' + n] = near(.105, .755, .05), near(.14, .61, .07), near(.155, .48, .08)
        J['waist'] = V(0, .53 * h, (J['hipL'][2] + J['hipR'][2]) / 2); J['neck'] = V(0, .815 * h, J['shoulderL'][2] * .5 + J['shoulderR'][2] * .5 + .02)
        mine = np.zeros(len(P), bool); mine[self.tr[np.array(self.kind)[self.mat] == '7543']] = True; eyes = mine & (self.col.min(1) > .78) & (np.ptp(self.col, axis=1) < .02) & (P[:, 1] > 1.38) & (P[:, 1] < 1.5) & (np.abs(P[:, 0]) < .06); self.eye = P[eyes].mean(0) * [0, 1, 1]
    def _limbs(self, h=1.57):
        """which limb each point goes with, from its own bones"""
        J = self.joint; seg = dict(hips=(J['waist'] - V(0, .02 * h, 0), J['waist'] + V(0, .05 * h, 0), .075), chest=(J['waist'] + V(0, .08 * h, 0), J['neck'], .085), head=(J['neck'] + V(0, .05 * h, 0), V(0, 1.05 * h, 0), .07))
        for s in 'LR':
            w, e = J['wrist' + s], J['elbow' + s]; hand = w + unit(w - e) * .1 * h; foot = J['ankle' + s] + V(0, -.02, .08) * h
            seg.update({'arm' + s: (J['shoulder' + s], e, .03), 'fore' + s: (e, w, .025), 'hand' + s: (w, hand, .03), 'thigh' + s: (J['hip' + s], J['knee' + s], .045), 'shin' + s: (J['knee' + s], J['ankle' + s], .04), 'foot' + s: (J['ankle' + s], foot, .05)})
        self.limbs = list(seg); main = self.J[np.arange(len(self.at)), self.W.argmax(1)]; of, far = [], []
        for b in range(len(self.piv)):
            c = self.at[main == b].mean(0) if (main == b).any() else self.piv[b]; d = [np.linalg.norm(c - a - (e - a) * np.clip((c - a) @ (e - a) / ((e - a) @ (e - a)), 0, 1)) - t * h for a, e, t in seg.values()]; of.append(int(np.argmin(d))); far.append(min(d) / h)
        for b in range(len(of)):
            c = self.at[main == b].mean(0) if (main == b).any() else self.piv[b]
            if abs(c[0]) > .115 * h and .38 * h < c[1] < .505 * h: of[b] = list(seg).index('hand' + 'LR'[int(c[0] > 0)]); continue
            if far[b] > .07 and self.up[b] >= 0: of[b] = of[self.up[b]]
        P = self.at; self.L = np.zeros((len(self.at), len(seg)))
        for k in range(4): np.add.at(self.L, (np.arange(len(self.at)), np.array(of)[self.J[:, k]]), self.W[:, k])
        c = seen(self.col[self.tr].mean(1)); own = np.zeros(len(P), bool); own[self.tr[np.isin(np.array(self.kind)[self.mat], SKIN + ('colour',)) & (np.linalg.norm(c - V(.84, .69, .59), axis=1) < .3)]] = True
        for s, sx in (('L', -1), ('R', 1)):
            low = (P[:, 0] * sx > (.162 if self.name in ('woman_002', 'aris') else .13)) & (P[:, 1] > .54) & (P[:, 1] < (.79 if self.name in ('woman_002', 'aris') else .86)) & (self.L[:, [self.limbs.index(n + s) for n in ('fore', 'hand')]].sum(1) < .5); self.L[low & own] = np.eye(len(seg))[self.limbs.index('hand' + s)]
        # a face is all head, whatever its bones say, and the neck runs into it
        f = smooth(1.265, 1.315, P[:, 1]) * own * (np.abs(P[:, 0]) < .1); self.L = self.L * (1 - f)[:, None] + np.eye(len(seg))[self.limbs.index('head')] * f[:, None]
    def limb(self, *names): return sum(self.L[:, i] for i, n in enumerate(self.limbs) if n.rstrip('LR') in names)
    def _drop(self):
        """what they hold, and the small marks the source has inside every body"""
        c = self.col[self.tr].mean(1); hue = seen(c); loud = (hue.max(1) - hue.min(1) > .75) & (hue.min(1) < .15) & ((hue[:, 1] > .85) | (hue[:, 2] > .7)); T = self.at[self.tr]; held = DROP[self.name](np.array(self.kind)[self.mat], np.abs(T[..., 0]), T[..., 1], T[..., 2]) if self.name in DROP else np.zeros(len(self.tr), bool)
        big = np.ones(len(self.tr), bool); _, one = np.unique(np.round(self.at, 4), axis=0, return_inverse=True); from scipy.sparse import coo_matrix; from scipy.sparse.csgraph import connected_components; t = one.ravel()[self.tr]; n = t.max() + 1; _, l = connected_components(coo_matrix((np.ones(2 * len(t)), (np.r_[t[:, 0], t[:, 1]], np.r_[t[:, 1], t[:, 2]])), shape=(n, n)), directed=False)
        l = l[t[:, 0]]; many = np.bincount(l)[l]; inside = (many <= 2) & (self.at[self.tr].mean(1)[:, 1] < 1.33) | (many == 1); keep = ~(loud | held | inside); self.tr, self.mat = self.tr[keep], self.mat[keep]

def turn(a, b):
    """the least turn from one direction to another"""
    a, b = unit(a), unit(b); v = np.cross(a, b); K = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]]); return np.eye(3) + K + K @ K / (1 + a @ b + 1e-9)
def frame(y, z): y = unit(y); x = unit(np.cross(y, z)); return np.stack([x, y, np.cross(x, y)], 1)

def stand(m, b):
    """moves a character of the level from its own pose and proportions into the rider's, limb by limb"""
    J, T = m.joint, {n: b.joints[i] for n, i in B.items()}; way = {}; e = V(0, 0, 0)
    def limb(a, z, a2, z2, turned=None): d = unit(z - a); R = turn(z - a, z2 - a2) if turned is None else turned; k = np.linalg.norm(z2 - a2) / np.linalg.norm(z - a); return lambda P: (P + ((P - a) @ d)[:, None] * d * (k - 1) - a) @ R.T + a2
    eye2 = (b.eyes['L'][0] + b.eyes['R'][0]) / 2 * [0, 1, 1]
    def rise(P):
        y = np.interp(P[:, 1], [J['hipL'][1] - .1, J['hipL'][1], J['neck'][1], J['neck'][1] + .1], [T['UpperLeg.L'][1] - .1, T['UpperLeg.L'][1], T['Neck'][1] - .045, T['Neck'][1] + .055]); f = np.clip((P[:, 1] - J['hipL'][1]) / (J['neck'][1] - J['hipL'][1]), 0, 1)[:, None]
        # broader where the shoulders are
        wide = 1 + (abs(T['UpperArm.L'][0]) / abs(J['shoulderL'][0]) - 1) * f[:, 0]; z = P[:, 2] + (T['UpperLeg.L'][2] - J['waist'][2]) * (1 - f[:, 0]) + (T['Neck'][2] - J['neck'][2]) * f[:, 0]; return np.stack([P[:, 0] * wide, y, z], 1)
    way['hips'] = way['chest'] = rise; way['head'] = lambda P: (P - m.eye - V(ASIDE.get(m.name, 0), 0, 0)) * HEAD + eye2 + V(0, 0, -.006)
    for s, sx in (('L', -1), ('R', 1)):
        t = lambda n: T[f'{n}.{s}']; S, E, Wr = J['shoulder' + s], J['elbow' + s], J['wrist' + s]; way['arm' + s] = limb(S, E, t('UpperArm'), t('LowerArm'))
        # a fist: its back away from the body, the thumb ahead; ours lies as it grips
        _, ahead, across, palm = b.palm[s]; f1 = np.stack([unit(Wr - E), V(0, 0, 1), V(-sx, 0, 0)], 1); f2 = np.stack([ahead, across, palm], 1); u, _, v = np.linalg.svd(f2 @ np.linalg.inv(f1)); Rh = u @ v
        way['fore' + s] = limb(E, Wr, t('LowerArm'), t('Hand')); way['hand' + s] = (lambda Rh, Wr, to: lambda P: (P - Wr) @ Rh.T + to)(Rh, Wr, t('Hand'))
        H, K, A = J['hip' + s], J['knee' + s], J['ankle' + s]; way['thigh' + s] = limb(H, K, t('UpperLeg'), t('LowerLeg')); foot = m.at[m.L[:, m.limbs.index('foot' + s)] > .6]; low = foot[foot[:, 1] < A[1] + .02]
        c = low.mean(0); _, _, pv = np.linalg.svd(low - c); ax = pv[0] * np.sign(pv[0][2]); R = frame(V(0, 1, 0), t('Toe') - t('Foot')) @ frame(np.cross(ax, np.cross(V(0, 1, 0), ax)), ax).T; q = (foot - A) @ R.T; put = t('Foot') * [1, 0, 1] - V(0, np.quantile(q[:, 1], .02), 0); put = put + [0, 0, 0]
        way['foot' + s] = (lambda R, A, put: lambda P: (P - A) @ R.T + put)(R, A, put); way['shin' + s] = limb(K, A, t('LowerLeg'), put)
    out = np.zeros_like(m.at)
    for i, n in enumerate(m.limbs): out += m.L[:, i:i + 1] * way[n](m.at)
    # what sits on the saddle lies as our own body does there, or the saddle shows through
    skin = b.piece((b.weight('Hips', 'UpperLeg.L', 'UpperLeg.R') > .5) & (b.at[:, 1] > .5)); N = skin.normals(); y, z = T['UpperLeg.L'][1], out[:, 2]; low = m.limb('hips', 'thigh') * smooth(.115, .08, np.abs(out[:, 0])) * smooth(y + .09, y + .03, out[:, 1]) * smooth(y - .16, y - .10, out[:, 1]) * smooth(.06, .01, z)
    _, i = cKDTree(skin.at).query(out); return out + (skin.at[i] + N[i] * .006 - out) * np.clip(low, 0, 1)[:, None]
HEAD = 1.0; ASIDE = dict(thessalia=.025)         # she carries her head beside her neck

def hang(m, at, b):
    """weights: those of our body where it is nearest, kept to the limb the point belongs to"""
    ids = np.unique(b.quads[:, :, 0]); W = np.zeros((len(at), 21)); mine = b.W[ids]; side = lambda s: ([B[f'{n}.{s}'] for n in ('UpperArm', 'LowerArm', 'Hand')], [B[f'{n}.{s}'] for n in ('UpperLeg', 'LowerLeg', 'Foot', 'Toe')])
    arms = {s: mine[:, side(s)[0]].sum(1) for s in 'LR'}; legs = {s: mine[:, side(s)[1]].sum(1) for s in 'LR'}; L = lambda *n: sum(m.L[:, m.limbs.index(x)] for x in n)
    def near(on, among):
        if not on.any(): return
        t = cKDTree(b.at[ids][among]); d, i = t.query(at[on], k=6); w = 1 / (d + .004) ** 2; w /= w.sum(1, keepdims=True); W[on] = np.einsum('pk,pkb->pb', w, mine[among][i])
    trunk = L('hips', 'chest', 'head'); best = np.argmax(np.stack([trunk, *[L('arm' + s, 'fore' + s, 'hand' + s) for s in 'LR'], *[L('thigh' + s, 'shin' + s, 'foot' + s) for s in 'LR']]), 0)
    near(best == 0, (arms['L'] + arms['R'] < .7)); near(best == 1, arms['L'] > .15); near(best == 2, arms['R'] > .15); near(best == 3, legs['L'] > .3); near(best == 4, legs['R'] > .3)
    for s in 'LR':
        h = L('hand' + s) > .6; W[h] = np.eye(21)[B['Hand.' + s]]
    h = np.clip(m.limb('head'), 0, 1); up = smooth(b.joints[B['Neck']][1] + .02, b.joints[B['Head']][1] + .01, at[:, 1]); on = h > .5; W[on] = np.eye(21)[B['Neck']] * (1 - up[on, None]) + np.eye(21)[B['Head']] * up[on, None]; hair = on & (at[:, 1] > b.joints[B['Head']][1]); W[hair] = np.eye(21)[B['Head']]
    return W / W.sum(1, keepdims=True)

HAIR, SKIN = ('7713', '8171', '8175'), ('7543', '7538', '24312', '24297', '42816')
PALE = V(.84, .69, .59) ** 2.2
def sorted_out(m, woman):
    """what each triangle is: hair, beard, face, skin, top, legs, hands, shoes, tie"""
    # the source mixes two skins on one body, a pale one and a tanned one: all of it becomes the pale one
    c = seen(m.col[m.tr].mean(1)); k = np.array(m.kind)[m.mat]; tan = (k == 'colour') & (np.linalg.norm(c - V(.80, .60, .42), axis=1) < .13) & (c[:, 0] - c[:, 2] > .22); m.col = m.col.copy()
    if tan.any(): i = np.unique(m.tr[tan]); m.col[i] = m.col[i] * (PALE / np.maximum(m.col[i].mean(0), 1e-3)); c = seen(m.col[m.tr].mean(1))
    y = m.at[m.tr].mean(1)[:, 1]; z = m.at[m.tr].mean(1)[:, 2]; share = lambda *n: m.limb(*n)[m.tr].mean(1); head = (share('head') > .5) & (y > 1.27)
    fair = np.linalg.norm(c - V(.84, .69, .59), axis=1) < .15; own = (c[:, 0] > c[:, 1] + .04) & (c[:, 1] > c[:, 2] + .03); skin = (np.isin(k, SKIN) | (k == 'colour')) & fair & own | tan; face = head & (y > m.eye[1] - .13) & np.isin(k, ('7543', 'colour')); out = np.full(len(k), 'top', object)
    out[share('thigh', 'shin', 'foot') > .5] = 'legs'; out[(share('hips') > .5) & (y < .87)] = 'legs'; out[share('hand') > .5] = 'hands'; out[(share('foot') > .5) | np.isin(k, ('7596', '8166', '14115', '8191')) & (y < .5)] = 'shoes'
    x = np.abs(m.at[m.tr].mean(1)[:, 0]); out[head & (y > 1.30) | skin & (y > np.where(z > .055, 1.285, 1.235)) & (x < .07)] = 'head'; hair = np.isin(k, HAIR) & ((y > 1.28) | woman & (k == '7713') & (y > 1.0)); out[hair] = 'hair'; low = y < m.eye[1] - .035
    # a beard hangs in front and under the mouth; long hair does not
    if m.name == 'gunthor_the_brave': out[head & np.isin(k, HAIR[1:])] = 'tie'; hair = head & (k == '7713')
    if not woman: out[hair & low & ((z > m.eye[2] - .075) | (m.name == 'gunthor_the_brave'))] = 'beard'
    if (out == 'beard').sum() < 20: out[out == 'beard'] = 'hair'                    # a fringe, not a beard
    tie = head & (np.isin(k, ('8155',)) | (m.name == 'gunthor_the_brave') & ((k == '8171') | (y > 1.46) & (z > .125)) | (k == '7607')) & (y > 1.35); out[tie] = 'tie'; brow = (k == 'colour') & head & (np.abs(y - m.eye[1] - .012) < .012) & ~skin; out[(k == 'colour') & (c.max(1) < .05) & (out == 'top')] = 'nothing'; return out, skin, brow

class Writer:
    """triangles of one character, or of a few, with their materials"""
    def __init__(self, name): self.M = Model('engine'); self.parts = []; self.made = {}
    def add(self, m, at, W, tris, hue, own):
        """hue: which of what a player colours each triangle is, or ''"""
        for mat in np.unique(m.mat[tris]):
            for h in np.unique(hue[tris].astype(str)):
                t = tris[(m.mat[tris] == mat) & (hue[tris] == h)]
                if not len(t): continue
                pic = m.picture(mat); col = m.col.copy(); f = m.tr[t]; ids, inv = np.unique(f, return_inverse=True); f = inv.reshape(-1, 3); c = col[ids]; colour = (1., 1., 1.); grey = ''
                if h:
                    base = own[h]; c = np.repeat(np.clip(c @ V(.2126, .7152, .0722) / (base @ V(.2126, .7152, .0722)), 0, 1.6)[:, None], 3, 1); top = 1.
                    if pic is not None:
                        l = pic[..., :3] ** 2.2 @ V(.2126, .7152, .0722); top = np.quantile(l, .97); g = np.clip(l / top, 0, 1) ** (1 / 2.2); pic = np.concatenate([np.repeat(g[..., None], 3, 2), pic[..., 3:]], 2); grey = '_grey'
                    top *= max(1, c.max()); c = c / max(1, c.max()); colour = tuple(np.minimum(base * top, 1))
                file = None
                if pic is not None:
                    os.makedirs(PICTURES, exist_ok=True); file = f'{PICTURES}level_{m.name}_{mat}{grey}.png'; Image.fromarray((pic[..., :3] * 255).round().astype('uint8')).save(file)
                key = (h, file, tuple(np.round(colour, 4))); k = self.made.get(key)
                if k is None: k = self.made[key] = self.M.material(h or f'level_{m.kind[mat]}', kind='plain', rough=.85, colour=colour, both_sides=True, **(dict(colour_map=file) if file else {}))
                p = at[ids]; n = np.zeros_like(p); fn = np.cross(p[f[:, 1]] - p[f[:, 0]], p[f[:, 2]] - p[f[:, 0]]); own_n = m.no[ids]
                # normals from the shape as it stands now, shared by points in one place unless the source has an edge there
                _, one = np.unique(np.c_[np.round(p, 4), np.round(own_n, 1)], axis=0, return_inverse=True); one = one.ravel(); s = np.zeros((one.max() + 1, 3)); [np.add.at(s, one[f[:, i]], -fn) for i in range(3)]; n = unit(s[one]); j = np.argsort(-W[ids], 1)[:, :4]
                area = np.linalg.norm(fn, axis=1) > 1e-10; self.parts.append(dict(at=p * AROUND, normal=n * AROUND, uv=m.uv[ids], tris=f[area][:, ::1], material=k, colour=np.clip(c, 0, 1), joints=j, weights=np.take_along_axis(W[ids], j, 1)))
    def neck(self, b, own):
        """a plain neck inside their own, for what a collar leaves open"""
        J = b.joints; lo, hi = J[B['Neck']] + [0, -.075, -.004], J[B['Head']] + [0, .02, -.012]; wide = .044 if b.man else .035; W = [np.eye(21)[B[n]] * (1 - f) + np.eye(21)[B['Head']] * f for n, f in (('Chest', 0), ('Neck', 0), ('Neck', .6), ('Head', 0))]
        rows = [[lo + (hi - lo) * f + V(np.cos(q) * wide * k, 0, np.sin(q) * wide * k) for q in np.arange(12) / 12 * 2 * np.pi] for f, k in ((0, 1.25), (.35, 1.02), (.7, 1), (1, .95))]; p = tube(rows, W); j = np.argsort(-p.W, 1)[:, :4]; t = p.tris; n = p.normals()
        self.parts.append(dict(at=p.at * AROUND, normal=n * AROUND, uv=np.zeros((len(p.at), 2)), tris=t, material=self.M.material('skin', kind='plain', rough=.85, colour=tuple(own['skin'] * .72), both_sides=True), colour=np.ones((len(p.at), 3)), joints=j, weights=np.take_along_axis(p.W, j, 1)))
    def save(self, file, b, name, body=None): skeleton(self.M, b); self.M.place(self.M.mesh(self.parts), name=name, **(dict(body=body) if body else {})); os.makedirs(os.path.dirname(file), exist_ok=True); self.M.save(file); return sum(len(p['tris']) for p in self.parts)

def base(m, tris):
    """the colour of some triangles, by area"""
    if not len(tris): return None
    f = m.tr[tris]; a = np.linalg.norm(np.cross(m.at[f[:, 1]] - m.at[f[:, 0]], m.at[f[:, 2]] - m.at[f[:, 0]]), axis=1); c = m.col[f].mean(1); l = c.sum(1); return np.average(c, 0, a)

KNOWN = {}
def ready(folder, name, b, woman):
    if name not in KNOWN: m = Local(folder, name); at = stand(m, b); m.what, m.skin, m.brow = sorted_out(m, woman); KNOWN[name] = m, at, hang(m, at, b)
    return KNOWN[name]

def make(folder, out, name, bodies):
    title, woman = RIDERS[name]; b = bodies[woman]; m, at, W = ready(folder, name, b, woman); n = len(m.tr); where = lambda *k: np.nonzero(np.isin(m.what, k))[0]; hue = np.full(n, '', object); hue[m.skin] = 'skin'; hue[m.brow] = 'hair'; hue[where('hair', 'beard')] = 'hair'
    # the cloth there is most of, above and below, takes the player's colour
    y = m.at[m.tr].mean(1)[:, 1]
    for k, h in (('top', 'jersey'), ('legs', 'shorts')):
        t = where(k); t = t[hue[t] == '']; f = m.tr[t]; a = np.linalg.norm(np.cross(m.at[f[:, 1]] - m.at[f[:, 0]], m.at[f[:, 2]] - m.at[f[:, 0]]), axis=1); c = seen(m.col[f].mean(1)); mean = np.array([np.average(a * (np.linalg.norm(c - x, axis=1) < .10), None) for x in c]); x = c[mean.argmax()]; hue[t[np.linalg.norm(c - x, axis=1) < .14]] = h
    own = {h: base(m, np.nonzero(hue == h)[0]) for h in ('hair', 'skin', 'jersey', 'shorts')}; own['hair'] = base(m, where('hair')) if len(where('hair')) else own['hair']; body = f'local_{name}'; dress = {}
    def write(file, *some):
        w = Writer(file)
        for q, qat, qW, t, h, o in some: w.add(q, qat, qW, t, h, o)
        if file == body: w.neck(b, own)
        dress[file] = w.save(f'{out}/people/{body}/{file}.glb', b, file, None if file == body else body)
    mine = (m, at, W); own_head = where('head')
    # nobody has a skull under their hair but the bald ones, nor a chin under a beard, nor a neck under a collar: they get one, a little further in
    def under(x, pick, deep):
        q, qat, _ = ready(folder, x, bodies[False] if x == 'cook' else b, x != 'cook' and woman)
        if x == 'cook' and woman: qat = stand(q, b)
        t = np.nonzero((q.what == 'head') & q.skin & pick(q.at[q.tr].mean(1)))[0]; c = b.joints[B['Head']] + [0, .05, .01]; d = qat - c; d[:, 1] *= qat[:, 1] > c[1]; f = smooth(q.eye[1] + .015, q.eye[1] + .06, q.at[:, 1]) if x == 'cook' else 1.; return q, qat - unit(d) * np.reshape(deep * f, (-1, 1)), hang(q, qat, b), t, np.full(len(q.tr), 'skin', object), dict(skin=own['skin'])
    if name == 'cook': own_head = own_head[(y[own_head] < 1.45)]
    skull = lambda deep: under('cook', lambda P: (P[:, 1] > 1.45) | (P[:, 1] > 1.36) & (P[:, 2] < .03), deep); plain = 'woman_001' if woman else 'man'
    write(body, (*mine, own_head, hue, own), skull(.012), *([] if name == plain else [under(plain, lambda P: P[:, 1] < 1.45, .0015)])); write('bald', skull(0))
    if not woman: o, oat, oW = ready(folder, name if len(where('beard')) else 'thug', b, False); write('beard', (o, oat, oW, np.nonzero(o.what == 'beard')[0], np.full(len(o.tr), 'hair', object), dict(hair=base(o, np.nonzero(o.what == 'beard')[0]))))
    for k in ('top', 'legs', 'hands', 'shoes'): write(k, (*mine, where(k), hue, own))
    every = [name] + [x for x in (WOMEN if woman else MEN) if x != name]; every = [x for x in every if np.isin(ready(folder, x, b, woman)[0].what, ('hair', 'tie')).any() and (x == name or x != 'gunthor_the_brave') and not ({x, name} == {'man', 'thug'} or x == 'thug' != name)]; hairs = []
    for i, x in enumerate(every): o, oat, oW = ready(folder, x, b, woman); t = np.nonzero(np.isin(o.what, ('hair', 'tie')))[0]; h = np.where(o.what == 'hair', 'hair', ''); hairs.append('hair' if i == 0 else f'hair_{i + 1}'); write(hairs[-1], (o, oat, oW, t, h, dict(hair=base(o, np.nonzero(o.what == 'hair')[0]) if (o.what == 'hair').any() else own['hair'])))
    kinds = [h for h in ('hair', 'skin', 'jersey', 'shorts') if (hue == h).any()]; hexed = lambda c: '#%02X%02X%02X' % tuple((np.clip(seen(c), 0, 1) * 255).round().astype(int)); print(name, dress, sum(v for k, v in dress.items() if '_' not in k or k == body), {k: hexed(own[k]) for k in kinds}, every, flush=True)
    under = dict(hair=['helm'], top=['torso'], legs=['legs'], hands=['arms'], shoes=['boots']); json.dump(dict(pieces=[dict(file=k, kind=k, under=v, default=True) for k, v in under.items()]), open(f'{out}/people/{body}/{body}.json', 'w'), indent=1)
    styles = dict(man='Short back and sides', man_001='Mop', thug='Cropped', romeo='Parted', lowe='Brushed back', gunthor_the_brave='Wolf hood', woman_001='Ponytail', woman_002='Ponytail with a fringe', katrine='Ponytail with a fringe', thessalia='Loose', aris='Short', information_clerk='Bun', woman='Long', warrior_woman='Circlet'); own_styles = [styles[x] for x in every]
    return dict(id=body, name=title, woman=woman, hair=['bald'] + hairs if name == 'cook' else hairs + ['bald'], styles=['Bald'] + own_styles if name == 'cook' else own_styles + ['Bald'], beard=not woman, bearded=bool(len(where('beard'))), hues=kinds, own={k: hexed(own[k]) for k in kinds})

if __name__ == '__main__':
    bodies = {False: Body(**WHO['m']), True: Body(**WHO['f'])}; bodies[False].man, bodies[True].man = True, False; some = sys.argv[3].split(',') if len(sys.argv) > 3 else list(RIDERS); json.dump([make(sys.argv[1], sys.argv[2], n, bodies) for n in some], open(sys.argv[2] + '/people/riders.json', 'w'), indent=1)
