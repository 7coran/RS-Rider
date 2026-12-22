// ---------- Scene ----------
const $ = id => document.getElementById(id), touch = matchMedia('(pointer:coarse)').matches;
const renderer = new THREE.WebGLRenderer({ canvas: $('view'), antialias: true, powerPreference: 'high-performance' });
const scene = new THREE.Scene(), HAZE = new THREE.Color('#cfe3df'); scene.fog = new THREE.Fog(HAZE, 500, 4300);
const camera = new THREE.PerspectiveCamera(62, 1, .3, 9000);
scene.add(new THREE.HemisphereLight('#d8ecff', '#8d7a62', .62));
const sun = new THREE.DirectionalLight('#ffe2b0', .78); const SUN = new THREE.Vector3(-.55, .62, .42).normalize(); scene.add(sun, sun.target);
Object.assign(sun.shadow.camera, { left: -70, right: 70, top: 70, bottom: -70, near: 1, far: 400 }); sun.shadow.mapSize.set(2048, 2048); sun.shadow.bias = -.0012; sun.shadow.normalBias = .4;

const sky = new THREE.Mesh(new THREE.SphereGeometry(8000, 32, 16), new THREE.ShaderMaterial({ side: THREE.BackSide, depthWrite: false, fog: false, uniforms: { t: { value: 0 }, sun: { value: SUN } },
  vertexShader: 'varying vec3 d;void main(){d=position;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
  fragmentShader: `varying vec3 d;uniform float t;uniform vec3 sun;
float h(vec2 p){return fract(sin(dot(p,vec2(127.1,311.7)))*43758.5);}
float n(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(h(i),h(i+vec2(1,0)),f.x),mix(h(i+vec2(0,1)),h(i+1.),f.x),f.y);}
void main(){vec3 v=normalize(d);float y=max(v.y,0.);vec3 c=mix(vec3(.812,.89,.875),vec3(.25,.55,.72),pow(y,.55));
float s=max(dot(v,sun),0.);c+=vec3(1.,.72,.4)*(pow(s,9.)*.22+pow(s,900.)*1.5);
vec2 p=v.xz/(v.y+.16)*1.5+t*.004;float f=n(p)*.5+n(p*2.1)*.27+n(p*4.3)*.15+n(p*8.7)*.08;
c=mix(c,vec3(1.,.97,.92),smoothstep(.5,.78,f)*smoothstep(.02,.22,v.y)*.85);gl_FragColor=vec4(c,1.);}` }));
sky.renderOrder = -1; scene.add(sky);
const sea = new THREE.Mesh(new THREE.PlaneGeometry(20000, 20000), new THREE.MeshPhongMaterial({ color: '#2f98a3', transparent: true, opacity: .84, shininess: 60, specular: '#5a5140' })); sea.rotation.x = -Math.PI / 2; scene.add(sea);

// Ground: detailed tiles around the rider, one coarse sheet for the rest of the island
const TILE = 32, TS = TILE * CELL, REACH = 5, groundMat = new THREE.MeshLambertMaterial({ vertexColors: true });
function groundGeo(i0, j0, cells, st, skirt) {
  const n = cells / st + 1, pos = [], nor = [], col = [], idx = [];
  const v = (i, j, drop) => { const a = clamp(i, 0, N - 1), b = clamp(j, 0, N - 1), k = b * N + a; pos.push(i * CELL - HALF, H[k] - drop, j * CELL - HALF);
    const nx = (at(a - st, b) - at(a + st, b)) / (2 * st * CELL), nz = (at(a, b - st) - at(a, b + st)) / (2 * st * CELL), l = Math.hypot(nx, 1, nz); nor.push(nx / l, 1 / l, nz / l); col.push(COL[k * 3] / 255, COL[k * 3 + 1] / 255, COL[k * 3 + 2] / 255); };
  for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) v(i0 + i * st, j0 + j * st, 0);
  for (let j = 0; j < n - 1; j++) for (let i = 0; i < n - 1; i++) { const a = j * n + i; idx.push(a, a + n, a + 1, a + 1, a + n, a + n + 1); }
  if (skirt) for (let s = 0; s < 4; s++) { const base = pos.length / 3; for (let q = 0; q < n; q++) { const [i, j] = s === 0 ? [q, 0] : s === 1 ? [q, n - 1] : s === 2 ? [0, q] : [n - 1, q]; v(i0 + i * st, j0 + j * st, 14); if (q) { const t0 = j * n + i, t1 = s < 2 ? t0 - 1 : t0 - n, b0 = base + q, b1 = b0 - 1; idx.push(t0, t1, b0, t1, b1, b0, t0, b0, t1, t1, b0, b1); } } }
  const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new THREE.Float32BufferAttribute(nor, 3)); g.setAttribute('color', new THREE.Float32BufferAttribute(col, 3)); g.setIndex(idx); g.computeBoundingSphere(); return g;
}
const hole = { value: new THREE.Vector4() };
function addFar() {
  const m = new THREE.MeshLambertMaterial({ vertexColors: true });
  m.onBeforeCompile = s => { s.uniforms.hole = hole; s.vertexShader = s.vertexShader.replace('#include <common>', '#include <common>\nvarying vec2 wp;').replace('#include <begin_vertex>', '#include <begin_vertex>\nwp=position.xz;');
    s.fragmentShader = s.fragmentShader.replace('#include <common>', '#include <common>\nvarying vec2 wp;uniform vec4 hole;').replace('void main() {', 'void main() {\nif(wp.x>hole.x&&wp.x<hole.z&&wp.y>hole.y&&wp.y<hole.w)discard;'); };
  scene.add(new THREE.Mesh(groundGeo(0, 0, 1000, 8, false), m));
}
const tiles = new Map(); let queue = [];
function placeTiles(cx, cz, now) {
  hole.value.set((cx - REACH) * TS - HALF + 2, (cz - REACH) * TS - HALF + 2, (cx + REACH + 1) * TS - HALF - 2, (cz + REACH + 1) * TS - HALF - 2);
  const want = new Map(); for (let dz = -REACH; dz <= REACH; dz++) for (let dx = -REACH; dx <= REACH; dx++) want.set((cx + dx) + ',' + (cz + dz), { x: cx + dx, z: cz + dz, st: Math.max(Math.abs(dx), Math.abs(dz)) <= 2 ? 1 : 2, d: dx * dx + dz * dz });
  for (const [k, t] of tiles) if (!want.has(k)) { scene.remove(t.mesh); t.mesh.geometry.dispose(); tiles.delete(k); }
  queue = [...want].filter(([k, w]) => tiles.get(k)?.st !== w.st).sort((a, b) => a[1].d - b[1].d); if (now) pump(999);
}
function pump(n) { while (n-- > 0 && queue.length) { const [k, w] = queue.shift(), old = tiles.get(k), mesh = new THREE.Mesh(groundGeo(w.x * TILE, w.z * TILE, TILE, w.st, true), groundMat); mesh.receiveShadow = w.st === 1; scene.add(mesh); if (old) { scene.remove(old.mesh); old.mesh.geometry.dispose(); } tiles.set(k, { mesh, st: w.st }); } }

function roadTexture() {
  const c = document.createElement('canvas'); c.width = 128; c.height = 256; const g = c.getContext('2d'), r = rng(4); g.fillStyle = '#8b7f84'; g.fillRect(0, 0, 128, 256);
  for (let i = 0; i < 900; i++) { g.fillStyle = r() < .5 ? '#7d7177' : '#998d8f'; g.fillRect(r() * 128, r() * 256, 1 + r() * 4, 1 + r() * 4); }
  g.fillStyle = '#d9c39a'; g.fillRect(0, 0, 9, 256); g.fillRect(119, 0, 9, 256); g.fillStyle = '#f4ead2'; g.fillRect(61, 20, 6, 110);
  const t = new THREE.CanvasTexture(c); t.wrapS = t.wrapT = THREE.RepeatWrapping; t.anisotropy = 8; return t;
}
const roadParts = [];
function addRoads() {
  const m = new THREE.MeshLambertMaterial({ map: roadTexture(), polygonOffset: true, polygonOffsetFactor: -3, polygonOffsetUnits: -3 });
  for (const e of EDGES) for (let s = 0; s < e.n - 1; s += 40) {
    const pos = [], uv = [], nor = [], idx = [], end = Math.min(e.n - 1, s + 40);
    for (let i = s; i <= end; i++) { const b = bearing(e, i, 1), cx = Math.cos(b), cz = Math.sin(b), q = pos.length / 3; for (let k = 0; k < 5; k++) { const o = (k - 2) * 1.9, x = e.x[i] + cx * o, z = e.z[i] + cz * o; pos.push(x, heightAt(x, z) + (k % 4 ? .16 : .05), z); uv.push(k / 4, i * e.step / 9); nor.push(0, 1, 0); if (i < end && k < 4) idx.push(q + k, q + k + 1, q + k + 5, q + k + 1, q + k + 6, q + k + 5); } }
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setAttribute('normal', new THREE.Float32BufferAttribute(nor, 3)); g.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2)); g.setIndex(idx);
    const mesh = new THREE.Mesh(g, m); mesh.receiveShadow = true; scene.add(mesh); roadParts.push({ mesh, x: e.x[(s + end) >> 1], z: e.z[(s + end) >> 1] });
  }
}
// Merge simple shapes into one coloured geometry: [shape, colour, position, rotation, scale]
const B = (x, y, z) => new THREE.BoxGeometry(x, y, z), C = (a, b, h, n = 7) => new THREE.CylinderGeometry(a, b, h, n), I = (r, d = 0) => new THREE.IcosahedronGeometry(r, d), K = (r, h, n = 7) => new THREE.ConeGeometry(r, h, n);
function merge(parts) {
  const P = [], C3 = [], m = new THREE.Matrix4(), q = new THREE.Quaternion(), v = new THREE.Vector3();
  for (const [g0, c, p = [0, 0, 0], r = [0, 0, 0], s = [1, 1, 1]] of parts) { const g = g0.index ? g0.toNonIndexed() : g0, a = g.attributes.position, k = new THREE.Color(c); m.compose(new THREE.Vector3(...p), q.setFromEuler(new THREE.Euler(...r)), new THREE.Vector3(...s)); for (let i = 0; i < a.count; i++) { v.fromBufferAttribute(a, i).applyMatrix4(m); P.push(v.x, v.y, v.z); C3.push(k.r, k.g, k.b); } }
  const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(P, 3)); g.setAttribute('color', new THREE.Float32BufferAttribute(C3, 3)); g.computeVertexNormals(); return g;
}
const solid = new THREE.MeshLambertMaterial({ vertexColors: true }), range = (n, f) => Array.from({ length: n }, (_, i) => f(i));
const PLANTS = {
  round: { r: .8, g: () => merge([[C(.25, .45, 3.4), '#6b4a3c', [0, 1.7, 0]], [I(2.7, 1), '#7da04a', [0, 5, 0]], [I(1.9, 1), '#93b355', [1.6, 4.2, .6]], [I(1.7, 1), '#6b8f45', [-1.5, 4.3, -.8]]]) },
  pine: { r: .8, g: () => merge([[C(.25, .5, 4), '#54403a', [0, 2, 0]], [K(3, 5), '#2f5f50', [0, 5, 0]], [K(2.3, 4.6), '#3a6e5a', [0, 7.8, 0]], [K(1.5, 4), '#4b8168', [0, 10.4, 0]]]) },
  palm: { r: .6, g: () => merge([[C(.24, .42, 7.4), '#9a7a58', [.5, 3.6, 0], [0, 0, -.13]], ...range(8, i => [K(.55, 4.2, 4), i % 2 ? '#5f9a58' : '#78ad5e', [1 + Math.cos(i * .785) * 1.8, 7 - (i % 2) * .4, Math.sin(i * .785) * 1.8], [Math.sin(i * .785) * 1.9, 0, -Math.cos(i * .785) * 1.9], [1, 1, .4]]), [I(.4), '#c9803f', [1, 6.7, .3]]]) },
  lantern: { r: .8, g: () => merge([[C(.3, .5, 3.6), '#5b3a4a', [0, 1.8, 0]], [I(2.9, 1), '#a4557a', [0, 5.2, 0], [0, 0, 0], [1.15, .8, 1.15]], [I(1.8, 1), '#c56c72', [1.4, 6.3, 0]], ...range(7, i => [I(.36), '#ffe28a', [Math.cos(i * .9) * 2.7, 3.2 + (i % 3) * .5, Math.sin(i * .9) * 2.7]])]) },
  reeds: { r: 0, g: () => merge(range(11, i => [K(.13, 1.8 + (i % 4) * .35, 4), i % 3 ? '#8c9c58' : '#b9a765', [Math.cos(i * 2.4) * .28 * Math.sqrt(i) * 1.4, 1, Math.sin(i * 2.4) * .28 * Math.sqrt(i) * 1.4], [.1 * Math.sin(i), 0, .1 * Math.cos(i)]])) },
  bush: { r: 0, g: () => merge([[I(.9), '#c05a5c', [0, .4, 0], [0, 0, 0], [1.3, .7, 1.1]], [I(.6), '#d9806a', [.9, .35, .4]], [I(.6), '#9c4a5e', [-.8, .3, -.3]]]) },
  rock: { r: 1.3, g: () => merge([[I(1.5), '#96898a', [0, .5, 0], [.3, .6, 0], [1.2, .8, 1]], [I(.8), '#a89a96', [1.5, .2, .7]]]) },
  glass: { r: 1.4, g: () => merge([[K(.8, 6, 5), '#9fd6d2', [0, 2.6, 0], [.08, 0, .1]], [K(.55, 4, 5), '#c4e8e0', [1.1, 1.6, .3], [0, 0, -.3]], [K(.5, 3.2, 5), '#e6a9b4', [-.9, 1.2, .5], [.2, 0, .35]]]) }
};
const MIX = [[['round', .8], ['bush', 0], ['rock', .2]], [['pine', .75], ['round', .25]], [['pine', .7], ['rock', .3]], [['bush', .8], ['rock', .12], ['round', .08]], [['glass', .6], ['rock', .4]], [['palm', .85], ['rock', .15]], [['reeds', .85], ['round', .15]], [['lantern', .9], ['rock', .1]]], DENS = [.34, .95, .5, .75, .12, .42, .9, .6];
const CAP = 9000, plantMesh = {}, plantCache = new Map(), houseSpots = [];
function plantsIn(cx, cz) {
  const key = cx + ',' + cz; if (plantCache.has(key)) return plantCache.get(key); const r = rng(cx * 7919 + cz * 104729 + 11), out = [];
  if (cx >= 0 && cz >= 0 && cx < 32 && cz < 32) for (let i = 0; i < 190; i++) {
    const x = (cx + r()) * TS - HALF, z = (cz + r()) * TS - HALF, roll = r(), pick = r(), size = r(), rot = r(), k = cellAt(x, z), h = heightAt(x, z), g = RG[k];
    if (h < (g === 6 ? .1 : 1.4) || h > 260 || ROAD[k] > .82 || roll > DENS[g] * (.35 + 1.3 * smooth(-.25, .25, noise(x / 170, z / 170)))) continue;
    if (Math.abs(heightAt(x + 6, z) - h) > 4.5 || Math.abs(heightAt(x, z + 6) - h) > 4.5 || TOWNS.some(t => Math.hypot(t.x - x, t.z - z) < 125)) continue;
    let acc = 0, kind = MIX[g][0][0]; for (const [n, w] of MIX[g]) { acc += w; if (pick <= acc) { kind = n; break; } }
    const s = .75 + size * .7; out.push({ kind, x, y: h - .15, z, s, rot: rot * 6.28, tint: .86 + size * .24, o: [x, z, PLANTS[kind].r * s + .5] });
  }
  if (plantCache.size > 400) plantCache.clear(); plantCache.set(key, out); return out;
}
const dummy = new THREE.Object3D(), tint = new THREE.Color();
function put(mesh, n, x, y, z, rot, s, c) { dummy.position.set(x, y, z); dummy.rotation.set(0, rot, 0); dummy.scale.setScalar(s); dummy.updateMatrix(); mesh.setMatrixAt(n, dummy.matrix); mesh.setColorAt(n, c); }
function placePlants(cx, cz) {
  const count = {}, reach = quality > 1 ? 4 : 3; for (const k in plantMesh) count[k] = 0;
  for (let dz = -reach; dz <= reach; dz++) for (let dx = -reach; dx <= reach; dx++) for (const p of plantsIn(cx + dx, cz + dz)) if (count[p.kind] < CAP) put(plantMesh[p.kind], count[p.kind]++, p.x, p.y, p.z, p.rot, p.s, tint.setRGB(p.tint, p.tint, p.tint * .97));
  for (const k in plantMesh) { const m = plantMesh[k]; m.count = count[k]; m.instanceMatrix.needsUpdate = true; if (m.instanceColor) m.instanceColor.needsUpdate = true; }
}
obstacles = (x, z) => { const cx = Math.floor((x + HALF) / TS), cz = Math.floor((z + HALF) / TS); return plantsIn(cx, cz).map(p => p.o).concat(houseSpots.filter(h => Math.abs(h[0] - x) < 40 && Math.abs(h[1] - z) < 40)); };

const HOUSES = [
  () => merge([[B(8, 4.4, 6.4), '#f1e6d2', [0, 2.2, 0]], [C(0, 6, 3.6, 4), '#ffffff', [0, 6.1, 0], [0, .785, 0], [1, 1, .82]], [B(1.3, 2.4, .2), '#5a3b46', [0, 1.2, 3.25]], [B(1.2, 1.2, .2), '#4d7f8c', [-2.5, 2.5, 3.25]], [B(1.2, 1.2, .2), '#4d7f8c', [2.5, 2.5, 3.25]], [B(.9, 2.6, .9), '#a8938b', [2.4, 6.6, 0]]]),
  () => merge([[C(3.6, 4, 7, 9), '#eadcc6', [0, 3.5, 0]], [K(4.9, 4.4, 9), '#ffffff', [0, 9.1, 0]], [B(1.3, 2.4, .3), '#5a3b46', [0, 1.2, 3.85]], [B(1, 1.3, .3), '#4d7f8c', [0, 5, 3.6]]]),
  () => merge([[B(12, 3.4, 5.6), '#e6d3bd', [0, 1.7, 0]], [C(3.3, 3.3, 12.8, 3), '#ffffff', [0, 4.6, 0], [0, 0, Math.PI / 2], [.75, 1, 1.1]], ...range(4, i => [B(1.1, 1.3, .2), '#4d7f8c', [-4.2 + i * 2.8, 1.9, 2.85]])])];
const ROOF = ['#d98a5b', '#8fae8a', '#7fa3c4', '#c95f4a', '#a9d8d4', '#e9b45c', '#b8b06a', '#c987b0'];
const MARKS = [
  () => merge([[new THREE.TorusGeometry(15, 2.3, 6, 22), '#b9ab9c', [0, 17, 0]], [B(12, 4, 9), '#9c8d85', [0, 1.6, 0]], [I(2.6), '#ffc64a', [0, 17, 0]], [C(.2, .2, 14), '#5a3b46', [0, 24.5, 0]]]),
  () => merge([[C(3, 6, 30, 9), '#6b4d42', [0, 15, 0]], [I(12, 1), '#4d8264', [0, 34, 0], [0, 0, 0], [1.2, .8, 1.2]], [I(8, 1), '#6a9a68', [9, 28, 3]], [I(8, 1), '#3f7058', [-9, 29, -2]], [C(7, 7, 1, 10), '#d9b27a', [0, 13, 0]], [K(4, 5, 8), '#c95f4a', [0, 20, 0]]]),
  () => merge([[B(10, 34, 10), '#a7a3ab', [0, 17, 0]], [B(12, 2, 12), '#88828e', [0, 26, 0]], [K(8.5, 20, 4), '#4a6f9c', [0, 44, 0], [0, .785, 0]], [C(2.6, 3.6, 4.5, 10), '#ffc64a', [0, 30, 5.6]]]),
  () => merge([[C(4.5, 7.5, 24, 10), '#f0dfc8', [0, 12, 0]], [K(6, 6, 10), '#a8403c', [0, 27, 0]], [B(2, 3.4, .5), '#5a3b46', [0, 1.8, 7.3]], [C(.7, .7, 4), '#5a3b46', [0, 23, 5.6], [Math.PI / 2, 0, 0]]]),
  () => merge(range(6, i => [K(3.2 - i * .25, 46 - i * 6, 5), i % 2 ? '#e6a9b4' : '#9fd6d2', [Math.cos(i * 1.1) * i * 2.1, 20 - i * 3, Math.sin(i * 1.1) * i * 2.1], [.05 * Math.sin(i * 1.1) * i, 0, -.05 * Math.cos(i * 1.1) * i]])),
  () => merge([...range(6, i => [C(4.6 - i * .4, 5 - i * .4, 6, 12), i % 2 ? '#f6efe0' : '#e2725b', [0, 3 + i * 6, 0]]), [C(3.8, 3.8, .8, 12), '#5a3b46', [0, 36.4, 0]], [C(2, 2, 4, 8), '#ffe28a', [0, 38.6, 0]], [K(3.2, 3.4, 8), '#3d6d86', [0, 42.2, 0]]]),
  () => merge([...range(4, i => [C(.5, .8, 24, 6), '#6b5548', [i % 2 ? 5 : -5, 11, i < 2 ? 5 : -5], [i < 2 ? -.12 : .12, 0, i % 2 ? .12 : -.12]]), [B(11, 1, 11), '#8f7560', [0, 22, 0]], [B(6, 5, 6), '#c9bd8a', [0, 25, 0]], [C(0, 6.4, 5, 4), '#5f8a7a', [0, 30, 0], [0, .785, 0]], [I(1.6), '#ffe28a', [0, 34, 0]]]),
  () => merge([[C(1, 1.6, 40, 8), '#5b3a4a', [0, 20, 0]], ...range(5, i => [I(5.4 - i * .7, 1), i % 2 ? '#ffb45c' : '#ffe28a', [0, 9 + i * 7.6, 0], [0, 0, 0], [1, .72, 1]]), [K(2.4, 4, 8), '#a4557a', [0, 43, 0]]])];
const sails = [];
function label(text) { const c = document.createElement('canvas'); c.width = 512; c.height = 112; const g = c.getContext('2d'); g.font = '700 54px "Josefin Sans","Trebuchet MS",sans-serif'; const w = Math.min(490, g.measureText(text).width + 60); g.fillStyle = '#40263a'; g.beginPath(); g.moveTo(256 - w / 2 + 16, 10); g.lineTo(256 + w / 2 - 16, 10); g.lineTo(256 + w / 2, 51); g.lineTo(256 + w / 2 - 16, 92); g.lineTo(256 - w / 2 + 16, 92); g.lineTo(256 - w / 2, 51); g.fill(); g.fillStyle = '#fff8ea'; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText(text, 256, 55, 440); const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), fog: false, depthTest: false, transparent: true })); return s; }
function addTowns() {
  const spots = [[], [], []], r = rng(77);
  for (const t of TOWNS) {
    const free = (x, z, m) => nearestRoad(x, z).d > m; let best = null;
    for (let k = 0; k < 24; k++) { const a = k * .2618, x = t.x + Math.cos(a) * 34, z = t.z + Math.sin(a) * 34, d = nearestRoad(x, z).d; if (!best || d > best.d) best = { x, z, d }; }
    const g = new THREE.Mesh(MARKS[t.reg](), solid); g.position.set(best.x, heightAt(best.x, best.z) - .4, best.z); g.rotation.y = Math.atan2(t.x - best.x, t.z - best.z); g.castShadow = true; scene.add(g); houseSpots.push([best.x, best.z, 9]);
    if (t.reg === 3) { const s = new THREE.Mesh(merge(range(4, i => [B(2.6, 15, .3), '#fff3dd', [Math.sin(i * 1.571) * 9, Math.cos(i * 1.571) * 9, 0], [0, 0, -i * 1.571]]).concat([[I(1.2), '#5a3b46']])), solid); s.position.set(0, 23, 7.8); g.add(s); sails.push(s); }
    t.label = label(t.name); t.label.position.set(t.x, t.h + 62, t.z); scene.add(t.label);
    const mine = [[best.x, best.z]]; let made = 0;
    for (let k = 0; k < 260 && made < (t.id ? 18 : 28); k++) { const a = r() * 6.28, d = 20 + r() * 88, x = t.x + Math.cos(a) * d, z = t.z + Math.sin(a) * d; if (heightAt(x, z) < 1.5 || !free(x, z, 12) || mine.some(m => Math.hypot(m[0] - x, m[1] - z) < 16)) continue; mine.push([x, z]); made++; const n = nearestRoad(x, z), kind = r() * 3 | 0; spots[kind].push([x, z, Math.atan2(n.e.x[n.i] - x, n.e.z[n.i] - z), .85 + r() * .4, t.reg]); houseSpots.push([x, z, 6.5]); }
  }
  HOUSES.forEach((f, k) => { const m = new THREE.InstancedMesh(f(), solid, spots[k].length); spots[k].forEach(([x, z, a, s, g], i) => put(m, i, x, heightAt(x, z) - .5, z, a, s, tint.set(ROOF[g]).lerp(new THREE.Color('#ffffff'), .25))); m.frustumCulled = false; m.castShadow = m.receiveShadow = true; scene.add(m); });
  for (const k in PLANTS) { const m = plantMesh[k] = new THREE.InstancedMesh(PLANTS[k].g(), solid, CAP); m.setColorAt(0, tint.set('#fff')); m.frustumCulled = false; m.castShadow = true; m.count = 0; scene.add(m); }
}
// Halls: long timber interiors that the road runs straight through
const HALLS = [];
function addHalls() {
  const glow = [], wood = ['#8a5f48', '#6f4a3d'], L = 12; // 24 bays of 6 m
  for (const t of ['Oxlip Cross', 'Thornwick', 'Highbell', 'Emberlow', 'Saltglass', 'Palmhook', 'Kettlestone', 'Lanternfell'].map(n => TOWNS.find(t => t.name === n))) { // one great hall in each region
    let pick = null; for (const e of t.edges) { if (HALLS.some(h => h.e === e)) continue; const d = e.a === t.id ? 1 : -1, s = d > 0 ? 0 : e.n - 1, i = s + d * Math.round(215 / e.step); if (i < 30 || i > e.n - 30) continue; let bend = 0; for (let k = -L; k < L; k++) bend += Math.abs(wrap(bearing(e, i + k + 1, 1) - bearing(e, i + k, 1))); const other = EDGES.some(o => o !== e && o.x.some((x, k) => Math.hypot(x - e.x[i], o.z[k] - e.z[i]) < 60)); if (!other && e.y[i] > 3 && (!pick || bend < pick.bend)) pick = { e, i, bend }; }
    if (!pick) continue; const { e, i } = pick, parts = [], roof = ROOF[t.reg], ox = e.x[i], oy = e.y[i], oz = e.z[i];
    for (let k = -L; k < L; k++) { const j = i + k, b = bearing(e, j, 1), x = e.x[j] - ox, y = heightAt(e.x[j], e.z[j]) - oy, z = e.z[j] - oz, cx = Math.cos(b), cz = Math.sin(b), D = e.step + .9;
      for (const s of [-1, 1]) { parts.push([B(.35, 2.2, D), '#e9d9c0', [x + cx * 6.4 * s, y + 1, z + cz * 6.4 * s], [0, -b, 0]], [B(.35, 1.6, D), '#e9d9c0', [x + cx * 6.4 * s, y + 5.2, z + cz * 6.4 * s], [0, -b, 0]], [B(.7, 6.4, .7), wood[0], [x + cx * 6.2 * s, y + 3, z + cz * 6.2 * s], [0, -b, 0]], [B(8.2, .3, D + .3), roof, [x + cx * 3.6 * s, y + 7.9, z + cz * 3.6 * s], [0, -b, -s * .5]]); parts.push([I(.34), '#ffe28a', [x + cx * 4.6 * s, y + 4.7, z + cz * 4.6 * s]]); }
      parts.push([B(12.6, .45, .45), wood[1], [x, y + 6, z], [0, -b, 0]], [B(.4, 3.6, .4), wood[1], [x, y + 7.8, z], [0, -b, 0]]); if (k % 3 === 0) parts.push([B(1.6, 1.6, .12), REGIONS[t.reg].amp > 60 ? '#3d8f9c' : '#e2584a', [x, y + 5, z], [0, -b, 0]]);
    }
    for (const k of [-L - 1, L]) { // a lit arch at each end shows that you can ride in
      const j = i + k, b = bearing(e, j, 1), x = e.x[j] - ox, y = heightAt(e.x[j], e.z[j]) - oy, z = e.z[j] - oz, cx = Math.cos(b), cz = Math.sin(b);
      for (const s of [-1, 1]) glow.push([B(1, 8, 1), '#ffd45e', [ox + x + cx * 7 * s, oy + y + 4, oz + z + cz * 7 * s], [0, -b, 0]]); glow.push([B(15, 1, 1), '#ffd45e', [ox + x, oy + y + 8.4, oz + z], [0, -b, 0]], [K(2.2, 3, 4), '#fff3c4', [ox + x, oy + y + 10.4, oz + z], [0, -b, 0]]);
    }
    const sign = label('Great hall: ride in'); sign.position.set(ox, oy + 17, oz); scene.add(sign);
    const mesh = new THREE.Mesh(merge(parts), hallMat); mesh.position.set(ox, oy, oz); mesh.castShadow = mesh.receiveShadow = true; scene.add(mesh); HALLS.push({ e, i, t, sign, x: ox, z: oz }); for (let k = -L; k <= L; k += 2) for (const s of [-1, 1]) { const b = bearing(e, i + k, 1); houseSpots.push([e.x[i + k] + Math.cos(b) * 6.6 * s, e.z[i + k] + Math.sin(b) * 6.6 * s, 1.6]); }
  }
  scene.add(new THREE.Mesh(merge(glow), new THREE.MeshBasicMaterial({ vertexColors: true })));
}
const TRAIL = 60, trail = new THREE.InstancedMesh(merge([[B(.55, .06, 1.9), '#ffd45e', [-.55, 0, 0], [0, -.62, 0]], [B(.55, .06, 1.9), '#ffd45e', [.55, 0, 0], [0, .62, 0]]]), new THREE.MeshBasicMaterial({ vertexColors: true, fog: false }), TRAIL); trail.frustumCulled = false; trail.count = 0; scene.add(trail);
function placeTrail(t) { // glowing arrows along the road to the next stop
  let n = 0; if (R.dest >= 0 && R.e) { let e = R.e, dir = R.dir, i = R.i, left = 9 - (R.dist % 9), hops = 0; const d = distances(R.dest); while (n < TRAIL && hops < 6) { const s = i + dir * left / e.step; if (s < 0 || s > e.n - 1) { left -= (dir > 0 ? e.n - 1 - i : i) * e.step; const at = endTown(e, dir); if (at === R.dest) break; e = TOWNS[at].edges.slice().sort((a, b) => a.len + d[a.a === at ? a.b : a.a] - b.len - d[b.a === at ? b.b : b.a])[0]; dir = e.a === at ? 1 : -1; i = dir > 0 ? 0 : e.n - 1; hops++; continue; } const k = Math.round(s), b = bearing(e, k, dir), [x, z] = ahead(e, i, dir, left), px = x + Math.cos(b) * 1.7, pz = z + Math.sin(b) * 1.7; dummy.position.set(px, heightAt(px, pz) + .3, pz); dummy.rotation.set(0, -b, 0); dummy.scale.setScalar(.8 + .2 * Math.sin(t * 4 - n * .6)); dummy.updateMatrix(); trail.setMatrixAt(n++, dummy.matrix); left += 9; } }
  trail.count = n; trail.instanceMatrix.needsUpdate = true;
}
const hallMat = new THREE.MeshLambertMaterial({ vertexColors: true, side: THREE.DoubleSide, emissive: '#3a2a22' });
const balloons = [];
function addBalloons() { [['#e2725b', '#fff3dd'], ['#3d8f9c', '#ffc64a'], ['#a4557a', '#ffe28a']].forEach(([a, b], n) => { const g = merge([...range(8, i => [new THREE.SphereGeometry(9, 4, 10, i * .7854, .7854), i % 2 ? a : b, [0, 18, 0], [0, 0, 0], [1, 1.15, 1]]), [B(3, 2.4, 3), '#7a5644', [0, 3, 0]], [K(4, 6, 8), a, [0, 7.6, 0], [Math.PI, 0, 0]]]); for (let i = 0; i < 4; i++) { const m = new THREE.Mesh(g, solid), t = TOWNS[(n * 9 + i * 7) % TOWNS.length]; m.userData = { x: t.x + 260, z: t.z - 180, y: Math.max(t.h, 20) + 90 + i * 25, p: n + i * 2 }; scene.add(m); balloons.push(m); } }); }

// Rider. The model faces -z.
const bike = new THREE.Group(), tilt = new THREE.Group(); bike.add(tilt); scene.add(bike);
const paintMat = c => new THREE.MeshLambertMaterial({ color: c }); const parts = [];
function limb(r, c) { const m = new THREE.Mesh(C(r * .85, r, 1, 8), paintMat(c)); m.castShadow = true; tilt.add(m); return m; }
const UP = new THREE.Vector3(0, 1, 0), va = new THREE.Vector3(), vb = new THREE.Vector3();
function span(m, a, b) { va.set(...a); vb.set(...b).sub(va); const l = vb.length(); m.position.set(...a).addScaledVector(vb, .5); m.scale.set(1, l, 1); m.quaternion.setFromUnitVectors(UP, vb.normalize()); }
const ball = (r, c, p, s = [1, 1, 1]) => { const m = new THREE.Mesh(new THREE.SphereGeometry(r, 14, 10), paintMat(c)); m.position.set(...p); m.scale.set(...s); m.castShadow = true; tilt.add(m); return m; };
const wheels = [], legs = []; let fork;
function addRider() {
  for (const z of [-.52, .5]) { const w = new THREE.Group(); w.position.set(0, .34, z); const t = new THREE.Mesh(new THREE.TorusGeometry(.32, .028, 8, 26), paintMat('#2b2029')); t.rotation.y = Math.PI / 2; t.castShadow = true; w.add(t); for (let i = 0; i < 6; i++) { const s = new THREE.Mesh(B(.01, .62, .012), paintMat('#d9d2c6')); s.rotation.x = i * Math.PI / 6; w.add(s); } tilt.add(w); wheels.push(w); }
  const bb = [0, .3, .06], seat = [0, .92, .24], head = [0, .84, -.36], F = '#ffc64a';
  for (const [a, b, r] of [[bb, seat, .022], [bb, head, .026], [[0, .8, .2], head, .022], [bb, [0, .34, .5], .016], [[0, .8, .2], [0, .34, .5], .014], [head, [0, .34, -.52], .02], [[-.2, .95, -.42], [.2, .95, -.42], .016], [[0, .95, -.42], head, .018]]) span(limb(r, F), a, b);
  const st = new THREE.Mesh(B(.13, .05, .26), paintMat('#2b2029')); st.position.set(0, .95, .24); tilt.add(st);
  span(limb(.15, '#e2584a'), [0, 1.0, .2], [0, 1.4, -.14]); ball(.165, '#e2584a', [0, 1.39, -.12], [1.15, .9, .9]); ball(.16, '#33263f', [0, 1.03, .18], [1.05, .9, 1]);
  ball(.115, '#c98f6e', [0, 1.62, -.27]); ball(.135, '#fff3dd', [0, 1.67, -.25], [.95, .8, 1.25]);
  for (const s of [-1, 1]) { span(limb(.045, '#e2584a'), [s * .17, 1.4, -.14], [s * .23, 1.17, -.24]); span(limb(.036, '#c98f6e'), [s * .23, 1.17, -.24], [s * .19, .98, -.42]); legs.push({ s, thigh: limb(.075, '#33263f'), shin: limb(.05, '#c98f6e'), shoe: ball(.06, '#fff8ea', [0, 0, 0], [.8, .6, 1.7]), arm: limb(.013, '#8b7f84') }); }
}
function poseLegs() { for (const l of legs) { const a = R.crank + (l.s > 0 ? Math.PI : 0), x = l.s * .1, fy = .3 + Math.cos(a) * .165, fz = .06 - Math.sin(a) * .165, ay = fy + .09, az = fz + .03, hy = 1, hz = .19, dy = ay - hy, dz = az - hz, d = Math.min(.83, Math.hypot(dy, dz)), k = Math.acos(clamp((d * d + .43 * .43 - .42 * .42) / (2 * d * .43), -1, 1)), q = Math.atan2(-dz, -dy) + k, kn = [x, hy - Math.cos(q) * .43, hz - Math.sin(q) * .43]; span(l.thigh, [l.s * .09, hy, hz], kn); span(l.shin, kn, [x, ay, az]); l.shoe.position.set(x, fy + .03, fz - .03); span(l.arm, [l.s * .06, .3, .06], [l.s * .06, fy, fz]); } }
let quality = touch ? 1 : 2, view = 0, tileKey = '', camH = null, camY = null;
function setQuality(q) { quality = q; renderer.setPixelRatio(Math.min(devicePixelRatio || 1, q > 1 ? 2 : 1.4)); renderer.shadowMap.enabled = sun.castShadow = q > 1; scene.traverse(o => { if (o.material) o.material.needsUpdate = true; }); tileKey = ''; resize(); }
function resize() { renderer.setSize(innerWidth, innerHeight, false); camera.aspect = innerWidth / innerHeight; camera.fov = camera.aspect < 1 ? 74 : 60; camera.updateProjectionMatrix(); }
function stream() { // load ground and plants around the rider
  const cx = Math.floor((R.x + HALF) / TS), cz = Math.floor((R.z + HALF) / TS), key = cx + ',' + cz;
  if (key !== tileKey) { const first = !tileKey; tileKey = key; placeTiles(cx, cz, first); placePlants(cx, cz); for (const p of roadParts) p.mesh.visible = Math.hypot(p.x - R.x, p.z - R.z) < 1150; } pump(3);
}
function draw(dt, t, orbit) {
  stream();
bike.position.set(R.x, R.y + (near.d < 4.5 ? .16 : .02), R.z); bike.rotation.set(0, -R.h, 0); tilt.rotation.set(Math.atan(R.grade), 0, -R.lean, 'YXZ'); wheels.forEach(w => { w.rotation.x -= R.v * dt / .34; }); poseLegs();
  if (camH === null) { camH = R.h; camY = R.y; } camH = wrap(camH + wrap(R.h - camH) * Math.min(1, dt * 2.6)); camY += (R.y - camY) * Math.min(1, dt * 6);
  const [back, up, aim] = [[5.6, 2.5, 1.35], [17, 9, 1], [-.35, 1.72, 1.7]][view], a = orbit ? camH + .6 : camH, sx = Math.sin(a), sz = -Math.cos(a);
  const px = R.x - sx * back, pz = R.z - sz * back; camera.position.set(px, Math.max(camY + up - (view < 2 ? R.grade * back * .7 : 0), heightAt(px, pz) + .9), pz); camera.lookAt(R.x + sx * 9, camY + aim + R.grade * 9, R.z + sz * 9); tilt.visible = view < 2;
  scenery(t);
}
function scenery(t) { // everything except the rider and camera, so another program can supply those
  const sx = Math.sin(R.h), sz = -Math.cos(R.h);
  sky.position.copy(camera.position); sky.material.uniforms.t.value = t; sea.position.set(R.x, Math.sin(t * .5) * .06, R.z);
  sun.target.position.set(R.x + sx * 35, R.y, R.z + sz * 35); sun.position.copy(sun.target.position).addScaledVector(SUN, 200);
  for (const s of sails) s.rotation.z = t * .5; for (const b of balloons) { const u = b.userData; b.position.set(u.x + Math.sin(t * .02 + u.p) * 220, u.y + Math.sin(t * .13 + u.p) * 9, u.z + Math.cos(t * .017 + u.p) * 220); }
  placeTrail(t); for (const h of HALLS) { const d = Math.hypot(h.x - R.x, h.z - R.z); h.sign.visible = d > 95 && d < 1500; const s = clamp(d * .16, 24, 200); h.sign.scale.set(s, s * .22, 1); }
  for (const w of TOWNS) { const d = Math.hypot(w.x - R.x, w.z - R.z); w.label.visible = d > 170 && d < 2200; const s = clamp(d * .2, 36, 300); w.label.scale.set(s, s * .22, 1); }
  renderer.render(scene, camera);
}
