# The city's people

`CityLife.Where(person, tick)` says where somebody is, which way they face, how fast they go and what they do. It follows from the number and the tick
alone, so the server and every player see the same person at the same place and nothing is sent. `Hidden` means indoors.

- `CityClock`: ticks to hours. A day lasts 120 minutes and starts at tick 0 at 8:00; every seventh day is a holiday.
- `CityData`: `NAME.life.bytes`, made by `Tests/CityWalk` ("life"): the walking network (`Ways`), spots (homes, stalls, taverns, rounds) and people.
- `Traffic`: barges, the ferry, rowing and fishing boats. Where a boat is follows from its number and the tick alone, like the people; its ways and landings are in the same file.
- `Vehicles`: the solid side of carts, coaches and boats, for any tick: `MoveScene.Movers` holds it, so players meet them the same on the server, on
  their own machine and in a replay, are pushed aside by them and ride along on any deck (`PlayerSim.Step`). Its shapes follow the models of
  `Blender/city/moving.py`; change both together. `TownBoats` draws them where this says. The camera and shots meet them through `WithMovers`; townspeople walk through them.
  Try it: `dotnet run -c Release --project Engine/Tests/City -- rides LEVEL [LIFE]`; to stand on one in the game: `-at x,z,height`.
- Buildings one can walk into have spots people are seen at: `Bed` (their home), `Hearth` (at home by day, `Resident.Rest`), `Craft` and `Stall` (work), `Eat` and
  `Errand` (a customer's own place, shared by two who have it on different days, `Resident.Watch`). `Tests/CityWalk/RoomsBake.cs` makes them and the ways to them.
- `DayPlan`: which spots somebody visits on a day, by role and dice.
- `CityLife`: legs between spots, and what people do at one. One leg a person is kept, so ask about ticks in order where you can;
  any order gives the same answer. Not for two threads at once: give each its own `CityLife` on the same `CityData`.
- `CityLife.Disturb(alarm)`: a fight or a blast. The server sends tick, place and reach; everybody near runs or cowers, the watch comes, and all go
  back to where their day has them by then. Every copy must be told the same alarms in the same order. `Forget(tick)` drops old ones.

9,000 people cost 0.6 ms for all of them once (cloud machine, one core); the first ask after loading works out everybody's way, 0.4 s in all.
Whoever is close to a player may become a body in `Fight`; that is the caller's business.

Test: `dotnet run -c Release --project Engine/Tests/City`.
