# Two kinds of adventure

The first page has two knobs under "Adventure", and the game remembers the one of last time (`Wants.Roams`).

**Free-roam** (`Game/Roam.cs`) starts at once and wants nothing. `Play.Aims` sets no goal while `Play.Roaming`, so nothing stands on the sign, on the road or on the map but what the rider clicked. Quests, work, foes and people answer whoever stops at them, and everything counts and pays as always. With auto-travel or by keyboard the way is the one of "Just ride" (`Wander`), over the real ground. What is picked from "What next?" is led to its end, and then the sign is empty again.

**One press drops a goal**: O, "Drop this goal" under the sign, or "Free-roam" in "What next?". Pressed again, O leads to the next goal.

`Rider roam [-foot]` plays all of it, `Rider film-roam OUT -grey` takes the pictures.

**Preset adventures** (`Game/Presets.cs`) are three, made anew for the rider from what "What next?" would offer: about 15, 40 and 90 minutes. The best thing comes first (and says why on the page), then as much of the rest as fits, the fights towards the end, the bank last. `Play.Takes1` guesses the minutes for somebody in no hurry; the made-up riders, who never read or miss a corner, need half to nine tenths of it. The door "Adventure" and pedalling begin the first of them, or go on with the one under way.

A trip with a `Title` rides them (`Trip.Errand`), by hand and for full pay. The sign says which stop of how many it is. Something else picked meanwhile only comes before it, and shutting the game keeps it. At the end a card (`OldScreen.Ended.cs`) says how long, how far, what was done, earned and learnt, with "What next?" and "Free-roam" under it.

`Rider presets [-foot] [-tell]` rides all of them for four kinds of riders and compares the minutes.
