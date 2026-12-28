'use strict';
// The same six styles as the Windows version (windows/src/Motion.cs), drawn on a canvas.
// The Mac app calls the functions on window.LW; nothing here talks to the network.
(() => {
  const canvas = document.getElementById('c'), dc = canvas.getContext('2d', { alpha: false });
  const FONT = "-apple-system, 'SF Pro Display', 'Segoe UI Black', 'Segoe UI', system-ui, sans-serif";
  const BLACK = '900 100px ' + FONT, UI = '600 100px ' + FONT, LEAD = 0.12;
  const { sin, cos, min, max, abs, floor, exp, pow, sqrt, PI } = Math;
  let W = 1, H = 1, T = 0, Wall = 0, song = null, style = -1, offset = 0, screenNo = 0, active = true;

  // ---------- maths ----------
  const clamp = x => x < 0 ? 0 : x > 1 ? 1 : x;
  const out = x => { x = 1 - clamp(x); return 1 - x * x * x; };
  const inOut = x => { x = clamp(x); return x * x * (3 - 2 * x); };
  const lerp = (a, b, x) => a + (b - a) * x;
  const spring = t => t <= 0 ? 0 : 1 - exp(-7 * t) * cos(14 * t);
  const mod = (a, n) => ((a % n) + n) % n;
  const rnd = (a, b) => {
    let h = (Math.imul(a, 374761393) + Math.imul(b, 668265263)) >>> 0;
    h = Math.imul(h ^ (h >>> 13), 1274126177) >>> 0;
    return ((h ^ (h >>> 16)) & 0xFFFFFF) / 16777216;
  };

  // ---------- clock and beat ----------
  const clock = { pos: 0, at: 0, playing: false };
  const now = () => performance.now() / 1000;
  const position = () => clock.playing ? clock.pos + now() - clock.at : clock.pos;
  const beat = { count: 0, last: -9, level: 0.5, hearing: false };
  let pulse = 0, phase = 0, wordKey = '';

  // ---------- colours ----------
  const hsl = (h, s, l) => {
    const a = min(1, s) * min(l, 1 - l), f = n => { const k = (n + h / 30) % 12; return Math.round(255 * (l - a * max(-1, min(k - 3, 9 - k, 1)))); };
    return [f(0), f(8), f(4)];
  };
  const makeTheme = (h, s) => ({ tone: (i, sat, l) => hsl(h[i], s[i] * sat, l) });
  const defaultTheme = makeTheme([275, 330, 172], [0.85, 0.9, 0.7]);
  let theme = defaultTheme;
  const css = (c, op = 1) => op >= 1 ? `rgb(${c[0]},${c[1]},${c[2]})` : `rgba(${c[0]},${c[1]},${c[2]},${clamp(op)})`;

  // Up to three hues from the cover; black-and-white covers stay black and white.
  function themeFrom(px) {
    const weight = new Array(36).fill(0), satSum = new Array(36).fill(0);
    let colourful = 0;
    for (let i = 0; i < px.length; i += 4) {
      const r = px[i] / 255, g = px[i + 1] / 255, b = px[i + 2] / 255, mx = max(r, g, b), d = mx - min(r, g, b);
      if (d < 0.04) continue;
      const h = mx === r ? (g - b) / d : mx === g ? 2 + (b - r) / d : 4 + (r - g) / d, bin = floor(mod(h * 60, 360) / 10) % 36;
      weight[bin] += d; satSum[bin] += d * d / mx; colourful += d;
    }
    const mute = min(1, colourful / (px.length / 4) / 0.07), left = weight.slice(), hue = [], sat = [];
    let top = 0;
    for (let k = 0; k < 3; k++) {
      let best = 0, bw = -1;
      for (let i = 0; i < 36; i++) { const w = left[i] + 0.6 * (left[(i + 1) % 36] + left[(i + 35) % 36]); if (w > bw) { bw = w; best = i; } }
      if (k === 0) top = bw;
      if (bw <= 0 || bw < top * 0.05) break;
      hue.push(best * 10 + 5);
      sat.push(min(0.95, 0.35 + 0.8 * satSum[best] / max(1e-6, weight[best])) * mute);
      for (let i = -3; i <= 3; i++) left[(best + i + 36) % 36] = 0;
    }
    if (!hue.length) { hue.push(0); sat.push(0); }
    while (hue.length < 3) { hue.push((hue[0] + (hue.length === 1 ? 28 : 332)) % 360); sat.push(sat[0]); }
    return makeTheme(hue, sat);
  }

  function colours(li) {
    const c = theme.tone, make = (bg, fg, ...tile) => ({ bg, fg, tile, on: tile.map((x, i) => (x[0] * 3 + x[1] * 6 + x[2]) / 10 > 118 ? c(i, 0.8, 0.10) : c(i, 0.5, 0.95)) });
    switch (mod(li, 4)) {
      case 0: return make(c(0, 0.6, 0.14), c(0, 0.6, 0.93), c(0, 0.9, 0.78), c(1, 0.9, 0.72), c(2, 0.9, 0.75));
      case 1: return make(c(1, 0.9, 0.74), c(1, 0.8, 0.11), c(0, 0.7, 0.20), c(2, 0.7, 0.27), c(1, 0.7, 0.93));
      case 2: return make(c(2, 0.65, 0.17), c(2, 0.6, 0.93), c(2, 0.9, 0.78), c(0, 0.9, 0.76), c(1, 0.9, 0.82));
      default: return make(c(0, 0.9, 0.77), c(0, 0.8, 0.11), c(1, 0.7, 0.21), c(0, 0.7, 0.27), c(2, 0.7, 0.92));
    }
  }

  // ---------- lyrics ----------
  const hasLetter = w => /[\p{L}\p{N}]/u.test(w);
  const isRtl = s => /[\u0590-\u08ff]/.test(s);
  const joined = s => /[\u0300-\u036f\u0590-\u10ff\ud800-\udfff]/.test(s);
  const letters = s => joined(s) ? [s] : [...s];
  function syllables(w) {
    if (/[\u0590-\uffff]/.test(w)) return max(1, (w.match(/\p{L}/gu) || []).length / 2.2);
    const s = w.toLowerCase().replace(/[^\p{L}]/gu, '');
    let n = (s.match(/[aeiouyà-öø-ÿ]+/g) || []).length;
    if (n > 1 && s.endsWith('e') && !s.endsWith('le')) n--;
    return max(1, n);
  }
  function makeLine(text, start, next) {
    const words = text.split(/\s+/).filter(Boolean);
    if (!words.some(hasLetter)) return null;
    const weight = words.map(w => 0.10 + 0.21 * syllables(w)), total = weight.reduce((a, b) => a + b, 0);
    const sing = max(0.2, min((next - start) * 0.88, total * 1.15));
    let t = start;
    return { text: words.join(' '), start, end: start + sing, next, words: words.map((w, i) => { const d = sing * weight[i] / total, r = { text: w, start: t, end: t + d }; t += d; return r; }) };
  }
  function parse(lrc, duration) {
    const raw = [];
    for (const row of (lrc || '').split('\n')) {
      const text = row.replace(/\[[^\]]*\]|<[^>]*>/g, '').trim();
      for (const m of row.matchAll(/\[(\d+):(\d+(?:\.\d+)?)\]/g)) raw.push([+m[1] * 60 + +m[2], text]);
    }
    raw.sort((a, b) => a[0] - b[0]);
    return raw.map((r, i) => makeLine(r[1], r[0], i + 1 < raw.length ? raw[i + 1][0] : duration > r[0] ? duration : r[0] + 6)).filter(Boolean);
  }
  const cleanTitle = t => t.replace(/\s*[([](feat|ft|with)\b[^)\]]*[)\]]/gi, '').replace(/\s+-\s+.*(remaster|version|edit|mix|live).*$/i, '').trim();
  function withTitle(lines) {
    const first = lines.length ? lines[0].start : max(song.duration, 10), t = first < 2.5 ? null : makeLine(cleanTitle(song.title), 0, first);
    return t ? [t, ...lines] : lines;
  }
  const lineAt = t => { let r = 0; for (let i = 0; i < song.lines.length && song.lines[i].start <= t; i++) r = i; return r; };
  const current = ln => { let c = 0; ln.words.forEach((w, i) => { if (T >= w.start) c = i; }); return c; };

  // ---------- text ----------
  const widths = new Map();
  function adv(s, font = BLACK) { // width at 100 px
    const k = font + s;
    let w = widths.get(k);
    if (w === undefined) { if (widths.size > 4000) widths.clear(); dc.font = font; w = max(1, dc.measureText(s).width); widths.set(k, w); }
    return w;
  }
  function put(s, x, y, em, col, op = 1, rot = 0, sy = 1, font = BLACK) {
    if (op <= 0.004 || em <= 0.2) return;
    dc.save();
    dc.translate(x, y);
    if (rot) dc.rotate(rot * PI / 180);
    dc.scale(em / 100, em / 100 * sy);
    dc.font = font;
    dc.fillStyle = css(col, op);
    dc.fillText(s, 0, 0);
    dc.restore();
  }
  function say(s, cx, cy, em, col, op = 1, rot = 0, sy = 1) {
    if (em <= 0) return;
    dc.save();
    dc.translate(cx, cy);
    dc.rotate(rot * PI / 180);
    put(s, -adv(s) * em / 200, em * 0.35 * sy, em, col, op, 0, sy);
    dc.restore();
  }
  function layout(ln, width, em) {
    const rtl = isRtl(ln.text);
    for (;;) {
      const words = [], k = em / 100, space = 27 * k;
      let x = 0, row = 0, first = 0, widest = 0;
      const finish = () => {
        const used = x - space, shift = (width - used) / 2;
        for (let i = first; i < words.length; i++) words[i].x = shift + (rtl ? used - words[i].x - words[i].width : words[i].x);
        widest = max(widest, used);
      };
      for (const w of ln.words) {
        const gw = adv(w.text) * k;
        if (x > 0 && x + gw > width) { finish(); first = words.length; x = 0; row++; }
        words.push({ w, x, y: row * em * 1.28 + em, width: gw });
        x += gw + space;
      }
      finish();
      if (row < 3 && widest <= width + 1 || em < H * 0.02) return { words, em, height: (row + 1) * em * 1.28 };
      em *= 0.92;
    }
  }

  // ---------- shapes ----------
  function rad(type, a) {
    switch (type & 7) {
      case 0: return 0.97;
      case 1: return 0.95 + 0.055 * cos(9 * a);
      case 2: return 0.94 + 0.12 * cos(4 * a);
      case 3: return 0.90 * pow(pow(abs(cos(a)), 4) + pow(abs(sin(a)), 4), -0.25);
      case 4: return 0.94 + 0.085 * cos(12 * a);
      case 5: return 0.94 + 0.10 * cos(6 * a);
      case 6: return 0.93 + 0.09 * cos(3 * a);
      default: return 0.95 + 0.07 * cos(8 * a);
    }
  }
  function blob(cx, cy, rx, ry, from, to, mix, rot) {
    const N = 72, p = new Path2D(), xs = new Float64Array(N), ys = new Float64Array(N);
    for (let i = 0; i < N; i++) {
      const a = i * 2 * PI / N;
      let r = rad(from, a + rot);
      if (mix > 0) r += (rad(to, a + rot) - r) * mix;
      xs[i] = cx + cos(a) * r * rx; ys[i] = cy + sin(a) * r * ry;
    }
    p.moveTo((xs[N - 1] + xs[0]) / 2, (ys[N - 1] + ys[0]) / 2);
    for (let i = 0; i < N; i++) { const q = (i + 1) % N; p.quadraticCurveTo(xs[i], ys[i], (xs[i] + xs[q]) / 2, (ys[i] + ys[q]) / 2); }
    p.closePath();
    return p;
  }
  const fill = (path, col, op) => { dc.fillStyle = css(col, op); dc.fill(path); };
  const rect = (x, y, w, h, col) => { dc.fillStyle = css(col); dc.fillRect(x, y, w, h); };
  function shape(cx, cy, rx, ry, seed, col, op = 1) {
    if (rx < 1 || ry < 1 || op <= 0) return;
    const u = Wall * 0.55 + seed * 0.37, k = floor(u) + seed * 3, rot = (Wall * 0.35 + phase * 0.35) * ((seed & 1) === 0 ? 1 : -1);
    fill(blob(cx, cy, rx, ry, k, k + 1, inOut((u - floor(u) - 0.55) / 0.45), rot), col, op);
  }
  function floaters(s, n, seed) {
    for (let i = 0; i < n; i++) {
      const a = Wall * (0.16 + 0.05 * i) + i * 2.4 + seed, z = H * (0.10 + 0.13 * rnd(seed, i)) * (1 + 0.28 * pulse);
      shape(W * (0.5 + 0.52 * cos(a)), H * (0.5 + 0.50 * sin(a * 1.3 + i)), z, z, seed + i, s.tile[i % 3], 0.22);
    }
  }
  function confetti(cx, cy, age, seed, s, size) {
    if (age <= 0 || age > 0.8) return;
    for (let i = 0; i < 12; i++) {
      const a = i * PI / 6 + rnd(seed, i), d = size * (0.9 + 1.5 * rnd(seed, i + 30)) * out(age / 0.7), z = size * 0.10 * (1 - age / 0.8) * (0.6 + rnd(seed, i + 60));
      shape(cx + cos(a) * d * 1.3, cy + sin(a) * d + age * age * H * 0.25, z, z, seed + i, s.tile[i % 3]);
    }
  }

  // ---------- choosing a style ----------
  let chosen = new Map();
  function styleFor(li) {
    if (style >= 0) return style;
    if (chosen.has(li)) return chosen.get(li);
    const ln = song.lines[li], x = beat.hearing ? beat.level : clamp(ln.words.length / max(0.5, ln.next - ln.start) / 4.5);
    let st = (x < 0.42 ? 0 : x < 0.60 ? 1 : 2) * 2 + (li + screenNo & 1);
    if (chosen.get(li - 1) === st) st ^= 1;
    chosen.set(li, st);
    return st;
  }

  // ---------- line to line ----------
  function motion(li) {
    const L = song.lines, ln = L[li], st = styleFor(li), a = (T - ln.start) / min(0.42, (ln.next - ln.start) * 0.4);
    if (a >= 1) return scene(ln, li, st);
    if (li > 0) scene(L[li - 1], li - 1, styleFor(li - 1)); else rect(0, 0, W, H, colours(-1).bg);
    const cx = W * (0.35 + 0.3 * rnd(li, 1)), cy = H * (0.35 + 0.25 * rnd(li, 2)), R = sqrt(W * W + H * H) * 1.1, rot = a * 1.6;
    fill(blob(cx, cy, R * out(a * 1.3 + 0.08), R * out(a * 1.3 + 0.08), li, li, 0, rot), colours(li).tile[0]);
    const r = R * out(a);
    if (r < 1) return;
    dc.save();
    dc.clip(blob(cx, cy, r, r, li, li, 0, rot));
    scene(ln, li, st);
    dc.restore();
  }
  function scene(ln, li, st) {
    const s = colours(li);
    rect(0, 0, W, H, s.bg);
    [orbit, bubbles, bounce, tiles, banners, tunnel][st](ln, li, s);
  }

  // 1. Orbit
  function orbit(ln, li, s) {
    floaters(s, 5, li);
    const cx = W / 2, cy = H * 0.47, c = current(ln);
    for (let i = 0; i < 3; i++) {
      const f = mod(phase * 0.5 + Wall * 0.12 + i / 3, 1), z = H * (0.25 + 0.55 * f);
      dc.lineWidth = H * 0.006;
      dc.strokeStyle = css(s.tile[1], (1 - f) * 0.4);
      dc.stroke(blob(cx, cy, z, z, 1 + i * 2, 1, 0, Wall * 0.3));
    }
    for (let i = max(0, c - 7); i < c; i++) {
      const t = ln.words[i].text, fly = spring((T - ln.words[i + 1].start) * 0.75), a = Wall * 0.42 - (c - i) * 0.82 + phase * 0.05;
      const em = H * 0.058, x = cx + cos(a) * W * 0.37 * fly, y = cy + sin(a) * H * 0.34 * fly, k = i % 3;
      shape(x, y, adv(t) * em / 100 * 0.56 + em * 0.75, em * 1.05, li + i, s.tile[k]);
      say(t, x, y, em, s.on[k]);
    }
    const t = ln.words[c].text, age = T - ln.words[c].start, sp = spring(age), big = H * 0.29 * (0.55 + 0.45 * sp) * (1 + 0.10 * pulse), fit = min(H * 0.17, W * 0.42 / adv(t) * 100);
    confetti(cx, cy, age, li * 40 + c, s, H * 0.26);
    shape(cx, cy, max(big, adv(t) * fit / 100 * 0.62 * (0.7 + 0.3 * sp)), big, li + c, s.tile[c % 3]);
    say(t, cx, cy, fit * sp, s.on[c % 3], 1, (1 - sp) * -25);
  }

  // 2. Bubbles
  const wide = (t, em) => adv(t) * em / 100 * 0.56 + em * 0.7;
  function bubbles(ln, li, s) {
    floaters(s, 4, li + 9);
    const n = ln.words.length;
    let em = H * 0.135, rows;
    for (;;) {
      rows = [[]];
      let x0 = 0, widest = 0;
      for (let i = 0; i < n; i++) {
        const w = wide(ln.words[i].text, em) * 2;
        if (x0 > 0 && x0 + w > W * 0.88) { rows.push([]); x0 = 0; }
        rows[rows.length - 1].push(i);
        x0 += w;
        widest = max(widest, x0);
      }
      if (rows.length * em * 2.05 < H * 0.80 && widest < W * 0.92 || em < H * 0.03) break;
      em *= 0.93;
    }
    const c = current(ln), rtl = isRtl(ln.text);
    let y = H * 0.47 - (rows.length - 1) * em * 1.02;
    for (const row of rows) {
      let x = W / 2 - row.reduce((q, i) => q + wide(ln.words[i].text, em), 0);
      for (const i of rtl ? row.slice().reverse() : row) {
        const t = ln.words[i].text, rx = wide(t, em), cx = x + rx, age = T - ln.words[i].start, sp = spring(age), yy = y + sin(Wall * 2.2 + i * 1.3) * em * 0.07;
        x += rx * 2;
        if (age <= 0) { const d = em * (0.13 + 0.05 * sin(Wall * 5 + i) + 0.10 * pulse); shape(cx, yy, d, d, i, s.tile[i % 3], 0.8); continue; }
        const k = sp * (1 + (i === c ? 0.15 : 0.05) * pulse);
        confetti(cx, yy, age, li * 40 + i, s, em * 1.5);
        shape(cx, yy, rx * k * 0.97, em * k, li + i, s.tile[i % 3]);
        say(t, cx, yy, em * k, s.on[i % 3], 1, sin(Wall * 2 + i) * 3.5 + (1 - sp) * 40);
      }
      y += em * 2.05;
    }
  }

  // 3. Bounce
  function bounce(ln, li, s) {
    floaters(s, 7, li + 20);
    const b = layout(ln, W * 0.84, H * 0.175), x0 = W * 0.08, y0 = H * 0.46 - b.height / 2, c = current(ln), cur = b.words[c];
    const slide = inOut((T - cur.w.start) / 0.18), px = x0 + cur.x, py = y0 + cur.y + b.em * 0.17;
    dc.beginPath();
    for (let i = 0; i <= 40; i++) dc.lineTo(px + cur.width * slide * i / 40, py + sin(i * 0.8 - Wall * 9) * b.em * 0.035 * (1 + pulse));
    dc.lineCap = dc.lineJoin = 'round';
    dc.lineWidth = b.em * 0.06;
    dc.strokeStyle = css(s.tile[c % 3]);
    dc.stroke();
    b.words.forEach((p, i) => {
      if (T < p.w.start) return;
      let lx = x0 + p.x;
      letters(p.w.text).forEach((g, k) => {
        const age = T - p.w.start - k * 0.028;
        if (age > 0) {
          const sp = spring(age), sy = 1 + 0.35 * exp(-6 * age) * sin(20 * age) + (i === c ? 0.14 : 0.05) * pulse;
          const hop = abs(sin(Wall * 3.2 - k * 0.45 - i)) * b.em * (i === c ? 0.09 : 0.035);
          put(g, lx, y0 + p.y - (1 - sp) * H * 0.42 - hop, b.em, i === c ? s.tile[i % 3] : s.fg, clamp(age * 12), (1 - sp) * (rnd(li + i, k) - 0.5) * 120, sy);
        }
        lx += adv(g) * b.em / 100;
      });
    });
  }

  // 4. Tiles
  function tiles(ln, li, s) {
    const n = ln.words.length, rows = n <= 2 ? 1 : n <= 7 ? 2 : n <= 14 ? 3 : 4, per = floor((n + rows - 1) / rows);
    const act = ln.words.map((w, i) => {
      if (T < w.start - 0.05) return 0;
      const on = spring((T - w.start + 0.05) * 0.9), off = i + 1 < n ? inOut((T - ln.words[i + 1].start) / 0.35) : 0;
      return 0.35 * on + 0.65 * on * (1 - off);
    });
    const weight = i => 0.4 + act[i] * (1.3 + 0.12 * min(10, ln.words[i].text.length)), rtl = isRtl(ln.text), gap = H * 0.014, rw = [];
    for (let r = 0; r < rows; r++) rw.push(r * per >= n ? 0 : 0.55 + 1.1 * max(0, ...act.slice(r * per, (r + 1) * per)));
    const sumR = rw.reduce((a, b) => a + b, 0);
    let y = gap;
    for (let r = 0; r < rows; r++) {
      if (rw[r] <= 0) continue;
      const h = (H - gap) * rw[r] / sumR - gap, a = r * per, z = min(n, a + per);
      let x = gap, sum = 0;
      for (let i = a; i < z; i++) sum += weight(i);
      for (let j = 0; j < z - a; j++) {
        const i = rtl ? z - 1 - j : a + j, k = (i + r) % 3, w = (W - gap) * weight(i) / sum - gap, bump = act[i] > 0.6 ? pulse * H * 0.008 : 0;
        if (w > 2 && h > 2) {
          const lit = clamp(act[i] * 2.5), p = new Path2D();
          p.roundRect(x - bump, y - bump, w + 2 * bump, h + 2 * bump, max(0, min(min(w, h) / 2, H * (0.05 + 0.10 * (1 - act[i])))));
          fill(p, s.tile[k], 0.25 + 0.75 * lit);
          if (act[i] > 0.02) {
            const q = min(w, h) * 0.55, t = ln.words[i].text;
            dc.save();
            dc.clip(p);
            shape(x + w * (0.5 + 0.4 * cos(Wall * 0.8 + i)), y + h * (0.5 + 0.4 * sin(Wall * 1.1 + i)), q, q, i + li, s.on[k], 0.10);
            say(t, x + w / 2, y + h / 2, min(w * 0.80 / adv(t) * 100, h * 0.55), s.on[k], lit, sin(Wall * 2.3 + i) * 1.8);
            dc.restore();
          } else { const d = min(w, h) * (0.10 + 0.05 * pulse); shape(x + w / 2, y + h / 2, d, d, i, s.tile[k]); }
        }
        x += w + gap;
      }
      y += h + gap;
    }
  }

  // 5. Banners
  function banners(ln, li, s) {
    const c = current(ln), bh = H * 0.235, g = ln.text.toUpperCase() + '  ✱  ';
    dc.save();
    dc.translate(W / 2, H / 2);
    dc.rotate(((li & 1) === 0 ? -9 : 9) * PI / 180 + 0.026 * sin(Wall * 0.9));
    dc.translate(-W / 2, -H / 2);
    for (let r = 0; r < 7; r++) {
      const enter = out((T - ln.start - r * 0.05) / 0.45), dir = (r & 1) === 0 ? 1 : -1, y = H / 2 + (r - 3) * bh, em = bh * 0.70, len = adv(g) * em / 100, k = (r + li) % 3;
      dc.save();
      dc.translate(dir * (1 - enter) * W * 1.4, 0);
      rect(-W * 0.3, y - bh * 0.5, W * 1.6, bh * 1.01, s.tile[k]);
      const run = mod(Wall * W * 0.10 + phase * W * 0.07, len), sy = 1 + 0.16 * pulse;
      for (let x = -W * 0.2 - (dir > 0 ? len - run : run); x < W * 1.2; x += len) if (x + len > -W * 0.2) put(g, x, y + em * 0.36 * sy, em, s.on[k], 0.30, 0, sy);
      dc.restore();
    }
    dc.restore();
    hero(ln, li, c, s, 0.30);
  }

  // 6. Tunnel
  function tunnel(ln, li, s) {
    const N = 9, f = phase * 0.8 + Wall * 0.55, fl = floor(f), frac = f - fl, R = sqrt(W * W + H * H) * 0.62;
    const cx = W / 2 + sin(Wall * 0.9) * W * 0.03, cy = H * 0.48 + cos(Wall * 1.1) * H * 0.03;
    for (let i = N; i >= 0; i--) {
      const z = pow((i + frac) / N, 1.7) * R * (1 + 0.05 * pulse), id = i - fl % 5040 + 5040;
      if (z >= 2) fill(blob(cx, cy, z * 1.12, z, li + 1, li + 2, 0.5 + 0.5 * sin(Wall * 1.3), Wall * 0.5 + id * 0.22), s.tile[id % 3]);
    }
    hero(ln, li, current(ln), s, 0.34);
  }
  function hero(ln, li, c, s, size) {
    const t = ln.words[c].text.toUpperCase(), age = T - ln.words[c].start, sp = spring(age * 1.25), slam = 1 + (1 - sp) * 1.1;
    const em = min(H * size, W * 0.66 / adv(t) * 100), cx = W / 2, cy = H * 0.48, k = (1 + 0.13 * pulse) * (0.7 + 0.3 * sp);
    const rx = (adv(t) * em / 100 * 0.60 + em * 0.55) * k, ry = (em * 0.95 + H * 0.04) * k;
    confetti(cx, cy, age, li * 40 + c, s, H * 0.38);
    shape(cx + H * 0.012, cy + H * 0.02, rx, ry, li + c, [0, 0, 0], 0.25);
    shape(cx, cy, rx, ry, li + c, s.bg);
    say(t, cx, cy, em * slam * (1 + 0.05 * pulse), s.fg, clamp(age * 12), ((c & 1) === 0 ? -1 : 1) * (3 + (1 - sp) * 14));
  }

  function pill() {
    const t = song.title + '  ·  ' + song.artist, em = H * 0.0165, w = adv(t, UI) * em / 100, h = em * 2.3, x = H * 0.03, y = H * 0.915 - h, p = new Path2D();
    p.roundRect(x, y, w + em * 2, h, h / 2);
    fill(p, theme.tone(0, 0.36, 0.25));
    put(t, x + em, y + h * 0.655, em, theme.tone(0, 0.3, 0.92), 1, 0, 1, UI);
  }

  // ---------- frame loop ----------
  function draw(t, wall) {
    T = t; Wall = wall;
    dc.textBaseline = 'alphabetic';
    if (!song || !song.lines.length) return rect(0, 0, W, H, colours(0).bg);
    const li = lineAt(T);
    if (!beat.hearing) { // no sound to analyse: move on every word instead
      const key = song.title + li + ':' + current(song.lines[li]);
      if (key !== wordKey) { wordKey = key; beat.count++; beat.last = wall; }
    }
    pulse = exp(-6 * (wall - beat.last));
    phase = beat.count - pow(1 - min(1, (wall - beat.last) / 0.32), 3);
    motion(li);
    pill();
  }
  function resize() {
    const d = min(devicePixelRatio || 1, 2560 / innerWidth, 2); // full Retina is wasted on moving shapes
    W = innerWidth; H = innerHeight;
    canvas.width = Math.round(W * d); canvas.height = Math.round(H * d);
    dc.setTransform(d, 0, 0, d, 0, 0);
  }
  addEventListener('resize', resize);
  resize();
  (function loop() {
    requestAnimationFrame(loop);
    if (active) draw(position() + offset + LEAD, now());
  })();

  window.LW = {
    song(title, artist, duration, lrc) {
      if (!song || song.title !== title || song.artist !== artist) { chosen = new Map(); theme = defaultTheme; }
      song = { title, artist, duration, lines: [] };
      song.lines = withTitle(parse(lrc, duration));
      return song.lines.length;
    },
    cover(dataUrl) {
      const img = new Image();
      img.onload = () => {
        const c = document.createElement('canvas'), x = c.getContext('2d');
        c.width = c.height = 96;
        x.drawImage(img, 0, 0, 96, 96);
        theme = themeFrom(x.getImageData(0, 0, 96, 96).data);
      };
      img.src = dataUrl;
    },
    sync(pos, playing) { // glide onto the player's clock, jump on a seek
      const err = pos - position();
      if (playing !== clock.playing || abs(err) > 0.35) { clock.pos = pos; clock.at = now(); clock.playing = playing; }
      else if (playing) clock.pos += err * 0.4;
    },
    beat() { beat.count++; beat.last = now(); },
    level(x, hearing) { beat.level = x; beat.hearing = hearing; },
    options(o) { if ('style' in o) style = o.style; if ('offset' in o) offset = o.offset; if ('screen' in o) screenNo = o.screen; if ('active' in o) active = o.active; },
    still(t, wall) { active = false; draw(t, wall); }, // for tests
  };
})();
