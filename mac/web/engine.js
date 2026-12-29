'use strict';
// The same styles and reactions as the Windows version (windows/src/Motion.cs, Motion2.cs, React.cs), drawn on a canvas.
// The Mac app calls the functions on window.LW; nothing here talks to the network.
(() => {
  const canvas = document.getElementById('c'), main = canvas.getContext('2d', { alpha: false });
  let dc = main;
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
  let held = 0, heldAt = -9, sung = 0, onsets = 0, singing = false;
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
  const isArabic = c => c >= '\u0600' && c <= '\u06ff', isLetter = c => /\p{L}/u.test(c);
  // "time" held for long becomes "tiiiime".
  function longer(s, n) {
    if (n <= 0) return s;
    const low = s.toLowerCase(), put = (i, c) => s.slice(0, i) + c.repeat(n) + s.slice(i);
    let end = s.length;
    while (end > 0 && !isLetter(s[end - 1])) end--;
    if (!end) return s;
    if (isArabic(s[end - 1])) {
      for (let i = end - 1; i > 0; i--) if ('اويىآ'.includes(s[i])) return put(i, 'آى'.includes(s[i]) ? 'ا' : s[i]);
      for (let i = end - 2; i >= 0; i--) if (isLetter(s[i]) && !'ادذرزوأإآةى'.includes(s[i])) return put(i + 1, 'ـ'); // joins the letters with a longer line
      return s;
    }
    const vowel = i => 'aeiouàâäáéèêëíîïóôöúùûüœ'.includes(low[i]) || low[i] === 'y' && i > 0;
    let from = end - 1;
    if (low[from] === 'e' && from > 1 && !vowel(from - 1) && [...Array(from - 1).keys()].some(vowel)) from--; // a silent e
    while (from >= 0 && !vowel(from)) from--;
    if (from < 0) from = end - 1;
    return put(from + 1, low[from]);
  }
  class Word {
    constructor(base, start, end) { this.base = base; this.start = this.dueStart = start; this.end = this.dueEnd = end; this.stretch = 0; this.shown = base; this.extra = 0; }
    get text() {
      const usual = max(0.5, 1.3 * (this.dueEnd - this.dueStart)), n = this.stretch < usual ? 0 : min(9, 1 + floor((this.stretch - usual) / 0.15));
      if (n !== this.extra) { this.extra = n; this.shown = longer(this.base, n); }
      return this.shown;
    }
  }
  function resetLine(ln) {
    for (const w of ln.words) { w.start = w.dueStart; w.end = w.dueEnd; w.stretch = 0; }
    ln.start = ln.stamp; ln.end = ln.words[ln.words.length - 1].dueEnd; ln.next = ln.dueNext;
  }
  // Moves word i to a later time and fits the rest in behind it. False when there is no room left to wait.
  function push(ln, i, t, squeeze) {
    const ws = ln.words, from = ws[i].dueStart, need = ws[ws.length - 1].dueEnd - from, room = ln.next - 0.08 - t;
    if (room < need * squeeze) return false;
    const k = min(1, room / need);
    for (let j = i; j < ws.length; j++) { ws[j].start = t + (ws[j].dueStart - from) * k; ws[j].end = t + (ws[j].dueEnd - from) * k; }
    if (i === 0) ln.start = t;
    ln.end = ws[ws.length - 1].end;
    return true;
  }
  // Keeps the words with the singer: while a note is held, its word stays and stretches, and the rest wait.
  let followed = null, before = 0, on = null, sungAt = 0, freeAt = -1, onsetsAt = 0, newAt = 0, heardAt = -1;
  const last = a => a[a.length - 1], wordsTake = ln => last(ln.words).dueEnd - ln.words[0].dueStart;
  const slow = ln => ln.dueNext - ln.sung > 1.35 * wordsTake(ln) + 0.4; // much more time than the words need
  function follow(t, ahead, held, sung, onsets, singing, hearing) {
    const L = song && song.lines;
    if (!L || !L.length) return;
    if (L !== followed || t < before - 0.5 || t > before + 1.5) { L.forEach(resetLine); followed = L; before = t; on = null; return; } // new song or a jump
    const soon = t + max(0, t - before) + 0.04;
    before = t;
    if (t < L[0].start || !hearing) return;
    const li = lineAt(t), ln = L[li];
    let c = 0;
    ln.words.forEach((w, i) => { if (t >= w.start) c = i; });
    const w = ln.words[c], age = t - w.start, nx = L[li + 1], plan = w.dueEnd - w.dueStart, more = c + 1 < ln.words.length;
    if (w !== on) {
      // Singing beyond what the last word needed belongs to this one.
      const extra = on ? max(0, min(0.3, sung - sungAt - (on.dueEnd - on.dueStart))) : 0;
      on = w; sungAt = sung - extra; newAt = sung; heardAt = -1; freeAt = -1; onsetsAt = onsets;
    }
    // The first word of a slow line may come up early, so it waits for the voice, but never past its real time.
    if (!more && nx && !singing && slow(nx) && nx.start < soon && soon <= nx.sung + ahead && push(nx, 0, soon, 0.8)) ln.next = soon;
    if (more && slow(ln)) { // every word waits until the one before has really been sung and the voice comes in again
      if (heardAt < 0 && sung - newAt >= 0.08) heardAt = t;
      // Sung, or sung softly and long enough ago.
      if (freeAt < 0 && (sung - sungAt >= 0.75 * plan || heardAt >= 0 && t - heardAt >= 0.75 * plan + 0.2)) { freeAt = sung; onsetsAt = onsets; }
      const go = freeAt >= 0 && (onsets > onsetsAt || sung - sungAt > 1.2 * plan), first = ln.words[0].dueStart;
      // Never wait much longer than if the words were spread evenly, in case the voice can't be made out.
      const even = first + (ln.dueNext - first) * 0.8 * (ln.words[c + 1].dueStart - first) / wordsTake(ln);
      if (!go && ln.words[c + 1].start < soon && t < even + 1.3) push(ln, c + 1, soon, 0.8);
    }
    // The note must have started while this word was being sung, or it is an instrument.
    if (held < 0.28 || age > 7 || age - held > plan + 0.35) return;
    if (held > age + 0.35) return; // began well before this word: a chord or strings
    if (more && !slow(ln) && soon - ln.words[c + 1].dueStart > 0.4) return; // a line with no time to spare may only fall a little behind
    if (min(held, age) > 0.45) w.stretch = max(w.stretch, min(held, age));
    if (more) { if (ln.words[c + 1].start < soon) push(ln, c + 1, soon, SMALL.has(w.base.toLowerCase().replace(/[^\p{L}]/gu, '')) ? 1 : 0.85); }
    // The next line may start early, so it can wait too, but never past its real time.
    else if (nx && nx.start < soon && soon <= nx.sung + ahead && push(nx, 0, soon, 0.7)) ln.next = soon;
  }
  function makeLine(text, start, next, early = 0) {
    const words = text.split(/\s+/).filter(Boolean);
    if (!words.some(hasLetter)) return null;
    const weight = words.map(w => 0.10 + 0.21 * syllables(w)), total = weight.reduce((a, b) => a + b, 0);
    const sing = max(0.2, min((next - start) * 0.80, total * 1.10));
    let t = start;
    return { text: words.join(' '), start, end: start + sing, next, dueNext: next, stamp: start, sung: start + early, words: words.map((w, i) => { const d = sing * weight[i] / total, r = new Word(w, t, t + d); t += d; return r; }) };
  }
  function parse(lrc, duration) {
    const raw = [];
    for (const row of (lrc || '').split('\n')) {
      const text = row.replace(/\[[^\]]*\]|<[^>]*>/g, '').trim();
      for (const m of row.matchAll(/\[(\d+):(\d+(?:\.\d+)?)\]/g)) raw.push([+m[1] * 60 + +m[2], text]);
    }
    raw.sort((a, b) => a[0] - b[0]);
    // The slower the song, the more a late word shows, so slow songs get a head start (up to 0.28 s).
    const pace = raw.slice(0, -1).map((r, i) => r[1] ? (raw[i + 1][0] - r[0]) / r[1].split(' ').length : -1).filter(x => x >= 0).sort((a, b) => a - b);
    const early = pace.length ? max(0, min(0.28, (pace[floor(pace.length / 2)] - 0.30) * 0.6)) : 0;
    for (const r of raw) r[0] = max(0, r[0] - early);
    return raw.map((r, i) => makeLine(r[1], r[0], i + 1 < raw.length ? raw[i + 1][0] : duration > r[0] ? duration : r[0] + 6, early)).filter(Boolean);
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
    const pick = [[0, 1], [2, 3, 6], [4, 5, 7]][x < 0.42 ? 0 : x < 0.60 ? 1 : 2];
    let st = pick[(li + screenNo) % pick.length];
    if (chosen.get(li - 1) === st) st = pick[(li + screenNo + 1) % pick.length];
    chosen.set(li, st);
    return st;
  }

  // ---------- line to line ----------
  function motion(li) {
    const L = song.lines, ln = L[li], st = styleFor(li), a = (T - ln.start) / min(0.30, (ln.next - ln.start) * 0.35);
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
    [orbit, bubbles, bounce, tiles, banners, tunnel, flythrough, poster][st](ln, li, s);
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

  // 7. Fly-through: words come out of the distance and rush past the camera
  function flythrough(ln, li, s) {
    const vx = W / 2 + sin(Wall * 0.5) * W * 0.03, vy = H * 0.36 + cos(Wall * 0.6) * H * 0.02;
    for (let i = 3; i >= 1; i--) { const z = H * 0.26 * i * (1 + 0.10 * pulse); shape(vx, vy, z * 1.5, z, li + i, s.tile[li % 3], 0.13); }
    for (let i = 0; i < 26; i++) {
      const f = mod(Wall * 0.10 + phase * 0.06 + rnd(i, li), 1), k = 0.12 / (1.08 - f), a = rnd(i, 7) * 2 * PI, z = H * 0.030 * k * (0.6 + rnd(i, 9));
      shape(vx + cos(a) * W * 0.62 * k, vy + sin(a) * H * 0.72 * k, z, z, i, s.tile[i % 3], clamp(f * 2) * 0.65);
    }
    const c = current(ln), n = ln.words.length, age = T - ln.words[c].start, dur = max(0.15, (c + 1 < n ? ln.words[c + 1].start : ln.end) - ln.words[c].start);
    const cam = lerp(c - 0.75, c, out(age / 0.25)) + 0.25 * clamp(age / dur);
    for (let i = min(n - 1, c + 4); i >= max(0, c - 1); i--) {
      const z = i - cam;
      if (z < -0.97) continue;
      const t = ln.words[i].text, k = 1 / (1 + 0.95 * z), side = (i + li & 1) === 0 ? -1 : 1, em = min(H * 0.23, W * 0.50 / adv(t) * 100) * k * (i === c ? 1 + 0.07 * pulse : 1);
      const x = vx + side * W * (0.05 + 0.08 * rnd(li, i)) * k, y = vy + H * 0.19 * k, op = z > 0 ? 0.9 / (1 + 1.5 * z) : 1 - clamp((-z - 0.30) / 0.55), rot = side * 2.5 + sin(Wall * 1.4 + i) * 1.5;
      const col = i === c ? s.fg : s.tile[i % 3], speed = i < c ? 1 : i === c ? 0.6 * pow(1 - clamp(age / 0.25), 2) : 0;
      if (speed > 0.02) for (let q = 6; q >= 1; q--) { const m = 1 + (i < c ? 0.07 : -0.05) * q * speed; say(t, vx + (x - vx) * m, vy + (y - vy) * m, em * m, col, op * 0.20, rot); }
      say(t, x, y, em, col, i < c ? op * 0.35 : op, rot);
    }
  }

  // 8. Poster: quiet words gather in the middle, key words fill the screen
  const SMALL = new Set(('a an the and or but if of to in on at by for from with is are was were be been am i im ill id ive you your youre my me we us he she him her his it its they them ' +
    'this that so as do dont did will would can cant could got get just like what when than then there').split(' '));
  function partsOf(ln) {
    const r = [];
    let flipped = -9, panel = 0;
    ln.words.forEach((w, i) => {
      const t = w.base.toLowerCase().replace(/[^\p{L}]/gu, ''), len = (i + 1 < ln.words.length ? ln.words[i + 1].dueStart : ln.dueNext) - w.dueStart;
      const big = i === ln.words.length - 1 || !SMALL.has(t) && t.length > 1 && len >= 0.24, last = r[r.length - 1];
      if (!big && last && !last.big) { last.count++; return; }
      if (w.start - flipped >= 0.5) { panel++; flipped = w.start; } // never more than two colour changes a second
      r.push({ from: i, count: 1, big, panel });
    });
    if (hits.some(h => h.kind === 'flash' && h.start < ln.next && h.end > ln.start)) for (const p of r) p.panel = 1;
    return r;
  }
  const panelOf = (s, i) => { let k = i % 4; if (k === 1) return [s.bg, s.fg, s.tile[0]]; k = k === 0 ? 2 : k - 2; return [s.tile[k], s.on[k], s.on[k]]; };
  function poster(ln, li, s) {
    const ps = partsOf(ln), c = current(ln);
    let at = 0;
    ps.forEach((p, i) => { if (p.from <= c) at = i; });
    const part = ps[at], age = T - ln.words[part.from].start, [bg, fg, accent] = panelOf(s, part.panel);
    if (at > 0 && ps[at - 1].panel !== part.panel && age < 0.16) {
      const w = W * 1.3 * out(age / 0.16), p = new Path2D();
      rect(0, 0, W, H, panelOf(s, ps[at - 1].panel)[0]);
      p.roundRect((part.panel & 1) === 0 ? -W * 0.1 : W * 1.1 - w, -H * 0.1, w, H * 1.2, min(w / 2, H * 0.2));
      fill(p, bg);
    } else rect(0, 0, W, H, bg);
    if (part.big) return giant(ln.words[part.from].text.toUpperCase(), age, li, part.from, bg, fg, accent);
    for (let i = 0; i < 3; i++) { const z = H * (0.30 + 0.13 * i) * (1 + 0.07 * pulse); shape(W / 2, H * 0.47, z * 1.5, z, li + i, accent, 0.12); }
    const ws = ln.words.slice(part.from, part.from + part.count), rtl = isRtl(ln.text);
    let em = H * 0.095, total = ws.reduce((q, w) => q + (adv(w.text) / 100 + 0.30) * em, -0.30 * em);
    if (total > W * 0.8) { em *= W * 0.8 / total; total = W * 0.8; }
    let x = W / 2 + (rtl ? total / 2 : -total / 2);
    for (const w of ws) {
      const a = adv(w.text) * em / 100, sp = spring((T - w.start) * 1.2);
      if (T >= w.start) say(w.text, rtl ? x - a / 2 : x + a / 2, H * 0.47 + (1 - sp) * em * 0.7, em * (0.8 + 0.2 * sp), fg, clamp((T - w.start) * 10));
      x += (a + em * 0.30) * (rtl ? -1 : 1);
    }
  }
  const boxes = new Map();
  function box(t) { // ink bounds at 100 px
    let b = boxes.get(t);
    if (!b) {
      if (boxes.size > 2000) boxes.clear();
      dc.font = BLACK;
      const m = dc.measureText(t);
      b = { x: -m.actualBoundingBoxLeft, y: -m.actualBoundingBoxAscent, w: max(1, m.actualBoundingBoxLeft + m.actualBoundingBoxRight), h: max(1, m.actualBoundingBoxAscent + m.actualBoundingBoxDescent) };
      boxes.set(t, b);
    }
    return b;
  }
  const spare = document.createElement('canvas'), spareDc = spare.getContext('2d');
  function giant(t, age, li, wi, bg, fg, accent) {
    const b = box(t), j = joined(t);
    let em = min(W * 0.88 / b.w * 100, H * (j ? 0.75 : 0.95)), sy = max(1, min(j ? 1.4 : 3.4, H * 0.66 / (b.h * em / 100)));
    if (b.h * em / 100 * sy > H * 0.8) em *= H * 0.8 / (b.h * em / 100 * sy);
    sy *= 1 + 0.07 * pulse;
    const x = W / 2 - (b.x + b.w / 2) * em / 100, y = H * 0.48 - (b.y + b.h / 2) * em / 100 * sy, look = floor(rnd(li * 7 + 3, wi) * 4), pop = 0.85 + 0.15 * spring(age * 1.4);
    dc.save();
    dc.translate(W / 2, H * 0.48); dc.scale(pop, pop); dc.translate(-W / 2, -H * 0.48);
    if (look === 0) {
      const ls = letters(t);
      let lx = x;
      ls.forEach((l, k) => {
        const a = age + 0.04 - k * min(0.04, 0.25 / ls.length);
        if (a > 0) put(l, lx, y, em, fg, 1, 0, sy * spring(a * 1.2) * (1 + 0.05 * sin(Wall * 5 + k * 1.1)));
        lx += adv(l) * em / 100;
      });
    } else if (look === 1) {
      dc.save();
      dc.translate(x, y); dc.scale(em / 100, em / 100 * sy);
      dc.font = BLACK; dc.lineJoin = 'round'; dc.strokeStyle = css(accent, 0.10 + 0.05 * pulse);
      for (let i = 4; i >= 1; i--) { dc.lineWidth = i * 5 * (1 + 0.6 * pulse); dc.strokeText(t, 0, 0); }
      dc.restore();
      put(t, x, y, em, fg, 1, 0, sy);
    } else if (look === 2) { // draw word and glitter on a spare canvas, keeping only what is inside the letters
      const m = dc.getTransform(), wide = b.w * em / 100;
      if (spare.width !== canvas.width || spare.height !== canvas.height) { spare.width = canvas.width; spare.height = canvas.height; }
      const back = dc;
      dc = spareDc;
      dc.setTransform(1, 0, 0, 1, 0, 0);
      dc.clearRect(0, 0, spare.width, spare.height);
      dc.setTransform(m);
      put(t, x, y, em, fg, 1, 0, sy);
      dc.globalCompositeOperation = 'source-atop';
      for (let i = 0; i < 70; i++) {
        const tw = sin(Wall * (2 + 3 * rnd(i, 4)) + i), z = H * (0.012 + 0.030 * rnd(i, 5)) * (0.6 + 0.4 * tw);
        shape(W / 2 + (rnd(i, 2) - 0.5) * wide, H * (0.48 + (rnd(i, 3) - 0.5) * 0.68), z, z, i, bg, 0.30 + 0.45 * max(0, tw));
      }
      dc.globalCompositeOperation = 'source-over';
      dc = back;
      dc.save();
      dc.setTransform(1, 0, 0, 1, 0, 0);
      dc.drawImage(spare, 0, 0);
      dc.restore();
    } else for (let i = 0, N = 7; i < N; i++) {
      const off = (rnd(li + i, wi) - 0.5) * W * (0.9 * exp(-9 * age) + 0.035 * pulse);
      dc.save();
      dc.beginPath(); dc.rect(-W, H * i / N, W * 3, H / N + 1.5); dc.clip();
      put(t, x + off, y, em, fg, 1, 0, sy);
      dc.restore();
    }
    dc.restore();
  }

  // ---------- reactions: what the words say happens on screen ----------
  // The words are in words.txt, shared with the Windows version.
  const exact = new Map(), starts = [];
  for (const row of (window.WORDS || '').split('\n')) {
    const colon = row.indexOf(':');
    if (row[0] === '#' || colon < 0) continue;
    const head = row.slice(0, colon).trim(), s = head.startsWith('icon ') ? { kind: 'icon', icon: head.slice(5).trim() } : { kind: head, icon: null };
    for (const w of row.slice(colon + 1).split(/\s+/).filter(Boolean)) if (w.endsWith('*')) starts.push([w.replace(/\*+$/, ''), s]); else if (!exact.has(w)) exact.set(w, s);
  }
  starts.sort((a, b) => b[0].length - a[0].length); // the closest match first
  const lookup = w => exact.get(w) || (starts.find(p => w.startsWith(p[0])) || [])[1] || null;
  function meaning(word) {
    let w = word.toLowerCase().replace(/['’].*$|[^\p{L}]/gu, '');
    if (!w) return null;
    const hit = lookup(w);
    if (hit || !/^[\u0600-\u06ff]/.test(w)) return hit;
    w = w.replace(/[أإآ]/g, 'ا').replace(/ى/g, 'ي').replace(/ة/g, 'ه').replace(/ـ/g, '');
    const bare = w.replace(/^(وال|بال|فال|كال|لل|ال|و|ب)(?=..)/, ''), cut = x => x.replace(/^(..+?)(ي|ك|ه|نا|كم|هم|ها)$/, '$1');
    return lookup(w) || lookup(bare) || lookup(cut(w)) || lookup(cut(bare));
  }
  const LONG = new Set('colour dark flash fire rain water snow heart stars money fly fall shake dance spin sun'.split(' '));
  let reacts = true, hits = [], hitsFor = null;
  // Tied to the words, so a reaction waits and lasts along with a held word.
  class Hit {
    constructor(kind, icon, w, len) { this.kind = kind; this.icon = icon; this.first = this.last = w; this.over = null; this.len = len; }
    get start() { return this.first.start; }
    get end() { const t = this.last.start + this.len + this.last.stretch; return this.over ? min(t, this.over.start + 0.4) : t; }
  }
  function listen() {
    if (hitsFor === song.lines) return;
    hitsFor = song.lines;
    hits = [];
    for (const ln of hitsFor) {
      const off = /\blights?\b.*\b(out|off|down|low)\b|\b(no|off) (the )?lights?\b/i.test(ln.text);
      for (const w of ln.words) {
        const m = meaning(w.base);
        if (!m) continue;
        const kind = m.kind === 'flash' && off ? 'dark' : m.kind, live = hits.filter(h => h.end > w.start), same = live.filter(h => h.kind === kind && h.icon === m.icon).pop();
        if (same) { same.last = w; same.over = null; continue; } // keeps going instead of restarting
        // Two at a time is lively, more is a mess: the oldest makes room.
        if (live.length >= 2) { const old = live.reduce((a, b) => b.end < a.end ? b : a); if (!old.over) old.over = w; }
        hits.push(new Hit(kind, m.icon, w, LONG.has(kind) ? 2.6 : 1.9));
      }
    }
  }
  const power = (h, t) => min(clamp((t - h.start) / 0.12), clamp((h.end - t) / 0.4));
  // "Stop" holds the animation still for a moment, then lets it catch up.
  function hold() {
    const h = hits.find(h => h.kind === 'stop' && T > h.start && T < h.start + 1.6);
    if (h) { const a = T - h.start; Wall -= a < 0.9 ? a : 0.9 * (1 - inOut((a - 0.9) / 0.7)); }
  }
  function move(li) {
    let x = 0, y = 0, rot = 0, zoom = 0, shrink = 0;
    if (reacts) {
      // Every single word gives the scene a kick, each in its own direction.
      const ln = song.lines[li], c = current(ln), w = ln.words[c], a = T - w.start, g = rnd(li, c + 200) * 2 * PI, k = a < 0 ? 0 : sin(min(1, a / 0.07) * PI / 2) * exp(-7 * a);
      // While a word is held the camera slowly closes in on it.
      x = cos(g) * W * 0.003 * k;
      y = sin(g) * H * 0.004 * k;
      rot = (rnd(li, c + 300) - 0.5) * 0.4 * k;
      zoom = 0.020 + 0.018 * k + 0.12 * out(w.stretch / 3) * (1 - clamp((a - w.stretch) / 0.5));
    }
    for (const h of hits) {
      const e = power(h, T), a = T - h.start;
      if (e <= 0) continue;
      const kick = e * exp(-3.5 * (a % 0.5)), push = e * sin(min(1, a / 0.35) * PI / 2) * exp(-1.1 * a), most = z => { zoom = max(zoom, z); };
      switch (h.kind) {
        case 'shake': x += sin(a * 38) * W * 0.004 * kick; y += cos(a * 33) * H * 0.005 * kick; most(e * 0.06 + 0.05 * kick); break;
        case 'angry': x += sin(a * 30) * W * 0.0018 * e; y += cos(a * 26) * H * 0.002 * e; most(0.05 * e); break;
        case 'spin': rot += e * 7 * sin(a * 3.2); most(0.28 * e); break;
        case 'fly': y += e * H * 0.035 * sin(a * 2.6); rot += e * 2 * sin(a * 1.7); most(0.16 * e); break;
        case 'fall': { const k = e * exp(-2.2 * a); y += H * 0.04 * k * cos(a * 8); rot += 2 * k * sin(a * 8); most(0.24 * e); break; }
        case 'up': y -= H * 0.07 * push; most(0.16 * e); break;
        case 'down': y += H * 0.07 * push; most(0.16 * e); break;
        case 'left': x -= W * 0.06 * push; rot -= 2.5 * push; most(0.20 * e); break;
        case 'right': x += W * 0.06 * push; rot += 2.5 * push; most(0.20 * e); break;
        case 'go': most(0.04 + 0.20 * push); break;
        case 'big': most(0.04 + 0.32 * e * (0.35 + 0.65 * exp(-1.8 * a)) * spring(a)); break;
        case 'small': shrink = max(shrink, 0.42 * e * out(a / 0.3)); break;
        case 'sad': y += H * 0.02 * e * out(a); rot += 1.6 * e * out(a); most(0.10 * e); break;
      }
    }
    if (zoom <= 0 && shrink <= 0) return;
    if (shrink > 0) tint(colours(li).tile[1], 1);
    const s = (1 + zoom) * (1 - shrink);
    dc.translate(x + W / 2, y + H / 2); dc.rotate(rot * PI / 180); dc.scale(s, s); dc.translate(-W / 2, -H / 2);
    // While shrunk, the scene is a rounded card.
    dc.beginPath(); dc.roundRect(0, 0, W, H, H * 0.12 * clamp(shrink * 4)); dc.clip();
  }
  // A ripple for every word, wherever it is.
  function ripple(li, s) {
    const c = current(song.lines[li]), a = T - song.lines[li].words[c].start, f = a / 0.55, z = H * (0.20 + 0.75 * out(f));
    if (f > 0 && f < 1) ring(blob(W / 2, H * 0.47, z * 1.3, z, li + c, li + c, 0, a), s.tile[c % 3], 0.55 * (1 - f), H * 0.022 * (1 - f) + 1);
  }
  const DROP = new Path2D('M0,-1.4 C0.35,-0.7 0.8,-0.2 0.8,0.35 A0.8,0.8 0 1 1 -0.8,0.35 C-0.8,-0.2 -0.35,-0.7 0,-1.4 Z');
  const ARROW = new Path2D('M0,-0.9 L1,0.15 L0.62,0.55 L0,-0.1 L-0.62,0.55 L-1,0.15 Z');
  // Little badges with a symbol, popping up around the words one after another.
  function stickers(icon, e, a, s, n) {
    for (let i = 0; i < n; i++) {
      const sp = spring((a - i * 0.055) * 1.3) * e;
      if (sp <= 0.01) continue;
      const turn = (i + 0.35 * rnd(i, icon.codePointAt(0))) / n * 2 * PI + 0.12 * sin(Wall + i), z = H * (0.048 + 0.022 * rnd(i, 61)) * sp * (1 + 0.16 * pulse);
      const x = W * (0.5 + 0.465 * cos(turn)), y = H * (0.50 + 0.435 * sin(turn)) - H * 0.03 * abs(sin(a * 4 + i));
      shape(x, y, z, z, i, s.tile[i % 3], e);
      dc.save(); dc.translate(x, y); dc.rotate(12 * sin(a * 5 + i) * PI / 180);
      dc.globalAlpha = clamp(e); dc.fillStyle = css(s.on[i % 3]); dc.font = z * 1.05 + "px 'Apple Color Emoji', 'Segoe UI Emoji', sans-serif"; dc.textAlign = 'center'; dc.textBaseline = 'middle';
      dc.fillText(icon, 0, z * 0.06);
      dc.restore();
    }
  }
  function spoke(x, y, turn, from, to, w, col, op) { const g = (turn - 0.25) * 2 * PI; line(x + cos(g) * from, y + sin(g) * from, x + cos(g) * to, y + sin(g) * to, col, op, w); }
  // Arrows streaming across the screen. 0 is up, 90 right.
  function chevrons(e, a, dir, s) {
    const g = (dir - 90) * PI / 180, dx = cos(g), dy = sin(g);
    for (let i = 0; i < 16; i++) {
      const f = mod(a * (0.75 + 0.4 * rnd(i, 1)) + rnd(i, 2), 1), side = rnd(i, 3), along = f * 1.3 - 0.65;
      stamp(ARROW, abs(dx) < 0.1 ? W * side : W * (0.5 + along * dx), abs(dy) < 0.1 ? H * side : H * (0.5 + along * dy), H * (0.030 + 0.030 * rnd(i, 4)), dir, s.tile[i % 3], 0.95 * e * sin(f * PI));
    }
  }
  const hex = c => [c >> 16 & 255, c >> 8 & 255, c & 255], WHITE = [255, 255, 255], DISCO = [0xFF4F9A, 0x4FC3F7, 0xFFD54F, 0x9C6BFF].map(hex);
  const HEART = new Path2D('M0,0.9 C-1.5,-0.1 -0.9,-1.05 -0.35,-0.85 C-0.15,-0.78 0,-0.6 0,-0.45 C0,-0.6 0.15,-0.78 0.35,-0.85 C0.9,-1.05 1.5,-0.1 0,0.9 Z');
  const GLINT = new Path2D('M0,-1 Q0.10,-0.10 1,0 Q0.10,0.10 0,1 Q-0.10,0.10 -1,0 Q-0.10,-0.10 0,-1 Z');
  function stamp(path, x, y, size, rot, col, op) {
    if (size < 0.5 || op <= 0) return;
    dc.save(); dc.translate(x, y); dc.rotate(rot * PI / 180); dc.scale(size, size); fill(path, col, op); dc.restore();
  }
  const glint = (x, y, size, col = WHITE, op = 1) => stamp(GLINT, x, y, size, 0, col, op);
  const tint = (col, op) => { dc.fillStyle = css(col, op); dc.fillRect(0, 0, W, H); };
  const oval = (x, y, rx, ry, col, op) => { dc.beginPath(); dc.ellipse(x, y, max(0, rx), max(0, ry), 0, 0, 2 * PI); dc.fillStyle = css(col, op); dc.fill(); };
  const ring = (path, col, op, w) => { dc.strokeStyle = css(col, op); dc.lineWidth = w; dc.stroke(path); };
  function line(x1, y1, x2, y2, col, op, w) { const p = new Path2D(); p.moveTo(x1, y1); p.lineTo(x2, y2); dc.lineCap = 'round'; ring(p, col, op, w); }
  const ellipsePath = (x, y, rx, ry) => { const p = new Path2D(); p.ellipse(x, y, rx, ry, 0, 0, 2 * PI); return p; };
  function beams(e, a, cols, op) {
    for (let i = 0; i < 6; i++) {
      const x = W * (0.08 + 0.168 * i), g = 0.55 * sin(a * 2.4 + i * 1.7), w = 0.10, l = H * 1.5, p = new Path2D();
      p.moveTo(x, -H * 0.05); p.lineTo(x + sin(g - w) * l, cos(g - w) * l); p.lineTo(x + sin(g + w) * l, cos(g + w) * l); p.closePath();
      fill(p, cols[i % cols.length], op * e);
    }
  }
  function hills(height, col, op, top) {
    const p = new Path2D();
    p.moveTo(0, H);
    for (let i = 0; i <= 64; i++) p.lineTo(W * i / 64, H * (1 - height * top(i / 64)));
    p.lineTo(W, H); p.closePath();
    fill(p, col, op);
  }
  const effects = {
    time(e, a, s) { // a big clock racing round
      const r = H * 0.45 * spring(a * 1.3), x = W / 2, y = H * 0.48, hand = floor(a * 8) / 8 + out(mod(a * 8, 1) * 2) / 8;
      for (const [ink, more, op] of [[[0, 0, 0], H * 0.010, 0.30 * e], [WHITE, 0, 0.92 * e]]) {
        ring(ellipsePath(x, y, max(0, r), max(0, r)), ink, op, H * 0.010 + more);
        for (let i = 0; i < 12; i++) spoke(x, y, i / 12, r * (i % 3 ? 0.92 : 0.86), r * 0.96, H * (i % 3 ? 0.008 : 0.014) + more, ink, op);
        spoke(x, y, hand * 0.9, r * 0.66, r * 0.84, H * 0.012 + more, ink, op);
        spoke(x, y, hand * 0.9 / 12 + 0.8, r * 0.66, r * 0.76, H * 0.018 + more, ink, op);
      }
      stickers('⏰', e, a, s, 4);
    },
    up(e, a, s) { chevrons(e, a, 0, s); }, right(e, a, s) { chevrons(e, a, 90, s); }, down(e, a, s) { chevrons(e, a, 180, s); }, left(e, a, s) { chevrons(e, a, 270, s); },
    go(e, a, s) { // speed lines
      for (let i = 0; i < 44; i++) {
        const f = mod(a * (1.3 + rnd(i, 1)) + rnd(i, 2), 1), g = rnd(i, 3) * 2 * PI, r0 = 0.62 * (0.42 + 0.6 * f), r1 = r0 + 0.62 * (0.16 * f + 0.02);
        line(W / 2 + cos(g) * W * r0, H / 2 + sin(g) * H * r0, W / 2 + cos(g) * W * r1, H / 2 + sin(g) * H * r1, i % 3 ? WHITE : s.tile[0], 0.8 * e * sin(f * PI), H * 0.007 * (0.5 + f));
      }
    },
    stop(e, a, s) {
      const p = new Path2D(), m = H * 0.03;
      tint([0, 0, 0], 0.22 * e);
      p.roundRect(m, m, W - 2 * m, H - 2 * m, H * 0.08); ring(p, WHITE, 0.9 * e, H * 0.022);
      stickers('✋', e, a, s, 5);
    },
    big(e, a, s) { for (let i = 0; i < 3; i++) { const f = clamp((a - i * 0.12) / 0.8), z = H * 1.2 * out(f); if (f > 0 && f < 1) ring(blob(W / 2, H * 0.48, z * 1.3, z, 5, 1, f, a), s.tile[i], (1 - f) * e, H * 0.07 * (1 - f) + 1); } },
    small() { },
    sad(e) {
      tint(hex(0x17305E), 0.42 * e);
      for (let i = 0; i < 16; i++) { const f = mod(Wall * (0.16 + 0.14 * rnd(i, 1)) + rnd(i, 2), 1); stamp(DROP, W * rnd(i, 4), H * (1.1 * f * f - 0.05), H * (0.010 + 0.012 * rnd(i, 3)), 0, hex(0x9CC4FF), 0.9 * e); }
    },
    angry(e, a) {
      tint(hex(0xB3121D), 0.30 * e);
      for (let i = 0; i < 12; i++) { const g = i * PI / 6 + 0.2, z = H * (0.20 + 0.04 * sin(a * 19 + i * 2)) * e; fill(blob(W / 2 + cos(g) * W * 0.62, H / 2 + sin(g) * H * 0.66, z, z, 4, 4, 0, a * 4 + i), hex(0xE5232F), 0.92 * e); }
    },
    eyes(e, a) {
      for (let i = 0; i < 4; i++) {
        const z = max(0, H * (0.075 + 0.03 * rnd(i, 8)) * spring(a * 1.3 - i * 0.12) * e), ex = W * (i % 2 ? 0.88 : 0.12) + W * 0.03 * sin(i * 2), ey = H * (i < 2 ? 0.16 : 0.80), shut = mod(a * 0.9 + i * 0.21, 1) > 0.90;
        for (const k of [-1, 1]) {
          const px = ex + k * z * 1.08, ry = z * 1.15 * (shut ? 0.08 : 1);
          oval(px, ey, z, ry, WHITE, e); ring(ellipsePath(px, ey, z, ry), [0, 0, 0], 0.8 * e, H * 0.005);
          if (!shut) oval(px + sin(a * 3 + i) * 0.38 * z, ey + cos(a * 2.3 + i) * 0.25 * z, z * 0.48, z * 0.52, hex(0x16121A), e);
        }
      }
    },
    icon(e, a, s, h) { stickers(h.icon, e, a, s, 8); },
    flash(e, a) {
      beams(e, a, [WHITE, hex(0xFFF3C4)], 0.26);
      for (let i = 0; i < 9; i++) { const u = a * 1.1 + rnd(i, 1), n = floor(u); glint(W * rnd(i, n + 50), H * rnd(i, n + 90), H * 0.09 * exp(-5 * (u - n)) * e); }
      tint(WHITE, 0.82 * e * exp(-6.5 * (a % 0.5))); // two soft flashes a second, under the three that can trigger seizures
    },
    fire(e) {
      hills(0.27 * e, hex(0xF4511E), 0.90, x => 0.55 + 0.25 * sin(x * 23 + Wall * 5) + 0.30 * abs(sin(x * 41 - Wall * 7)));
      hills(0.19 * e, hex(0xFF9800), 0.92, x => 0.55 + 0.25 * sin(x * 29 - Wall * 6) + 0.30 * abs(sin(x * 47 + Wall * 8)));
      hills(0.10 * e, hex(0xFFE082), 0.95, x => 0.55 + 0.25 * sin(x * 31 + Wall * 7) + 0.30 * abs(sin(x * 53 - Wall * 9)));
      for (let i = 0; i < 26; i++) { const f = mod(Wall * (0.35 + 0.3 * rnd(i, 1)) + rnd(i, 2), 1), z = H * 0.014 * (1 - f) * (0.6 + rnd(i, 3)); shape(W * (rnd(i, 4) + 0.02 * sin(Wall * 3 + i)), H * (1 - 0.85 * f), z, z, i, hex(i % 2 ? 0xFFE082 : 0xFFB74D), e); }
    },
    rain(e) {
      const p = new Path2D(), col = hex(0xB3D7FF);
      tint(hex(0x1B3A5C), 0.30 * e);
      for (let i = 0; i < 90; i++) { const f = mod(Wall * (0.9 + 0.7 * rnd(i, 1)) + rnd(i, 2), 1), len = H * (0.03 + 0.04 * rnd(i, 3)), x = W * (rnd(i, 4) * 1.1 - 0.12 * f), y = H * (1.15 * f - 0.08); p.moveTo(x, y); p.lineTo(x - len * 0.12, y + len); }
      dc.lineCap = 'round';
      ring(p, col, 0.95 * e, H * 0.0055);
      for (let i = 0; i < 12; i++) { const f = mod(Wall * 1.6 + rnd(i, 5), 1), w = H * 0.05 * f; ring(ellipsePath(W * rnd(i, 6), H * (0.95 + 0.04 * rnd(i, 7)), w, w * 0.25), col, (1 - f) * e, H * 0.003); }
    },
    water(e) {
      for (let l = 0; l < 3; l++) hills((0.33 - 0.08 * l) * e, hex([0x4FC3F7, 0x0288D1, 0x01579B][l]), 0.55 + 0.12 * l, x => 0.80 + 0.13 * sin(x * (7 + 2 * l) + Wall * (2 + l * 0.6) * (l === 1 ? -1 : 1)) + 0.05 * sin(x * 17 + Wall * 3));
      for (let i = 0; i < 14; i++) { const f = mod(Wall * 0.3 + rnd(i, 1), 1), z = H * 0.012 * (0.5 + rnd(i, 2)); oval(W * rnd(i, 3), H * (1 - 0.32 * f * e), z, z, WHITE, 0.6 * e * (1 - f)); }
    },
    snow(e) {
      for (let i = 0; i < 60; i++) {
        const f = mod(Wall * (0.10 + 0.12 * rnd(i, 1)) + rnd(i, 2), 1), z = H * (0.004 + 0.012 * rnd(i, 3)), x = W * (rnd(i, 4) + 0.03 * sin(Wall + i)), y = H * (1.1 * f - 0.05);
        if (i % 4 === 0) fill(blob(x, y, z * 1.8, z * 1.8, 5, 5, 0, Wall * 0.5 + i), WHITE, 0.95 * e); else oval(x, y, z, z, WHITE, 0.9 * e);
      }
      hills(0.09 * e, hex(0xF5FAFF), 0.95, x => 0.7 + 0.2 * sin(x * 6 + 1) + 0.1 * sin(x * 13));
    },
    heart(e, a) {
      for (let i = 0; i < 22; i++) {
        const f = a * (0.28 + 0.22 * rnd(i, 1)) - 0.35 * rnd(i, 2);
        if (f > 0 && f < 1) stamp(HEART, W * (rnd(i, 4) + 0.025 * sin(Wall * 2 + i)), H * (1.08 - 1.15 * f), H * (0.025 + 0.045 * rnd(i, 3)) * (1 + 0.25 * pulse), 14 * sin(Wall * 2.4 + i), hex([0xFF5C8A, 0xFF8FB1, 0xE91E63][i % 3]), e * clamp((1 - f) * 4));
      }
    },
    stars(e, a) {
      tint(hex(0x0B1038), 0.30 * e);
      for (let i = 0; i < 46; i++) glint(W * rnd(i, 2), H * 0.96 * rnd(i, 3), H * (0.012 + 0.035 * rnd(i, 4)) * (0.5 + 0.5 * sin(Wall * (2 + 3 * rnd(i, 1)) + i * 2.1)) * e, i % 3 ? WHITE : hex(0xFFE9A8), 0.95);
      for (let i = 0; i < 2; i++) { const f = mod(a * 0.8 + i * 0.5, 1), x = W * (0.15 + 0.4 * i + 0.5 * f), y = H * (0.05 + 0.1 * i + 0.35 * f), k = sin(f * PI) * e; line(x - W * 0.09 * k, y - H * 0.07 * k, x, y, WHITE, 0.8 * k, H * 0.005); glint(x, y, H * 0.03 * k); }
    },
    money(e) {
      for (let i = 0; i < 34; i++) {
        const f = mod(Wall * (0.35 + 0.25 * rnd(i, 1)) + rnd(i, 2), 1), z = H * (0.020 + 0.022 * rnd(i, 3)), turn = abs(cos(Wall * (3 + 3 * rnd(i, 5)) + i)), x = W * rnd(i, 4), y = H * (1.2 * f - 0.1);
        oval(x, y, z * max(0.12, turn), z, hex(0xE6A100), e); oval(x, y, z * 0.78 * max(0.08, turn), z * 0.78, hex(0xFFD54F), e);
      }
    },
    fly(e) {
      for (let i = 0; i < 12; i++) {
        const f = mod(Wall * (0.30 + 0.25 * rnd(i, 1)) + rnd(i, 2), 1), w = H * (0.18 + 0.22 * rnd(i, 3)), x = W * rnd(i, 4) - w / 2, y = H * (1.4 * f - 0.2), p = new Path2D(), q = new Path2D();
        p.roundRect(x, y, w, w * 0.22, w * 0.11); q.roundRect(x + w * 0.22, y - w * 0.14, w * 0.5, w * 0.2, w * 0.1);
        fill(p, WHITE, 0.42 * e); fill(q, WHITE, 0.42 * e);
      }
    },
    fall(e, a, s) { for (let i = 0; i < 24; i++) { const f = a * (0.55 + 0.5 * rnd(i, 1)) - 0.5 * rnd(i, 2), z = H * (0.02 + 0.04 * rnd(i, 3)); if (f > 0) shape(W * rnd(i, 4), H * (1.25 * f * f - 0.1), z, z, i, s.tile[i % 3], e); } },
    shake(e, a, s) { for (let i = 0; i < 2; i++) { const f = mod(a + i * 0.5, 1), z = H * 1.1 * out(f); if (a > i * 0.5) ring(blob(W / 2, H / 2, z, z, 4, 4, 0, a), s.fg, (1 - f) * 0.7 * e, H * 0.05 * (1 - f) + 1); } },
    dance(e, a) {
      beams(e, a, DISCO, 0.34);
      for (let i = 0; i < 40; i++) { const f = mod(Wall * (0.22 + 0.2 * rnd(i, 1)) + rnd(i, 2), 1), z = H * (0.008 + 0.010 * rnd(i, 3)); shape(W * (rnd(i, 4) + 0.02 * sin(Wall * 3 + i)), H * (1.1 * f - 0.05), z * max(0.2, abs(cos(Wall * 4 + i))), z, i, DISCO[i % 4], e); }
    },
    spin(e, a, s) { for (let i = 0; i < 16; i++) { const g = i * PI / 8 + a * 2.6, z = H * 0.035 * e * (1 + 0.4 * pulse); shape(W / 2 + cos(g) * W * 0.44, H * 0.5 + sin(g) * H * 0.43, z, z, i, s.tile[i % 3], e); } },
    dark(e, a) {
      const r = H * lerp(1.3, 0.52, out(a / 0.5) * e) * (1 + 0.04 * pulse);
      for (let i = 0; i < 3; i++) { const p = new Path2D(); p.rect(0, 0, W, H); p.ellipse(W / 2, H * 0.48, r * (1.45 + 0.16 * i), r * (0.92 + 0.12 * i), 0, 0, 2 * PI); dc.fillStyle = css([0, 0, 0], 0.55 * e); dc.fill(p, 'evenodd'); }
    },
    sun(e, a) {
      const up = spring(a * 0.8) * e, x = W * 0.86, y = H * (0.18 + 0.5 * (1 - up)), z = H * 0.15 * (1 + 0.08 * pulse), col = hex(0xFFC93C);
      for (let i = 0; i < 12; i++) { const g = i * PI / 6 + Wall * 0.35, l = z * (1.9 + 0.25 * sin(Wall * 4 + i * 2)); line(x + cos(g) * z * 1.35, y + sin(g) * z * 1.35, x + cos(g) * l, y + sin(g) * l, col, e, H * 0.016); }
      tint(hex(0xFFB300), 0.16 * e);
      fill(blob(x, y, z * 1.1, z * 1.1, 4, 4, 0, Wall * 0.4), col, e);
    },
    colour(e, a) {
      [0xFF5A5F, 0xFF9F45, 0xFFD93D, 0x4CD97B, 0x3FA9F5, 0x9C6BFF].forEach((c, i) => { const z = H * (1.05 - 0.075 * i) * out((a - i * 0.05) / 0.7); if (z > 1) ring(ellipsePath(W / 2, H * 1.12, z * 1.05, z), hex(c), 0.45 * e, H * 0.072); });
    },
  };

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
    if (reacts) listen(); else { hits = []; hitsFor = null; }
    hold();
    dc.save();
    move(li);
    motion(li);
    dc.restore();
    if (reacts) ripple(li, colours(li));
    for (const h of hits) { const e = power(h, T); if (e > 0) { dc.save(); effects[h.kind](e, T - h.start, colours(li), h); dc.restore(); } }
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
    // The Mac app reports a held note about 30 times a second; in between, it is still going on.
    const since = now() - heldAt;
    if (active) follow(position() + offset + LEAD, offset + LEAD, held > 0 && since < 0.2 ? held + since : 0, sung, onsets, singing, since < 0.5);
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
    voice(h, s, n, on) { held = h; sung = s; onsets = n; singing = on; heldAt = now(); },
    level(x, hearing) { beat.level = x; beat.hearing = hearing; },
    options(o) { if ('style' in o) style = o.style; if ('reacts' in o) reacts = o.reacts; if ('offset' in o) offset = o.offset; if ('screen' in o) screenNo = o.screen; if ('active' in o) active = o.active; },
    follow, words: () => song.lines.map(l => l.words.map(w => [w.text, w.start])), // for tests
    still(t, wall) { active = false; draw(t, wall); }, // for tests
  };
})();
