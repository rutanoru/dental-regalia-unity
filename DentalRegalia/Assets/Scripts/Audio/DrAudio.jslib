// 曲・環境音・短い曲・子守唄(WebGL)。ツクール版 js/core.js の 音の 卓と js/nakama.js の 子守唄を そのまま 写した もの。
//  WebGL の Unity には 高い音を 切る フィルタが 無いので、ここだけ ブラウザの WebAudio で 鳴らす。
//  曲の 名前・音量の 補正・くり返しの 位置・先読みは すべて ツクール版と 同じ。
mergeInto(LibraryManager.library, {
DrAudio_Init: function (urlPtr, prePtr) {
  if (window.DRAU) return;
  const BASE = UTF8ToString(urlPtr), PRE = UTF8ToString(prePtr).split(','), OPT = { bgm: 60, bgs: 50 }, warn = (k, e) => console.warn('[DrAudio] ' + k, e && e.message || e);
function srand(seed) { let a = seed >>> 0; return function () { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
const AU = { ctx: null, bgm: null, bgmName: '', bgsName: null, unlocked: false, buf: {}, pos: {}, me: null, after: undefined, tone: { rate: 1, cut: 20000, duck: 1 }, log: null };
const AU_GAIN = { // 音量の 補正(dB)
  '03_Battle_Against_the_Demon': -3.6, '03_Fountain_of_Solace': -1.5, '03_Otherworldly_Corridor': -3, '03_Party_at_the_Royal_Palace': 0.1, Castle1: 2.7, Dungeon1: 1.5, Dungeon2: -1, Dungeon3: -0.1,
  Field1: -2.8, Field2: -2.1, Theme1: -2.1, Theme2: 0.6, Town1: 2.2, Town2: -1.6, Town3: 2.4, battle: -2.3, boss: -2.1, dungeon: -2, field: -2.2, town: -2.1,
  or_town: 0.7, or_town2: 0.8, or_town3: 0.1, or_castle: 0.5, or_field: 0.6, or_field2: -0.4, or_dungeon: 1.9, or_dungeon2: 1, or_dungeon3: 1.4, or_memory: 1.3, or_abyss: 1.5, or_solace: 1.1, or_battle: 1.7, or_boss: 2.3, or_lastboss: 2.2, or_ending: 0.5, 'me/or_victory': 1.2, 'me/or_fanfare': -1,
  'me/Fanfare1': 1, 'me/Gameover1': 2, 'me/Inn': 0.6, 'me/Mystery': 3.5, 'me/Victory1': -4,
  'bgs/Darkness': -6.3, 'bgs/Drips': 8, 'bgs/Night': 4.5, 'bgs/Quake': -9, 'bgs/River': 2, 'bgs/Wind': -6.5, 'bgs/~birds': 7, 'bgs/~fire': -4
};
// くり返しの [戻り先, 折り返し](秒)。書いて いない 曲は はじめから 終わりまで 継ぎ目なく つながる
const AU_LOOP = { battle: [74.96, 149.626], boss: [60.96, 149.418], dungeon: [72.58, 136.58], field: [9.4, 151.9], town: [63.86, 125.862], Theme1: [67.52, 127.79], Town2: [2.1, 67.554], Town3: [6.54, 114.814], Dungeon1: [5.22, 107.674] };
const AU_LEN = { '03_Battle_Against_the_Demon': 48.66, '03_Fountain_of_Solace': 86.4, '03_Otherworldly_Corridor': 57.43, '03_Party_at_the_Royal_Palace': 64.58, Castle1: 64, Dungeon2: 68.45, Dungeon3: 69.818, Field1: 69.818, Field2: 72, Theme2: 123.23, Town1: 84.156 };
// or_ の 曲(この 作品の ために 書いた 曲):[本体の 長さ]。ファイルは「本体+余韻」。余韻を 次の 頭に 重ねて つなぐ
const AU_TAIL = { or_town: 51.428571, or_town2: 37.647059, or_town3: 61.276596, or_castle: 43.636364, or_field: 60.952381, or_field2: 39.183673, or_dungeon: 54.857143, or_dungeon2: 45.714286, or_dungeon3: 49.230769, or_memory: 54.0, or_abyss: 49.655172, or_solace: 58.181818, or_battle: 46.829268, or_boss: 50.526316, or_lastboss: 40.56338, or_ending: 68.571429 };
const AU_HEAD = { or_battle: 1, or_boss: 1, or_lastboss: 1, battle: 1, boss: 1, '03_Battle_Against_the_Demon': 1 };   // いつも 頭から 鳴らす 曲
const AU_HOLD = { or_fanfare: 1, Inn: 1, Fanfare1: 1, Mystery: 1 };                         // 終わるまで 次の 曲を 待たせる 短い曲
const AU_MAX = 120e6;                                                        // 展開した 曲を 覚えておく 量の 上限(バイト)
const AU_RESUME = 240;                                                       // この 秒数 以内に 戻れば 続きから
const auKey = n => String(n || '').replace(/\.mp3$/, '');
const auDb = k => Math.pow(10, (AU_GAIN[k] || 0) / 20);
const auNow = () => AU.ctx ? AU.ctx.currentTime : 0;
function auNote(...a) { if (AU.log) AU.log.push([+auNow().toFixed(3), ...a]); }
function auRamp(p, v, sec) { const t = auNow(); try { p.cancelScheduledValues(t); p.setValueAtTime(p.value, t); p.linearRampToValueAtTime(v, t + Math.max(0.005, sec)); } catch (e) { p.value = v; } }
function auInit() {
  if (AU.ctx) return; const C = window.AudioContext || window.webkitAudioContext; if (!C) return;
  try { AU.ctx = new C(); } catch (e) { return; }
  const c = AU.ctx, G = (v, to) => { const g = c.createGain(); g.gain.value = v; g.connect(to); return g; };
  AU.lim = c.createDynamicsCompressor(); AU.lim.threshold.value = -5; AU.lim.knee.value = 4; AU.lim.ratio.value = 14; AU.lim.attack.value = 0.003; AU.lim.release.value = 0.16; AU.lim.connect(c.destination);
  AU.gBgm = G(1, AU.lim); AU.flt = c.createBiquadFilter(); AU.flt.type = 'lowpass'; AU.flt.frequency.value = 20000; AU.flt.Q.value = 0.5; AU.flt.connect(AU.gBgm);
  AU.gMe = G(1, AU.lim); AU.gBgs = G(1, AU.lim); bgmVol();
}
function audioUnlock() {
  if (AU.unlocked) return; AU.unlocked = true; setTimeout(auSynthWarm, 0);
  auInit(); auWake(); seDecode();
  if (AU.pending) { const n = AU.pending; AU.pending = null; bgm(n); }
  if (AU.pendingBgs) { const n = AU.pendingBgs; AU.pendingBgs = null; bgs(n); }
  // よく 使う 短い曲と 戦闘曲は 先に 読んでおく(はじまりが 遅れないように)
  setTimeout(() => { for (const n of PRE) auLoad(n).catch(() => { }); }, 2500);
}
// 効果音(core.js の se):mp3 は Unity から 受けとり、音を 出せるように なった ときに まとめて 展開する
const SE = {};
function seDecode() { if (!AU.ctx) return; for (const k in SE) { const s = SE[k]; if (!s.raw) continue; const r = s.raw; s.raw = null; try { const p = AU.ctx.decodeAudioData(r, b => { s.b = b; }, e => warn('se ' + k, e)); if (p && p.catch) p.catch(() => { }); } catch (e) { warn('se ' + k, e); } } }
function seAdd(k, ab) { SE[k] = { raw: ab, b: null, n: 0 }; if (AU.unlocked) seDecode(); }
function sePlay(k, gain, rate) {
  const e = SE[k]; if (!e || !e.b || !AU.ctx) return;
  try { const s = AU.ctx.createBufferSource(), g = AU.ctx.createGain(); s.buffer = e.b; if (rate > 0 && rate !== 1) s.playbackRate.value = rate; g.gain.value = gain; s.connect(g); g.connect(AU.lim); s.start(); e.n++; auNote('se', k, +gain.toFixed(3)); } catch (x) { }
}
// 端末が 音を 止めた あと(着信・画面を 閉じた など)に 起こす
function auWake() { const c = AU.ctx; if (c && c.state !== 'running' && c.state !== 'closed' && !document.hidden && c.resume) { const p = c.resume(); if (p && p.catch) p.catch(() => { }); } }
for (const ev of ['pointerdown', 'keydown', 'touchend']) addEventListener(ev, () => { if (AU.unlocked) auWake(); else audioUnlock(); }, true);
document.addEventListener('visibilitychange', () => { const c = AU.ctx; if (!c) return; if (document.hidden) { try { c.suspend(); } catch (e) { } } else auWake(); });
// 読みこみ(32kHz に 展開。もとの mp3 の 高さの 上限に 合わせ、記憶の 使いすぎを 防ぐ)
function auDecode(ab) {
  const go = c => new Promise((res, rej) => { const p = c.decodeAudioData(ab, res, rej); if (p && p.catch) p.catch(rej); });
  const O = window.OfflineAudioContext || window.webkitOfflineAudioContext;
  try { if (O) return go(new O(2, 1, 32000)); } catch (e) { }
  return go(AU.ctx);
}
const auSize = b => b ? b.length * b.numberOfChannels * 4 : 0;
function auLoad(path) {
  const h = AU.buf[path]; if (h) { h.use = performance.now(); return h.p; }
  const r = AU.buf[path] = { use: performance.now(), b: null };
  r.p = fetch(BASE + path.replace(/^\w+\//, '') + '.mp3').then(x => x.ok ? x.arrayBuffer() : Promise.reject(new Error('no ' + path))).then(auDecode).then(b => { r.b = auBake(path, b); r.use = performance.now(); auEvict(path); return r.b; });
  r.p.catch(() => { delete AU.buf[path]; });
  return r.p;
}
function auEvict(keep) {
  let sum = 0; for (const k in AU.buf) sum += auSize(AU.buf[k].b);
  const live = k => k === keep || PRE.includes(k) || k.startsWith('me/') || (AU.bgm && k === 'bgm/' + AU.bgm.key) || (AU.bs && k === 'bgs/' + AU.bs.key);
  for (const k of Object.keys(AU.buf).filter(k => AU.buf[k].b && !live(k)).sort((a, b) => AU.buf[a].use - AU.buf[b].use)) { if (sum <= AU_MAX) break; sum -= auSize(AU.buf[k].b); delete AU.buf[k]; }
}
// 「本体+余韻」の 曲:1周目は そのまま、終わりに 余韻と 頭を 重ねた 部分を 作り、2周目からは [余韻の長さ, 本体+余韻の長さ] を くり返す
function auTail(b, len) {
  const sr = b.sampleRate, n = Math.round(len * sr), d0 = b.getChannelData(0); let sh = 0; { let i = 0; const m = Math.round(0.06 * sr); while (i < m && Math.abs(d0[i]) < 2e-4) i++; if (i > 0.015 * sr && i < m) sh = Math.round(1105 / 44100 * sr); }
  const t = Math.min(b.length - sh - n, n - 1); if (t <= 0) { b._s = 0; b._e = b.duration; return b; }
  let out; try { out = AU.ctx.createBuffer(b.numberOfChannels, n + t, sr); } catch (e) { b._s = 0; b._e = len; return b; }
  for (let c = 0; c < b.numberOfChannels; c++) { const i0 = b.getChannelData(c), o = out.getChannelData(c); o.set(i0.subarray(sh, sh + n + t)); for (let i = 0; i < t; i++) o[n + i] += i0[sh + i]; }
  out._s = t / sr; out._e = (n + t) / sr; return out;
}
// くり返しの 継ぎ目を 波形に 焼きこむ
function auBake(path, b) {
  const key = path.replace(/^\w+\//, ''), sr = b.sampleRate; if (path.startsWith('me/')) return b;
  if (AU_TAIL[key]) return auTail(b, AU_TAIL[key]);
  const L = AU_LOOP[key] || [0, AU_LEN[key] || b.duration];
  // 復号器に よっては 頭に 空白が 残る(mp3の 遅れ 1105サンプル)。長さで 見分けて ずらす
  let sh = 0; { const d = b.getChannelData(0), n = Math.min(d.length, Math.round(0.06 * sr)); if (AU_LEN[key] && b.duration > AU_LEN[key] + 0.02) { let i = 0; while (i < n && Math.abs(d[i]) < 2e-4) i++; if (i > 0.015 * sr && i < n) sh = 1105 / 44100; } }
  const xfs = path.startsWith('bgs/') ? Math.min(0.35, b.duration * 0.12) : L[0] > 0.2 ? 0.09 : 0.006;
  let s = Math.round((L[0] + sh) * sr), e = Math.min(b.length, Math.round((L[1] + sh) * sr)); const xf = Math.round(xfs * sr);
  const bg = path.startsWith('bgs/'); if (bg) s = xf;                       // 環境音は 終わりを 頭に 溶かす
  let out; try { out = AU.ctx.createBuffer(b.numberOfChannels, e, sr); } catch (err) { b._s = 0; b._e = b.duration; return b; }
  for (let c = 0; c < b.numberOfChannels; c++) {
    const i0 = b.getChannelData(c), o = out.getChannelData(c); o.set(i0.subarray(0, e));
    for (let i = 0; i < xf; i++) { const k = (i + 1) / xf, a = Math.cos(k * Math.PI / 2), q = Math.sin(k * Math.PI / 2); o[e - xf + i] = i0[e - xf + i] * a + (s >= xf ? i0[s - xf + i] * q : 0); }
  }
  out._s = s / sr; out._e = e / sr; return out;
}
function auPosOf(v) { if (!v || !v.src) return 0; let p = v.at + (auNow() - v.t0) * v.rate; const L = v.b._e - v.b._s; if (p > v.b._e && L > 0) p = v.b._s + (p - v.b._s) % L; return p; }
function auStop(v, sec) {
  if (!v) return; v.dead = true; if (!v.src) return;
  if (v.key && !AU_HEAD[v.key]) AU.pos[v.key] = { p: auPosOf(v), t: performance.now() };
  auRamp(v.g.gain, 0, sec); try { v.src.stop(auNow() + sec + 0.05); } catch (e) { }
  auNote('stop', v.key, sec);
}
let WT = {};   // 土地の 音色。短い曲や 子守唄の あと、同じ 曲に もどる ときも かけ直す
function bgm(n, o) { bgm0(n, o); if (n && WT.k === auKey(n) && AU.unlocked && !(AU.me && AU.me.hold)) bgmTone(WT.t, 0.5); }
function bgm0(name, o) {
  if (!AU.unlocked) { AU.pending = name; return; }
  o = o || {}; const key = auKey(name);
  if (AU.ly) { AU.ly.stop(1.2); AU.ly = null; }
  if (AU.me && AU.me.hold && !key) { AU.bgmName = name; AU.after = undefined; auStop(AU.bgm, 0.3); AU.bgm = null; return; }
  if (AU.me && AU.me.hold) { AU.bgmName = name; if (AU.bgm && AU.bgm.key !== key) { auStop(AU.bgm, 0.05); AU.bgm = null; } AU.after = name; auNote('wait', key); return; }
  const meFade = AU.me ? 0.5 : 0; if (AU.me) auMeStop(meFade);
  AU.after = undefined;
  if (AU.bgmName === name && AU.bgm && !AU.bgm.dead) return;
  const old = AU.bgm; AU.bgmName = name; AU.bgm = null; bgmTone();
  auStop(old, o.out != null ? o.out : AU_HEAD[key] ? 0.12 : 0.6);
  if (!key || !AU.ctx) return;
  const v = AU.bgm = { key, dead: false, rate: 1 };
  auLoad('bgm/' + key).then(b => {
    if (v.dead || AU.bgm !== v) return;
    const c = AU.ctx, sv = AU.pos[key], cont = !o.head && !AU_HEAD[key] && sv && performance.now() - sv.t < AU_RESUME * 1000;
    v.b = b; v.src = c.createBufferSource(); v.src.buffer = b; v.src.loop = true; v.src.loopStart = b._s || 0; v.src.loopEnd = b._e || b.duration;
    v.g = c.createGain(); v.g.gain.value = 0; v.src.connect(v.g); v.g.connect(AU.flt);
    v.rate = AU.tone.rate; v.src.playbackRate.value = v.rate;
    v.at = cont ? Math.min(sv.p, (b._e || b.duration) - 0.1) : 0; v.t0 = c.currentTime + meFade * 0.7;
    v.src.start(v.t0, v.at);
    const up = o.in != null ? o.in : cont ? 0.9 : AU_HEAD[key] ? 0.02 : 0.35, g = v.g.gain;
    g.setValueAtTime(0, v.t0); g.linearRampToValueAtTime(auDb(key), v.t0 + up);
    auNote('start', key, +v.at.toFixed(2), +(v.t0).toFixed(3), up);
  }).catch(() => { // 読めない(ファイルを 直接 開いた など)ときは これまでの 鳴らし方で
    if (v.dead || AU.bgm !== v) return;
    try { const a = new Audio(BASE + key + '.mp3'); a.loop = true; a.volume = OPT.bgm / 100 * 0.7; const p = a.play(); if (p && p.catch) p.catch(() => { }); v.el = a; const t = setInterval(() => { if (v.dead) { clearInterval(t); a.pause(); } else a.volume = OPT.bgm / 100 * 0.7 * AU.tone.duck; }, 120); } catch (e) { }
  });
}
// 音色:{ rate:速さ, cut:高い音を 切る 高さ(Hz), duck:小さく する 割合 }。何も 渡さないと もとに 戻す
function bgmTone(t, sec) {
  t = Object.assign({ rate: 1, cut: 20000, duck: 1 }, t || {}); const T = AU.tone; if (T.rate === t.rate && T.cut === t.cut && T.duck === t.duck) return; AU.tone = t; if (!AU.ctx) return;
  const v = AU.bgm; if (v && v.src && v.rate !== t.rate) { v.at = auPosOf(v); v.t0 = auNow(); v.rate = t.rate; try { v.src.playbackRate.setValueAtTime(t.rate, auNow()); } catch (e) { } }
  auRamp(AU.flt.frequency, t.cut, sec || 0.6); bgmVol(sec || 0.6);
}
function bgmVol(sec) {
  if (!AU.ctx) return; const s = sec || 0.05;
  auRamp(AU.gBgm.gain, OPT.bgm / 100 * 0.7 * AU.tone.duck, s); auRamp(AU.gMe.gain, OPT.bgm / 100 * 0.8, s); auRamp(AU.gBgs.gain, OPT.bgs / 100 * 0.6, s);
}
// 環境音(BGS)。'~birds' '~fire' '~sea' は その場で 作る
function bgs(name) {
  if (!AU.unlocked) { AU.pendingBgs = name; return; }
  if (AU.bgsName === name && (AU.bs || !name)) return;
  AU.bgsName = name; if (AU.bs) { const o = AU.bs; o.dead = true; if (o.src) { auRamp(o.g.gain, 0, 0.7); try { o.src.stop(auNow() + 0.8); } catch (e) { } } AU.bs = null; }
  if (!name || !AU.ctx) return;
  const key = auKey(name), v = AU.bs = { key, dead: false };
  (key[0] === '~' ? Promise.resolve(auSynthBgs(key)) : auLoad('bgs/' + key)).then(b => {
    if (v.dead || AU.bs !== v || !b) return; const c = AU.ctx;
    v.src = c.createBufferSource(); v.src.buffer = b; v.src.loop = true; v.src.loopStart = b._s || 0; v.src.loopEnd = b._e || b.duration; v.g = c.createGain(); v.g.gain.value = 0; v.src.connect(v.g); v.g.connect(AU.gBgs); v.src.start();
    v.g.gain.setValueAtTime(0, c.currentTime); v.g.gain.linearRampToValueAtTime(auDb('bgs/' + key), c.currentTime + 1);
  }).catch(() => { });
}
// 手の すいた 時に 先に 作っておく(最初の 地図の 切り替えで 引っかからないように)
function auSynthWarm() {
  const L = ['~birds', '~fire', '~sea'], idle = window.requestIdleCallback ? f => requestIdleCallback(f, { timeout: 8000 }) : f => setTimeout(f, 1500);
  const next = () => { const k = L.shift(); if (!k) return; idle(() => { try { auSynthBgs(k); } catch (e) { } setTimeout(next, 700); }); }; setTimeout(next, 500);
}
const AU_SYN = {};
function auSynthBgs(k) {
  if (AU_SYN[k]) return AU_SYN[k]; const sr = 22050, D = 24, n = sr * D, b = AU.ctx.createBuffer(1, n, sr), d = b.getChannelData(0), R = srand(k.length * 977 + k.charCodeAt(1));
  if (k === '~birds') { // 小鳥:短い さえずりを まばらに
    for (let i = 0; i < 26; i++) { let t = R() * (D - 2.2); const base = 2300 + R() * 2200, m = 2 + Math.floor(R() * 5), vol = 0.05 + R() * 0.12; for (let j = 0; j < m; j++) { const len = 0.05 + R() * 0.09, up = (R() - 0.4) * 1500, s0 = Math.floor(t * sr); let ph = 0; for (let q = 0; q < len * sr; q++) { const z = q / (len * sr), f = base + up * z + 180 * Math.sin(z * 25); ph += f / sr * 6.2832; d[s0 + q] += Math.sin(ph) * Math.sin(z * Math.PI) ** 1.4 * vol; } t += len + 0.04 + R() * 0.1; } }
    let l = 0; for (let i = 0; i < n; i++) { l += ((R() * 2 - 1) - l) * 0.04; d[i] += l * 0.05 * (0.7 + 0.3 * Math.sin(i / n * 6.2832 * 3)); }
  } else if (k === '~fire') { // 炉と 溶岩:低い うなりと 爆ぜる 音
    let l = 0, l2 = 0; for (let i = 0; i < n; i++) { const w = R() * 2 - 1; l += (w - l) * 0.012; l2 += (l - l2) * 0.02; d[i] = l2 * 5 * (0.75 + 0.25 * Math.sin(i / n * 6.2832 * 5)) + l * 0.25; }
    for (let i = 0; i < 120; i++) { const s0 = Math.floor(R() * (n - 900)), v = 0.03 + R() * R() * 0.22, dec = 60 + R() * 260; for (let q = 0; q < 800; q++) d[s0 + q] += (R() * 2 - 1) * v * Math.exp(-q / dec); }
  } else { // 波・風:ゆっくり 満ち引き
    let l = 0; for (let i = 0; i < n; i++) { l += ((R() * 2 - 1) - l) * 0.09; d[i] = l * 0.55 * (0.35 + 0.65 * Math.pow(0.5 + 0.5 * Math.sin(i / n * 6.2832 * 4), 2)); }
  }
  const xf = Math.floor(sr * 0.4); for (let i = 0; i < xf; i++) { const q = i / xf; d[n - xf + i] = d[n - xf + i] * (1 - q) + d[i] * q; } b._s = 0.4; b._e = D; return AU_SYN[k] = b;
}

// ME(ファンファーレ等):曲を 止めて 1回 鳴らし、終わったら 曲を 続きから 戻す。
// 鳴っている 間に 別の 曲を 頼まれたら、宿・加入の 曲は 終わりまで 待たせ、勝利・全滅は 静かに 下げて ゆずる
function auMeEnd() { const n = AU.after !== undefined ? AU.after : AU.bgmName; AU.after = undefined; AU.me = null; if (n && !AU.bgm) { AU.bgmName = ''; bgm(n, { in: 0.8 }); } }
function auMeStop(sec) { const m = AU.me; AU.me = null; if (!m) return; m.dead = true; if (m.src) { auRamp(m.g.gain, 0, sec); try { m.src.onended = null; m.src.stop(auNow() + sec + 0.05); } catch (e) { } } auNote('meStop', m.name, sec); }
function me(name) {
  if (!AU.unlocked || OPT.bgm <= 0 || !AU.ctx) return Promise.resolve();
  if (AU.me) { const a = AU.after; auMeStop(0.1); AU.after = a; }
  if (AU.bgm) { auStop(AU.bgm, 0.15); AU.bgm = null; }
  const m = AU.me = { name, hold: !!AU_HOLD[name] };
  return new Promise(res => {
    setTimeout(res, 400);   // 呼び出し側は待たせない
    auLoad('me/' + name).then(b => {
      if (m.dead || AU.me !== m) return; const c = AU.ctx; m.src = c.createBufferSource(); m.src.buffer = b; m.g = c.createGain(); m.g.gain.value = auDb('me/' + name); m.src.connect(m.g); m.g.connect(AU.gMe);
      m.src.onended = () => { auNote('meEnd', name); if (AU.me === m) auMeEnd(); res(); }; m.src.start(); auNote('me', name, +b.duration.toFixed(2));
    }).catch(() => { if (AU.me === m) auMeEnd(); });
  });
}

// ---------- 子守唄(王家の 主題) ----------
  const N = { D4: 62, E4: 64, Fs4: 66, G4: 67, A4: 69, B4: 71, C5: 72, D5: 74, E5: 76, Fs5: 78, G5: 79 }, hz = n => 440 * Math.pow(2, (n - 69) / 12);
  const VA = [['G4', 2], ['B4', 1], ['D5', 3], ['E5', 2], ['D5', 1], ['B4', 3], ['C5', 1], ['B4', 1], ['A4', 1], ['B4', 2], ['G4', 1], ['A4', 2], ['D4', 1], ['G4', 3]];
  const VV = [['D5', 2], ['G5', 1], ['Fs5', 2], ['D5', 1], ['E5', 2], ['C5', 1], ['D5', 3], ['C5', 1], ['D5', 1], ['E5', 1], ['D5', 2], ['B4', 1], ['A4', 1], ['B4', 1], ['A4', 1], ['G4', 3]];
  const CA = [[55, 59, 62], [54, 59, 62], [48, 55, 64], [55, 59, 62], [57, 60, 64], [52, 59, 67], [50, 57, 60], [55, 59, 62]];
  const CB = [[55, 59, 62], [50, 57, 66], [48, 55, 64], [47, 55, 62], [57, 60, 64], [55, 59, 62], [50, 57, 60], [55, 59, 62]];
  const BPM = { box: 69, far: 66, hum: 72, humlow: 72, voice: 63, full: 66 }, LYBUF = {};
  // 「ぜんぶ」は 4小節ずつ 4つに 分けて 順に 作り、できた ところから つないで 鳴らす(LYK:全体の 大きさを そろえる 倍率。通しで 作った ときの 実測)
  const LYK = 0.7406, HALF = { A: [VA.slice(0, 6), VA.slice(6)], B: [VV.slice(0, 7), VV.slice(7)] }, BELLS = {};
  // オルゴールの 一音は 一度だけ 計算して 使い回す
  function bellBuf(c, n, sr) { const k = n + '@' + sr; if (BELLS[k]) return BELLS[k]; const f = hz(n), len = Math.ceil(sr * 3.4), b = c.createBuffer(1, len, sr), d = b.getChannelData(0); for (const [m, v, dec, a] of [[1, 1, 0.62, 0.003], [2, 0.38, 0.3, 0.002], [5.4, 0.16, 0.06, 0.001]]) { if (f * m > sr / 2) continue; const w = 2 * Math.PI * f * m / sr, L = Math.min(len, Math.ceil(sr * dec * 6)), q = Math.exp(-1 / (dec * sr)), na = a * sr; let e = 1; for (let i = 0; i < L; i++) { let g; if (i < na) g = i / na; else { g = e; e *= q; } d[i] += Math.sin(w * i) * v * g; } } return (BELLS[k] = b); }
  let LYIR = null;
  function lyRender(mode, part) {
    const key = part == null ? mode : mode + part; if (LYBUF[key]) return LYBUF[key];
    const beat = 60 / BPM[mode], two = mode === 'full', bars = part != null ? 4 : two ? 16 : 8, len = bars * 3 * beat, sr = 32000;
    const C = window.OfflineAudioContext || window.webkitOfflineAudioContext, c = new C(2, Math.ceil((len + 4) * sr), sr);
    const out = c.createGain(); out.connect(c.destination);
    const wet = c.createGain(), cv = c.createConvolver(), ir = LYIR || c.createBuffer(2, sr * 2.6, sr), R = srand(77);
    if (!LYIR) for (let ch = 0; ch < 2; ch++) { const d = ir.getChannelData(ch); let l = 0; for (let i = 0; i < d.length; i++) { l += ((R() * 2 - 1) - l) * 0.35; d[i] = l * Math.pow(1 - i / d.length, 2.6); } }
    LYIR = ir; cv.buffer = ir; wet.connect(cv); cv.connect(out); wet.gain.value = mode === 'far' ? 0.5 : mode === 'hum' || mode === 'humlow' ? 0.1 : 0.32;
    const bus = c.createGain(); bus.connect(wet); if (mode !== 'far') bus.connect(out); else { const f = c.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = 1500; bus.connect(f); f.connect(out); }
    const tone = (type, f, t, d, v, a, to, det) => { const o = c.createOscillator(), g = c.createGain(); o.type = type; o.frequency.value = f; o.detune.value = det || 0; g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(v, t + a); if (d.dec) g.gain.setTargetAtTime(0, t + a, d.dec); else { g.gain.setValueAtTime(v, Math.max(t + a, t + d.len - d.rel)); g.gain.linearRampToValueAtTime(0, t + d.len); } o.connect(g); g.connect(to); o.start(t); o.stop(t + (d.dec ? d.dec * 6 : d.len) + 0.02); return o; };
    const bell = (n, t, v) => { const b = c.createBufferSource(), g = c.createGain(); b.buffer = bellBuf(c, n, sr); g.gain.value = v; b.connect(g); g.connect(bus); b.start(t); };
    // 歌声:倍音の 多い 音を「う・あ」の 口の 形に しぼる
    let vox = null; const mk = () => { const inn = c.createGain(), low = mode === 'humlow', hum = low || mode === 'hum'; const F = hum ? [[330, 1, 3], [900, 0.12, 5]] : [[520, 1, 3.2], [1050, 0.42, 6], [2600, 0.07, 7]]; for (const [f, v, q] of F) { const b = c.createBiquadFilter(), g = c.createGain(); b.type = 'bandpass'; b.frequency.value = low ? f * 0.8 : f; b.Q.value = q * 0.5; g.gain.value = v; inn.connect(b); b.connect(g); g.connect(bus); } return inn; };
    const sing = (seq, t0, tr, v) => { vox = vox || mk(); let t = t0; seq.forEach(([k, b]) => { const f = hz(N[k] + tr), d = b * beat; for (const det of [-5, 4]) { const o = tone('sawtooth', f, t, { len: d + 0.09, rel: 0.17 }, v, 0.11, vox, det); const l = c.createOscillator(), lg = c.createGain(); l.frequency.value = 5.1; lg.gain.setValueAtTime(0, t); lg.gain.linearRampToValueAtTime(13, t + Math.min(d, 0.75)); l.connect(lg); lg.connect(o.detune); l.start(t); l.stop(t + d + 0.12); } t += d; }); };
    const box = (seq, t0, tr, v) => { let t = t0; seq.forEach(([k, b]) => { bell(N[k] + tr, t, v); t += b * beat; }); };
    const arp = (ch, t0, v) => ch.forEach((q, i) => q.forEach((n, j) => bell(n + 12, t0 + (i * 3 + j) * beat, v)));
    const pad = (ch, t0, v, cut) => { const f = c.createBiquadFilter(); f.type = 'lowpass'; f.frequency.value = cut; f.connect(bus); ch.forEach((q, i) => { const t = t0 + i * 3 * beat; q.forEach((n, j) => { for (const det of [-7, 6]) tone('sawtooth', hz(n), t, { len: 3 * beat + 0.5, rel: 0.6 }, v * (j ? 0.8 : 1), 0.45, f, det); }); tone('sine', hz(q[0] - 12), t, { len: 3 * beat, rel: 0.4 }, v * 3, 0.08, bus); }); };
    const T = 0.02;
    if (mode === 'box' || mode === 'far') { box(VA, T, 12, 0.3); arp(CA, T, 0.07); }
    else if (mode === 'hum') sing(VA, T, -12, 0.3); else if (mode === 'humlow') sing(VA, T, -24, 0.34);
    else if (mode === 'voice') { sing(VA, T, 0, 0.3); pad(CA, T, 0.012, 600); }
    else if (part != null) { const h = part % 2, V = HALF[part < 2 ? 'A' : 'B'][h], C = (part < 2 ? CA : CB).slice(h * 4, h * 4 + 4); if (part < 2) { sing(V, T, 0, 0.26); box(V, T, 12, 0.09); arp(C, T, 0.05); pad(C, T, 0.018, 900); } else { sing(V, T, 0, 0.3); sing(V, T, -12, 0.12); box(V, T, 12, 0.12); arp(C, T, 0.06); pad(C, T, 0.03, 1500); } }
    else { const B = 24 * beat; sing(VA, T, 0, 0.26); box(VA, T, 12, 0.09); arp(CA, T, 0.05); pad(CA, T, 0.018, 900); sing(VV, T + B, 0, 0.3); sing(VV.map(([k, b]) => [k, b]), T + B, -12, 0.12); box(VV, T + B, 12, 0.12); arp(CB, T + B, 0.06); pad(CB, T + B, 0.03, 1500); }
    const p = new Promise((res, rej) => { c.oncomplete = e => res(e.renderedBuffer); const q = c.startRendering(); if (q && q.catch) q.catch(rej); });
    if (part != null) return LYBUF[key] = p.then(b => { for (let ch = 0; ch < 2; ch++) { const d = b.getChannelData(ch); for (let i = 0; i < d.length; i++) d[i] *= LYK; } b._len = len; return b; });
    return LYBUF[mode] = p.then(b => { // 大きさを そろえる(曲と 同じくらいの 強さ、山は 0.8 まで)
      let s = 0, pk = 0; const n = Math.floor(len * sr); for (let ch = 0; ch < 2; ch++) { const d = b.getChannelData(ch); for (let i = 0; i < d.length; i++) { const a = Math.abs(d[i]); if (a > pk) pk = a; if (i < n) s += d[i] * d[i]; } }
      const rms = Math.sqrt(s / n / 2) || 1, k = lyRender._k = Math.min(0.8 / (pk || 1), Math.pow(10, ({ far: -30, box: -23, hum: -25, humlow: -25, voice: -21, full: -19 })[mode] / 20) / rms);
      for (let ch = 0; ch < 2; ch++) { const d = b.getChannelData(ch); for (let i = 0; i < d.length; i++) d[i] *= k; } b._len = len; return b;
    });
  }
  const auRampUp = (p, t) => { p.setValueAtTime(0, t); p.linearRampToValueAtTime(1, t + 0.35); };
  function lullaby(mode, o) {
    o = o || {}; if (!AU.unlocked || !AU.ctx || AU.ly) return AU.ly; const back = o.back !== false ? (AU.me && AU.me.hold ? null : AU.bgmName) : null;
    if (!(AU.me && AU.me.hold)) bgm(null, { out: 1.1 });
    const g = AU.ctx.createGain(); g.gain.value = 1; g.connect(AU.gBgm); const src = []; let dead = false, tm = 0;
    const me = AU.ly = { mode, back, stop(sec) { if (dead) return; dead = true; clearTimeout(tm); auRamp(g.gain, 0, sec); src.forEach(s => { try { s.stop(auNow() + sec + 0.05); } catch (e) { } }); auNote('ly-stop', mode); } };
    if (mode === 'full') { // できた 節から 順に つないで 鳴らす
      const reps = o.reps || 1, p0 = Math.round((o.from || 0) * 4), L = 12 * 60 / BPM.full, total = reps * 4 - p0; let t0 = 0, thin = null;
      const begin = () => { t0 = auNow() + (o.wait != null ? o.wait : 0.7); me.half = t0 + (2 - p0) * L; if (p0) auRampUp(g.gain, t0); auNote('ly', mode, reps, o.from || 0); tm = setTimeout(() => { if (AU.ly !== me) return; AU.ly = null; dead = true; if (me.back && !AU.bgmName) bgm(me.back, { in: 2 }); }, (t0 - auNow() + total * L + 1.5) * 1000); };
      // 1.2秒 待っても 節が できない ときは、オルゴールだけの 薄い 版で 先に 始め、できしだい 重ねかえる
      const lean = setTimeout(() => { if (dead || t0) return; begin(); thin = AU.ctx.createGain(); thin.gain.value = 1; thin.connect(g); const beat = 60 / BPM.full; let t = t0; auNote('ly-thin');
        for (let q = p0; q < p0 + 2 && q < 4; q++) HALF[q < 2 ? 'A' : 'B'][q % 2].forEach(([k, b]) => { const x = AU.ctx.createBufferSource(), y = AU.ctx.createGain(); x.buffer = bellBuf(AU.ctx, N[k] + 12, AU.ctx.sampleRate); y.gain.value = 0.2; x.connect(y); y.connect(thin); x.start(t); src.push(x); t += b * beat; }); }, 1200);
      const step = i => lyRender('full', (p0 + i) % 4).then(b => {
        clearTimeout(lean); if (dead) return; if (!t0) begin(); if (thin) { auRamp(thin.gain, 0, 0.5); thin = null; }
        const s = AU.ctx.createBufferSource(), at = t0 + i * L, late = Math.max(0, auNow() + 0.03 - at); s.buffer = b; const q = AU.ctx.createGain(); s.connect(q); q.connect(g); if (late) { q.gain.setValueAtTime(0, at + late); q.gain.linearRampToValueAtTime(1, at + late + 0.4); auNote('ly-late', i, late); } s.start(at + late, late); src.push(s);
        if (i + 1 < total) return step(i + 1);
      });
      step(0).catch(e => { warn('ly', e); if (AU.ly === me) { AU.ly = null; if (back) bgm(back); } }); return me;
    }
    lyRender(mode).then(b => {
      if (dead) return; const f = o.from ? b._len * o.from : 0, reps = o.reps || 1, t0 = auNow() + (o.wait != null ? o.wait : 0.7);
      for (let i = 0; i < reps; i++) { const s = AU.ctx.createBufferSource(); s.buffer = b; s.connect(g); s.start(t0 + (i ? i * b._len - f : 0), i ? 0 : f); src.push(s); }
      me.half = t0 + b._len / 2 - f; if (f) auRampUp(g.gain, t0); auNote('ly', mode, reps, f); tm = setTimeout(() => { if (AU.ly !== me) return; AU.ly = null; dead = true; if (me.back && !AU.bgmName) bgm(me.back, { in: 2 }); }, (t0 - auNow() + reps * b._len - f + 1.5) * 1000);
    }).catch(e => { warn('ly', e); if (AU.ly === me) { AU.ly = null; if (back) bgm(back); } });
    return me;
  }

  let warmQ = Promise.resolve();
  window.DRAU = {
    AU, OPT, SE, seAdd, sePlay, bgm, bgs, me, lullaby, lyRender, auLoad, auPosOf,
    vol(b, s) { if (OPT.bgm === b && OPT.bgs === s) return; OPT.bgm = b; OPT.bgs = s; bgmVol(); },
    tone(t, sec) { WT = { k: auKey(AU.unlocked ? AU.bgmName : AU.pending), t }; if (AU.unlocked && !(AU.me && AU.me.hold)) bgmTone(t, sec); },
    bgmTone, reset() { WT = {}; },
    lyStop(sec) { if (AU.ly) { AU.ly.stop(sec); AU.ly = null; } },
    // 二番の 言葉が 出たら、曲も 二番へ
    lyVerse2() { const l = AU.ly, bk = l && l.back; if (l && l.mode === 'full' && l.half && auNow() < l.half - 1) { l.stop(0.5); AU.ly = null; lullaby('full', { from: 0.5, wait: 0.1, back: false }); if (AU.ly) AU.ly.back = bk; } },
    warm(list) { if (!AU.unlocked || !list) return; list.split(',').forEach(k => { const m = k.replace(/\d$/, ''), p = /\d$/.test(k) ? +k.slice(-1) : undefined; warmQ = warmQ.then(() => LYBUF[k] ? 0 : new Promise(q => setTimeout(q, 900)).then(() => lyRender(m, p))).catch(() => { }); }); },
    state() { return [auKey(AU.bgmName), auKey(AU.bgsName), AU.me ? AU.me.name + (AU.me.hold ? '!' : '') : '', AU.ly ? AU.ly.mode : '', AU.unlocked ? 1 : 0, AU.tone.rate, AU.tone.cut].join('|'); }
  };
},
DrAudio_Vol: function (b, s) { if (window.DRAU) window.DRAU.vol(b, s); },
DrAudio_Bgm: function (n, fin, fout, head) { if (!window.DRAU) return; var o = {}; if (fin >= 0) o.in = fin; if (fout >= 0) o.out = fout; if (head) o.head = true; window.DRAU.reset(); window.DRAU.bgm(UTF8ToString(n) || null, o); },
DrAudio_Tone: function (rate, cut, duck, sec) { if (window.DRAU) window.DRAU.tone({ rate: Math.round(rate * 1000) / 1000, cut: cut, duck: Math.round(duck * 100) / 100 }, sec); },
DrAudio_Bgs: function (n) { if (window.DRAU) window.DRAU.bgs(UTF8ToString(n) || null); },
DrAudio_SeAdd: function (k, p, len) { if (window.DRAU) window.DRAU.seAdd(UTF8ToString(k), HEAPU8.slice(p, p + len).buffer); },
DrAudio_SePlay: function (k, gain, rate) { if (window.DRAU) window.DRAU.sePlay(UTF8ToString(k), gain, rate); },
DrAudio_Me: function (n) { if (window.DRAU) window.DRAU.me(UTF8ToString(n)); },
DrAudio_Ly: function (mode, reps, back, wait, from) { if (!window.DRAU) return; var o = { reps: reps || 1 }; if (from > 0) o.from = from; if (!back) o.back = false; if (wait >= 0) o.wait = wait; window.DRAU.lullaby(UTF8ToString(mode), o); },
DrAudio_LyStop: function (sec) { if (window.DRAU) window.DRAU.lyStop(sec); },
DrAudio_LyVerse2: function () { if (window.DRAU) window.DRAU.lyVerse2(); },
DrAudio_Warm: function (l) { if (window.DRAU) window.DRAU.warm(UTF8ToString(l)); },
DrAudio_State: function () { var s = window.DRAU ? window.DRAU.state() : '', n = lengthBytesUTF8(s) + 1, p = _malloc(n); stringToUTF8(s, p, n); return p; }
});
