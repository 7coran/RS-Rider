// ---------- Cameras, and an original rider and bike on their own see-through canvas above the world ----------
class RiderView {
  constructor(canvas) {
    this.r = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true }); this.r.setClearColor(0, 0); this.scene = new THREE.Scene(); this.cam = new THREE.PerspectiveCamera(60, 1, .05, 60); this.mode = 0; this.h = null;
    this.scene.add(new THREE.HemisphereLight('#e6f1ff', '#80705c', .75)); const l = new THREE.DirectionalLight('#fff0d0', .7); l.position.set(-4, 6, 3); this.scene.add(l); this.bike = new THREE.Group(); this.tilt = new THREE.Group(); this.body = new THREE.Group(); this.bike.add(this.tilt); this.tilt.add(this.body); this.scene.add(this.bike); this.build(); this.size();
  }
  mat(c) { return new THREE.MeshLambertMaterial({ color: c }); }
  limb(r, c, to = this.tilt) { const m = new THREE.Mesh(new THREE.CylinderGeometry(r * .85, r, 1, 10), this.mat(c)); to.add(m); return m; }
  ball(r, c, p, s = [1, 1, 1], to = this.body) { const m = new THREE.Mesh(new THREE.SphereGeometry(r, 16, 12), this.mat(c)); m.position.set(...p); m.scale.set(...s); to.add(m); return m; }
  span(m, a, b) { const v = new THREE.Vector3(...b).sub(new THREE.Vector3(...a)), l = v.length(); m.position.set(...a).addScaledVector(v, .5); m.scale.set(1, l, 1); m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), v.normalize()); return m; }
  build() {
    const frame = '#2f8f9d', kit = '#f0b429', dark = '#26222e', skin = '#b97f5f'; this.wheels = [];
    for (const z of [-.52, .5]) { const w = new THREE.Group(); w.position.set(0, .34, z); const t = new THREE.Mesh(new THREE.TorusGeometry(.32, .028, 10, 32), this.mat(dark)); t.rotation.y = Math.PI / 2; w.add(t); for (let i = 0; i < 7; i++) { const s = new THREE.Mesh(new THREE.BoxGeometry(.01, .62, .01), this.mat('#d8d4cc')); s.rotation.x = i * Math.PI / 7; w.add(s); } this.tilt.add(w); this.wheels.push(w); }
    const bb = [0, .3, .06], head = [0, .84, -.36]; for (const [a, b, r] of [[bb, [0, .92, .24], .022], [bb, head, .026], [[0, .8, .2], head, .022], [bb, [0, .34, .5], .016], [[0, .8, .2], [0, .34, .5], .014], [head, [0, .34, -.52], .02], [[0, .95, -.42], head, .018]]) this.span(this.limb(r, frame), a, b);
    this.span(this.limb(.016, dark), [-.21, .95, -.42], [.21, .95, -.42]); for (const s of [-1, 1]) { this.span(this.limb(.017, dark), [s * .21, .95, -.42], [s * .21, .95, -.53]); this.span(this.limb(.017, dark), [s * .21, .95, -.53], [s * .21, .83, -.55]); this.ball(.04, skin, [s * .2, .975, -.45], [.9, .8, 1.3], this.tilt); this.span(this.limb(.036, skin), [s * .24, 1.17, -.22], [s * .2, .985, -.42]); this.span(this.limb(.046, kit, this.body), [s * .17, 1.4, -.14], [s * .24, 1.17, -.22]); }
    const comp = new THREE.Mesh(new THREE.BoxGeometry(.07, .015, .1), this.mat(dark)); comp.position.set(0, .985, -.46); comp.rotation.x = .3; this.tilt.add(comp); this.ball(.07, dark, [0, .95, .24], [1, .4, 1.9], this.tilt);
    this.span(this.limb(.15, kit, this.body), [0, 1, .2], [0, 1.4, -.14]); this.ball(.165, kit, [0, 1.39, -.12], [1.15, .9, .9]); this.ball(.16, dark, [0, 1.03, .18], [1.05, .9, 1]); this.ball(.112, skin, [0, 1.62, -.27]); this.ball(.135, '#f7f3ea', [0, 1.67, -.25], [.95, .8, 1.25]);
    this.legs = [-1, 1].map(s => ({ s, thigh: this.limb(.075, dark), shin: this.limb(.05, skin), shoe: this.ball(.06, '#f7f3ea', [0, 0, 0], [.8, .6, 1.7], this.tilt), arm: this.limb(.013, '#8d8791') }));
  }
  pose(ride, dt) {
    for (const w of this.wheels) w.rotation.x -= ride.speed * dt / .34; this.tilt.rotation.set(Math.atan(ride.grade - ride.extra), 0, -ride.lean, 'YXZ');
    for (const l of this.legs) { const a = ride.crank + (l.s > 0 ? Math.PI : 0), x = l.s * .1, fy = .3 + Math.cos(a) * .165, fz = .06 - Math.sin(a) * .165, ay = fy + .09, az = fz + .03, dy = ay - 1, dz = az - .19, d = Math.min(.83, Math.hypot(dy, dz)), k = Math.acos(clampN((d * d + .43 ** 2 - .42 ** 2) / (.86 * d), -1, 1)), q = Math.atan2(-dz, -dy) + k, n = [x, 1 - Math.cos(q) * .43, .19 - Math.sin(q) * .43]; this.span(l.thigh, [l.s * .09, 1, .19], n); this.span(l.shin, n, [x, ay, az]); l.shoe.position.set(x, fy + .03, fz - .03); this.span(l.arm, [l.s * .06, .3, .06], [l.s * .06, fy, fz]); }
  }
  size() { this.r.setPixelRatio(Math.min(devicePixelRatio || 1, 2)); this.r.setSize(innerWidth, innerHeight, false); this.cam.aspect = innerWidth / innerHeight; this.cam.updateProjectionMatrix(); }
  update(ride, dt) { // returns the camera for the world to use: position, the point it looks at, and the vertical field of view
    if (this.h === null) this.h = ride.heading; const first = this.mode === 1; this.h = turnTo(this.h + turnTo(ride.heading - this.h) * Math.min(1, dt * (first ? 9 : 2.8))); const sx = Math.sin(this.h), sz = -Math.cos(this.h), back = first ? .3 : 5.4, up = first ? 1.5 : 2.4, slope = ride.grade - ride.extra;
    const x = ride.x - sx * back, z = ride.z - sz * back, y = Math.max(ride.y + up - (first ? 0 : slope * back * .7), ride.ground(x, z) + .8), fov = this.cam.aspect < 1 ? 74 : first ? 76 : 60, cam = { x, y, z, lookX: ride.x + sx * 9, lookY: ride.y + (first ? .1 : 1.3) + slope * 9, lookZ: ride.z + sz * 9, fov };
    this.pose(ride, dt); this.body.visible = !first; this.bike.rotation.y = -ride.heading; this.cam.fov = fov; this.cam.position.set(x - ride.x, y - ride.y, z - ride.z); this.cam.lookAt(cam.lookX - ride.x, cam.lookY - ride.y, cam.lookZ - ride.z); this.cam.updateProjectionMatrix(); this.r.render(this.scene, this.cam); return cam;
  }
}
