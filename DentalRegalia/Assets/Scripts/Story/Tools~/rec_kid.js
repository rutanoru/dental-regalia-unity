// 幼いころの 序章〈禁裏の森〉(kinri_story.js + nk_data.js)を TK の 順に 再生して 記録する
'use strict';
const fs = require('fs');
const { boot, record } = require('./rec_lib');

(async () => {
  const { b, p, errs } = await boot();
  const out = { meta: { source: 'TK dr_tk 幼いころの 序章(Playwright で実行して記録)', recordedAt: new Date().toISOString() }, scripts: {}, info: {}, log: [] };
  const L = (s) => { out.log.push(s); console.log(s); };
  const save = () => fs.writeFileSync('rec_kid.json', JSON.stringify(out, null, 1));
  const put = (id, rec, info) => { out.scripts[id] = Object.assign({ id }, info || {}, { ops: rec.ops }); out.scripts[id].reads = rec.reads; L(`${id}: ops=${rec.ops.length} runs=${rec.runs} t=${process.uptime()|0}`); save(); };
  const state = () => p.evaluate(() => ({ step: S.step, party: S.party.slice(), lv: S.party.map(i => S.mem[i] && S.mem[i].lv), flags: Object.keys(S.flags).filter(k => S.flags[k] && typeof S.flags[k] !== 'object'), keys: S.keys.slice(), gold: S.gold, items: Object.assign({}, S.items), map: CUR && CUR.id }));

  await p.evaluate(() => {
    __SREC.trackParty = true;
    saveSlot = window.saveSlot = function () { if (__SREC.ops) __SREC.ops.push({ op: 'save' }); };
    try { localStorage.removeItem('drtk_kinri_seen'); } catch (e) { }
    rmAllWins(); BUSY = 0; newGame('{H}'); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH);
  });
  // 情報:各階の 出来事の 位置(World の 出来事と 突き合わせる ため)
  out.info = await p.evaluate(() => {
    const r = { floors: NKD.FLOORS, gate: {}, arrive: NKD.ARRIVE, maps: {} };
    for (const id of ['K1', 'K2', 'K3', 'K0']) { const m = getMap(id); r.maps[id] = { up: m.up, down: m.down, bossAt: m.bossAt, exitAt: m.exitAt, stone: m.stone, nk: m.nk }; }
    const A = { flag: () => false };
    for (const id of ['K1', 'K2', 'K3', 'K0']) { const left = NKD.FLOORS[id].key.slice(); r.gate[id] = {}; for (let i = 0; i < left.length; i++) { const done = new Set(left.slice(0, i)); r.gate[id][left[i]] = NKD.gateLine(id, { flag: k => done.has(k.slice(3)) }); } }
    return r;
  });
  save();

  // 1) はじめから(禁裏の森へ)
  put('kid_opening', await record(p, 'await prologue();'), { trigger: 'newgame-kid' });
  L('  -> ' + JSON.stringify(await state()));

  const at = (id, x, y) => `setMap('${id}', ${x}, ${y}, 'up');`;
  const near = async (id, sel) => p.evaluate(([id, sel]) => { const m = getMap(id); setMap(id, m.up.x, m.up.y - 1, 'up'); const e = EVS.find(new Function('v', 'return ' + sel)); if (!e) return null; return { x: e.x, y: e.y }; }, [id, sel]);
  const ev = async (tag, id, sel, opts) => {
    const pos = await near(id, sel);
    if (!pos) { L(`  !! ${tag}: event not found (${sel})`); return; }
    const before = `(() => { const m = getMap('${id}'); setMap('${id}', m.up.x, m.up.y - 1, 'up'); })()`;
    put(tag, await record(p, `const e = EVS.find(v => ${sel}); await e.act(e);`, { before }), { map: id, at: pos, sel });
    L('  -> ' + JSON.stringify(await state()));
  };
  const stairs = async (tag, id) => {
    const d = await p.evaluate((id) => getMap(id).down, id);
    const before = `(() => { const m = getMap('${id}'); setMap('${id}', m.down.x, m.down.y + 1, 'up'); })()`;
    put(tag, await record(p, `await tileTouch(${d.x}, ${d.y});`, { before }), { map: id });
    L('  -> ' + JSON.stringify(await state()));
  };
  // 階段の ひとこと(まだ 済んでいない とき)は info.gate

  // K1
  await ev('kid_puru', 'K1', "v.spr && v.spr.type === 'nk' && v.spr.id === 'puru' || v.nkId === 'puru'");
  await ev('kid_yata', 'K1', "v.spr && v.spr.type === 'nk' && v.spr.id === 'yata'");
  await stairs('kid_K1_down', 'K1');
  // K2
  await ev('kid_grin', 'K2', "v.spr && v.spr.type === 'nk' && v.spr.id === 'grin'");
  await ev('kid_rot_look', 'K2', "v.spr && v.spr.k === 'rot'");   // ポックルに 頼まれる 前
  await ev('kid_pokkleTalk', 'K2', "v.spr && v.spr.type === 'nk' && v.spr.id === 'pokkle'");
  await ev('kid_rot_n1', 'K2', "v.rotI === 0");
  await ev('kid_rot_n2', 'K2', "v.rotI === 1");
  await ev('kid_rot_n3', 'K2', "v.rotI === 2");
  await ev('kid_pokkle', 'K2', "v.spr && v.spr.type === 'nk' && v.spr.id === 'pokkle'");
  await stairs('kid_K2_down', 'K2');
  // K3
  await ev('kid_iwao_sleep', 'K3', "v.spr && v.spr.type === 'nk' && v.spr.id === 'iwao'");
  await ev('kid_egg_cold', 'K3', "v.spr && v.spr.k === 'egg'");
  await ev('kid_rune_n1', 'K3', "v.spr && v.spr.k === 'rune' && v.spr.i === 0");
  await ev('kid_rune_lit', 'K3', "v.spr && v.spr.k === 'rune' && v.spr.i === 0");
  await ev('kid_rune_n2', 'K3', "v.spr && v.spr.k === 'rune' && v.spr.i === 1");
  await ev('kid_rune_n3', 'K3', "v.spr && v.spr.k === 'rune' && v.spr.i === 2");
  await ev('kid_iwao', 'K3', "v.spr && v.spr.type === 'nk' && v.spr.id === 'iwao'");
  await ev('kid_egg', 'K3', "v.spr && v.spr.k === 'egg'");
  await stairs('kid_K3_down', 'K3');
  // K0
  await ev('kid_lux_wait', 'K0', "v.nkLux === 1");
  await ev('kid_ciel', 'K0', "v.spr && v.spr.type === 'nk' && v.spr.id === 'ciel'");
  await ev('kid_lux', 'K0', "v.nkLux === 1");
  await ev('kid_crow', 'K0', "v.spr && v.spr.k === 'crow'");
  fs.writeFileSync('state_kid_end.json', await p.evaluate(() => JSON.stringify(S)));
  // 本編で ガンツが 加わる とき(森の 経験を 足す)
  {
    const r = await p.evaluate(async () => { const m0 = S.kidGanz ? JSON.parse(JSON.stringify(S.kidGanz)) : null; return { kidGanz: m0 }; });
    out.info.kidGanz = r.kidGanz; save();
  }
  console.log('errors:', errs.slice(0, 10));
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
