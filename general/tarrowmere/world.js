// ---------- World: heightmap, regions, towns and roads. North is -z, units are metres. ----------
const N = 1001, CELL = 12, HALF = 6000;
const clamp = (v, a, b) => v < a ? a : v > b ? b : v;
const lerp = (a, b, t) => a + (b - a) * t;
const smooth = (a, b, v) => { const t = clamp((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); };
function rng(seed) { let s = seed >>> 0; return () => { s = s + 0x6D2B79F5 | 0; let t = Math.imul(s ^ s >>> 15, 1 | s); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
function hash(x, z) { let h = Math.imul(x, 374761393) + Math.imul(z, 668265263) + 90817 | 0; h = Math.imul(h ^ h >>> 13, 1274126177); return ((h ^ h >>> 16) >>> 0) / 4294967296; }
function noise(x, z) {
  const xi = Math.floor(x), zi = Math.floor(z); let u = x - xi, v = z - zi; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
  return lerp(lerp(hash(xi, zi), hash(xi + 1, zi), u), lerp(hash(xi, zi + 1), hash(xi + 1, zi + 1), u), v) * 2 - 1;
}
function fbm(x, z, o) { let s = 0, a = .5; for (let i = 0; i < o; i++) { s += a * noise(x, z); x = x * 2.03 + 17.1; z = z * 2.03 - 9.7; a *= .5; } return s; }

// name, centre, radius, hill size, ground colours, accent
const REGIONS = [
  { name: 'Oxlip Vale', x: 0, z: 600, r: 2600, amp: 60, a: [142, 176, 74], b: [205, 192, 92], line: 'Hedges, hay and gentle climbs' },
  { name: 'The Greywood', x: -2300, z: -1000, r: 2300, amp: 130, a: [58, 104, 78], b: [88, 124, 84], line: 'Tall trees, no hurry' },
  { name: 'Cairnhead', x: 300, z: -3000, r: 2500, amp: 430, a: [122, 142, 122], b: [150, 146, 140], line: 'The big climbs' },
  { name: 'Ember Downs', x: 2700, z: -1300, r: 2100, amp: 150, a: [186, 92, 72], b: [206, 138, 78], line: 'Red heather and windmills' },
  { name: 'Saltglass Flats', x: 3400, z: 1700, r: 2000, amp: 9, a: [236, 228, 214], b: [222, 206, 204], line: 'Flat, white and fast' },
  { name: 'Palmhook Coast', x: 900, z: 3700, r: 1900, amp: 42, a: [226, 200, 134], b: [150, 184, 104], line: 'Warm sand and sea air' },
  { name: 'Kettle Fen', x: -2300, z: 2300, r: 2100, amp: 10, a: [104, 142, 112], b: [146, 150, 92], line: 'Causeways through the reeds' },
  { name: 'Lanternfell', x: -4100, z: 500, r: 1500, amp: 100, a: [150, 100, 132], b: [196, 122, 112], line: 'Orchards that glow' }];
const TOWNS = [['Oxlip Cross', 0, 0, 700], ['Nether Bunting', 0, 1100, 1500], ['Haymarrow', 0, -1000, 1500], ['Millet End', 0, -500, -400],
['Thornwick', 1, -2100, -700], ['Mosshollow', 1, -3300, -1500], ['Duskbarrow', 1, -1700, -2100],
['Highbell', 2, 200, -3300], ['Frostrow', 2, -900, -3900], ['Skarn', 2, 1500, -3900], ['Lower Cairn', 2, 700, -1900],
['Emberlow', 3, 2300, -800], ['Redgorse', 3, 3500, -1900], ['Furnace Hill', 3, 2500, -2300], ['Kilnby', 3, 3900, -600],
['Saltglass', 4, 3000, 1100], ['Mirrorby', 4, 4300, 1700], ['Pale Reach', 4, 3000, 2600],
['Palmhook', 5, 700, 3400], ['Shellcombe', 5, 1900, 3900], ['Coral Stairs', 5, 800, 4700],
['Kettlestone', 6, -1900, 2000], ['Reedmere', 6, -3100, 2700], ['Eelpie', 6, -2000, 3400], ['Lowstilts', 6, -900, 2700],
['Lanternfell', 7, -4100, 300], ['Plumgate', 7, -3300, 900], ['Wickhollow', 7, -4600, 1100]]
  .map(([name, reg, x, z], id) => ({ id, name, reg, x, z, h: 0, edges: [] }));

const H = new Float32Array(N * N), RG = new Uint8Array(N * N), ROAD = new Float32Array(N * N), COL = new Uint8Array(N * N * 3);
const EDGES = [];
const at = (i, j) => H[clamp(j, 0, N - 1) * N + clamp(i, 0, N - 1)];
function heightAt(x, z) { // same triangles as the full-detail ground mesh
  const fx = clamp((x + HALF) / CELL, 0, N - 1.001), fz = clamp((z + HALF) / CELL, 0, N - 1.001), i = fx | 0, j = fz | 0, u = fx - i, v = fz - j, k = j * N + i;
  const a = H[k], b = H[k + 1], c = H[k + N], d = H[k + N + 1];
  return u + v <= 1 ? a + (b - a) * u + (c - a) * v : d + (c - d) * (1 - u) + (b - d) * (1 - v);
}
const cellAt = (x, z) => clamp(Math.round((z + HALF) / CELL), 0, N - 1) * N + clamp(Math.round((x + HALF) / CELL), 0, N - 1);
const regionAt = (x, z) => RG[cellAt(x, z)];

function rawGround(j0, j1) {
  const w = new Float64Array(REGIONS.length);
  for (let j = j0; j < j1; j++) for (let i = 0; i < N; i++) {
    const x = i * CELL - HALF, z = j * CELL - HALF, wx = x + 420 * noise(x / 900, z / 900 + 40), wz = z + 420 * noise(x / 900 + 70, z / 900);
    let land = -9, sum = 0, best = 0, amp = 0;
    REGIONS.forEach((r, n) => { const d = Math.hypot(wx - r.x, wz - r.z) / r.r; land = Math.max(land, 1 - d); w[n] = Math.exp(-9 * d * d); sum += w[n]; if (w[n] > w[best]) best = n; });
    REGIONS.forEach((r, n) => { amp += r.amp * w[n]; }); amp /= sum || 1;
    land += .3 * fbm(x / 1300 + 5, z / 1300, 4);
    const s = smooth(-.12, .3, land), e = .5 + fbm(x / 1100, z / 1100, 5), ridge = 1 - Math.abs(fbm(x / 1500 + 31, z / 1500, 4)) * 2.4, mt = w[2] / (sum || 1);
    let h = lerp(-26, 7, s) + s * smooth(0, .4, land) * amp * lerp(Math.max(0, e), clamp(ridge * .75 + e * .35, 0, 1.2), mt);
    if (best === 6) h -= 9 * smooth(.05, .3, noise(x / 260, z / 260)) * s; // fen pools
    H[j * N + i] = h; RG[j * N + i] = best;
  }
}
function settle() { // move towns onto dry land, level the ground under them
  for (const t of TOWNS) {
    const r = REGIONS[t.reg];
    for (let k = 0; k < 40 && heightAt(t.x, t.z) < 4; k++) { t.x = lerp(t.x, r.x, .06); t.z = lerp(t.z, r.z, .06); }
    t.h = Math.max(4, heightAt(t.x, t.z));
  }
  for (let k = 0; k < 200; k++) for (const a of TOWNS) for (const b of TOWNS) { // no town so high above its neighbours that the road up is a wall
    const d = Math.hypot(a.x - b.x, a.z - b.z) * .062; if (a.h - b.h > d) a.h = lerp(a.h, b.h + d, .5);
  }
  for (const t of TOWNS) {
    const want = t.h; let best = 1e9, bx = t.x, bz = t.z;
    for (let r = 0; r <= 800; r += 50) for (let a = 0; a < 6.28; a += .35) { const x = t.x + Math.cos(a) * r, z = t.z + Math.sin(a) * r, h = heightAt(x, z), c = Math.abs(h - want) + r * .06; if (h > 3.9 && c < best) { best = c; bx = x; bz = z; } }
    t.x = bx; t.z = bz; t.h = clamp(heightAt(bx, bz), 4, want + 5);
    each(t.x, t.z, 230, (k, d) => { H[k] = lerp(t.h, H[k], smooth(90, 230, d)); });
  }
}
function each(x, z, R, f) {
  const i0 = Math.max(0, Math.ceil((x - R + HALF) / CELL)), i1 = Math.min(N - 1, Math.floor((x + R + HALF) / CELL)), j0 = Math.max(0, Math.ceil((z - R + HALF) / CELL)), j1 = Math.min(N - 1, Math.floor((z + R + HALF) / CELL));
  for (let j = j0; j <= j1; j++) for (let i = i0; i <= i1; i++) { const d = Math.hypot(i * CELL - HALF - x, j * CELL - HALF - z); if (d <= R) f(j * N + i, d); }
}
function linkTowns() { // a road joins two towns when no third town lies between them
  for (const a of TOWNS) for (const b of TOWNS) {
    if (a.id >= b.id) continue;
    const mx = (a.x + b.x) / 2, mz = (a.z + b.z) / 2, r = Math.hypot(a.x - b.x, a.z - b.z) / 2;
    if (TOWNS.every(t => t === a || t === b || Math.hypot(t.x - mx, t.z - mz) >= r)) { const e = { id: EDGES.length, a: a.id, b: b.id }; EDGES.push(e); a.edges.push(e); b.edges.push(e); }
  }
}
const G = 201, GC = 60;
function findPath(a, b) { // A* that prefers gentle slopes and dry land
  const id = t => Math.round((t.z + HALF) / GC) * G + Math.round((t.x + HALF) / GC), s = id(a), g = id(b);
  const cost = new Float64Array(G * G).fill(1e9), from = new Int32Array(G * G).fill(-1), heap = [];
  const push = (f, n) => { let i = heap.length; heap.push([f, n]); while (i) { const p = i - 1 >> 1; if (heap[p][0] <= f) break; heap[i] = heap[p]; i = p; } heap[i] = [f, n]; };
  const pop = () => { const top = heap[0], l = heap.pop(); if (heap.length) { let i = 0; for (;;) { let c = 2 * i + 1; if (c >= heap.length) break; if (c + 1 < heap.length && heap[c + 1][0] < heap[c][0]) c++; if (heap[c][0] >= l[0]) break; heap[i] = heap[c]; i = c; } heap[i] = l; } return top; };
  const hy = n => at((n % G) * 5, (n / G | 0) * 5), est = n => Math.hypot(n % G - g % G, (n / G | 0) - (g / G | 0)) * GC;
  cost[s] = 0; push(est(s), s);
  while (heap.length) {
    const [f, n] = pop(); if (n === g) break; if (f > cost[n] + est(n) + .01) continue;
    const x = n % G, z = n / G | 0, h = hy(n);
    for (let dz = -1; dz <= 1; dz++) for (let dx = -1; dx <= 1; dx++) {
      if (!dx && !dz || x + dx < 0 || x + dx >= G || z + dz < 0 || z + dz >= G) continue;
      const m = n + dz * G + dx, d = Math.hypot(dx, dz) * GC, h2 = hy(m), sl = Math.abs(h2 - h) / d;
      const c = cost[n] + d * (1 + 90 * sl * sl + (h2 < 1.5 ? 4 : 0) + .5 * hash(m, 7));
      if (c < cost[m]) { cost[m] = c; from[m] = n; push(c + est(m), m); }
    }
  }
  const p = []; for (let n = from[g]; n !== s && n >= 0; n = from[n]) p.unshift([(n % G) * GC - HALF, (n / G | 0) * GC - HALF]);
  return [[a.x, a.z], ...p, [b.x, b.z]];
}
function buildRoad(e) {
  let p = findPath(TOWNS[e.a], TOWNS[e.b]);
  for (let k = 0; k < 6; k++) p = p.map((q, i) => i && i < p.length - 1 ? [(p[i - 1][0] + 2 * q[0] + p[i + 1][0]) / 4, (p[i - 1][1] + 2 * q[1] + p[i + 1][1]) / 4] : q);
  for (let k = 0; k < 3; k++) { const o = [p[0]]; for (let i = 0; i < p.length - 1; i++) { const [a, b] = [p[i], p[i + 1]]; o.push([a[0] * .75 + b[0] * .25, a[1] * .75 + b[1] * .25], [a[0] * .25 + b[0] * .75, a[1] * .25 + b[1] * .75]); } o.push(p[p.length - 1]); p = o; }
  let len = 0; const cum = [0]; for (let i = 1; i < p.length; i++) cum.push(len += Math.hypot(p[i][0] - p[i - 1][0], p[i][1] - p[i - 1][1]));
  const n = Math.max(4, Math.round(len / 6)) + 1; e.n = n; e.len = len; e.step = len / (n - 1);
  e.x = new Float32Array(n); e.z = new Float32Array(n); let y = new Float32Array(n);
  for (let i = 0, k = 0; i < n; i++) { const s = i * e.step; while (k < cum.length - 2 && cum[k + 1] < s) k++; const t = clamp((s - cum[k]) / (cum[k + 1] - cum[k] || 1), 0, 1); e.x[i] = lerp(p[k][0], p[k + 1][0], t); e.z[i] = lerp(p[k][1], p[k + 1][1], t); y[i] = Math.max(2.6, heightAt(e.x[i], e.z[i])); }
  y[0] = TOWNS[e.a].h; y[n - 1] = TOWNS[e.b].h;
  const steep = q => { let w = 0; for (let i = 1; i < n; i++) w = Math.max(w, Math.abs(q[i] - q[i - 1]) / e.step); return w; };
  const ramp = i => lerp(y[0], y[n - 1], i / (n - 1)), extra = Array.from(y, (v, i) => v - ramp(i)); let best = y;
  for (let W = 6; W < n && (W === 6 || steep(best) > .085); W = Math.ceil(W * 1.4)) { // widen the smoothing until the climb is rideable
    const sum = [0]; for (const v of extra) sum.push(sum[sum.length - 1] + v);
    best = Float32Array.from(y, (v, i) => { const a = Math.max(0, i - W), b = Math.min(n, i + W + 1); return ramp(i) + (sum[b] - sum[a]) / (b - a) * Math.min(1, i / W, (n - 1 - i) / W); });
  }
  y = best; e.y = y; e.seen = new Uint8Array(Math.ceil(n / 8));
}
function levelRoads() { // smooth the climbs to about 10%, with roads that meet or run close agreeing on height
  const all = [], grid = new Map(), key = (x, z) => Math.floor(x / 46) * 1000 + Math.floor(z / 46);
  for (const e of EDGES) for (let i = 0; i < e.n; i++) { const s = { e, i, near: [] }, k = key(e.x[i], e.z[i]); all.push(s); if (!grid.has(k)) grid.set(k, []); grid.get(k).push(s); }
  for (const s of all) for (let a = -1; a < 2; a++) for (let b = -1; b < 2; b++) for (const o of grid.get(key(s.e.x[s.i] + a * 46, s.e.z[s.i] + b * 46)) || []) if (o.e !== s.e) { const w = 1 - Math.hypot(o.e.x[o.i] - s.e.x[s.i], o.e.z[o.i] - s.e.z[s.i]) / 46; if (w > 0) s.near.push([o, w * w]); }
  const shared = all.filter(s => s.near.length && s.i && s.i < s.e.n - 1);
  for (let k = 0; k < 1200; k++) {
    for (const e of EDGES) if (e.rough !== false) for (let q = 1; q < 3; q++) for (let i = q; i < e.n - 1; i += 2) e.y[i] = (e.y[i - 1] + e.y[i + 1]) / 2;
    for (const s of shared) { let m = s.e.y[s.i], t = 1; for (const [o, w] of s.near) { m += o.e.y[o.i] * w; t += w; } s.e.y[s.i] = m / t; }
    if (k >= 80 && k % 20 === 0) { for (const e of EDGES) { e.rough = false; for (let i = 1; i < e.n; i++) if (Math.abs(e.y[i] - e.y[i - 1]) / e.step > .1) { e.rough = true; break; } } if (!EDGES.some(e => e.rough)) break; }
  }
}
function carveRoads() {
  const sw = new Float32Array(N * N), sh = new Float32Array(N * N);
  for (const e of EDGES) for (let i = 0; i < e.n; i++) each(e.x[i], e.z[i], 50, (k, d) => { const w = 1 - smooth(13, 50, d), q = Math.pow(w, 12) + 1e-9; sw[k] += q; sh[k] += q * e.y[i]; if (w > ROAD[k]) ROAD[k] = w; });
  for (let k = 0; k < N * N; k++) if (ROAD[k] > 0) H[k] = lerp(H[k], sh[k] / sw[k], ROAD[k]);
}
function paint() {
  const mix = (a, b, t) => [lerp(a[0], b[0], t), lerp(a[1], b[1], t), lerp(a[2], b[2], t)];
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const k = j * N + i, x = i * CELL, z = j * CELL, h = H[k], r = REGIONS[RG[k]];
    const sl = Math.hypot(at(i + 1, j) - at(i - 1, j), at(i, j + 1) - at(i, j - 1)) / 24, g = 1 + (hash(i, j) - .5) * .09;
    let c = mix(r.a, r.b, smooth(-.25, .3, fbm(x / 190, z / 190, 3)));
    c = mix(c, [226, 206, 156], 1 - smooth(1.6, 4.2, h)); // beach
    c = mix(c, [128, 116, 118], smooth(.42, .75, sl)); // bare rock
    if (RG[k] === 2) c = mix(c, [246, 249, 255], smooth(150, 230, h + 40 * noise(x / 120, z / 120)) * (1 - smooth(.7, 1.1, sl)));
    if (h < 0) c = mix(c, [44, 110, 122], smooth(0, -14, h));
    COL[k * 3] = clamp(c[0] * g, 0, 255); COL[k * 3 + 1] = clamp(c[1] * g, 0, 255); COL[k * 3 + 2] = clamp(c[2] * g, 0, 255);
  }
}
function* buildWorld() { // yields progress from 0 to 1
  for (let j = 0; j < N; j += 91) { rawGround(j, Math.min(N, j + 91)); yield .5 * j / N; }
  settle(); linkTowns(); yield .52;
  for (const e of EDGES) { buildRoad(e); if (e.id % 4 === 0) yield .52 + .33 * e.id / EDGES.length; }
  levelRoads(); yield .88; carveRoads(); yield .92; planRoutes(); paint(); yield 1;
}
function distances(target) { // shortest road distance from every town to the target
  const d = TOWNS.map(() => Infinity), done = new Set(); d[target] = 0;
  for (;;) { let n = -1; d.forEach((v, i) => { if (!done.has(i) && v < Infinity && (n < 0 || v < d[n])) n = i; }); if (n < 0) return d; done.add(n); for (const e of TOWNS[n].edges) { const m = e.a === n ? e.b : e.a; d[m] = Math.min(d[m], d[n] + e.len); } }
}
const roadBetween = (a, b) => TOWNS[a].edges.filter(e => e.a === b || e.b === b).sort((p, q) => p.len - q.len)[0];
function pathTo(a, b) { const d = distances(b), out = [a]; while (a !== b) { a = TOWNS[a].edges.map(e => [e.len + d[e.a === a ? e.b : e.a], e.a === a ? e.b : e.a]).sort((p, q) => p[0] - q[0])[0][1]; out.push(a); } return out; }
function measure(stops) { let len = 0, climb = 0; for (let i = 1; i < stops.length; i++) { const p = pathTo(stops[i - 1], stops[i]); for (let k = 1; k < p.length; k++) { const e = roadBetween(p[k - 1], p[k]), up = e.a === p[k - 1] ? 1 : -1; len += e.len; for (let j = 1; j < e.n; j++) climb += Math.max(0, (e.y[j] - e.y[j - 1]) * up); } } return { len, climb }; }
const ROUTES = [];
function planRoutes() { // loops found on the real road network, spread over the island
  const r = rng(12), bands = [['Short', 3500, 7500, 3], ['Medium', 7500, 13500, 3], ['Long', 13500, 24000, 2]], pool = [[], [], []], seen = new Set();
  for (let k = 0; k < 30000; k++) {
    const s = r() * TOWNS.length | 0, p = [s], used = new Set(p); let len = 0;
    for (let q = 0; q < 14; q++) { const at = p[p.length - 1], o = TOWNS[at].edges[r() * TOWNS[at].edges.length | 0], n = o.a === at ? o.b : o.a; if (n === s && p.length > 2) { len += o.len; p.push(s); break; } if (used.has(n)) break; used.add(n); p.push(n); len += o.len; }
    if (p.length < 4 || p[p.length - 1] !== s) continue; const id = [...new Set(p)].sort((a, b) => a - b).join(), b = bands.findIndex(x => len >= x[1] && len < x[2]); if (b < 0 || seen.has(id)) continue; seen.add(id); pool[b].push(p);
  }
  const worn = new Map(); bands.forEach(([kind, , , want], b) => { for (let k = 0; k < want && pool[b].length; k++) { const cost = p => p.slice(1).reduce((s, t) => s + (worn.get(t) || 0), 0) / p.length; let best = 0; pool[b].forEach((p, i) => { if (cost(p) < cost(pool[b][best])) best = i; }); const p = pool[b].splice(best, 1)[0]; for (const t of p) worn.set(t, (worn.get(t) || 0) + 1); const far = p[p.length >> 1]; ROUTES.push({ kind, stops: p, name: TOWNS[p[0]].name + ' to ' + TOWNS[far].name + ' and back', ...measure(p) }); } });
  const left = new Set(TOWNS.map(t => t.id)), tour = [0]; left.delete(0); while (left.size) { const d = distances(tour[tour.length - 1]), n = [...left].sort((a, b) => d[a] - d[b])[0]; tour.push(n); left.delete(n); } tour.push(0); ROUTES.push({ kind: 'Epic', stops: tour, name: 'Grand tour of every town', ...measure(tour) });
}
function nearestRoad(x, z) { let b = 1e18, e0 = null, i0 = 0; for (const e of EDGES) for (let i = 0; i < e.n; i++) { const dx = e.x[i] - x, dz = e.z[i] - z, d = dx * dx + dz * dz; if (d < b) { b = d; e0 = e; i0 = i; } } return { e: e0, i: i0, d: Math.sqrt(b) }; }
