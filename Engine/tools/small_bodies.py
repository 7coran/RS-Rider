"""Makes coarser levels of detail for the armoured characters: more_levels.bytes beside a kit's char.bytes, for people far away and for shadows.

    pip install meshoptimizer numpy
    python3 tools/small_bodies.py KIT/char_bone_new_one

meshoptimizer (the library Unity's and Unreal's own tools build on) does the work; every corner it keeps is an original one, so its skin
weights stay right. Each level is stored with the error in metres it brings, which decides from how far it is used.
"""
import ctypes
import struct
import sys

import meshoptimizer as mo
import numpy as np
from PIL import Image

# the Python package forgets to say that these are a float and a size
from meshoptimizer import simplifier as _s
P, N = ctypes.c_void_p, ctypes.c_size_t
_s.lib.meshopt_simplifyWithAttributes.argtypes = [P, P, N, P, N, N, P, N, P, N, P, N, ctypes.c_float, ctypes.c_uint, P]
_s.lib.meshopt_simplifyWithAttributes.restype = N

# triangles, and whether to go by a grid: below 2,000 triangles the loose bits of fur and straps stop the careful way
LEVELS = [(5000, False), (2200, False), (900, True), (350, True)]
PRUNE = 1 << 3          # may drop loose bits that are too small to matter

d = open(sys.argv[1] + "/char.bytes", "rb").read()
at = 4


def take(fmt):
    global at
    v = struct.unpack_from("<" + fmt, d, at)
    at += struct.calcsize("<" + fmt)
    return v


def text():
    global at
    n = shift = 0
    while True:
        b = d[at]; at += 1
        n |= (b & 127) << shift; shift += 7
        if b < 128: break
    s = d[at:at + n].decode(); at += n
    return s


def array(count, kind):
    global at
    a = np.frombuffer(d, kind, count, at); at += a.nbytes
    return a


def around(file, uv, linear):
    """The map round each corner: the mean of 16 by 16 of its pixels."""
    a = np.asarray(Image.open(file).convert("RGBA")).astype(np.float32) / 255
    if linear: a = np.where(a < 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)
    k = a.shape[0] // 256
    a = a.reshape(a.shape[0] // k, k, a.shape[1] // k, k, 4).mean((1, 3))
    h, w = a.shape[:2]
    return a[np.clip(((1 - uv[:, 1]) * h).astype(int), 0, h - 1), np.clip((uv[:, 0] * w).astype(int), 0, w - 1)]


for _ in range(take("i")[0]): text(); take("3f")
parts, = take("i")
out = [b"SMOR", struct.pack("<i", parts)]
for _ in range(parts):
    name, levels = text(), take("i")[0]
    for l in range(levels):
        n, t = take("2i")
        p, normal, uv = array(n * 3, "<f4").reshape(-1, 3), array(n * 3, "<f4").reshape(-1, 3), array(n * 2, "<f4").reshape(-1, 2)
        tris = array(t, "<i4")
        skin = array(n * 20, "u1").reshape(-1, 20)
        if l == 0: finest = p, normal, uv, tris.astype(np.uint32), skin
    p, normal, uv, tris, skin = finest
    # corners that share a place become one: with the seams of the maps left in, a body can't get below a third of its triangles
    places, one, back = np.unique(np.round(p, 5), axis=0, return_index=True, return_inverse=True)
    back = back.reshape(-1)
    n = len(places)
    share = np.bincount(back, minlength=n)[:, None]
    mean = lambda v: np.stack([np.bincount(back, v[:, i], n) for i in range(v.shape[1])], 1) / share
    facing = mean(normal); facing /= np.maximum(np.linalg.norm(facing, axis=1, keepdims=True), 1e-6)
    # so the maps can't be used, and need not be: a triangle is a few pixels wide where these are seen. Each corner has its own colour,
    # the mean of the maps round it: red, green, blue as one whole number, and metal, openness, smoothness as another
    colour = mean(around(f"{sys.argv[1]}/{name}_c.jpg", uv, True)[:, :3])
    masks = mean(around(f"{sys.argv[1]}/{name}_m.png", uv, False))[:, [0, 1, 3]]
    colour = np.where(colour < 0.0031308, colour * 12.92, 1.055 * np.maximum(colour, 1e-9) ** (1 / 2.4) - 0.055)
    whole = lambda v: (np.round(np.clip(v, 0, 1) * 255) @ np.array([1, 256, 65536])).astype("<f4")
    paint = np.stack([whole(colour), whole(masks)], 1)
    tris = back[tris].astype(np.uint32).reshape(-1, 3)
    tris = tris[(tris[:, 0] != tris[:, 1]) & (tris[:, 1] != tris[:, 2]) & (tris[:, 0] != tris[:, 2])].reshape(-1).copy()
    p, skin = p[one].copy(), skin[one]
    attributes = np.concatenate([facing, np.sqrt(np.clip(colour, 0, 1))], 1).astype(np.float32).copy()
    scale = mo.simplify_scale(p)
    print(f"{name}: {len(tris) // 3} triangles, {scale:.2f} m across")
    made = []
    for target, rough in LEVELS:
        to, err = np.zeros_like(tris), np.zeros(1, np.float32)
        if rough: count = mo.simplify_sloppy(to, tris, p, target_index_count=target * 3, target_error=1.0, result_error=err)
        else:
            count = mo.simplify_with_attributes(to, tris, p, attributes, np.array([0.05] * 3 + [0.1] * 3, np.float32), target_index_count=target * 3,
                                                target_error=1.0, vertex_lock=np.zeros(n, np.uint8), options=PRUNE, result_error=err)
        used, new = np.unique(to[:count].astype(np.int64), return_inverse=True)
        print(f"  {count // 3} triangles, {len(used)} corners, error {float(np.ravel(err[0])[0]) * scale * 1000:.1f} mm")
        made.append((float(np.ravel(err[0])[0]) * scale, used, new.astype("<i4")))
    out.append(struct.pack("<i", len(made)))
    for e, used, new in made:
        out += [struct.pack("<f2i", e, len(used), len(new)), p[used].tobytes(), facing[used].astype("<f4").tobytes(), paint[used].tobytes(), new.tobytes(), skin[used].tobytes()]
open(sys.argv[1] + "/more_levels.bytes", "wb").write(b"".join(out))
print(sum(map(len, out)) >> 10, "KB")
