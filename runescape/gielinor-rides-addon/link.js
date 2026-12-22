// ---------- Link to a page that takes a gamepad and shows its camera in the address. Uses only stick signals and the address bar. ----------
// Rates were measured by riding: units a second at full stick, less the dead centre.
const SITES = { 'osrs.world': { at: { x: 'cx', h: 'cy', z: 'cz', pitch: 'p', turn: 'y' }, circle: 2048, dead: .1, speed: 10, fast: 10, fastButton: 5, lift: 10, up: 6, down: 7, look: 1500 } };
class Link {
  constructor(site) { Object.assign(this, { site, x: 0, h: 0, z: 0, pitch: 0, turn: 0, out: { fwd: 0, side: 0, turn: 0, look: 0, lift: 0 }, axes: [0, 0, 0, 0], press: {}, last: 0, asked: performance.now(), url: '', fixes: 0, off: 0, still: 0, fixAt: 0, skip: false }); this.read(true); }
  get rad() { return this.turn * 2 * Math.PI / this.site.circle; }
  parse() { const q = new URLSearchParams(location.search), o = {}; for (const k in this.site.at) { const v = q.get(this.site.at[k]); if (v === null || !Number.isFinite(+v)) return null; o[k] = +v; } return o; }
  read(first) { // the page writes its address about .2 s after the camera comes to rest, so a new address is an exact fix
    if (location.search === this.url) return false; const p = this.parse(); this.url = location.search; if (!p) return false; if (!first) this.off = Math.hypot(p.x - this.x, p.z - this.z); Object.assign(this, p); this.fixes++; this.fixAt = performance.now(); this.still = 0; return true;
  }
  stick(v, full) { const a = Math.abs(v) / full; return a < 1e-4 ? 0 : Math.sign(v) * Math.min(1, this.site.dead + a); }
  drive(o, now) { // o in tiles and address units a second
    const s = this.site; if (now < this.still) o = { fwd: 0, side: 0, turn: 0, look: 0, lift: 0 }; const top = Math.hypot(o.fwd, o.side), fast = top > s.speed * .85, full = s.speed * (fast ? s.fast : 1); this.press = {}; if (fast) this.press[s.fastButton] = 1; if (o.lift) this.press[o.lift > 0 ? s.up : s.down] = Math.min(1, Math.abs(o.lift) / s.lift / (fast ? s.fast : 1)); // the fast button speeds up climbing too
    this.axes = [this.stick(o.side, full), -this.stick(o.fwd, full), this.stick(o.turn, s.look), -this.stick(o.look, s.look)];
  }
  rest(now, ms = 330) { this.still = Math.max(this.still, now + ms); } // stop for a moment so the page shows where it is
  poll(now) { // called when the page reads the stick: repeat the page's own movement for the time since it last asked
    const dt = (now - this.last) / 1000, s = this.site, past = v => Math.abs(v) < s.dead ? 0 : Math.sign(v) * (Math.abs(v) - s.dead); this.last = this.asked = now; if (this.skip = dt > .25) return; // after a stutter the page would multiply the stick by the whole gap, so it is shown a centred stick once
    this.turn = ((this.turn + past(this.axes[2]) * s.look * dt) % s.circle + s.circle) % s.circle; this.pitch = clampN(this.pitch - past(this.axes[3]) * s.look * dt, -s.circle / 4, s.circle / 4); const boost = this.press[s.fastButton] ? s.fast : 1, v = s.speed * boost * dt, f = -past(this.axes[1]) * v, r = past(this.axes[0]) * v, a = this.rad;
    this.x += Math.sin(a) * f + Math.cos(a) * r; this.z += Math.cos(a) * f - Math.sin(a) * r; this.h += ((this.press[s.up] || 0) - (this.press[s.down] || 0)) * s.lift * boost * dt;
  }
}

// ---------- A ride on such a page: map units in, ground height from the route's own points ----------
class RouteRide extends Ride {
  constructor() { super({}); Object.assign(this, { free: 0, lastI: null, hold: null, gap: 2, look: 5, reach: .8 }); } // finer than the open-country default: these roads and bridges are 3 metres wide
  ground(x, z) { if (!this.trail?.H) return this.free; const t = this.trail, n = t.n, c = this.on ? this.on.i : this.near ? this.near.i : 0, m = t.loop ? n : n - 1; let b = 1e9, h = this.hold ?? t.H[c]; for (let k = -14; k <= 14; k++) { let i = c + k; if (t.loop) i = (i % n + n) % n; if (i < 0 || i >= m) continue; const j = (i + 1) % n, dx = t.X[j] - t.X[i], dz = t.Z[j] - t.Z[i], u = clampN(((x - t.X[i]) * dx + (z - t.Z[i]) * dz) / (dx * dx + dz * dz || 1), 0, 1), d = Math.hypot(x - t.X[i] - dx * u, z - t.Z[i] - dz * u); if (d < b) { b = d; h = t.H[i] + (t.H[j] - t.H[i]) * u; } } if (b > 25) return this.hold ?? h; return this.hold = h; }
  lift(d) { if (!this.trail?.H) this.free += d; else { this.hold += d; for (let i = 0; i < this.trail.n; i++) this.trail.H[i] += d; } }
  setTrail(r) {
    super.setTrail(r); this.hold = null; this.lastI = null; const t = this.trail; if (!t) return; const p = r.points, m = t.loop ? p.length : p.length - 1, H = []; if (p.some(q => q.length < 3)) return;
    for (let i = 0, s = 0; i < t.n; i++) { let b = 1e9, h = 0, at = s; for (let k = s; k <= Math.min(m - 1, s + 1); k++) { const a = p[k], c = p[(k + 1) % p.length], dx = c[0] - a[0], dz = c[1] - a[1], u = clampN(((t.X[i] - a[0]) * dx + (t.Z[i] - a[1]) * dz) / (dx * dx + dz * dz || 1), 0, 1), d = Math.hypot(t.X[i] - a[0] - dx * u, t.Z[i] - a[1] - dz * u); if (d < b - .01) { b = d; h = a[2] + (c[2] - a[2]) * u; at = k; } } s = at; H.push(h); }
    t.H = H.map((h, i) => { const q = k => H[t.loop ? (i + k + t.n) % t.n : clampN(i + k, 0, t.n - 1)]; return (q(-1) + 2 * h + q(1)) / 4; });
  }
  nearest() { const t = this.trail, l = this.on ? this.on.i : this.lastI; let b = 1e18, k = 0; for (let i = 0; i < t.n; i++) { let g = l === null ? 0 : Math.abs(i - l); if (t.loop) g = Math.min(g, t.n - g); const d = (t.X[i] - this.x) ** 2 + (t.Z[i] - this.z) ** 2 + Math.min(g * .4, 30); if (d < b) { b = d; k = i; } } this.lastI = k; return { i: k, d: Math.hypot(t.X[k] - this.x, t.Z[k] - this.z) }; } // where a route passes the same road twice, keep to the pass he was on
}
