# RS Rider's own models

Everything here is made from numbers by scripts, so it may live in git; nothing comes from the paid level. Finished packs lie in `Content/models` and ship with the game.

    pip install bpy numpy pillow scipy scikit-image
    export MH=.../mpfb2/                                      # MakeHuman's open data, for anything with a human body: see person.py
    python3 tools/models/bike.py WORK                         # writes WORK/bike/*/*.glb
    Engine/bin/Release/net10.0/Sapien bake WORK Content/models   # build Engine first: dotnet build Engine -c Release
    Rider people OUT -level DIR -bikes                        # pictures of the bike in all eight tiers

- `kit.py`: shapes (swept tubes, turned pieces, plates, stones). It works out what is round, how dark corners are and which edges are rubbed light. `Shape.behind()` lists pieces that would be drawn inside out: run it on every new model.
- `paint.py`: the painted materials and the metals of the eight tiers. A material called `tier` or `tier_trim` gets the metal of whatever tier is worn (`Game/Things.cs`).
- `bike.py`: the bike. Its points are those of `Game/Bicycle.cs`; change both together.
- `Game/Things.cs` shows any of these models anywhere, with coarser levels by distance: `Things.Of(scene).Get("bike/frame_1")`, `Place(...)`, `Put(...)`.
- `things.py`: rocks, trees, fires, chests, gates and signs, new and used up. `bags.py`: the bike's bags in three sizes, chosen by what the bag can hold (`Bicycle.Holds`).
- `person.py`, `rider.py`: bodies on the engine's 21 named bones, in pieces a slot. `gear.py`: what goes into those slots, three shapes a way of fighting in the colours of eight tiers (`Game/Dresser.cs`).
- What a player may choose: `people/rider_m` and `rider_f` have `hair` and `hair_2` to `hair_5` (none is bald), the man `beard`. Materials named `hair` (brows, beard and what shows under a hat too), `skin`, `jersey` (also the stripes on shorts and socks) and `shorts` are painted in light grey; the colour is the material's own, so another one there is all it takes. Leave the beard out under `hood2` and `hood3` (its tip shows) and, to save work, under `helm2` and `helm3`; leave parts named `hair` out of hats for somebody bald. Twelve looks: [looks.jpg](looks.jpg).
- `bosses.py`, `monsters.py`: those on two legs, moved by `Game/Bosses.cs`. `creatures.py`: hound and dragons, with clips of their own; in `windup` the blow lands at 4.0 s.
- `loot.py`: one model for each id of `Rules/Items.cs` that is not worn. A new item without one shows as a casket (`Game/Spoils.cs`).
- `look.py`, `peek.py`: pictures without the engine. Magenta there means a face seen from behind.
- In the engine: `Rider things OUT loot/coins,bike/bag2`, `Rider people OUT -level DIR -bikes | -gear | -bosses -only gate1,hellhound`, and in the real town `Rider film OUT -level DIR -when fight,loot -foe gate1 -rich -plain`.
- `trophies.py`: what the eight bosses leave to show off with. A new hat or cape needs its shape there and its name in `Outfit.Trophies`, a bell or flag in `Bicycle.Trophies`; `Rider people OUT -level DIR -trophies` shows them.
