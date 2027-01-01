// 夜明けの カストを 出る ところ:ROAM(out)の 後、主人公が 町の 出口(20,34)に 居る 時の 仲間・人物の 位置を 取り、工房の 前で 流した 記録(at0)の 位置と 対に する
const { boot, lock, unlock } = require('./rec_lib'); const fs = require('fs');
(async () => { await lock(); const { b, p } = await boot(); const st = fs.readFileSync('state_s16.json', 'utf8'); const out = [];
 const C = []; for (const add of [[], ['lux'], ['lux', 'ciel'], ['ciel']]) for (const met of add.includes('lux') ? [false, true] : [false]) { C.push([add, met, 0, []], [add, met, 0, [0, 1, 1, 1, 1, 1]]); } for (const add of [[], ['lux'], ['lux', 'ciel'], ['ciel']]) C.push([add, false, 2, []]);
 for (const [add, met, rc, ans] of C) { const evd = true, pair = {};
  for (const exit of [true]) {
   await p.evaluate(([j, evd, add, exit, met, rc]) => { rmAllWins(); BUSY = 0; S = JSON.parse(j); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); S.flags.evd_ev_t3_scrap_iron = evd; if (met) S.flags.vxLuxMet = true; else delete S.flags.vxLuxMet; if (rc) S.flags.s2_recall = rc; else delete S.flags.s2_recall; for (const id of add) if (!S.party.includes(id)) { const n = S.party.length; joinParty(id, 45); if (S.party.length > n) S.party = S.party.filter(x => x !== id).concat([id]); }
    const R = __SREC; if (!R.roam0) R.roam0 = R.roam; R.roam = async (o, H) => { const z = await R.roam0(o, H); if (exit && o.out && CUR.id === 'T3') { PL.x = 20; PL.y = 34; PL.dir = 'down'; PL.mv = null; FOL.forEach((f, i) => { f.x = 20; f.y = 33 - i; f.dir = 'down'; f.mv = null; }); R.act.plX = 20; R.act.plY = 34; R.act.plDir = 'down'; { const ps = window.passable, b0 = BUSY; window.passable = () => false; BUSY = 1; try { playerStep('down'); } finally { window.passable = ps; BUSY = b0; } FOL = FOL.filter(f => !f.s2x); } R.ops.push({ op: 'EXIT' }); } return z; }; }, [st, evd, add, exit, met, rc]);
   const r = await p.evaluate(([c, a]) => __SREC.run(c, a, null), ["{ const e = townEntry(3); setMap('T3', e[0], e[1], 'up'); } await onMapEnter();", ans]); if (r.err) console.log('err', r.err);
   pair[exit ? 'exit' : 'forge'] = r.ops; console.log(add.join(), met, rc, ans.join(), r.ops.length, process.uptime() | 0); }
  out.push({ evd, add, met, rc, ans, pair }); fs.writeFileSync('rec_exit3.json', JSON.stringify(out)); }
 await b.close(); await unlock(); process.exit(0); })().catch(e => { console.error(e); process.exit(1); });
