// サイドストーリーの 人の 立ち位置(TK の extraEvents → findSpot を 一人ずつ 動かした 結果)→ ss_place.json
'use strict';
const fs = require('fs');
const { boot } = require('./rec_lib');
(async () => {
  const { b, p } = await boot();
  const r = await p.evaluate(() => {
    rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true; S.step = 12;
    const N = SIDESTORY.NPCD; const keep = N.map(d => d.show); const out = {};
    for (const d of N) {
      for (const r of (d.r === -1 ? [0, 1, 2, 3, 4, 5, 6, 7] : [d.r])) {
        N.forEach((o, i) => { o.show = o === d ? () => true : () => false; });
        const ev = buildEvents(getMap('T' + r)); const e = ev.find(x => x.ss === d.key || (x.opts && x.opts.ss === d.key));
        out[d.key + (d.r === -1 ? '@' + r : '')] = e ? { x: e.x, y: e.y, kind: e.spr && e.spr.kind, dir: e.dir } : null;
      }
    }
    N.forEach((o, i) => o.show = keep[i]);
    return out;
  });
  fs.writeFileSync('ss_place.json', JSON.stringify(r, null, 1));
  console.log(JSON.stringify(r));
  await b.close();
})();
