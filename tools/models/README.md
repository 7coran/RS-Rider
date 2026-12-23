# RS Rider's own models

Everything here is made from numbers by scripts, so it may live in git; nothing comes from the paid level. Finished packs lie in `Content/models` and ship with the game.

    pip install bpy numpy pillow
    python3 tools/models/bike.py WORK                         # writes WORK/bike/*/*.glb
    Engine/bin/Release/net10.0/Sapien bake WORK Content/models   # build Engine first: dotnet build Engine -c Release
    Rider people OUT -level DIR -bikes                        # pictures of the bike in all eight tiers

- `kit.py`: shapes (swept tubes, turned pieces, plates, stones). It works out what is round, how dark corners are and which edges are rubbed light. `Shape.behind()` lists pieces that would be drawn inside out: run it on every new model.
- `paint.py`: the painted materials and the metals of the eight tiers. A material called `tier` or `tier_trim` gets the metal of whatever tier is worn (`Game/Things.cs`).
- `bike.py`: the bike. Its points are those of `Game/Bicycle.cs`; change both together.
- `Game/Things.cs` shows any of these models anywhere, with coarser levels by distance: `Things.Of(scene).Get("bike/frame_1")`, `Place(...)`, `Put(...)`.
