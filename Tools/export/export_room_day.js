// 砦(I6)と 最果ての村(I7)の 部屋は、初めて 入る 段階が 黒い 月の 間なので 夜の 窓で 書き出されていた。床と 壁の 絵だけ 昼の 窓で 取り直す(出来事・物は そのまま)
// 使い方: NODE_PATH=$(npm root -g) node export_room_day.js && python3 pack_drmp.py <出力された id …>
'use strict';
const path = require('path'), fs = require('fs'); const { chromium } = require('playwright'); const { boot, OUT } = require('./lib');
const WORK = path.join(__dirname, '.work', 'maps');
(async () => {
  const b = await chromium.launch(); const errs = []; const p = await boot(b, errs);
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) await p.addScriptTag({ path: path.join(__dirname, f) });
  await p.evaluate(() => SIM.run());
  const ids = JSON.parse(fs.readFileSync(OUT + '/maps/index.json', 'utf8')).maps.filter(m => /^I[67]_/.test(m.id)).map(m => m.id); const done = [], bad = [];
  for (const id of ids) {
    const j = JSON.parse(fs.readFileSync(path.join(WORK, id, 'map.json'), 'utf8')), st = String(j.firstStep);
    const r = await p.evaluate(([id, st]) => EXPM.exportMap(id, st, [{ label: st, snap: st, step: +st }], {}), [id, st]);
    const k = o => [o.x, o.y, o.w, o.h, o.layer, o.key].join();
    if (r.pass !== j.pass || JSON.stringify(r.objects.map(k)) !== JSON.stringify(j.objects.map(k))) { bad.push(id); continue; }
    fs.writeFileSync(path.join(WORK, id, 'ground.png'), Buffer.from(r.groundPNG.split(',')[1], 'base64')); done.push(id);
  }
  console.log('ちがった 物:', bad.join(' ') || 'なし'); console.log(done.join(' ')); if (errs.length) console.error(errs.filter(e => !/readback/.test(e)).slice(0, 3)); await b.close();
})();
