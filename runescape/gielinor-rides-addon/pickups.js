// ---------- Cabbages beside the line he follows: he has to steer to get them ----------
class Pickups {
  constructor(random = Math.random) { this.random = random; this.list = []; this.row = 0; }
  lay(t, from = 0) { // one about every 35 tiles, on either side, clear of the start and the finish, and further out than he drifts by himself
    this.list = []; this.row = 0; const step = t.length / t.n; let at = 30; while (at < t.length - 40) { const i = at / step; if (i > from + 8) { const p = trailAt(t, i), side = this.random() < .5 ? -3.2 : 3.2; this.list.push({ i, x: p.x + Math.cos(p.heading) * side, z: p.z + Math.sin(p.heading) * side, h: p.h, state: 0, pop: 0 }); } at += 28 + this.random() * 14; }
  }
  update(dt, pos, x, z) { // returns 'got', 'missed' or nothing. state: 0 waiting, 1 taken, 2 passed
    let e; for (const q of this.list) { if (q.state === 1 && q.pop < 1) q.pop += dt * 2; if (q.state || Math.abs(q.i - pos) > 8) continue; if (Math.hypot(q.x - x, q.z - z) < 1.15) { q.state = 1; this.row++; e = 'got'; } else if (pos > q.i + 3) { q.state = 2; this.row = 0; e = e || 'missed'; } } return e;
  }
}
