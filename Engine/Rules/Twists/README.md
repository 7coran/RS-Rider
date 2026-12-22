# Rules from other games, one switch each

What each rule does, where it comes from and which are on: `Twists.cs` (`TwistCatalog`). Why these, and the many not built:
[the ideas page](https://claude.ai/artifact/X5ZpeFKtydcXTPGPEb2zQD).

- **Switching:** `Fight.Twists` = `TwistCatalog.World`, `.Dungeon`, or `TwistCatalog.Parse("-Spill +LastStand", usual)`. Each tick it is
  copied into every player's `PlayerKit.Twists`, which the owner's prediction reads. None (the default) = the game without any of this.
  Never reuse a bit.
- **Movement** is predicted: `PlayerSim.Step` calls `MoveTwists.Step`, state in `PlayerState.Twist`. Client and server must hand it the same
  `MoveScene` (rails and water of the level; `Fight.Scene` on the server). With every rule off it is the motor to the last bit.
- **Combat** runs on the server only: `Fight.Twists.cs` calls `FightTwists` around `Fight.Settle`, state in `Body.Twist`. No rule multiplies
  damage: what they open counts as a weak spot hit, so `HitRules` stays the only place with numbers. `IFightWatcher.Twisted` and `.CloseCall`
  tell what happened, `Body.Twist.Lost` is the part of the health bar that can be won back.
- **Guns and skills together** (`Fight.Rounds.cs`, state in `Body.Rounds`): a creature hit by one player's skill is set off by somebody else's bullet
  (`Primer`; the `+` over a creature; nothing is primed while nobody else is near), and the class of the last skill before a reload decides what that
  magazine does (`Rounds`: slow, break, mend, blind; one magazine's worth, rounds put back later are plain).
- **Skills that meet** (`Meetings`): shots through fire and smoke work in the fight (`Fight.Through`). The other grounds and ways (blows,
  leaps, bursts; cold, wind, light, pull) are in the table and wait for those skills to leave something standing.
- Extraction dungeons leave out climbing ledges: their locked ways were laid out without it.

- **Rules about coming back** (orders, prices on killers, scores, the giant, ore) only share the switch and the list: they live in `Rules/Loot/Orders.cs`,
  `BloodPrice.cs`, `Raider.Returns.cs`, `Ore.cs`, `Rules/Events/Errand.cs`, `Server/Net/Giant.cs` and `OreField.cs`. The price on a head is the killer's own money, never new money.

Tests: `dotnet run -c Release --project Engine/Tests/Twists`; cost on a server: the same with `-- cost 2000`.
