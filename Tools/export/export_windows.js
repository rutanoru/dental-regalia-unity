// 部屋の 窓の 場所(TK interior.js の m.wd)を Resources/TK/scene/room_windows.json に 書く。黒い 月の 間(fall && !clear)、窓を 夜の 色に 塗り、差しこむ 光を 消すために 使う
// 使い方: NODE_PATH=$(npm root -g) node export_windows.js
'use strict';
const path = require('path'), fs = require('fs'); const { chromium } = require('playwright'); const { boot, OUT } = require('./lib');
(async () => {
  const b = await chromium.launch(); const errs = []; const p = await boot(b, errs);
  const ids = JSON.parse(fs.readFileSync(OUT + '/maps/index.json', 'utf8')).maps.filter(m => /^I/.test(m.id)).map(m => m.id);
  const r = await p.evaluate((ids) => { const o = {}; for (const id of ids) { const m = getMap(id); if (!m || !m.v2 || !m.wd) continue; const w = m.wd.filter(d => d.k === 'win').map(d => d.x); o[id] = { x: w, cold: m.sty.cold ? 1 : 0, paper: m.sty.win === 'paper' ? 1 : 0, tint: m.tint ? 1 : 0 }; } return o; }, ids);
  fs.writeFileSync(OUT + '/scene/room_windows.json', '{\n' + Object.keys(r).map(k => ' ' + JSON.stringify(k) + ':' + JSON.stringify(r[k])).join(',\n') + '\n}\n');
  console.log(ids.length, Object.keys(r).length, '窓', Object.values(r).reduce((a, v) => a + v.x.length, 0), '最多', Math.max(...Object.values(r).map(v => v.x.length)), errs.slice(0, 2)); await b.close();
})();
