// 戦闘の 味方の 絵(横向き)を TK から 取る(画面と音担当)。TK の ファイルは 変えない。
//   node export_sv.js && python3 -I pack_textures.py
// 出力: Resources/TK/sv/<id>.png … 6人 = img/gen/sv_*(64px・9列×6行。ソルトは 起動時に 頭の てっぺんを 描き足した 後の 物)、
//        kid_hero / kid_ganz = img/kid/*_sv、仲間モンスター 8体 = nk_hi.png の 左向き 1行(128px×3)、vice = 歩行の 左向き 1行(64px×3)
//       Assets/Tests/Battle/tk_sv.json … TK の drawSV に 渡した 結果(どの コマを どこへ 描いたか)と 立ち位置。SvMotionTests が 照らす
'use strict';
const fs = require('fs'), path = require('path');
const { launch, writeDataURL, mkdirp, OUT } = require('./lib');
(async () => {
  const { b, p, errs } = await launch();
  const r = await p.evaluate(async () => {
    const MONS = Object.keys(NKD.ART), HUM = ['hero', 'rin', 'ganz', 'salt', 'nox', 'masha'], all = [...HUM, ...MONS, 'vice'];
    for (const id of all) if (!S.mem[id] || !S.mem[id].eq) joinParty(id, 30);
    const url = (im, sx, sy, w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; c.getContext('2d').drawImage(im, sx, sy, w, h, 0, 0, w, h); return c.toDataURL(); };
    const load = src => new Promise((ok, ng) => { const im = new Image(); im.onload = () => ok(im); im.onerror = ng; im.src = src; });
    BT.r = 0; BT.won = false; BT.finalPhase = false;
    // 描く 命令を 書きとめる 偽の 画板
    const rec = () => { const o = { ops: [] }; return { o, g: new Proxy({}, { get: (_, k) => (...a) => { if (k === 'drawImage') { o.im = a[0]; o.ops.push(['img', ...a.slice(1)]); } else if (['translate', 'scale', 'rotate', 'ellipse', 'fillText'].includes(k)) o.ops.push([k, ...a]); return null; }, set: (_, k, v) => { if (k === 'globalAlpha' || k === 'filter') o.ops.push([k, v]); return true; } }) }; };
    S.party = ['hero', 'rin', 'ganz', 'salt'];
    const m0 = S.mem.salt; { const q = rec(); drawSV(q.g, Object.assign({}, m0, { _mo: null }), 0, 0, 0); } // ソルトの 手直しを 走らせる
    const img = {}, cases = [], states = [];
    for (const h of HUM) img[h] = url(MV.img['sv_' + h], 0, 0, 576, 384);
    for (const h of ['hero', 'ganz']) img['kid_' + h] = url(await load(`img/kid/kid${h}_sv.png`), 0, 0, 576, 384);
    const hi = await load('img/gen/nk_hi.png'); for (const k of MONS) img[k] = url(hi, NKD.ART[k] * 384, 128, 384, 128);
    { const q = rec(); drawSV(q.g, Object.assign({}, S.mem.vice, { _mo: null }), 0, 0, 0); img.vice = url(q.o.im, 0, 64, 192, 64); }
    const run = (id, m, now) => { const q = rec(); drawSV(q.g, m, 500, 300, now); return q.o.ops; };
    const one = (key, id) => {
      for (const mo of Object.keys(SVM)) for (const [t, now] of [[30, 1000], [130, 1170], [260, 1330], [420, 1490], [640, 1760], [900, 5230]]) {
        const m = Object.assign(S.mem[id], { hp: 1, _mo: { id: SVM[mo], t0: now - t, until: now + 1e6, fwd: false } });
        cases.push([key, mo, t, now, run(id, m, now)]);
      }
    };
    for (const id of all) one(id, id);
    S.flags.kid = true; for (const id of ['hero', 'ganz']) one('kid_' + id, id); S.flags.kid = false;
    // 場の 光を 塗った 後の 色(hero・rin。[場, 人, x, y, 元 r,g,b, 塗った r,g,b])
    const tint = []; const K0 = CUR;
    for (const [rg, key] of [[3, 'F3'], [5, 'F5']]) for (const id of ['hero', 'rin']) {
      CUR = { id: 'F' + rg, kind: 'field', r: rg }; BT.r = rg; const q = rec(); drawSV(q.g, Object.assign({}, S.mem[id], { _mo: null }), 0, 0, 0);
      const px = im => { const c = document.createElement('canvas'); c.width = 576; c.height = 384; const g = c.getContext('2d'); g.drawImage(im, 0, 0); return g.getImageData(0, 0, 576, 384).data; }, a = px(MV.img['sv_' + id]), b = px(q.o.im); let n = 0;
      for (let y = 1; y < 384; y += 7) for (let x = 3; x < 576; x += 41) { const i = (y * 576 + x) * 4; if (a[i + 3] === 255 && n < 60) { n++; tint.push([key, id, x, y, a[i], a[i + 1], a[i + 2], b[i], b[i + 1], b[i + 2]]); } }
    } CUR = K0; BT.r = 0;
    // 姿の 選び方
    const M = S.mem.hero, mx = mhp(M);
    for (const won of [false, true]) for (const hp of [0, 1, Math.floor(mx / 4), Math.ceil(mx / 4) + 1, mx]) for (const st of ['', 'sleep', 'paralyze', 'poison', 'silence']) for (const d of [false, true]) for (const mo of ['', 'swing', 'old']) {
      BT.won = won; const m = Object.assign({}, M, { hp, st: st ? { [st]: 2 } : {}, defend: d, _mo: mo ? { id: SVM.swing, t0: 0, until: mo === 'old' ? 50 : 500 } : null });
      states.push([hp, mx, st, d, won, mo, Object.keys(SVM)[svCurMotion(m, 100)]]);
    } BT.won = false;
    // 立ち位置(足もと = p.y + 64)。広い 画面の 寄せは 外して 816 の 座標で
    const lay = [], P0 = PORT, W0 = SW; const groups = [['hero'], ['hero', 'rin'], ['hero', 'rin', 'ganz'], ['hero', 'rin', 'salt'], ['hero', 'rin', 'ganz', 'salt'], ['hero', 'rin', 'salt', 'nox'], ['rin', 'salt', 'hero', 'ganz'], ['hero', 'ganz', 'rin', 'salt']];
    for (const [nm, port, tch, w] of [['pc', false, false, 816], ['touch', false, true, 816], ['port', true, true, 816], ['wide', false, false, 1110], ['touchwide', false, true, 1350]]) for (const gr of groups) {
      PORT = port; SW = w; document.body.classList.toggle('tch', tch && !port); S.party = gr.slice(); BT.en = [mkEnemy(GD.BOSSES[1], 1)]; BT.ap = null; BT._vw = 816; layoutEnemies();
      lay.push([nm, w, gr, BT.ap.map(q => [q.x, q.y + 64])]);
    } PORT = P0; SW = W0;
    return { img, fx: { face: SV_FACE, svm: SVM, air: Object.fromEntries(Object.entries(VIS.AIR).map(([k, v]) => [k, [v.glow, v.ga, v.shade]])), tint, cases, states, lay } };
  });
  await b.close();
  for (const [k, u] of Object.entries(r.img)) writeDataURL('sv/' + k + '.png', u);
  const f = path.join(OUT, '../../Tests/Battle/tk_sv.json'); mkdirp(path.dirname(f));
  fs.writeFileSync(f, '{' + Object.entries(r.fx).map(([k, v]) => JSON.stringify(k) + ':' + (Array.isArray(v) ? '[\n' + v.map(x => JSON.stringify(x)).join(',\n') + '\n]' : JSON.stringify(v))).join(',\n') + '}\n');
  console.log('絵', Object.keys(r.img).join(' '), ' 例', r.fx.cases.length, r.fx.states.length, r.fx.lay.length, 'errs', errs.slice(0, 3));
  for (const l of r.fx.lay) console.log(JSON.stringify(l));
})().catch(e => { console.error(e); process.exit(1); });
