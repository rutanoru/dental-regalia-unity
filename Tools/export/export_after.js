// 主を 鎮めた 後の 迷宮の 絵(坑道の 溶岩は 赤へ、沼神殿の 水は 澄む。TK dungeon2.js liqTint / liqLight / furnace)
//   ふつうの 書き出し(.work/maps/<id>/map.json)の 出来事は そのまま 使い、地面・物・灯り・仕掛けの 絵だけ 描き直して <id>_after に 置く。
// 使い方: NODE_PATH=$(npm root -g) node export_after.js && python3 pack_drmp.py D3_0_after …
'use strict';
const path = require('path'), fs = require('fs');
const { chromium } = require('playwright');
const { boot, mkdirp } = require('./lib');
const WORK = path.join(__dirname, '.work', 'maps');
const LIST = [['D3', 'boss3', '5'], ['D4', 'boss4', '7']];
(async () => {
  const b = await chromium.launch(); const errs = []; const p = await boot(b, errs);
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) await p.addScriptTag({ path: path.join(__dirname, f) });
  await p.evaluate(() => SIM.run());
  const png = u => Buffer.from(u.split(',')[1], 'base64');
  const only = process.argv[2];
  const one = async (id, st, flag) => {
    const src = path.join(WORK, id, 'map.json'); if (!fs.existsSync(src)) { console.log('無い', id); return; }
    const r = await p.evaluate(([id, st, flag]) => EXPM.exportMap(id, st, [{ label: st, snap: st, step: +st }], { after: [flag] }), [id, st, flag]);
    const j = JSON.parse(fs.readFileSync(src, 'utf8'));
    const same = j.pass === r.pass && JSON.stringify(j.tiles) === JSON.stringify(r.tiles) && j.objects.length === r.objects.length;
    const o = path.join(WORK, id + '_after'); mkdirp(o);
    fs.writeFileSync(path.join(o, 'ground.png'), png(r.groundPNG)); fs.writeFileSync(path.join(o, 'atlas.png'), png(r.atlasPNG));
    if (r.mechPNG) fs.writeFileSync(path.join(o, 'mech.png'), png(r.mechPNG));
    if (r.floodPNG) for (const [k, u] of Object.entries(r.floodPNG)) fs.writeFileSync(path.join(o, 'flood_' + k + '.png'), png(u));
    j.objects = r.objects; j.lights = r.lights; if (r.mech) j.mech = r.mech;
    fs.writeFileSync(path.join(o, 'map.json'), JSON.stringify(j));
    console.log(id, '通行・升・物の数が 前と 同じ:', same, 'objs', r.objects.length, r.err || '');
  };
  for (const [d, flag, st] of LIST) for (let i = d === 'D3' ? 1 : 0; i < 4; i++) if (!only || only === d + '_' + i) await one(d + '_' + i, st, flag); // D3_0 は 溶岩が 無く 同じ 絵
  // 黒い 月の 間の 平原(王都の まわり。麦が 青いまま 立ち枯れる。TK fieldmark.js wheat)
  if (!only || only === 'F0') await one('F0', '0', 'fall');
  if (errs.length) console.log('page errors', errs.slice(0, 3)); await b.close();
})();
