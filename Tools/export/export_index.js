// 全マップの一覧(id・名前・種類・大きさ)を maps/index.json に書き出す。絵は描かない(getMap のみ)
'use strict';
const fs = require('fs'); const path = require('path');
const { launch, OUT, writeJSON } = require('./lib');
(async () => {
  const { b, p, errs } = await launch();
  const list = await p.evaluate(() => {
    const ids = [];
    for (let r = 0; r < 8; r++) ids.push('F' + r);
    for (let r = 0; r < 8; r++) { ids.push('T' + r); for (const bd of getMap('T' + r).blds) ids.push('I' + r + '_' + bd.type); }
    for (let r = 0; r <= 9; r++) for (let f = 0; f < dunFloors(r); f++) ids.push('D' + r + '_' + f);
    ['U0', 'U1', 'U2', 'U3', 'U4', 'U5', 'K1', 'K2', 'K3', 'K0', 'I0_s2q', 'I0_s2m', 'I0_s2c'].forEach(i => ids.push(i));
    const out = [];
    for (const id of [...new Set(ids)]) { try { const m = getMap(id); out.push({ id, got: m.id, name: m.name, kind: m.kind, role: m.role || m.type || null, region: m.r, w: m.w, h: m.h }); } catch (e) { out.push({ id, error: String(e) }); } }
    return out;
  });
  const dir = path.resolve(OUT, '../../StreamingAssets/tk/maps'); const done = new Set(fs.existsSync(dir) ? fs.readdirSync(dir).filter(f => f.endsWith('.drmp')).map(f => f.slice(0, -5)) : []);
  list.forEach(m => { m.exported = done.has(m.id); m.pack = 'tk/maps/' + m.id + '.drmp'; });
  writeJSON('maps/index.json', { note: 'TK の全マップ(getMap で生成できるもの)。name は場所の名前(セーブ・メニュー用)。exported=true は StreamingAssets/<pack> を書き出し済み。U*=王城地下(裏)、K*=禁裏の森(幼少期)。', maps: list });
  console.log(list.length, 'maps;', list.filter(m => m.error).length, 'errors'); console.log(list.map(m => m.id + ':' + m.kind + ':' + m.w + 'x' + m.h).join(' '));
  console.log('page errors:', errs.length ? errs.slice(0, 5).join('\n') : 'none'); await b.close();
})();
