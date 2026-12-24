# Two kinds of adventure

The first page has two knobs under "Adventure", and the game remembers the one of last time (`Wants.Roams`).

**Free-roam** (`Game/Roam.cs`) starts at once and wants nothing. `Play.Aims` sets no goal while `Play.Roaming`, so nothing stands on the sign, on the road or on the map but what the rider clicked. Quests, work, foes and people answer whoever stops at them, and everything counts and pays as always. With auto-travel or by keyboard the way is the one of "Just ride" (`Wander`), over the real ground. What is picked from "What next?" is led to its end, and then the sign is empty again.

**One press drops a goal**: O, "Drop this goal" under the sign, or "Free-roam" in "What next?". Pressed again, O leads to the next goal.

`Rider roam [-foot]` plays all of it, `Rider film-roam OUT -grey` takes the pictures.
