"""Pictures of models without the engine, textures and all: python3 look.py OUT.png PIXELS view[:x,y,span] ... -- MODEL.glb ...   Views: front three side back left top; x, y, span in metres pick the crop."""
import io, sys
import numpy as np
from numba import njit
from PIL import Image
from peek import Glb

@njit(cache=True)
def fill(X, Y, D, U, V, N, C, tris, tex, solid, both, first, wide, high, which, back, im, Z):
    H, W = Z.shape
    for t in range(len(tris)):
        a, b, c = tris[t]; x0, x1, x2, y0, y1, y2 = X[a], X[b], X[c], Y[a], Y[b], Y[c]; A = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
        if abs(A) < 1e-9: continue
        out = A < 0 or both[which[t]]
        for j in range(max(int(min(y0, y1, y2)), 0), min(int(max(y0, y1, y2)) + 1, H - 1) + 1):
            for i in range(max(int(min(x0, x1, x2)), 0), min(int(max(x0, x1, x2)) + 1, W - 1) + 1):
                px, py = i + .5, j + .5; w1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) / A; w2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) / A; w0 = 1 - w1 - w2
                if w0 < -1e-6 or w1 < -1e-6 or w2 < -1e-6: continue
                d = w0 * D[a] + w1 * D[b] + w2 * D[c]
                if d <= Z[j, i]: continue
                if not out:
                    if back: Z[j, i] = d; im[j, i] = (1., 0., 1.)
                    continue
                m = which[t]; u = (w0 * U[a] + w1 * U[b] + w2 * U[c]) % 1; v = (w0 * V[a] + w1 * V[b] + w2 * V[c]) % 1; q = first[m] + min(int(v * high[m]), high[m] - 1) * wide[m] + min(int(u * wide[m]), wide[m] - 1)
                if not solid[q]: continue
                Z[j, i] = d; red = (w0 * C[a, 0] + w1 * C[b, 0] + w2 * C[c, 0], w0 * C[a, 1] + w1 * C[b, 1] + w2 * C[c, 1], w0 * C[a, 2] + w1 * C[b, 2] + w2 * C[c, 2])
                n0 = w0 * N[a, 0] + w1 * N[b, 0] + w2 * N[c, 0]; n1 = w0 * N[a, 1] + w1 * N[b, 1] + w2 * N[c, 1]; n2 = w0 * N[a, 2] + w1 * N[b, 2] + w2 * N[c, 2]; l = (n0 * n0 + n1 * n1 + n2 * n2) ** .5 + 1e-9; s = max(0., (-.45 * n0 + .62 * n1 + .64 * n2) / l)
                for k in range(3): im[j, i, k] = tex[q, k] * red[k] * (.42 + .16 * n1 / l + .75 * s)

class Look:
    def __init__(self, files):
        self.parts = []; self.both, solid, C = [], [], []; tex, self.first, self.wide, self.high = [], [], [], []; k = 0; base = 0; at, no, uv, tr, wh, J, W = [], [], [], [], [], [], []; self.glb = None
        for f in files:
            g = Glb(f); self.glb = self.glb or g
            for node in g.g['nodes']:
                if 'mesh' not in node: continue
                for p in g.g['meshes'][node['mesh']]['primitives']:
                    a = p['attributes']; m = g.g['materials'][p['material']]['pbrMetallicRoughness']; pic = m.get('baseColorTexture'); col = np.array(m.get('baseColorFactor', (1, 1, 1, 1))[:3])
                    if pic: v = g.g['bufferViews'][g.g['images'][g.g['textures'][pic['index']]['source']]['bufferView']]; im = np.asarray(Image.open(io.BytesIO(g.b[v.get('byteOffset', 0):][:v['byteLength']])).convert('RGBA'), float) / 255
                    else: im = np.ones((1, 1, 4))
                    mat = g.g['materials'][p['material']]; glow = np.array(mat.get('emissiveFactor', (0, 0, 0))) * .5; tex.append(((im[..., :3] ** 2.2) * col + glow).reshape(-1, 3)); solid.append(im[..., 3].ravel() > .5 if mat.get('alphaMode') == 'MASK' else np.ones(im.shape[0] * im.shape[1], bool)); self.both.append(mat.get('doubleSided', False)); hue = g.read(a['COLOR_0']).astype(float) if 'COLOR_0' in a else np.ones((g.g['accessors'][a['POSITION']]['count'], 3)); C.append(hue[:, :3] / {'f': 1, 'u': 255 if hue.max() < 256 else 65535}['f' if hue.max() <= 1 else 'u']); self.first.append(k); k += len(tex[-1]); self.wide.append(im.shape[1]); self.high.append(im.shape[0]); v = g.read(a['POSITION']).astype(float); at.append(v); no.append(g.read(a['NORMAL']).astype(float)); uv.append(g.read(a['TEXCOORD_0']).astype(float) if 'TEXCOORD_0' in a else np.zeros((len(v), 2)))
                    t = g.read(p['indices']).reshape(-1, 3).astype(np.int64); tr.append(t + base); wh.append(np.full(len(t), len(tex) - 1)); base += len(v)
                    if 'JOINTS_0' in a: J.append(g.read(a['JOINTS_0']).astype(int)); w = g.read(a['WEIGHTS_0']).astype(float); W.append(w / w.sum(1, keepdims=True))
        self.C, self.solid, self.both = np.concatenate(C), np.concatenate(solid), np.array(self.both); self.at, self.no, self.uv, self.tr, self.wh, self.tex = np.concatenate(at), np.concatenate(no), np.concatenate(uv), np.concatenate(tr), np.concatenate(wh), np.concatenate(tex); self.J, self.W = (np.concatenate(J), np.concatenate(W)) if J else (None, None)
    def view(self, view, size, crop=None, bones=None, back=True):
        """glTF axes, the front towards +z as the GLB has it. bones: 4 x 4 for each, from rest"""
        P, N = self.at, self.no
        if bones is not None: M = np.einsum('vk,vkij->vij', self.W, bones[self.J]); P = np.einsum('vij,vj->vi', M[:, :3, :3], P) + M[:, :3, 3]; N = np.einsum('vij,vj->vi', M[:, :3, :3], N)
        a = np.pi + np.radians({'front': 0, 'three': 35, 'side': 90, 'back': 180, 'left': -90, 'behind': 145, 'top': 0}[view]); c, s = np.cos(a), np.sin(a); t = lambda v: np.stack([-(v[:, 0] * c - v[:, 2] * s) , v[:, 1], -(v[:, 0] * s + v[:, 2] * c)], 1); P, N = t(P), t(N); e = np.radians(75 if view == 'top' else 6); r = np.array([[1, 0, 0], [0, np.cos(e), -np.sin(e)], [0, np.sin(e), np.cos(e)]]); P, N = P @ r.T, N @ r.T
        if crop is None: lo, hi = P.min(0), P.max(0); crop = ((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, max(hi[0] - lo[0], hi[1] - lo[1]) * 1.05)
        n = size * 2; k = n / crop[2]; X, Y = (P[:, 0] - crop[0]) * k + n / 2, n / 2 - (P[:, 1] - crop[1]) * k; im = np.full((n, n, 3), .34); Z = np.full((n, n), -1e9)
        fill(X, Y, P[:, 2], self.uv[:, 0], self.uv[:, 1], N, self.C, self.tr, self.tex, self.solid, self.both, np.array(self.first), np.array(self.wide), np.array(self.high), self.wh, back, im, Z); im = im.reshape(size, 2, size, 2, 3).mean((1, 3)); return Image.fromarray((np.clip(im, 0, 1) ** (1 / 2.2) * 255).astype('uint8'))

def sheet(files, view, size, across):
    """many models, each in its own square with its name"""
    from PIL import ImageDraw
    import os
    rows = -(-len(files) // across); s = Image.new('RGB', (size * across, size * rows)); d = ImageDraw.Draw(s)
    for i, f in enumerate(files): at = (i % across * size, i // across * size); s.paste(Look([f]).view(view, size), at); d.text((at[0] + 6, at[1] + 4), os.path.basename(f)[:-4], fill='white')
    return s

if __name__ == '__main__' and sys.argv[2] == 'sheet': sheet(sys.argv[6:], sys.argv[3], int(sys.argv[4]), int(sys.argv[5])).save(sys.argv[1])
elif __name__ == '__main__':
    i = sys.argv.index('--'); out, size = sys.argv[1], int(sys.argv[2]); L = Look(sys.argv[i + 1:]); ims = []
    for v in sys.argv[3:i]: n, _, c = v.partition(':'); ims.append(L.view(n, size, tuple(map(float, c.split(','))) if c else None))
    s = Image.new('RGB', (size * len(ims), size)); [s.paste(m, (k * size, 0)) for k, m in enumerate(ims)]; s.save(out)
