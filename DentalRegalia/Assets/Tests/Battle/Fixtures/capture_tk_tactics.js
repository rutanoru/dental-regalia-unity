// TK の 作戦(battle.js 484-646 tacDecide / tacWantsGuard)を いろいろな 戦いの 状態で 動かし、選んだ 行動を 書き出す
//  → tk_tactics.json(BattleTacticsTests が C# の TacDecide と 照らし合わせる)
// 状態は 模擬戦の 控え snap_<diff>.json(各地方の ボスの 直前の S)を もとに、地方・仲間の HP/MP/状態/強化・道具・敵(雑魚/ボス/
//  HP/状態/強化)・ターン・いちばん重い一撃・道具の 取り置き・蝕神の 膜 を 乱数(種 固定)で 変えて 作る。
// 実行: export NODE_PATH=$(npm root -g); SNAP=<snap の ある dir> node Assets/Tests/Battle/Fixtures/capture_tk_tactics.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(process.env.LIB || path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
const { chromium } = require('playwright'); const fs = require('fs');
const SNAP = process.env.SNAP || '/tmp/claude-0/s/961023552967/scratchpad/bal';
const PER = +(process.env.PER || 10);
(async () => {
  const snaps = [];
  for (const diff of ['normal', 'easy', 'ronin']) for (const sn of JSON.parse(fs.readFileSync(path0.join(SNAP, `snap_${diff}.json`), 'utf8'))) snaps.push({ diff, r: sn.r, S: sn.S, bossDef: sn.bossDef });
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.evaluate(() => MV.ready);
  const out = await p.evaluate(({ snaps, PER }) => {
    let s0 = 12345; const rnd = () => { s0 ^= s0 << 13; s0 >>>= 0; s0 ^= s0 >> 17; s0 ^= s0 << 5; s0 >>>= 0; return s0 / 4294967296; };
    Math.random = rnd;
    const pk = a => a[Math.floor(rnd() * a.length)];
    const cl = o => JSON.parse(JSON.stringify(o));
    const errors = [];
    const _ce = console.error; console.error = (...a) => { errors.push(a.map(String).join(' ').slice(0, 200)); };
    const hasEq = id => !!(GD.EQUIPS && GD.EQUIPS[id]);
    const res = { note: 'capture_tk_tactics.js で TK の tacDecide / tacWantsGuard を 機械的に 取った', snaps: snaps.map(s => ({ diff: s.diff, r: s.r, S: { party: s.S.party, mem: s.S.mem, kz: s.S.kz || {}, bond: s.S.bond || {}, flags: { rura: !!(s.S.flags && s.S.flags.rura) } } })), states: [] };
    const TACS = ['all', 'bal', 'sav', 'nomp', 'life', 'any'];
    const HEALI = ['gum', 'xgum', 'hap', 'fgel', 'aed', 'gargle', 'asaliva'].filter(id => GD.ITEMS[id]);
    snaps.forEach((sn, si) => {
      for (let v = 0; v < PER; v++) {
        S = cl(sn.S); S.diff = sn.diff; S.tac = {};
        const r = v % 5 === 4 ? Math.min(9, sn.r + 1) : sn.r;
        const holy = v === PER - 1 && sn.r >= 7 && hasEq('granzyme') && hasEq('perforin');
        // 仲間
        const eqOv = {};
        if (holy) { const B = battleM(); eqOv[B[0].id] = { w: 'granzyme' }; if (B[1]) eqOv[B[1].id] = { w: 'perforin' }; for (const id in eqOv) S.mem[id].eq.w = eqOv[id].w; }
        BT.pbuf = {};
        for (const m of partyM()) {
          const hf = pk([1, 1, 0.9, 0.75, 0.6, 0.45, 0.35, 0.25, 0.12, 0.04, 0]);
          m.hp = hf === 0 && v % 3 ? 1 : Math.round(mhp(m) * hf); m.mp = Math.round(mmp(m) * pk([1, 1, 0.7, 0.4, 0.2, 0.08, 0]));
          m.st = {}; m.defend = false;
          if (m.hp > 0) { if (rnd() < 0.12) m.st.poison = 1; if (rnd() < 0.08) m.st.silence = 3; if (rnd() < 0.06) m.st.sleep = 1; if (rnd() < 0.05) m.st.paralyze = 1; }
          BT.pbuf[m.id] = { atk: pk([0, 0, 0, 1, 2, -1]), def: pk([0, 0, 0, 1, 2, -1]) };
        }
        // 道具
        if (rnd() < 0.6) for (const id of HEALI) if (rnd() < 0.4) S.items[id] = 1 + Math.floor(rnd() * 3);
        if (rnd() < 0.25) for (const id of Object.keys(S.items)) if (rnd() < 0.5) delete S.items[id];
        // 敵
        BT.r = r;
        const boss = v % 4 === 1 || holy;
        let en;
        if (boss) { en = [mkEnemy(sn.bossDef, r)]; en[0].boss = true; if (rnd() < 0.3) en.push(...makeTroop(Math.min(8, r)).slice(0, 2)); }
        else en = makeTroop(r);
        if (rnd() < 0.08) en.push(mkEnemy(GD.RARE, r));
        for (const e of en) {
          e.hp = Math.max(1, Math.round(e.mhp * pk([1, 1, 0.8, 0.5, 0.3, 0.1, 0.02])));
          if (rnd() < 0.3) e.mp = 0;
          if (rnd() < 0.15) e.st.sleep = 1; if (rnd() < 0.1) e.st.paralyze = 1; if (rnd() < 0.1) e.st.silence = 2; if (rnd() < 0.1) e.st.poison = 1;
          e.buf = { atk: pk([0, 0, 0, -1, -2, 1]), def: pk([0, 0, 0, -1, -2, 1]) };
        }
        if (en.length > 1 && rnd() < 0.2) { const d = en[en.length - 1]; d.alive = false; d.hp = 0; }
        BT.en = en; BT.boss = boss; BT.turn = 1 + Math.floor(rnd() * 8); BT.held = null; BT.numb = null; BT.askT = 0; BT.kt = pk([0, 0, 1, 2, 3]); BT.ktN = 0; BT.lure = 0; BT.ktHold = false; BT.ktBad = 1; BT.swT = 0; BT.ent = {}; for (const m of partyM()) { m._ent = 0; m._tg = null; } S.nouse = rnd() < 0.2 ? { [pk(HEALI)]: 1 } : {}; S.wk = {}; if (rnd() < 0.5) S.wk[en[0].def.name] = 1; for (const k in BONES) delete BONES[k];
        if (holy) { const e = en[0]; e.holyLock = true; const pu = pk([null, BT.turn - 1, BT.turn, BT.turn + 1]); if (pu != null) e._poreUntil = pu; if (rnd() < 0.3) e.hp = 1; }
        BT.maxHit = pk([0, 0, Math.round(mhp(battleM()[0]) * pk([0.1, 0.3, 0.6, 0.9]))]);
        BT.resv = {}; for (const id of Object.keys(S.items)) if (rnd() < 0.15) BT.resv[id] = 1;
        const st = {
          snap: si, r, boss, turn: BT.turn, kt: BT.kt, nouse: Object.keys(S.nouse), wk: Object.keys(S.wk), hold: null, maxHit: BT.maxHit, resv: cl(BT.resv), items: cl(S.items), eq: eqOv,
          mem: partyM().map(m => ({ id: m.id, hp: m.hp, mp: m.mp, st: cl(m.st), ba: BT.pbuf[m.id].atk, bd: BT.pbuf[m.id].def })),
          en: en.map(e => ({ dn: e.def.name, n: e.name, hp: e.hp, mhp: e.mhp, mp: e.mp, atk: e.atk, df: e.df, ba: e.buf.atk, bd: e.buf.def, st: cl(e.st), boss: !!e.boss, metal: !!e.metal, weak: e.weak ? [].concat(e.weak).join(',') : null, resist: e.resist ? [].concat(e.resist).join(',') : null, role: e.role || '', mini: !!e.mini, magM: e.magM || 1, alive: e.alive !== false, hl: !!e.holyLock, pu: e._poreUntil == null ? -1 : e._poreUntil })),
          dec: {}
        };
        for (const tk of TACS) {
          S.tac = {}; for (const m of partyM()) setTac(m.id, tk);
          const row = {};
          for (const m of battleM()) {
            if (m.hp <= 0) continue;
            const c = tacDecide(m);
            const t = c.t == null ? null : Array.isArray(c.t) ? { g: c.t.map(x => en.indexOf(x)) } : en.includes(c.t) ? { e: en.indexOf(c.t) } : { a: c.t.id };
            row[m.id] = { type: c.type, id: c.id || null, t, guard: tacWantsGuard(m) };
          }
          st.dec[tk] = row;
        }
        S.tac = {}; for (const m of partyM()) setTac(m.id, 'bal'); st.hold = !!ktAutoHold();
        res.states.push(st);
      }
    });
    res.errors = errors; console.error = _ce;
    return res;
  }, { snaps, PER });
  fs.writeFileSync(path0.join(__dirname, 'tk_tactics.json'), JSON.stringify(out));
  const types = {}; for (const s of out.states) for (const k in s.dec) for (const id in s.dec[k]) { const d = s.dec[k][id]; const key = k + ':' + d.type; types[key] = (types[key] || 0) + 1; }
  console.log('states', out.states.length, 'errors', out.errors.length, out.errors.slice(0, 3), 'pageerrs', errs.length); console.log(JSON.stringify(types));
  await b.close();
})();
