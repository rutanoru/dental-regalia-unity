// 物語・依頼の 小道具(TK nakama.js の spr.type 's2…': 扉・炎・灯・石碑・光の裂け目 など)を、動きの コマごと 1 枚に 並べて
// Resources/TK/chars/<key>.png に。chars/index.json の行には prop:{cols,rows,n,ms,loop,dx,dy,fx}(World/WorldCharacter.cs が読む)。node export_props.js [鍵,鍵…](鍵を書くと それだけ 出し、ほかの行は 残す)
//   dx: 絵の中心の 横のずれ(升の中央から px)/ dy: 絵の下端の、升の下端から下へのずれ(px)/ loop: くり返しの 始めのコマ / fx: 半透明の光として出す
'use strict';
const fs = require('fs'), path = require('path'); const { launch, OUT } = require('./lib');
const P = [ // [key, spr, コマ数, 1コマのms, くり返しの始め, 光か, 前置きのコマ(t0からの経過で描く)]
  ['s2fire', { type: 's2fire' }, 12, 68, 0, 1], ['s2wood', { type: 's2wood' }, 1, 0, 0, 0], ['s2cart', { type: 's2cart' }, 1, 0, 0, 0],
  ['s2lamp', { type: 's2lamp' }, 1, 0, 0, 0], ['s2lamp_on', { type: 's2lamp', on: true }, 12, 125, 0, 1], ['s2flower', { type: 's2flower' }, 1, 0, 0, 0],
  ['s2stone', { type: 's2stone' }, 1, 0, 0, 0], ['s2stone_1', { type: 's2stone', n: 1 }, 1, 0, 0, 0], ['s2egg', { type: 's2egg' }, 1, 0, 0, 0], ['s2egg_empty', { type: 's2egg', empty: true }, 1, 0, 0, 0],
  ['s2down', { type: 's2down', kind: 's_knight' }, 1, 0, 0, 0], ['s2door', { type: 's2door', open: 0 }, 11, 0, 0, 1],
  ...[0, 1, 2].flatMap(i => [false, true].map(ok => ['s2pole_' + i + (ok ? '_ok' : ''), Object.assign({ type: 's2pole', i }, ok ? { ok } : {}, i === 2 ? { fl: true } : {}), 1, 0, 0, 0])),
  ['s2_rift', { type: 's2_rift' }, 16, 110, 8, 1], ['s2_wave', { type: 's2_wave' }, 12, 68, 0, 0], ['s2_lamp', { type: 's2_lamp' }, 12, 89, 0, 1], ['s2_star', { type: 's2_star' }, 12, 94, 0, 1],
  ['s2_desk', { type: 's2_desk' }, 12, 220, 0, 1], ['s2_lily', { type: 's2_lily' }, 14, 105, 4, 0],
  ['s2_tongs', { type: 's2_tongs' }, 4, 71, 0, 0],
  // 火ばさみは ガンツの いる側から 伸びる(最後の値 = 場面の条件: gz ガンツの升、arm 腕の中の母として 寝かせて描く)
  ...[['l', 9, 10], ['r', 11, 10], ['u', 10, 9], ['d', 10, 11]].map(([d, x, y]) => ['s2_tongs_' + d, { type: 's2_tongs' }, 4, 71, 0, 0, { gz: [x, y] }]),
  ['s2arm_sel', { type: 'uraW', k: 'sel' }, 1, 0, 0, 0, { arm: 1 }],
  // 幼いころの別れの 影の魔物(kinri_story.js drawKin): 0.6 秒で 湧きあがり(0〜7 コマ目)、その後は ゆらぎ(1005ms で 1 周)を くり返す。濃さが あるので 光と同じ 半透明の材質で 出す
  ['kin_shadow', { type: 'kin', k: 'shadow' }, 20, 84, 8, 1, { sprT0: 1 }],
];
const ONLY = process.argv[2] ? process.argv[2].split(',') : null, LIST = ONLY ? P.filter(r => ONLY.includes(r[0])) : P;
(async () => {
  const { b, p, errs } = await launch(); await p.waitForTimeout(3000);
  // 絵を 読ませて おく(初めの 1 回は 読み込み前で 描かれない ことがある)
  await p.evaluate(P => { for (const [, spr, , , , , o] of P) if (o && o.arm) { const c = document.createElement('canvas'); c.width = c.height = 360; try { drawEvent(c.getContext('2d'), { x: 10, y: 10, dir: 'down', spr: Object.assign({}, spr), t0: 0, s2arm: 1 }, 156, 200, 100000); } catch (e) { console.error(e); } } }, LIST); await p.waitForTimeout(2000);
  const res = await p.evaluate(P => { const out = {}, N = 360, px = 156, py = 200; S.step = 18; setMap('T0', 22, 20, 'down');
    for (const [key, spr, n, ms, loop, fx, o] of P) { const cs = []; let x0 = N, y0 = N, x1 = 0, y1 = 0;
      for (let i = 0; i < n; i++) { const c = document.createElement('canvas'); c.width = c.height = N; const g = c.getContext('2d', { willReadFrequently: true }), s = Object.assign({}, spr); if (key === 's2door') s.open = i / 10; if (o && o.sprT0) s.t0 = 100000;
        const e = { x: 10, y: 10, dir: 'down', spr: s, t0: performance.now() - i * ms, block: false }; if (o && o.arm) e.s2arm = 1; if (o && o.gz) FOL = [{ id: 'ganz', x: o.gz[0], y: o.gz[1] }]; if (key === 's2_tongs') FOL = [{ id: 'ganz', x: 11, y: 10 }];
        drawEvent(g, e, px, py, 100000 + i * ms); const d = g.getImageData(0, 0, N, N).data; for (let y = 0; y < N; y++) for (let x = 0; x < N; x++) if (d[(y * N + x) * 4 + 3] > 8) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; } cs.push(c); }
      if (x1 < x0) { out[key] = { err: '何も描かれない' }; continue; }
      const w = x1 - x0 + 1, h = y1 - y0 + 1, cols = Math.ceil(Math.sqrt(n * h / w)) || 1, rows = Math.ceil(n / cols), a = document.createElement('canvas'); a.width = w * cols; a.height = h * rows; const g = a.getContext('2d');
      cs.forEach((c, i) => g.drawImage(c, x0, y0, w, h, i % cols * w, (i / cols | 0) * h, w, h)); out[key] = { url: a.toDataURL('image/png'), fw: w, fh: h, cols, rows, n, ms, loop, dx: (x0 + x1 + 1) / 2 - px - 24, dy: y1 + 1 - py - 48, fx, src: spr }; }
    return out; }, LIST);
  const idxF = path.join(OUT, 'chars/index.json'), idx = JSON.parse(fs.readFileSync(idxF, 'utf8')), propF = path.join(OUT, 'data/props.json'), rows = ONLY && fs.existsSync(propF) ? JSON.parse(fs.readFileSync(propF, 'utf8')) : {};
  for (const [k, v] of Object.entries(res)) { if (v.err) { console.log(k, v.err); continue; } fs.writeFileSync(path.join(OUT, 'chars', k + '.png'), Buffer.from(v.url.split(',')[1], 'base64')); const m = { cols: v.cols, rows: v.rows, n: v.n, ms: v.ms, loop: v.loop, dx: v.dx, dy: v.dy, fx: v.fx };
    idx.chars[k] = { file: 'chars/' + k, fw: v.fw, fh: v.fh, cols: v.cols, rows: v.rows, src: v.src, prop: m, usedIn: ['story'] }; rows[k] = m; console.log(k, v.fw + 'x' + v.fh, JSON.stringify(m)); }
  fs.writeFileSync(idxF, JSON.stringify(idx, null, 1)); fs.writeFileSync(propF, JSON.stringify(rows)); if (errs.length) console.log(errs[0]); await b.close();
})();
