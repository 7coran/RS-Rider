// ---------- Goblin chase: a short harder effort, measured against his own usual power, so it is as hard on a hill as on the flat and for any rider ----------
class Chase {
  constructor(random = Math.random) { this.random = random; this.reset(); }
  reset() { Object.assign(this, { on: false, ridden: 0, usual: 0, next: 30, gap: 0, target: 0, effort: 0, left: 0, lost: 0, still: 0 }); }
  update(dt, s) { // s: { watts, idle, off: tiles from the trail, left: seconds to the finish at this speed }. Returns 'start', 'caught', 'away' or nothing
    if (!s.idle && !this.on && s.watts > 20) { this.ridden += dt; this.usual += (s.watts - this.usual) * Math.min(1, dt / Math.min(60, this.ridden)); }
    if (!this.on) { if (this.ridden < this.next || s.idle || s.off > 3 || s.left < 25) return; Object.assign(this, { on: true, gap: 15, target: Math.max(60, this.usual), effort: s.watts, left: Math.min(45, s.left - 5), lost: 0, still: 0 }); return 'start'; }
    this.still = s.idle ? this.still + dt : 0; this.lost = s.off > 8 ? this.lost + dt : 0; this.left -= dt; this.effort += (s.watts - this.effort) * Math.min(1, dt / 1.5); this.gap -= clampN((this.effort / this.target - 1) * 4, -1.5, 2.5) * dt; // a quarter above his usual power closes 1 metre a second
    if (this.gap <= 1.5) { this.stop(); return 'caught'; } if (this.left <= 0 || this.gap > 35 || this.lost > 6 || this.still > 10) { this.stop(); return 'away'; }
  }
  stop() { this.on = false; this.next = this.ridden + 180 + this.random() * 120; }
}

// ---------- One race: joins the ride, the ghost and the chase, and says what to show ----------
class Race {
  constructor(ride, set, ghosts) { Object.assign(this, { ride, set, ghosts, pos: new TrailPos(), chase: new Chase(), ghost: null, key: '', time: 0, runner: 0 }); }
  start(session, prog) { this.pos.i = prog; this.chase.reset(); this.ghost = null; this.session = session; session.trace = session.trace || []; session.caught = session.caught || 0; session.met = session.met || 0; this.find(); }
  place(prog) { this.pos.i = prog; }
  find() { const s = this.session, t = this.ride.trail; this.key = Ghost.key(s.name, this.set.scale, s.source); const g = t && this.ghosts[this.key]; this.ghost = g && g.n === t.n ? new Ghost(g) : null; }
  update(dt, prog, idle) {
    const r = this.ride, t = r.trail, s = this.session; if (!t || !s) return; if (this.key !== Ghost.key(s.name, this.set.scale, s.source)) { s.mixed = this.key.split('|')[1] !== String(this.set.scale) || s.mixed; this.find(); } // changing the map scale mid-ride spoils the time
    this.time = r.time; this.pos.update(t, r.x, r.z); Ghost.record(s.trace, prog, r.time); if (!this.set.chase) { this.chase.on = false; return; }
    const v = r.speed * r.pace, was = this.chase.gap, e = this.chase.update(dt, { watts: r.watts, idle, off: this.pos.off, left: (t.n - 1 - this.pos.i) * t.length / t.n / Math.max(v, 1) }); if (this.chase.on) this.runner += Math.max(1, v + (e ? 0 : (this.chase.gap - was) / (dt || 1))) * dt; if (e === 'start') s.met++; if (e === 'caught') s.caught++; return e;
  }
  finish(total) { // returns how it compares with the best, and keeps the ride if it is the new one
    const s = this.session, t = this.ride.trail, old = this.ghost?.best.total; if (!s || !t || s.mixed) return null; if (old === undefined || total < old) this.ghosts[this.key] = Ghost.make(s.trace, t.n, total); return old === undefined ? { first: true } : { by: total - old };
  }
  end() { this.session = this.ghost = null; this.chase.on = false; }
  line() { // the large line at the top: the goblin first, then the ghost
    const c = this.chase; if (c.on) return { text: 'Goblin ' + Math.max(1, Math.round(c.gap)) + ' m ahead', small: c.effort < c.target * 1.1 ? 'Push past ' + Math.round(c.target * 1.25) + ' watts to catch it' : 'You are catching it', part: clampN(1 - c.gap / 35, 0, 1) };
    if (!this.ghost || !this.set.ghost || !this.session || this.time < 3) return null; const g = this.ghost.gap(this.pos.i, this.time), a = Math.abs(g); return { text: a < .5 ? 'Level with your best' : a.toFixed(a < 10 ? 1 : 0) + ' s ' + (g < 0 ? 'ahead of' : 'behind') + ' your best', small: 'Best ' + clock(this.ghost.best.total), good: g < 0 };
  }
}

// ---------- The ghost rider and the goblin, drawn with the rest of the overlay. Both are our own shapes. ----------
class RaceOverlay extends Overlay {
  constructor(canvas) {
    super(canvas); const mine = this.rig(); this.shared = null; Object.assign(this, { bike: new THREE.Group(), tilt: new THREE.Group(), body: new THREE.Group() }); this.bike.add(this.tilt); this.tilt.add(this.body); this.scene.add(this.bike); this.build(); this.ghostRig = this.rig(); Object.assign(this, mine);
    this.ghostRig.bike.traverse(m => { if (m.material && !m.material.map) { m.material.transparent = true; m.material.opacity = .5; m.material.color.lerp(new THREE.Color('#9fdcff'), .7); m.material.emissive?.set('#2b5f86'); } }); this.ghostRig.bike.visible = false; this.shade = { speed: 0, grade: 0, extra: 0, lean: 0, crank: 0 }; this.makeGoblin();
  }
  rig() { const { bike, tilt, body, wheels, legs, shared } = this; return { bike, tilt, body, wheels, legs, shared }; }
  makeGoblin() {
    const g = this.goblin = new THREE.Group(), skin = '#6f9a3c', cloth = '#7a4a2b', dark = '#2c2a22', add = (geo, c, p, s = [1, 1, 1], r = [0, 0, 0], to = g) => { const m = new THREE.Mesh(geo, this.mat(c)); m.position.set(...p); m.scale.set(...s); m.rotation.set(...r); to.add(m); return m; }, ball = new THREE.SphereGeometry(1, 12, 9), cone = new THREE.ConeGeometry(1, 1, 8), stick = new THREE.CylinderGeometry(.06, .05, .42, 7);
    add(ball, cloth, [0, .72, 0], [.24, .3, .2]); add(ball, skin, [0, 1.2, -.08], [.25, .23, .24]); for (const s of [-1, 1]) { add(cone, skin, [s * .38, 1.26, -.04], [.09, .36, .06], [0, 0, -s * 1.35]); add(ball, '#f4e9a8', [s * .1, 1.24, -.29], [.05, .05, .03]); } add(cone, skin, [0, 1.16, -.36], [.06, .18, .06], [-1.5, 0, 0]);
    add(ball, '#c9a227', [0, .95, .3], [.24, .27, .22]); add(ball, dark, [0, 1.2, .26], [.07, .07, .07]); this.limbs = [-1, 1].flatMap(s => [[s * .11, .48, 0, 1], [s * .27, .9, 0, -1]].map(([x, y, z, way]) => { const j = new THREE.Group(); j.position.set(x, y, z); g.add(j); add(stick, skin, [0, -.2, 0], [1, 1, 1], [0, 0, 0], j); if (way > 0) add(ball, dark, [0, -.42, -.05], [.08, .05, .14], [0, 0, 0], j); return { j, way: way * s }; })); this.bake(g); for (const l of this.limbs) this.bake(l.j); g.scale.setScalar(1.25); g.visible = false; this.scene.add(g);
  }
  put(o, p, ride, side) { o.position.set(p.x + Math.cos(p.heading) * side - ride.x, (p.h ?? ride.y) - ride.y, p.z + Math.sin(p.heading) * side - ride.z); o.rotation.y = -p.heading; }
  drawRace(ride, link, dt, race, first) {
    const t = ride.trail, c = race?.chase, G = this.ghostRig.bike, near = p => { const d = Math.hypot(p.x - link.x, p.z + link.z); return d > 2.5 && d < 180; }; G.visible = this.goblin.visible = false; if (!t || !race.session) return;
    if (race.ghost && race.set.ghost) { const i = race.ghost.where(race.time), p = trailAt(t, i), s = this.shade; if (near(p)) { const v = clampN((race.ghost.where(race.time + .5) - race.ghost.where(race.time - .5)) * t.length / t.n, 0, 30), going = ride.speed > .1; Object.assign(s, { speed: going ? v : 0, grade: p.grade }); if (going) s.crank += 85 / 60 * 2 * Math.PI * dt; const mine = this.rig(); Object.assign(this, this.ghostRig); this.pose(s, dt); Object.assign(this, mine); this.put(G, p, ride, 1.1); G.visible = true; } }
    if (c.on) { const p = trailAt(t, race.pos.i + c.gap * t.n / t.length), a = race.runner * 2.2, q = this.goblin; this.put(q, p, ride, 0); q.position.y += Math.abs(Math.sin(a)) * .12; for (const l of this.limbs) l.j.rotation.x = Math.sin(a) * .9 * l.way; q.visible = near(p); }
  }
}
