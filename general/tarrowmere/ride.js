// ---------- Ride: physics, steering, road following. No drawing here. ----------
const R = { x: 0, z: 0, y: 0, h: 0, v: 0, watts: 150, cad: 0, grade: 0, dist: 0, climb: 0, steer: 0, lean: 0, crank: 0, e: null, i: 0, dir: 1, dest: -1, exit: -1, plan: [], leg: 0, idle: 9, off: 0, turn: 0, mass: 85, pace: 1, trainer: false };
const input = { left: false, right: false, axis: 0 };
const wrap = a => { a = (a + Math.PI) % (2 * Math.PI); return a < 0 ? a + Math.PI : a - Math.PI; };
const endTown = (e, dir) => dir > 0 ? e.b : e.a;
let say = () => {}, obstacles = () => [];
let near = { d: 1e9 }, nearT = 0;

function reset() { R.plan = []; const e = TOWNS[0].edges[0]; Object.assign(R, { e, i: e.a === 0 ? 0 : e.n - 1, dir: e.a === 0 ? 1 : -1, x: TOWNS[0].x, z: TOWNS[0].z, v: 0, dest: -1, exit: -1, off: 0, turn: 0 }); const [tx, tz] = ahead(e, R.i, R.dir, 30); R.h = Math.atan2(tx - R.x, -(tz - R.z)); }
function ahead(e, i, dir, m) { const q = clamp(i + dir * m / e.step, 0, e.n - 1), k = Math.min(e.n - 2, q | 0), t = q - k; return [lerp(e.x[k], e.x[k + 1], t), lerp(e.z[k], e.z[k + 1], t)]; }
const bearing = (e, i, dir) => { const [ax, az] = ahead(e, i, dir, 0), j = clamp(i + dir * 3, 0, e.n - 1), k = j === i ? clamp(i - dir * 3, 0, e.n - 1) : j, s = j === i ? -1 : 1; return Math.atan2(s * (e.x[k] - ax), -s * (e.z[k] - az)); };
function exits() { // roads out of the next town, with the turn each one needs
  if (!R.e) return []; const t = endTown(R.e, R.dir), end = R.dir > 0 ? R.e.n - 1 : 0, inb = bearing(R.e, clamp(end - R.dir * 12, 0, R.e.n - 1), R.dir);
  return TOWNS[t].edges.filter(e => e !== R.e || TOWNS[t].edges.length === 1).map(e => { const d = e.a === t ? 1 : -1, s = d > 0 ? 0 : e.n - 1, [x, z] = ahead(e, s, d, 80); return { e, dir: d, to: endTown(e, d), ang: wrap(Math.atan2(x - e.x[s], -(z - e.z[s])) - inb) }; }).sort((a, b) => a.ang - b.ang);
}
function pickExit() {
  const x = exits(), t = endTown(R.e, R.dir); let c = x.find(o => o.e.id === R.exit);
  if (!c && R.dest >= 0) { const d = distances(R.dest); c = x.slice().sort((p, q) => p.e.len + d[p.to] - q.e.len - d[q.to])[0]; }
  return { c: c || x.slice().sort((p, q) => Math.abs(p.ang) - Math.abs(q.ang))[0], t };
}
function setDest(id) {
  R.dest = id; R.exit = -1; if (id < 0 || !R.e) return; const d = distances(id), left = i => (R.dir > 0 ? R.e.n - 1 - i : i) * R.e.step;
  if (R.e.len - left(R.i) + d[endTown(R.e, -R.dir)] < left(R.i) + d[endTown(R.e, R.dir)]) R.dir *= -1;
}
function followPlan(stops) { R.plan = stops.slice(); R.leg = 0; if (Math.hypot(TOWNS[stops[0]].x - R.x, TOWNS[stops[0]].z - R.z) < 130 && stops.length > 1) R.leg = 1; setDest(R.plan[R.leg]); }
function turnAround() { if (R.dest >= 0) { R.dest = -1; R.plan = []; say('Turning around', 'Guided route cleared'); } R.exit = -1; if (R.e) R.dir *= -1; else R.turn = Math.PI; }
function join(n) { // take the direction that suits the rider best
  const fwd = bearing(n.e, n.i, 1); let dir = Math.abs(wrap(fwd - R.h)) < Math.PI / 2 ? 1 : -1;
  if (R.dest >= 0) { const d = distances(R.dest); dir = (n.e.n - 1 - n.i) * n.e.step + d[n.e.b] < n.i * n.e.step + d[n.e.a] ? 1 : -1; }
  Object.assign(R, { e: n.e, i: n.i, dir, exit: -1, off: 0 });
}
function meets(n, go) { // take a road we are riding along or heading for, not one we just left
  if (n.d > Math.max(14, go * 1.2)) return false; const off = Math.abs(wrap(bearing(n.e, n.i, 1) - R.h)), along = Math.min(off, Math.PI - off) < .45;
  return along || n.d > 2 && Math.abs(wrap(Math.atan2(n.e.x[n.i] - R.x, -(n.e.z[n.i] - R.z)) - R.h)) < 1.2;
}
function step(dt) {
  let axis = clamp((input.right ? 1 : 0) - (input.left ? 1 : 0) + input.axis, -1, 1);
  const go = R.v * R.pace, maxTurn = Math.min(2.2, go / 3.5 + .3); let want = 0;
  nearT -= dt; if (nearT <= 0) { nearT = .3; near = nearestRoad(R.x, R.z); }
  if (axis) { R.idle = 0; R.e = null; R.turn = 0; want = axis * Math.min(1.5, maxTurn); }
  else {
    R.idle += dt;
    if (!R.e && R.turn <= 0 && R.idle > 1.2 && meets(near, go)) join(near);
    if (R.e) {
      const e = R.e; let guard = 0;
      while (guard++ < 40) { const j = R.i + R.dir; if (j < 0 || j >= e.n) break; if (Math.hypot(e.x[j] - R.x, e.z[j] - R.z) <= Math.hypot(e.x[R.i] - R.x, e.z[R.i] - R.z)) R.i = j; else break; }
      e.seen[R.i >> 3] = 1;
      const look = clamp(go * 1.1, 7, 45), left = (R.dir > 0 ? e.n - 1 - R.i : R.i) * e.step;
      if (left < Math.max(8, look * .7)) {
        const t = endTown(R.e, R.dir);
        if (t === R.dest) { if (++R.leg < R.plan.length) { R.dest = R.plan[R.leg]; say(TOWNS[t].name, 'Next stop: ' + TOWNS[R.dest].name); } else { say(TOWNS[t].name, R.plan.length ? 'Route finished!' : 'You have arrived'); R.dest = -1; R.plan = []; } }
        const { c } = pickExit();
        Object.assign(R, { e: c.e, dir: c.dir, i: c.dir > 0 ? 0 : c.e.n - 1, exit: -1 });
      }
      const [tx, tz] = ahead(R.e, R.i, R.dir, look), b = bearing(R.e, R.i, R.dir), side = 1.7;
      want = clamp(wrap(Math.atan2(tx + Math.cos(b) * side - R.x, -(tz + Math.sin(b) * side - R.z)) - R.h) * 2.6, -maxTurn, maxTurn);
    } else if (R.turn > 0) { want = Math.min(1.6, maxTurn); R.turn -= want * dt; }
    else if (R.off > 20) want = clamp(wrap(Math.atan2(near.e.x[near.i] - R.x, -(near.e.z[near.i] - R.z)) - R.h), -.5, .5); // drift back to the closest road
  }
  R.off = R.e ? 0 : R.off + (axis ? 0 : dt);
  if (!R.e) { // keep off the water
    const probe = a => heightAt(R.x + Math.sin(R.h + a) * 16, R.z - Math.cos(R.h + a) * 16);
    if (probe(0) < .9) want = (probe(.7) > probe(-.7) ? 1 : -1) * Math.max(.9, maxTurn);
  }
  R.steer += (want - R.steer) * Math.min(1, dt * 7); R.h = wrap(R.h + R.steer * dt);
  R.lean += (clamp(R.steer * go * .055, -.42, .42) - R.lean) * Math.min(1, dt * 5);
  const sx = Math.sin(R.h), sz = -Math.cos(R.h), g = (heightAt(R.x + sx * 7, R.z + sz * 7) - heightAt(R.x - sx * 7, R.z - sz * 7)) / 14;
  R.grade += (clamp(g, -.16, .16) - R.grade) * Math.min(1, dt * 2.5);
  // power against gravity, rolling resistance and air drag
  const paved = near.d < 5, drive = R.watts * .975 / Math.max(R.v, .7), hill = 9.81 * R.mass * Math.sin(Math.atan(R.grade)), roll = 9.81 * R.mass * (paved ? .005 : .012), air = .5 * 1.2 * .34 * R.v * R.v;
  R.v = clamp(R.v + (drive - hill - (R.v > .05 || drive > hill + roll ? roll : 0) - air) / R.mass * dt, 0, 24);
  if (R.watts < 5 && R.v < .3 && Math.abs(R.grade) < .03) R.v = 0;
  const m = R.v * R.pace * dt; let nx = R.x + sx * m, nz = R.z + sz * m;
  if (!R.e) for (const o of obstacles(nx, nz)) { const dx = nx - o[0], dz = nz - o[1], d = Math.hypot(dx, dz); if (d < o[2]) { const s = (dx * Math.cos(R.h) + dz * Math.sin(R.h)) >= 0 ? 1 : -1; nx += Math.cos(R.h) * s * (o[2] - d); nz += Math.sin(R.h) * s * (o[2] - d); } }
  if (heightAt(nx, nz) > .3 || R.e || heightAt(nx, nz) > heightAt(R.x, R.z)) { R.x = nx; R.z = nz; R.dist += m; } else { R.v *= .9; R.h = wrap(R.h + 1.5 * dt); }
  const y = heightAt(R.x, R.z); if (y > R.y && m > 0) R.climb += Math.min(y - R.y, m * .3); R.y = y;
  if (!R.trainer) R.cad = R.watts > 5 ? clamp(62 + R.watts * .1, 60, 110) : 0;
  R.crank += R.cad / 60 * 2 * Math.PI * dt;
}

// ---------- Trainer: standard Fitness Machine (FTMS), Wahoo's own control for older KICKR firmware, or a plain power meter ----------
const WAHOO = 'a026e005-0a7d-4ab3-97fa-f1500f9feb8b';
const T = { dev: null, cp: null, wahoo: false, hill: .5, busy: false, last: 1e9, sentAt: 0, rev: null, seen: 0 };
function parseBike(d) { // FTMS Indoor Bike Data, 0x2AD2
  const f = d.getUint16(0, true); let o = 2; const out = {};
  if (!(f & 1)) { out.speed = d.getUint16(o, true) / 100; o += 2; } if (f & 2) o += 2;
  if (f & 4) { out.cad = d.getUint16(o, true) / 2; o += 2; } if (f & 8) o += 2; if (f & 16) o += 3; if (f & 32) o += 2;
  if (f & 64) out.watts = d.getInt16(o, true); return out;
}
function parsePower(d, prev) { // Cycling Power Measurement, 0x2A63
  const f = d.getUint16(0, true), out = { watts: d.getInt16(2, true) }; let o = 4; if (f & 1) o++; if (f & 4) o += 2; if (f & 16) o += 6;
  if (f & 32) { const n = d.getUint16(o, true), t = d.getUint16(o + 2, true); out.rev = [n, t]; if (prev) { const dn = n - prev[0] & 65535, dt = t - prev[1] & 65535; if (dt) out.cad = dn / dt * 1024 * 60; } } return out;
}
function gradeCommand(g) { const b = new DataView(new ArrayBuffer(7)); b.setUint8(0, 0x11); b.setInt16(1, 0, true); b.setInt16(3, Math.round(g * 10000), true); b.setUint8(5, 50); b.setUint8(6, 41); return b.buffer; }
const wahooSim = () => { const b = new DataView(new ArrayBuffer(7)); b.setUint8(0, 0x43); b.setUint16(1, R.mass * 100, true); b.setUint16(3, 50, true); b.setUint16(5, 408, true); return b.buffer; }; // weight, rolling, air
const wahooGrade = g => { const b = new DataView(new ArrayBuffer(3)); b.setUint8(0, 0x46); b.setUint16(1, Math.round((clamp(g, -1, 1) + 1) * 32767.5), true); return b.buffer; };
const write = (c, v) => c.writeValueWithResponse ? c.writeValueWithResponse(v) : c.writeValue(v);
const feed = o => { if (o.watts != null) R.watts = Math.max(0, o.watts); if (o.cad != null) R.cad = o.cad; T.seen = performance.now(); };
async function openTrainer(dev) {
  const gatt = await dev.gatt.connect(); T.cp = null; T.wahoo = false; T.rev = null; let ok = false, ftms = null;
  const sub = async (s, id, f) => { const c = await s.getCharacteristic(id); c.addEventListener('characteristicvaluechanged', e => f(e.target.value)); await c.startNotifications(); return c; };
  try { ftms = await gatt.getPrimaryService(0x1826); } catch {}
  let bikeWatts = false;
  if (ftms) {
    try { await sub(ftms, 0x2AD2, v => { const o = parseBike(v); if (o.watts != null) bikeWatts = true; feed(o); }); ok = true; } catch {}
    try { const cp = await sub(ftms, 0x2AD9, () => {}); await write(cp, Uint8Array.of(0)); await write(cp, Uint8Array.of(7)); T.cp = cp; T.last = 1e9; } catch {}
  }
  try { const s = await gatt.getPrimaryService(0x1818); await sub(s, 0x2A63, v => { const o = parsePower(v, T.rev); if (o.rev) T.rev = o.rev; if (!bikeWatts) feed(o); }); ok = true;
    if (!T.cp) try { const cp = await sub(s, WAHOO, () => {}); await write(cp, Uint8Array.of(0x20, 0xEE, 0xFC)); await write(cp, wahooSim()); T.cp = cp; T.wahoo = true; T.last = 1e9; } catch {}
  } catch {}
  if (!ok) throw new Error('This device does not send pedalling power.');
  R.trainer = true; R.watts = 0;
}
async function connectTrainer(status) {
  const dev = await navigator.bluetooth.requestDevice({ filters: [{ services: [0x1826] }, { services: [0x1818] }, { namePrefix: 'KICKR' }, { namePrefix: 'Wahoo' }], optionalServices: [0x1826, 0x1818] });
  status('Connecting to ' + (dev.name || 'trainer') + '…'); await openTrainer(dev);
  if (T.dev !== dev) dev.addEventListener('gattserverdisconnected', async () => {
    R.watts = 0; R.cad = 0; T.cp = null; status('Trainer lost. Reconnecting…');
    for (let k = 0; k < 6; k++) { await new Promise(r => setTimeout(r, 1500 * (k + 1))); try { await openTrainer(dev); status('Connected to ' + (dev.name || 'trainer') + '.'); return; } catch {} }
    status('Trainer lost. Wake it up and press Connect trainer.');
  });
  T.dev = dev; status('Connected to ' + (dev.name || 'trainer') + (T.cp ? '. Hills will change its resistance.' : '. It sends power, but hills cannot change its resistance.'));
}
async function sendHill(now) {
  if (!T.cp || T.busy || now - T.sentAt < 1000) return; const g = Math.round(R.grade * T.hill * 1000) / 1000; if (Math.abs(g - T.last) < .002) return;
  T.busy = true; T.sentAt = now; try { await write(T.cp, T.wahoo ? wahooGrade(g) : gradeCommand(g)); T.last = g; } catch {} T.busy = false;
}
