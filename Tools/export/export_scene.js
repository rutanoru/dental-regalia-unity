// TK の挿絵のうち、写真の絵(img/scene/*.jpg)が無く その場で描いている場面(nakama.js VIS.PAINT)を Resources/TK/scene/<key>.jpg に書き出す。
// 写真の絵は img/scene/*.jpg をそのまま置き、pack_textures.py で詰める。使い方: node export_scene.js
'use strict';
const fs = require('fs'), path = require('path'); const { launch, OUT } = require('./lib');
(async () => {
  const { b, p, errs } = await launch();
  const r = await p.evaluate(() => { const o = {}, pt = VIS.PT; for (const k of Object.keys(VIS.PAINT)) { if (VIS.ART[k] || k === 'dark' || /^bd:/.test(k)) continue; const c = pt.mk(); try { VIS.PAINT[k](c.getContext('2d')); const n = document.createElement('canvas'); n.width = c.width; n.height = c.height; n.getContext('2d').drawImage(c, 0, 0); o[k] = { w: c.width, h: c.height, pos: (VIS.POS || {})[k], url: n.toDataURL('image/jpeg', 0.92) }; } catch (e) { o[k] = { err: String(e) }; } } return o; });
  const dir = path.join(OUT, 'scene'); fs.mkdirSync(dir, { recursive: true });
  for (const [k, v] of Object.entries(r)) { if (v.url) fs.writeFileSync(path.join(dir, k.replace('s:', '') + '.jpg'), Buffer.from(v.url.split(',')[1], 'base64')); console.log(k, v.w, v.h, v.pos, v.err || ''); }
  // 花の泉(裏 U4)の 動かない 部分だけ(波紋・のぼる光・まわりの光は World/WorldSpring.cs が動かす)
  const u = await p.evaluate(() => { S.step = 18; setMap('U4', 18, 20, 'down'); const c = document.createElement('canvas'); c.width = 104; c.height = 64; const g = c.getContext('2d'), P = {}, L = (t, k) => t[k];
    // 波紋(stroke)・足す光(lighter)・まわりの光(fillRect)を 描かせない
    const w = new Proxy(g, { get(t, k) { if (k === 'stroke' || k === 'fillRect') return () => { }; if (k === 'fill') return () => { if (t.globalCompositeOperation !== 'lighter') t.fill(); }; const v = t[k]; return typeof v === 'function' ? v.bind(t) : v; }, set(t, k, v) { t[k] = v; return true; } });
    drawEvent(w, { spr: { type: 'glow', col: '150,215,255' }, x: 0, y: 0 }, 52 - 24, 32 - 26, 0); return c.toDataURL('image/png'); });
  fs.writeFileSync(path.join(OUT, 'deco', 'u4_spring.png'), Buffer.from(u.split(',')[1], 'base64'));
  if (errs.length) console.log('page errors', errs.slice(0, 3));
  await b.close();
})();
