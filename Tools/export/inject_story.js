// ページ内(TK)で実行する「記録係」。TK の関数を包み、
//   mode 'act'   … イベントの act/touch を試しに動かし、台詞・行き先・店・戦闘などを記録して止める(マップ書き出し用)
//   mode 'story' … 物語の場面を本当に進め、台詞・語り・選択肢・絵・曲などを順に記録する(story.json 用)
// TK のファイルは一切変更しない(読み込み後のページの中で、グローバル関数を包むだけ)。
(function () {
  'use strict';
  const H = { mode: 'off', ops: [], stop: null, pick: null, asks: {}, fast: false };
  const STOP = { stop: true };
  const ST0 = window.setTimeout.bind(window);
  window.setTimeout = function (f, ms) { const a = Array.prototype.slice.call(arguments, 2); return ST0(f, H.fast ? 0 : ms, ...a); };
  const clone = (v) => v == null ? v : JSON.parse(JSON.stringify(v));
  const isOn = () => H.mode !== 'off';
  const rec = (o) => { H.ops.push(o); if (H.trace) console.log('SIM op ' + JSON.stringify(o).slice(0, 120)); };
  const stopWith = (o) => { rec(o); H.stop = o; throw STOP; };
  const wrap = (name, make) => { const orig = window[name]; if (typeof orig !== 'function') return; window[name] = make(orig); };

  // 画面に出る文と同じにする(TK の fmt:{H}・改名・誤字の手直し FIX など。名前は '{H}' のままなので {H} は残る)
  const disp = (t) => { const s0 = String(t); if (window.NODISP) return s0; try { const r = fmt(s0); return typeof r === 'string' ? r : s0; } catch (e) { return s0; } };
  // ---- 台詞・語り・選択肢 ----
  wrap('say', o => async function (t, opt) { if (!isOn()) return o.apply(this, arguments); rec({ op: 'say', text: disp(t) }); });
  wrap('narrate', o => async function (t) { if (!isOn()) return o.apply(this, arguments); rec({ op: 'narrate', text: disp(t) }); });
  wrap('ask', o => async function (t, choices, opt) {
    if (!isOn()) return o.apply(this, arguments);
    const k = String(t); H.asks[k] = (H.asks[k] || 0) + 1;
    let pick = (H.asks[k] - 1) % choices.length; // 同じ問いが繰り返されたら次の選択肢へ(無限の繰り返しを防ぐ)
    if (typeof H.pick === 'function') pick = H.pick(k, choices, H.asks[k]);
    if (H.ops.length > 6000) throw STOP;
    pick = Math.max(0, Math.min(choices.length - 1, pick | 0));
    rec({ op: 'ask', text: disp(k), choices: choices.map(disp), pick });
    return pick;
  });
  wrap('getInfo', o => function (title, text) { if (!isOn()) return o.apply(this, arguments); rec({ op: 'info', title: disp(title), text: disp(text) }); return Promise.resolve(); });
  wrap('toast', o => function (t) { if (!isOn()) return o.apply(this, arguments); rec({ op: 'toast', text: String(t) }); });
  wrap('selectList', o => function (w, items) { if (!isOn()) return o.apply(this, arguments); rec({ op: 'select', items: (items || []).map(i => String(i && i.t || '')).slice(0, 12) }); return Promise.resolve(-1); });
  wrap('waitKey', o => function () { if (!isOn()) return o.apply(this, arguments); return Promise.resolve(); });
  wrap('numberInput', o => function () { if (!isOn()) return o.apply(this, arguments); return Promise.resolve(0); });
  // ---- 演出(記録だけ。待たない) ----
  wrap('fadeTo', o => function (a, ms, col) { if (!isOn()) return o.apply(this, arguments); FADE.a = a; if (col) FADE.col = col; if (H.mode === 'story') rec({ op: 'fade', a, ms: ms || 0, col: col || null }); return Promise.resolve(); });
  wrap('showPic', o => function (n) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'pic', name: n }); });
  wrap('hidePic', o => function () { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'unpic' }); });
  wrap('bgm', o => function (n) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'bgm', name: n || null }); });
  wrap('bgs', o => function (n) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'bgs', name: n || null }); });
  wrap('me', o => function (n) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'me', name: n }); });
  wrap('se', o => function (n) { if (!isOn()) return o.apply(this, arguments); });
  wrap('flash', o => function (c, ms) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'flash', col: c || '#fff', ms: ms || 300 }); });
  wrap('shake', o => function (ms) { if (!isOn()) return o.apply(this, arguments); if (H.mode === 'story') rec({ op: 'shake', ms: ms || 300 }); });
  wrap('saveScene', o => function () { if (!isOn()) return o.apply(this, arguments); rec({ op: 'saveScene' }); return Promise.resolve(false); });
  wrap('autoSave', o => function () { if (!isOn()) return o.apply(this, arguments); });
  wrap('saveSlot', o => function () { if (!isOn()) return o.apply(this, arguments); });
  wrap('gameOver', o => async function () { if (!isOn()) return o.apply(this, arguments); rec({ op: 'gameOver' }); });
  // ---- 状態の変化(記録して本当に行う) ----
  wrap('setStep', o => function (n) { if (isOn()) rec({ op: 'step', n }); return o.apply(this, arguments); });
  wrap('joinParty', o => function (id, lv) { if (isOn()) rec({ op: 'join', id, lv: lv || null }); return o.apply(this, arguments); });
  wrap('leaveParty', o => function (id) { if (isOn()) rec({ op: 'leave', id }); return o.apply(this, arguments); });
  wrap('addItem', o => function (id, n) { if (isOn()) rec({ op: 'item', id, n: n == null ? 1 : n }); return o.apply(this, arguments); });
  wrap('addEquip', o => function (id, n) { if (isOn()) rec({ op: 'equip', id, n: n == null ? 1 : n }); return o.apply(this, arguments); });
  wrap('addKey', o => function (k) { if (isOn()) rec({ op: 'key', name: k }); return o.apply(this, arguments); });
  // ---- 場所・戦闘・店(act では記録して止める) ----
  const troopInfo = (troop) => (troop || []).map(e => ({ name: e && (e.name || (e.def && e.def.name)) || null, def: e && e.def ? e.def.name : null }));
  wrap('battle', o => async function (troop, opt) {
    if (!isOn()) return o.apply(this, arguments);
    const r = { op: 'battle', troop: troopInfo(troop), boss: !!(opt && opt.boss), r: opt && opt.r != null ? opt.r : null, bgm: opt && opt.bgm || null };
    if (H.mode === 'act') stopWith(r);
    rec(r); return 'win';
  });
  wrap('transfer', o => async function (id, x, y, dir, opt) {
    if (!isOn()) return o.apply(this, arguments);
    const r = { op: 'transfer', to: { map: id, x, y, dir: dir || null } };
    if (H.mode === 'act') stopWith(r);
    rec(r); return o.apply(this, arguments);
  });
  wrap('setMap', o => function (id, x, y, dir) { if (H.mode === 'story') rec({ op: 'map', id, x, y, dir: dir || null }); return o.apply(this, arguments); });
  const svc = (name, mk) => wrap(name, o => async function () {
    if (!isOn()) return o.apply(this, arguments);
    const r = mk.apply(null, arguments);
    if (H.mode === 'act') stopWith(r);
    rec(r); return o.apply(this, arguments);
  });
  svc('shopService', (kind, r) => ({ op: 'shop', kind, r, shop: (GD.REGIONS[r] || {}).shop }));
  svc('innService', (r) => ({ op: 'inn', r, price: (S.flags.fall && r === 0) ? 0 : innPrice(r) }));
  svc('churchService', (r) => ({ op: 'church', r }));
  svc('academyService', (r, fromCircle) => ({ op: 'academy', r, circle: !!fromCircle }));

  // ---------- act を試す(マップ書き出し用) ----------
  // 返り値: { lines, asks, stop, items, gold, chests, ops }
  async function tryAct(fn, e, ms) {
    const keepS = clone(S), keepEVS = EVS.slice(), keepCUR = CUR, keepPL = { x: PL.x, y: PL.y, dir: PL.dir }, keepFOL = FOL.slice();
    H.mode = 'act'; H.ops = []; H.stop = null; H.asks = {}; H.fast = true; H.pick = (t, c, n) => (n - 1) % c.length;
    let err = null;
    try {
      await Promise.race([Promise.resolve().then(() => fn(e)), new Promise(r => ST0(r, ms || 1500))]);
    } catch (x) { if (x !== STOP) err = String(x && x.stack || x).slice(0, 300); }
    const ops = H.ops; const stop = H.stop;
    H.mode = 'off'; H.fast = false;
    const after = S;
    const d = { gold: (after.gold || 0) - (keepS.gold || 0), items: {}, equips: {}, chests: [] };
    for (const k of new Set([...Object.keys(after.items || {}), ...Object.keys(keepS.items || {})])) { const v = (after.items[k] || 0) - ((keepS.items || {})[k] || 0); if (v) d.items[k] = v; }
    for (const k of new Set([...Object.keys(after.equips || {}), ...Object.keys(keepS.equips || {})])) { const v = (after.equips[k] || 0) - ((keepS.equips || {})[k] || 0); if (v) d.equips[k] = v; }
    for (const k of Object.keys(after.chests || {})) if (!(keepS.chests || {})[k]) d.chests.push(k);
    // 元に戻す
    S = keepS; EVS = keepEVS; CUR = keepCUR; PL.x = keepPL.x; PL.y = keepPL.y; PL.dir = keepPL.dir; PL.mv = null; PL.path = null; FOL = keepFOL;
    try { rmAllWins(); } catch (x) { } BUSY = 0; FADE.a = 0;
    const lines = []; const asks = [];
    for (const o of ops) {
      if (o.op === 'say' || o.op === 'narrate') lines.push(...o.text.split('\f'));
      else if (o.op === 'ask') { lines.push(...o.text.split('\f')); asks.push({ text: o.text, choices: o.choices }); }
      else if (o.op === 'info') lines.push(o.text);
    }
    return { lines, asks, stop, delta: d, ops, err };
  }

  // ---------- 物語の場面を記録 ----------
  const SC = { scenes: [], snaps: {}, log: [] };
  async function scene(name, fn, o) {
    o = o || {};
    H.mode = 'story'; H.ops = []; H.asks = {}; H.fast = true; H.stop = null;
    H.pick = o.pick || window.XREC_PICK || ((t, c, n) => (n - 1) % c.length);
    const step0 = S ? S.step : null; let err = null; let timedOut = false;
    try { const t = await Promise.race([Promise.resolve().then(fn).then(() => 'ok'), new Promise(r => ST0(() => r('timeout'), o.ms || 30000))]); if (t === 'timeout') timedOut = true; }
    catch (x) { err = String(x && x.stack || x).slice(0, 400); }
    const ops = H.ops; H.mode = 'off'; H.fast = false;
    try { rmAllWins(); } catch (x) { } BUSY = 0; FADE.a = 0; IN.stack.length = 0; IN.stack.push(MAPH);
    const sc = { name, stepBefore: step0, stepAfter: S ? S.step : null, map: CUR ? CUR.id : null, ops };
    if (err) sc.error = err; if (timedOut) sc.timeout = true;
    if (!o.noStore) SC.scenes.push(sc);
    return sc;
  }
  function snap(n) { SC.snaps[n] = clone(S); }

  window.XREC = { H, tryAct, scene, snap, SC, clone, STOP };
})();
