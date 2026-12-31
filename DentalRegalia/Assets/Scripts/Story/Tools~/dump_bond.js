'use strict';
const fs = require('fs');
const { boot } = require('./rec_lib');
(async () => {
  const { b, p } = await boot();
  const r = await p.evaluate(() => {
    const fns = [];
    rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true;
    // 関数の 文:has(x) の 真と 偽で 2通り 評価する(nm は もとの 名前。つけた 名前は Unity が 置きかえる)
    const evalFn = (f, path) => { const src = f.toString(); const m = /has\('(\w+)'\)/.exec(src); const keep = S.party.slice();
      try {
        // ciel・lux の 6段目:ルクスと シエルが そろった とき 一度だけ 足す 一枚(89_side3 HIDE)
        if (/s2_hide/.test(src)) { const v = f(), ot = path.indexOf('ciel') >= 0 ? 'lux' : 'ciel', B0 = NKD.bondLv; S.party = ['hero', ot]; S.mem[ot] = S.mem[ot] || {}; NKD.bondLv = () => 10; const w = f(); NKD.bondLv = B0; delete S.flags.s2_hide; if (w.length !== v.length + 1) throw new Error('hide'); return { v, hide: { has: ot, bl: 6, page: w[w.length - 1] } }; }
        if (!m) return { v: f() }; S.party = ['hero', m[1]]; const yes = f(); S.party = ['hero']; const no = f(); return { has: m[1], yes, no }; } finally { S.party = keep; } };
    const ser = (v, path) => { if (typeof v === 'function') { fns.push(path + ' :: ' + v.toString().slice(0, 300)); return evalFn(v, path); } if (Array.isArray(v)) return v.map((x, i) => ser(x, path + '[' + i + ']')); if (v && typeof v === 'object') { const o = {}; for (const k in v) o[k] = ser(v[k], path + '.' + k); return o; } return v; };
    const N = window.NKD;
    return { BOND: ser(N.BOND, 'BOND'), MAX: N.BOND_MAX, TALK: N.TALK, SKILLS: ser(N.BOND_SKILLS, 'SK'), SPELLS: ser(N.BOND_SPELLS, 'SP'), fns };
  });
  fs.writeFileSync('bond_dump.json', JSON.stringify(r, null, 1));
  console.log('MAX', r.MAX, 'stages', Object.entries(r.BOND).map(([k, v]) => k + ':' + v.length).join(' '), 'fns', r.fns.length);
  r.fns.slice(0, 40).forEach(f => console.log(f.slice(0, 250)));
  await b.close();
})();
