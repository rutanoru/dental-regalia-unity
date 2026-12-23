// 迷宮の暗さ(TK dgAmbient の値)だけを .work/maps/<id>/map.json の "dg" に足す(地図を描き直さずに済ませる時用)。
// export_maps.js も同じ値を書くので、全体の書き出しでは不要。使い方: node dg_amb.js && python3 pack_drmp.py <ids>
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { boot } = require('./lib');
(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  const W = path.join(__dirname, '.work', 'maps');
  const ids = fs.readdirSync(W).filter(id => fs.existsSync(path.join(W, id, 'map.json')));
  const vals = await p.evaluate((ids) => {
    const out = {};
    for (const id of ids) {
      try {
        setMap(id, 0, 0, 'down'); const M = CUR;
        if (!M || M.kind !== 'dungeon') continue;
        const th = M.D && DGT[M.D.name] ? M.D.name : 'cave', P = DGT[th] || {}, G0 = M.dg || {};
        out[id] = { dark: G0.dark != null ? G0.dark : (P.dark || 0), dc: P.dc || '0,0,0', pr: G0.pr || P.pr || 230, th };
      } catch (e) { out[id] = { err: String(e) }; }
    }
    return out;
  }, ids);
  for (const [id, v] of Object.entries(vals)) {
    if (v.err) { console.log(id, 'ERR', v.err); continue; }
    const f = path.join(W, id, 'map.json'); const j = JSON.parse(fs.readFileSync(f, 'utf8'));
    j.dg = v; fs.writeFileSync(f, JSON.stringify(j));
    console.log(id, JSON.stringify(v));
  }
  await b.close();
})();
