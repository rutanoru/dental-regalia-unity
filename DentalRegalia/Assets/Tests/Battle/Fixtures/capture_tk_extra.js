// tk_extra.json を 作る。TK の 本物の 戦闘処理(http://127.0.0.1:8792)で 裏ボス・闇の 仲間・回想の 勝率を 出す。
//  使い方: NODE_PATH=$(npm root -g) N=120 PART=0 PARTS=3 OUT=x0.json node capture_tk_extra.js(PART ごとの 配列を つなげて tk_extra.json に する)
//  闇の 仲間は tk_balance.json の 同じ 地方の ボス直前の 隊から、その 仲間だけを 抜いた もの。ほかは 決めた レベルと 装備。
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const N = +(process.env.N || 120), PART = +(process.env.PART || 0), PARTS = +(process.env.PARTS || 1);
const bal = JSON.parse(fs.readFileSync(path.join(__dirname, 'tk_balance.json')));
const W = ['w', 'a', 's', 'h'], eq = g => Object.fromEntries(g.split('/').map((x, i) => [W[i], x === '-' ? null : x]));
const G = (lv, party) => ({ lv, party: Object.keys(party), mem: Object.fromEntries(Object.entries(party).map(([k, g]) => [k, { lv, exp: 0, eq: eq(g) }])), items: { xgum: 6, hap: 4, fgel: 4, aed: 3 } });
const P7 = { hero: 'laser/sterile/leadScreen/microCrown', ganz: 'burner/sterile/leadScreen/microCrown', salt: 'cbctRod/sterile/fshield/microCrown', nox: 'masamune/sterile/fshield/microCrown' };
const P8 = { hero: 'granzyme/sterile/leadScreen/microCrown', rin: 'cbctRod/sterile/fshield/microCrown', salt: 'perforin/sterile/fshield/microCrown', ganz: 'mbHammer/sterile/leadScreen/microCrown' };
const P9 = { hero: 'voidShank/profRobe/royalShield/microCrown', rin: 'zircRod/profRobe/fshield/microCrown', salt: 'cbctRod/sterile/fshield/microCrown', ganz: 'mbHammer/sterile/leadScreen/microCrown' };
const PU = { hero: 'granzyme/profRobe/royalShield/microCrown', rin: 'zircRod/profRobe/fshield/microCrown', salt: 'perforin/sterile/fshield/microCrown', ganz: 'mbHammer/sterile/leadScreen/microCrown' };
const C = [];
for (const diff of ['normal', 'ronin']) {
  C.push({ foe: 'vice', r: 7, diff, snap: G(48, P7) }, { foe: 'boss9', r: 8, diff, snap: G(50, P8) }, { foe: 'boss9', r: 8, diff, snap: G(56, P8) });
  for (const lv of [60, 70]) { C.push({ foe: 'boss10', r: 9, diff, snap: G(lv, P9) }); for (const k of ['gaius', 'c1', 'c2', 'c3']) C.push({ foe: 'ura:' + k, r: 0, diff, snap: G(lv, PU) }); }
  const cf = bal.find(x => x.diff === diff && x.q === .6);
  for (const [id, r] of [['puru', 0], ['pokkle', 1], ['ciel', 2], ['kohaku', 3], ['grin', 4], ['yata', 5], ['iwao', 6], ['lux', 7]]) {
    const s = JSON.parse(JSON.stringify(cf.snaps.find(x => x.r === r))); s.party = s.party.filter(x => x !== id); delete s.mem[id]; if (s.bond) delete s.bond[id];
    C.push({ foe: 'nk:' + id, r, diff, snap: s });
  }
}
for (const diff of ['patient', 'normal', 'ronin']) for (const foe of ['s2:shadow', 's2:duel']) C.push({ foe, r: 0, diff, lux: 40, snap: { party: ['lux'], mem: {}, items: { gum: 5, xgum: 3 } } });
(async () => {
  const b = await chromium.launch(), p = await b.newPage(); p.on('pageerror', e => console.log('PE', String(e).slice(0, 200)));
  p.on('console', m => { if (m.text().startsWith('CASE')) console.log(m.text().slice(5)); });
  await p.goto('http://127.0.0.1:8792/index.html'); await p.waitForFunction(() => typeof SCENE !== 'undefined' && SCENE === 'title', null, { timeout: 60000 }); await p.waitForTimeout(1500);
  const out = await p.evaluate(async ({ C, N }) => {
    const nop = () => { }; window.requestAnimationFrame = () => 0;
    const c = new MessageChannel(), q = []; c.port1.onmessage = () => { const f = q.shift(); f && f(); }; let n = 0;
    const go = f => { if (++n % 300) Promise.resolve().then(f); else { q.push(f); c.port2.postMessage(0); } };
    window.setTimeout = (fn, ms, ...a) => { go(() => fn(...a)); return 0; };
    Object.assign(window, { BWAIT: async () => { }, wait: async () => { }, blog: async () => { }, levelCard: async () => { }, se: nop, me: nop, bgm: nop, bgs: nop, flash: nop, shake: nop, popA: nop, popE: nop, fxAt: nop, playAnim: () => 0, svMotion: nop, refreshStatus: nop, actorAnim: nop, toast: nop });
    BW = { cmd: { style: {} } }; OPT.sv = false; const RC = window.STORY2 && STORY2.RC;
    const foes = (f, r) => {
      if (f === 'vice') return [mkEnemy(VX.BOSS, 7)]; if (f.startsWith('boss')) return [mkEnemy(GD.BOSSES[+f.slice(4)], r)]; if (f.startsWith('ura:')) return [mkEnemy(URA.BOSS[f.slice(4)], 0)];
      if (f.startsWith('nk:')) return [mkEnemy(NKD.darkDef(f.slice(3)), r)];
      if (f === 's2:shadow') { const pool = GD.MONSTERS.filter(x => x.reg === 7), d = pool.find(x => /シャドウ|カゲ|影|ダーク/.test(x.name)) || pool[0]; return [0, 1].map(() => { const e = mkEnemy(Object.assign({}, d, { ml: 24, acts: ['atk', 'atk', 'double'] }), 7); e.hp = e.mhp = Math.round(e.mhp * 0.8); return e; }); }
      const e = mkEnemy(Object.assign({}, VX.BOSS, { ml: 30, acts: ['atk', 'vxThrust', 'atk'] }), 7); e.exp = 0; e.hp = e.mhp = 99999; e.atk = Math.round(e.atk * 0.7); return [e];
    };
    const R = [];
    for (let ci = 0; ci < C.length; ci++) {
      const k = C[ci], X = k.snap, rec = k.foe.startsWith('s2:'); let s0 = (ci * 77 + 5) * 2654435761 >>> 0;
      Math.random = () => { s0 ^= s0 << 13; s0 >>>= 0; s0 ^= s0 >> 17; s0 ^= s0 << 5; s0 >>>= 0; return s0 / 4294967296; };
      newGame('テスト'); S.diff = k.diff; S.flags.prologue = true; S.step = X.step || 0;
      const ids = k.lux ? ['lux'] : X.party; for (const id of ids) if (id !== 'hero') joinParty(id, 1);
      if (k.lux) { setLevel(S.mem.lux, k.lux); S.flags.broken = 1; X.mem.lux = { lv: k.lux, exp: 0, eq: Object.assign({}, S.mem.lux.eq) }; }
      else for (const id of ids) { const m = S.mem[id], g = X.mem[id]; m.lv = 1; m.exp = 0; setLevel(m, g.lv); m.eq = Object.assign({}, g.eq); if (g.seed) m.seed = Object.assign({}, g.seed); }
      S.party = ids.slice(); S.kz = JSON.parse(JSON.stringify(X.kz || {})); S.bond = JSON.parse(JSON.stringify(X.bond || {})); S.tac = {}; for (const id of ids) S.tac[id] = 'bal';
      let win = 0, T = 0, T2 = 0, lose = 0; const items = JSON.stringify(X.items), bond = JSON.stringify(S.bond), kz = JSON.stringify(S.kz);
      if (RC) RC.duel = k.foe === 's2:duel';
      for (let i = 0; i < N; i++) {
        S.items = JSON.parse(items); S.bond = JSON.parse(bond); S.kz = JSON.parse(kz); S.party = ids.slice(); healAll(); partyM().forEach(m => { m._ent = 0; m.st = {}; m.defend = false; });
        const boss = !rec, en = foes(k.foe, k.r); if (k.foe === 'boss9' || k.foe === 'ura:c3') { en[0].holyLock = true; en[0]._poreUntil = -1; en[0]._lockSeq = -1; BT._holyHint = 9; }
        Object.assign(BT, { en, boss, r: k.r, turn: 0, gate: 0, maxHit: 0, resv: {}, kt: 0, ktN: 0, lure: 0, ktHold: false, ktBad: 1, ent: {}, swT: 0, escTry: 0, anims: [], fx: [], pops: [], pbuf: {} }); for (const m of partyM()) BT.pbuf[m.id] = { atk: 0, def: 0 };
        let res = null;
        while (!res && BT.turn < 80) {
          BT.turn++; if (!rec) { if (k.diff === 'patient') { if (BT.turn % 2 === 1) ktAnswer(true); } else ktAnswer(Math.random() < .6, false); } BT.ktHold = ktAutoHold();
          const cm = []; for (const m of battleM()) { S.tac[m.id] = 'bal'; m.defend = false; if (m.hp <= 0 || m.st.sleep || m.st.paralyze || heldOf(m)) continue; cm.push(tacWantsGuard(m) ? { type: 'defend', m } : { type: 'auto', m }); }
          BT.mul = ktFire(); if (BT.ktN >= 3) for (const m of aliveM()) m.hp = Math.min(mhp(m), m.hp + Math.round(mhp(m) * .2)); res = await actionPhase(cm);
        }
        T += BT.turn; T2 += BT.turn * BT.turn; if (res === 'win') win++; else if (res === 'lose') lose++;
      }
      if (RC) RC.duel = false; const z = foes(k.foe, k.r).map(e => [e.mhp, e.atk, e.df, e.mag == null ? 0 : e.mag, e.spd]);
      k.tk = { n: N, win, lose, t: T / N, sd: Math.sqrt(Math.max(0, T2 / N - (T / N) ** 2)), foe: z, st: ids.map(id => [mhp(S.mem[id]), P(S.mem[id], 'atk'), P(S.mem[id], 'def'), P(S.mem[id], 'int'), P(S.mem[id], 'spd')]) }; R.push(k);
      console.log('CASE ' + [k.foe, k.diff, 'Lv' + (X.lv || k.lux || '-'), win + '/' + N, 'T' + (T / N).toFixed(1)].join(' '));
    }
    return R;
  }, { C: C.filter(x => !process.env.FOE || (x.foe + ' ' + x.diff + ' ' + (x.snap.lv || '')).match(process.env.FOE)).filter((x, i) => i % PARTS === PART), N });
  fs.writeFileSync(process.env.OUT || 'tk_extra.json', JSON.stringify(out)); await b.close();
})();
