# Writing a quest

One text file a quest. The file's name is its id: saves keep it, so never rename one. Read `five_a_day.quest` first, then this.

```
# a comment
name Bad Soup                      what riders see
giver Harlow                       one word, and a talk spot in the world file
tier 1                             0 to 7: how much its lessons are worth, and which open quest is offered first
seals 1                            bosses that must be down already (needs, after and seals can all be left out)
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

Steps: `talk who`, `kill foe n`, `bring item n`, `make item n`, `hold Skill seconds`, `climb any metres`, `chase hunter 1`, then the short goal. `ride` is read, but nothing in the game tells it yet: don't use it.
`+ item n` puts things in the bag when that step is done. Item and foe names: `Rules/Items.cs`, `Rules/Foes.cs`.

The notes on the right are only for this page: a file has none, they would be read as names.

## When lines are spoken

- `talk` and `bring`: on meeting them, when the step is done.
- All others: when the step begins, as a word on the way. The rider hasn't done it yet, so a result belongs in the next talk.
- Always two choices, short, only on `talk` and `bring`: left is the first, right the last, and a third can't be picked. Nobody has to choose, after ten seconds the first is taken. Lines can't ask for a mark yet: refer back so that it works either way.

## What makes it finishable

- The first step is `talk` with the giver. `bring` always goes to the giver.
- Every name needs one `talk` spot in `Content/world/*.world.json`, spelled the same.
- Quests without seals or with one may only use what the small map has: rat, imp, thug, guard, dark_wizard, gate1, skeleton, bear; no Runecraft or Crafting.
- `needs Defence`, not Strength: it grows with all three ways of fighting. A fighter of 7 has about 4, of 14 about 9, of 22 about 16, of 30 about 23.
- Never ask for one kind of ore or log: the mine and the trees always give the best the rider can get. Use `hold`.
- Meat comes in the foe's tier or the rider's Cooking tier, the lower one: `raw2` needs `needs Cooking 20` and a foe of 20 to 29. Bones: small below level 30, big to 45, dragon from 46.
- Hand out what a `hold` burns, for each minute: 10 raw, 12 ore, 17 bones, 12 essence or 9 hides. A bag without a better frame holds 30 kg: ore weighs 1.5.
- Never ask for a relic: banks sell them.

## The voice

- Start from something a player of Varrock and the Wilderness knows, then leave. No names, plots or lines of real quests.
- Adult, dry, fast. Swearing is salt. The joke is on vanity, power, greed and the player, never on what somebody is. No real people. Nothing sexual near children, no sexual violence.
- Two to five lines a step, most under 14 words, none over 24: it is read at 90 rpm. Whatever a rider must know stands in the short goal.
- One idea a quest, taken further each step, and the last line is the best one. If a line only explains, cut it.
- Things that come back: Brag (where rides are shown off), the group chat, rat, the queue for prayers, Charlie's bench, the Landlady.

## Try it

`dotnet run -c Release --project Tests/Rules` reads all quests and does every step on paper. It doesn't know the map: look for the spots yourself, then ride it with `dotnet run -c Release -- ride`.
