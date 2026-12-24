# Outings of two hours

Five long rides that last about two hours for anybody. Two hours is what stands first behind both doors of the first page and in the automatic ride; shorter things stay one press away, and the outing that was chosen last is the one that stands there.

| Outing | What it is |
|---|---|
| The Long Steady | Wide roads at one even effort, from first light to dusk |
| Up, Down and Up Again | Climbs with easy stretches between them |
| The Grand Tour | Every sight in and around the city |
| The Pack Day | On a bike with fourteen others, sprints on the way and one at the end |
| Through the Night | From dusk to dawn, with rain and wind |

## How it works

- **Written as chapters** in `Content/world/gielinor.routes` (the format stands there, above the first one): eight stretches each, with roads, an hour and weather of their own. The hours belong to the ride, not to the clock on the wall.
- **As far as the legs make it.** The way is laid for the rider's own watts and weight, on a bike, jogging or walking, and looked at again every two minutes. Whoever is faster or slower than thought gets a longer or shorter way ahead; the stretch being ridden stays as it is unless it is far off. Made-up riders of all kinds came home after 119 to 124 minutes.
- **No laps.** The land has little more than four kilometres of road, so everything is ridden more than once. The way goes by the roads that have rested longest, and looks into a dead end only once.
- **Left anywhere, it waits**, each outing for itself, for as many days as it takes, and also for somebody who has changed from the bike to their feet. A short route in between takes nothing away.
- **No medals and no best times**, because it is never the same length twice. The tasks on the way are extra pay for whoever likes them.
- In the automatic ride the others come along. When the outing is over they ride on.

## The adventure goes on by itself

On an outing, and in the automatic ride, the game moves forward while somebody only rides, jogs or walks. No button is needed.

- **What happens.** Quests are taken, followed and finished, people talk on the way, foes are fought, ore, wood, fish and herbs come in and are made into something, bags are emptied into the bank, better gear is put on. It follows the same goal that stands on the sign for everybody else. A small box on the left, "Meanwhile", says what goes on.
- **By your effort.** Everything runs at the pace of the legs: harder pedalling fights and works faster, somebody who stops gets nothing. Fights can be lost. Whoever has won twice is left alone for a while and other quests come first.
- **Taking over.** OK takes what goes on into your own hands. That pays full; what goes on by itself pays 85%. Over two hours that comes close to playing by hand, because the way to things costs no time (`Rider meanwhile` measures it).
- **Questions.** In the adventure a question stays open for a few seconds and then gets the first answer. The journal shows what was said at each step, with a button that changes it.
- **Nothing is lost by it.** Nobody is robbed in the Wilderness and no hunters come after somebody who only rides.
- **At the end** the card says what moved forward: quests, levels, foes, work, gear, coins.
- **Off** in the options, page Game, "Outings". Riding still teaches then, as in Just ride.

Code: `Rules/Aside.cs` (fights and work that go on beside the ride), `Game/Meanwhile.cs` (what is done next), `Game/Old/OldScreen.Meanwhile.cs` (the screens).

## Trying it

`Rider outings -world gielinor` has six kinds of made-up people ride all of them, leaves some half way, shuts the game and goes on; `-paper` only looks at the ways, `-quick` rides a third of it. 

`Rider meanwhile -world gielinor` has made-up people of three levels ride two hours without pressing anything, and others play the same two hours by hand; `-tell` lists what went on when. Pictures: `Rider film-outing OUT -grey -world Content/world/gielinor.world.json`.

Nobody real has ridden one yet.
