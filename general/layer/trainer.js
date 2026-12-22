// ---------- Trainer: standard Fitness Machine first, Wahoo's own control for older KICKR firmware, then a plain power meter ----------
class Trainer {
  constructor(onData, onStatus) { Object.assign(this, { onData, onStatus, dev: null, cp: null, wahoo: false, rev: null, seen: 0, sent: -1e9, last: null, busy: false, live: false, turn: 0 }); }
  static bike(d) { const f = d.getUint16(0, true), o = {}; let p = 2; if (!(f & 1)) p += 2; if (f & 2) p += 2; if (f & 4) { o.cadence = d.getUint16(p, true) / 2; p += 2; } if (f & 8) p += 2; if (f & 16) p += 3; if (f & 32) p += 2; if (f & 64) o.watts = d.getInt16(p, true); return o; }
  power(d) { const f = d.getUint16(0, true), o = { watts: d.getInt16(2, true) }; let p = 4; if (f & 1) p++; if (f & 4) p += 2; if (f & 16) p += 6; if (f & 32) { const n = d.getUint16(p, true), t = d.getUint16(p + 2, true); if (this.rev) { const dt = t - this.rev[1] & 65535; if (dt) o.cadence = (n - this.rev[0] & 65535) / dt * 61440; } this.rev = [n, t]; } return o; }
  feed(o) { this.seen = performance.now(); this.onData(o); }
  write(c, v) { return c.writeValueWithResponse ? c.writeValueWithResponse(v) : c.writeValue(v); }
  static frame(n, f) { const b = new DataView(new ArrayBuffer(n)); f(b); return b.buffer; }
  async open(dev, mass) { // busy is cleared too: a write cut off by a dropout never answers
    const gatt = await dev.gatt.connect(); this.cp = this.rev = this.last = null; this.wahoo = this.busy = false; let ok = false, bike = false;
    const sub = async (s, id, f) => { const c = await s.getCharacteristic(id); c.addEventListener('characteristicvaluechanged', e => f(e.target.value)); await c.startNotifications(); return c; };
    try { const s = await gatt.getPrimaryService(0x1826);
      try { await sub(s, 0x2AD2, v => { const o = Trainer.bike(v); if (o.watts != null) bike = true; this.feed(o); }); ok = true; } catch {}
      try { const cp = await sub(s, 0x2AD9, () => {}); await this.write(cp, Uint8Array.of(0)); await this.write(cp, Uint8Array.of(7)); this.cp = cp; } catch {} } catch {}
    try { const s = await gatt.getPrimaryService(0x1818); await sub(s, 0x2A63, v => { const o = this.power(v); if (!bike) this.feed(o); }); ok = true;
      if (!this.cp) try { const cp = await sub(s, 'a026e005-0a7d-4ab3-97fa-f1500f9feb8b', () => {}); await this.write(cp, Uint8Array.of(0x20, 0xEE, 0xFC)); await this.write(cp, Trainer.frame(7, b => { b.setUint8(0, 0x43); b.setUint16(1, mass * 100, true); b.setUint16(3, 50, true); b.setUint16(5, 408, true); })); this.cp = cp; this.wahoo = true; } catch {} } catch {}
    if (!ok) throw new Error('it does not send pedalling power'); this.live = true;
  }
  async connect(mass) {
    const dev = await navigator.bluetooth.requestDevice({ filters: [{ services: [0x1826] }, { services: [0x1818] }, { namePrefix: 'KICKR' }, { namePrefix: 'Wahoo' }], optionalServices: [0x1826, 0x1818] }), name = dev.name || 'the trainer';
    this.turn++; if (this.dev && this.dev !== dev) this.drop(this.dev); this.dev = dev; this.mass = mass; this.onStatus('Connecting to ' + name + '…'); dev.ongattserverdisconnected = () => this.again(dev, name);
    try { await this.open(dev, mass); } catch (e) { this.turn++; this.drop(dev); this.dev = null; throw e; }
    this.onStatus('Connected to ' + name + (this.cp ? '.' : '. It sends power, but its resistance cannot be changed.'));
  }
  async again(dev, name) { // one search at a time, for up to ten minutes
    if (this.dev !== dev) return; const turn = ++this.turn, until = performance.now() + 6e5; this.live = false; this.cp = null; this.onData({ watts: 0, cadence: 0 }); this.onStatus('Trainer lost. Reconnecting…');
    for (let wait = 1000; performance.now() < until; wait = Math.min(8000, wait * 1.5)) { await new Promise(r => setTimeout(r, wait)); if (turn !== this.turn) return; try { await this.open(dev, this.mass); if (turn === this.turn) this.onStatus('Connected to ' + name + ' again.'); return; } catch {} if (turn !== this.turn) return; }
    this.onStatus('Trainer lost. Wake it up and press Connect trainer.');
  }
  drop(dev) { dev.ongattserverdisconnected = null; try { dev.gatt.disconnect(); } catch {} }
  async close() { const dev = this.dev, cp = this.cp; this.turn++; this.dev = null; this.live = false; if (!dev) return; dev.ongattserverdisconnected = null; if (cp) { this.sent = -1e9; this.busy = false; await Promise.race([this.grade(0, performance.now()), new Promise(r => setTimeout(r, 800))]); } this.cp = null; this.drop(dev); } // leaves the trainer flat
  async grade(g, now) { // at most once a second, and only when it changed
    if (!this.cp || this.busy || now - this.sent < 1000) return; g = Math.round(g * 1000) / 1000; if (g === this.last) return; this.busy = true; this.sent = now;
    try { await this.write(this.cp, this.wahoo ? Trainer.frame(3, b => { b.setUint8(0, 0x46); b.setUint16(1, Math.round((g + 1) * 32767.5), true); }) : Trainer.frame(7, b => { b.setUint8(0, 0x11); b.setInt16(3, Math.round(g * 10000), true); b.setUint8(5, 50); b.setUint8(6, 41); })); this.last = g; } catch {} this.busy = false;
  }
}
