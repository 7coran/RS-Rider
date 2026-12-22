"""Makes the style street (Docs/Trials/pc/scene) ready for our engine: python style_kit.py KIT DATA
Models are copied as they are; leaves, which the kit draws as pictures with holes, become real leaf shapes, because the engine finds what is seen
from triangles alone. Pictures are packed by bake_maps.one. DATA/style gets the models, places.json and looks.json, DATA/maps/style the pictures."""
import json, os, pathlib, struct, sys
import cv2, numpy as np, mapbox_earcut
from concurrent.futures import ProcessPoolExecutor
from shapely.geometry import Polygon
from shapely.ops import unary_union
KIT, DATA = sys.argv[1:3]; HERE = os.path.dirname(os.path.abspath(__file__)); FILES = [f for f in ('town', 'bold', 'chunky', 'dress', 'cast', 'far') if os.path.exists(f'{KIT}/{f}.json')]


def read(path):
    b = open(path, 'rb').read(); p = 8; out = {}
    for _ in range(struct.unpack_from('<i', b, 4)[0]):
        k = b[p]; name = b[p + 1:p + 1 + k].decode(); n = struct.unpack_from('<i', b, p + 1 + k)[0]; p += 5 + k; out[name] = []
        for _ in range(n):
            v, t = struct.unpack_from('<ii', b, p); p += 9; part = []
            for w, d in ((3, '<f4'), (3, '<f4'), (2, '<f4'), (4, 'u1')): part.append(np.frombuffer(b, d, v * w, p).reshape(v, w)); p += part[-1].nbytes
            part.append(np.frombuffer(b, '<i4', t, p).reshape(-1, 3)); p += t * 4; out[name].append(part)
    return out


def write(path, meshes):
    with open(path, 'wb') as f:
        f.write(b'STRT' + struct.pack('<i', len(meshes)))
        for name, levels in meshes.items():
            f.write(struct.pack('<B', len(name)) + name.encode() + struct.pack('<i', len(levels)))
            for P, n, uv, c, T in levels: f.write(struct.pack('<iiB', len(P), T.size, 0)); [f.write(np.ascontiguousarray(a).astype(t).tobytes()) for a, t in ((P, '<f4'), (n, '<f4'), (uv, '<f4'), (c, 'u1'), (T, '<i4'))]


def outline(card, tight):
    """the picture's leaves as shapes, in uv"""
    a = cv2.imread(f'{KIT}/{card}.png', -1)[..., 3]; h, w = a.shape; a = cv2.GaussianBlur(a, (0, 0), max(w, h) / 1024)
    cs, order = cv2.findContours((a > 115).astype('u1'), cv2.RETR_CCOMP, cv2.CHAIN_APPROX_NONE); shapes = []; scale = np.array([w, h])
    for i, c in enumerate(cs):
        if order[0][i][3] >= 0 or cv2.contourArea(c) < w * h * 2e-5: continue
        q = cv2.approxPolyDP(c, tight * w, True)[:, 0]
        if len(q) >= 3: g = Polygon((q + .5) / scale).buffer(0); shapes.append(g)
    g = unary_union(shapes); return g


def cut(level, shape):
    P, n, uv, c, T = level; got = {}; O = [[], [], [], [], []]; at = 0
    for t in T:
        U = uv[t].astype(float); U = U.copy(); U[:, 1] = 1 - U[:, 1]; base = np.floor(U.mean(0)); U -= base; key = tuple(np.round(U.ravel(), 4))
        if key not in got:
            tri = Polygon(U).buffer(0); g = tri.intersection(shape) if tri.area > 1e-9 else tri; flat, faces = [], []
            for q in getattr(g, 'geoms', [g]):
                if q.geom_type != 'Polygon' or q.area < 2e-6: continue
                rings = [np.array(r.coords)[:-1] for r in (q.exterior, *q.interiors)]; pts = np.concatenate(rings); f = mapbox_earcut.triangulate_float64(pts, np.cumsum([len(r) for r in rings]).astype(np.uint32)).reshape(-1, 3); faces.append(f + sum(map(len, flat))); flat.append(pts)
            if flat:
                Q = np.concatenate(flat); F = np.concatenate(faces); A = np.vstack([U.T, np.ones(3)]); w = np.linalg.solve(A, np.vstack([Q.T, np.ones(len(Q))])).T if abs(np.linalg.det(A)) > 1e-9 else None
                if w is not None:
                    e1, e2 = Q[F[:, 1]] - Q[F[:, 0]], Q[F[:, 2]] - Q[F[:, 0]]; turned = (e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]) * np.linalg.det(A) < 0; F[turned] = F[turned][:, [0, 2, 1]]
                    got[key] = (np.clip(w, 0, 1), F)
            got.setdefault(key, None)
        if got[key] is None: continue
        w, F = got[key]; O[0].append(w @ P[t]); O[1].append(w @ n[t]); O[2].append(w @ uv[t]); O[3].append(np.repeat(c[t[:1]], len(w), 0)); O[4].append(F + at); at += len(w)
    return [np.concatenate(o) for o in O], len(got)


if __name__ == '__main__':
    out = pathlib.Path(DATA, 'style'); maps = pathlib.Path(DATA, 'maps/style'); out.mkdir(parents=True, exist_ok=True); maps.mkdir(parents=True, exist_ok=True); places = []
    for f in FILES:
        at = json.load(open(f'{KIT}/{f}.json')); places += [[f, *a] for a in at]; meshes = read(f'{KIT}/{f}.bytes')
        if f == 'dress':
            cards = {a[0]: a[7][5:] for a in at if a[7].startswith('card:')}
            for name, card in cards.items():
                for l, level in enumerate(meshes[name]): meshes[name][l], kinds = cut(level, outline(card, .004 if l == 0 else .014)); print(name, l, len(level[4]), '->', len(meshes[name][l][4]), 'triangles', kinds, 'kinds of card')
        write(out / f'{f}.bytes', meshes)
    json.dump(places, open(out / 'places.json', 'w'))
    sys.path[:0] = [HERE]; import bake_maps
    jobs = [(p, maps / (p.stem + '.bc7')) for p in sorted(pathlib.Path(KIT).iterdir()) if p.suffix in ('.jpg', '.png')]; jobs = [j for j in jobs if not j[1].exists() or j[1].stat().st_mtime < j[0].stat().st_mtime]
    with ProcessPoolExecutor(4) as p: list(p.map(bake_maps.one, jobs))
    print(len(jobs), 'pictures packed')
