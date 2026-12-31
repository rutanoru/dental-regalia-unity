// 結末で 白百合の 髪飾りを 持って いる 時(shinen.js:516 / nakama.js:5800 PIN)
const { boot, record } = require('./rec_lib'); const fs = require('fs');
(async () => { const { b, p } = await boot(); const out = {};
 await p.evaluate(j => { S = JSON.parse(j); SCENE = 'map'; setMap('T0', 11, 20, 'up'); }, fs.readFileSync('state_s17b.json', 'utf8'));
 const d8 = await p.evaluate(() => { for (let k = 0; k < 12; k++) { let m; try { m = getMap('D8_' + k); } catch (e) { break; } if (m && m.bossAt) return { id: m.id, x: m.bossAt.x, y: m.bossAt.y + 1 }; } });
 for (const [k, on] of [['pin0', false], ['pin1', true]]) {
  await p.evaluate(([d, on]) => { const D = SIDESTORY.D(); if (on) D.keep.hairpin = true; else delete D.keep.hairpin; setMap(d.id, d.x, d.y, 'up'); }, [d8, on]);
  const r = await record(p, 'await bossEvent(8);' + (on ? ' /*pin*/' : ' /*nopin*/'), { menu: { q: 'どうする?', plan: [0, 0, 1, 1, 2] }, keep: false }); out[k] = r.ops; console.log(k, r.ops.length); }
 fs.writeFileSync('rec_x5.json', JSON.stringify(out)); await b.close(); })();
