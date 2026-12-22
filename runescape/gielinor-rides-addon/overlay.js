// ---------- Rider, trail arrows, checkpoint gates and signs on a see-through canvas over the page ----------
class Overlay extends RiderView {
  constructor(canvas) {
    super(canvas); this.cam.far = 220; this.cam.rotation.order = 'YXZ'; this.marks = new THREE.Group(); this.scene.add(this.marks); this.signs = [];
    const s = new THREE.Shape([[0, .55], [.55, -.1], [.55, -.5], [0, .1], [-.55, -.5], [-.55, -.1]].map(p => new THREE.Vector2(...p))), g = new THREE.ShapeGeometry(s); g.rotateX(-Math.PI / 2); this.arrows = new THREE.InstancedMesh(g, new THREE.MeshBasicMaterial({ color: '#ffd24a', transparent: true, opacity: .9, side: THREE.DoubleSide }), 40); this.arrows.frustumCulled = false; this.scene.add(this.arrows); this.o = new THREE.Object3D();
  }
  label(text, color) { const c = document.createElement('canvas'), g = c.getContext('2d'), f = '600 44px system-ui,sans-serif'; g.font = f; const w = Math.ceil(g.measureText(text).width) + 48; c.width = w; c.height = 76; g.font = f; g.fillStyle = color; g.beginPath(); g.rect(0, 0, w, 76); g.fill(); g.fillStyle = '#fff'; g.textBaseline = 'middle'; g.fillText(text, 24, 40); const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), depthTest: false })); s.scale.set(w / 76, 1, 1); return s; }
  setSigns(list) { // { x, z, h, text, color, posts, heading }
    this.marks.traverse(m => { m.geometry?.dispose(); m.material?.map?.dispose(); m.material?.dispose(); }); this.marks.clear(); this.signs = list.map(d => { const g = new THREE.Group(), s = this.label(d.text, d.color); s.position.y = d.posts ? 5 : 4; g.add(s); const m = new THREE.MeshLambertMaterial({ color: d.color }); for (const x of d.posts ? [-2.4, 2.4] : [0]) { const p = new THREE.Mesh(new THREE.CylinderGeometry(.08, .1, d.posts ? 4.4 : 3.4, 8), m); p.position.set(x, d.posts ? 2.2 : 1.7, 0); g.add(p); } if (d.posts) { const b = new THREE.Mesh(new THREE.BoxGeometry(4.9, .25, .12), m); b.position.y = 4.4; g.add(b); } g.rotation.y = -(d.heading || 0); this.marks.add(g); return { d, g, s, w: s.scale.x }; });
  }
  draw(ride, link, dt, first, fov) {
    this.pose(ride, dt); this.body.visible = !first; this.bike.rotation.y = -ride.heading; const X = ride.x, Y = ride.y, Z = ride.z, c = this.cam; c.fov = fov; c.position.set(link.x - X, link.h - Y, -link.z - Z); c.rotation.set(link.pitch * 2 * Math.PI / link.site.circle, -link.rad, 0); c.updateProjectionMatrix();
    let n = 0; const t = ride.trail, o = this.o; if (t) { const f = ride.on || { i: ride.near ? ride.near.i : 0, dir: 1 }; for (let k = 1; k < 40 && n < 40; k++) { let i = f.i - f.i % 2 + f.dir * k * 2; if (t.loop) i = (i % t.n + t.n) % t.n; if (i < 0 || i >= t.n) break; const j = ride.idx(i + f.dir), y = t.H ? t.H[i] : ride.free; if (j === i) break; o.position.set(t.X[i] - X, y - Y + .12, t.Z[i] - Z); o.rotation.set(0, -Math.atan2(t.X[j] - t.X[i], -(t.Z[j] - t.Z[i])), 0); o.updateMatrix(); this.arrows.setMatrixAt(n++, o.matrix); } } this.arrows.count = n; this.arrows.instanceMatrix.needsUpdate = true;
    // from afar only the next gate shows, and nothing is drawn right in front of the camera
    for (const { d, g, s, w } of this.signs) { const far = Math.hypot(d.x - link.x, d.z + link.z); g.visible = far < 200 && far > 6 && (!d.posts || far < 40 || d.text === this.next); g.position.set(d.x - X, d.h - Y, d.z - Z); const k = Math.max(.7, far / 22); s.scale.set(w * k, k, 1); s.position.y = (d.posts ? 5 : 3.8) + k / 2; }
    this.r.render(this.scene, c);
  }
}
