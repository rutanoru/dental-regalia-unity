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
  // 改修後のフィールド: 迷宮・塔の入口(VIS.icon)と、森の木(nakama.js forest の treeSpr。1.5 倍で貼る)、とても大きい目印を、立つ物として分ける
  function installField(m) {
    m._G = null; m._it = null; if (window.VIS && VIS.bake) delete VIS.bake[m.r];
    window.__noBake = 1; // 焼いた絵(img/fld)を使わず、その場で描かせる
    if (window.VIS && VIS.icon) patchProp(VIS, 'icon', orig => function (g, o, px, py, mm) {
      if (!CAP.on || CAP.suppress || !/^(dun|tower)Icon$/.test(o.type)) return orig.apply(this, arguments);
      const type = o.type === 'dunIcon' ? 'dungeon' : 'tower', id = type + o.x + ',' + o.y;
      if (g.__up || CAP.seen.has(id)) return true;
      const [c, q] = newCapCanvas(); q.__up = 1; const r = orig.call(this, q, o, px, py, mm); q.__up = 0;
      if (r === false) return false;
      CAP.seen.add(id); CAP.caps.push({ c, splitY: null, tag: { k: 'icon', key: type + '_' + o.r, tx: o.x, ty: o.y, tw: type === 'tower' ? 1 : 2, th: 2 } });
      // 足もとの影だけは地面へ
      const cx = px + (type === 'tower' ? 24 : 48), by = py + 96, k = type === 'tower' ? 0.5 : 1;
      const l = g.createRadialGradient(0, 0, 10, 0, 0, 100); l.addColorStop(0, 'rgba(8,6,14,0.62)'); l.addColorStop(0.6, 'rgba(8,6,14,0.34)'); l.addColorStop(1, 'rgba(8,6,14,0)');
      g.save(); g.translate(cx + 12 * k, by - 2); g.scale(1.25 * k, 0.34 * k); g.fillStyle = l; g.fillRect(-100, -100, 200, 200); g.restore();
      return true;
    });
    const P = CanvasRenderingContext2D.prototype, sprs = new Map(); CAP.trees = [];
    patchProp(P, 'drawImage', orig => function (im) {
      const n = arguments.length, a = arguments;
      if (CAP.on && !CAP.suppress && this.canvas.width === CAP.W && this.canvas.height === CAP.H && im) {
        if (n === 5 && im.width < 200 && a[3] === im.width * 1.5 && a[4] === im.height * 1.5) {
          let c = sprs.get(im); if (!c) { c = nc(Math.round(a[3]), Math.round(a[4])); orig.call(c.getContext('2d'), im, 0, 0, c.width, c.height); sprs.set(im, c); }
          CAP.trees.push({ canvas: c, x: a[1], y: a[2], w: c.width, h: c.height, footY: a[2] + a[4], key: 'tree' }); return;
        }
        if (n === 9 && sprs.has(im) && a[7] === im.width * 1.5) return; // 人より前の層の 同じ木
        if (n === 9 && a[1] === 96 && a[2] === 48 && a[3] === 48 && a[7] === 48 && im === TL('wB')) {
          let c = sprs.get('palm'); if (!c) { c = nc(48, 48); orig.call(c.getContext('2d'), im, 96, 48, 48, 48, 0, 0, 48, 48); sprs.set('palm', c); }
          CAP.trees.push({ canvas: c, x: a[5], y: a[6], w: 48, h: 48, footY: a[6] + 46, key: 'palm' }); return;
        }
      }
      return orig.apply(this, arguments);
    });
  }
  // とても大きい目印(nakama.js BIG: 1 精霊樹・4 大枯れ木・7 魔城)。地面の絵はそのまま残り(板の後ろに隠れる)、同じ絵を板で立てる
  function bigMark(m) {
    const mk = () => { const c = nc(CAP.W, CAP.H); return [c, noShadow(c.getContext('2d'))]; }, S1 = Math.sin;
    if (m.r === 4) {
      const [c, g] = mk(), x = 21.5 * TSZ, y = 12.8 * TSZ, im = VIS.treeSpr('dead', ['#1c1a1e', '#40383c', '#8a7c78'], 5.2, 3), w = im.width * 1.5, h = im.height * 1.5;
      g.drawImage(im, Math.round(x - w / 2), Math.round(y - h), w, h); return { c, footY: y, key: 'big_4' };
    }
    if (m.r === 1) {
      const [c, g] = mk(), cx = 10 * TSZ, by = 9.2 * TSZ, col = ['#2c1c12', '#4a3020', '#6e4a30', '#94683f', '#b98a56'];
      for (let i = 0; i < 9; i++) { const a = (i - 4) / 4, x = cx + a * 34; g.strokeStyle = col[1]; g.lineWidth = 15 - Math.abs(a) * 5; g.lineCap = 'round'; g.beginPath(); g.moveTo(cx + a * 20, by - 90); g.quadraticCurveTo(x, by - 30, cx + a * 118, by + 2 - (1 - Math.abs(a)) * -8); g.stroke(); g.strokeStyle = col[i < 5 ? 3 : 2]; g.lineWidth = 5; g.beginPath(); g.moveTo(cx + a * 20 - 3, by - 92); g.quadraticCurveTo(x - 3, by - 33, cx + a * 114 - 2, by - 2); g.stroke(); }
      g.fillStyle = col[1]; g.beginPath(); g.moveTo(cx - 40, by - 14); g.lineTo(cx - 27, by - 180); g.lineTo(cx + 27, by - 180); g.lineTo(cx + 40, by - 14); g.fill();
      for (let i = 0; i < 11; i++) { g.strokeStyle = col[i < 3 ? 4 : i < 6 ? 3 : i < 8 ? 2 : 0]; g.lineWidth = 4; g.beginPath(); g.moveTo(cx - 34 + i * 6.8, by - 8); g.quadraticCurveTo(cx - 24 + i * 5 + S1(i * 2) * 6, by - 90, cx - 25 + i * 5, by - 180); g.stroke(); }
      for (const [y, a, b, k] of [[38, 15, 24, '#160e0a'], [34, 10, 18, '#e8ffb0'], [30, 6, 12, '#ffffff']]) { g.fillStyle = k; g.beginPath(); g.ellipse(cx, by - y, a, b, 0, 0, 6.29); g.fill(); }
      VIS.canopy(g, cx, by - 205, 178, 112); return { c, footY: by, key: 'big_1' };
    }
    if (m.r === 7 && m.castle && CAP.keepSrc) {
      const [c, g] = mk(), R = (q, x, y, w, h, k) => { q.fillStyle = k; q.fillRect(x, y, w, h); }, poly = (q, a, k) => { q.fillStyle = k; q.beginPath(); for (let i = 0; i < a.length; i += 2) q[i ? 'lineTo' : 'moveTo'](a[i], a[i + 1]); q.closePath(); q.fill(); };
      const y = m.castle.y * TSZ - 24; Function('R', 'poly', 'hash2', CAP.keepSrc + ';return darkKeep')(R, poly, hash2)(g, (m.castle.x + 1) * TSZ, y); return { c, footY: y, key: 'big_7' };
    }
    return null;
  }
  // 地面に焼いた色(VIS.bakeTone の掛け算)を、分けた物にも掛ける
  function toneCanvas(c, col) { const o = nc(c.width, c.height), g = o.getContext('2d'); g.fillStyle = col; g.fillRect(0, 0, o.width, o.height); g.globalCompositeOperation = 'multiply'; g.drawImage(c, 0, 0); g.globalCompositeOperation = 'destination-in'; g.drawImage(c, 0, 0); return o; }
  function uninstall() { CAP.on = false; CAP.suppress = false; while (restores.length) restores.pop()(); window.__noBake = 0; }

  const FLAT_KEYS = new Set(['prop:rails', 'prop:dock', 'prop:lily', 'prop:plaque', 'mark:wheat', 'mark:icehole', 'mark:fumarole', 'mark:fring']);
  // 1枚のマップを書き出し用に描き直す
  // 寝台などの、上から見た絵の物(Unity の MapBuilder.Lying が寝かせる)。半透明の影で絵の枠が広がらないように、濃い画素だけで切り抜く
  const LIE = new Set(['bed', 'bedC', 'pallet', 'bunk', 'cot', 'bedScreen']);
  function trim(o) {
    const c = o.canvas, d = c.getContext('2d').getImageData(0, 0, c.width, c.height).data; let x0 = 1e9, y0 = 1e9, x1 = -1, y1 = -1;
    for (let y = 0; y < c.height; y++) for (let x = 0; x < c.width; x++) if (d[(y * c.width + x) * 4 + 3] >= 128) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
    if (x1 < 0) return; const n = nc(x1 - x0 + 1, y1 - y0 + 1); n.getContext('2d').drawImage(c, -x0, -y0); o.canvas = n; o.x += x0; o.y += y0; o.w = n.width; o.h = n.height;
  }
  // 療養の寝台のついたては、寝台と重なっているので別の物として描く(ついたて有り・無しの絵の差)
  function splitScreens(m) {
    if (typeof FDEF !== 'object' || !FDEF.bedC || !m.furn) return;
    if (!FDEF.bedScreen) FDEF.bedScreen = { w: 1, h: 2, d: (g, x, y, o) => {
      const mk = scr => { const c = nc(120, 200), q = c.getContext('2d'); FDEF.bedC.d0(q, 24, 60, { ...o, screen: scr }); return c; }, A = mk(true), B = mk(false), qa = A.getContext('2d'), a = qa.getImageData(0, 0, 120, 200), b = B.getContext('2d').getImageData(0, 0, 120, 200).data;
      for (let i = 0; i < b.length; i += 4) if (a.data[i + 3] < 200 || (a.data[i] === b[i] && a.data[i + 1] === b[i + 1] && a.data[i + 2] === b[i + 2] && a.data[i + 3] === b[i + 3])) a.data[i + 3] = 0;
      qa.putImageData(a, 0, 0); g.drawImage(A, x - 24, y - 60); } };
    FDEF.bedC.d0 = FDEF.bedC.d0 || FDEF.bedC.d;
    for (const f of m.furn.slice()) if (f.k === 'bedC' && f.o && f.o.screen) { m.furn.push({ ...f, k: 'bedScreen', o: { c: f.o.c } }); f.o.screen = false; }
  }
  function renderMap(m) {
    splitScreens(m);
    const W = m.w * TSZ, H = m.h * TSZ;
    m.canvas = null; m.canvasU = null; m.animDraw = null; m.ambient = null; delete m._dec;
    install(m); if (m.kind === 'field') installField(m);
    let tone = null; if (window.VIS && VIS.bakeTone) patchProp(VIS, 'bakeTone', orig => function (mm, c) { if (mm === m) tone = c; return orig.apply(this, arguments); });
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
    const caps = CAP.caps.slice(), trees = CAP.trees || []; CAP.trees = null; uninstall();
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
      if (LIE.has(o.key)) trim(o);
      objs.push(o);
    }
    if (m.kind === 'field') {
      for (const t of trees) objs.push({ canvas: t.canvas, x: Math.round(t.x), y: Math.round(t.y), w: t.w, h: t.h, footY: Math.round(t.footY), splitY: null, kind: 'tree', key: t.key, layer: 'stand' });
      const bg = bigMark(m); if (bg) { const b = bbox(bg.c); if (b) objs.push({ canvas: crop(bg.c, b), x: b.x, y: b.y, w: b.w, h: b.h, footY: Math.round(bg.footY), splitY: null, kind: 'mark', key: bg.key, layer: 'stand' }); }
      m.canvasU = null; // 残りは山と木の上側で、地面の絵にも同じものがある(TK が人の手前に重ねるための写し)
    }
    if (tone) { const T = new Map(); for (const o of objs) { let c = T.get(o.canvas); if (!c) T.set(o.canvas, c = toneCanvas(o.canvas, tone)); o.canvas = c; } }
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

  window.EXP = { CAP, renderMap, bbox, crop, nc, eventSheet, partySheet, sheetFrom, isSafeAct, captureSay, probeTransfers, noShadow };
})();
