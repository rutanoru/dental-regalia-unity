// 本編:闇に 堕ちた 仲間の 魔物(nakama.js:298 buildEvents → NKD.reunion)を 記録する
'use strict';
const fs = require('fs');
const { boot, record } = require('./rec_lib');
(async () => {
  const { b, p, errs } = await boot();
  const out = { meta: { source: 'TK dr_tk nakama.js 再会(Playwright で実行して記録)' }, scripts: {}, info: {}, log: [] };
  const L = (s) => { out.log.push(s); console.log(s); };
  const save = () => fs.writeFileSync('rec_nktut.json', JSON.stringify(out, null, 1));
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); window.__BASE = JSON.stringify(S); });
  out.info = await p.evaluate(() => {
    const o = { order: NKD.ORDER, at: {}, bondTut: NKD.BOND_TUT, names: {} };
    for (const id of NKD.ORDER) {
      const r = NKD.MON[id].reg, nf = dunFloors(r), mid = 'D' + r + '_' + Math.max(0, nf - 2);
      S = JSON.parse(window.__BASE); const m = getMap(mid); setMap(mid, m.up.x, m.up.y, 'down');
      const e = EVS.find(v => v.nk === id); o.at[id] = { map: mid, r, x: e && e.x, y: e && e.y };
      o.names[id] = NKD.MON[id].name;
    }
    return o;
  });
  save();
  for (const id of out.info.order) {
    const a = out.info.at[id];
    for (const v of ['new', 'mem', 'memganz']) {
      const setup = `S = JSON.parse(window.__BASE); ${v !== 'new' ? 'S.flags.nkMem = true;' : ''} ${v === 'memganz' ? "joinParty('ganz', 16);" : ''} S.flags.bondTut = false; const m = getMap('${a.map}'); setMap('${a.map}', m.up.x, m.up.y, 'down');`;
      const rec = await record(p, `const e = EVS.find(v => v.nk === '${id}'); await e.act(e);`, { before: `(() => { ${setup} })()` });
      const st = await p.evaluate((id) => ({ party: S.party.slice(), lv: S.mem[id] && S.mem[id].lv, eq: S.mem[id] && Object.assign({}, S.mem[id].eq), flags: Object.keys(S.flags).filter(k => S.flags[k] === true) }), id);
      const sid = `nk_${id}_${v}`;
      out.scripts[sid] = { id: sid, map: a.map, x: a.x, y: a.y, r: a.r, after: st, ops: rec.ops };
      L(`${sid}: ops=${rec.ops.length} runs=${rec.runs}`); L('  -> ' + JSON.stringify(st)); save();
    }
  }
  console.log('errors:', errs.slice(0, 10));
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
