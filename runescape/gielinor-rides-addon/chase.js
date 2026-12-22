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
  constructor(ride, set, ghosts) { Object.assign(this, { ride, set, ghosts, pos: new TrailPos(), chase: new Chase(), items: new Pickups(), climbs: new Climbs(ride, ghosts), pacer: null, ghost: null, key: '', time: 0, runner: 0, mode: 0 }); }
  start(session, prog, route) {
    this.pos.i = prog; this.chase.reset(); this.ghost = this.pacer = null; this.items.list = []; this.climbs.list = []; this.climbs.now = null; this.session = session; Object.assign(session, { trace: session.trace || [], caught: session.caught || 0, met: session.met || 0, picked: session.picked || 0, streak: session.streak || 0, climbs: session.climbs || [], events: session.events || [] });
    if (this.ride.trail) { this.items.lay(this.ride.trail, prog); this.climbs.find(route); this.climbs.skip(prog); } this.find();
  }
  lost(prog) { // one message each time he leaves the route or rides it backwards
    const f = this.ride.on, back = f && f.dir < 0 && prog - f.i > 8 && prog < this.ride.trail.n - 14, off = !f && this.pos.off > 25; if (!back && !off) { if (this.pos.off < 12 && f) this.told = false; return; }
    if (this.told) return; this.told = true; return back ? 'You are riding the route backwards. Press U to turn around, or Back to route.' : 'You have left the route. Ride where you like, or press Back to route.';
  }
  place(prog) { this.pos.i = this.climbs.prev = prog; }
  keyNow() { const s = this.session; return Ghost.key(s.name, (this.ride.tile || this.set.scale), s.source, this.set.climbs && this.climbs.list.length); }
  find() { const t = this.ride.trail; this.key = this.keyNow(); const g = t && this.ghosts[this.key]; this.ghost = g && g.n === t.n ? new Ghost(g) : null; }
  update(dt, prog, idle) { // returns a message for the rider, or nothing
    const r = this.ride, t = r.trail, s = this.session, set = this.set; if (!t || !s) return; const key = this.keyNow(); if (this.key !== key) { const rest = k => k.replace(/\|(trainer|test)(?=\||$)/, ''); s.mixed = rest(this.key) !== rest(key) || s.mixed; this.find(); } // changing the map scale or the climbs mid-ride spoils the time
    this.time = r.time; const pos = this.pos.update(t, r.x, r.z), v = r.speed * r.pace, step = t.length / t.n; Ghost.record(s.trace, prog, r.time); let out; const note = k => s.events.push([Math.round(r.time), k]);
    const mode = set.pacer === 1 && this.ghost && set.ghost ? 0 : set.pacer; if (mode !== this.mode || mode && !this.pacer) { this.mode = mode; this.pacer = mode ? new Pacer(mode, pos) : null; } this.pacer?.update(dt, r, pos, !idle);
    if (set.items) { // a swerve for a cabbage leads back to the road and onwards; a real turn away does not
      if (r.on) this.along = r.heading; else if (!r.turnLeft && r.idle > .5 && this.pos.off < 25 && Math.abs(turnTo(r.heading - (this.along ?? r.heading))) < (this.items.list.some(q => q.state === 1 && Math.abs(q.i - pos) * step < 14) ? 1.6 : 1.25)) { r.on = { i: Math.min(t.n - 1, Math.round(pos)), dir: 1 }; r.seek = false; } // 1.25 is about 70 degrees from the way he was going; back to the same stretch, not another one close by
    }
    if (set.items) { const e = this.items.update(dt, pos, r.x, r.z); if (e === 'got') { s.picked++; note('cabbage'); s.streak = Math.max(s.streak, this.items.row); if (this.items.row % 5 === 0) out = this.items.row + ' cabbages in a row!'; } }
    if (set.climbs) { const e = this.climbs.update(pos, r.time, this.key); r.extra = Math.max(r.extra, this.climbs.push(pos)); if (e?.on) out = e.on.name + '. Beat the ogre to the top!'; else if (e?.won) { note(e.by === null || e.by < 0 ? 'climb won' : 'climb'); s.climbs.push({ name: e.name, time: e.time, by: e.by }); out = 'Top in ' + e.time.toFixed(1) + ' s. ' + (e.by === null ? 'The ogre is down. That is the time to beat.' : e.by < 0 ? 'The ogre is down, and it is a new best!' : e.by === 0 ? 'Level with your best. The ogre stands.' : 'The ogre wins by ' + e.by.toFixed(1) + ' s.'); } } else this.climbs.now = null;
    out = this.lost(prog) || out;
    if (!set.chase) { this.chase.on = false; return out; }
    const was = this.chase.gap, busy = set.climbs && this.climbs.near(pos, 15), e = this.chase.update(dt, { watts: r.watts, idle, off: this.pos.off, left: !this.chase.on && busy ? 0 : (t.n - 1 - pos) * step / Math.max(v, 1) }); if (this.chase.on) this.runner += Math.max(1, v + (e ? 0 : (this.chase.gap - was) / (dt || 1))) * dt; if (e === 'start') s.met++; if (e === 'caught') { s.caught++; note('goblin'); }
    return e === 'start' ? 'A goblin stole your lunch. Catch it!' : e === 'caught' ? 'Caught it! Lunch is safe.' : e === 'away' ? 'The goblin got away this time.' : out;
  }
  finish(total) { // returns how it compares with the best, and keeps the ride if it is the new one
    const s = this.session, t = this.ride.trail, old = this.ghost?.best.total; if (!s || !t || s.mixed) return null; if (old === undefined || total < old) this.ghosts[this.key] = Ghost.make(s.trace, t.n, total); return old === undefined ? { first: true } : { by: total - old };
  }
  end() { this.session = this.ghost = this.pacer = this.climbs.now = null; this.chase.on = false; this.ride.extra = 0; }
  haul() { const s = this.session; return !this.set.items || !s.picked ? '' : s.picked + (s.picked === 1 ? ' cabbage' : ' cabbages') + (this.items.row > 1 ? ', ' + this.items.row + ' in a row' : ''); }
  line() { // the large line at the top: goblin, then climb, then ghost, then pace rider, then cabbages
    const c = this.chase, m = this.climbs.now, say = g => { const a = Math.abs(g); return a < .5 ? 'Level with your best' : a.toFixed(a < 10 ? 1 : 0) + ' s ' + (g < 0 ? 'ahead of' : 'behind') + ' your best'; }, t = this.ride.trail; if (!this.session || !t) return null; const step = t.length / t.n, haul = this.haul(), join = (...a) => a.filter(Boolean).join('. ');
    if (c.on) return { text: 'Goblin ' + Math.max(1, Math.round(c.gap)) + ' m ahead', small: c.effort < c.target * 1.1 ? 'Push past ' + Math.round(c.target * 1.25) + ' watts to catch it' : 'You are catching it', part: clampN(1 - c.gap / 35, 0, 1) };
    if (m) { const g = this.climbs.gap(this.pos.i, this.time), n = m.c.b - m.c.a; return { text: m.c.name + ', ' + Math.max(1, Math.round((m.c.b - this.pos.i) * step * (this.ride.tile || this.set.scale))) + ' m to go', small: g === null ? 'First time up: set the time to beat' : say(g) + ' climb', part: clampN((this.pos.i - m.c.a) / n, 0, 1), good: g !== null && g < -.5 }; }
    if (this.ghost && this.set.ghost && this.time >= 3) { const g = this.ghost.gap(this.pos.i, this.time); return { text: say(g), small: join('Best ' + clock(this.ghost.best.total), haul), good: g <= -.5 }; }
    if (this.pacer && this.time >= 3) { const d = Math.round((this.pacer.i - this.pos.i) * step * (this.ride.tile || this.set.scale)); return { text: Math.abs(d) < 2 ? 'Beside the pace rider' : 'Pace rider ' + Math.abs(d) + ' m ' + (d > 0 ? 'ahead' : 'behind'), small: join(this.mode === 1 ? 'Riding along with you' : 'Holding ' + this.mode + ' watts', haul), good: d < -1 }; }
    return haul ? { text: haul, small: 'Steer into them' } : null;
  }
}

// ---------- Ghost, pace rider, goblin, ogre and cabbages, drawn with the rest of the overlay. All are our own shapes. ----------
class RaceOverlay extends Overlay {
  constructor(canvas) {
    super(canvas); this.ghostRig = this.another(); this.paceRig = this.another();
    this.ghostRig.bike.traverse(m => { if (m.material && !m.material.map) { m.material.transparent = true; m.material.opacity = .5; m.material.color.lerp(new THREE.Color('#9fdcff'), .7); m.material.emissive?.set('#2b5f86'); } }); this.paceRig.bike.traverse(m => { if (m.material && !m.material.map) m.material.color.multiply(new THREE.Color('#ff8a6a')); });
    this.shade = { speed: 0, grade: 0, extra: 0, lean: 0, crank: 0 }; this.goblin = this.creature('#6f9a3c', '#7a4a2b', true); this.goblin.g.scale.setScalar(1.25); this.ogre = this.creature('#8a7f9c', '#5b4636', false); this.ogre.g.scale.setScalar(3.2);
    const leaf = new THREE.IcosahedronGeometry(.34, 1), top = new THREE.IcosahedronGeometry(.23, 1); top.translate(0, .16, 0); this.leaves = [[leaf, '#4f9a3f'], [top, '#b5dc7c']].map(([g, c]) => { const m = new THREE.InstancedMesh(g, this.mat(c), 16); m.frustumCulled = false; m.count = 0; this.scene.add(m); return m; });
  }
  rig() { const { bike, tilt, body, wheels, legs, shared } = this; return { bike, tilt, body, wheels, legs, shared }; }
  another() { const mine = this.rig(); this.shared = null; Object.assign(this, { bike: new THREE.Group(), tilt: new THREE.Group(), body: new THREE.Group() }); this.bike.add(this.tilt); this.tilt.add(this.body); this.scene.add(this.bike); this.build(); this.bike.visible = false; const rig = this.rig(); Object.assign(this, mine); return rig; }
  creature(skin, cloth, sack) {
    const g = new THREE.Group(), dark = '#2c2a22', add = (geo, c, p, s = [1, 1, 1], r = [0, 0, 0], to = g) => { const m = new THREE.Mesh(geo, this.mat(c)); m.position.set(...p); m.scale.set(...s); m.rotation.set(...r); to.add(m); return m; }, ball = new THREE.SphereGeometry(1, 12, 9), cone = new THREE.ConeGeometry(1, 1, 8), stick = new THREE.CylinderGeometry(.06, .05, .42, 7);
    add(ball, cloth, [0, .72, 0], [.24, .3, .2]); add(ball, skin, [0, 1.2, -.08], [.25, .23, .24]); for (const s of [-1, 1]) { add(cone, skin, [s * .38, 1.26, -.04], [.09, .36, .06], [0, 0, -s * 1.35]); add(ball, '#f4e9a8', [s * .1, 1.24, -.29], [.05, .05, .03]); } add(cone, skin, [0, 1.16, -.36], [.06, .18, .06], [-1.5, 0, 0]);
    if (sack) { add(ball, '#c9a227', [0, .95, .3], [.24, .27, .22]); add(ball, dark, [0, 1.2, .26], [.07, .07, .07]); } const limbs = [-1, 1].flatMap(s => [[s * .11, .48, 0, 1], [s * .27, .9, 0, -1]].map(([x, y, z, way]) => { const j = new THREE.Group(); j.position.set(x, y, z); g.add(j); add(stick, skin, [0, -.2, 0], [1, 1, 1], [0, 0, 0], j); if (way > 0) add(ball, dark, [0, -.42, -.05], [.08, .05, .14], [0, 0, 0], j); return { j, way: way * s }; })); this.bake(g); for (const l of limbs) this.bake(l.j); g.visible = false; this.scene.add(g); return { g, limbs };
  }
  put(o, p, ride, side) { o.position.set(p.x + Math.cos(p.heading) * side - ride.x, (p.h ?? ride.y) - ride.y, p.z + Math.sin(p.heading) * side - ride.z); o.rotation.y = -p.heading; }
  rideOn(rig, p, speed, crank, ride, dt, side) { const mine = this.rig(); Object.assign(this, rig); this.pose(Object.assign(this.shade, { speed, crank, grade: p.grade }), dt); Object.assign(this, mine); this.put(rig.bike, p, ride, side); rig.bike.visible = true; }
  drawRace(ride, link, dt, race) {
    const t = ride.trail, { chase: c, climbs, pacer, items, set, ghost } = race, near = p => { const d = Math.hypot(p.x - link.x, p.z + link.z); return d > 2.5 && d < 180; }; for (const o of [this.ghostRig.bike, this.paceRig.bike, this.goblin.g, this.ogre.g]) o.visible = false; for (const m of this.leaves) m.count = 0; if (!t || !race.session) return; const going = ride.speed > .1, step = t.length / t.n, pos = race.pos.i;
    if (ghost && set.ghost) { const p = trailAt(t, ghost.where(race.time)), v = clampN((ghost.where(race.time + .5) - ghost.where(race.time - .5)) * step, 0, 30); if (going) this.turns = (this.turns || 0) + 85 / 60 * 2 * Math.PI * dt; if (near(p)) this.rideOn(this.ghostRig, p, going ? v : 0, this.turns || 0, ride, dt, 1.1); }
    if (pacer) { const p = trailAt(t, pacer.i); if (near(p)) this.rideOn(this.paceRig, p, pacer.speed, pacer.crank, ride, dt, -.9); }
    if (c.on) { const p = trailAt(t, pos + c.gap / step), a = race.runner * 2.2, q = this.goblin.g; this.put(q, p, ride, 0); q.position.y += Math.abs(Math.sin(a)) * .12; for (const l of this.goblin.limbs) l.j.rotation.x = Math.sin(a) * .9 * l.way; q.visible = near(p); }
    const b = set.climbs && climbs.list.find(k => pos > k.a - 40 / step && pos < k.b + 30 / step); if (b) { const p = trailAt(t, b.b), q = this.ogre.g; if (b !== this.foe) { this.foe = b; this.fall = 0; } this.fall = clampN(this.fall + (b.done && b.beaten ? dt * 1.4 : 0), 0, 1); this.put(q, p, ride, 4); q.rotation.set(0, Math.atan2(p.x - ride.x, p.z - ride.z), 0); q.rotateX(this.fall * this.fall * 1.5); const a = performance.now() / 300; for (const l of this.ogre.limbs) l.j.rotation.x = l.way * .12 * Math.sin(a); q.visible = near(p); }
    if (set.items) { const o = this.o; let n = 0; for (const q of items.list) { if (n >= 16) break; if (q.state === 2 || q.state === 1 && q.pop >= 1 || q.i < pos - 8 || q.i > pos + 90 / step) continue; const k = 1.3 * (1 - q.pop); o.position.set(q.x - ride.x, (q.h ?? ride.y) - ride.y + .4 + q.pop * 2.2, q.z - ride.z); o.rotation.set(0, performance.now() / 500, 0); o.scale.setScalar(k); o.updateMatrix(); for (const m of this.leaves) m.setMatrixAt(n, o.matrix); n++; } o.scale.setScalar(1); for (const m of this.leaves) { m.count = n; m.instanceMatrix.needsUpdate = true; } }
  }
}
