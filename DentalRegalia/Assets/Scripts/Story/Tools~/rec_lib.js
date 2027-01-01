// TK の物語の出来事を「実行して記録する」(say/narrate/選択/加入/段階/旗 などの操作列)。TK は書き換えない(ページ内で関数を差し替えるだけ)。
'use strict';
const { chromium } = require('playwright');
const TK_URL = process.env.TK_URL || 'http://127.0.0.1:8791/index.html';

async function boot() { await lock(); try { return await boot0(); } finally { await unlock(); } }
async function boot0() {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1000, height: 760 } });
  const errs = [];
  p.on('pageerror', e => errs.push(String(e.stack || e)));
  p.on('console', m => { if (m.type() === 'error' && !/404|Failed to load|読めず/.test(m.text())) errs.push('console: ' + m.text()); });
  await patchTk(p);
  await p.goto(TK_URL);
  await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 });
  await p.evaluate(() => MV.ready);
  await p.waitForTimeout(800); await p.keyboard.press('Shift');
  await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 }); await p.waitForTimeout(300);
  await p.evaluate(n => { window.__FAST = n; }, +process.env.FAST || 0); await p.evaluate(installRecorder);
  return { b, p, errs };
}

// 配る 途中の 本文だけを 書きかえる(TK の ファイルは 変えない)。上に かさなった 層(文の 差しかえ・BEAT・挿絵・音)を そのまま 働かせる ため、
// 表示の いちばん 底(core.js の msgPage)と、操作を 返す ROAM・子守歌・自動カメラ だけを 記録の 側へ つなぐ
async function patchTk(p) {
  const sub = async (url, list) => p.route(url, async (route) => {
    const r = await route.fetch(); let t = await r.text();
    for (const [a, b] of list) { if (t.split(a).length !== 2) throw new Error('patch: ' + a + ' が ' + (t.split(a).length - 1) + ' か所'); t = t.replace(a, () => b); }
    await route.fulfill({ response: r, body: t });
  });
  await sub('**/js/core.js*', [['function msgPage(text, o) {', 'function msgPage(text, o) { if (window.__SREC && __SREC.page) return __SREC.page(text, o); return msgPage__0(text, o); }\nfunction msgPage__0(text, o) {']]);
  await sub('**/js/nakama.js*', (process.env.TKFIX ? require('./fix_patch').list : []).concat([
    ['async function ROAM(o) {', 'async function ROAM(o) { if (window.__SREC && __SREC.ops) return __SREC.roam(o, { spotAt, freeAt });'],
    ["if (!CAMX.script && SCENE === 'map' && BUSY && OPT.cam !== false) {", "if (!window.__SREC && !CAMX.script && SCENE === 'map' && BUSY && OPT.cam !== false) {"],
    ["if (!o || !o.name || CAMX.script || SCENE !== 'map' || !BUSY || OPT.cam === false || o.name === heroName()) return;", "if (window.__SREC || !o || !o.name || CAMX.script || SCENE !== 'map' || !BUSY || OPT.cam === false || o.name === heroName()) return;"],
    ['function lullaby(mode, o) {', 'function lullaby(mode, o) { if (window.__SREC) return __SREC.lullaby(mode, o);']
  ]));
}

// ---- ページ内で動く ----
function installRecorder() {
  const R = window.__SREC = { ops: null, answers: [], ai: 0, depth: 0, choices: [] };
  // 仲間の 顔ぶれの 変化(S.party を 直接 書きかえる 場面:幼いころの 序章 など)。R.trackParty の ときだけ
  R.partyCheck = function () { if (!R.ops || !R.trackParty) return; try { const ids = S.party.slice(), j = ids.join(','); if (j !== R.lastParty) { R.lastParty = j; R.ops.push({ op: 'party', ids, lv: ids.map(id => S.mem[id] ? S.mem[id].lv : null) }); } } catch (e) { } };
  const push = (o) => { R.partyCheck(); if (R.ops && R.depth === 0 && R.sync) R.sync(); if (R.ops && R.depth === 0) { R.ops.push(o); if (R.ops.length > 3000) throw new Error('too many ops: ' + JSON.stringify(R.ops.slice(-6))); } };
  const deep = (f) => function () { R.depth++; try { return f.apply(this, arguments); } finally { R.depth--; } };
  // ---- 仮の 時計(待ちは 一瞬で 進むが、時刻は TK の とおりに 進める)。どの 操作にも t = 台本の 始めからの ms(文を 読む 時間は 含まない)----
  const VT = R.VT = { now: 0, q: [], seq: 0 };
  const st0 = R.st0 = window.setTimeout.bind(window), ct0 = window.clearTimeout.bind(window), raf0 = window.requestAnimationFrame.bind(window);
  const drain = () => {
    if (!VT.q.length) return;
    let bi = 0; for (let i = 1; i < VT.q.length; i++) { const a = VT.q[i], b = VT.q[bi]; if (a.t < b.t || (a.t === b.t && a.id < b.id)) bi = i; }
    const it = VT.q.splice(bi, 1)[0];
    if (R.sync) try { R.sync(); } catch (e) { }
    if (it.t > VT.now) VT.now = it.t;
    it.f.apply(window, it.a);
  };
  // 速く 流す(FAST):仮の 時計の 待ちは MessageChannel で すぐ 進める(本物の setTimeout は 1回 4ms 以上 かかる)。画面の 描画は 記録に 使わないので 間引く
  const FAST = R.FAST = window.__FAST || 0, mc = new MessageChannel(); mc.port1.onmessage = drain; const kick = FAST ? () => mc.port2.postMessage(0) : () => st0(drain, 0);
  window.setTimeout = (f, ms, ...a) => { if (typeof f !== 'function') return 0; const id = ++VT.seq; VT.q.push({ t: VT.now + Math.max(0, +ms || 0), id, f, a }); kick(); return id; };
  if (FAST > 1) { const rm = renderMap; renderMap = window.renderMap = function () { if (R.ops && R.ops.length && ++R.rmN % 20) return; return rm.apply(this, arguments); }; R.rmN = 0; }
  window.clearTimeout = (id) => { const i = VT.q.findIndex(x => x.id === id); if (i >= 0) VT.q.splice(i, 1); };
  performance.now = () => VT.now;
  // 画面の 毎こまの 描画(main.js loop)は 本物の rAF。台本の 中の tween(rAF で 回す)は 仮の 時計で 16ms ごと
  window.requestAnimationFrame = (cb) => (cb === window.loop || cb.name === 'loop') ? raf0(cb) : window.setTimeout(() => cb(VT.now), 16);
  // 文を 読む 間(TK では その間も tween などが 進む)。仮に READ ms。World は 文の 後で 時計を t + READ に 合わせる
  R.READ = 3000;
  R.read = () => (R.ops ? new Promise(r => window.setTimeout(r, R.READ)) : Promise.resolve());
  R.newOps = () => { const a = []; a.push = function (...xs) { for (const x of xs) if (x && typeof x === 'object' && x.at == null) x.at = Math.round(VT.now - R.t0); return Array.prototype.push.apply(this, xs); }; return a; };

  // ---- 舞台の 人物(EVS に 足された temp の 物すべて:actor()・put(kin())・空白の 間の 王妃 など)----
  //   {op:'actor', a, spr, x, y, dir, rx, ry, how, m, near?, alpha?}  how: near / script / fixed / pass / put
  //   {op:'move', a, d, ms}(a = 'hero' は 主人公){op:'place', a, x, y}(歩かずに 位置が 変わった){op:'face', a, dir}{op:'exit', a}
  //   {op:'emote', a, m}{op:'alpha', a, v}{op:'spr', a, spr}{op:'heroAt'}{op:'heroHide'}{op:'fol', list}
  //   {op:'evSpr', x, y, spr}(地図の 出来事の 絵が 変わった){op:'stage', id, x, y, dir}(setMap を 通らず 地図が 変わった:空白の 間)
  //   {op:'cam', k: w|z|lb|tint, v, ms, focus?}{op:'camTint', c}{op:'camScript', v}
  R.act = null;
  R.lastNear = null;
  R.idOf = (e) => e === PL ? 'hero' : (e && R.act && R.act.byE.get(e)) || null;
  const VOL = new Set(['t0', 'dy', 'openT']);
  const sprKey = (s) => { if (!s) return 'null'; const o = {}; for (const k of Object.keys(s).sort()) if (!VOL.has(k)) o[k] = s[k]; return JSON.stringify(o); };
  // 地図の 出来事(temp で ない 物)。台本の 区切りごとに 消えた・動いた 物を 記録する(evs)。見えている 人の 一覧(see)は 試験の 突き合わせ用
  const NOTPERSON = new Set(['chest', 'barrier', 'glow', 'crown']);
  // 基準: 台本の 始めの 位置・向き と、地図の 元の マス(歩きまわる 人は e.home。Unity の 出来事の Home と 同じ)
  R.evBase = () => new Map(EVS.filter(e => e && !e.temp).map(e => [e, { x: e.x, y: e.y, dir: e.dir || 'down', hx: e.home ? e.home.x : e.x, hy: e.home ? e.home.y : e.y }]));
  const kindOf = (e) => e && e.spr ? e.spr.type + ':' + (e.spr.kind || e.spr.id || e.spr.k || e.spr.fam || '') : '';
  const evsOf = (A) => { const gone = [], moved = []; for (const [e, b] of A.evBase) { if (!EVS.includes(e) || e.gone) { gone.push([b.hx, b.hy, kindOf(e)]); continue; } if (e.x !== b.x || e.y !== b.y || (e.dir || 'down') !== b.dir) moved.push([b.hx, b.hy, e.x, e.y, e.dir || 'down']); } return { gone, moved }; };
  const seeOf = (A) => {
    const vis = (e) => e && e.spr && !e.gone && EVS.includes(e) && (!e.cond || e.cond()) && !NOTPERSON.has(e.spr.type);
    const a = A.list.filter(it => !it.gone && vis(it.e) && (it.e.alpha == null || it.e.alpha > 0)).map(it => it.id).sort();
    const ev = EVS.filter(e => !e.temp && vis(e) && !A.byE.has(e)).map(e => { const b = A.evBase.get(e); return [b ? b.hx : e.x, b ? b.hy : e.y, e.x, e.y, kindOf(e)]; }).sort((p, q) => p[0] - q[0] || p[1] - q[1]);
    const f = (FOL || []).map(x => x.id);
    return { m: CUR ? CUR.id : null, a, ev, f, hid: !!(PL && PL.hidden) };
  };
  const sprClean = (s) => s ? JSON.parse(sprKey(s)) : null;
  const camSnap = () => { try { const C = window.CAMX; if (!C) return null; const f = C.focus; return { w: [C.w.b, C.w.ms, C.w.t0, C.w.a], z: [C.z.b, C.z.ms, C.z.t0, C.z.a], lb: [C.lb.b, C.lb.ms, C.lb.t0, C.lb.a], tint: [C.tint.b, C.tint.ms, C.tint.t0, C.tint.a], c: C.tintC, s: !!C.script, f }; } catch (e) { return null; } };
  const focusOf = (f) => { if (!f) return null; if (f.e) { const id = R.idOf(f.e); return id ? { a: id } : { x: f.e.x, y: f.e.y }; } return { x: +(f.x / TS - 0.5).toFixed(2), y: +(f.y / TS - 0.5).toFixed(2) }; };
  R.track = function (e, how, extra) {
    const A = R.act; let id = A.byE.get(e);
    if (!id) { id = 'a' + (++A.n); A.byE.set(e, id); }
    const o = Object.assign({ op: 'actor', a: id, spr: sprClean(e.spr), x: e.x, y: e.y, dir: e.dir || 'down', rx: e.x - PL.x, ry: e.y - PL.y, how, m: CUR ? CUR.id : null }, extra || {});
    if (e.alpha != null && e.alpha !== 1) o.alpha = e.alpha;
    R.ops.push(o);
    const it = A.list.find(i => i.e === e);
    const st = { id, e, x: e.x, y: e.y, dir: e.dir, alpha: e.alpha == null ? 1 : e.alpha, spr: sprKey(e.spr), gone: false };
    if (it) Object.assign(it, st); else A.list.push(st);
    return id;
  };
  R.sync = function () {
    if (!R.ops || R.depth !== 0 || !R.act || !PL) return;
    const A = R.act;
    // 遊べる 回想(STORY2.RC):始めと 終わり、主人公の 見た目の 差しかえ
    { const C = window.STORY2 && STORY2.RC; if (C) { if (!!C.on !== !!A.rcOn) { A.rcOn = !!C.on; R.ops.push(C.on ? { op: 'recall', on: true, id: 'lux', lv: 40, items: { gum: 5, xgum: 3 } } : { op: 'recall', on: false }); } const h = C.on && C.spr ? sprKey(C.spr) : null; if (h !== (A.rcSpr || null)) { A.rcSpr = h; R.ops.push({ op: 'heroSpr', spr: h ? sprClean(C.spr) : null }); } } }
    if (CUR && CUR.id !== A.cur) { A.cur = CUR.id; A.tele = 1; R.ops.push({ op: 'stage', id: CUR.id, x: PL.x, y: PL.y, dir: PL.dir }); A.plX = PL.x; A.plY = PL.y; A.plDir = PL.dir; }
    if (PL.x !== A.plX || PL.y !== A.plY) { A.plX = PL.x; A.plY = PL.y; R.ops.push({ op: 'heroAt', x: PL.x, y: PL.y }); A.tele = 1; }
    if (!!PL.hidden !== A.plHid) { A.plHid = !!PL.hidden; R.ops.push({ op: 'heroHide', v: A.plHid }); }
    if (PL.dir !== A.plDir) { A.plDir = PL.dir; R.ops.push({ op: 'face', a: 'hero', dir: PL.dir }); }
    // 仲間(FOL)の 顔ぶれ・位置が 主人公の 歩き以外で 変わった
    try { const fj = JSON.stringify((FOL || []).map(f => [f.id, f.x, f.y, f.dir])); if (fj !== A.fol) { const moved = A.folHero !== A.plX + ',' + A.plY; A.fol = fj; A.folHero = A.plX + ',' + A.plY; const apart = A.tele && (FOL || []).some(f => f.x !== PL.x || f.y !== PL.y); if (apart || !moved || A.folIds !== (FOL || []).map(f => f.id).join(',')) R.ops.push({ op: 'fol', list: (FOL || []).map(f => ({ id: f.id, x: f.x, y: f.y, dir: f.dir })) }); A.folIds = (FOL || []).map(f => f.id).join(','); } } catch (e) { } A.tele = 0;   // 瞬間移動(heroAt・地図の 切りかえ)と 同時に 置き直した 並びは 歩きの 続きでは ない
    // 地図の 出来事が 作り直された(段階が 進んで EVS を 組み直す など): 古い 物が 3 つ以上 消え、新しい 物が 3 つ以上 増えた。
    // 新しい 物は 台本の 人物では なく 地図の 出来事なので、基準を 取り直す(Unity は 段階に 合わせて 出来事を 出し直す)
    if (A.evBase) {
      let gone = 0, fresh = 0;
      for (const e of A.evBase.keys()) if (!EVS.includes(e)) gone++;
      for (const e of EVS) if (e && e.spr && !e.temp && !A.evBase.has(e) && !A.start.has(e) && !NOTPERSON.has(e.spr.type)) fresh++;
      // 宝箱・魔法陣・結界は 台本が 消す ことが 無い。それらまで すべて 新しい 物に 替わったら 組み直し
      const NP = new Set(['chest', 'glow', 'barrier']), oldNp = [...A.evBase.keys()].filter(e => e.spr && NP.has(e.spr.type));
      const rebuilt = oldNp.length > 0 && oldNp.every(e => !EVS.includes(e));
      if (rebuilt || (gone >= 3 && fresh >= 3)) { A.evBase = R.evBase(); A.evSpr = new Map(); for (const e of EVS) if (e && e.spr && !e.temp) A.evSpr.set(e, sprKey(e.spr)); }
    }
    // 新しく 立った temp の 物(actor() は その場で 記録済み)
    for (const e of EVS) {
      // temp の 物、または 台本の 途中で 足された 出来事(基準に 無い)
      if (!e || !e.spr || e.gone || A.start.has(e)) continue;
      if (!e.temp && (!A.evBase || A.evBase.has(e) || NOTPERSON.has(e.spr.type))) continue;
      const it = A.list.find(i => i.e === e);
      if (!it || it.gone) R.track(e, it ? it.how || 'put' : 'put');
    }
    for (const it of A.list) {
      if (it.gone) continue;
      const e = it.e;
      if (e.gone || !EVS.includes(e)) { it.gone = true; R.ops.push({ op: 'exit', a: it.id }); continue; }
      if (e.x !== it.x || e.y !== it.y) { it.x = e.x; it.y = e.y; R.ops.push({ op: 'place', a: it.id, x: e.x, y: e.y }); }
      if (e.dir !== it.dir) { it.dir = e.dir; R.ops.push({ op: 'face', a: it.id, dir: e.dir }); }
      const al = e.alpha == null ? 1 : e.alpha; if (al !== it.alpha) { it.alpha = al; R.ops.push({ op: 'alpha', a: it.id, v: +al.toFixed(3) }); }
      const sk = sprKey(e.spr); if (sk !== it.spr) { it.spr = sk; R.ops.push({ op: 'spr', a: it.id, spr: sprClean(e.spr) }); }
    }
    // 地図の 出来事が 消えた・動いた(kinri_story.js sceneCapital: EVS = EVS.filter(e => !e.npc) で 町の 住人を 消す など)。setMap で 基準を 取り直す
    if (A.evBase) { const v = evsOf(A), k = JSON.stringify(v); if (k !== A.evKey) { A.evKey = k; R.ops.push({ op: 'evs', gone: v.gone, moved: v.moved }); } }
    // 見えている 人の 一覧(出来事・舞台の 人物・仲間)。変わった ときだけ
    if (A.evBase) { const v = seeOf(A), k = JSON.stringify(v); if (k !== A.seeKey) { A.seeKey = k; const o = Object.assign({ op: 'see' }, v); if (!A.seeFirst) { A.seeFirst = true; o.x = PL.x; o.y = PL.y; o.dir = PL.dir; o.step = S.step; o.pt = (S.party || []).slice(); o.fl = Object.keys(S.flags).filter(k => S.flags[k]).sort(); } R.ops.push(o); } }
    // 地図の 出来事の 絵の 変化(碑が 光る など)
    for (const [e, k] of A.evSpr) { if (!EVS.includes(e)) continue; const sk = sprKey(e.spr); if (sk !== k) { A.evSpr.set(e, sk); R.ops.push({ op: 'evSpr', x: e.x, y: e.y, spr: sprClean(e.spr) }); } }
    // カメラ(CAMX)
    const c = camSnap();
    if (c && A.cam) {
      if (c.s !== A.cam.s) R.ops.push({ op: 'camScript', v: c.s });
      if (c.c !== A.cam.c) R.ops.push({ op: 'camTint', c: c.c });
      for (const k of ['w', 'z', 'lb', 'tint']) { const moving = c[k][2] !== A.cam[k][2] && c[k][3] !== c[k][0]; if (c[k][0] === A.cam[k][0] && !moving && !(k === 'w' && c.f !== A.cam.f && c[k][0] > 0)) continue; const o = { op: 'cam', k, v: +(+c[k][0]).toFixed(3), ms: c[k][3] === c[k][0] && c[k][2] !== A.cam[k][2] ? 0 : Math.round(c[k][1]) }; if (k === 'w' && c[k][0] > 0) o.focus = focusOf(c.f); R.ops.push(o); }
    }
    if (c) A.cam = c;
  };
  {
    const nf0 = nearFree;
    nearFree = window.nearFree = function (minD, maxD, avoid) {
      const r = nf0.apply(this, arguments);
      R.lastNear = { x: r.x, y: r.y, min: minD, max: maxD, avoid: (avoid || []).map(a => R.idOf(a)).filter(Boolean) };
      return r;
    };
    const a0 = actor;
    actor = window.actor = function (spr, x, y, dir) {
      if (R.ops && R.depth === 0 && R.act) R.sync();
      const e = a0.apply(this, arguments);
      if (R.ops && R.depth === 0 && R.act) {
        const st = String(new Error().stack || '');
        let how = /runScript/.test(st) ? 'script' : /nearPass/.test(st) ? 'pass' : 'fixed', extra = null;
        if (R.lastNear && R.lastNear.x === x && R.lastNear.y === y) { extra = { near: { min: R.lastNear.min, max: R.lastNear.max, avoid: R.lastNear.avoid } }; how = 'near'; }
        R.lastNear = null;
        R.track(e, how, extra);
        const it = R.act.list.find(i => i.e === e); if (it) it.how = how;
      }
      return e;
    };
    const sm0 = startMove;
    startMove = window.startMove = function (o, dir, dur) {
      const id = R.ops && R.depth === 0 && R.act ? R.idOf(o) : null;
      if (id) { R.sync(); }
      const r = sm0.apply(this, arguments);
      if (id) {
        R.ops.push({ op: 'move', a: id, d: dir, ms: dur || 260 });
        const it = R.act.list.find(i => i.id === id); if (it) { it.dir = o.dir; it.x = o.x; it.y = o.y; }
        if (o === PL) { R.act.plDir = PL.dir; R.act.plX = PL.x; R.act.plY = PL.y; }
      }
      return r;
    };
    const em0 = emote;
    emote = window.emote = function (e, mark) {
      const id = R.ops && R.depth === 0 && R.act ? R.idOf(e) : null;
      if (id) { R.sync(); R.ops.push({ op: 'emote', a: id, m: mark }); }
      R.depth++; try { return em0.apply(this, arguments); } finally { R.depth--; }
    };
  }
  // 表示
  R.page = async function (text, o) {
    if (R.inject) { const L = R.inject; R.inject = null; for (const t of L) await msgPage(t, { dim: true }); }
    o = o || {};
    R.partyCheck(); if (R.sync) R.sync();
    if (R.ops) { R.ops.push(o.dim ? { op: 'narr', t: String(text) } : { op: 'say', t: (o.name ? o.name : '') + String(text) }); if (R.ops.length > 3000) throw new Error('too many ops: ' + JSON.stringify(R.ops.slice(-6))); }
    return R.read();
  };
  R.lullaby = function (mode, o) { o = o || {}; push({ op: 'lullaby', mode, reps: o.reps || 1, from: o.from || 0, wait: o.wait != null ? o.wait : 0.7, back: o.back !== false }); return null; };
  // 途中で 操作を 返す 所(ROAM)。調べる 物(spots)と 踏む 所(zones)の 中身を、入れ子の 操作列に する
  R.roam = async function (o, H) {
    if (R.sync) R.sync();
    const A = R.act, node = { op: 'roam', goal: o.goal || null, lock: o.lock || null, out: !!o.out, need: o.need == null ? (o.spots || []).length : o.need, spots: [], zones: [] };
    const quiet = (x, y) => { PL.x = x; PL.y = y; PL.mv = null; A.plX = x; A.plY = y; };
    const nest = async (f) => { const keep = R.ops, sub = R.newOps(); R.ops = sub; const n0 = R.ai; try { await f(); R.sync(); } finally { R.ops = keep; } if (R.ai !== n0) throw new Error('ROAM の 中に 選択が ある: ' + (o.goal || '')); return sub; };
    if (window.CAMX) { CAMX.script = false; CAMX.auto = false; CAMX.reset(400); CAMX.lb.to(0, 300); }
    R.sync();
    const taken = [], evs = [];
    for (const s of o.spots || []) {
      let p = s.x != null ? { x: s.x, y: s.y } : H.spotAt(s.min || 4, s.max || 11, taken, s.side); if (!p) throw new Error('ROAM: 置く 所が ない ' + s.name);
      taken.push(p);
      const e = { x: p.x, y: p.y, dir: s.dir || 'down', temp: true, npc: true, block: s.block !== false, spr: s.spr || { type: 'glow', col: s.col || '255,220,140' }, s2: 1 };
      A.start.add(e); EVS.push(e); evs.push([s, e]);   // start に 入れて、舞台の 人物(actor)として 二重に 数えない
    }
    const back = [PL.x, PL.y];
    for (const [s, e] of evs) {
      const n = { x: e.x, y: e.y, dir: e.dir, spr: sprClean(e.spr), name: s.name || null, mark: s.mark === undefined ? '!' : s.mark, block: e.block, count: s.count !== false, gone: !!s.gone, face: e.spr.type === 'person' };
      if (s.x == null) n.near = { min: s.min || 4, max: s.max || 11, side: s.side || null, dx: e.x - back[0], dy: e.y - back[1] };
      const q = H.freeAt(e.x, e.y); if (q) quiet(q.x, q.y); PL.dir = dirTo(e.x - PL.x, e.y - PL.y); A.plDir = PL.dir;
      const k0 = sprKey(e.spr); n.first = await nest(() => s.act(e, true)); if (sprKey(e.spr) !== k0) n.sprAfter = sprClean(e.spr);
      if (e.gone || s.gone) n.gone = true; else n.again = await nest(() => s.act(e, false));
      node.spots.push(n);
    }
    for (const z of o.zones || []) {
      let best = null; for (let y = Math.max(0, z.y0); y <= Math.min(CUR.h - 1, z.y1); y++) for (let x = Math.max(0, z.x0); x <= Math.min(CUR.w - 1, z.x1); x++) if (passable(x, y, PL)) { const d = Math.abs(x - PL.x) + Math.abs(y - PL.y); if (!best || d < best.d) best = { x, y, d }; }
      if (best) quiet(best.x, best.y); A.plDir = PL.dir;
      node.zones.push({ x0: z.x0, y0: z.y0, x1: z.x1, y1: z.y1, end: !!z.end, ops: z.act ? await nest(() => z.act()) : [] });
    }
    for (const [, e] of evs) if (!o.keep) e.gone = true;
    node.at0 = back; node.map = CUR.id;
    R.ops.push(node);
    return { goal: o.goal, zones: o.zones || [], seen: node.need, need: node.need, out: !!o.out, left: true };
  };
  ask = window.ask = async function (text, choices, o) {
    o = o || {}; if (R.sync) R.sync();
    const pages = fmt(text).split('\f');
    for (let i = 0; i < pages.length - 1; i++) push({ op: 'say', t: pages[i] });
    const q = pages[pages.length - 1];
    if (R.menuQ && q === R.menuQ) {
      await R.read();
      const a = R.mi < R.menuPlan.length ? R.menuPlan[R.mi] : R.menuPlan[R.menuPlan.length - 1]; R.mi++;
      if (R.ops) R.ops.push({ op: 'menuPick', q, opts: choices.map(c => fmt(c)), pick: a });
      return a;
    }
    await R.read();
    let a = R.ai < R.answers.length ? R.answers[R.ai] : 0; R.ai++;
    if (R.ops) R.ops.push({ op: 'choice', q, opts: choices.map(c => fmt(c)), pick: a, cancel: o.cancel !== false, cancelIdx: o.cancelIdx != null ? o.cancelIdx : -1 });
    return a;
  };
  fadeTo = function (a, ms, col) { push({ op: 'fade', a, col: col || null, ms: ms == null ? null : ms }); FADE.a = a; return R.ops && ms ? new Promise(r => window.setTimeout(r, ms)) : Promise.resolve(); };
  // 一枚絵:名前(n)は 台本どおり、k は TK が その場で 選んだ 絵('s:…'・ancient・fire・view など)
  { const s0 = showPic, h0 = hidePic, C0 = () => { if (R.act) R.act.cam = camSnap(); };
    showPic = window.showPic = function (n) {
      if (!R.ops) return s0.apply(this, arguments);
      if (n === 'bg24' && S && S.flags && S.flags.clear && S.flags.broken && (S.step || 0) < 18 && CUR && CUR.kind !== 'town') { push({ op: 'pic', n, k: 'dawn' }); R.dawn = 1; return; }
      if (R.sync) R.sync(); VIS.picNow = null; R.depth++; try { s0.apply(this, arguments); } finally { R.depth--; }
      const d = document.getElementById('pic'), k = VIS.picNow, o = { op: 'pic', n, k: k || null };
      if (!k && !(d && d.classList.contains('on'))) { C0(); return; }          // TK が 出さない ことに した 絵
      if (k === 'view') { const f = CAMX.focus, t = VT.now, P = () => [+(f.x / TS - 0.5).toFixed(2), +(f.y / TS - 0.5).toFixed(2)]; o.pan = P(); VT.now = t + 5200; o.pan = o.pan.concat(P()); VT.now = t; }
      C0(); R.ops.push(o);
    };
    hidePic = window.hidePic = function () {
      if (!R.ops) return h0.apply(this, arguments);
      if (R.sync) R.sync(); R.dawn = 0; VIS.picNow = null; R.depth++; try { h0.apply(this, arguments); } finally { R.depth--; } C0(); push({ op: 'pic', n: null }); };
  }
  bgm = function (n) { push({ op: 'bgm', n: n || null }); };
  bgs = window.bgs = function (n) { push({ op: 'bgs', n: n || null }); };
  me = function (n) { push({ op: 'me', n }); };
  se = function (n) { if (n) push({ op: 'se', n: String(n) }); };
  flash = function (col, ms) { push({ op: 'flash', col: col || '#fff', ms: ms == null ? null : ms }); };
  shake = function (ms) { push({ op: 'shake', ms: ms == null ? null : ms }); };
  toast = function (t) { push({ op: 'toast', t: fmt(t) }); };
  getInfo = async function (title, text) { push({ op: 'say', t: fmt(text) }); await R.read(); };
  autoSave = function () { push({ op: 'save' }); };
  saveSlot = function () { };
  gameOver = async function () { push({ op: 'gameover' }); };
  // 戦闘はいつも勝ち
  battle = window.battle = async function (troop, o) {
    o = o || {};
    const en = (troop || []).map(e => { const d = e.def || e; const bi = GD.BOSSES.indexOf(d); return { name: e.name || d.name, boss: bi }; });
    if (document.body.classList.contains('scn')) hidePic();
    const al = window.STORY2 && STORY2.RC && STORY2.RC.on ? { alias: (STORY2.RC.alias || []).slice(), duel: !!STORY2.RC.duel, recall: true, stat: troop.map(e => ({ ml: (e.def || e).ml, hp: e.mhp, atk: e.atk, acts: (e.def || e).acts })) } : null;
    push({ op: 'battle', ...(al || {}), boss: !!o.boss, r: o.r != null ? o.r : null, bgm: o.bgm || null, enemies: en });
    return 'win';
  };
  // 場所
  const sm0 = setMap;
  setMap = window.setMap = function (id, x, y, dir) { push({ op: 'map', id, x, y, dir: dir || null }); R.depth++; if (R.act) R.act.evBase = null; /* 移る 途中は 新しい 地図の 出来事を 台本の 人物と 見なさない */ try { return sm0.apply(this, arguments); } finally { R.depth--; if (R.act && PL) { R.act.plX = PL.x; R.act.plY = PL.y; R.act.plDir = PL.dir; R.act.cur = CUR ? CUR.id : null; R.act.evBase = R.evBase(); R.act.evKey = JSON.stringify(evsOf(R.act)); R.act.evSpr = new Map(); for (const e of EVS) if (e && e.spr && !e.temp) R.act.evSpr.set(e, sprKey(e.spr)); const c = window.CAMX; if (c && R.act.cam) { R.act.cam = { w: [c.w.b, c.w.ms, c.w.t0, c.w.a], z: [c.z.b, c.z.ms, c.z.t0, c.z.a], lb: [c.lb.b, c.lb.ms, c.lb.t0, c.lb.a], tint: [c.tint.b, c.tint.ms, c.tint.t0, c.tint.a], c: c.tintC, s: !!c.script, f: c.focus }; } } } };
  transfer = window.transfer = async function (id, x, y, dir) { setMap(id, x, y, dir); };
  // 状態の変化
  const wrapG = (name, mk) => { const f0 = window[name]; window[name] = function () { const o = mk.apply(this, arguments); push(o); R.depth++; try { return f0.apply(this, arguments); } finally { R.depth--; } }; try { eval(name + ' = window["' + name + '"]'); } catch (e) { } };
  {
    const j0 = joinParty; joinParty = window.joinParty = function (id, lv) { const had = S.party.includes(id); R.depth++; let r; try { r = j0.apply(this, arguments); } finally { R.depth--; } if (!had && S.party.includes(id)) push({ op: 'join', id, lv: lv == null ? null : lv, gotLv: S.mem[id] && S.mem[id].lv }); return r; };
    const l0 = leaveParty; leaveParty = window.leaveParty = function (id) { const had = S.party.includes(id); R.depth++; try { return l0.apply(this, arguments); } finally { R.depth--; if (had) push({ op: 'leave', id }); } };
    const s0 = setStep; setStep = window.setStep = function (n) { push({ op: 'step', n }); return s0.apply(this, arguments); };
    const c0 = gainCrown; gainCrown = window.gainCrown = function (i) { push({ op: 'crown', i }); R.depth++; try { return c0.apply(this, arguments); } finally { R.depth--; } };
    const ai0 = addItem; addItem = window.addItem = function (id, n) { push({ op: 'item', id, n: n == null ? 1 : n }); R.depth++; try { return ai0.apply(this, arguments); } finally { R.depth--; } };
    const ae0 = addEquip; addEquip = window.addEquip = function (id, n) { push({ op: 'equip', id, n: n == null ? 1 : n }); R.depth++; try { return ae0.apply(this, arguments); } finally { R.depth--; } };
    const ak0 = addKey; addKey = window.addKey = function (k) { if (!S.keys.includes(k)) push({ op: 'key', k }); R.depth++; try { return ak0.apply(this, arguments); } finally { R.depth--; } };
    const h0 = healAll; healAll = window.healAll = function () { R.auHeal++; push({ op: 'heal' }); return h0.apply(this, arguments); };
  }
  // 仲間が いるか を 読んだ 物(has('iwao') など)を 控える。並びの 中身は 本物を そのまま 使う
  const PV = new WeakMap(); R.partyView = function (arr) {
    let v = PV.get(arr); if (v) return v;
    v = new Proxy(arr, { get(t, k) { if (k === 'includes' || k === 'indexOf') return function (id) { if (R.ops && typeof id === 'string') { const st = R.noStack ? '' : String(new Error().stack); if (!/draw|render|refresh|gather|partyCheck|\bsync\b/i.test(st.split('\n').slice(2, 7).join(' '))) R.reads.add('@' + id); } return t[k].apply(t, arguments); }; const x = t[k]; return typeof x === 'function' ? x.bind(t) : x; } });
    PV.set(arr, v); return v;
  };
  const OTHER = new Set(['kz', 'bond', 'qx', 'diff', 'ss', 'items', 'equips', 'gold', 'keys', 'towns', 'duns', 'chests', 'seenBoss', 'stat', 'aca', 'wk', 'tips']);
  R.wrapState = function () {
    if (S.__rec) return;
    const flags = S.flags;
    const fp = new Proxy(flags, {
      get(t, k) { if (R.ops && typeof k === 'string') R.reads.add(k); return t[k]; },
      set(t, k, v) { const old = t[k]; t[k] = v; if (!!old !== !!v || (typeof v === 'number' && old !== v)) push({ op: 'flag', k: String(k), v: v }); return true; },
      deleteProperty(t, k) { if (k in t) { delete t[k]; push({ op: 'flag', k: String(k), v: false }); } return true; }
    });
    const raw = S;
    const sp = new Proxy(raw, {
      get(t, k) { if (k === '__rec') return true; if (k === 'flags') return fp; if (k === 'party' && R.ops && Array.isArray(t.party)) return R.partyView(t.party); if (R.ops && typeof k === 'string' && OTHER.has(k)) { const st = String(new Error().stack).split('\n').slice(2, 6).join(' '); if (!/draw|render|refresh|gather/i.test(st)) { const m = /(\w+\.js):(\d+)/.exec(st); R.reads.add('#' + k + ' ' + (m ? m[1] + ':' + m[2] : '')); } } return t[k]; },
      set(t, k, v) {
        if (k === 'flags') { t.flags = v; return true; }
        const old = t[k];
        if (k === 'gold' && typeof v === 'number' && v !== old) push({ op: 'gold', d: v - (old || 0) });
        else if (k === 'keys' && Array.isArray(v)) { for (const x of (old || [])) if (!v.includes(x)) push({ op: 'unkey', k: x }); }
        else if (k === 'party' && Array.isArray(v) && !R.trackParty) push({ op: 'party', ids: v.slice() });
        t[k] = v; return true;
      }
    });
    S = sp;
  };
  R.unwrapState = function () { if (S && S.__rec) S = JSON.parse(JSON.stringify(S)); };
  // 状態と 場所(選択の 枝を たどり直す ときに 地図と 主人公の 位置も 戻す。人物の 記録の 地図・位置が 前の 枝の 終わりに ならないよう)
  R.snap = function () { return JSON.stringify({ S, at: CUR && PL ? { id: CUR.id, x: PL.x, y: PL.y, dir: PL.dir } : null }); };
  R.restore = function (j, stateOnly) {
    const o = JSON.parse(j); S = o.S; if (stateOnly) return;
    if (o.at && o.at.id && (!CUR || CUR.id !== o.at.id || PL.x !== o.at.x || PL.y !== o.at.y)) { const ops = R.ops; R.ops = null; try { setMap(o.at.id, o.at.x, o.at.y, o.at.dir); } finally { R.ops = ops; } }
    if (o.at && PL) { PL.dir = o.at.dir; PL.hidden = false; }
  };
  // 1回の 実行(answers の通りに選ぶ)
  R.run = async function (code, answers, menu) {
    R.answers = answers || []; R.ai = 0; R.mi = 0; R.menuQ = menu ? menu.q : null; R.menuPlan = menu ? menu.plan : []; R.ops = R.newOps(); R.t0 = R.VT.now; R.depth = 0;
    R.reads = new Set(); BUSY = 1; try { if (CUR && PL && S.party) { const ps = window.passable, d0 = PL.dir; window.passable = () => false; try { playerStep(d0 || 'down'); } finally { window.passable = ps; } PL.dir = d0; PL.mv = null; BUSY = 0; FOL = []; gatherFollowers(); } } catch (e) { console.log('gather', e); } BUSY = 1;   // 前の 枝で 並んだ 仲間(控えも)を 残さない
    if (window.CAMX) { CAMX.script = false; CAMX.auto = false; CAMX.hard(); CAMX.tintC = '#000'; } try { B2.hint = () => null; } catch (e) { }
    R.act = { n: 0, list: [], byE: new Map(), plDir: PL ? PL.dir : null, plX: PL ? PL.x : null, plY: PL ? PL.y : null, plHid: !!(PL && PL.hidden), start: new Set(EVS), evSpr: new Map(), cur: CUR ? CUR.id : null, cam: null };
    R.act.evBase = R.evBase(); R.act.evKey = JSON.stringify(evsOf(R.act)); R.act.seeKey = null; R.act.seeFirst = false;
    for (const e of EVS) if (e && e.spr && !e.temp) R.act.evSpr.set(e, JSON.stringify(Object.fromEntries(Object.keys(e.spr).sort().filter(k => !['t0', 'dy', 'openT'].includes(k)).map(k => [k, e.spr[k]]))));
    try { const C = window.CAMX; if (C) R.act.cam = { w: [C.w.b, C.w.ms, C.w.t0, C.w.a], z: [C.z.b, C.z.ms, C.z.t0, C.z.a], lb: [C.lb.b, C.lb.ms, C.lb.t0, C.lb.a], tint: [C.tint.b, C.tint.ms, C.tint.t0, C.tint.a], c: C.tintC, s: !!C.script, f: C.focus }; } catch (e) { }
    try { R.act.fol = JSON.stringify((FOL || []).map(f => [f.id, f.x, f.y, f.dir])); R.act.folIds = (FOL || []).map(f => f.id).join(','); R.act.folHero = PL.x + ',' + PL.y; } catch (e) { }
    R.lastNear = null;
    const AU0 = JSON.stringify(S); R.auHeal = 0;
    R.wrapState();
    try { R.lastParty = S.party.join(','); } catch (e) { }
    let err = null;
    try { await (0, eval)('(async()=>{' + code + '})()'); } catch (e) { err = String(e && e.stack || e); }
    // 待たずに 走らせた もの(並んで 歩く・tween・消えていく 影)を 仮の 時計で 最後まで 進める
    { const tEnd = R.VT.now + 8000; for (let i = 0; i < 4000 && R.VT.q.some(x => x.t <= tEnd); i++) await new Promise(r => R.st0(r, 0)); }
    R.partyCheck(); R.sync();
    R.act = null;
    const ops = R.ops; R.ops = null;
    R.unwrapState();
    const AU1 = JSON.stringify(S);
    BUSY = 0; return { au: [AU0, AU1, R.auHeal], ops, err, reads: [...R.reads] };
  };
}

// ---- 選択と 旗で 分かれる 台本を 1つに まとめる ----
// 選択は 1つずつ 外して 流し(ほかは 0 番)、元の 道との 差を とる。
//   選んだ すぐ あとの 差        → choice の branches
//   ずっと 後の 差(旗で 変わる 文)→ {op:'case', flag, of:{ 値: [操作列] }, ops:[それ以外]}
// 前の 台本で 決まる 旗(WATCH)は、その 台本が 読んだ ときだけ 値を かえて 流し直し、同じく case に する。
const WATCH = { s2_kr: [2, 3], s2_king: [2], s2_nox: [2], s2_lux: [2, 3], s2_first: [2] };
const SEE = new Set(['see', 'evs']);
const OPTF = new Set('ganzAns letter oath selene rinTaken vxBone vxLuxMet vxJoin kinCrow nkMem nkPick towerClear boss9 fall bondTut noxConfess ura_rest ura_iwao ura_intro ura_lilia ura_gaius ura_clear gzmRun gateCut s2_clinic s2_fuda s2_fudaOut s2_hide s2_otto s2_recall s2_king s2_nox s2_kr s2_lux s2_first evd_ev_f0_epilogue_picnic evd_ev_t0_candles evd_ev_t0_epilogue_song evd_ev_t3_scrap_iron'.split(' ').concat('puru pokkle ciel kohaku grin yata iwao lux'.split(' ').flatMap(x => ['nk_' + x, 'nkBack_' + x]))), VALF = { s2_fuda: 2, s2_lux: 1, s2_recall: 2, s2_clinic: 1, s2_kr: 2, s2_king: 2, s2_nox: 2 }, TXT2 = new Set(['say', 'narr', 'choice', 'battle', 'toast']);
const OPT = new Set(['puru', 'pokkle', 'ciel', 'kohaku', 'grin', 'yata', 'iwao', 'lux', 'vice']), SOFT = new Set(['see', 'evs', 'fol', 'face']);
const KEY = (o) => JSON.stringify(o, (k, v) => (k === 'at' || k === 'pick' || k === 'reads') ? undefined : v);
// 文の 差(LCS)。差の かたまり [a0,a1,b0,b1] の 列を 返す
function hunks(A, B) {
  const ka = A.map(o => SEE.has(o.op) ? 'see' : KEY(o)), kb = B.map(o => SEE.has(o.op) ? 'see' : KEY(o));
  let s = 0; while (s < ka.length && s < kb.length && ka[s] === kb[s]) s++;
  let ea = ka.length, eb = kb.length; while (ea > s && eb > s && ka[ea - 1] === kb[eb - 1]) { ea--; eb--; }
  const n = ea - s, m = eb - s, H = [];
  if (n * m > 9e6) throw new Error('長すぎる 差');
  const L = Array.from({ length: n + 1 }, () => new Uint16Array(m + 1));
  for (let i = n - 1; i >= 0; i--) for (let j = m - 1; j >= 0; j--) L[i][j] = ka[s + i] === kb[s + j] ? L[i + 1][j + 1] + 1 : Math.max(L[i + 1][j], L[i][j + 1]);
  let i = 0, j = 0, cur = null;
  const open = () => { if (!cur) { cur = [s + i, s + i, s + j, s + j]; H.push(cur); } };
  while (i < n || j < m) {
    if (i < n && j < m && ka[s + i] === kb[s + j]) { cur = null; i++; j++; continue; }
    open(); if (j >= m || (i < n && L[i + 1][j] >= L[i][j + 1])) { i++; cur[1] = s + i; } else { j++; cur[3] = s + j; }
  }
  // 文を はさまない ほど 近い かたまりは 1つに
  const TXT = new Set(['say', 'narr', 'choice']), out = [];
  for (const h of H) { const p = out[out.length - 1]; if (p && !A.slice(p[1], h[0]).some(o => TXT.has(o.op))) { p[1] = h[1]; p[3] = h[3]; } else out.push(h.slice()); }
  return out;
}
const flagsIn = (ops) => { const f = {}; for (const o of ops) if (o.op === 'flag') f[o.k] = o.v; return f; };
const diffFlag = (x, y) => { const a = flagsIn(x), b = flagsIn(y); for (const k of new Set(Object.keys(a).concat(Object.keys(b)))) if (a[k] !== b[k]) return [k, b[k] === undefined ? false : b[k]]; return null; };

// 共用の ブラウザの 鍵:台本 1本ごとに 取り、終わったら 放して 待っている 担当に 先に 譲る
const LOCKF = '/tmp/claude-0/s/961023552967/scratchpad/browser_story.lock'; let LK = null;
// 2組目(PAIR):別の 鍵。始める 前に 空き 3GB 以上・ほかの 担当の ブラウザ(drv.js)が 無い ことを 見る
const okPair = () => { const cp = require('child_process'), fs = require('fs'); const m = +/MemAvailable:\s+(\d+)/.exec(fs.readFileSync('/proc/meminfo', 'utf8'))[1] / 1024, f = +/MemFree:\s+(\d+)/.exec(fs.readFileSync('/proc/meminfo', 'utf8'))[1] / 1024; let o = ''; try { o = cp.execSync("pgrep -f 'node .*drv\\.js' || true").toString().trim(); } catch (e) { } return m > 4000 && !o.split('\n').some(p => { try { return p && /^node /.test(cp.execSync('ps -o args= -p ' + p).toString()); } catch (e) { return false; } }); };
async function lock() { if (LK || process.env.NOLOCK) return; if (process.env.PAIR) { while (!okPair()) await new Promise(r => setTimeout(r, 5000)); } const c = require('child_process').spawn('flock', [process.env.PAIR ? LOCKF + '2' : LOCKF, 'sh', '-c', 'echo ok; cat >/dev/null'], { stdio: ['pipe', 'pipe', 'ignore'] }); await new Promise(r => c.stdout.once('data', r)); LK = c; }
async function unlock() { if (!LK) return; const c = LK; LK = null; c.stdin.end(); await new Promise(r => c.once('exit', r)); await new Promise(r => setTimeout(r, 1500)); }
process.on('exit', () => { if (LK) LK.kill(); });
// 済んだ 台本は ファイルに 残し、止まっても 続きから(鍵 = 命令 + 前の 状態)
async function record(p, code, opts) {
  opts = opts || {}; const fs = require('fs'), dir = process.env.CACHE || 'cache'; fs.mkdirSync(dir, { recursive: true });
  const s0 = await p.evaluate(() => __SREC.snap()), o = JSON.parse(s0), k0 = Object.assign({}, o.S, { time: 0, saved: 0 });
  const h = require('crypto').createHash('sha1').update(JSON.stringify([code, opts.before || '', opts.menu || null, opts.keep === false, k0, o.at])).digest('hex').slice(0, 16), f = dir + '/' + h + '.json';
  if (fs.existsSync(f)) { const c = JSON.parse(fs.readFileSync(f, 'utf8')); await p.evaluate(j => __SREC.restore(j), c.after); return Object.assign(c.out, { runs: 0 }); }
  await lock(); let out; try { out = await record0(p, code, opts); } finally { await unlock(); }
  const after = await p.evaluate(() => __SREC.snap()); fs.writeFileSync(f + '.t', JSON.stringify({ code: String(code).slice(0, 160), out, after })); fs.renameSync(f + '.t', f); return out;
}
async function record0(p, code, opts) {
  const snap = await p.evaluate(() => __SREC.snap()); let runs = 0; const reads = new Set(), notes = [];
  let FIX = {}; const tries = new Map();
  const run = async (ans, flags) => {
    flags = Object.assign({}, FIX, flags || {}); const plain = JSON.stringify(flags) === JSON.stringify(FIX); if (!Object.keys(flags).length) flags = null;
    await p.evaluate((j) => __SREC.restore(j), snap);
    if (flags) await p.evaluate((f) => { for (const k in f) { if (k[0] !== '@') { S.flags[k] = f[k]; continue; }
      const id = k.slice(1); if (f[k] && !S.party.includes(id)) { const n = S.party.length; joinParty(id, Math.max(1, S.mem.hero.lv - 1)); if (S.party.length > n) { S.party = S.party.filter(x => x !== id).concat([id]); } } else if (!f[k]) { S.party = S.party.filter(x => x !== id); } } }, flags);
    if (opts.before) await p.evaluate(opts.before);
    
    const r = await p.evaluate(([c, a, m]) => __SREC.run(c, a, m), [code, ans, opts.menu || null]); runs++;
    require('fs').appendFileSync('audit.jsonl', JSON.stringify({ code: String(code).slice(0, 160), ans, flags: flags || null, au: r.au, ops: r.ops }) + '\n');
    if (r.err) throw new Error('record error in ' + code + ': ' + r.err);
    r.reads.forEach(k => reads.add(k)); if (plain) tries.set(JSON.stringify(ans), { ans, ops: r.ops, reads: new Set(r.reads) }); return r.ops;
  };
  const after = (ops, n) => { if (!n) return ops; let c = 0; for (let i = 0; i < ops.length; i++) if (ops[i].op === 'choice' && ++c === n) return ops.slice(i + 1); throw new Error('選択の 数が 合わない'); };
  const zeros = (n) => Array(n).fill(0);
  // raw: 生の 操作列。cases: 場所(raw の 番号)ごとの 旗の 差
  const addCase = (cases, h, flag, val, seg, why) => {
    let c = cases.find(c => c.a === h[0] && c.b === h[1] && c.flag === flag);
    if (!c) { const ov = cases.find(c => c.a < h[1] && h[0] < c.b && !(c.a === h[0] && c.b === h[1])); if (ov) notes.push(`重なる 差 ${flag} と ${ov.flag}(${why})`); c = { a: h[0], b: h[1], flag, of: {} }; cases.push(c); }
    c.of[String(val)] = seg;
  };
  const joins = (L) => { const o = new Set(); let rc = 0; for (const x of L) { if (x.op === 'recall') rc = x.on ? 1 : 0; else if (x.op === 'join' && !rc) o.add(x.id); } return o; };
  const SPLIT = new Set();
  async function expand(prefix, tail, upto) {
    const ex = tail.map(o => o), cases = [], cut = new Map(); let n = 0; let full = Infinity; const pos = [];
    tail.forEach((o, i) => { if (o.op === 'choice') pos.push([i, n++]); });
    for (const [i, idx] of pos.reverse()) {
      if (i >= upto) continue;
      const c = tail[i], base = tail.slice(i + 1), pre = prefix.concat(zeros(idx)), alts = [];
      for (let k = 1; k < c.opts.length; k++) { const t = after(await run(pre.concat([k])), pre.length + 1); alts.push({ k, t, H: hunks(base, t) }); }
      // すぐ あとの 差の 長さ(元の 道の 側)を そろえる
      let B = 0; const at0 = (o) => ['flag', 'see', 'evs', 'fol', 'face'].includes(o.op);
      for (const a of alts) { const h = a.H[0]; if (h && base.slice(0, h[0]).every(at0)) B = Math.max(B, h[1]); }
      for (let ch = true; ch;) { ch = false; for (const a of alts) for (const h of a.H) if (h[0] < B && h[1] > B) { B = h[1]; ch = true; } }
      const branches = [null];
      for (const a of alts) {
        let d = 0; const rest = []; for (const h of a.H) { if (h[0] < B || (h[0] === B && h[1] === B && B === 0 && h === a.H[0])) d = h[3] - h[1]; else rest.push(h); }
        const e = B + d, df = diffFlag(base.slice(0, B), a.t.slice(0, e));
        if (rest.length && !df) { notes.push(`旗の ない 後の 差:「${c.q.slice(0, 20)}」${a.k} → 枝を そのまま ` + JSON.stringify(rest.slice(0, 3).map(h => [base.slice(h[0], h[1]).slice(0, 4), a.t.slice(h[2], h[3]).slice(0, 4)])).slice(0, 700)); B = -1; break; }
        a.e = e; a.rest = rest; a.df = df;
      }
      if (full < i + 1 + B) B = -1;   // 中に まるごと 分けた 選択が ある
      if (SPLIT.has(JSON.stringify([FIX, pre]))) B = -1;   // 前の 選択と 後の 選択の 組で 変わる 所
      if (B < 0) { // まるごと 分ける
        branches[0] = null; for (const a of alts) branches.push(render(await expand(pre.concat([a.k]), a.t, 1e9))); cut.set(i, { len: base.length, branches }); full = i; continue;
      }
      for (const a of alts) {
        const x = await expand(pre.concat([a.k]), a.t, a.e); branches.push(render(x, 0, a.e));
        for (const h of a.rest) addCase(cases, [h[0] + i + 1, h[1] + i + 1], a.df[0], a.df[1], a.t.slice(h[2], h[3]), c.q.slice(0, 16));
      }
      cut.set(i, { len: B, branches });
    }
    return { tail: ex, cases, cut };
  }
  function render(x, from, to) {
    const out = []; const { tail, cases, cut } = x; from = from || 0; to = to == null ? tail.length : to;
    const body = (a, b) => { for (let i = a; i < b;) i = one(i, b, out); };
    const one = (i, lim, L, skip) => {
      const cs = cases.filter(c => c.a === i && c !== skip && !(skip && skip.has && skip.has(c)));
      if (cs.length) {
        // 同じ 所の 差(旗が 2つ以上 なら 入れ子)
        const c = cs[0], done = new Set(skip ? [...skip] : []); done.add(c); const in_ = [];
        if (c.b > c.a) { let j = i; let first = true; while (j < c.b) { j = one(j, c.b, in_, first ? done : done); first = false; } } 
        const node = { op: 'case', flag: c.flag, of: c.of, ops: in_ }; if (tail[i] && tail[i].at != null) node.at = tail[i].at; L.push(node);
        if (c.b > c.a) return c.b;
        // 足すだけの 差:続けて 元の 物を 出す
        return i < lim ? one(i, lim, L, done) : i;
      }
      const o = tail[i];
      if (o && o.op === 'choice' && cut.has(i)) {
        const { len, branches } = cut.get(i), b0 = []; for (let j = i + 1; j < i + 1 + len;) j = one(j, i + 1 + len, b0, skip);
        L.push({ op: 'choice', q: o.q, opts: o.opts, cancelIdx: o.cancelIdx, at: o.at, branches: [b0].concat(branches.slice(1)) }); return i + 1 + len;
      }
      if (o) L.push(o); return i + 1;
    };
    body(from, to);
    for (const c of cases) if (c.a === to && c.a === c.b && to === tail.length) out.push({ op: 'case', flag: c.flag, of: c.of, ops: [] });
    return out;
  }
  const st0 = await p.evaluate((j) => JSON.parse(j).S, snap), init = st0.flags;
  const tx = (L) => L.flatMap(o => o.op === 'roam' ? o.spots.flatMap(q => tx(q.first || []).concat(tx(q.again || []))).concat(o.zones.flatMap(z => tx(z.ops || []))) : TXT2.has(o.op) ? [o.op + '|' + (o.t || o.q || (o.enemies || []).map(e => e.name).join())] : []);
  // まとめた 木を 1つの 状態・答えで たどった ときの 文(Unity の StoryRunner と 同じ 選び方)
  const walk = (tree, ans, f) => {
    const s = { party: new Set(st0.party), f: Object.assign({}, init) }; let n = 0; const out = [];
    for (const k in f) { if (k[0] === '@') f[k] ? s.party.add(k.slice(1)) : s.party.delete(k.slice(1)); else s.f[k] = f[k]; }
    const go = (L) => { for (const o of L || []) {
      if (o.op === 'case') { const v = o.flag[0] === '@' ? String(s.party.has(o.flag.slice(1))) : s.f[o.flag] == null || s.f[o.flag] === false ? 'false' : String(s.f[o.flag]); go(o.of[v] || (v === 'true' ? o.of['1'] : v !== 'false' ? o.of.true : null) || o.ops); continue; }
      if (o.op === 'choice') { out.push(...tx([o])); const k = ans[n++] || 0; go((o.branches || [])[k]); continue; }
      if (o.op === 'roam') { for (const q of o.spots) { go(q.first); go(q.again); } for (const z of o.zones) go(z.ops); continue; }
      if (o.op === 'recall') { if (o.on) s.keep = [new Set(s.party), Object.assign({}, s.f)]; else if (s.keep) { s.party = s.keep[0]; s.keep = null; } continue; }
      if (o.op === 'flag') s.f[o.k] = o.v; else if (o.op === 'join') s.party.add(o.id); else if (o.op === 'leave') s.party.delete(o.id); else if (o.op === 'party' && o.ids) { /* ひとりの 場面と その 戻り。顔ぶれの 条件は もとの 顔ぶれで 見る(StoryState.FlagValue と 同じ) */ }
      out.push(...tx([o])); } }; go(tree); return out; };
  const altOf = (k) => {
    if (k[0] === '@') { const id = k.slice(1); if (!OPT.has(id)) return []; const v = !st0.party.includes(id); if (id === 'vice' && v && !init.sword) return []; return [v]; }
    // 本編の 進みで かならず 決まる 旗(その 台本の 時には 一通りしか ない)は 反対に しない
    if (['fall', 'letter', 'oath', 'selene', 'rinTaken', 'noxConfess', 'vxBone', 'bondTut'].includes(k)) return [];
    if (WATCH[k]) return init[k] === undefined ? [] : WATCH[k].filter(v => v !== init[k]);
    if (OPTF.has(k)) return [init[k] ? false : (VALF[k] || true)]; return []; };
  const AUD = { code: String(code).slice(0, 200), reads: [], tried: [], guard: [], eff: [], whole: [], combo: [], party: st0.party }, guard = new Set(), effAll = new Map(), seenTry = new Set(), rd = new Set();
  const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
  // 1つの 土台(FIX)での 木。1つずつ・組・選択の 枝ごとに TK と 比べ、合わない 条件は まるごと 分ける
  async function build(fix, excl) {
    FIX = fix; tries.clear(); const tag = Object.keys(fix).length ? JSON.stringify(fix) + ' ' : '';
    const base = await run([]), x = await expand([], base, 1e9), plainRuns = [...tries.values()], eff = [], bad = [];
    for (const t of plainRuns) t.reads.forEach(k => rd.add(k)); const keys = [...new Set(plainRuns.flatMap(t => [...t.reads]))].filter(k => !excl.has(k) && !guard.has(k) && !opts.kid && altOf(k).length && !(k[0] === '@' && !st0.party.includes(k.slice(1)) && joins(base).has(k.slice(1)) && (AUD.guard.push([k, true, '場面の 中で 仲間に なる']), guard.add(k), true)));
    for (const k of keys) for (const val of altOf(k)) {
      seenTry.add(k); let t; try { t = await run([], { [k]: val }); } catch (e) { notes.push(tag + '試し ' + k + '=' + val + ' ' + String(e.message).slice(0, 160)); guard.add(k); AUD.guard.push([k, val, 'err', String(e.message).slice(0, 120)]); break; }
      const A = tx(base), Z = tx(t); if (same(A, Z) && !WATCH[k]) continue;
      if (!WATCH[k] && A.length > 3 && Z.length < A.length * 0.4 && !(k[0] === '@' && /onEnter/.test(code))) { AUD.guard.push([k, val, A.length, Z.length]); guard.add(k); continue; }
      const H = hunks(base, t).filter(h => base.slice(h[0], h[1]).concat(t.slice(h[2], h[3])).some(o => !SOFT.has(o.op))); if (!H.length) continue;
      if (!same(A, Z)) { eff.push([k, val]); effAll.set(k + '=' + val, [k, val, H.length, A.filter(q => !Z.includes(q)).length, Z.filter(q => !A.includes(q)).length]); }
      const ch = (L) => L.some(o => o.op === 'choice'), over = H.some(h => x.cases.some(c => !(c.flag === k && c.a === h[0] && c.b === h[1]) && (c.a < h[1] && h[0] < c.b || c.a === h[0] && c.b === h[1] && c.b > c.a)));
      if (over || H.some(h => ch(base.slice(h[0], h[1])) || ch(t.slice(h[2], h[3])))) { bad.push(k); break; }
      for (const h of H) addCase(x.cases, h, k, val, t.slice(h[2], h[3]), '顔ぶれ・旗');
    }
    if (!bad.length) {
      const tree = render(x); let n = 0;
      for (const t of plainRuns) if (!same(walk(tree, t.ans, fix), tx(t.ops))) { let hit = false;
        for (let m = t.ans.length - 1; m >= 0 && !hit; m--) { const key = JSON.stringify([fix, t.ans.slice(0, m)]); if (t.ans[m] && !SPLIT.has(key)) { SPLIT.add(key); hit = true; } }
        if (hit && SPLIT.size < 400) { notes.push(tag + '選択の 組で 変わる ' + JSON.stringify(t.ans)); return await build(fix, excl); }
        const kk = x.cases.map(c => c.flag).find(f => !excl.has(f) && altOf(f).length && plainRuns.some(r => r.ops.some(o => o.op === 'flag' && o.k === f))); if (kk) bad.push(kk); break; }
      for (const t of plainRuns) if (!same(walk(tree, t.ans, fix), tx(t.ops))) { const w = walk(tree, t.ans, fix), z = tx(t.ops); let i = 0; while (i < w.length && w[i] === z[i]) i++; const m = '枝が 合わない ' + JSON.stringify(t.ans) + ' ' + i + '/' + w.length + '/' + z.length + ' 木:' + (w.slice(i, i + 3).join(' ~ ')).slice(0, 200) + ' 記録:' + (z.slice(i, i + 3).join(' ~ ')).slice(0, 200); notes.push(tag + m); console.log('  !! ' + m); if (process.env.DBG === "1") { require('fs').writeFileSync('dbg_tree.json', JSON.stringify({ tree, base, init, runs: plainRuns.map(r => r.ans), cases: x.cases.map(c => ({ a: c.a, b: c.b, flag: c.flag, k: Object.keys(c.of), len: Object.values(c.of).map(z => z.length) })) })); process.exit(3); } }
      out: if (!bad.length) for (const t of plainRuns) for (const k of t.reads) { if (!t.ans.length && !WATCH[k]) continue; if (excl.has(k) || guard.has(k) || opts.kid) continue; for (const val of altOf(k)) { let z; try { z = await run(t.ans, { [k]: val }); } catch (e) { continue; } n++; seenTry.add(k); if (!same(walk(tree, t.ans, Object.assign({}, fix, { [k]: val })), tx(z))) { bad.push(k); break out; } } }
      if (!bad.length && eff.length > 1) { const S = []; if (eff.length <= 5) for (let m = 1; m < 1 << eff.length; m++) S.push(eff.filter((_, i) => m >> i & 1)); else { for (let i = 0; i < eff.length; i++) for (let j = i + 1; j < eff.length; j++) S.push([eff[i], eff[j]]); S.push(eff); }
        for (const q of S) { if (q.length < 2 || new Set(q.map(e => e[0])).size < q.length) continue; const f = Object.fromEntries(q); let z; try { z = await run([], f); } catch (e) { continue; } n++; if (!same(walk(tree, [], Object.assign({}, fix, f)), tx(z))) { bad.push(q[0][0]); break; } } }
      AUD.checked = (AUD.checked || 0) + n; if (!bad.length) return tree;
    }
    const k = bad[0], ex = new Set([...excl, k]), of = {}; AUD.whole.push(tag + k); if (AUD.whole.length > 24) throw new Error('分けすぎ ' + AUD.whole.join());
    for (const v of altOf(k)) of[String(v)] = await build(Object.assign({}, fix, { [k]: v }), ex);
    return [{ op: 'case', flag: k, at: 0, of, ops: await build(fix, ex) }];
  }
  const tree = await build({}, new Set()); FIX = {};
  // 仕上げ:組にして 流し、文を 控える(試験の 正解)
  AUD.reads = [...rd].filter(k => k[0] === '#' || k[0] === '@' || OPTF.has(k) || WATCH[k]); AUD.tried = [...seenTry]; AUD.eff = [...effAll.values()];
  { const eff = AUD.eff, sets = []; if (eff.length <= 4) for (let m = 1; m < 1 << eff.length; m++) sets.push(eff.filter((_, i) => m >> i & 1)); else { for (let i = 0; i < eff.length; i++) { sets.push([eff[i]]); for (let j = i + 1; j < eff.length; j++) sets.push([eff[i], eff[j]]); } sets.push(eff); }
    for (const q of sets) { if (new Set(q.map(e => e[0])).size < q.length) continue; const f = Object.fromEntries(q); try { const t = tx(await run([], f)); AUD.combo.push({ f, t, ok: same(walk(tree, [], f), t) }); } catch (e) { AUD.combo.push({ f, err: String(e.message).slice(0, 200) }); } }
    AUD.base = tx(await run([])); AUD.flags = Object.fromEntries(Object.entries(init).filter(([k]) => OPTF.has(k) || WATCH[k])); if (!same(walk(tree, [], {}), AUD.base)) notes.push('元の 道が 合わない'); }
  AUD.eff.forEach(e => notes.push(`変わる ${e[0]}=${e[1]}: ${e[2]} か所`)); if (AUD.whole.length) notes.push('まるごと 分けた ' + AUD.whole.join(' / ')); { const b = AUD.combo.filter(c => c.ok === false).length; if (b) notes.push('組が 合わない ' + b); }
  require('fs').appendFileSync('conds.jsonl', JSON.stringify(AUD) + '\n');
  // 状態を 0番の 道で 進める
  await run([]);
  if (opts.keep === false) await p.evaluate((j) => __SREC.restore(j, true), snap);
  notes.forEach(n => console.log('  * ' + n));
  return { ops: tree, runs, reads: [...reads], notes };
}

module.exports = { OPTF, VALF, lock, unlock, boot, record, hunks };
