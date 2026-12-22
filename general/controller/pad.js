// ---------- Trainer gamepad: shows pedalling and steering to the page as one standard gamepad. Knows nothing about the page. ----------
if (window.__trainerPad) window.__trainerPad.off(); else {
  const KEY = 'trainer-gamepad', set = Object.assign({ top: 32, turn: 240, dead: .1, steer: 2, mass: 85, hill: 0 }, (() => { try { return JSON.parse(localStorage.getItem(KEY)); } catch { return null; } })());
  const ride = new Ride({}), pad = { axes: [0, 0, 0, 0], at: 0 }, realGet = navigator.getGamepads ? navigator.getGamepads.bind(navigator) : () => [], own = Object.getOwnPropertyDescriptor(navigator, 'getGamepads'), cut = new AbortController(), on = (t, e, f) => t.addEventListener(e, f, { capture: true, signal: cut.signal });
  let sim = 0, live = true, ready = false, last = 0, held = 0;
  // stick position for a wanted value, past the dead centre that games ignore
  const stick = (v, full) => { const a = Math.min(1, Math.abs(v) / full); return a < .002 ? 0 : Math.sign(v) * (set.dead + a * (1 - set.dead)); };
  const shape = () => { const o = Object.create(window.Gamepad ? Gamepad.prototype : Object.prototype), b = Array.from({ length: 17 }, () => ({ pressed: false, touched: false, value: 0 })), real = other(); if (real) real.buttons.forEach((q, i) => { if (i < 17) b[i] = { pressed: q.pressed, touched: q.touched, value: q.value }; });
    const v = { id: 'Trainer gamepad (STANDARD GAMEPAD)', index: 0, connected: live, mapping: 'standard', timestamp: pad.at, axes: pad.axes.slice(), buttons: b, vibrationActuator: null }; for (const k in v) Object.defineProperty(o, k, { value: v[k], enumerable: true }); return o; };
  const other = () => { try { return Array.from(realGet()).find(g => g && g.connected) || null; } catch { return null; } };
  const tell = type => { const e = new Event(type); Object.defineProperty(e, 'gamepad', { value: shape() }); window.dispatchEvent(e); };

  // ---------- panel ----------
  const host = document.createElement('div'), root = host.attachShadow({ mode: 'open' }), css = new CSSStyleSheet(), $ = {}; root.adoptedStyleSheets = [css];
  css.replaceSync(`:host{all:initial;position:fixed;left:12px;bottom:12px;z-index:2147483647}*{box-sizing:border-box;font:500 14px/1.3 system-ui,sans-serif}#box{width:264px;padding:12px;border-radius:12px;background:#22303a;color:#f3f1ea}#nums{display:grid;grid-template-columns:repeat(3,1fr);margin-bottom:10px}#nums b{display:block;font-size:26px;font-variant-numeric:tabular-nums}#nums span{color:#b9c4c9;font-size:12px}.row{display:flex;gap:6px;margin-top:6px}button,select,input{flex:1;min-width:0;min-height:36px;border:0;border-radius:8px;padding:6px 8px;background:#3a4b57;color:inherit}button{cursor:pointer}button:hover{background:#4a5e6c}button.main{background:#e9b949;color:#22303a}:focus-visible{outline:2px solid #e9b949;outline-offset:2px}#say{margin-top:8px;color:#dfe5e6;min-height:18px}label{display:grid;grid-template-columns:1fr 92px;align-items:center;gap:8px;margin-top:6px}details{margin-top:8px}summary{cursor:pointer;min-height:24px}`);
  const el = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); if (props.id) $[props.id] = e; e.append(...kids); return e; }, num2 = (id, text) => el('div', {}, el('b', { id, textContent: '0' }), el('span', { textContent: text }));
  const field = (key, text, a, b, step) => el('label', {}, text, el('input', { type: 'number', min: a, max: b, step, value: set[key], onchange() { set[key] = clampN(num(this.value, set[key]), a, b); this.value = set[key]; save(); } }));
  const pick = (key, text, opts) => el('label', {}, text, (() => { const s = el('select', { onchange() { set[key] = +this.value; save(); } }, ...opts.map(([v, t]) => el('option', { value: v, textContent: t }))); s.value = set[key]; return s; })());
  const save = () => { ride.mass = set.mass; ride.extra = set.hill; try { localStorage.setItem(KEY, JSON.stringify(set)); } catch {} };
  const hold = (id, text, dir, title) => el('button', { id, textContent: text, title, onpointerdown(e) { held = dir; try { this.setPointerCapture(e.pointerId); } catch {} }, onpointerup() { held = 0; }, onpointercancel() { held = 0; } });
  root.append(el('div', { id: 'box' }, el('div', { id: 'nums' }, num2('w', 'watts'), num2('v', 'km/h'), num2('c', 'rpm')),
    el('div', { className: 'row' }, el('button', { id: 'bt', className: 'main', textContent: 'Connect trainer', onclick: link }), el('button', { id: 'sim', textContent: 'Test without bike', onclick() { sim = sim ? 0 : 150; this.textContent = sim ? 'Stop test' : 'Test without bike'; if (!sim) ride.watts = ride.cadence = 0; say(sim ? 'Pretending to pedal at 150 watts.' : 'Test stopped.'); } })),
    el('div', { className: 'row' }, hold('l', '◀', -1, 'Steer left (Left arrow)'), el('button', { textContent: 'Turn around', title: 'U key', onclick: () => ride.turnAround() }), hold('r', '▶', 1, 'Steer right (Right arrow)')),
    el('div', { id: 'say', role: 'status', textContent: 'The page now sees a game controller.' }),
    el('details', {}, el('summary', { textContent: 'Settings' }), pick('hill', 'Slope', [[-.03, '3% down'], [0, 'Flat'], [.02, '2% up'], [.04, '4% up'], [.06, '6% up'], [.08, '8% up']]), pick('steer', 'Steering uses', [[2, 'Right stick'], [0, 'Left stick']]),
      field('top', 'Page speed at full stick, km/h', 5, 200, 1), field('turn', 'Page turn at full stick, degrees a second', 20, 720, 1), field('dead', 'Dead centre', 0, .4, .01), field('mass', 'Rider and bike, kg', 40, 180, 1)),
    el('div', { className: 'row' }, el('button', { textContent: 'Switch off', onclick: () => off() }))));
  document.documentElement.append(host);
  function say(t) { $.say.textContent = t; }

  // ---------- trainer and steering ----------
  const trainer = new Trainer(o => { if (sim) return; if (o.watts != null) ride.watts = clampN(o.watts, 0, 2500); if (o.cadence != null) ride.cadence = o.cadence; }, say);
  async function link() { if (!navigator.bluetooth) return say('Bluetooth is not available here. Use Chrome or Edge on the Windows PC.'); try { await trainer.connect(set.mass); sim = 0; $.sim.textContent = 'Test without bike'; } catch (e) { say(e.name === 'NotFoundError' ? 'No trainer was chosen.' : 'Could not connect: ' + e.message + '. Close Zwift and the Wahoo app, then try again.'); } }
  const typing = e => { const t = e.composedPath()[0]; return t && (/^(INPUT|SELECT|TEXTAREA)$/.test(t.tagName) || t.isContentEditable); }, keys = { ArrowLeft: 'left', ArrowRight: 'right' };
  on(window, 'keydown', e => { if (typing(e) || e.ctrlKey || e.altKey || e.metaKey) return; if (keys[e.key]) ride.input[keys[e.key]] = true; else if (e.key === 'PageUp' || e.key === 'PageDown') ride.turnLeft += (e.key === 'PageUp' ? -1 : 1) * Math.PI / 6; else if (e.code === 'KeyU') { if (!e.repeat) ride.turnAround(); } else return; e.preventDefault(); e.stopImmediatePropagation(); });
  on(window, 'keyup', e => { if (keys[e.key]) { ride.input[keys[e.key]] = false; e.stopImmediatePropagation(); } });
  const loose = () => { ride.input.left = ride.input.right = false; held = 0; }; on(window, 'blur', loose);
  on(document, 'visibilitychange', () => { if (document.hidden) { loose(); pad.axes = [0, 0, 0, 0]; } });

  function frame(now) {
    if (!live) return; const dt = clampN((now - last) / 1000, 0, .1); last = now;
    if (sim) { ride.watts = sim; ride.cadence = 80; } else if (now - trainer.seen > 4000) ride.watts = ride.cadence = 0;
    const real = other(), rx = real ? real.axes[0] || 0 : 0; ride.input.axis = held || (Math.abs(rx) > .15 ? rx : 0); ride.step(dt); trainer.grade(ride.grade, now);
    const a = [0, 0, 0, 0]; a[1] = -stick(ride.speed * 3.6 < .3 ? 0 : ride.speed * 3.6, set.top); a[set.steer] = stick(ride.turnRate * 180 / Math.PI * (Math.abs(ride.turnRate) > .004), set.turn); if (real) { if (set.steer !== 2) a[2] = real.axes[2] || 0; a[3] = real.axes[3] || 0; } pad.axes = document.hidden ? [0, 0, 0, 0] : a; pad.at = now;
    if (!ready) { ready = true; tell('gamepadconnected'); }
    $.w.textContent = Math.round(ride.watts); $.v.textContent = (ride.speed * 3.6).toFixed(0); $.c.textContent = Math.round(ride.cadence); requestAnimationFrame(frame);
  }
  function off() { live = false; pad.axes = [0, 0, 0, 0]; tell('gamepaddisconnected'); if (own) Object.defineProperty(navigator, 'getGamepads', own); else delete navigator.getGamepads; cut.abort(); host.remove(); try { trainer.dev?.gatt.disconnect(); } catch {} delete window.__trainerPad; }
  Object.defineProperty(navigator, 'getGamepads', { configurable: true, writable: true, value: () => [live ? shape() : null, null, null, null] });
  window.__trainerPad = { off, ride }; save(); requestAnimationFrame(t => { last = t; frame(t); });
}
