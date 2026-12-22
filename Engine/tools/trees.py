"""The scripted tree set (Blender/trees, 33 kinds with hand-made levels of detail) as models of this engine: nature/oak_a.glb and so on.

    pip install bpy pillow numpy; python trees.py CONTENT [oak_a pine_b ...]

Leaves are a cut-out sheet seen from both sides, the last level a closed shell. The wind's four numbers a corner stay as masks (see Blender/trees/README.md).
"""
import json
import os
import sys

import bpy
import numpy as np
from PIL import Image

from sapien_export import Model

ART = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Assets/_Project/Art/Trees/")
BELOW = (0.45, 0.15, 0.0)         # the share of the picture's height at which the next level takes over, as in TreeSetBuilder


def packed(kind, to):
    """red open, green rough, blue metal, from the crack picture"""
    file = f"{to}/{kind}_bark_packed.png"
    if not os.path.exists(file):
        open_ = np.asarray(Image.open(f"{ART}{kind}_bark_cavity.png").convert("L"))
        Image.fromarray(np.stack([open_, np.full_like(open_, 230), np.zeros_like(open_)], 2)).save(file)
    return file


def tree(name, content):
    kind, note = name.split("_")[0], json.load(open(f"{ART}{name}.json"))
    os.makedirs(f"{content}/nature/parts", exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=f"{ART}{name}.fbx")
    m = Model()
    bark = os.path.exists(f"{ART}{kind}_bark_normal.png")
    materials = {
        "Bark": m.material("bark", kind="wood", colour=note["bark"], rough=0.9, **(dict(normal_map=f"{ART}{kind}_bark_normal.png", packed_map=packed(kind, f"{content}/nature/parts")) if bark else {})),
        "Leaves": m.material("leaves", kind="foliage", colour=note["leaf"], rough=0.65, colour_map=f"{ART}{kind}_leaves.png", both_sides=True, cut_out=True),
        "Shell": m.material("shell", kind="foliage", colour=note["leaf"], rough=0.8)}
    for o in sorted((o for o in bpy.data.objects if o.type == "MESH"), key=lambda o: o.name):
        level, me = int(o.name[-1]), o.data
        me.calc_loop_triangles()
        turn = np.array(o.matrix_world)
        n, t = len(me.loops), len(me.loop_triangles)
        spots, normals, uv, corners, tris, of = np.empty(len(me.vertices) * 3), np.empty(n * 3), np.empty(n * 2), np.empty(n, int), np.empty(t * 3, int), np.empty(t, int)
        me.vertices.foreach_get("co", spots); me.corner_normals.foreach_get("vector", normals); me.uv_layers[0].uv.foreach_get("vector", uv)
        me.loops.foreach_get("vertex_index", corners); me.loop_triangles.foreach_get("loops", tris); me.loop_triangles.foreach_get("material_index", of)
        wind = np.empty(n * 4)
        me.color_attributes[0].data.foreach_get("color", wind)
        at, normals = (spots.reshape(-1, 3) @ turn[:3, :3].T + turn[:3, 3])[corners], normals.reshape(-1, 3) @ np.linalg.inv(turn[:3, :3])
        uv, wind, tris = uv.reshape(-1, 2), np.round(np.clip(wind.reshape(-1, 4), 0, 1) * 255), tris.reshape(-1, 3)
        # corners that are the same are stored once
        _, first, back = np.unique(np.round(np.concatenate([at, normals, uv, wind], 1), 5), axis=0, return_index=True, return_inverse=True)
        back = back.ravel()
        parts = []
        for i, slot in enumerate(me.materials):
            mine = back[tris[of == i]]
            if len(mine) == 0: continue
            used, local = np.unique(mine, return_inverse=True)
            keep = first[used]
            parts.append(dict(at=at[keep], tris=local.reshape(-1, 3), normal=normals[keep], uv=uv[keep], bytes4=wind[keep], material=materials[slot.name.split(".")[0]]))
        m.place(m.mesh(parts), name=f"{name}_LOD{level}", below=BELOW[level])
    m.save(f"{content}/nature/{name}.glb")


if __name__ == "__main__":
    names = sys.argv[2:] or sorted(f[:-4] for f in os.listdir(ART) if f.endswith(".fbx"))
    for name in names: tree(name, sys.argv[1])
    print(len(names), "trees")
