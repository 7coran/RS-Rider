// ---------- Ride core. No drawing and no page access, so it runs over any world. Metres and radians; heading 0 is -z, clockwise. ----------
const clampN = (v, a, b) => Math.min(b, Math.max(a, v)), turnTo = a => Math.atan2(Math.sin(a), Math.cos(a)), num = (v, d = 0) => Number.isFinite(+v) ? +v : d;
class Ride {
  constructor(world) {
    this.world = world; const s = world.start || { x: 0, z: 0, heading: 0 };
    Object.assign(this, { x: s.x, z: s.z, y: 0, heading: s.heading || 0, speed: 0, watts: 0, cadence: 0, crank: 0, grade: 0, turnRate: 0, lean: 0, distance: 0, climb: 0, time: 0, mass: 85, pace: 1, hills: 1, gap: 4, look: 7, reach: 1, extra: 0, turnLeft: 0, idle: 9, trail: null, on: null, seek: false, near: null, nearIn: 0 });
    this.input = { left: false, right: false, axis: 0 }; this.y = this.ground(this.x, this.z);
  }
  ground(x, z) { return this.world.heightAt ? this.world.heightAt(x, z) : 0; }
  turnAround() { if (this.on) this.on.dir *= -1; else { this.turnLeft = Math.PI; this.seek = false; } }
  setTrail(t) { // t: { name, loop, points: [[x, z], ...] }
    this.trail = this.on = this.near = null; if (!t || t.points.length < 2) return; const p = t.points, n = p.length, at = i => p[t.loop ? (i + n) % n : clampN(i, 0, n - 1)], X = [], Z = [];
    for (let i = 0; i < (t.loop ? n : n - 1); i++) { const [a, b, c, d] = [at(i - 1), at(i), at(i + 1), at(i + 2)], k = Math.max(1, Math.round(Math.hypot(c[0] - b[0], c[1] - b[1]) / this.gap)); for (let j = 0; j < k; j++) { const u = j / k, f = q => .5 * (2 * b[q] + (c[q] - a[q]) * u + (2 * a[q] - 5 * b[q] + 4 * c[q] - d[q]) * u * u + (3 * b[q] - a[q] - 3 * c[q] + d[q]) * u * u * u); X.push(f(0)); Z.push(f(1)); } }
    if (!t.loop) { X.push(p[n - 1][0]); Z.push(p[n - 1][1]); } let length = 0; for (let i = 1; i < X.length; i++) length += Math.hypot(X[i] - X[i - 1], Z[i] - Z[i - 1]); this.trail = { name: t.name, loop: !!t.loop, X, Z, n: X.length, length }; this.seek = true;
  }
  idx(i) { const t = this.trail; return t.loop ? (i % t.n + t.n) % t.n : clampN(i, 0, t.n - 1); }
  bearing(x, z) { return Math.atan2(x - this.x, -(z - this.z)); }
  nearest() { const t = this.trail; let b = 1e18, k = 0; for (let i = 0; i < t.n; i++) { const d = (t.X[i] - this.x) ** 2 + (t.Z[i] - this.z) ** 2; if (d < b) { b = d; k = i; } } return { i: k, d: Math.sqrt(b) }; }
  trailTurn(dt, go) {
    const t = this.trail; if (!t) return 0; if ((this.nearIn -= dt) <= 0 || !this.near) { this.near = this.nearest(); this.nearIn = .3; } const n = this.near, max = Math.min(2.2, go / 3 + .4);
    if (!this.on) {
      const a = this.idx(n.i - 2), b = this.idx(n.i + 2), off = Math.abs(turnTo(Math.atan2(t.X[b] - t.X[a], -(t.Z[b] - t.Z[a])) - this.heading)), to = Math.abs(turnTo(this.bearing(t.X[n.i], t.Z[n.i]) - this.heading));
      if (n.d < Math.max(10, go * 1.2) && (this.seek || Math.min(off, Math.PI - off) < .5 || n.d > 2 && to < 1.2)) { this.on = { i: n.i, dir: off < Math.PI / 2 ? 1 : -1 }; this.seek = false; }
      else return this.seek ? clampN(turnTo(this.bearing(t.X[n.i], t.Z[n.i]) - this.heading) * 2, -max, max) : 0; // steered away: stay free until he meets the trail or asks for it
    }
    const f = this.on, far = i => Math.hypot(t.X[i] - this.x, t.Z[i] - this.z); for (let k = 0; k < 40; k++) { const j = this.idx(f.i + f.dir); if (j !== f.i && far(j) <= far(f.i)) f.i = j; else break; }
    if (!t.loop && (f.dir > 0 ? f.i >= t.n - 2 : f.i <= 1)) f.dir *= -1;
    const q = this.idx(f.i + f.dir * Math.max(2, Math.round(clampN(go * this.reach, this.look, 45) / this.gap))); return clampN(turnTo(this.bearing(t.X[q], t.Z[q]) - this.heading) * 2.6, -max, max);
  }
  step(dt) {
    const I = this.input, axis = clampN((I.right ? 1 : 0) - (I.left ? 1 : 0) + I.axis, -1, 1), go = this.speed * this.pace; let want = 0; this.time += dt;
    if (axis) { want = axis * Math.min(1.5, go / 3 + .3); this.on = null; this.seek = false; this.turnLeft = 0; this.idle = 0; }
    else if (Math.abs(this.turnLeft) > .03) { want = clampN(this.turnLeft * 3, -1.8, 1.8) * Math.min(1, go / 2 + .1); this.on = null; this.idle = 0; }
    else { this.turnLeft = 0; this.idle += dt; if (this.idle > 1.2) want = this.trailTurn(dt, go); }
    this.turnRate += (want - this.turnRate) * Math.min(1, dt * 7); const dh = this.turnRate * dt; this.heading = turnTo(this.heading + dh); if (this.turnLeft) this.turnLeft -= dh; this.lean += (clampN(this.turnRate * go * .055, -.42, .42) - this.lean) * Math.min(1, dt * 5);
    const sx = Math.sin(this.heading), sz = -Math.cos(this.heading), slope = (this.ground(this.x + sx * 6, this.z + sz * 6) - this.ground(this.x - sx * 6, this.z - sz * 6)) / 12;
    this.grade += (clampN(slope * this.hills + this.extra, -.16, .16) - this.grade) * Math.min(1, dt * 2.5);
    const drive = this.watts * .975 / Math.max(this.speed, .7), hill = 9.81 * this.mass * this.grade, roll = 9.81 * this.mass * .005, air = .204 * this.speed ** 2;
    this.speed = clampN(this.speed + (drive - hill - (this.speed > .05 || drive > hill + roll ? roll : 0) - air) / this.mass * dt, 0, 24);
    const m = this.speed * this.pace * dt; let nx = this.x + sx * m, nz = this.z + sz * m;
    if (this.world.collide) { const c = this.world.collide(this.x, this.z, nx, nz); if (c === false) { nx = this.x; nz = this.z; this.speed *= .9; if (!this.on) this.heading = turnTo(this.heading + 1.5 * dt); } else if (c) [nx, nz] = c; }
    this.distance += Math.hypot(nx - this.x, nz - this.z); this.x = nx; this.z = nz; const y = this.ground(nx, nz); this.climb += clampN(y - this.y, 0, m * .3); this.y = y; this.crank += this.cadence / 60 * 2 * Math.PI * dt;
  }
}

// ---------- Triggers: an area and a list of actions ----------
// { name, area: { x, z, radius } or { box: [x1, z1, x2, z2] }, on: "enter" | "leave", once, every: seconds, do: [action, ...] }
// Actions: { resistance, seconds } { message } { timer: "start" | "lap" | "stop" } { checkpoint } { sound: name } { tone: hertz }
const inArea = (a, x, z) => a.box ? x >= Math.min(a.box[0], a.box[2]) && x <= Math.max(a.box[0], a.box[2]) && z >= Math.min(a.box[1], a.box[3]) && z <= Math.max(a.box[1], a.box[3]) : Math.hypot(x - a.x, z - a.z) <= a.radius;
class Triggers {
  constructor(ride, out) { Object.assign(this, { ride, out, list: [], state: new Map(), push: [], timer: null, checkpoints: [] }); } // out: { message(text), sound(name), tone(hertz) }
  set(list) { this.list = list; this.state = new Map(); this.push = []; }
  update() {
    const r = this.ride, now = r.time; this.list.forEach((t, i) => {
      const s = this.state.get(i) || { inside: false, last: -1e9, done: false }, inside = inArea(t.area, r.x, r.z), hit = inside !== s.inside && inside === (t.on !== 'leave'); s.inside = inside;
      if (hit && !(t.once && s.done) && now - s.last >= (t.every ?? 5)) { s.last = now; s.done = true; for (const a of t.do) this.run(a, t, i); } this.state.set(i, s);
    });
    this.push = this.push.filter(p => p.until === null ? this.state.get(p.i)?.inside : now < p.until); r.extra = clampN(this.push.reduce((s, p) => s + p.amount, 0), -.1, .15);
  }
  run(a, t, i) {
    const now = this.ride.time;
    if (a.resistance != null) { this.push = this.push.filter(p => p.i !== i); this.push.push({ i, amount: a.resistance, until: a.seconds || t.on === 'leave' ? now + (a.seconds || 10) : null }); } // no seconds: lasts until he leaves the area
    if (a.message != null) this.out.message(a.message); if (a.sound) this.out.sound(a.sound); if (a.tone) this.out.tone(a.tone);
    if (a.timer === 'start') { this.timer = { from: now, end: null }; this.out.message('Timer started'); } else if (this.timer && this.timer.end === null && (a.timer === 'lap' || a.timer === 'stop')) { const s = now - this.timer.from; if (a.timer === 'stop') this.timer.end = now; this.out.message((a.timer === 'stop' ? 'Finished in ' : 'Lap at ') + clock(s)); }
    if (a.checkpoint) { this.checkpoints.push({ name: t.name, time: Math.round(now), km: +(this.ride.distance / 1000).toFixed(2) }); this.out.message('Checkpoint: ' + t.name); }
  }
}
const clock = s => { s = Math.floor(s); const h = s / 3600 | 0, m = (s / 60 | 0) % 60, p = v => String(v).padStart(2, '0'); return h ? h + ':' + p(m) + ':' + p(s % 60) : m + ':' + p(s % 60); };

// ---------- Ride files: trails and triggers in one JSON file, checked before use ----------
function readPack(raw) {
  const text = (v, n = 60) => String(v ?? '').slice(0, n), fin = (...v) => v.every(q => typeof q === 'number' && Number.isFinite(q)), bad = [];
  const trails = (Array.isArray(raw?.trails) ? raw.trails : []).filter(t => { const ok = Array.isArray(t?.points) && t.points.length > 1 && t.points.length <= 20000 && t.points.every(p => Array.isArray(p) && fin(p[0], p[1])); if (!ok) bad.push('trail ' + text(t?.name)); return ok; }).map(t => ({ name: text(t.name) || 'Trail', loop: !!t.loop, points: t.points.map(p => fin(p[2]) ? [p[0], p[1], p[2]] : [p[0], p[1]]) })); // a third number is ground height
  const triggers = (Array.isArray(raw?.triggers) ? raw.triggers : []).filter(t => { const a = t?.area, ok = a && (Array.isArray(a.box) ? a.box.length === 4 && fin(...a.box) : fin(a.x, a.z, a.radius) && a.radius > 0) && Array.isArray(t.do) && t.do.length; if (!ok) bad.push('trigger ' + text(t?.name)); return ok; }).map(t => ({
    name: text(t.name) || 'Trigger', area: t.area.box ? { box: t.area.box.slice() } : { x: t.area.x, z: t.area.z, radius: t.area.radius }, on: t.on === 'leave' ? 'leave' : 'enter', once: !!t.once, every: Math.max(0, num(t.every, 5)),
    do: t.do.map(a => { const o = {}; if (fin(a?.resistance)) { o.resistance = clampN(a.resistance, -.1, .15); if (a.seconds) o.seconds = clampN(num(a.seconds, 10), 1, 3600); } if (a?.message != null) o.message = text(a.message, 200); if (['start', 'lap', 'stop'].includes(a?.timer)) o.timer = a.timer; if (a?.checkpoint) o.checkpoint = true; if (a?.sound) o.sound = text(a.sound); if (fin(a?.tone)) o.tone = clampN(a.tone, 60, 4000); return o; }) }));
  const sounds = {}; for (const [k, v] of Object.entries(raw?.sounds || {})) if (typeof v === 'string' && /^data:audio\/[\w.+-]+(;[\w=.-]+)*;base64,/.test(v) && v.length < 6e6) sounds[text(k)] = v;
  return { trails, triggers, sounds, bad };
}
