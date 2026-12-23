"""Writes models, clips and levels in the engine's source format (Engine/FORMAT.md) from plain numpy arrays. No Blender needed.

    from sapien_export import Model, Level
    m = Model()                                           # axes="blender" (z up) or "engine" (y up, z ahead)
    stone = m.material("wall", kind="stone", colour=(0.6, 0.55, 0.45), rough=0.9, surface="surfaces/ashlar_a")
    window = m.mesh([dict(at=points, tris=triangles, normal=normals, uv=uvs, material=stone)])
    m.place(window, at=(0, 0, 0), name="window")          # as often as you like: the mesh is stored once
    m.place(window, matrix=four_by_four)                  # turned, scaled or mirrored
    m.save("/mnt/project-files/content/city/tavern/tavern.glb")

    city = Level("Vespergate")
    city.item("city/tavern", at=(120.5, 2, -310), yaw=90, name="The Pilgrim Inn")      # engine axes: x east, y up, z north
    city.save("/mnt/project-files/content/levels/vespergate/vespergate.level.json")

uv: v runs up, as in Blender. Without normals the triangles are shaded flat. Colours are linear. Pictures are given as file names and stored inside the GLB.
`python sapien_export.py` runs a short test.
"""
import json
import os
import struct

import numpy as np

FLOAT, U8, U16, U32 = 5126, 5121, 5123, 5125
TO_GLTF = {"blender": np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float), "engine": np.diag([1.0, 1.0, -1.0])}


def quaternion(r):
    """a turn as (x, y, z, w)"""
    k = np.array([[r[0, 0] - r[1, 1] - r[2, 2], 0, 0, 0], [r[0, 1] + r[1, 0], r[1, 1] - r[0, 0] - r[2, 2], 0, 0],
                  [r[0, 2] + r[2, 0], r[1, 2] + r[2, 1], r[2, 2] - r[0, 0] - r[1, 1], 0],
                  [r[2, 1] - r[1, 2], r[0, 2] - r[2, 0], r[1, 0] - r[0, 1], r[0, 0] + r[1, 1] + r[2, 2]]]) / 3
    _, v = np.linalg.eigh(k)
    q = v[:, -1]
    return q if q[3] >= 0 else -q


class Model:
    def __init__(self, axes="blender"):
        self.turn = TO_GLTF[axes]
        self.g = {"asset": {"version": "2.0", "generator": "sapien_export"}, "accessors": [], "bufferViews": [], "meshes": [], "materials": [], "nodes": [], "scenes": [{"nodes": []}], "scene": 0}
        self.bin, self.places, self.pictures, self.bones, self.skin = bytearray(), [], {}, {}, None

    # ---- materials

    def material(self, name, kind="plain", colour=(1, 1, 1), rough=0.8, metal=0.0, colour_map=None, packed_map=None, normal_map=None, glow=None, glow_map=None, glow_power=1.0,
                 both_sides=False, cut_out=False, see_through=False, **extras):
        """packed_map: red occlusion, green roughness, blue metal, alpha height. extras: surface, dye, light, numbers, masks."""
        pbr = {"baseColorFactor": [*map(float, colour), 1.0][:4] if len(colour) == 3 else list(map(float, colour)), "roughnessFactor": float(rough), "metallicFactor": float(metal)}
        m = {"name": name, "pbrMetallicRoughness": pbr, "extras": {"kind": kind, **extras}}
        if colour_map: pbr["baseColorTexture"] = self._picture(colour_map)
        if packed_map:
            pbr["metallicRoughnessTexture"] = m["occlusionTexture"] = self._picture(packed_map)
            pbr["roughnessFactor"] = pbr["metallicFactor"] = 1.0
        if normal_map: m["normalTexture"] = self._picture(normal_map)
        if glow is not None or glow_map:
            m["emissiveFactor"] = list(map(float, glow if glow is not None else (1, 1, 1)))
            if glow_map: m["emissiveTexture"] = self._picture(glow_map)
            if glow_power != 1:
                m["extensions"] = {"KHR_materials_emissive_strength": {"emissiveStrength": float(glow_power)}}
                self._uses("KHR_materials_emissive_strength")
        if both_sides: m["doubleSided"] = True
        if cut_out: m["alphaMode"] = "MASK"
        if see_through: m["alphaMode"] = "BLEND"
        self.g["materials"].append(m)
        return len(self.g["materials"]) - 1

    def _uses(self, extension):
        if extension not in self.g.setdefault("extensionsUsed", []): self.g["extensionsUsed"].append(extension)

    def _picture(self, file):
        if file not in self.pictures:
            with open(file, "rb") as f: view = self._view(f.read())
            self.g.setdefault("images", []).append({"bufferView": view, "mimeType": "image/png", "name": os.path.splitext(os.path.basename(file))[0]})
            self.g.setdefault("textures", []).append({"source": len(self.g["images"]) - 1})
            self.pictures[file] = len(self.g["textures"]) - 1
        return {"index": self.pictures[file]}

    # ---- shapes

    def mesh(self, parts):
        """parts: a list of dict(at, tris, material, normal=None, uv=None, colour=None, uv2=None, bytes4=None, joints=None, weights=None,
        keys=None). keys: {body's name: (places, normals)}, the same corners on another body. Returns the mesh's number."""
        made, names = [], None
        for p in parts:
            at, tris = np.asarray(p["at"], float).reshape(-1, 3), np.asarray(p["tris"], np.int64).reshape(-1, 3)
            if len(tris) == 0: continue
            if tris.min() < 0 or tris.max() >= len(at): raise ValueError("A triangle names a corner that isn't there")
            get = {k: None if p.get(k) is None else np.asarray(p[k]) for k in ("normal", "uv", "colour", "uv2", "bytes4", "joints", "weights")}
            for k, v in get.items():
                if v is not None and len(v) != len(at): raise ValueError(f"{k}: {len(v)} values for {len(at)} corners")
            keys = p.get("keys") or {}
            if keys and get["normal"] is None: raise ValueError("A mesh with keys needs normals")
            if names is None: names = list(keys)
            elif names != list(keys): raise ValueError("Every part of a mesh needs the same keys in the same order")
            if get["normal"] is None:
                f = np.cross(at[tris[:, 1]] - at[tris[:, 0]], at[tris[:, 2]] - at[tris[:, 0]])
                if self.turn[2, 2] == -1: f = -f                              # clockwise from outside in the engine's axes
                f /= np.maximum(np.linalg.norm(f, axis=1, keepdims=True), 1e-30)
                at, get = at[tris.ravel()], {k: None if v is None else v[tris.ravel()] for k, v in get.items()}
                get["normal"], tris = np.repeat(f, 3, 0), np.arange(len(tris) * 3).reshape(-1, 3)
                # corners that came out the same are stored once
                key = np.concatenate([at, np.round(get["normal"], 4)] + [np.asarray(v, float).reshape(len(at), -1) for k, v in get.items() if v is not None and k != "normal"], 1)
                _, first, back = np.unique(np.ascontiguousarray(key).view([("", key.dtype)] * key.shape[1]).ravel(), return_index=True, return_inverse=True)
                at, get, tris = at[first], {k: None if v is None else v[first] for k, v in get.items()}, back[tris.ravel()].reshape(-1, 3)
            n = get["normal"] / np.maximum(np.linalg.norm(get["normal"], axis=1, keepdims=True), 1e-30)
            a = {"POSITION": self._numbers(at @ self.turn.T, FLOAT, "VEC3", True), "NORMAL": self._numbers(n @ self.turn.T, FLOAT, "VEC3")}
            for k, name in (("uv", "TEXCOORD_0"), ("uv2", "TEXCOORD_1")):
                if get[k] is not None: a[name] = self._numbers(np.stack([get[k][:, 0], 1 - get[k][:, 1]], 1), FLOAT, "VEC2")
            if get["colour"] is not None:
                c = np.concatenate([get["colour"], np.ones((len(at), 1))], 1) if get["colour"].shape[1] == 3 else get["colour"]
                a["COLOR_0"] = self._numbers(np.round(np.clip(c, 0, 1) * 65535), U16, "VEC4", normalized=True)
            if get["bytes4"] is not None: a["COLOR_1"] = self._numbers(get["bytes4"], U8, "VEC4", normalized=True)
            if get["joints"] is not None:
                a["JOINTS_0"] = self._numbers(get["joints"], U8, "VEC4")
                w = np.asarray(get["weights"], float)
                a["WEIGHTS_0"] = self._numbers(w / np.maximum(w.sum(1, keepdims=True), 1e-30), FLOAT, "VEC4")
            targets = []
            for k_at, k_normal in keys.values():
                if len(k_at) != len(at) or len(k_normal) != len(at): raise ValueError("A key with another number of corners")
                kn = k_normal / np.maximum(np.linalg.norm(k_normal, axis=1, keepdims=True), 1e-30)
                targets.append({"POSITION": self._numbers((np.asarray(k_at, float) - at) @ self.turn.T, FLOAT, "VEC3", True), "NORMAL": self._numbers((kn - n) @ self.turn.T, FLOAT, "VEC3")})
            made.append({"attributes": a, **({"targets": targets} if targets else {}), "indices": self._numbers(tris.ravel(), U32 if len(at) > 65535 else U16, "SCALAR"), "material": int(p["material"])})
        if not made: raise ValueError("A mesh without triangles")
        self.g["meshes"].append({"primitives": made, **({"extras": {"targetNames": names}, "weights": [0.0] * len(names)} if names else {})})
        return len(self.g["meshes"]) - 1

    def place(self, mesh, at=(0, 0, 0), yaw=0.0, scale=1.0, matrix=None, name=None, **extras):
        """yaw: degrees round the up axis, counterclockwise in Blender's axes, clockwise in the engine's. mesh None: an empty, such as SOCKET_hand_R."""
        if matrix is None:
            c, s = np.cos(np.radians(yaw)), np.sin(np.radians(yaw))
            r = np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]]) if self.turn[2, 2] == 0 else np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
            matrix = np.eye(4)
            matrix[:3, :3], matrix[:3, 3] = r @ np.diag(np.broadcast_to(scale, 3)), at
        m = np.asarray(matrix, float)
        t = self.turn
        r = t @ m[:3, :3] @ t.T
        s = np.linalg.norm(r, axis=0)
        if np.linalg.det(r) < 0: s[0] = -s[0]
        r = r / s
        if np.abs(r.T @ r - np.eye(3)).max() > 1e-3: raise ValueError("Slanted placement: only turning, scaling and mirroring are possible")
        self.places.append((mesh, t @ m[:3, 3], quaternion(r), s, name, extras))

    # ---- skeleton and clips

    def skeleton(self, bones):
        """bones: [(name, parent name or None, 4x4 rest place in the model)], in the order that joints count them."""
        t = np.eye(4); t[:3, :3] = self.turn
        rest = {n: t @ np.asarray(m, float) @ t.T for n, _, m in bones}
        for n, parent, _ in bones:
            m = rest[n] if parent is None else np.linalg.inv(rest[parent]) @ rest[n]
            self.bones[n] = len(self.g["nodes"])
            self.g["nodes"].append({"name": n, "translation": m[:3, 3].tolist(), "rotation": quaternion(m[:3, :3]).tolist()})
        for n, parent, _ in bones:
            if parent is None: self.g["scenes"][0]["nodes"].append(self.bones[n])
            else: self.g["nodes"][self.bones[parent]].setdefault("children", []).append(self.bones[n])
        back = np.stack([np.linalg.inv(rest[n]).T for n, _, _ in bones]).reshape(-1, 16)
        self.g["skins"] = [{"joints": [self.bones[n] for n, _, _ in bones], "inverseBindMatrices": self._numbers(back, FLOAT, "MAT4")}]
        self.skin = [(n, p) for n, p, _ in bones]

    def clip(self, name, fps, matrices, loop=None, events=(), metres=None):
        """matrices: frames x bones x 4 x 4, each bone's place in the model."""
        t = np.eye(4); t[:3, :3] = self.turn
        m = t @ np.asarray(matrices, float) @ t.T
        index = {n: i for i, (n, _) in enumerate(self.skin)}
        when = self._numbers(np.arange(len(m)) / fps, FLOAT, "SCALAR", True)
        channels, samplers = [], []
        for n, parent in self.skin:
            local = m[:, index[n]] if parent is None else np.linalg.inv(m[:, index[parent]]) @ m[:, index[n]]
            from scipy.spatial.transform import Rotation
            q = Rotation.from_matrix(local[:, :3, :3]).as_quat()
            q *= np.cumprod(np.r_[1, np.where((q[1:] * q[:-1]).sum(1) < 0, -1, 1)])[:, None]
            # only the first bone goes anywhere, the others keep their joint
            for path, values, kind in ((("translation", local[:, :3, 3], "VEC3"),) if parent is None else ()) + (("rotation", q, "VEC4"),):
                samplers.append({"input": when, "output": self._numbers(values, FLOAT, kind)})
                channels.append({"sampler": len(samplers) - 1, "target": {"node": self.bones[n], "path": path}})
        a = {"name": name, "channels": channels, "samplers": samplers, "extras": {"events": list(events)}}
        if loop is not None: a["extras"]["loop"] = bool(loop)
        if metres: a["extras"]["metres"] = float(metres)
        self.g.setdefault("animations", []).append(a)

    # ---- the file

    def _view(self, data):
        self.bin += b"\0" * (-len(self.bin) % 4)
        self.g["bufferViews"].append({"buffer": 0, "byteOffset": len(self.bin), "byteLength": len(data)})
        self.bin += data
        return len(self.g["bufferViews"]) - 1

    def _numbers(self, values, kind, shape, bounds=False, normalized=False):
        v = np.ascontiguousarray(values, {FLOAT: "<f4", U8: "u1", U16: "<u2", U32: "<u4"}[kind])
        if kind == FLOAT and not np.isfinite(v).all(): raise ValueError("Not a number in " + shape)
        a = {"bufferView": self._view(v.tobytes()), "componentType": kind, "count": len(v), "type": shape}
        if bounds: a["min"], a["max"] = np.atleast_1d(v.min(0)).tolist(), np.atleast_1d(v.max(0)).tolist()
        if normalized: a["normalized"] = True
        self.g["accessors"].append(a)
        return len(self.g["accessors"]) - 1

    def save(self, file):
        nodes, groups = self.g["nodes"], {}
        for p in self.places:
            mesh, at, q, s, name, extras = p
            if mesh is not None and name is None and not extras: groups.setdefault(mesh, []).append(p)
            else: groups[id(p)] = [p]
        for group in groups.values():
            if len(group) >= 8:                                                # one node for all repeats
                self._uses("EXT_mesh_gpu_instancing")
                a = {k: self._numbers(np.stack([p[i] for p in group]), FLOAT, t) for k, i, t in (("TRANSLATION", 1, "VEC3"), ("ROTATION", 2, "VEC4"), ("SCALE", 3, "VEC3"))}
                nodes.append({"mesh": group[0][0], "extensions": {"EXT_mesh_gpu_instancing": {"attributes": a}}})
                self.g["scenes"][0]["nodes"].append(len(nodes) - 1)
                continue
            for mesh, at, q, s, name, extras in group:
                n = {"translation": at.tolist(), "rotation": q.tolist(), "scale": s.tolist()}
                if name: n["name"] = name
                if extras: n["extras"] = extras
                if mesh is not None:
                    n["mesh"] = mesh
                    if self.skin and any("JOINTS_0" in k["attributes"] for k in self.g["meshes"][mesh]["primitives"]): n["skin"] = 0
                nodes.append(n)
                self.g["scenes"][0]["nodes"].append(len(nodes) - 1)
        self.places = []
        self.bin += b"\0" * (-len(self.bin) % 4)
        self.g["buffers"] = [{"byteLength": len(self.bin)}]
        text = json.dumps({k: v for k, v in self.g.items() if v != []}, separators=(",", ":")).encode()
        text += b" " * (-len(text) % 4)
        os.makedirs(os.path.dirname(os.path.abspath(file)), exist_ok=True)
        with open(file, "wb") as f:
            f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(self.bin)) + struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(self.bin), b"BIN\0"))
            f.write(self.bin)


class Level:
    def __init__(self, name, square=128, look=None):
        self.data = {"format": "sapien.level", "version": 1, "name": name, "square": square, "items": [], "lamps": [], "places": [], "look": look or {}}

    @staticmethod
    def _tidy(d): return {k: [round(float(x), 5) for x in v] if isinstance(v, (tuple, np.ndarray)) else round(float(v), 5) if isinstance(v, (np.floating, float)) else v for k, v in d.items() if v is not None}

    def item(self, model, at, yaw=0.0, scale=None, turn=None, **more): self.data["items"].append(self._tidy({"model": model, "at": tuple(at), "yaw": None if turn is not None else yaw, "turn": turn, "scale": scale, **more}))
    def lamp(self, at, colour, power, range, **more): self.data["lamps"].append(self._tidy({"at": tuple(at), "colour": tuple(colour), "power": power, "range": range, **more}))
    def place(self, name, kind, at, radius=1.0, yaw=0.0, **more): self.data["places"].append(self._tidy({"name": name, "kind": kind, "at": tuple(at), "radius": radius, "yaw": yaw, **more}))

    def save(self, file):
        os.makedirs(os.path.dirname(os.path.abspath(file)), exist_ok=True)
        with open(file, "w") as f:
            f.write("{" + ",\n".join(f'"{k}": ' + ("[\n" + ",\n".join(json.dumps(i, ensure_ascii=False) for i in v) + "\n]" if isinstance(v, list) and v else json.dumps(v)) for k, v in self.data.items()) + "}\n")


def example(folder):
    """a small tower with 40 repeated windows, a bending pole with a clip, and a level: also the bake's test"""
    box = np.array([(x, y, z) for z in (0, 1) for y in (0, 1) for x in (0, 1)], float)
    faces = np.array([(0, 2, 3), (0, 3, 1), (4, 5, 7), (4, 7, 6), (0, 1, 5), (0, 5, 4), (2, 6, 7), (2, 7, 3), (0, 4, 6), (0, 6, 2), (1, 3, 7), (1, 7, 5)])
    m = Model()
    wall, glass = m.material("wall", "stone", (0.6, 0.5, 0.4), 0.9), m.material("window", "glass", (0.1, 0.12, 0.2), 0.1, glow=(1, 0.7, 0.4), glow_power=3)
    tower = m.mesh([dict(at=(box - (0.5, 0.5, 0)) * (6, 4, 20), tris=faces, material=wall)])
    window = m.mesh([dict(at=(box - (0.5, 0.5, 0)) * (0.6, 0.2, 1.2), tris=faces, material=glass)])
    m.place(tower, name="tower")
    for i in range(40): m.place(window, at=(-2 + i % 5, -2, 1 + i // 5 * 2.2), scale=(1 if i % 2 else -1, 1, 1))
    m.place(tower, name="COL_stone_tower")
    m.place(None, at=(0, -2.2, 0), name="DOOR_front")
    m.save(f"{folder}/city/test_tower/test_tower.glb")

    m = Model()
    skin = m.material("pole", "cloth", (0.7, 0.2, 0.2))
    rest = np.stack([np.eye(4)] * 3); rest[:, 2, 3] = (0, 1, 2)
    m.skeleton([("Root", None, rest[0]), ("Middle", "Root", rest[1]), ("Top", "Middle", rest[2])])
    rings, sides = 13, 8
    a = np.arange(sides) / sides * 2 * np.pi
    at = np.concatenate([np.stack([0.1 * np.cos(a), 0.1 * np.sin(a), np.full(sides, z)], 1) for z in np.linspace(0, 3, rings)])
    tris = [t for r in range(rings - 1) for s in range(sides) for i, j in [(r * sides + s, r * sides + (s + 1) % sides)] for t in ((i, j, j + sides), (i, j + sides, i + sides))]
    w = np.clip(1 - np.abs(at[:, 2:3] - 0.5 - np.arange(3)), 0, 1); w[at[:, 2] < 0.5] = (1, 0, 0); w[at[:, 2] > 2.5] = (0, 0, 1)
    m.place(m.mesh([dict(at=at, tris=tris, normal=at * (1, 1, 0), material=skin, joints=np.tile((0, 1, 2, 0), (len(at), 1)), weights=np.pad(w, ((0, 0), (0, 1))), keys={"thick": (at * (2, 2, 1), at * (1, 1, 0))})]), name="pole", body="test_pole", without=["feet"])
    frames = []
    for f in range(31):
        k = 0.5 * np.sin(f / 30 * 2 * np.pi)
        bend = np.eye(4); bend[1:3, 1:3] = [[np.cos(k), -np.sin(k)], [np.sin(k), np.cos(k)]]
        up = np.eye(4); up[2, 3] = 1
        frames.append([np.eye(4), up @ bend, up @ bend @ up @ bend])
    m.clip("sway", 30, frames, loop=True, events=[{"at": 0.25, "name": "creak"}])
    m.save(f"{folder}/people/test_pole/test_pole.glb")

    level = Level("Test")
    for i in range(400): level.item("city/test_tower", at=((i % 20) * 30.0 - 300, 0.0, (i // 20) * 30.0 - 300), yaw=float(i * 90 % 360), name=f"Tower {i}")
    level.lamp((0, 3, 0), (1, 0.7, 0.4), 6, 8)
    level.place("Start", "spawn", (5, 0, 5))
    level.save(f"{folder}/levels/test/test.level.json")


if __name__ == "__main__":
    import sys, tempfile
    folder = sys.argv[1] if len(sys.argv) > 1 else tempfile.mkdtemp()
    example(folder)
    print("Written to", folder)
