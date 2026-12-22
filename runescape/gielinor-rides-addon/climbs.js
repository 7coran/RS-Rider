// ---------- Boss climbs: the harder stretches of a route, timed against his best, with an ogre at the top ----------
const CLIMB = 45; // tiles either side of the middle
class Climbs {
  constructor(ride, ghosts) { Object.assign(this, { ride, ghosts, list: [], now: null, prev: 0 }); }
  find(route) { // from the route's own triggers that add resistance
    const t = this.ride.trail, step = t.length / t.n; this.now = null; this.list = []; for (const g of route?.triggers || []) {
      const push = Math.max(0, ...g.do.map(a => a.resistance || 0)); if (!push || !g.area.radius) continue; let b = 1e9, mid = 0; for (let i = 0; i < t.n; i++) { const d = Math.hypot(t.X[i] - g.area.x, t.Z[i] - g.area.z); if (d < b - 2) { b = d; mid = i; } else if (d < b && i - mid < 10) { b = d; mid = i; } } if (b > g.area.radius) continue; // the first time the route passes it
      const half = Math.max(CLIMB, g.area.radius) / step, a = Math.max(4, Math.round(mid - half)), z = Math.min(t.n - 6, Math.round(mid + half)); if (z - a > 10 && !this.list.some(c => a < c.b && z > c.a)) this.list.push({ name: g.name.split(': ').pop(), a, b: z, push: Math.max(.04, push), beaten: false, done: false }); }
  }
  key(c, base) { return base.replace('|', ': ' + c.name + '|'); }
  near(pos, tiles) { const s = this.ride.trail.length / this.ride.trail.n; return this.list.some(c => !c.done && pos > c.a - tiles / s && pos < c.b); }
  skip(pos) { this.prev = pos; this.now = null; for (const c of this.list) if (pos > c.a) c.done = true; }
  update(pos, time, base) { // returns { on } at the foot, { won } at the top
    const from = this.prev; this.prev = pos; if (!this.now) { const c = this.list.find(c => !c.done && from < c.a && pos >= c.a && pos < c.a + 6); if (!c) return; const g = this.ghosts[this.key(c, base)]; this.now = { c, base, from: time, trace: [], best: g && g.n === c.b - c.a + 1 ? new Ghost(g) : null }; return { on: c }; }
    const m = this.now, c = m.c, i = pos - c.a, s = time - m.from; if (i < -5 || base !== m.base) { this.now = null; if (base !== m.base) c.done = true; return; } Ghost.record(m.trace, i, s); if (pos < c.b) return;
    const old = m.best?.best.total, by = old === undefined ? null : +(s - old).toFixed(1); this.now = null; c.done = true; c.beaten = by === null || by < 0; if (c.beaten) this.ghosts[this.key(c, base)] = Ghost.make(m.trace, c.b - c.a + 1, s); return { won: c, name: c.name, time: +s.toFixed(1), by };
  }
  push(pos) { const m = this.now; if (!m) return 0; const s = this.ride.trail.length / this.ride.trail.n; return m.c.push * clampN(Math.min(pos - m.c.a, m.c.b - pos) * s / 6, 0, 1); }
  gap(pos, time) { const m = this.now; return m?.best ? m.best.gap(Math.max(0, pos - m.c.a), time - m.from) : null; }
}
