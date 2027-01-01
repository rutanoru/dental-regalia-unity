// story2 の 調べもの:あの夜を もう一度(王の間の 肖像画)・薬屋の 戸口の 札・診療室の 札・焚き火の「札」の つづき
'use strict';
const fs = require('fs'); const { boot, record } = require('./rec_lib');
(async () => {
  const { b, p, errs } = await boot(); const out = { scripts: {} };
  const load = async (f) => { const j = fs.readFileSync(f, 'utf8'); await p.evaluate((j) => { rmAllWins(); BUSY = 0; S = JSON.parse(j); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); }, j); };
  const put = (id, rec, info) => { out.scripts[id] = Object.assign({ id }, info, { ops: rec.ops }); console.log(id, rec.ops.length, 'runs', rec.runs, 't', process.uptime() | 0); fs.writeFileSync('rec_port.json', JSON.stringify(out, null, 1)); };
  const act = (x, y) => `const e = EVS.find(v => v.x === ${x} && v.y === ${y} && v.s2 && v.act); await e.act(e);`;
  await load('state_s18.json');
  for (const [id, pre] of Object.entries({
    first: "delete S.flags.s2_recall; delete S.flags.vxLuxMet; S.party = S.party.filter(i => i !== 'lux');",
    lux: "delete S.flags.s2_recall; delete S.flags.vxLuxMet; if (!S.mem.lux) NKD.join ? NKD.join('lux') : joinParty('lux', 40); if (!S.party.includes('lux')) S.party.push('lux');",
    luxmet: "delete S.flags.s2_recall; S.flags.vxLuxMet = true; if (!S.mem.lux) joinParty('lux', 40); if (!S.party.includes('lux')) S.party.push('lux');",
    again: 'S.flags.s2_recall = 2;', alone: "S.flags.s2_recall = 2; S.party = S.party.filter(i => i !== 'vice');" }))
    put('s2_portrait_' + id, await record(p, act(15, 3), { keep: false, before: `{ S.flags.vxJoin = true; ${pre} setMap('I0_castle', 15, 5, 'up'); }` }), { trigger: 's2', map: 'I0_castle', x: 15, y: 3 });
  await b.close(); })().catch(e => { console.error(e); process.exit(1); });