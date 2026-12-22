# Events anybody can join

- `EventPlan`: a place, a radius and stages. `EventClock.Pick` chooses where the next one starts: near people, never beside another, and a
  place rests 45 minutes.
- `OpenEvent.Helped` is told of every deed: damage and healing from `IFightWatcher`, things brought, people freed. `toGoal` is what moves
  the stage. Set `DamageScale` from the creatures' level.
- `OpenEvent.Step` once a tick; when it ends, `Paid` gives everybody's medal once. A medal depends only on what you did, never on others.
- Keep its creatures inside `Radius`: that is what keeps towns quiet.

What spawns, the texts and what a medal is worth: `Server/Net/EventGround.cs`. Whole events with scripted people at every square of a level:
`Tests/RuleRuns -- LEVEL events`.

## The giant

`Server/Net/Giant.cs`, on or off with the rule `Giants`. A plan with `Giant = true` has a shell stage (`GoalKind.Unshell`) and a heart stage in turn,
three of each. The shell has three jobs of the same size (hold chains, break bells, bring embers); one job never fills another's share, so spreading
out is what helps. No job asks for a class, and one person can do them one after the other. A heart stage has `Again`: when its time runs out the
shell closes and the wounds stay. It hits the ground after more than a second's warning, and its wave is jumped.
Fights with 1, 3, 12 and 40 scripted people: `Tests/RuleRuns`, at every square with room: `-- LEVEL events giants`.

## Rocks with ore

`Rules/Loot/Ore.cs` has the numbers, `Server/Net/OreField.cs` the rocks. Six strikes break a rock; only those that meet the moving flaw count, and
the weapon's damage does not. Everybody works a rock for themselves and it rests three hours for them (kept by the running server, not saved).
Where they lie: `Tests/RuleRuns -- LEVEL ore`.

## The thief

A stage with `GoalKind.Chase`, on or off with the rule `Thieves`: one creature that never strikes and runs (`Server/Net/Thief.cs`) along the city's ways
(`City/Ways.cs`), away from whoever is near, up on the roofs' boardwalks when it can. The event's middle goes along with it. Faster than somebody who only
sprints for a moment, slower than somebody who keeps their speed; with nobody near it walks. Needs `NAME.life.bytes` beside the level.
Whole chases: `Tests/RuleRuns -- LEVEL events thieves`.

## Fires, the ribbon, the barge

`Server/Net/Together.cs`, each on or off with its rule (`Fires`, `Ribbon`, `Convoy`).

- **Fires** (`GoalKind.Fires`): each burns ten seconds after somebody left it, and only the seconds in which all burn count. One or two people have more
  fires than hands and must run; from three on somebody is free to fight.
- **Ribbon**: whoever touches the holder has it, two seconds after they got it at the earliest. Slower than 4.5 m/s for three seconds and it slips away.
  Only seconds at a run count; those close behind are paid too. `EventPlan.Least` = 2: it never comes for one person alone.
- **Barge** (`GoalKind.Convoy`): goes along `EventPlan.Route` while somebody is within 40 m; raiders within 30 m slow it. `EventGround.Convoys` takes the ways of
  the city's boats and keeps only stretches with a bank that can be followed; raiders only come where somebody who goes along can get to.

A plan names its rule in `EventPlan.Rule`. Whole ones: `Tests/RuleRuns -- LEVEL events fires|ribbon|convoy`; in the game `-event-here -event-kind Fires`.

## Lamps on the roofs

`Lamps` in `Errand.cs`, the rule `Lamps`. Sixty spots in `Lamps/Vespergate.txt`, saved with a character as one bit each: a lamp's number is its line, so
change a line when the city changes, never take one out. `Tests/RuleRuns -- LEVEL lamps` says which stand on nothing any more; `-- LEVEL roofs OUT.txt`
finds new ones and climbs each with the game's movement and no switchable rule.

## Parcels

`Errand` has the rules, the rule `Courier`. Eighteen posts, three parcels at each: a letter (time), glass (blows and hard landings), pies (speed). The
three ask for different ways to run, and choosing is standing at one and pressing E. E beside somebody hands it on: more time, and everybody who
carried it is paid in full. Scripted couriers: `Tests/RuleRuns -- LEVEL errands`.

## Torn notes

`Trail.cs` and `Server/Net/Trails.cs`, the rule `Trails`. Twelve trails written by hand in `Trails/Vespergate.txt`: a title, where the first note lies,
and four riddles with their answers. A riddle never names its place (a test checks it), and the player is only told cold, cool, warm or hot. Trails are
saved with characters by number: add new ones at the end, never take one out. A trail with a place the level no longer has is left out by itself.
Whoever is in the same party and near when a first note is read comes along; whoever is on the same riddle and near when a note is found has found it too.
From a lit lamp on a roof the nearest first note is shown. Where every note lies and how far it is to the next: `Tests/RuleRuns -- LEVEL trails`.

## The hot box

`Server/Net/HotBox.cs`, a stage with `GoalKind.Haul`, the rule `HotBox`. Hands are too hot after seven seconds and cool again meanwhile; E throws it to
whoever one looks at if their hands are cool, else nine metres ahead. It has come as far as the point of `EventPlan.Route` it is nearest to, so shortcuts
over roofs and down walls count; only its end wins. `EventGround.Hauls` goes from each square to the nearest one that is 200 to 420 m away.
Whole ones: `Tests/RuleRuns -- LEVEL events hotbox`; in the game `-event-here -event-kind Haul`.

## Strongboxes

`Server/Net/Strongbox.cs`, the rule `Strongbox`. Not an event that comes by itself: a box stands at up to ten squares, and whoever presses E at it begins
the run for everybody near. It does not burn; a blow knocks it out of the hands, and raiders wait where it will come by, so running alone does not do.
At its end the door takes a while to open and has to be held. With the rule `Terms` there are three to choose from: plain, hunted (twice the raiders) and
fragile (broken at its third fall), the harder two paid 1.6 times. One a quarter of an hour, for the place and for the person. `EventGround.Stand` keeps
the boxes 4.5 m from everything else E takes: hand it any new thing of that kind. Whole ones: `Tests/RuleRuns -- LEVEL events strongbox`; in the game `-strongbox`.

## Shooting runs

`Gallery.cs` and `Server/Net/Galleries.cs`, the rule `Gallery`. Twelve runs in `Galleries/Vespergate.txt`: a clock, a way through the city and targets high
on the walls. A missed target costs 3 s, a saint hit 5 s, the middle of a target gives 1 s back. Medals are saved with characters by number: add new runs at the
end, never take one out. Best times are kept by the running server only. `Tests/RuleRuns -- LEVEL galleries [FILE]` runs all of them with three scripted
kinds of players; `-- LEVEL lay OUT.txt` looks for new ones. In the game: `-shooting-run`.
