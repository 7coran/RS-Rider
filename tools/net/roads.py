"""The roads of the real map, found from the ground itself: python3 roads.py GRID.npz [PICTURE.png]

gielinor.net.json names the places and which of them belong together; grid.py makes the grid out of the private level (heights, walls, water, plants).
Writes ../../Content/world/gielinor.world.json: only nodes and roads change, spots and signs of old places stay.
"""
import heapq, json, sys
from pathlib import Path
import numpy as np
from scipy.ndimage import binary_dilation, distance_transform_edt as edt, gaussian_filter
from numba import njit
from numba.typed import Dict

HERE = Path(__file__).parent; WORLD = HERE / '../../Content/world/gielinor.world.json'
CELL, X0, Z0 = 4, 141, 100                      # cells a metre, and where the grid begins
Q = np.load(sys.argv[1]); net = json.load(open(HERE / 'gielinor.net.json')); world = json.load(open(WORLD))
earth, water, solid, low, roof, leaf = (Q[k] for k in ('earth', 'water', 'solid', 'low', 'roof', 'leaf')); N = len(earth)

hole = earth < -90
fill = earth[tuple(edt(hole, return_distances=False, return_indices=True))]
cell = lambda x, z: (int(np.clip((z + Z0) * CELL, 0, N - 1)), int(np.clip((x + X0) * CELL, 0, N - 1)))
step = np.maximum(np.abs(np.diff(fill, axis=0, append=fill[-1:])), np.abs(np.diff(fill, axis=1, append=fill[:, -1:])))
bad = (solid > 0) | (water > earth + .05) | hole | (step > .45)
# the old roads go through gates and over bridges that look shut in the grid: they were cleared by hand, and stay open where nothing else is
old = np.zeros((N, N), bool); base = json.load(open(HERE / 'gates.json'))
deck = np.zeros((N, N))
for a, b in base:                               # x, z, and the height of the bridge or threshold there
    for t in np.linspace(0, 1, int(np.hypot(b[0] - a[0], b[1] - a[1]) * 8) + 2): c = cell(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t); old[c] = True; deck[c] = a[2] + (b[2] - a[2]) * t
gate = binary_dilation(old, iterations=4); bad &= ~gate
clear = edt(~bad) / CELL; clear[gate] = np.maximum(clear[gate], .9)
near = edt(~old, return_distances=False, return_indices=True); fill = np.where(gate, deck[tuple(near)], fill)
floor = gaussian_filter(fill, 3)
green = np.clip(gaussian_filter((leaf > 0).astype('f4'), 2) * 1.6, 0, 1); things = gaussian_filter((low > 0).astype('f4'), 3); under = gaussian_filter((roof > 0).astype('f4'), 2)
town = np.zeros((N, N), bool); town[cell(-45, -45)[0]:cell(0, 75)[0], cell(-45, 0)[1]:cell(70, 0)[1]] = True     # plants there are beds and lawns, elsewhere mostly grass
cost = np.where(clear < .7, np.inf, 1 + np.where(town, 3.2, 1.4) * green + 8 * np.clip(things * 2, 0, 1) + 5 * np.clip(under * 1.5 - .3, 0, 1) + np.clip(2.6 - clear, 0, 3) ** 2 * 1.5)

def snap(x, z, r=5):
    j, i = cell(x, z); w = r * CELL; J, I = np.mgrid[max(0, j - w):min(N, j + w), max(0, i - w):min(N, i + w)]; c = clear[J, I]
    s = np.hypot(J - j, I - i) / CELL - 1.2 * np.minimum(c, 2.5) + 2 * green[J, I] + np.where(c < 1.1, 99, 0); k = np.argmin(s); return int(J.ravel()[k]) // 2 * 2, int(I.ravel()[k]) // 2 * 2
def pin(x, z):                                  # an old place stays where it is, or moves to the next free cell
    j, i = cell(x, z); j, i = j // 2 * 2, i // 2 * 2; J, I = np.mgrid[max(0, j - 12):min(N, j + 13):2, max(0, i - 12):min(N, i + 13):2]
    s = np.hypot(J - j, I - i) + np.where(np.isinf(cost[J, I]), 999, 0); k = np.argmin(s); return int(J.ravel()[k]), int(I.ravel()[k])
nodes = {k: (pin if k in net['pinned'] else snap)(v[0], v[1]) for k, v in net['nodes'].items()}

used = np.zeros((N, N), bool); SHARE = .95
@njit(cache=True)
def walk(cost, floor, used, beside, a, b, SHARE):
    n = cost.shape[0]; far = np.full((n, n), 1e18); came = np.full((n, n, 2), -1, np.int32); far[a] = 0; heap = [(0., a[0], a[1])]
    while heap:
        _, j, i = heapq.heappop(heap)
        if (j, i) == b: break
        for dj in (-2, 0, 2):
            for di in (-2, 0, 2):
                if dj == 0 and di == 0: continue
                v, w = j + dj, i + di
                if v < 0 or w < 0 or v >= n or w >= n or cost[v, w] == np.inf or cost[j + dj // 2, i + di // 2] == np.inf: continue
                l = np.hypot(dj, di) / 4; steep = abs(floor[v, w] - floor[j, i]) / l
                d = far[j, i] + l * (SHARE if used[v, w] and used[j, i] else (1.7 if beside[v, w] else 1.) * cost[v, w] * (1 + 30 * max(0., steep - .12)))
                if d < far[v, w]: far[v, w] = d; came[v, w, 0] = j; came[v, w, 1] = i; heapq.heappush(heap, (d + SHARE * np.hypot(v - b[0], w - b[1]) / 4, v, w))
    way = [b]
    while way[-1] != a:
        j, i = way[-1]
        if came[j, i, 0] < 0: return [b]
        way.append((int(came[j, i, 0]), int(came[j, i, 1])))
    return way[::-1]

G, fail = {}, []
size = lambda q: sum(np.hypot(*np.subtract(u, v)) for u, v in zip(q[:-1], q[1:])) / CELL
own = {tuple(sorted(r[:2])) for r in net['roads'] if r[2:]}          # the short way, however narrow, not along another road
for a, b in sorted({tuple(sorted(r[:2])) for r in net['roads']}, key=lambda r: np.hypot(*np.subtract(nodes[r[0]], nodes[r[1]]))):
    alone = (a, b) in own; p = walk(np.where(cost < 1.5, cost, np.where(np.isinf(cost), np.inf, 1.5)) if alone else cost, floor, used & (not alone), edt(~used) < 7 if used.any() and not alone else used & False, nodes[a], nodes[b], SHARE); straight = np.hypot(*np.subtract(nodes[a], nodes[b])) / CELL
    new = sum(not used[c] for c in p) * .6
    if len(p) < 2 or a not in net['pinned'] + [b] and size(p) > 3 * straight + 25: fail.append((a, b, round(size(p)), round(straight))); continue
    for c in p: used[c] = True
    for u, v in zip(p[:-1], p[1:]): G.setdefault(u, set()).add(v); G.setdefault(v, set()).add(u)

name = {v: k for k, v in nodes.items() if v in G}; print('no way', fail); print('lost places', [k for k in nodes if nodes[k] not in name or name[nodes[k]] != k])
def chains():
    got, seen = [], set(); stop = lambda c: c in name or len(G[c]) != 2
    for c in list(G):
        if not stop(c): continue
        for n in G[c]:
            if (c, n) in seen: continue
            q = [c, n]
            while not stop(q[-1]): q.append(next(x for x in G[q[-1]] if x != q[-2]))
            seen |= {(q[0], q[1]), (q[-1], q[-2])}; got.append(q)
    return got
C = chains()
def merge():                                    # two ways between the same places that hardly differ, stubs, and forks a few metres apart become one
    global C
    C.sort(key=size)
    for i, q in enumerate(C):
        a, b = q[0], q[-1]
        if a == b: C.pop(i); return True
        for j in range(i + 1, len(C)):
            x = C[j]
            if {a, b} == {x[0], x[-1]} and size(q) < size(x) * 1.35 + 4 and size(x) < 25: C.pop(j); return True
        if size(q) < 7 and not (a in name and b in name):
            if b in name: a, b = b, a; q = q[::-1]
            C.pop(i); C = [(q[:-1] if x[0] == b else []) + x + (q[-2::-1] if x[-1] == b else []) for x in C]; return True
        for e in (a, b):
            n = [x for x in C if e in (x[0], x[-1])]
            if e in name: continue
            if len(n) == 1: C.remove(n[0]); return True
            if len(n) == 2 and n[0] is not n[1]:
                x, y = n; x = x if x[-1] == e else x[::-1]; y = y if y[0] == e else y[::-1]; C = [z for z in C if z is not n[0] and z is not n[1]] + [x + y[1:]]; return True
    return False
while merge(): pass
while True:                                     # a new way that leads nowhere is no way
    ends = [k for k, v in nodes.items() if k not in net['pinned'] and k not in net['ends'] and v in name and name[v] == k and sum(v in (q[0], q[-1]) for q in C) < 2]
    if not ends: break
    print('dead ends', ends); gone = {nodes[k] for k in ends}
    for v in gone: del name[v]
    C = [q for q in C if q[0] not in gone and q[-1] not in gone]
    while merge(): pass
count = 20
for q in C:
    for e in (q[0], q[-1]):
        if e not in name: name[e] = f'fork{count}'; nodes[name[e]] = e; count += 1

def metres(p): j, i = p; return [round(float((i + .5) / CELL - X0), 2), round(float(floor[int(round(min(j, N - 1))), int(round(min(i, N - 1)))]), 2), round(float((j + .5) / CELL - Z0), 2)]
def room(P):
    """Metres to the first obstacle left and right of every point, at most 4: the least of the 2 m before and after it, so nothing between two points is missed. Beds and boxes count too."""
    shut = bad | (low > 0) & ~gate; P = np.array(P)[:, [0, 2]]; a = np.gradient(P, axis=0); a /= np.linalg.norm(a, axis=1)[:, None] + 1e-9; got = []
    for side in (1, -1):
        o = np.stack([-a[:, 1], a[:, 0]], 1) * side; far = np.full(len(P), 4.)
        for along in np.arange(-2, 2.01, .25):
            for r in np.arange(4, -.01, -.125):
                q = P + a * along + o * r; j = np.clip((q[:, 1] + Z0) * CELL, 0, N - 1).astype(int); i = np.clip((q[:, 0] + X0) * CELL, 0, N - 1).astype(int); far = np.where(shut[j, i], np.minimum(far, max(0, r - .125)), far)
        got.append([round(float(x), 2) for x in far])
    return got
EYES = [(5.5, 3.), (5.5, 2.3), (4.2, 2.4), (5.5, 4.4), (3.4, 2.9), (3., 2.1)]     # behind the rider and up, the best first; the same list is in Game/View.cs
def eyes(P):
    """For every point, which of EYES sees the rider without leaves or eaves in front of it."""
    P = np.array(P); n = len(P); s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P[:, [0, 2]], axis=0), axis=1))]; u = np.arange(0, s[-1] + .5, .5); q = np.stack([np.interp(u, s, P[:, k]) for k in range(3)], 1)
    a = np.gradient(q[:, [0, 2]], axis=0); a = np.stack([np.convolve(np.pad(a[:, k], 4, 'edge'), np.ones(9) / 9, 'valid') for k in (0, 1)], 1); a /= np.linalg.norm(a, axis=1)[:, None] + 1e-9; shut = []
    for back, up in EYES:
        hid = np.zeros(len(q))
        for t in np.linspace(0, .85, 12):
            x = q[:, 0] - a[:, 0] * back * (1 - t); z = q[:, 2] - a[:, 1] * back * (1 - t); j = np.clip((z + Z0) * CELL, 1, N - 2).astype(int); i = np.clip((x + X0) * CELL, 1, N - 2).astype(int)
            k = np.floor((q[:, 1] + up * (1 - t) + 1.3 * t - floor[j, i] - LOW) / .5).astype(int); ok = (k >= 0) & (k < len(crowns)); k = np.clip(k, 0, len(crowns) - 1)
            hid += ok * np.maximum.reduce([crowns[k, j + v, i + w] for v, w in ((0, 0), (1, 0), (-1, 0), (0, 1), (0, -1))]) * (6 if t < .3 else 1)      # what is near the eye hides most
        shut.append(hid)
    shut = np.array(shut) + np.arange(len(EYES))[:, None] * .4; return [int(np.argmin(shut[:, np.abs(u - x) < 2.5].mean(1))) for x in s], shut
roads, total, planted, seen, blind = [], 0, 0, 0, 0
crowns, LOW = Q['crowns'], 1.25
for q0 in C:
    a, b = name[q0[0]], name[q0[-1]]; q = np.array(q0, float)
    for _ in range(30):
        m = q.copy(); m[1:-1] = (q[:-2] + 2 * q[1:-1] + q[2:]) / 4; c0, c1 = (clear[tuple(k.round().astype(int).T)] for k in (q, m)); k = c1 >= np.minimum(c0, 1.6); q[k] = m[k]
    s = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1)) / CELL]; n = max(1, int(round(s[-1] / 4))); u = np.linspace(0, s[-1], n + 1)[1:-1]
    via = [metres((np.interp(x, s, q[:, 0]), np.interp(x, s, q[:, 1]))) for x in u]; cl = clear[tuple(q.round().astype(int).T)]
    left, right = room([metres(nodes[a]), *via, metres(nodes[b])]) if via else ([1., 1.], [1., 1.])
    P = [metres(nodes[a]), *via, metres(nodes[b])]; (on, h0), (off, h1) = eyes(P), eyes(P[::-1]); seen += h0.shape[1] + h1.shape[1]; blind += (h0[0] >= 6).sum() + (h1[0] >= 6).sum()
    roads.append({'from': a, 'to': b, 'wide': round(float(np.clip(2 * np.quantile(cl, .1) - .8, 1.2, 7)), 1), 'via': via, 'left': left, 'right': right, 'eye': [on, off]}); total += s[-1]; planted += s[-1] * (green[tuple(q.round().astype(int).T)] > .6).mean()
there = {r[k] for r in roads for k in ('from', 'to')}
print(f'{total:.0f} m in {len(roads)} roads, {planted:.0f} m through plants, {len(there)} places; the usual eye is in the leaves for {blind / seen:.0%} of the way')
def parts():
    left = set(there); got = []
    while left:
        line = [left.pop()]; grp = set(line)
        while line:
            c = line.pop()
            for r in roads:
                for a, b in ((r['from'], r['to']), (r['to'], r['from'])):
                    if a == c and b in left: left.discard(b); grp.add(b); line.append(b)
        got.append(grp)
    return sorted(got, key=len)
print('cut off', parts()[:-1])
lost = {s['node'] for s in world['spots'] if 'node' in s} - there; assert not lost, lost
for s in world['spots']:
    if 'at' in s:
        d = min(np.hypot(p[0] - s['at'][0], p[2] - s['at'][2]) for r in roads for p in [metres(nodes[r['from']]), *r['via'], metres(nodes[r['to']])])
        if d > s['reach'] - 3: print('far from any road:', s['id'], round(d, 1), 'of', s['reach'])
world['nodes'] = {k: metres(v) for k, v in nodes.items() if k in there}; world['roads'] = roads
world['signs'] = {k: world['signs'].get(k) or (net['nodes'][k][2] if k in net['nodes'] else 'Fork') for k in world['nodes']}
row = lambda v: json.dumps(v, separators=(',', ':'), ensure_ascii=False)
if '-n' not in sys.argv: open(WORLD, 'w').write('{\n' + ',\n'.join(f' {row(k)}: ' + ('{\n' + ',\n'.join(f'  {row(a)}: {row(b)}' for a, b in v.items()) + '\n }' if isinstance(v, dict) else '[\n' + ',\n'.join('  ' + row(x) for x in v) + '\n ]' if isinstance(v, list) else row(v)) for k, v in world.items()) + '\n}\n')
if len(sys.argv) > 2 and sys.argv[2].endswith('.png'):
    from PIL import Image, ImageDraw
    g = np.full((N, N, 3), 225, 'u1'); g[leaf > 0] = (150, 200, 120); g[roof > 0] = (190, 170, 150); g[low > 0] = (200, 160, 60); g[water > earth + .05] = (80, 130, 230); g[solid > 0] = (40, 40, 40); g[hole] = (90, 0, 90)
    im = Image.fromarray(g[::-1]).resize((1920, 1920), 0); d = ImageDraw.Draw(im); f = lambda p: ((p[0] + X0) * 6, 1920 - (p[2] + Z0) * 6)
    for r in roads: d.line([f(p) for p in [world['nodes'][r['from']], *r['via'], world['nodes'][r['to']]]], fill=(255, 0, 255), width=3)
    for k, p in world['nodes'].items():
        x, y = f(p); d.ellipse([x - 4, y - 4, x + 4, y + 4], fill=(0, 150, 150))
        if not k.startswith('fork'): d.text((x + 5, y - 5), k, fill=(150, 0, 0))
    im.save(sys.argv[2])
