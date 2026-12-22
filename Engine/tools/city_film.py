"""A day in the city from above: python city_film.py LEVEL.bytes FILM.bin OUT.mp4 X Z WIDTH STILL   (FILM.bin from Tests/City LIFE.bytes FILM.bin)"""
import struct, subprocess, sys, zlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont

level, film, out = sys.argv[1:4]
raw = zlib.decompress(open(level, "rb").read()[12:], -15)
o = 4
for _ in range(struct.unpack_from("<i", raw, 0)[0]):
    o += 2 + struct.unpack_from("<H", raw, o)[0]
x0, z0, cell, nx, nz = struct.unpack_from("<fffii", raw, o); o += 20
H = np.frombuffer(raw, "<u2", nx * nz, o).reshape(nz, nx) * .01 - 20; o += 2 * nx * nz
S = np.frombuffer(raw, "u1", nx * nz, o).reshape(nz, nx); o += nx * nz
nb, npiece, nv, nt = struct.unpack_from("<iiii", raw, o); o += 16
o += nb * struct.calcsize("<BBiii7fii")
P = np.frombuffer(raw, np.dtype([("f", "u1"), ("v", "<i4"), ("nv", "<u2"), ("t", "<i4"), ("nt", "<u2")]), npiece, o); o += P.nbytes
V = np.frombuffer(raw, "<f4", nv * 3, o).reshape(-1, 3); o += V.nbytes
T = np.frombuffer(raw, "<u2", nt * 3, o).reshape(-1, 3)

data = open(film, "rb").read()
people, frames = struct.unpack_from("<ii", data)
F = np.frombuffer(data, np.dtype([("x", "<f4"), ("z", "<f4"), ("r", "u1")]), people * frames, 8).reshape(frames, people)

W, HT = 1280, 1080
cx, cz, wide = (float(a) for a in sys.argv[4:7]) if len(sys.argv) > 6 else (-60, 0, 2000)
s = W / wide
def at(x, z): return (x - cx) * s + W / 2, HT / 2 - (z - cz) * s
# the still picture: ground by kind and slope, roofs from above lit from the north-west, high ones over low ones
base = Image.new("RGB", (W, HT), (30, 32, 34)); d = ImageDraw.Draw(base)
ij = np.stack(np.meshgrid(np.arange(W), np.arange(HT)), -1)
gx = np.clip(((ij[..., 0] - W / 2) / s + cx - x0) / cell, 0, nx - 1.01).astype(int); gz = np.clip(((HT / 2 - ij[..., 1]) / s + cz - z0) / cell, 0, nz - 1.01).astype(int)
tone = np.array([[92, 90, 86], [118, 116, 112], [126, 124, 119], [84, 92, 80], [52, 66, 78], [104, 101, 96]], "u1")
g = tone[np.minimum(S[gz, gx], 5)].astype(float); g[H[gz, gx] < 0] = (52, 66, 78)
slope = np.clip(1 + (H[gz, np.minimum(gx + 1, nx - 1)] - H[gz, gx]) * .12, .8, 1.2)
base = Image.fromarray(np.clip(g * slope[..., None], 0, 255).astype("u1")); d = ImageDraw.Draw(base)
faces = []
for p in P[(P["f"] & 2) > 0]:
    v = V[p["v"]:p["v"] + p["nv"]]; t = T[p["t"]:p["t"] + p["nt"]]
    a, b, c = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]
    n = np.cross(b - a, c - a); l = np.linalg.norm(n, axis=1); up = n[:, 1] > .15 * l
    for q, m in zip(np.stack([a, b, c], 1)[up], (n / np.maximum(l, 1e-9)[:, None])[up]): faces.append((q[:, 1].max(), q, m))
faces.sort(key=lambda f: f[0])
for _, q, m in faces:
    k = int(np.clip(52 + 26 * (m @ np.array([-.55, .6, .58])), 20, 90)); d.polygon([at(x, z) for x, _, z in q], fill=(k, k, k + 3))
colour = np.zeros((256, 3), "u1"); colour[1:12] = [(235, 200, 120), (255, 150, 70), (190, 215, 150), (255, 120, 170), (200, 180, 220), (90, 160, 255), (245, 245, 245), (120, 220, 220), (220, 120, 255), (160, 130, 100), (110, 200, 255)]
font = ImageFont.load_default(34); small = ImageFont.load_default(20)
still = np.asarray(base).astype(np.float32)
ff = subprocess.Popen(["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{HT}", "-r", "24", "-i", "-", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "23", out], stdin=subprocess.PIPE)
dot = 1 if s < 1.2 else 2 if s < 4 else 4
for k in range(frames):
    hour = (4 + 24 * k / frames) % 24
    light = np.clip(min(hour - 5, 20.5 - hour) / 1.5, 0, 1)
    f = (still * (np.array([.42, .46, .62]) * (1 - light) + light)).astype("u1")
    q = F[k][F[k]["r"] > 0]; x, y = at(q["x"], q["z"]); x, y = x.astype(int), y.astype(int)
    ok = (x > dot) & (y > dot) & (x < W - dot - 1) & (y < HT - dot - 1); x, y, c = x[ok], y[ok], colour[q["r"][ok]]
    for i in range(-(dot // 2), dot - dot // 2):
        for j in range(-(dot // 2), dot - dot // 2): f[y + j, x + i] = c
    im = Image.fromarray(f); d = ImageDraw.Draw(im); d.text((24, 18), f"{int(hour):02d}:{int(hour % 1 * 60):02d}", font=font, fill=(255, 255, 255)); d.text((24, 62), f"{len(q)} people outside", font=small, fill=(230, 230, 230))
    if len(sys.argv) > 7 and k == int(sys.argv[7]): im.save(out + ".png")
    ff.stdin.write(im.tobytes())
ff.stdin.close(); ff.wait()
