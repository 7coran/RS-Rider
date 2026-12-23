"""A quick look at a moving body without the engine: python3 peek.py MODEL.glb OUT.png clip[,clip...] [moments] [side,front,three] [pixels]. Flat light, one row a clip."""
import json, struct, sys
import numpy as np
from PIL import Image, ImageDraw
TYPES = {5126: '<f4', 5123: '<u2', 5125: '<u4', 5121: 'u1'}; WIDE = dict(SCALAR=1, VEC2=2, VEC3=3, VEC4=4, MAT4=16)


class Glb:
    def __init__(self, file):
        b = open(file, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]; self.g = g = json.loads(b[20:20 + n]); self.b = b[28 + n:]
        self.at, self.tris, self.colour, self.J, self.W = [], [], [], [], []; base = 0
        for node in g['nodes']:
            if 'mesh' not in node: continue
            for p in g['meshes'][node['mesh']]['primitives']:
                a = p['attributes']; v = self.read(a['POSITION']); m = g['materials'][p['material']]; c = np.array(m.get('pbrMetallicRoughness', {}).get('baseColorFactor', (1, 1, 1, 1))[:3], float); c = np.broadcast_to(c, v.shape).copy()
                pic = m.get('pbrMetallicRoughness', {}).get('baseColorTexture')
                if pic and 'TEXCOORD_0' in a:
                    import io; view = g['bufferViews'][g['images'][g['textures'][pic['index']]['source']]['bufferView']]; im = np.asarray(Image.open(io.BytesIO(self.b[view.get('byteOffset', 0):][:view['byteLength']])).convert('RGB'), float) / 255
                    uv = self.read(a['TEXCOORD_0']) % 1; c = c * im[(uv[:, 1] * (im.shape[0] - 1)).astype(int), (uv[:, 0] * (im.shape[1] - 1)).astype(int)] ** 2.2
                if 'COLOR_0' in a: k = self.read(a['COLOR_0'])[:, :3]; c = c * (k / 65535 if k.max() > 1.01 else k)
                self.at.append(v); self.colour.append(c); self.tris.append(self.read(p['indices']).reshape(-1, 3).astype(int) + base); base += len(v)
                if 'JOINTS_0' in a: self.J.append(self.read(a['JOINTS_0']).astype(int)); w = self.read(a['WEIGHTS_0']); self.W.append(w / (255 if w.max() > 1.01 else 1))
        self.at, self.tris, self.colour = (np.concatenate(x) for x in (self.at, self.tris, self.colour))
        if self.J:
            self.J, self.W = np.concatenate(self.J), np.concatenate(self.W); s = g['skins'][0]; self.joints = s['joints']; self.inv = self.read(s['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1); self.up = {c: i for i, x in enumerate(g['nodes']) for c in x.get('children', [])}
            self.clips = {a['name']: a for a in g.get('animations', [])}
    def read(self, i):
        a = self.g['accessors'][i]; v = self.g['bufferViews'][a['bufferView']]; w = WIDE[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); r = np.frombuffer(self.b, TYPES[a['componentType']], a['count'] * w, o); return r.reshape(-1, w) if w > 1 else r
    def posed(self, clip, t):
        nodes = self.g['nodes']; L = {i: [np.array(nodes[i].get('translation', (0, 0, 0)), float), np.array(nodes[i].get('rotation', (0, 0, 0, 1)), float)] for i in self.joints}
        if clip:
            for c in self.clips[clip]['channels']:
                s = self.clips[clip]['samplers'][c['sampler']]; T = self.read(s['input']).ravel(); O = self.read(s['output']); k = c['target']['path']
                if k in ('translation', 'rotation') and c['target']['node'] in L: i = np.clip(np.searchsorted(T, t), 0, len(T) - 1); L[c['target']['node']][k == 'rotation'] = O[i].astype(float)
        M = {}
        def world(i):
            if i in M: return M[i]
            t_, (x, y, z, w) = L[i] if i in L else (np.zeros(3), (0, 0, 0, 1)); m = np.eye(4); m[:3, :3] = [[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]; m[:3, 3] = t_
            M[i] = world(self.up[i]) @ m if i in self.up else m; return M[i]
        S = np.stack([world(j) for j in self.joints]) @ self.inv; v = np.c_[self.at, np.ones(len(self.at))]; return np.einsum('vk,vkij,vj->vi', self.W, S[self.J], v)[:, :3]
    def long(self, clip): return float(self.read(self.clips[clip]['samplers'][0]['input']).max())


def draw(P, tris, colour, view, size, box):
    """glTF axes: y up, the front towards +z"""
    a = {'front': 0, 'side': 90, 'three': 40, 'back': 180, 'left': -90}[view] * np.pi / 180; c, s = np.cos(a), np.sin(a); x = P[:, 0] * c - P[:, 2] * s; z = P[:, 0] * s + P[:, 2] * c; e = .16; y = P[:, 1] * np.cos(e) - z * np.sin(e); d = z * np.cos(e) + P[:, 1] * np.sin(e)
    k = size / box; X = size / 2 + x * k; Y = size * .90 - y * k; im = np.full((size, size, 3), .80); Z = np.full((size, size), -1e9); f = np.cross(np.stack([x, y, d], 1)[tris[:, 1]] - np.stack([x, y, d], 1)[tris[:, 0]], np.stack([x, y, d], 1)[tris[:, 2]] - np.stack([x, y, d], 1)[tris[:, 0]]); n = f / np.maximum(np.linalg.norm(f, axis=1, keepdims=True), 1e-12)
    light = .30 + .75 * np.clip(n @ (np.array([-.45, .65, .62])), 0, 1); im[int(size * .9):] *= .93
    for t in np.nonzero(n[:, 2] > 0)[0]:
        i = tris[t]; u, v = X[i], Y[i]; x0, x1, y0, y1 = int(max(u.min(), 0)), int(min(u.max() + 1, size - 1)), int(max(v.min(), 0)), int(min(v.max() + 1, size - 1))
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5); D = (v[1] - v[2]) * (u[0] - u[2]) + (u[2] - u[1]) * (v[0] - v[2])
        if abs(D) < 1e-9: continue
        a_ = ((v[1] - v[2]) * (gx - u[2]) + (u[2] - u[1]) * (gy - v[2])) / D; b_ = ((v[2] - v[0]) * (gx - u[2]) + (u[0] - u[2]) * (gy - v[2])) / D; c_ = 1 - a_ - b_; dz = a_ * d[i[0]] + b_ * d[i[1]] + c_ * d[i[2]]; m = (a_ >= -.01) & (b_ >= -.01) & (c_ >= -.01) & (dz > Z[y0:y1 + 1, x0:x1 + 1])
        Z[y0:y1 + 1, x0:x1 + 1][m] = dz[m]; im[y0:y1 + 1, x0:x1 + 1][m] = np.clip(colour[i].mean(0) * light[t], 0, 1) ** (1 / 2.2)
    return Image.fromarray((im * 255).astype('uint8'))
def sheet(file, out, clips, n=6, views=('three',), size=300):
    g = Glb(file); box = max(np.ptp(g.at, axis=0).max() * 1.35, .3); im = Image.new('RGB', (size * n, size * len(clips) * len(views))); d = ImageDraw.Draw(im); r = 0
    for c in clips:
        for v in views:
            for k in range(n):
                t = 0 if c == '' else g.long(c) * k / max(n - 1, 1); im.paste(draw(g.posed(c, t) if g.clips else g.at, g.tris, g.colour, v, size, box), (k * size, r * size)); d.text((k * size + 5, r * size + 4), f'{c} {t:.2f}', fill=(0, 0, 0))
            r += 1
    im.save(out)
if __name__ == '__main__':
    a = sys.argv; sheet(a[1], a[2], a[3].split(','), int(a[4]) if len(a) > 4 else 6, a[5].split(',') if len(a) > 5 else ('three',), int(a[6]) if len(a) > 6 else 300)
