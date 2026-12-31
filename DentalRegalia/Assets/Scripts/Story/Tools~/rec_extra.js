// エンディング後(裏ダンジョン・叡智の塔)・演出台本・黒槍の再戦 などを 記録する
'use strict';
const fs = require('fs');
const { boot, record } = require('./rec_lib');

(async () => {
  const { b, p, errs } = await boot();
  const out = { scripts: {}, info: {}, log: [] };
  const L = (s) => { out.log.push(s); console.log(s); };
  const put = (id, rec, info) => { out.scripts[id] = Object.assign({ id }, info || {}, { ops: rec.ops }); out.scripts[id].reads = rec.reads; L(`${id}: ops=${rec.ops.length} runs=${rec.runs} t=${process.uptime()|0}`); fs.writeFileSync('rec_extra.json', JSON.stringify(out, null, 1)); };
  const load = async (f) => { const j = fs.readFileSync(f, 'utf8'); await p.evaluate((j) => { rmAllWins(); BUSY = 0; S = JSON.parse(j); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); }, j); };

  // ---- 地図の 情報(通行止め・塔・魔城) ----
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true; });
  out.info = await p.evaluate(() => {
    const o = { barriers: [], fields: {} };
    for (let r = 0; r <= 7; r++) { const m = getMap('F' + r); o.fields['F' + r] = { w: m.w, h: m.h, exit: m.exit, entry: m.entry, town: m.town, dun: m.dun, castle: m.castle || null, tower: m.tower || null }; if (r < 7) o.barriers.push({ map: 'F' + r, x: FW - 2, y: m.exit.y, boss: r }); }
    const d8 = getMap('D8_0'), d9 = getMap('D9_0'); o.D8_0 = d8.up; o.D9_0 = d9.up;
    o.dungeons = {};
    for (let r = 0; r <= 9; r++) for (let f = 0; f < 12; f++) { let m; try { m = getMap('D' + r + '_' + f); } catch (e) { break; } if (!m) break; o.dungeons[m.id] = { up: m.up, down: m.down, bossAt: m.bossAt || null, exitAt: m.exitAt || null }; if (m.bossAt) break; }
    o.barrierMsg = ['黒い結界が 道をふさいでいる。\n……聖冠を取り戻せば、消えるかもしれない。', '黒い結界が 道をふさいでいる。\nこの地の聖冠を 取り戻さなければ 先へは進めない。'];
    o.STORY = JSON.parse(JSON.stringify(STORY));
    o.BOSS_PRE9 = typeof BOSS_PRE9 === 'string' ? BOSS_PRE9 : null;
    o.EDATA = DIRECTOR.EDATA.map(e => ({ id: e.id, title: e.title, where: e.where, minStep: e.minStep, maxStep: e.maxStep, party: e.party, clear: !!e.clear }));
    o.bossNames = GD.BOSSES.map(b => b && b.name);
    return o;
  });
  L('info ok');

  // ---- 演出台本(町・平原に 入った とき) ----
  await load('state_s18.json');
  const n = await p.evaluate(() => DIRECTOR.EDATA.length);
  for (let i = 0; i < n; i++) {
    const ev = out.info.EDATA[i];
    await p.evaluate((w) => { const m = getMap(w); const x = m.town ? m.town.x + 1 : (m.entry ? m.entry.x : 12), y = m.town ? m.town.y + 3 : (m.entry ? m.entry.y : 12); setMap(w, x, y, 'down'); }, ev.where);
    put('dir_' + ev.id, await record(p, `await DIRECTOR.runScript(DIRECTOR.EDATA[${i}]);`, { keep: false }), { trigger: 'director', map: ev.where });
  }

  // ---- 黒槍の 再戦(負けて 宿から 出直した あと、カストを 出た 道で) ----
  await load('state_s17.json');
  await p.evaluate(() => { delete S.flags.vxJoin; delete S.flags.vxWin; leaveParty('vice'); const m = getMap('F3'); FOL = []; setMap('F3', m.town.x + 1, m.town.y + 3, 'down'); FOL = []; gatherFollowers(); });
  put('vx_road', await record(p, 'await VX.kast(true);', { keep: false }), { trigger: 'enter', map: 'F*' });

  // ---- 叡智の 塔 ----
  await load('state_s18.json');
  {
    const d9 = await p.evaluate(() => { for (let k = 0; k < 12; k++) { const m = getMap('D9_' + k); if (m && m.bossAt) return { id: m.id, x: m.bossAt.x, y: m.bossAt.y + 1 }; } });
    await p.evaluate(([id, x, y]) => setMap(id, x, y, 'up'), [d9.id, d9.x, d9.y]);
    put('boss9', await record(p, 'await bossEvent(9);', { keep: false }), { trigger: 'boss', map: d9.id, boss: 9 });
  }
  // ---- 王城の 地下(裏ダンジョン) ----
  await load('state_s18.json');
  put('castle_stairs', await record(p, 'const e = EVS.find(v => v.x === 17 && v.y === 8 && v.act); await e.act(e);', { before: "setMap('I0_castle', 16, 8, 'right')" }), { trigger: 'event', map: 'I0_castle', x: 17, y: 8 });
  for (const id of ['U0', 'U1', 'U2', 'U3', 'U4', 'U5']) {
    await p.evaluate((id) => { const m = getMap(id); setMap(id, m.up.x, m.up.y, 'down'); }, id);
    put('enter_' + id, await record(p, 'if (CUR.onEnter) await CUR.onEnter();'), { trigger: 'enter', map: id });
    const evs = await p.evaluate(() => EVS.filter(e => e.act && (e.boss || (e.spr && (e.spr.type === 'vx' || e.spr.type === 'ura')))).map(e => ({ x: e.x, y: e.y, type: e.spr && e.spr.type, kind: e.spr && (e.spr.kind || e.spr.k) })));
    L(id + ' events ' + JSON.stringify(evs));
    for (const e of evs) {
      put(`ura_${id}_${e.kind || e.type}`, await record(p, `const e = EVS.find(v => v.x === ${e.x} && v.y === ${e.y} && v.act); await e.act(e);`, { before: `{ const m = getMap('${id}'); setMap('${id}', m.up.x, m.up.y, 'down'); }` }), { trigger: 'event', map: id, x: e.x, y: e.y });
    }
  }
  fs.writeFileSync('state_ura.json', await p.evaluate(() => JSON.stringify(S)));
  {
    const ex = await p.evaluate(() => { const m = getMap('U5'); return m.exitAt; });
    put('ura_exit', await record(p, `const e = EVS.find(v => v.x === ${ex.x} && v.y === ${ex.y} && v.touch); await e.touch(e);`, { keep: false, before: "{ const m = getMap('U5'); setMap('U5', m.up.x, m.up.y, 'down'); }" }), { trigger: 'event', map: 'U5', x: ex.x, y: ex.y });
  }
  // 「それぞれの その後」の 場所の 景色(nakama.js EPAT / epiTo):場所ごとに 1つ、その 頁の 直前に 起きる 操作を 控える
  await load('state_s17b.json');
  {
    const T = { m0: 'ミラの 眠る 墓', 0: '王都の 学院に', pic: 'それぞれの その後', n0: '〈門守の日〉と 呼ばれる', 5: 'ホワイトニア', 2: 'オアシス', 3: 'カスト', 4: 'ジンジバ', 1: 'フロッシュ', 6: 'オステオ', 7: '最果て' };
    const keys = ['m0', '0', 'pic', 'n0', '5', '2', '3', '4', '1', '6', '7'];
    const r = await p.evaluate(async ([keys, T]) => { S.flags.clear = true; S.flags.boss8 = true; S.flags.broken = true; { const e = townEntry(0); setMap('T0', e[0], e[1], 'up'); } __SREC.inject = keys.map(k => T[k]); return await __SREC.run('await SIDESTORY.epilogue();', []); }, [keys, T]);
    if (r.err) throw new Error(r.err);
    out.epi = { views: {}, src: 'nakama.js EPAT / epiTo' }; let cur = [];
    for (const o of r.ops) { if (o.op === 'narr') { const k = keys.find(k => T[k] === o.t && !out.epi.views[k]); if (k) out.epi.views[k] = cur; cur = []; } else cur.push(o); }
    out.epi.end = cur; L('epi views ' + Object.entries(out.epi.views).map(([k, v]) => k + ':' + v.length).join(' '));
    fs.writeFileSync('rec_extra.json', JSON.stringify(out, null, 1));
  }
  console.log('errors:', errs.slice(0, 10));
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
