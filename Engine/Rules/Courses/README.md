# Races players lay out

- `Course`: gates in order, with or without laps. It comes from a player, so the server runs `Check()`. A finished course is never edited.
- `Races.Step`, once a tick for whoever is on a course, on the server: from where the feet were to where they are. Times within a tick.
  Hand it the same two positions the movement step had; anything put somewhere (a respawn, a door) ends the run by itself.
- `CourseBoard`: one best time a person. Others see a course only once its maker has finished it. Times count only under the movement
  rules it was made with (`Rules/Twists`); fight rules make no difference.
- `Ghost`: a run to race against, recorded by the server, about 90 bytes a second.

- `RaceGround`: all races of a place on the server, the way they are played: requests for laying out (`RaceEdit`, edit fields 240 to 244), a run that
  starts by going through the first gate, splits, the ghost of the one just ahead (or one's own best), five courses a player, 500 a place.
- `Doings`: what a player is told of races and events, plain numbers, sent as a parcel only when something changed. The ghost goes ahead of
  time in pieces of seven seconds.

- Relays (rule `Relay`): E hands the run to somebody within 3.5 m who is not on a course. Up to eight, back and forth as they like. The time goes to
  `CourseBoard.Relay`, never to anybody's own times, and everybody who ran hears how it ended.

Not here: saving on a server (accounts; a host inside the game keeps a file, `Game/RaceStore.cs`), prizes, since a course one makes oneself could be made to pay.
