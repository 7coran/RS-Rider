# Ride files and worlds

## Ride file

Save ride file and Load ride file use one JSON file per world. Distances are metres, `x` is east, `z` is south.

```json
{
  "trails": [{ "name": "Evening loop", "loop": true, "points": [[0, 0], [0, -200], [150, -300]] }],
  "triggers": [
    { "name": "Climb", "area": { "x": 0, "z": -120, "radius": 40 }, "do": [{ "resistance": 0.04 }] },
    { "name": "Sprint start", "area": { "box": [140, -310, 160, -290] }, "do": [{ "timer": "start" }, { "message": "Go!" }] },
    { "name": "Leaving town", "area": { "x": 0, "z": 0, "radius": 60 }, "on": "leave", "once": true, "do": [{ "checkpoint": true }] }
  ]
}
```

- `on`: `enter` (default) or `leave`. `once`: fires one time per ride. `every`: seconds before it can fire again (default 5).
- `resistance`: extra slope, 0.04 is 4%. Lasts until you leave the area, or for `seconds` if given.
- `timer`: `start`, `lap` or `stop`. `checkpoint`: saved with the ride. `message`: text. `tone`: a beep in hertz.
- `sound`: the name of a sound you added in the menu. It is stored inside the ride file.

## Plugging in a world

A world is one object. `general/layer/field.js` is a complete small example.

| Part | Needed | What it does |
|---|---|---|
| `name`, `start: { x, z, heading }` | yes | Heading in radians, 0 is towards -z, clockwise |
| `setCamera({ x, y, z, lookX, lookY, lookZ, fov })` | yes | Called every frame |
| `render(ride, dt, time)`, `resize(width, height)` | yes | Draw the world |
| `heightAt(x, z)` | no | Ground height. Gives real hills and trainer resistance |
| `collide(x, z, newX, newZ)` | no | `false` blocks, `[x, z]` moves him aside, `null` lets him through |
| `map(size)`, `bounds` | no | A square canvas for the small map, and half its width in metres |
| `pack` | no | Trails and triggers to start with |

Add it to `WORLDS` in `general/layer/app.js` and to the list in `general/layer/app.html`, then build again.
Rides, trails and triggers are kept in that browser on that PC, so save a ride file as a backup.
