# What the Varrock files don't have, for RS Rider

From the models thread, 2026-12-22. Checked in the large Blender file. Nothing here has been modelled by us; coran asked for a list.

## Needs a 3D artist, most important first
1. **Bicycle.** None in the files. One good frame with separate wheels, cranks, pedals, handlebar, saddle; then parts for the upgrade tiers. Wheels and cranks must turn on their own.
2. **Rider.** No player character in the files. A body with a proper named skeleton (hips, spine, legs, arms, hands) in clothes that suit riding, made to take gear in slots: helmet, body, legs, gloves, shoes, cape, weapon.
3. **Bosses.** The biggest creature is the hill giant (2.5 m). No demon, dragon or any other boss.
4. **Mid and high tier creatures.** Between hill giant and boss there is nothing. Present: chicken, duck, giant rat, imp, stray dog, unicorn, black unicorn, bear, skeleton, ghost, zombie, outlaw, thug, barbarian, guard, dark wizard, Mage of Zamorak, Black Knight, hill giant.
5. **Gear and loot to hold or pick up.** No loose item of any kind: no weapons, armour, food, ore, bars, logs, bones, coins, potions. What people wear is part of their body.
6. **The missing map square** in the south east (tiles 3328-3391, 3328-3391). It cuts the Archaeology Guild in half.
7. **More Wilderness.** Only 128 m north of the border exists.

## Needs an animator
- Changed 19:20: the folder now has a second file with animations, and they are in. Still missing: a death for rats, unicorns and the stray dog, an attack for the dog, a run for three guards and two boys, and every clip but standing for Hofuthand, Farid Morrisane and the Sergeant-at-Arms (their clips are broken in the file: ask the maker to export guards 1 to 3, those three, Shilop and Wilough again).
- The skeletons are loose bones with numbers. We rebuilt a joined skeleton from how they move (37 to 59 bones each); an artist should get that one.
- Riding pose and pedalling: our code can do this once there is a rider with a named skeleton.

## Limits, not faults
- Scenery is merged by 64 m square and floor, so one oven, door or rock can't be switched, opened or mined on its own. Things that must change in play (ore rocks, trees to chop, doors, chests) need to be **separate models**.
- Doors are part of the walls: shut ones stay shut.
- Nearly flat land: 1 to 4 m in most places, two hills of 12 m. Real climbs would need new land.
