# RS Rider's own models

Everything here is made from numbers by scripts, so it may live in git; nothing comes from the paid level except the characters of `locals.py`. Finished packs lie in `Content/models` and ship with the game.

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
- `locals.py`: the characters a player chooses from. It takes people of the level whose bodies fit the gear (`RIDERS`), moves them into our rider's pose and onto its joints, sorts their triangles into head, hair, beard, top, legs, hands and shoes, and writes `people/riders.json`, the list the character page shows. Gear is worn from `rider_m` or `rider_f`, whose joints they share. `python3 locals.py LEVEL_GLBS WORK/people [names]`, bake, then `Rider people OUT -who local_man -guises` for all of them in the saddle, in gear and in colours, and `Rider heads OUT -own DIR` for their portraits. This is the one script whose results come from the level.
- What a player may choose: `people/rider_m` and `rider_f` have `hair` and `hair_2` to `hair_5` (none is bald), the man `beard`. Materials named `hair` (brows, beard and what shows under a hat too), `skin`, `jersey` (also the stripes on shorts and socks) and `shorts` are painted in light grey; the colour is the material's own, so another one there is all it takes. Leave the beard out under `hood2` and `hood3` (its tip shows) and, to save work, under `helm2` and `helm3`; leave parts named `hair` out of hats for somebody bald. Twelve looks: [looks.jpg](looks.jpg).
- `bosses.py`, `monsters.py`: those on two legs, moved by `Game/Bosses.cs`. `creatures.py`: hound and dragons, with clips of their own; in `windup` the blow lands at 4.0 s.
- `prey.py`: the seven that are hunted (`hunt0` to `hunt6`; the eighth is the hellhound), with the clips stand, walk, run and caught. `View.Prey` leads them along the road; look with `Rider film OUT -level DIR -rich -job hunt1 -when hunt,caught`.
- `loot.py`: one model for each id of `Rules/Items.cs` that is not worn. A new item without one shows as a casket (`Game/Spoils.cs`).
- `look.py`, `peek.py`: pictures without the engine. Magenta there means a face seen from behind.
- In the engine: `Rider things OUT loot/coins,bike/bag2`, `Rider people OUT -level DIR -bikes | -gear | -bosses -only gate1,hellhound`, and in the real town `Rider film OUT -level DIR -when fight,loot -foe gate1 -rich -plain`.
- `trophies.py`, `looks_hats.py`, `looks_hats2.py`, `looks_capes.py`, `looks_bells.py`, `looks_flags.py`: every hat, cape, bell and flag to show off with. Names are the ids of `Rules/Items.cs`. A new one needs its shape there and a baked pack: the game shows whatever `hat_*` and `cape_*` lie in `gear` and `bell_*` and `flag_*` in `bike`. `Rider people OUT -level DIR -trophies [-only hat_cone,bell_duck]` shows them, `Rider film OUT -level DIR -looks hat_cone,cape_towel -when ride` in the town. When several scripts run at once, give each its own `RIDER_MODELS` folder, or they cut each other's pictures short.
- Gates, signposts and the stall in the level: `Content/world/placed.txt` (model, x, z, turn, size), stood up by `Game/Placed.cs`. Signposts stand beside forks where the ground is open and a rider coming from any side sees the board, at least 0.5 m off the ways anybody can steer to; `Rider routes` measures that and says WRONG when one is too near. `Rider spots OUT -level DIR -placed [-what 0,3]` photographs each from both sides: look before adding one, trees hide much.
