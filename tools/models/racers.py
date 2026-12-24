"""Those of the level who race in a skirt, a robe or an apron. Their own bones tear such clothes on a bike, so they are put on the rider's, as locals.py does it, with trousers of somebody else:
python3 racers.py LEVEL_GLBS OUT. Writes people/racer_NAME and its one piece, dress; the game takes one of these for rs_NAME wherever it is there."""
import json, sys
import numpy as np
import locals as L
from locals import B, V, Body, WHO, Writer, base, ready, seen

# woman, whose trousers and shoes, the colour of those (or their own), what is left out: kind of material, colour as seen, and where
RACERS = dict(gertrude=(True, 'woman_001', '#6B675C', None), zaff=(False, 'man', '#8F7A35', lambda c, P: P[:, 2] < -.13),
    head_chef=(False, 'cook', None, lambda c, P: (P[:, 2] < -.13) & (P[:, 1] < 1.45) | (c[:, 0] > c[:, 1] + .12) & (c[:, 2] > c[:, 1] + .12)))
hexed = lambda c: [((x + .055) / 1.055) ** 2.4 for x in (int(c[i:i + 2], 16) / 255 for i in (1, 3, 5))]
L.RIDERS.update({n: (n, r[0]) for n, r in RACERS.items()})

def make(folder, out, name, bodies):
    woman, whose, colour, less = RACERS[name]; b = bodies[woman]; m, at, W = ready(folder, name, b, woman); o, oat, oW = ready(folder, whose, b, woman)
    c, P = seen(m.col[m.tr].mean(1)), at[m.tr].mean(1); keep = ~np.isin(m.what, ('legs', 'shoes', 'nothing')); keep &= ~less(c, P) if less else True
    # cloth that hung from a belt hangs from nothing now
    arms, seat = W[:, [B[n + x] for n in ('LowerArm', 'Hand') for x in ('.L', '.R')]].sum(1)[m.tr], W[:, [B[n] for n in ('Hips', 'Spine', 'UpperLeg.L', 'UpperLeg.R')]].sum(1)[m.tr]; keep &= ~((arms.max(1) > .4) & (seat.max(1) > .4) | (np.ptp(at[m.tr], axis=1).max(1) > .45)); t = np.nonzero(np.isin(o.what, ('legs', 'shoes')))[0];
    own = dict(shorts=base(o, np.nonzero(o.what == 'legs')[0]), skin=base(m, np.nonzero(m.skin)[0])); w = Writer(name); plain = np.full(len(m.tr), '', object)
    if colour: o.col = o.col.copy(); i = np.unique(o.tr[o.what == 'legs']); o.col[i] *= np.array(hexed(colour)) / own['shorts']; o.col = np.clip(o.col, 0, 1)
    head = keep & np.isin(m.what, ('head', 'hair', 'beard', 'tie')); w.add(m, at, W, np.nonzero(head)[0], plain, own); w.neck(b, own); body = f'racer_{name}'; n = w.save(f'{out}/people/{body}/{body}.glb', b, body)
    # clothes apart from the body, or it is measured by the few triangles of its head
    w = Writer(name); w.add(m, at, W, np.nonzero(keep & ~head)[0], plain, own); w.add(o, oat, oW, t, np.full(len(o.tr), '', object), own); n += w.save(f'{out}/people/{body}/dress.glb', b, 'dress', body)
    json.dump(dict(pieces=[dict(file='dress', kind='dress', under=['torso', 'legs', 'arms', 'boots'], default=True)]), open(f'{out}/people/{body}/{body}.json', 'w'), indent=1); print(name, n, 'triangles')

if __name__ == '__main__':
    bodies = {False: Body(**WHO['m']), True: Body(**WHO['f'])}; bodies[False].man, bodies[True].man = True, False
    for n in sys.argv[3].split(',') if len(sys.argv) > 3 else RACERS: make(sys.argv[1], sys.argv[2], n, bodies)
