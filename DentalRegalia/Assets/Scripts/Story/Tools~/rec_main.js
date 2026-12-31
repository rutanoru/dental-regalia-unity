// 本編 0→18 を 順に 再生して 出来事を 記録する
'use strict';
const fs = require('fs');
const { boot, record } = require('./rec_lib');

(async () => {
  const { b, p, errs } = await boot();
  const out = { meta: { source: 'TK dr_tk (Playwright で実行して記録)', recordedAt: new Date().toISOString() }, scripts: {}, log: [] };
  const L = (s) => { out.log.push(s); console.log(s); };
  const put = (id, rec, info) => { out.scripts[id] = Object.assign({ id }, info || {}, { ops: rec.ops }); out.scripts[id].reads = rec.reads; L(`${id}: ops=${rec.ops.length} runs=${rec.runs} t=${process.uptime()|0}`); fs.writeFileSync('rec_main.json', JSON.stringify(out, null, 1)); };
  const dumpState = async (tag) => fs.writeFileSync('state_' + tag + '.json', await p.evaluate(() => JSON.stringify(S)));

  // 新しいゲーム(主人公名は {H} のまま記録)
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); });
  put('opening', await record(p, 'await prologue();'), { trigger: 'newgame' });

  const bossMap = async (r) => p.evaluate((r) => { let f = 0; while (getMap('D' + r + '_' + (f + 1)) && f < 12) { try { const m = getMap('D' + r + '_' + (f + 1)); if (!m) break; } catch (e) { break; } f++; if (getMap('D' + r + '_' + f).bossAt) break; } for (let k = 0; k < 12; k++) { let m; try { m = getMap('D' + r + '_' + k); } catch (e) { break; } if (m && m.bossAt) return { id: m.id, x: m.bossAt.x, y: m.bossAt.y + 1 }; } return null; }, r);
  const enterTown = (r) => `{ const e = townEntry(${r}); setMap('T${r}', e[0], e[1], 'up'); } await onMapEnter();`;
  const enter = (id, x, y) => `setMap('${id}', ${x}, ${y}, 'down'); await onMapEnter();`;
  const state = () => p.evaluate(() => ({ step: S.step, party: S.party.slice(), flags: Object.keys(S.flags).filter(k => S.flags[k]), keys: S.keys.slice() }));

  // F0 に 出た 時(マーシャ)
  {
    const f = await p.evaluate(() => { const m = getMap('F0'); return { x: m.town.x + 1, y: m.town.y + 3 }; });
    put('enter_F0_masha', await record(p, enter('F0', f.x, f.y)), { trigger: 'enter', map: 'F0' });
  }
  const seq = [];
  for (let r = 0; r <= 7; r++) {
    const bm = await bossMap(r);
    L(`boss ${r} map ${JSON.stringify(bm)}`);
    seq.push(bm);
  }
  const doBoss = async (r) => {
    const bm = seq[r];
    await p.evaluate(([id, x, y]) => setMap(id, x, y, 'up'), [bm.id, bm.x, bm.y]);
    put('boss' + r, await record(p, `await bossEvent(${r});`), { trigger: 'boss', map: bm.id, boss: r });
    L('  -> ' + JSON.stringify(await state()));
  };
  const doTown = async (r, tag) => {
    put('town' + r + '_' + tag, await record(p, enterTown(r)), { trigger: 'enter', map: 'T' + r });
    L('  -> ' + JSON.stringify(await state()));
  };
  await doBoss(0);
  await doTown(1, 's1');
  await doBoss(1);
  await doTown(2, 's3');
  await doBoss(2);
  await doTown(3, 's5');
  await doBoss(3);
  await doTown(4, 's7');
  await doBoss(4);
  await doTown(5, 's9');
  await doBoss(5);
  await doTown(6, 's12');
  await doBoss(6);
  await doTown(7, 's14');
  await doBoss(7);
  await dumpState('s16');
  await doTown(3, 's16');
  await dumpState('s17');
  // 魔城の門
  {
    const c = await p.evaluate(() => { const m = getMap('F7'); return m.castle; });
    await p.evaluate(([x, y]) => setMap('F7', x, y + 2, 'up'), [c.x, c.y]);
    put('castle_gate', await record(p, 'window.__gate = await castleGate();'), { trigger: 'castle', map: 'F7' });
    { const d2 = await p.evaluate(() => { const m = getMap('D8_2'); return { x: m.up.x, y: m.up.y }; });
      put('enter_D8_2', await record(p, `setMap('D8_2', ${d2.x}, ${d2.y}, 'down'); await onMapEnter();`), { trigger: 'enter', map: 'D8_2' }); }
    await dumpState('s17b');
    const d8 = await p.evaluate(() => { for (let k = 0; k < 12; k++) { const m = getMap('D8_' + k); if (m && m.bossAt) return { id: m.id, x: m.bossAt.x, y: m.bossAt.y + 1 }; } });
    await p.evaluate(([id, x, y]) => setMap(id, x, y, 'up'), [d8.id, d8.x, d8.y]);
    put('boss8', await record(p, 'await bossEvent(8);', { menu: { q: 'どうする?', plan: [0, 0, 1, 1, 2] } }), { trigger: 'boss', map: d8.id, boss: 8 });
    L('  -> ' + JSON.stringify(await state()));
  }
  fs.writeFileSync('rec_main.json', JSON.stringify(out, null, 1));
  await dumpState('s18'); fs.writeFileSync('state_after18.json', await p.evaluate(() => JSON.stringify(S)));
  console.log('errors:', errs.slice(0, 10));
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
