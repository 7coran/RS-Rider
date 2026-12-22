# RS Rider

Ride a bike on a smart trainer through 3D worlds, with free steering. Pedalling sets the speed, and hills change the resistance.

![Riding across Tarrowmere](general/images/tarrowmere.jpg)

**Not yet tested on a real trainer.** Everything so far has been tried with simulated pedalling only. It is written for a Wahoo KICKR, and should suit any trainer with the standard Bluetooth Fitness Machine service.

## What is here

| Folder | What it is |
|---|---|
| `general/tarrowmere` | Tarrowmere, an original island with eight regions, 28 towns, ready-made routes and halls to ride into |
| `general/layer` | The ride layer: trainer, steering, cameras, rider, trails, triggers and history over any 3D world |
| `general/controller` | Trainer gamepad, a browser add-on that makes the trainer look like a standard game controller to a web page |
| `runescape/rs3-map-addon` | A browser add-on that pans the RuneApps RS3 map page as you pedal |
| `runescape/gielinor-rides-addon` | A browser add-on for rides on the osrs.world map viewer: four routes from 0.6 to 15.5 km, checkpoints, a ghost of your best ride, a pace rider, goblin chases, boss climbs, a drawn rider and large interiors to ride into |

`general` has no RuneScape content (its add-on only names the live game's sites to refuse to run there) and does not depend on `runescape`, so it can be split off by itself. `runescape` holds only our own code: no game or map files.
The Gielinor rides add-on uses the ride layer's code from `general/layer`.

![Following a trail in the ride layer](general/images/ride-layer.jpg)

## Build and ride

Needs Python 3, nothing else, and no internet:

```
python3 general/build.py
```

This writes to `general/dist`:

- `tarrowmere.html` and `ride-layer.html`: open in Chrome or Edge on Windows. Press Connect trainer, or ride with simulated pedalling.
- `trainer-gamepad.zip`: unzip it, open `chrome://extensions`, switch on Developer mode, press Load unpacked and choose the folder. Then press its toolbar button on a page that accepts a game controller. Allow file access for the add-on to try it on `test.html`.

`python3 runescape/build.py` writes the Gielinor rides add-on to `runescape/dist/RS Rider`. Load that folder the same way. Its [instructions](runescape/gielinor-rides-addon/README.txt) cover riding and making routes. Its checks are in [tests](runescape/gielinor-rides-addon/tests/README.md).

`runescape/rs3-map-addon` needs no build. Load the folder the same way, then open https://runeapps.org/apps/map/.

Before riding, close Zwift and the Wahoo app so the trainer is free. A 2018 KICKR needs firmware 3.5.1 or newer, which the Wahoo app installs.

**Keys:** Left and Right steer, U turns around, C changes the camera. In Tarrowmere, M opens the map and routes.

Trails, triggers and adding a world: [general/RIDE-FILES.md](general/RIDE-FILES.md).

## Routes

`Content/world/NAME.routes` (the format is explained at its top) holds the named routes of the world file with the same name. A route names places and is laid on the roads by itself, so it survives a changed map; one whose places are missing is left out. R or Back opens the list. A quest asks for one with `ride ROUTE_ID`.

- `Rider routes [part of an id]`: four made-up people ride every route, on the bike and on foot, and leave, stop, lose the signal and come back. `-table` prints what each route asks and pays.
- `Rider film-route OUT ID -at list,5,40,end [-foot] [-twice]`: pictures of one route; `-twice` rides against a ghost.
- Code: `Game/Routes.cs` (data, roads, slopes, pay), `RouteRide.cs` (riding one), `RouteBook.cs` (times and ghosts beside the save), `RouteMenu.cs`, `RouteScreen.cs`, `RouteDolls.cs` (what stands on the road, hours of the day).

## Credits

Uses [three.js](https://threejs.org) (MIT) and the Josefin Sans font (SIL Open Font License). Their licences are in `general/vendor`. No licence has been chosen for this project's own code yet.
Not made or endorsed by Wahoo, Zwift or Jagex.
