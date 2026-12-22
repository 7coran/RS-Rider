// ---------- Ghost of the best ride on a route: his own earlier times, ridden again beside him ----------
class TrailPos { // where he is along the trail, as a fraction between its points; looks only near the last place, so a road used twice is not confused
  constructor() { this.i = 0; this.off = 0; }
  update(t, x, z) {
    let b = 1e18, at = this.i; const from = Math.floor(this.i), last = t.loop ? t.n : t.n - 1;
    for (let k = Math.max(0, from - 10); k < Math.min(last, from + 20); k++) { const j = (k + 1) % t.n, dx = t.X[j] - t.X[k], dz = t.Z[j] - t.Z[k], u = clampN(((x - t.X[k]) * dx + (z - t.Z[k]) * dz) / (dx * dx + dz * dz || 1), 0, 1), d = Math.hypot(x - t.X[k] - dx * u, z - t.Z[k] - dz * u); if (d < b) { b = d; at = k + u; } }
    this.off = b; if (b < 25) this.i = at; return this.i;
  }
}
const trailAt = (t, i) => { // a point on the trail, with its height, heading and slope
  const end = t.loop ? t.n : t.n - 1; i = clampN(i, 0, end); const a = Math.min(Math.floor(i), end - 1), u = i - a, p = a % t.n, q = (a + 1) % t.n, mix = L => L[p] + (L[q] - L[p]) * u, dx = t.X[q] - t.X[p], dz = t.Z[q] - t.Z[p];
  return { x: mix(t.X), z: mix(t.Z), h: t.H ? mix(t.H) : null, heading: Math.atan2(dx, -dz), grade: t.H ? (t.H[q] - t.H[p]) / (Math.hypot(dx, dz) || 1) : 0 };
};
class Ghost {
  constructor(best, step = 2) { Object.assign(this, { best, step }); } // best: { n, total, date, t: [seconds at every second trail point] } or null
  static check(raw) { const out = {}; for (const [k, g] of Object.entries(raw && typeof raw === 'object' ? raw : {})) if (g && g.n > 1 && g.total > 0 && Number.isFinite(g.total) && Array.isArray(g.t) && g.t.length && g.t.every((v, i) => Number.isFinite(v) && v >= (g.t[i - 1] || 0))) out[k] = g; return out; }
  static key(name, scale, source, climbs) { return [String(name).replace(/\|/g, ' '), scale, source, ...(climbs ? ['climbs'] : [])].join('|'); } // a ride at another map scale, or without the bike, is not the same race
  static record(trace, prog, time, step = 2) { while (trace.length * step <= prog) trace.push(+time.toFixed(1)); }
  static make(trace, n, total) { return { n, total: +total.toFixed(1), date: Date.now(), t: trace.map(v => Math.min(v, +total.toFixed(1))) }; }
  node(k) { const { t, n, total } = this.best; return k < t.length ? [k * this.step, t[k]] : [n - 1, total]; }
  where(time) { for (let k = 0; k < this.best.t.length; k++) { const [i, a] = this.node(k), [j, b] = this.node(k + 1); if (time < b) return i + (j - i) * clampN((time - a) / (b - a || 1), 0, 1); } return this.best.n - 1; }
  when(pos) { const k = clampN(Math.floor(pos / this.step), 0, this.best.t.length - 1), [i, a] = this.node(k), [j, b] = this.node(k + 1); return a + (b - a) * clampN((pos - i) / (j - i || 1), 0, 1); }
  gap(pos, time) { return time - this.when(pos); } // seconds; below zero he is ahead of his best
}
