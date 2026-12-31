// 物(家具など)の 絵が 変わった 地図の、床・物・灯りの 絵だけを 取り直す(出来事は そのまま)。通行が 変わったら 書かない
// 使い方: NODE_PATH=$(npm root -g) node export_objs.js <key,key…> [確かめだけの id …] && python3 pack_drmp.py <出力された id …>
//   <key> の 物が ある 部屋を すべて 取り直す。「確かめだけ」の 地図は 書かずに、前の 絵と 画素が 同じかを 見る
'use strict';
const path = require('path'), fs = require('fs'); const { chromium } = require('playwright'); const { boot, OUT } = require('./lib');
const WORK = path.join(__dirname, '.work', 'maps');
(async () => {
  const KEYS = new Set(process.argv[2].split(',')), CHK = process.argv.slice(3), read = id => JSON.parse(fs.readFileSync(path.join(WORK, id, 'map.json'), 'utf8'));
  const b = await chromium.launch(); const errs = []; let p, n = 0;
  const open = async () => { if (p) await p.close(); p = await boot(b, errs); for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) await p.addScriptTag({ path: path.join(__dirname, f) }); await p.evaluate(() => SIM.run()); };
  await open();
  const same = (id, k, u) => p.evaluate(async ([a, b]) => { const L = async u => { const i = new Image(); i.src = u; await i.decode(); const c = document.createElement('canvas'); c.width = i.width; c.height = i.height; const g = c.getContext('2d'); g.drawImage(i, 0, 0); return g.getImageData(0, 0, c.width, c.height); }; const x = await L(a), y = await L(b); if (x.width !== y.width || x.height !== y.height) return '大きさ'; let n = 0; for (let i = 0; i < x.data.length; i++) if (Math.abs(x.data[i] - y.data[i]) > 1) n++; return n; }, [u, 'data:image/png;base64,' + fs.readFileSync(path.join(WORK, id, k + '.png')).toString('base64')]);
  const ids = JSON.parse(fs.readFileSync(OUT + '/maps/index.json', 'utf8')).maps.map(m => m.id).filter(id => /^I/.test(id) && fs.existsSync(path.join(WORK, id, 'map.json')) && read(id).objects.some(o => KEYS.has(o.key))), done = [], bad = [];
  const k = o => [o.x, o.y, o.w, o.h, o.layer, o.key].join();
  for (const id of [...CHK, ...ids]) {
    if (n++ % 15 === 14) await open();
    const j = read(id), st = String(j.firstStep), r = await p.evaluate(([id, st]) => EXPM.exportMap(id, st, [{ label: st, snap: st, step: +st }], {}), [id, st]);
    const A = r.objects.filter(o => !KEYS.has(o.key)).map(k), B = j.objects.filter(o => !KEYS.has(o.key)).map(k), ok = r.pass === j.pass && JSON.stringify(A) === JSON.stringify(B);
    const g = await same(id, 'ground', r.groundPNG), a = CHK.includes(id) ? await same(id, 'atlas', r.atlasPNG) : '-';
    if (CHK.includes(id)) { console.error('確かめ', id, 'ちがう 値 床', g, '物', a, '並びと 通行', ok); continue; }
    if (!ok) { bad.push(id); continue; }
    if (g) console.error(id, '床の ちがう 値', g);
    const d = path.join(WORK, id); fs.writeFileSync(path.join(d, 'ground.png'), Buffer.from(r.groundPNG.split(',')[1], 'base64')); fs.writeFileSync(path.join(d, 'atlas.png'), Buffer.from(r.atlasPNG.split(',')[1], 'base64'));
    j.objects = r.objects; j.lights = r.lights; fs.writeFileSync(path.join(d, 'map.json'), JSON.stringify(j)); done.push(id);
  }
  console.error('書かなかった 物:', bad.join(' ') || 'なし'); console.log(done.join(' ')); console.error(errs.filter(e => !/readback/.test(e)).slice(0, 3)); await b.close();
})();
