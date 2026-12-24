# The automatic ride

You pedal, the game does the rest. It begins at once with fourteen made-up riders on a way of some sixty kilometres through the whole land, and when that ends another one begins. In the code: `Bike/Pack` (the rules, which know nothing of the game), `Game/Automatic.cs` and `Game/RacePack.cs` (the ride in the game).

**Nobody has ridden it on a real trainer yet.** Everything below was only simulated: made-up riders on a make-believe trainer (`Rider auto`), riders on paper (`Rider pack`) and the tests in `Tests/Bike`. How it feels, whether the asked watts are pleasant to follow and how a real trainer's delay plays along is unknown.

## What it does and what it doesn't

- It finds the way, turns, picks the line through a bend, brakes before it, and finds the calmest place in the group that can be reached.
- It never pedals. Nothing is added to your watts, and no rider is moved to flatter you: the others live by the same rules, only their watts come from the computer.
- Push about what is asked and you stay on your wheel. Clearly more (a tenth over it, for more than a second) and you are brought out and past. Clearly less and you slip back.
- It works by bike only. Getting off lets the group go.
- Its routes give no best times and no medals. Its distance and speed are held only against other group rides, see the end.

## Draft

The wind you still have to push is worked out ten times a second from everybody within 45 metres ahead: how far, how far to the side, how many, with a little for those right behind. In a side wind the shelter lies to the lee side. One rider of 75 kg on a 9 kg bike, on the flat, straight behind others at the distance kept here (35 cm between the wheels, and 3.5 cm more for every metre a second):

| Ahead of you | Wind left | 30 km/h | 40 km/h |
|---|---|---|---|
| nobody | 100% | 154 W | 331 W |
| 1 | 63% | 109 W | 225 W |
| 2 | 52% | 95 W | 192 W |
| 3 | 47% | 89 W | 180 W |
| 8 | 45% | 86 W | 172 W |
| middle of 121, tightly packed | 5% | 38 W | 56 W |

There are only fourteen others, so nobody here gets to the last line. In the Steady group on a flat, open road a simulated rider had 39% of the wind on average. On the game's own roads, with hills, bends and gaps, it is more; the box beside the road shows it at every moment.

## Pace

You choose how hard the group rides, and can change it at any time; everybody stays where they are, only the legs change. The numbers are shares of your own hour power, for a place inside the group (reckoned with 62% of the wind):

| Group | Flat | A hill of 4% and more | |
|---|---|---|---|
| Easy | 60% | 68% | waits for you |
| Steady | 74% | 84% | waits for you |
| Hard | 86% | 96% | waits for you |
| Race | 88% | 102% | attacks, and nobody waits |

Down a slope of more than 1.5% it is a fifth less, and the first minute is a tenth easier in all but Easy. The bar shows what holds your place, smoothed over four seconds; a tenth to either side of it (12 W at least) changes nothing.

## Bends and brakes

Nobody on a trainer can brake, so the software does. A careful rider's limits are used, not the tyres': 4.4 m/s² sideways, about 24 degrees of lean, and 3 m/s² for the brakes, both on dry paving. Of that is left on cobbles 85%, wood 80%, dirt 75%, gravel and grass 60%, sand and mud 40%, snow 30%, and in the rain about a third less again. The line runs from the outside to the inside and out again, within the road's width.

**In the game's world bends count as four times as wide as they are drawn** (`PackRoad.Wider`), so they are ridden at up to twice the speed that the picture would allow. The map is small, with a corner every sixty metres; taken as drawn, a rider at 200 W would lose two fifths of their work in the brakes. That is a choice for the ride's sake and not real cornering.

What you pedal into the brakes is kept for some seconds and given back: up to twelve seconds of your hour power, let out as soon as there is room, most of it within a few seconds. The speed that the brakes take away otherwise is gone, as on the road. The tests add it up minute by minute: work, height, air, rolling, speed and brakes agree to 1%.

Braking begins as early as the slope asks for. Out of 700 m at 10% into a drawn half circle of 8 m radius a rider comes round at no more than any line there allows: about 24 km/h dry, 19 wet, 18 on gravel, after 70 to 80 km/h on the way down (`Bunch.Nobody_goes_round_a_hairpin...`).

## How the group waits

Not in a race. As soon as a gap opens behind the last of them they all ride up to 2 km/h slower. Once you are more than 4 m behind, the group also eases by what you have pushed over the last minute or so, down to 35% of its effort; from 8 m on it eases further, and the last rider drops back to fetch you. If you push away in front, they follow at your effort, up to 80% harder than they meant to. You are never asked for more than the level's hill effort and 6% of your hour power, so an easy ride stays easy. Stop for more than six seconds and they stand around you, in front and behind, until you go on. If more than 220 m lie between you and the group, it comes up from behind you again. These last two hold in a race as well.

## The same for everybody

Everybody is worked out live in steps of a tenth of a second. Told the same watts in the same steps, a group rides the same ride to the last bit, however many pictures a second the computer draws; the tests compare every step of ten minutes. One difference remains: in the game your own bike is moved picture by picture, so it isn't the same to the last bit there. Alone that is a metre in four kilometres. In a group it can decide which wheel you get, and came to 22 m in four kilometres, no more than one or two watts more or less do.

A step for 100 riders took about 0.2 ms on a shared cloud computer. By that number alone one core could carry some 45,000 riders in groups of 100. That is only the reckoning, without network or anything else, and no server for it exists.

## What is measured and what is judgement

Measured and published, and checked by the tests:

- The formula itself: weight, slope, rolling and air, as in ["Validation of a mathematical model for road cycling power"](https://scilit.com/publications/4d91ee7a424ea6330a325a7e9e4ff0f5) (1998: calculated and measured watts correlate with R² = 0.97).
- Riders in a line: ["Aerodynamic drag in cycling team time trials"](https://researchportal.hw.ac.uk/en/publications/aerodynamic-drag-in-cycling-team-time-trials/) (2018, two to nine riders, 5 cm to 5 m apart; seven to nine together have about half the drag) and ["Aerodynamic drag interactions between cyclists in a team pursuit"](https://researchprofiles.canberra.edu.au/en/publications/aerodynamic-drag-interactions-between-cyclists-in-a-team-pursuit/) (2015, wind tunnel: 5, 45, 55 and 57% less drag in places one to four; ours at a wider gap are 37, 48 and 53% behind one, two and three).
- A large bunch: ["Aerodynamic drag in cycling pelotons"](https://research.tue.nl/nl/publications/aerodynamic-drag-in-cycling-pelotons-new-insights-by-cfd-simulati/) (2018, 121 riders; 5 to 10% of the drag is left in the middle and rear).

Not used to make the rules, only to look at them from another side: ["Energy expenditure during bicycling"](https://scilit.com/publications/468567fc240b05f0edfd3a9ea20f10dd) (1990) measured oxygen on the road. Behind one rider it was 18 ± 11% less at 32 km/h and 27 ± 8% at 40, at the back of eight at 40 km/h 39 ± 6%. Our watts are 29% (at 30 km/h), 32% and 48% less. So we lie at the upper edge or above it: oxygen isn't watts, and real riders don't sit as neatly as numbers do.

Judgement, nobody has published it: how much grip is left on each ground and in the rain, the careful rider's limits for bends and brakes, what loose ground costs, that somebody a little to the side shelters as much as we say, that 45% of the weather's wind reaches a rider between walls and hedges, how hard each group rides, and everything about when it waits. The drag area of a rider (0.34 m² on the hoods at 75 kg) is a usual value and not yours.

The adventure goes on by itself in this ride too: see "The adventure goes on by itself" in `OUTINGS.md`.

## The rules and their history

`Physics.History` in `Bike/Pack/Physics.cs` has a line for every set of rules, and the options show the last three.

1. 22 December 2026: weight, slope, rolling and air. Behind one wheel a third of the wind is saved, in a group a little more.
2. 24 December 2026: alone the same as before. In company the wind depends on who is ahead, how close and how many. Side wind moves the shelter over. Bends have a speed limit.

Every outing keeps the number it was ridden under (`Outing.Physics`; without one it is 1), and its page says, for example, "With a group: 31% less wind. Riding rules 2". An outing without a group stays under 1: riding alone gives the same speeds under both.

To change them: change the number in `Physics`, `Air`, `Lane` or `Bunch`, add a line to `History` that says in plain words what is different, and run `Tests/Bike`. A test that holds the rules to a published number is only changed for a better source. Old rides are never worked out again.

A ride of which at least a tenth was in a group counts as a group ride: "farthest" and "faster than usual" compare it only with others of its kind. Watts are compared with all rides, because a watt is a watt anywhere. Weeks, totals, climbing and time add up everything.
