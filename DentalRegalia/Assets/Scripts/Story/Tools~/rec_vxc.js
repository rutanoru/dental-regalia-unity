// vx_road の 並びだけ:顔ぶれ・回想の 組を 1回ずつ 流す
const { boot, lock, unlock } = require('./rec_lib'); const fs = require('fs');
(async () => { await lock(); const { b, p } = await boot(); const st = fs.readFileSync('state_s17.json', 'utf8'); const out = [];
 for (const rc of [true, false]) for (const lux of [false, true]) for (const ciel of [false, true]) for (const met of lux && !rc ? [false, true] : [false]) for (const ans of rc ? [[]] : [[], [1, 1, 1, 1, 1]]) {
  await p.evaluate(([j, rc, lux, ciel, met]) => { rmAllWins(); BUSY = 0; S = JSON.parse(j); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH);
   delete S.flags.vxJoin; delete S.flags.vxWin; leaveParty('vice'); if (rc) S.flags.s2_recall = S.flags.s2_recall || 2; else { delete S.flags.s2_recall; delete S.flags.s2_lux; } if (met) S.flags.vxLuxMet = true; else delete S.flags.vxLuxMet;
   for (const [id, on] of [['lux', lux], ['ciel', ciel]]) { if (on && !S.party.includes(id)) { const n = S.party.length; joinParty(id, 45); if (S.party.length > n) S.party = S.party.filter(x => x !== id).concat([id]); } else if (!on) S.party = S.party.filter(x => x !== id); }
   const m = getMap('F3'); FOL = []; setMap('F3', m.town.x + 1, m.town.y + 3, 'down'); }, [st, rc, lux, ciel, met]);
  const party = await p.evaluate(() => S.party.slice()); const r = await p.evaluate(a => __SREC.run('await VX.kast(true);', a, null), ans);
  out.push({ rc, lux, ciel, met, ans, party, ops: r.ops, err: r.err }); fs.writeFileSync('rec_vxc.json', JSON.stringify(out)); console.log(rc, lux, ciel, met, ans.join(), r.ops.length, r.err ? String(r.err).slice(0, 200) : '', process.uptime() | 0); }
 await b.close(); await unlock(); process.exit(0); })().catch(e => { console.error(e); process.exit(1); });
