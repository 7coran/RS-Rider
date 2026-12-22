# Checks for the RS Rider add-on
Run `python3 runescape/build.py` first, then each file with node. The browser ones use Playwright (if it is installed globally, set NODE_PATH to its folder) and write scratch files and screenshots to /tmp/t, so create that folder first. All use a stand-in page (mock.html) and simulated pedalling, never a real trainer or the real map page.

- ride-core.js: ride, trigger and trainer code. Expect 18 lines starting "ok".
- drop.js: trainer dropouts. Expect 7 "ok".
- robust.js: freezes, pausing, reload, saving, switching off. Expect no FAIL.
- ride.js 110: the whole first route, then the summary.
- gp.js: plain controller mode and the blocked live-game sites.
- track.js: how far the rider strays from the route.
- perf.js 1 (or 2 for a dense screen): frame rate and draw calls.
- race-core.js: ghost and goblin chase rules. Expect only "ok".
- race.js: ghost, chase and recording in the add-on. Expect no FAIL. Its connect step uses a stand-in for Bluetooth.
- trainer-first.js: trainer connected before choosing a route, and a new ride after End ride. Expect 3 "ok".
- extras-core.js and extras.js: cabbages, pace rider and boss climbs. Expect no FAIL.
- long.js: rides every route start to finish without a browser, with checkpoints and climbs. Expect 8 "ok".
