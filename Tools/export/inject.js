// ページ内(TK)で実行する書き出し用の関数群。export_all.js が addScriptTag で読み込む。
// TK のソースは一切変更せず、描画関数を「その場で一時的に」差し替えて物体を切り分ける。
(function () {
  'use strict';
  const TSZ = 48;
  const ML = 3 * TSZ, MT = 5 * TSZ; // 物体切り抜き用キャンバスの余白(左右・上)
  const nc = (w, h) => { const c = document.createElement('canvas'); c.width = Math.max(1, w); c.height = Math.max(1, h); const g = c.getContext('2d'); g.imageSmoothingEnabled = false; return c; };
  function bbox(c) {
    const g = c.getContext('2d'), w = c.width, h = c.height, d = g.getImageData(0, 0, w, h).data;
    let x0 = w, y0 = h, x1 = -1, y1 = -1;
    for (let y = 0; y < h; y++) { const row = y * w * 4; for (let x = 0; x < w; x++) if (d[row + x * 4 + 3]) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; } }
    return x1 < 0 ? null : { x: x0, y: y0, w: x1 - x0 + 1, h: y1 - y0 + 1 };
  }
  function crop(c, b) { const o = nc(b.w, b.h); o.getContext('2d').drawImage(c, b.x, b.y, b.w, b.h, 0, 0, b.w, b.h); return o; }
  // 影(黒の半透明の楕円だけのパス)を描かない文脈にする
  function noShadow(g) {
    const P = CanvasRenderingContext2D.prototype; let ell = false, other = false;
    g.beginPath = function () { ell = false; other = false; return P.beginPath.call(this); };
    g.ellipse = function () { ell = true; return P.ellipse.apply(this, arguments); };
    for (const k of ['arc', 'moveTo', 'lineTo', 'rect', 'quadraticCurveTo', 'bezierCurveTo', 'arcTo', 'roundRect']) g[k] = function () { other = true; return P[k].apply(this, arguments); };
    g.fill = function () { if (ell && !other && typeof this.fillStyle === 'string' && /^rgba\(0, 0, 0, 0?\.\d+\)$/.test(this.fillStyle)) return; return P.fill.apply(this, arguments); };
    return g;
  }
  // 'lighter'(灯りの光)の塗りを省く文脈
  function noLights(g) { const P = CanvasRenderingContext2D.prototype; g.fillRect = function () { if (this.globalCompositeOperation === 'lighter') return; return P.fillRect.apply(this, arguments); }; return g; }

  const CAP = { on: false, suppress: false, tag: null, caps: [], seen: new Set(), W: 0, H: 0 };
  const restores = [];
  function patchGlobal(name, make) { const orig = window[name]; if (typeof orig !== 'function') return; window[name] = make(orig); restores.push(() => { window[name] = orig; }); }
  function patchProp(obj, key, make) { const orig = obj[key]; if (typeof orig !== 'function') return; obj[key] = make(orig); restores.push(() => { obj[key] = orig; }); }
  function newCapCanvas() { const c = nc(CAP.W + 2 * ML, CAP.H + MT + ML); const g = noShadow(c.getContext('2d')); g.translate(ML, MT); return [c, g]; }

  function install(m) {
    CAP.W = m.w * TSZ; CAP.H = m.h * TSZ; CAP.caps = []; CAP.seen = new Set(); CAP.tag = null; CAP.on = true; CAP.suppress = false;
    // (1) splitDraw:町・部屋・ダンジョンの物体はここを通る。下層/上層に描かず、透明キャンバスへ
    patchGlobal('splitDraw', orig => function (gb, gu, baseY, fn) {
      if (!CAP.on) return orig.apply(this, arguments);
      if (CAP.suppress) return;
      CAP.tag = null; const [c, g] = newCapCanvas(); fn(g);
      CAP.caps.push({ c, splitY: baseY, tag: CAP.tag });
    });
    // 何の物体かの札(最初に呼ばれたものを採る)
    const tagger = (mk) => orig => function () { if (CAP.on && CAP.suppress) return; if (CAP.on && !CAP.tag) CAP.tag = mk.apply(null, arguments); return orig.apply(this, arguments); };
    patchGlobal('paintBuilding', tagger((g, b) => ({ k: 'bld', key: b.type || b.key, o: b, tx: b.x, ty: b.y, tw: b.w, th: b.h })));
    patchGlobal('paintProp', tagger((g, p) => ({ k: 'prop', key: p.k, o: p, tx: p.x, ty: p.y, tw: p.w || 1, th: p.h || 1 })));
    patchGlobal('paintTree', tagger((g, s) => ({ k: 'tree', key: s.k, o: s, tx: s.x, ty: s.y, tw: s.w || 1, th: 1 })));
    patchGlobal('paintFence', tagger((g, mm, x, y, t) => ({ k: 'fence', key: 'fence', tx: x, ty: y, tw: 1, th: 1 })));
    patchGlobal('fountainSpray', orig => function () { if (CAP.on && CAP.suppress) return; return orig.apply(this, arguments); });
    patchGlobal('dgFlame', orig => function () { if (CAP.on && CAP.suppress) return; return orig.apply(this, arguments); });
    if (typeof FDEF === 'object') for (const k of Object.keys(FDEF)) if (FDEF[k] && typeof FDEF[k].d === 'function') patchProp(FDEF[k], 'd', orig => function (g, x, y) {
      if (CAP.on && !CAP.tag) { const f = (m.furn || []).find(f => f.k === k && f.x * TSZ === x && f.y * TSZ === y); CAP.tag = { k: 'furn', key: k, o: f, tx: f ? f.x : Math.round(x / TSZ), ty: f ? f.y : Math.round(y / TSZ), tw: f ? f.w : 1, th: f ? f.h : 1 }; }
      return orig.apply(this, arguments);
    });
    if (typeof DOB === 'object') for (const k of Object.keys(DOB)) patchProp(DOB, k, orig => function (g, mm, d) {
      if (CAP.on && !CAP.tag) CAP.tag = { k: 'deco', key: k, o: d, tx: d.x, ty: d.y, tw: d.w || 1, th: d.h || 1 };
      return orig.apply(this, arguments);
    });
    // (2) フィールド:町・ダンジョンの印や名所は直接描かれるので、描画先を透明キャンバスへ振り替える
    const redirect = (idx, mk, anim) => orig => function () {
      if (!CAP.on) return orig.apply(this, arguments);
      if (CAP.suppress && !anim) return false;
      const a = Array.prototype.slice.call(arguments); const tag = mk.apply(null, a);
      if (CAP.suppress) { tag.id += '_anim'; tag.key += '_anim'; } // 毎フレーム描く部分(風車の羽など)の 1コマ目
      if (CAP.seen.has(tag.id)) return true; // 上層用の 2回目は描かない
      const [c, g] = newCapCanvas(); a[idx] = g; const r = orig.apply(this, a);
      if (r !== false) { CAP.seen.add(tag.id); CAP.caps.push({ c, splitY: null, tag }); }
      return r;
    };
    const iconTag = (type, w, h) => (g, px, py, r) => { const tx = Math.round(px / TSZ), ty = Math.round(py / TSZ); return { id: type + tx + ',' + ty, k: 'icon', key: type + (r != null ? '_' + r : ''), tx, ty, tw: w, th: h }; };
    patchGlobal('townIconDeco', redirect(0, iconTag('town', 2, 2)));
    patchGlobal('drawTownIcon', redirect(0, iconTag('town', 2, 2)));
    patchGlobal('drawDunIcon', redirect(0, iconTag('dungeon', 2, 2)));
    patchGlobal('drawTowerIcon', redirect(0, iconTag('tower', 1, 2)));
    if (typeof FMP === 'object') for (const k of Object.keys(FMP)) patchProp(FMP, k, redirect(0, (g, mk) => ({ id: 'mk' + k + mk.x + ',' + mk.y, k: 'mark', key: k, o: mk, tx: mk.x, ty: mk.y, tw: mk.w || 1, th: mk.h || 1 }), true));
  }
  function uninstall() { CAP.on = false; CAP.suppress = false; while (restores.length) restores.pop()(); }

  const FLAT_KEYS = new Set(['prop:rails', 'prop:dock', 'prop:lily', 'prop:plaque', 'mark:wheat', 'mark:icehole', 'mark:fumarole', 'mark:fring']);
  // 1枚のマップを書き出し用に描き直す
  function renderMap(m) {
    const W = m.w * TSZ, H = m.h * TSZ;
    m.canvas = null; m.canvasU = null; m.animDraw = null; m.ambient = null; delete m._dec;
    install(m);
    // フィールドの町/ダンジョン印のうち、画像(img/t48/ic)をそのまま貼るものは関数を通らないので、
    // 画像を一時的に空にして地面から外し、物体として別に記録する
    const icSwap = [];
    if (m.kind === 'field') for (const o of m.objs) {
      const k = o.type === 'townIcon' ? 'ic_t' + o.r : o.type === 'dunIcon' ? 'ic_d' + o.r : null; if (!k) continue;
      const im = MV.img['t_' + k]; if (!im) continue;
      if (!icSwap.some(s => s.k === k)) { icSwap.push({ k, im }); MV.img['t_' + k] = nc(1, 1); }
      o._ic = im;
    }
    let err = null;
    try { prerender(m); } catch (e) { err = String(e && e.stack || e); }
    for (const s of icSwap) MV.img['t_' + s.k] = s.im;
    if (m.kind === 'field') for (const o of m.objs) {
      if (!o._ic) continue; const im = o._ic; delete o._ic;
      const type = o.type === 'townIcon' ? 'town' : 'dungeon';
      if (CAP.seen.has(type + o.x + ',' + o.y)) continue; // townIconDeco などで描かれた
      const [c, g] = newCapCanvas(); g.drawImage(im, o.x * TSZ - TSZ, o.y * TSZ - 2 * TSZ);
      CAP.caps.push({ c, splitY: null, tag: { k: 'icon', key: type + '_' + o.r, tx: o.x, ty: o.y, tw: 2, th: 2 } });
    }
    // 地面:下層 + 水面など毎フレームの描画(1コマ目)。物体・炎・灯りは除く
    const gcv = nc(W, H); const gg = noLights(gcv.getContext('2d'));
    if (m.canvas) gg.drawImage(m.canvas, 0, 0);
    if (m.animDraw) { CAP.suppress = true; try { m.animDraw(gg, 0, -2, -2, m.w + 2, m.h + 2); } catch (e) { err = (err || '') + ' anim:' + e; } CAP.suppress = false; }
    const caps = CAP.caps.slice(); uninstall();
    const objs = [];
    for (const cp of caps) {
      const b = bbox(cp.c); if (!b) continue;
      const t = cp.tag || {};
      const tx = t.tx != null ? t.tx : null, ty = t.ty != null ? t.ty : null;
      let footY = ty != null ? (ty + (t.th || 1)) * TSZ : (cp.splitY != null ? cp.splitY + TSZ : b.y - MT + b.h);
      const o = { canvas: crop(cp.c, b), x: b.x - ML, y: b.y - MT, w: b.w, h: b.h, footY, splitY: cp.splitY, kind: t.k || 'obj', key: t.key || null };
      if (tx != null) o.tile = { x: tx, y: ty, w: t.tw || 1, h: t.th || 1 };
      const flat = FLAT_KEYS.has(o.kind + ':' + o.key) || (o.y >= footY - TSZ && o.h <= 24);
      o.layer = flat ? 'flat' : 'stand';
      objs.push(o);
    }
    // 上層に残ったもの(外壁の胸壁など、物体として切り分けられない上層の絵)
    if (m.canvasU) { const b = bbox(m.canvasU); if (b) objs.push({ canvas: crop(m.canvasU, b), x: b.x, y: b.y, w: b.w, h: b.h, footY: null, splitY: null, kind: 'upperResidue', key: null, layer: 'upper' }); }
    return { ground: gcv, objs, err, lights: (m._lights || []).map(l => ({ x: l[0], y: l[1], r: l[2], color: l[3] })) };
  }

  // ---------- 歩行シート ----------
  const CW = 160, CH = 176, OX = 56, OY = 112; // 1コマ描画用:タイル左上を (OX,OY) に
  const DIRS = ['down', 'left', 'right', 'up'];
  function sheetFrom(drawFn) {
    const frames = [];
    for (const d of DIRS) for (let p = 0; p < 3; p++) { const c = nc(CW, CH); const g = noShadow(c.getContext('2d')); try { drawFn(g, d, p * 150 + 1); } catch (e) { } frames.push(c); }
    let bx0 = 1e9, by0 = 1e9, bx1 = -1;
    for (const c of frames) { const b = bbox(c); if (!b) continue; bx0 = Math.min(bx0, b.x); by0 = Math.min(by0, b.y); bx1 = Math.max(bx1, b.x + b.w); }
    if (bx1 < 0) return null;
    const cx = OX + 24; let half = Math.max(24, cx - bx0, bx1 - cx); half = Math.ceil(half / 2) * 2;
    const top = Math.min(by0, OY), fw = half * 2, fh = OY + 48 - top;
    const sh = nc(fw * 3, fh * 4); const sg = sh.getContext('2d');
    frames.forEach((c, i) => { const col = i % 3, row = (i / 3) | 0; sg.drawImage(c, cx - half, top, fw, fh, col * fw, row * fh, fw, fh); });
    return { canvas: sh, fw, fh };
  }
  const MVPAT = [150 * 0, 150 * 1, 150 * 2];
  function eventSheet(e) {
    const ev = Object.assign({}, e, { spr: Object.assign({}, e.spr), mark: null, gone: false, alpha: undefined });
    return sheetFrom((g, d, now) => { ev.dir = d; ev.mv = { fx: 0, fy: 0, tx: 0, ty: 0, t0: 0, dur: 1 }; drawEvent(g, ev, OX, OY, now); });
  }
  function partySheet(id) { return sheetFrom((g, d, now) => drawPartyChar(g, id, d, OX, OY, true, now)); }

  // ---------- 台詞の取り出し ----------
  const SAFE_CALLS = new Set(['say', 'fixDir', 'fmt', 'propText', 'partyHas', 'phase', 'elderLine', 'kingLine', 'houseLine', 'String', 'barrierMsg', 'talk', 't', 'text', 'txt', 'join', 'replace', 'map', 'includes', 'slice', 'fmSignText']);
  function stripStrings(src) { return src.replace(/`(?:\\[\s\S]|\$\{[^}]*\}|[^`\\])*`/g, '""').replace(/'(?:\\.|[^'\\])*'/g, '""').replace(/"(?:\\.|[^"\\])*"/g, '""'); }
  function isSafeAct(fn) {
    if (typeof fn !== 'function') return false;
    const s = stripStrings(fn.toString());
    const calls = [...s.matchAll(/([A-Za-z_$][\w$]*)\s*\(/g)].map(x => x[1]).filter(n => !['async', 'function', 'if', 'return', 'await'].includes(n));
    return calls.length > 0 && calls.includes('say') && calls.every(n => SAFE_CALLS.has(n));
  }
  async function captureSay(fn, arg) {
    const got = []; const orig = window.say;
    window.say = function (t, o) { got.push(typeof t === 'string' ? t : String(t)); return Promise.resolve(); };
    try { await Promise.race([Promise.resolve(fn(arg)), new Promise(r => setTimeout(r, 300))]); } catch (e) { got.push('[ERROR ' + e + ']'); }
    finally { window.say = orig; }
    return got;
  }
  // ---------- 床を踏んだときの移動先(transfer を差し替えて tileTouch を試す) ----------
  async function probeTransfers(m) {
    const out = [];
    const keep = { transfer: window.transfer, say: window.say, confirmYN: window.confirmYN, castleGate: window.castleGate, wait: window.wait, se: window.se, toast: window.toast };
    const cand = [];
    for (let y = 0; y < m.h; y++) for (let x = 0; x < m.w; x++) { const t = tAt(m, x, y); if (isWarpTile(x, y) || t === T.STAIRU || t === T.STAIRD) cand.push([x, y]); }
    for (const [x, y] of cand) {
      let to = null; const lines = [];
      window.transfer = async (id, tx, ty, dir) => { to = { map: id, x: tx, y: ty, dir }; };
      window.say = async (t) => { lines.push(String(t)); };
      window.confirmYN = async () => true; window.castleGate = async () => true; window.wait = async () => { }; window.se = () => { }; window.toast = () => { };
      const savedPL = { x: PL.x, y: PL.y, dir: PL.dir };
      try { CUR = m; await Promise.race([tileTouch(x, y), new Promise(r => setTimeout(r, 400))]); } catch (e) { lines.push('[ERROR ' + e + ']'); }
      CUR = m; PL.x = savedPL.x; PL.y = savedPL.y; PL.dir = savedPL.dir; PL.mv = null;
      if ((to || lines.length) && (lines.length || PASS.has(tAt(m, x, y)) || tAt(m, x, y) === T.DOOR)) out.push({ x, y, to, lines });
    }
    Object.assign(window, keep);
    return out;
  }

  window.EXP = { renderMap, bbox, crop, nc, eventSheet, partySheet, sheetFrom, isSafeAct, captureSay, probeTransfers, noShadow };
})();
