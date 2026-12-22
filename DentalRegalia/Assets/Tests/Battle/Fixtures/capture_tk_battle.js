// TK を実際に動かして 戦闘の 期待値を 取り、Unity のテスト用 fixture に書き出す
// 実行: export NODE_PATH=$(npm root -g); node Assets/Tests/Battle/Fixtures/capture_tk_battle.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
const { chromium } = require('playwright'); const fs = require('fs');
const OUT = path0.join(__dirname, 'tk_expected.json');
const SCEN = require(path0.join(__dirname, 'scenarios.json'));

(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.evaluate(() => MV.ready);
  const tables = await p.evaluate(() => {
    const out = {};
    out.expTotal = []; for (let L = 1; L <= 99; L++) out.expTotal.push(GD.expTotal(L));
    const LVS = [1, 2, 5, 10, 20, 37, 50, 73, 99];
    out.classStat = {};
    for (const id of Object.keys(GD.CLASSES)) { out.classStat[id] = {}; for (const k of ['hp', 'mp', 'atk', 'def', 'spd', 'int', 'imm']) out.classStat[id][k] = LVS.map(L => GD.classStat(id, k, L)); }
    out.classLvs = LVS;
    // 仲間(初期装備込み)の 能力値
    newGame('ミオ');
    out.members = [];
    for (const id of ['hero', 'rin', 'ganz', 'salt', 'nox']) for (const L of [1, 12, 40, 99]) {
      const m = mkMember(id, L);
      out.members.push({ id, lv: L, hp: mhp(m), mp: mmp(m), atk: P(m, 'atk'), def: P(m, 'def'), spd: P(m, 'spd'), int: P(m, 'int'), imm: P(m, 'imm'), resFire: resOf(m, 'fire'), resIce: resOf(m, 'ice'), exp: m.exp, spells: knownSpells(m).filter(s => !GD.SPELLS[s].fieldOnly), skills: knownSkills(m) });
    }
    // 敵(monStats・mkEnemy の 難易度補正)
    out.enemies = [];
    const all = GD.MONSTERS.concat(GD.BOSSES).concat([GD.RARE]);
    for (const diff of ['normal', 'easy', 'ronin', 'patient']) {
      S.diff = diff;
      for (const d of all) for (const r of [d.reg < 0 ? 0 : d.reg, 9]) {
        const e = mkEnemy(d, r); const st = GD.monStats(d);
        out.enemies.push({ diff, name: d.name, r, raw: st, hp: e.hp, mhp: e.mhp, mp: e.mp, atk: e.atk, df: e.df, spd: e.spd, exp: e.exp, gold: e.gold, ml: e.ml });
      }
    }
    S.diff = 'normal';
    // physCalc(乱数を 固定)
    out.phys = [];
    const R0 = Math.random;
    for (const r of [0, 0.25, 0.4999, 0.5, 0.75, 0.9999]) for (const [a, d] of [[10, 5], [3, 4], [40, 120], [55.5, 21], [200, 80], [6, 18], [100, 1200], [17.25, 9]]) {
      Math.random = () => r; out.phys.push({ r, atk: a, def: d, v: physCalc(a, d) });
    }
    Math.random = R0;
    // Mulberry32(srand)
    const g = srand(12345); out.srand12345 = []; for (let i = 0; i < 8; i++) out.srand12345.push(g());
    return out;
  });

  // ---------- 戦闘を 丸ごと 再生(同じ 乱数列) ----------
  const replays = [];
  for (const sc of SCEN) {
    const res = await p.evaluate(async (sc) => {
      const LOG = [];
      // 入力・待ち・表示を 止める
      const T0 = { se: window.se, st: window.setTimeout, rnd: Math.random, blog: window.blog, ip: window.inputPhase, fadeTo: window.fadeTo };
      try {
        rmAllWins(); newGame(sc.hero || 'ミオ'); S.diff = sc.diff || 'normal'; S.party = []; S.mem = {};
        for (const [id, lv] of sc.party) { S.mem[id] = mkMember(id, lv); S.party.push(id); }
        S.items = Object.assign({}, sc.items || { gum: 3 }); S.gold = sc.gold != null ? sc.gold : 40;
        if (!CUR) CUR = { id: 'X', r: sc.r, kind: 'field', bgm: null };
        OPT.quiz = 'off'; OPT.sv = true;
        const find = n => GD.MONSTERS.concat(GD.BOSSES).concat([GD.RARE, window.VX && VX.BOSS, window.KINRI && KINRI.CROW].filter(Boolean)).find(m => m.name === n);   // 物語の ボス(ヴァイス・ヤミガラス)も
        const troop = sc.enemies.map(n => mkEnemy(find(n), sc.mr != null ? sc.mr : sc.r));   // mr: 敵の 強さの 地方(ヴァイスは mkEnemy(VX.BOSS, 7) で 戦闘は r:3)
        // 方針(C# の テストと 同じ もの)
        const firstAlive = () => aliveE()[0];
        const lowAlly = () => { const al = aliveM(); let b = al[0]; for (const m of al) if (m.hp < b.hp) b = m; return b; };
        const groups = () => { const gs = []; for (const e of aliveE()) { let g = gs.find(x => x[0].def.name === e.def.name); if (!g) gs.push(g = []); g.push(e); } return gs; };
        const has = (m, id, kind) => (kind === 'skill' ? knownSkills(m) : knownSpells(m)).includes(id) && m.mp >= (kind === 'skill' ? GD.SKILLS : GD.SPELLS)[id].mp;
        const policy = (m, T) => {
          if (sc.policy === 'attack') return { type: 'attack', m, t: firstAlive() };
          const atk = { type: 'attack', m, t: firstAlive() };
          if (sc.policy === 'wide') {
            const dead = battleM().find(x => x.hp <= 0);
            const ill = battleM().find(x => x.hp > 0 && Object.keys(x.st).some(k => x.st[k]));
            const sk = (id, t) => has(m, id, 'skill') ? { type: 'skill', m, id, t } : atk;
            const sp = (id, t) => has(m, id, 'spell') ? { type: 'spell', m, id, t } : atk;
            const it = (id, t) => S.items[id] ? { type: 'item', m, id, t } : atk;
            if (m.id === 'hero') {
              const k = T % 4;
              if (k === 0) return sk('extract', firstAlive());
              if (k === 1) return sk('rootplane', firstAlive());
              if (k === 2) { if (dead && S.items.aed) return it('aed', dead); if (S.items.elixir) return it('elixir', lowAlly()); if (ill && S.items.asaliva) return it('asaliva', ill); return it('fgel', battleM().find(x => x.id === 'salt' && x.hp > 0) || m); }
              return sk('turbine', null);
            }
            if (m.id === 'rin') {
              const k = T % 4;
              if (dead) return sp('revasc', dead);
              if (k === 1) { if (ill) return sp('saliva', ill); return sk('pmtc', null); }
              if (k === 2) return sp('suction', firstAlive());
              if (k === 3) return sp('sealant', null);
              return sp(T % 8 === 0 ? 'oral' : 'adrena', null);
            }
            if (m.id === 'ganz') { const k = T % 3; if (k === 1) return sk('occlus', groups()[0]); if (k === 2) return sk('metalbond', null); return sk('denture', null); }
            if (m.id === 'salt') { const k = T % 3; if (k === 1) return sp('gamma', null); if (k === 2) return sp('mouthlock', groups()[0]); return sp('denmesra', null); }
            if (m.id === 'nox') { const k = T % 3; if (k === 1) return sk('venom', firstAlive()); if (k === 2) return sk('assassin', firstAlive()); return sk('oboro', null); }
            return atk;
          }
          if (m.id === 'hero') {
            if (T === 2 && S.items.gum) return { type: 'item', m, id: 'gum', t: m };
            if (T % 3 === 2 && has(m, 'scaling', 'skill')) return { type: 'skill', m, id: 'scaling', t: firstAlive() };
            if (T % 3 === 0) { const a = lowAlly(); if (a && a.hp < mhp(a) / 2 && has(m, 'fusso', 'spell')) return { type: 'spell', m, id: 'fusso', t: a }; return { type: 'defend', m }; }
            return atk;
          }
          if (m.id === 'rin') {
            if (T % 2 === 1) { if (has(m, 'fusso', 'spell')) return { type: 'spell', m, id: 'fusso', t: lowAlly() }; return atk; }
            if (has(m, 'xylo', 'spell')) return { type: 'spell', m, id: 'xylo', t: groups()[0] };
            if (has(m, 'brushing', 'skill')) return { type: 'skill', m, id: 'brushing', t: null };
            return atk;
          }
          if (m.id === 'ganz') {
            if (T % 3 === 1 && has(m, 'casting', 'skill')) return { type: 'skill', m, id: 'casting', t: firstAlive() };
            if (T % 3 === 2 && has(m, 'polish', 'skill')) return { type: 'skill', m, id: 'polish', t: null };
            if (T === 3 && has(m, 'impress', 'skill')) return { type: 'skill', m, id: 'impress', t: firstAlive() };
            return atk;
          }
          if (m.id === 'salt') {
            if (T % 2 === 1 && has(m, 'yagra', 'spell')) return { type: 'spell', m, id: 'yagra', t: groups()[0] };
            if (has(m, 'cryo', 'spell')) return { type: 'spell', m, id: 'cryo', t: firstAlive() };
            return atk;
          }
          if (m.id === 'nox') {
            if (T === 1) return { type: 'skill', m, id: 'steal', t: firstAlive() };
            if (has(m, 'shuriken', 'skill') && T % 2 === 0) return { type: 'skill', m, id: 'shuriken', t: null };
            if (has(m, 'dual', 'skill')) return { type: 'skill', m, id: 'dual', t: firstAlive() };
            return atk;
          }
          return atk;
        };
        window.inputPhase = async function () {
          const T = BT.turn;
          if (T > 80) throw new Error('長すぎる');
          if ((sc.escape || []).includes(T)) return 'escape';
          const B = battleM(); B.forEach(m => m.defend = false);
          const cmds = [];
          for (const m of B) if (m.hp > 0 && !m.st.sleep && !m.st.paralyze) cmds.push(policy(m, T));
          return cmds;
        };
        window.blog = async function (t) { LOG.push(t); };
        window.se = function () { };   // 合成音の ノイズ作りが Math.random を 消費するので 止める
        window.fadeTo = function (a) { FADE.a = a; return Promise.resolve(); };
        window.setTimeout = function (f) { queueMicrotask(() => { try { f(); } catch (e) { } }); return 0; };
        battleBack(Math.min(sc.r, 9), false);   // 背景の 絵作り(pick)で 乱数を 使うので 先に 作っておく
        Math.random = srand(sc.seed);
        const result = await battle(troop, { r: sc.r, boss: !!sc.boss, dun: false });
        return {
          result, log: LOG, gold: S.gold, items: S.items, turns: BT.turn,
          members: S.party.map(id => { const m = S.mem[id]; return { id, lv: m.lv, exp: m.exp, hp: m.hp, mp: m.mp }; }),
          enemies: troop.map(e => ({ name: e.name, hp: e.hp, alive: e.alive }))
        };
      } catch (e) { return { error: String(e && e.stack || e) }; }
      finally { window.se = T0.se; window.setTimeout = T0.st; Math.random = T0.rnd; window.blog = T0.blog; window.inputPhase = T0.ip; window.fadeTo = T0.fadeTo; }
    }, sc);
    if (res.error) console.log('ERR', sc.name, res.error);
    replays.push(Object.assign({ scenario: sc }, res));
    console.log(sc.name, res.result, res.turns, (res.log || []).length);
  }
  fs.writeFileSync(OUT, JSON.stringify({ generatedFrom: 'http://127.0.0.1:8791/index.html (TK)', tables, replays }, null, 1));
  console.log('errors:', errs.length ? errs.slice(0, 5).join('\n') : 'none'); await b.close();
})();
