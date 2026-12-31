// 直に 記録して いなかった 4本を 取って、いまの 台本の 文と 比べる
const { boot, record } = require('./rec_lib'); const fs = require('fs');
(async () => { const { b, p } = await boot(); const st = fs.readFileSync('state_s16.json', 'utf8'); const out = {};
 const go = async (id, code, before, mut) => { await p.evaluate(([j, m]) => { S = JSON.parse(j); (0, eval)(m); SCENE = 'map'; setMap('T0', 11, 20, 'up'); }, [st, mut]); try { const r = await record(p, code, { before, keep: false }); out[id] = r.ops; console.log(id, r.ops.length); } catch (e) { console.log(id, 'NG', String(e.message).slice(0, 300)); } };
 const C = "{ setMap('I0_castle', 17, 9, 'up'); }", E = "const e = EVS.find(v => v.x === 17 && v.y === 8 && (v.act || v.touch)); await (e.act || e.touch)(e);";
 await go('town0_s11', "{ const e = townEntry(0); setMap('T0', e[0], e[1], 'up'); } await onMapEnter();", null, "S.step = 11; S.party = S.party.filter(x => x !== 'nox' && x !== 'rin'); delete S.flags.sword;");
 await go('castle_stairs_locked', E, C, 'delete S.flags.clear;');
 await go('castle_stairs_again', E, C, 'S.flags.clear = true; S.flags.ura_intro = true; S.step = 18;');
 await go('castle_nosword', 'await castleGate();', "setMap('F7', 5, 5, 'up');", 'delete S.flags.sword; S.step = 15;');
 // 聖剣の 回想を 後から 見る(nakama.js:3334・3335・3346 awaken(true))
 for (const [k, sf, mut, map] of [['late', 's17b', 'delete S.flags.gzm; delete S.flags.gzmRun;', 'D8_3'], ['late_ura', 'ura', 'delete S.flags.gzm; delete S.flags.gzmRun;', 'U1']]) {
  for (const [v, m2] of [['', ''], ['_nosalt', "S.party = S.party.filter(x => x !== 'salt');"], ['_norin', "S.party = S.party.filter(x => x !== 'rin');"], ['_noganz', "S.party = S.party.filter(x => x !== 'ganz');"], ['_nonox', "S.party = S.party.filter(x => x !== 'nox');"]]) {
   await p.evaluate(([j, m]) => { S = JSON.parse(j); (0, eval)(m); SCENE = 'map'; setMap('T0', 11, 20, 'up'); }, [fs.readFileSync('state_' + sf + '.json', 'utf8'), mut + m2]);
   try { const r = await record(p, 'await onMapEnter();', { before: `{ const m = getMap('${map}'); const u = m.up || { x: 8, y: 8 }; setMap('${map}', u.x, u.y, 'up'); }`, keep: false }); out['awaken_' + k + v] = r.ops; console.log(k + v, r.ops.length, r.cases ? 'cases' : ''); } catch (e) { console.log(k + v, 'NG', String(e.message).slice(0, 300)); } } }
 fs.writeFileSync('rec_x4.json', JSON.stringify(out)); await b.close(); })();
