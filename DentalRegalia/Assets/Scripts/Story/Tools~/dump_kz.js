// 交流(KZ.CH、11人 × 10段)を TK 実行後に 取り出し、関数を 条件か 評価済みの 文に 直す → kz_dump.json
'use strict';
const fs = require('fs');
const { boot } = require('./rec_lib');
(async () => {
  const { b, p } = await boot();
  const r = await p.evaluate(() => {
    rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true;
    const bad = [];
    const conv = (f, path) => {
      const s = f.toString(); let m;
      if ((m = /^\(\) => has\('(\w+)'\)$/.exec(s))) return { c: 'has', id: m[1] };
      if ((m = /^\(\) => fl\('(\w+)'\)$/.exec(s))) return { c: 'fl', k: m[1] };
      if ((m = /^\(\) => !!F\(\)\.(\w+)$/.exec(s))) return { c: 'flag', k: m[1] };
      if ((m = /^\(\) => \(S\.step \|\| 0\) >= (\d+)$/.exec(s))) return { c: 'step', n: +m[1] };
      if (s === "() => S.flags.s2_recall === 2") return { c: 'x', x: ['val', 's2_recall', 2] };
      if (s === "() => has('masha') && !kid()") return { c: 'has', id: 'masha' };
      // ほかの 仲間の 絆の 段で 変わる 文(captain 5段目・queen 4段目):条件を 1つずつ 立てて 評価する
      if ((m = /BL\('(\w+)', (\d+)\)\(\)/.exec(s))) {
        const id = m[1], n = +m[2], P0 = S.party.slice(), B0 = NKD.bondLv; const ev = (inP, lv) => { S.party = inP ? ['hero', id] : ['hero']; if (!S.mem[id]) S.mem[id] = {}; NKD.bondLv = () => lv; return f(); };
        try { return { cases: [[['and', ['has', id], ['bl', id, n]], ev(true, 10)], [['has', id], ev(true, 0)], [['bl', id, n], ev(false, 10)], [null, ev(false, 0)]] }; } finally { S.party = P0; NKD.bondLv = B0; delete S.mem[id]; }
      }
      const keepP = S.party.slice(), keepG = KZ.flag('ganzAns'), keepY = KZ.yataMallet;
      try {
        if (/ganzAns\(\)/.test(s)) { const v = []; for (let i = 0; i < 3; i++) { KZ.flag('ganzAns', i); v.push(f()); } return { kzflag: 'ganzAns', v }; }
        if (/KZ\.yataMallet/.test(s)) { KZ.yataMallet = () => true; const yes = f(); KZ.yataMallet = () => false; const no = f(); return { bondLv: 'yata', min: 9, yes, no }; }
        if ((m = /^\(\) => has\('(\w+)'\) \?/.exec(s))) { S.party = ['hero', m[1]]; const yes = f(); S.party = ['hero']; const no = f(); return { has: m[1], yes, no }; }
        if (!/has\(|fl\(|F\(\)|S\.|KZ\./.test(s)) return { v: f() };
        bad.push(path + ' ' + s.slice(0, 100)); return { fn: s };
      } finally { S.party = keepP; KZ.flag('ganzAns', keepG); KZ.yataMallet = keepY; }
    };
    const ser = (v, path) => { if (typeof v === 'function') return conv(v, path); if (Array.isArray(v)) return v.map((x, i) => ser(x, path + '[' + i + ']')); if (v && typeof v === 'object') { const o = {}; for (const k in v) o[k] = ser(v[k], path + '.' + k); return o; } return v; };
    const skills = {}; for (const c of Object.values(KZ.CH)) for (const st of c.st) { const k = st.rew && st.rew.sk; if (k) skills[k] = { name: (GD.SKILLS[k] || GD.SPELLS[k] || {}).name, spell: !!GD.SPELLS[k] }; }
    return { CH: ser(KZ.CH, 'CH'), order: Object.keys(KZ.CH), skills, bad };
  });
  fs.writeFileSync('kz_dump.json', JSON.stringify(r, null, 1));
  console.log('chars', r.order.join(','), 'bad', r.bad.length, r.bad.join('\n'));
  await b.close();
})();
