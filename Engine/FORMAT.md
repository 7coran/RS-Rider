# Formats, version 1

What art, level and animation threads hand over, and what the engine makes of it. Two layers:

- **Sources** are ordinary files any tool can write: GLB, PNG, JSON, WAV or OGG. This is the stable part. Things may be added, never changed:
  what is valid today stays valid.
- **Packed files** (`*.pack`) are what the game loads. `Sapien bake` makes them. Nobody writes or reads them by hand, and their inside may change any day.

Try your own export: `Sapien bake CONTENT PACKS -only NAME`, then `Sapien show OUT -packs PACKS -model city/tavern` draws it as the engine does
(front, back, above, near, far; `-body redorc_m` for armour on that body). The bake prints what it could not use. `Engine/tools/sapien_export.py` writes
all of this from plain numpy.

## Where files go

`/mnt/project-files/content/`, one folder per thing, in small letters: `city/tavern/tavern.glb`. A thing's name is its folder path: `city/tavern`.
Scripts that make them belong in git; GLB and PNG files that a script can make again do not.

| Folder | What | Turned so that it looks ahead (+z) |
|---|---|---|
| `city/`, `dungeon/`, `houses/`, `nature/`, `props/` | what stands in a level | no, it stays as modelled |
| `people/`, `creatures/`, `gear/`, `held/` | bodies, creatures, armour, weapons | yes, half a turn |
| `clips/` | animations for a shared skeleton | yes, half a turn |
| `surfaces/` | tiling materials that many models share | |
| `levels/` | levels | |

## Axes and units

Metres. In the engine x is right (east), y up, z ahead (north), and yaw is in degrees, clockwise seen from above.

- From Blender: the glTF exporter with its standard settings ("+Y up"). Blender's (x, y, z) arrives as (x, z, y).
- glTF written by hand: (x, y, z) arrives as (x, y, -z). Front faces are counterclockwise, as glTF says; the bake turns them.
- Model with the front towards Blender's -y, as until now. An angle turned counterclockwise in a plan is minus that much yaw.
- The origin is where the thing touches the ground; for gear it is the skeleton's origin.

## Models: one GLB per thing

- **Any number of triangles.** Give full detail: the bake cuts it into clusters and makes the coarser levels itself.
  Better hand-made levels are used when present: node names ending in `_LOD0` to `_LOD3`, with an extra `below` on the node: the share of the screen's
  height under which the next level takes over (0.55, 0.22 and 0.09 when it is missing).
  A material may be missing from some levels: a tree's last one can be a closed shell instead of leaves (`tools/trees.py`).
  Below the last hand-made level the bake goes on by itself. On bodies, a hand-made level that lost a tenth of its surface (scales, straps thrown away) is left out.
- **Repeats:** linked copies (several nodes with one mesh). They are stored once. Mirrored copies (negative scale) are fine.
- **Names with a meaning:** `COL_...` is a collision shape and never drawn. Convex by default; `COL_mesh_...` is taken as plain triangles. Add the material:
  `COL_wood_3`, `COL_mesh_stone`. `SOCKET_hand_R` is a place to attach something (extras: `bone` names the bone it moves with when it is no child of one, `holds` the pack that is always there, like `held/foe_maul`); `LAMP_...` is a light (or use glTF's own lights); `DOOR_...` is a
  doorway, its front pointing out. Without `COL_` nodes the thing collides as its drawn shape.
- **Per corner:** position, normal, UV set 0; tangents are not needed. `COLOR_0` multiplies the base colour. `TEXCOORD_1` is for baked light or masks,
  `COLOR_1` for four free bytes a surface may read (stone number, direction).
- **Skinned:** at most 256 bones, the four strongest weights count. Bones are matched **by name**, so gear needs only the bones it uses.
  Resting axes, for every body, creature and clip: y along the bone, z to the front.
  Fingers, where a body has them: `Fingers.L` (the four knuckles), its child `Fingers2.L` (middle joints) and `Thumb.L`, children of `Hand.L`, and the same
  with `.R`. The engine closes them round weapons.

### Bodies and armour

- **A body's name is its folder**: `people/redorc_m/redorc_m.glb`, big dungeon people `creatures/NAME`. All player bodies share one order of points. The head is a
  file of its own beside it, `head.glb`, with the same bones and the same ring of points at the neck.
- **What a race wears of its own**: hair, beard, horns, wings, a loincloth, each a GLB beside the body with the same bones. `NAME.json` lists them under `pieces`:
  `{"file": "hair_topknot", "kind": "hair", "under": ["helm"]}`. With `"default": true` it is what the body wears when nobody has chosen (a list without any such mark: the first of each kind), until gear in one of the slots of `under` takes its place. Gear a body can't wear
  (`not_for`, or no key for it) takes nobody's place, so wings stay on a body that wears no cape.
- **Armour**: `gear/SET/SLOT/SLOT.glb` (torso, shoulders, arms, legs, boots, helm, back), skinned to the same bone names. One file fits every body: a **shape key for
  each body, called by the body's name**, holds the places and normals there, in that body's own resting pose. Triangles, UV, weights and pictures are shared.
  The extra `body` on the node names the body the plain shape was built on. A helm for snouts is a second file, `helm_snout`.
- **Left out at times**: a node of its own with the extra `without`, a list: `["feet"]` for clawed feet, `["tail"]` for cloth behind (which bodies those are stands
  in `lacks` below), or another slot, `["boots"]`: not drawn while boots are worn, because it lies wholly under them.
- **A bone the body hasn't got** (fingers on a plain body) gives way to its parent, so gloves may use finger bones.
- **`SLOT.json`** beside it: `skin` (how many points the shared skin has; another number is refused), `hides` (runs of points the piece covers, `[first, count]`),
  `not_for` (bodies that can't wear it), `lacks` (for each body the words for `without`) and `mounts` (for each body, where wings and tails start over it). A triangle
  of skin goes when all three of its points are covered, on every level of detail. More runs, all optional: `hides_with` (more of them while other slots are worn too,
  `"arms"` or `"arms+torso"`), `hides_without_feet` (in place of `hides` on bodies whose `lacks` has `feet`), `shows` and `shows_with` (for a body, points to draw
  after all), `feet: true` (it covers both feet, whose points are each body's own). The rule is `GearNote.Covered` in `Core/Model.cs`; `Blender/gearfit` writes all of it.
  A closed helm also has `closes`: for each body `{"at": [x, y, z], "cells": base64}`, the middle of the skull and the sky round it in 64 x 32 cells, a bit each,
  set where the helm is shut. Head, hair, brows and lashes are not drawn there (`GearNote.Closed`, written by `Blender/gearfit/headroom.py`).
- **Points of the skin**: until a body is painted, a corner's number in the biggest mesh is its point; a tail or claws beside it have none and are never hidden. Once seams cut the skin, write the point of each corner as the attribute
  `_POINT` (Blender: a point attribute of that name, exporter option "Attributes" on), or hiding skin breaks.
- **Body sliders** (height, build, waist, shoulders, arms, legs, head) are seven signed bytes a character. They become three scale factors a bone, along the bone's own
  axes, once per character. A bone's scale moves its children's joints and is never handed on to them:
  child's joint = parent's scale x resting offset; skin matrix = posed bone x its own scale x inverse resting bone. Gear follows by its weights.

## Materials: glTF's own, plus a kind

| What | Where in glTF | Notes |
|---|---|---|
| Base colour | `baseColorTexture`, `baseColorFactor` | sRGB. Alpha only with `MASK` (leaves, hair) or for glass |
| Packed map | `metallicRoughnessTexture` | red occlusion, green roughness, blue metal, **alpha height** (white is high; no alpha means flat) |
| Facing | `normalTexture` | OpenGL kind, green is up |
| Glow | `emissiveTexture`, `emissiveFactor`, `KHR_materials_emissive_strength` | |
| Seen from both sides | `doubleSided` | only for real sheets: leaves, cloth |
| Cut out by its picture | `MASK` + `alphaCutoff` | leaves, hair. Costs a question for every pixel, so solid parts (bark, scalp) are a material of their own. Shadows have the same holes |
| **Kind** | extra `kind` | `stone` `metal` `wood` `cloth` `leather` `skin` `hair` `glass` `foliage` `felt` `ground` `water` `gem` `plain`. In Blender: a custom property on the material, exporter option "Custom Properties" on |
| Tiling surface | extra `surface` | name of a shared one such as `surfaces/ashlar_a`, laid by UV in metres. Then the GLB needs no pictures |
| Dye areas | extra `dye` | file name of a map whose red, green and blue say what each of three dyes colours. The dyes belong to the one who wears it (see Looks), not to the material |
| Baked light | extra `light` | file name of a picture laid by `TEXCOORD_1` (linear, HDR or PNG) |
| Own numbers and masks | extras `numbers` (up to 8) and `masks` (up to 2 file names) | for surfaces that work their colour out. Say what they mean in the shader that reads them |

No textures at all is fine: colours alone work. Pictures: PNG, sides 256 to 4096 in powers of two; ready DDS (BC5 or BC7, DX10 head, every
smaller size inside) is taken as it is; BC6H and 3D to come.
The bake packs the PNGs, makes the smaller sizes and loads only what the screen needs. Fewer, shared materials are better than many: a tiled stone
used by a thousand walls costs what one wall costs. "Make our engine look the best" owns the kinds and what each looks like.

### Looks

Up to 16 numbers for each body or thing that is placed, not for each material, so two hundred players can wear one armour in two hundred colours:
three dye colours with a shine each, a dirt colour and its amount. In a level: `"look": {"dyes": [[r,g,b,shine], ...], "dirt": [r,g,b,amount]}` on the item.
A dyed place keeps its painted light and dark: painted brightness divided by the area's usual brightness, times the new colour.

## Animations: GLB with clips

- One skeleton and any number of clips in a file; no mesh needed. The clip's name is what the game asks for: `run`, `sword_1`.
- Any frame rate; stored at 30 a second. The character stays on the spot: the game moves it.
- Extras on the clip: `loop` (otherwise clips named idle, walk, run or sprint loop), and `events`, a list like
  `[{"at": 0.32, "name": "hit"}, {"at": 0.1, "name": "step_L"}]`, in seconds. `metres`: the ground one loop of steps covers, so that feet stay planted at any speed.
- From Blender: put `loop`, `metres` and `events` on the action as custom properties and export with animation mode "Actions" and custom properties on; with
  "NLA tracks" they are lost.
- An animal is one GLB with its body, a skeleton of its own (one first bone, everything hangs from it; at most 48) and the clips `stand`, `walk`, `run`
  (also `trot`, `gallop`) and whatever else it does (`eat`, `fright`, `lie` with `lie_down` before and `get_up` after it). `Draw/People.cs` plays them: `Animal(packs, name)`, `Dress(i, model, size)`, `ShowAnimal(i, state)`.
- A race with its own way of moving: the same clip names in its own folder, `clips/people/dwarf/`. What is missing comes from `clips/people/`.

## Levels: `levels/NAME/NAME.level.json`

```json
{
  "format": "sapien.level", "version": 1, "name": "Vespergate", "square": 128,
  "items": [
    {"model": "city/tavern", "at": [120.5, 2.0, -310.0], "yaw": 90, "name": "The Pilgrim Inn"},
    {"model": "city/lamp_a", "at": [118.0, 2.0, -302.0], "yaw": 0, "scale": 1.1, "kind": "street"}
  ],
  "lamps": [{"at": [118.0, 6.1, -302.0], "colour": [1.0, 0.72, 0.42], "power": 6.0, "range": 8.0}],
  "places": [{"name": "Market Cross", "kind": "square", "at": [0, 2, 0], "radius": 25, "yaw": 0}],
  "look": {}
}
```

- `turn` (x, y, z, w) may stand in for `yaw`; `scale` is one number or three, negative to mirror. Optional on items: `name`, `kind`, `look`, `inside` (true for things seen
  only from indoors), `far` (metres beyond which it isn't drawn), `shadow` (false for none).
- `when` on an item, a lamp or a place, such as `"Library:2"`: it is there only while the place "Library" stands in its arrangement 2 (numbers from 1).
  Whoever knows no rules shows arrangement 1. `room` on the same three: the room it belongs to; a room's lamps go out together.
- `"solid": false` on an item: nothing collides with it, because its body is part of another item, such as the room it stands in.
- Lamp colours are linear; `power` is the brightness at one metre. `look` holds sky, sun and fog; the picture thread defines it.
- `places`: spawns, people, travel stops, quest spots, volumes. Rules, map and quests ask for names, never positions. `data` may hold anything more.
- Kinds of items that can change while people are inside, and so stay out of the still collision: `gate` (opens), `breaks`, `flame` (goes out with its room's lamps).
- The level is cut into squares of `square` metres and loaded round the camera. An item belongs to the square of its middle.
- **Tens of thousands of items and thousands of different models are fine.** Repeated small parts belong inside a model as linked copies, not in this list.

**Collision** comes from the models. A level may bring its own ready-made file instead, as the city does: `NAME.level.bytes`, defined in `World/`,
cut into the same squares, with the same name and place for each building. Every collision surface has a material name (`stone`, `wood`, `earth`, `metal`,
`water`, `cloth`, `glass`, `bone`); steps, bullet hits and echo read it.

## Sounds

WAV or OGG and one table of names, loudness and reach, defined in `Sound/`.
