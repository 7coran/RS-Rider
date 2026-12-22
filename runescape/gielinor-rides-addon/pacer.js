// ---------- Pace rider: rides along with him, or holds a set power whatever he does ----------
class Pacer {
  constructor(mode, pos) { Object.assign(this, { mode, i: pos + 3, speed: 0, usual: 0, crank: 0 }); } // mode 1: rides with him; from 50 up: watts
  update(dt, ride, pos, going) {
    const t = ride.trail, step = t.length / t.n, end = t.loop ? t.n : t.n - 1; if (!going) { this.speed = 0; return; } const p = trailAt(t, this.i);
    if (this.mode === 1) { this.usual += (ride.speed - this.usual) * Math.min(1, dt / 4); const gap = (this.i - pos) * step; this.speed = clampN(this.usual + (7 - gap) * .25, ride.speed * .5, ride.speed * 1.5 + 1); } // keeps about 7 tiles ahead, waits when he tires, and can be passed for a while
    else { const g = clampN(p.grade, -.16, .16), v = this.speed; this.speed = clampN(v + (this.mode * .975 / Math.max(v, .7) - 9.81 * ride.mass * (g + .005) - .204 * v * v) / ride.mass * dt, 0, 24); } // the same sums as the rider's own speed
    this.i = Math.min(end, this.i + this.speed * ride.pace * dt / step); this.crank += 85 / 60 * 2 * Math.PI * dt;
  }
}
