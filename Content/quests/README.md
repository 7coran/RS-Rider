# Writing a quest

One text file a quest. The file's name is its id: saves keep it, so never rename one. Read `five_a_day.quest` first, then this.

```
# a comment
name Bad Soup                      what riders see
kind job                           story, city (when left out) or job
giver Harlow                       one word, and a talk spot in the world file
tier 1                             0 to 7: how much its lessons are worth, and which open quest is offered first
seals 1                            bosses that must be down already (total, needs, after and seals can all be left out)
total 650                          total level needed: what spreads the later quests over the hours between two seals (leave 10 to 20 between two of them)
needs Defence 10                   a level; one line for each
after five_a_day                   ids that must be finished
teaches Cooking 14                 minutes of riding, at the tier's level
gives food1 8                      goes to the bank
wear Wheels 1                      gear: slot, tier, style, "prize"

talk Harlow Ask Dr Harlow about the soup
  Harlow: It moved.
  ? Eat it. -> soup_eaten
    Harlow: Brave. Not clever.
  ? Kill it. -> soup_killed
    Harlow: Use a fork.
  + raw0 10

hold Cooking 60 Cook the soup until it stops
  You: It's humming.
```

Steps: `talk who`, `kill foe n`, `bring item n`, `make item n`, `hold Skill seconds`, `climb any metres`, `chase hunter 1`, `ride place` (a node of the world or the id of a named route, which has to be ridden to its end), then the short goal.
At the chessboard: `solve kind n` (puzzles; the kinds are `ChessDeeds.Kinds`, or `any`) and `beat player n` (whole games; the ids are in `Rules/Chess/Players.cs`, or `any`).
`along route_id` on a line of its own before a step: the way there leads over that named route, and the step is offered on it as a detour. Whoever rides the route and misses it is led there straight away.
`+ item n` puts things in the bag when that step is done. Item and foe names: `Rules/Items.cs`, `Rules/Foes.cs`.

The notes on the right are only for this page: a file has none, they would be read as names.

## When lines are spoken

- `talk` and `bring`: on meeting them, when the step is done.
- All others: when the step begins, as a word on the way. The rider hasn't done it yet, so a result belongs in the next talk.
- Two choices, short, only on `talk` and `bring`: left is the first, right the last. Nobody has to choose, after ten seconds the first is taken. The mark behind the arrow is remembered for ever.

## Lines that know the rider

```
  [gap 2] Clerk: It's been {gap} days.
  [!gap 2] Clerk: You were only gone a night.
  [cat_locked, late] Gertrude: He's hired a ladder. At this hour!
```

- In front, in brackets, when a line is said: a number that must be reached (`gap 2`), a choice once made, `done quest_id`, `foot`, `wheels`, `late` (22 to 5), `early` (5 to 8). `!` turns one round, a comma means both.
- In braces, what is filled in: `km climbed hours kills rats quests seals combat total coins`, from the log of rides `rides gap away longest shortest last today` (days since the ride before, longest absence in days, the rest in minutes), `pause` (seconds of standing still just now), and the words `name day lastday clock`. All but the words can be conditions. A name before the colon can have braces too.
- It all comes from the save on this computer (`Rules/Hearsay.cs`). Numbers of 1 read badly ("1 days"): ask for 2.
- Coming back after a long time must be met with a joke on the city, never with blame. Stopping is always allowed: that is what the story is about.
- `Content/lines/passers.txt` is what people call out to whoever rides past, written the same way.

## What makes it finishable

- The first step is `talk` with the giver. `bring` always goes to the giver.
- Every name needs one `talk` spot in `Content/world/*.world.json`, spelled the same.
- Quests before the first seal may only use what the small map has too: rat, imp, thug, guard, dark_wizard, skeleton, bear; no Runecraft or Crafting. Later ones may use all of `gielinor.world.json` and `gielinor.spots`.
- Between two seals a rider spends hours on better gear. Jobs for those stretches open one after the other by `needs Mining` or `needs Smithing`; `Rider try -world gielinor -on -minutes 3000` shows when each comes (try `-seed 1` to `3`), and with `-levels` every skill once an hour. From hour 25 to the end nobody waits more than about two hours.
- `needs Defence`, not Strength: it grows with all three ways of fighting. A fighter of 7 has about 4, of 14 about 9, of 22 about 16, of 30 about 23.
- Never ask for one kind of ore or log: the mine and the trees always give the best the rider can get. Use `hold`.
- Meat comes in the foe's tier or the rider's Cooking tier, the lower one: `raw2` needs `needs Cooking 20` and a foe of 20 to 29. Bones: small below level 30, big to 45, dragon from 46.
- Hand out what a `hold` burns, for each minute: 10 raw, 12 ore, 17 bones, 12 essence or 9 hides. A bag without a better frame holds 30 kg: ore weighs 1.5.
- Never ask for a relic: banks sell them.
- `solve` and `beat` can be done anywhere and at any time, also by whoever only wants to ride. Nothing leads to them: the sign goes on with the next quest that has a place, and a trip that comes to such a step moves on. The board opens from the quest panel, from "What next?" and with X.
- So a quest with such a step has nothing else in it but talks: never ask for legs and the board at once. No other quest comes `after` one of these, and none `needs` more than being offered, or whoever doesn't play would be shut out. Not two such steps in a row that one win or one puzzle would both end.
- Somebody already beaten (`chess beat ID` in the counts) doesn't have to be beaten again.

## The voice

- Every line is also said aloud. A line that was changed is only read until it has been recorded again: `tools/voices/README.md`, "After changing the words of a quest".
- Start from something a player of Varrock and the Wilderness knows, then leave. No names, plots or lines of real quests.
- Adult, dry, fast. Swearing is salt. The joke is on vanity, power, greed and the player, never on what somebody is. No real people. Nothing sexual near children, no sexual violence.
- Two to five lines a step, most under 14 words, none over 24: it is read at 90 rpm. Whatever a rider must know stands in the short goal.
- Look for a number, a weekday or a name before using it for a laugh: nine, Tuesday and Harald are worn out.
- One idea a quest, taken further each step, and the last line is the best one. If a line only explains, cut it.
- Things that come back: Brag (where rides are shown off), the group chat, rat, the queue for prayers, Charlie's bench, the Landlady.

## The story

In play order: mid_sneeze, higher_power, five_minutes (seal 1), in_case_of_rider (2), nearly_you (3), better_as_a_symbol (4), never_locked (5), played_by_man (6), one_more_thing (7), into_the_wind, number_one (8), shut_the_door. What must stay true in every quest:

- When the rider stops, everybody stops. They don't wait and don't feel it: for them it is no time at all. Food, weather, water and pigeons go on.
- Colin sits upstairs by the west wall on a bike that is nailed down and says he pedals the rider. He has always known better. The door was never locked. The voice that shouts "dinner" is a parrot.
- The clerk of the complaints window is Jean, who left him. Nobody may say so before number_one; complaint number one is hers.
- Man is one of fourteen with the same face. He becomes the understudy, learns to go on while the rider is away, has one Wednesday, and gives it back. Later he is Gary, after Gertrude's cat.
- There was a rider before this one, who finished everything and one day didn't come. That is what they are all afraid of.
- The cook made up the Duke and breeds the rats (timothy, wages and severance know).
- The Headwind is four hundred people breathing out. When it is beaten they stop being afraid, and from then on they dream while the rider is away.

## The chess quests

Two branches beside the city's life, each a job, so that whoever is stuck at one person still has the puzzles: one_move_ahead, brass_medal, then inside_the_box, two_hearts, other_direction, long_term_duck (people to beat) and long_walk, the_next_one, missing_middle (puzzles only). `again` needs both.

- Everybody once lost something to the duck: Aris whole lives (she sees one move and makes up the rest), Charlie his endings, Romeo his modesty, Gunthor the word "backwards", the bank one coin, Lawrence his last drink, Reldo the middle. The chicken got a draw by eating her king.
- The duck never wanted any of it. It wants somebody to come back for another game. Nobody may say so before `again`.
- The arc begins with "It's bad" and ends with "It's not bad".

## Try it

`dotnet run -c Release --project Tests/Rules` reads all quests and does every step on paper. It doesn't know the map: look for the spots yourself, then ride it with `dotnet run -c Release -- ride`.
