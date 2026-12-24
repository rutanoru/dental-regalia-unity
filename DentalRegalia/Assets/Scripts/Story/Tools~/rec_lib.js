// TK の物語の出来事を「実行して記録する」(say/narrate/選択/加入/段階/旗 などの操作列)。TK は書き換えない(ページ内で関数を差し替えるだけ)。
'use strict';
const { chromium } = require('playwright');
const TK_URL = 'http://127.0.0.1:8791/index.html';

async function boot() {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1000, height: 760 } });
  const errs = [];
  p.on('pageerror', e => errs.push(String(e.stack || e)));
  p.on('console', m => { if (m.type() === 'error' && !/404|Failed to load|読めず/.test(m.text())) errs.push('console: ' + m.text()); });
  await p.goto(TK_URL);
  await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 });
  await p.evaluate(() => MV.ready);
  await p.waitForTimeout(800); await p.keyboard.press('Shift');
  await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 }); await p.waitForTimeout(300);
  await p.evaluate(installRecorder);
  return { b, p, errs };
}

// ---- ページ内で動く ----
function installRecorder() {
  const R = window.__SREC = { ops: null, answers: [], ai: 0, depth: 0, choices: [] };
  // 仲間の 顔ぶれの 変化(S.party を 直接 書きかえる 場面:幼いころの 序章 など)。R.trackParty の ときだけ
  R.partyCheck = function () { if (!R.ops || !R.trackParty) return; try { const ids = S.party.slice(), j = ids.join(','); if (j !== R.lastParty) { R.lastParty = j; R.ops.push({ op: 'party', ids, lv: ids.map(id => S.mem[id] ? S.mem[id].lv : null) }); } } catch (e) { } };
  const push = (o) => { R.partyCheck(); if (R.ops && R.depth === 0 && R.sync) R.sync(); if (R.ops && R.depth === 0) { R.ops.push(o); if (R.ops.length > 3000) throw new Error('too many ops: ' + JSON.stringify(R.ops.slice(-6))); } };
  const deep = (f) => function () { R.depth++; try { return f.apply(this, arguments); } finally { R.depth--; } };
  // ---- 舞台の 人物(actor)。World が 同じ 人物を 立たせる ため ----
  //   {op:'actor', a, spr, x, y, dir, rx, ry, near?:{fn,min,max,avoid}, how}   rx,ry = 主人公からの ずれ
  //   {op:'move', a, d, ms}  1歩(a = 'hero' は 主人公)  {op:'face', a, dir}  {op:'exit', a}  {op:'emote', a, m}
  R.act = null;   // run ごとに { n, list:[{id,e,op,dir,gone}], plDir }
  R.lastNear = null;
  R.idOf = (e) => e === PL ? 'hero' : (e && e.__aid && R.act && R.act.byE.get(e)) || null;
  R.sync = function () {
    if (!R.ops || R.depth !== 0 || !R.act) return;
    const A = R.act;
    if (PL && (PL.x !== A.plX || PL.y !== A.plY)) { A.plX = PL.x; A.plY = PL.y; R.ops.push({ op: 'heroAt', x: PL.x, y: PL.y }); }
    if (PL && !!PL.hidden !== A.plHid) { A.plHid = !!PL.hidden; R.ops.push({ op: 'heroHide', v: A.plHid }); }
    if (PL && PL.dir !== A.plDir) { A.plDir = PL.dir; R.ops.push({ op: 'face', a: 'hero', dir: PL.dir }); }
    for (const it of A.list) {
      if (it.gone) continue;
      const e = it.e;
      if (e.gone || !EVS.includes(e)) { it.gone = true; R.ops.push({ op: 'exit', a: it.id }); continue; }
      if (e.dir !== it.dir) { it.dir = e.dir; R.ops.push({ op: 'face', a: it.id, dir: e.dir }); }
    }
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
      const e = a0.apply(this, arguments);
      if (R.ops && R.depth === 0 && R.act) {
        R.sync();
        const A = R.act; const id = 'a' + (++A.n); e.__aid = id; A.byE.set(e, id);
        const st = String(new Error().stack || '');
        const how = /runScript/.test(st) ? 'script' : /nearPass/.test(st) ? 'pass' : 'fixed';
        const o = { op: 'actor', a: id, spr: null, x, y, dir: dir || 'down', rx: x - PL.x, ry: y - PL.y, how, m: CUR ? CUR.id : null };
        if (R.lastNear && R.lastNear.x === x && R.lastNear.y === y) { o.near = { min: R.lastNear.min, max: R.lastNear.max, avoid: R.lastNear.avoid }; o.how = 'near'; }
        R.lastNear = null;
        R.ops.push(o); A.list.push({ id, e, op: o, dir: e.dir, gone: false });
      }
      return e;
    };
    const sm0 = startMove;
    startMove = window.startMove = function (o, dir, dur) {
      const id = R.ops && R.depth === 0 && R.act ? R.idOf(o) : null;
      if (id) { R.sync(); }
      const r = sm0.apply(this, arguments);
      if (id) { R.ops.push({ op: 'move', a: id, d: dir, ms: dur || 260 }); const it = R.act.list.find(i => i.id === id); if (it) it.dir = o.dir; if (o === PL) { R.act.plDir = PL.dir; R.act.plX = PL.x; R.act.plY = PL.y; } }
      return r;
    };
    const em0 = emote;
    emote = window.emote = function (e, mark) {
      const id = R.ops && R.depth === 0 && R.act ? R.idOf(e) : null;
      if (id) { R.sync(); R.ops.push({ op: 'emote', a: id, m: mark }); }
      R.depth++; try { return em0.apply(this, arguments); } finally { R.depth--; }
    };
  }
  // 速く: 待ち時間を 0 に
  const st0 = window.setTimeout.bind(window);
  window.setTimeout = (f, ms, ...a) => st0(f, 0, ...a);
  // 表示
  msgPage = window.msgPage = function (text, o) {
    o = o || {};
    R.partyCheck(); if (R.sync) R.sync();
    if (R.ops) { R.ops.push(o.dim ? { op: 'narr', t: String(text) } : { op: 'say', t: (o.name ? o.name : '') + String(text) }); if (R.ops.length > 3000) throw new Error('too many ops: ' + JSON.stringify(R.ops.slice(-6))); }
    return Promise.resolve();
  };
  closeMsg = function () { };
  ask = window.ask = async function (text, choices, o) {
    o = o || {}; if (R.sync) R.sync();
    const pages = fmt(text).split('\f');
    for (let i = 0; i < pages.length - 1; i++) push({ op: 'say', t: pages[i] });
    const q = pages[pages.length - 1];
    if (R.menuQ && q === R.menuQ) {
      const a = R.mi < R.menuPlan.length ? R.menuPlan[R.mi] : R.menuPlan[R.menuPlan.length - 1]; R.mi++;
      if (R.ops) R.ops.push({ op: 'menuPick', q, opts: choices.map(c => fmt(c)), pick: a });
      return a;
    }
    let a = R.ai < R.answers.length ? R.answers[R.ai] : 0; R.ai++;
    if (R.ops) R.ops.push({ op: 'choice', q, opts: choices.map(c => fmt(c)), pick: a, cancel: o.cancel !== false, cancelIdx: o.cancelIdx != null ? o.cancelIdx : -1 });
    return a;
  };
  confirmYN = window.confirmYN = async function (text) { return (await ask(text, ['はい', 'いいえ'], { cancelIdx: 1 })) === 0; };
  fadeTo = function (a, ms, col) { push({ op: 'fade', a, col: col || null }); FADE.a = a; return Promise.resolve(); };
  showPic = function (n) { push({ op: 'pic', n }); };
  hidePic = function () { push({ op: 'pic', n: null }); };
  bgm = function (n) { push({ op: 'bgm', n: n || null }); };
  bgs = function (n) { };
  me = function (n) { push({ op: 'me', n }); };
  se = function (n) { if (n) push({ op: 'se', n: String(n) }); };
  flash = function (col, ms) { push({ op: 'flash', col: col || '#fff' }); };
  shake = function (ms) { push({ op: 'shake' }); };
  toast = function (t) { push({ op: 'toast', t: fmt(t) }); };
  getInfo = async function (title, text) { push({ op: 'say', t: fmt(text) }); };
  autoSave = function () { push({ op: 'save' }); };
  saveSlot = function () { };
  gameOver = async function () { push({ op: 'gameover' }); };
  // 戦闘はいつも勝ち
  battle = window.battle = async function (troop, o) {
    o = o || {};
    const en = (troop || []).map(e => { const d = e.def || e; const bi = GD.BOSSES.indexOf(d); return { name: e.name || d.name, boss: bi }; });
    push({ op: 'battle', boss: !!o.boss, r: o.r != null ? o.r : null, bgm: o.bgm || null, enemies: en });
    return 'win';
  };
  // 場所
  const sm0 = setMap;
  setMap = window.setMap = function (id, x, y, dir) { push({ op: 'map', id, x, y, dir: dir || null }); R.depth++; try { return sm0.apply(this, arguments); } finally { R.depth--; if (R.act && PL) { R.act.plX = PL.x; R.act.plY = PL.y; R.act.plDir = PL.dir; } } };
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
    const h0 = healAll; healAll = window.healAll = function () { push({ op: 'heal' }); return h0.apply(this, arguments); };
  }
  R.wrapState = function () {
    if (S.__rec) return;
    const flags = S.flags;
    const fp = new Proxy(flags, {
      set(t, k, v) { const old = t[k]; t[k] = v; if (!!old !== !!v || (typeof v === 'number' && old !== v)) push({ op: 'flag', k: String(k), v: v }); return true; },
      deleteProperty(t, k) { if (k in t) { delete t[k]; push({ op: 'flag', k: String(k), v: false }); } return true; }
    });
    const raw = S;
    const sp = new Proxy(raw, {
      get(t, k) { if (k === '__rec') return true; if (k === 'flags') return fp; return t[k]; },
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
    if (o.at && (CUR.id !== o.at.id || PL.x !== o.at.x || PL.y !== o.at.y)) { const ops = R.ops; R.ops = null; try { setMap(o.at.id, o.at.x, o.at.y, o.at.dir); } finally { R.ops = ops; } }
    if (o.at && PL) { PL.dir = o.at.dir; PL.hidden = false; }
  };
  // 1回の 実行(answers の通りに選ぶ)
  R.run = async function (code, answers, menu) {
    R.answers = answers || []; R.ai = 0; R.mi = 0; R.menuQ = menu ? menu.q : null; R.menuPlan = menu ? menu.plan : []; R.ops = []; R.depth = 0;
    R.act = { n: 0, list: [], byE: new Map(), plDir: PL ? PL.dir : null, plX: PL ? PL.x : null, plY: PL ? PL.y : null, plHid: !!(PL && PL.hidden) }; R.lastNear = null;
    R.wrapState();
    try { R.lastParty = S.party.join(','); } catch (e) { }
    let err = null;
    try { await (0, eval)('(async()=>{' + code + '})()'); } catch (e) { err = String(e && e.stack || e); }
    R.partyCheck(); R.sync();
    for (const it of R.act.list) { it.op.spr = JSON.parse(JSON.stringify(it.e.spr || null)); if (it.e.alpha != null) it.op.alpha = it.e.alpha; }
    R.act = null;
    const ops = R.ops; R.ops = null;
    R.unwrapState();
    return { ops, err };
  };
}

// 選択肢を 全部たどって 木にする。終わったら「すべて 0 番」で 状態を 進めておく。
async function record(p, code, opts) {
  opts = opts || {};
  const snap = await p.evaluate(() => __SREC.snap());
  const runs = [];
  async function explore(prefix) {
    await p.evaluate((j) => __SREC.restore(j), snap);
    if (opts.before) await p.evaluate(opts.before);
    const r = await p.evaluate(([c, a, m]) => __SREC.run(c, a, m), [code, prefix, opts.menu || null]);
    if (r.err) throw new Error('record error in ' + code + ': ' + r.err);
    runs.push(prefix.join(''));
    // prefix より 後の 最初の 選択
    let ci = 0; const ops = r.ops;
    const out = [];
    for (let i = 0; i < ops.length; i++) {
      const o = ops[i];
      if (o.op === 'choice') {
        if (ci < prefix.length) { ci++; continue; }
        // ここで 枝分かれ
        const n = o.opts.length; const branches = [];
        for (let k = 0; k < n; k++) {
          const sub = await explore(prefix.concat([k]));
          branches.push(sub);
        }
        return { ops, at: i, branches, choice: o };
      }
    }
    return { ops };
  }
  // 木の 形へ(共通の 前半を 1つに)
  function toTree(node, prefixLen) {
    // node.ops の うち、prefix の選択を 過ぎた 所から
    const ops = node.ops; let start = 0, ci = 0;
    if (prefixLen > 0) { for (let i = 0; i < ops.length; i++) if (ops[i].op === 'choice') { ci++; if (ci === prefixLen) { start = i + 1; break; } } }
    if (node.branches == null) return ops.slice(start);
    const head = ops.slice(start, node.at);
    const c = node.choice;
    head.push({ op: 'choice', q: c.q, opts: c.opts, cancelIdx: c.cancelIdx, branches: node.branches.map(b => toTree(b, prefixLen + 1)) });
    return head;
  }
  const root = await explore([]);
  const tree = toTree(root, 0);
  // 状態を 0 番の 道で 進める
  await p.evaluate((j) => __SREC.restore(j), snap);
  if (opts.before) await p.evaluate(opts.before);
  const fin = await p.evaluate(([c, m]) => __SREC.run(c, [], m), [code, opts.menu || null]);
  if (fin.err) throw new Error(fin.err);
  if (opts.keep === false) await p.evaluate((j) => __SREC.restore(j, true), snap);
  return { ops: tree, runs: runs.length };
}

module.exports = { boot, record };
