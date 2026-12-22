// Moves the map page you have open as you pedal. It holds no map data and saves none:
// it only drags and zooms the page, the way a mouse would.
(() => {
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), wrap = a => Math.atan2(Math.sin(a), Math.cos(a));
  const KEY = 'kickr-map-ride', S = Object.assign({ pace: 1, mass: 85, hills: 0, dist: 0 }, (() => { try { return JSON.parse(localStorage.getItem(KEY)); } catch { return {}; } })());
  const R = { watts: 0, cad: 0, v: 0, h: 0, steer: 0, turn: 0, grade: 0, sim: false, trainer: false, on: false };
  const input = { left: false, right: false };
  const save = () => { try { localStorage.setItem(KEY, JSON.stringify(S)); } catch {} };

  // ---- Trainer: standard Fitness Machine first, Wahoo's own control for older firmware, then plain power ----
  const WAHOO = 'a026e005-0a7d-4ab3-97fa-f1500f9feb8b', T = { dev: null, cp: null, wahoo: false, rev: null, seen: 0, sent: 0, last: null, busy: false };
  function parseBike(d) {
    const f = d.getUint16(0, true), out = {}; let o = 2; if (!(f & 1)) o += 2; if (f & 2) o += 2;
    if (f & 4) { out.cad = d.getUint16(o, true) / 2; o += 2; } if (f & 8) o += 2; if (f & 16) o += 3; if (f & 32) o += 2;
    if (f & 64) out.watts = d.getInt16(o, true); return out;
  }
  function parsePower(d) {
    const f = d.getUint16(0, true), out = { watts: d.getInt16(2, true) }; let o = 4; if (f & 1) o++; if (f & 4) o += 2; if (f & 16) o += 6;
    if (f & 32) { const n = d.getUint16(o, true), t = d.getUint16(o + 2, true); if (T.rev) { const dt = t - T.rev[1] & 65535; if (dt) out.cad = (n - T.rev[0] & 65535) / dt * 61440; } T.rev = [n, t]; } return out;
  }
  const bytes = (n, f) => { const b = new DataView(new ArrayBuffer(n)); f(b); return b.buffer; };
  const gradeFtms = g => bytes(7, b => { b.setUint8(0, 0x11); b.setInt16(3, Math.round(g * 10000), true); b.setUint8(5, 50); b.setUint8(6, 41); });
  const simWahoo = () => bytes(7, b => { b.setUint8(0, 0x43); b.setUint16(1, S.mass * 100, true); b.setUint16(3, 50, true); b.setUint16(5, 408, true); });
  const gradeWahoo = g => bytes(3, b => { b.setUint8(0, 0x46); b.setUint16(1, Math.round((g + 1) * 32767.5), true); });
  const write = (c, v) => c.writeValueWithResponse ? c.writeValueWithResponse(v) : c.writeValue(v);
  const feed = o => { if (R.sim) return; if (o.watts != null) R.watts = Math.max(0, o.watts); if (o.cad != null) R.cad = o.cad; T.seen = performance.now(); };
  async function openTrainer(dev) {
    const gatt = await dev.gatt.connect(); T.cp = null; T.wahoo = false; T.rev = null; T.last = null; let ok = false, bike = false;
    const sub = async (s, id, f) => { const c = await s.getCharacteristic(id); c.addEventListener('characteristicvaluechanged', e => f(e.target.value)); await c.startNotifications(); return c; };
    try {
      const s = await gatt.getPrimaryService(0x1826);
      try { await sub(s, 0x2AD2, v => { const o = parseBike(v); if (o.watts != null) bike = true; feed(o); }); ok = true; } catch {}
      try { const cp = await sub(s, 0x2AD9, () => {}); await write(cp, Uint8Array.of(0)); await write(cp, Uint8Array.of(7)); T.cp = cp; } catch {}
    } catch {}
    try {
      const s = await gatt.getPrimaryService(0x1818); await sub(s, 0x2A63, v => { const o = parsePower(v); if (!bike) feed(o); }); ok = true;
      if (!T.cp) try { const cp = await sub(s, WAHOO, () => {}); await write(cp, Uint8Array.of(0x20, 0xEE, 0xFC)); await write(cp, simWahoo()); T.cp = cp; T.wahoo = true; } catch {}
    } catch {}
    if (!ok) throw new Error('it does not send pedalling power');
    R.trainer = true; R.sim = false; R.watts = 0;
  }
  async function connect() {
    if (!navigator.bluetooth) return note('This browser has no Bluetooth access. Use Chrome or Edge on Windows.');
    try {
      const dev = await navigator.bluetooth.requestDevice({ filters: [{ services: [0x1826] }, { services: [0x1818] }, { namePrefix: 'KICKR' }, { namePrefix: 'Wahoo' }], optionalServices: [0x1826, 0x1818] });
      const name = dev.name || 'the trainer'; note('Connecting to ' + name + '…'); await openTrainer(dev);
      if (T.dev !== dev) dev.addEventListener('gattserverdisconnected', async () => {
        R.watts = R.cad = 0; T.cp = null; note('Trainer lost. Reconnecting…');
        for (let k = 1; k < 7; k++) { await new Promise(r => setTimeout(r, 1500 * k)); try { await openTrainer(dev); return note('Connected to ' + name + '.'); } catch {} }
        note('Trainer lost. Wake it up and press Connect KICKR.');
      });
      T.dev = dev; note('Connected to ' + name + (T.cp ? '.' : '. It sends power, but its resistance cannot be changed from here.')); start();
    } catch (e) { note(e.name === 'NotFoundError' ? 'No trainer picked.' : 'Could not connect: ' + e.message); }
  }
  async function sendGrade(now) {
    if (!T.cp || T.busy || now - T.sent < 1000) return; const g = Math.round(R.grade * 1000) / 1000; if (g === T.last) return;
    T.busy = true; T.sent = now; try { await write(T.cp, T.wahoo ? gradeWahoo(g) : gradeFtms(g)); T.last = g; } catch {} T.busy = false;
  }

  // ---- Ride ----
  function step(dt) {
    const want = input.left || input.right ? (input.right ? 1 : 0) - (input.left ? 1 : 0) : R.turn > 0 ? 1.3 : 0;
    if (R.turn > 0) R.turn -= Math.max(0, R.steer) * 1.7 * dt; if (input.left || input.right) R.turn = 0;
    R.steer += (want - R.steer) * Math.min(1, dt * 8); R.h = wrap(R.h + R.steer * 1.7 * dt);
    const s = S.dist; R.grade = S.hills * (Math.sin(s / 190) * .55 + Math.sin(s / 83 + 2) * .45); // made-up rollers, the map has no heights
    const drive = R.watts * .975 / Math.max(R.v, .7), hill = 9.81 * S.mass * R.grade, roll = 9.81 * S.mass * .005, air = .204 * R.v * R.v;
    R.v = clamp(R.v + (drive - hill - (R.v > .05 || drive > hill + roll ? roll : 0) - air) / S.mass * dt, 0, 24);
    const m = R.v * S.pace * dt; S.dist += R.v * dt; return m; // one map square counts as one metre
  }

  // ---- Moving the page: one long, invisible drag, let go and picked up again every few seconds ----
  const D = { on: false, x: 0, y: 0, born: 0, still: 0, hold: 0, owe: [0, 0] };
  const mouse = (type, to) => to.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, view: window, clientX: D.x, clientY: D.y, button: 0, buttons: type === 'mouseup' ? 0 : 1 }));
  const mapEl = () => document.querySelector('.leaflet-container');
  function drop() { if (D.on) { mouse('mouseup', mapEl() || document.body); D.on = false; } }
  function move(dx, dy, now) {
    D.owe[0] += dx; D.owe[1] += dy; if (now < D.hold) return;
    if (D.on && now - D.born > 6000) { if (!D.still) D.still = now; if (now - D.still < 70) return; drop(); } // a short pause first, so the page does not coast
    if (Math.hypot(...D.owe) < .4) return;
    if (!D.on) { D.x = innerWidth / 2; D.y = innerHeight / 2; mouse('mousedown', mapEl()); D.on = true; D.born = now; D.still = 0; }
    D.x -= D.owe[0]; D.y -= D.owe[1]; D.owe = [0, 0]; mouse('mousemove', mapEl());
  }
  const zoomLevel = () => { let z = null; for (const i of document.querySelectorAll('.leaflet-tile')) { const m = i.src.match(/level-\d+\/(\d+)\//); if (m) z = Math.max(z ?? 0, +m[1]); } return z; };
  let zoom = 0, zoomAt = 0;
  function pxPerSquare(now) { if (now > zoomAt) { zoomAt = now + 700; const z = zoomLevel(); if (z != null) zoom = z; } return 2 ** zoom; }
  function pause(ms) { drop(); D.owe = [0, 0]; D.hold = Math.max(D.hold, performance.now() + ms); zoomAt = D.hold; }
  function zoomBy(d) { pause(600); const m = mapEl(); if (m) m.dispatchEvent(new WheelEvent('wheel', { bubbles: true, cancelable: true, clientX: innerWidth / 2, clientY: innerHeight / 2, deltaY: -60 * d })); }

  // The real mouse still works: while it is used on the map, the ride lets go.
  let held = false; const ours = e => ui && e.composedPath().includes(ui);
  addEventListener('mousedown', e => { if (e.isTrusted && !ours(e)) { held = true; pause(0); } }, true);
  addEventListener('mouseup', e => { if (e.isTrusted && held) { held = false; pause(500); } }, true);
  addEventListener('mousemove', e => { if (e.isTrusted && D.on) e.stopImmediatePropagation(); }, true);
  addEventListener('wheel', e => { if (e.isTrusted && !ours(e)) pause(600); }, { capture: true, passive: true });
  const keys = { arrowleft: 'left', a: 'left', arrowright: 'right', d: 'right' };
  addEventListener('keydown', e => {
    if (!R.on || e.ctrlKey || e.altKey || e.metaKey || ours(e) && /select|input/i.test(e.composedPath()[0].tagName)) return; const k = e.key.toLowerCase();
    if (keys[k]) input[keys[k]] = true; else if (k === 'u') { if (!e.repeat) R.turn = Math.PI; } else if (k === 'arrowup') legs(10); else if (k === 'arrowdown') legs(-10); else return;
    e.preventDefault(); e.stopImmediatePropagation();
  }, true);
  addEventListener('keyup', e => { const k = keys[e.key.toLowerCase()]; if (k) input[k] = false; }, true);
  addEventListener('blur', () => { input.left = input.right = false; });
  const legs = d => { if (R.sim) R.watts = clamp(R.watts + d, 0, 600); };

  // ---- Panel ----
  let ui, q; const note = t => { q('#note').textContent = t; };
  function build() {
    ui = document.createElement('div'); ui.style.cssText = 'position:fixed;inset:0;z-index:2147483000;pointer-events:none'; const root = ui.attachShadow({ mode: 'open' }); q = s => root.querySelector(s);
    root.innerHTML = `<style>
*{box-sizing:border-box}:host{font:500 16px/1.35 "Segoe UI",system-ui,sans-serif;color:#fff}
button,select{font:inherit;color:inherit;background:#36506b;border:0;border-radius:8px;min-height:42px;padding:6px 14px;cursor:pointer}button:hover{background:#456482}
:focus-visible{outline:3px solid #ff9d5c;outline-offset:2px}[hidden]{display:none!important}
.box{position:absolute;background:#1d2f42;border-radius:14px;padding:14px 16px;pointer-events:auto;box-shadow:0 4px 18px #0006}
#nums{left:14px;top:14px;display:flex;gap:22px}#nums b{display:block;font-size:34px;line-height:1.05;font-variant-numeric:tabular-nums}#nums span{font-size:14px}
#set{right:14px;top:14px;width:290px;display:grid;gap:10px}#set label{display:grid;gap:3px;font-size:14px}#set p{margin:0;font-size:14px}
.go{background:#ff9d5c;color:#1d2f42;font-weight:700}.go:hover{background:#ffb27e}.row{display:flex;gap:8px}.row>*{flex:1}
#bar{left:50%;bottom:16px;transform:translateX(-50%);display:flex;gap:8px;padding:10px}
#me{position:absolute;left:50%;top:50%;width:76px;height:76px;margin:-38px;filter:drop-shadow(0 3px 5px #000a)}
</style>
<svg id="me" viewBox="-20 -20 40 40" aria-hidden="true"><circle r="17" fill="#1d2f4266" stroke="#fff" stroke-width="1.2"/><path d="M0-19 4-13H-4z" fill="#ff9d5c"/><rect x="-1.1" y="-12" width="2.2" height="24" rx="1.1" fill="#111"/><path d="M-6-6.5H6" stroke="#111" stroke-width="1.8" stroke-linecap="round"/><path d="M-5.6-6 -4 0M5.6-6 4 0" stroke="#e8b48f" stroke-width="2" stroke-linecap="round"/><ellipse cy="2" rx="4.8" ry="5.4" fill="#ff9d5c"/><ellipse cy="-2.6" rx="2.7" ry="3.3" fill="#fff"/></svg>
<div class="box" id="nums"><div><b id="w">0</b><span>watts</span></div><div><b id="v">0</b><span>km/h</span></div><div><b id="c">0</b><span>rpm</span></div><div><b id="d">0.0</b><span>km</span></div></div>
<div class="box" id="set"><button class="go" id="bt">Connect KICKR</button><button id="sim">Try without a trainer</button><p id="note" role="status">Drag the map to where you want to start, then connect.</p>
<label>Travel speed<select id="pace"><option value="0.5">Half speed</option><option value="1">Real speed</option><option value="2">Twice as fast</option><option value="5">Five times as fast</option></select></label>
<label>Rider and bike weight, kg<select id="mass"><option>65</option><option>75</option><option>85</option><option>95</option><option>110</option><option>125</option></select></label>
<label>Resistance<select id="hills"><option value="0">Flat road</option><option value="0.03">Made-up gentle hills</option><option value="0.06">Made-up big hills</option></select></label>
<button id="hide">Hide settings</button></div>
<div class="box" id="bar"><button id="l" aria-label="Steer left">◀ Left</button><button id="u">Turn around</button><button id="r" aria-label="Steer right">Right ▶</button><button id="zo" aria-label="Zoom out">−</button><button id="zi" aria-label="Zoom in">+</button><button id="show" hidden>Settings</button></div>`;
    document.documentElement.append(ui);
    q('#bt').onclick = connect; q('#sim').onclick = () => { R.sim = !R.sim; R.watts = R.sim ? 150 : 0; R.cad = R.sim ? 80 : 0; q('#sim').textContent = R.sim ? 'Stop simulated pedalling' : 'Try without a trainer'; if (R.sim) { note('Simulated pedalling. Up and down arrows change the power.'); start(); } };
    for (const k of ['pace', 'mass', 'hills']) { q('#' + k).value = S[k]; q('#' + k).onchange = e => { S[k] = +e.target.value; e.target.blur(); save(); }; }
    for (const [id, k] of [['l', 'left'], ['r', 'right']]) { const b = q('#' + id); b.onpointerdown = e => { b.setPointerCapture(e.pointerId); input[k] = true; }; b.onpointerup = b.onpointercancel = b.onlostpointercapture = () => { input[k] = false; }; }
    q('#u').onclick = () => { R.turn = Math.PI; }; q('#zi').onclick = () => zoomBy(1); q('#zo').onclick = () => zoomBy(-1);
    const panel = o => { q('#set').hidden = !o; q('#show').hidden = o; }; q('#hide').onclick = () => panel(false); q('#show').onclick = () => panel(true);
  }
  function start() { R.on = true; }
  let last = 0, shown = 0, saved = 0;
  function frame(now) {
    requestAnimationFrame(frame); const dt = Math.min(.1, (now - last) / 1000 || 0); last = now;
    if (R.trainer && !R.sim && now - T.seen > 4000) { R.watts = 0; R.cad = 0; }
    if (R.on && mapEl()) { const m = step(dt) * pxPerSquare(now); if (!held) move(Math.sin(R.h) * m, -Math.cos(R.h) * m, now); sendGrade(now); }
    q('#me').style.transform = `rotate(${R.h}rad)`;
    if (now - shown > 200) { shown = now; q('#w').textContent = Math.round(R.watts); q('#v').textContent = Math.round(R.v * 3.6); q('#c').textContent = Math.round(R.cad); q('#d').textContent = (S.dist / 1000).toFixed(1); }
    if (R.on && now - saved > 5000) { saved = now; save(); }
  }
  addEventListener('DOMContentLoaded', () => { build(); requestAnimationFrame(frame); });
})();
