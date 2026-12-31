// tk_balance.json の もとを 作る。TK の 本物の 戦闘処理(http://127.0.0.1:8792)で 話の 流れどおりに 進め、各ボスの 直前の 仲間と 勝率を 出す。
//  使い方: NODE_PATH=$(npm root -g) TACK=bal TRIALS=40 DIFF=normal STUDY=1 ACC=0.6 SEED=1 node capture_tk_balance.js > <DIFF>_<STUDY>_<正答率>_<SEED>.txt
//   (normal/1/0.6・normal/0/0・ronin/0/0.6・patient/0/0.6 を SEED 1〜4)。各行 JSON、最後の 行の dump が 直前の 仲間。
// ツクール版:本物の戦闘処理で、話の流れどおりに進めたときの強さと勝率を測る
const { chromium } = require('playwright');
const ACC = +(process.env.ACC || 0.6), TRIALS = +(process.env.TRIALS || 12), SEED = +(process.env.SEED || 1);
const MODS = process.env.MODS || '';
const CHESTS = +(process.env.CHESTS || 1), TUNE = process.env.TUNE || '';
const TACK = process.env.TACK || '';
const DIFF = process.env.DIFF || 'normal', STUDY = +(process.env.STUDY || 0), P0 = +(process.env.P0 || 0);
(async () => {
  const b = await chromium.launch(); const p = await b.newPage();
  p.on('console', m => { if (m.type()==='error' && /作戦/.test(m.text())) console.log('TACERR', m.text().slice(0,300)); }); p.on('pageerror', e => console.log('PAGEERR', String(e).slice(0, 200)));
  await p.goto(''+(process.env.OLD?'http://127.0.0.1:8795/index.html':'http://127.0.0.1:8792/index.html')+'' + (MODS ? '?' + MODS : ''));
  await p.waitForFunction(() => typeof SCENE !== 'undefined' && SCENE === 'title', null, { timeout: 60000 });
  await p.waitForTimeout(2500);
  const out = await p.evaluate(async ({ ACC, TRIALS, SEED, DIFF, STUDY, P0, CHESTS, TUNE, TACK, TUNE2 }) => {
    window.MODE=TACK;window.KTN={};window.PAIR=TUNE2.pair||null;window.BETS=TUNE2.bets||0;window.VT=0;window.QACC=TUNE2.q;window.SMX=TUNE2.x||'';window.SMG=TUNE2.g||.45;window.requestAnimationFrame=()=>0;// 乱数を固定(比較のため)
    let s0 = SEED * 2654435761 >>> 0; Math.random = () => { s0 ^= s0 << 13; s0 >>>= 0; s0 ^= s0 >> 17; s0 ^= s0 << 5; s0 >>>= 0; return s0 / 4294967296; };
    window.SPD=2; window.GV=0; window.XV=0; window.GC=0; const RX={}; window.EA={}; const nop = () => { }, anop = async () => { };
    const _st = window.setTimeout.bind(window); window.setTimeout = (fn, ms, ...a) => {VT+=ms||0; (window.__q=window.__q||(()=>{const c=new MessageChannel(),q=[];c.port1.onmessage=()=>{const f=q.shift();f&&f()};let n=0;return f=>{if(++n%300)Promise.resolve().then(f);else{q.push(f);c.port2.postMessage(0)}}})())(()=>fn(...a)); return 0;};
    Object.assign(window, { levelCard:()=>Promise.resolve(), blog: async (t,ms)=>{VT+=(ms||520)/[0.8,1,1.25,1.6][SPD];},  wait:async(ms)=>{VT+=ms||0}, BWAIT:async(ms)=>{VT+=ms||0}, se: nop, me: nop, bgm: nop, bgs: nop, flash: nop, shake: nop, popA: nop, popE: nop, fxAt: nop, playAnim: (n)=>{ try{const a=ANIM_N&&ANIM_N[n]; return 0;}catch(e){return 0} }, svMotion: nop, refreshStatus: nop, actorAnim: nop, toast: nop });
    BW = { cmd: { style: {} } }; OPT.sv = false;
    {const mc=new MessageChannel(),q=[];mc.port1.onmessage=()=>{const f=q.shift();f&&f()};window.setTimeout=f=>{q.push(f);mc.port2.postMessage(0);return 1};window.setInterval=()=>1;}
    newGame('テスト'); S.diff = DIFF;
    if (TUNE) { const t = JSON.parse(TUNE); for (const k in (t.d || {})) Object.assign(KIN.DIFFS[k], t.d[k]); if (t.fix) for(const k in t.fix)Object.assign(KIN.BOSS_FIX[k],t.fix[k]); if (t.reg) KIN.REG_FIX = t.reg; if (t.expk) Object.assign(KIN.EXPK, t.expk); }
    const log = [], PACE_NEW = !!(KIN.PACE_R);
    const use = {}; if (TACK) { const _d = tacDecide; tacDecide = function (m) { const c = _d(m); const k = m.id+':'+(c.id||c.type); use[k] = (use[k]||0)+1; return c; }; const _e = console.error; }
    function smartCmds(){ BT.resv={};S.tac=S.tac||{};const free=[];for(const m of battleM()){S.tac[m.id]='bal';m.defend=false;if(m.hp<=0||m.st.sleep||m.st.paralyze||heldOf(m)||m._ent===BT.turn)continue;free.push(m)}
 if(MODE==='turtle'){const c=aliveE().some(e=>e.charge&&!e.st.sleep&&!e.st.paralyze);BT.ktHold=c||(BT.kt||0)<2;/A/;return free.map(m=>c?{type:'defend',m}:{type:'auto',m})}const out=new Map();const ch=aliveE().filter(e=>e.charge&&chargeEst(e,free[0]||battleM()[0])>=0&&!e.st.sleep&&!e.st.paralyze);
 for(const e of ch){const A=GD.EACTS[e.charge.id]||{};let cut=false;
  if(A.brk&&!/B/.test(SMX)){for(const m of free){if(out.has(m)||m.st.silence)continue;const sp=knownSpells(m).filter(x=>GD.SPELLS[x].kind==='dmg'&&GD.SPELLS[x].elem===A.brk&&m.mp>=GD.SPELLS[x].mp).sort((a,b)=>GD.SPELLS[b].pw[0]-GD.SPELLS[a].pw[0])[0];if(sp&&P(m,'spd')>e.spd*1.05){const s=GD.SPELLS[sp];out.set(m,{type:'spell',m,id:sp,t:s.tgt==='group'?[e]:e});cut=true;break}}}
  if(!cut&&e.charge.t&&!/W/.test(SMX)){const g=free.find(m=>!out.has(m)&&m!==e.charge.t&&knownSkills(m).includes('solder')&&m.mp>=2&&chargeEst(e,e.charge.t)>e.charge.t.hp*.4);if(g){out.set(g,{type:'skill',m:g,id:'solder',t:null});cut='wall'}}
  if(cut!==true&&!/G/.test(SMX))for(const m of free)if(!out.has(m)&&cut!=='wall'&&chargeEst(e,m)>=m.hp*(canEdge(A)?SMG:.8))out.set(m,{type:'defend',m});}
 return free.map(m=>out.get(m)||(tacWantsGuard(m)&&!out.size?{type:'defend',m}:{type:'auto',m}))}
    function autoCmds() { BT.resv = {}; const cmds = []; for (const m of battleM()) { S.tac = S.tac || {}; S.tac[m.id] = MODE; m.defend = false; if (m.hp <= 0 || m.st.sleep || m.st.paralyze || heldOf(m)) continue; cmds.push(tacWantsGuard(m) ? { type: 'defend', m } : { type: 'auto', m }); } return cmds; }
    const E = (m, k) => P(m, k);
    // ---- 行動の選び方(ふつうの遊び方) ----
    function estPhys(m, e, mul) { return Math.max(0.5, (E(m, 'atk') * bmul(BT.pbuf[m.id].atk)) / 2 - e.df * bmul(e.buf.def) / 4) * (mul || 1); }
    function ai(boss) {
      const cmds = []; const al = aliveE();
      for (const m of battleM()) {
        if (m.hp <= 0 || m.st.sleep || m.st.paralyze || heldOf(m)) continue;
        if(/K/.test(MODE)&&al.some(e=>e.bones)&&!cmds.some(c=>c._k)){const h=knownSpells(m).find(id=>['heal','healp'].includes(GD.SPELLS[id].kind)&&m.mp>=GD.SPELLS[id].mp);if(h&&!m.st.silence){cmds.push({type:'spell',m,id:h,t:m,_k:1});continue}}
        { const d=aliveE().reduce((a,e)=>a+chargeEst(e,m),0); if(d>0&&d>=m.hp*(/G/.test(MODE)?.4:.6)){cmds.push({type:'defend',m});m.defend=true;continue;} }
        const sp = knownSpells(m).filter(id => !GD.SPELLS[id].fieldOnly).map(id => [id, GD.SPELLS[id]]);
        const sk = knownSkills(m).map(id => [id, GD.SKILLS[id]]);
        const dead = battleM().filter(a => a.hp <= 0);
        const planned=/D/.test(MODE)?cmds.filter(c=>c.id&&((GD.SPELLS[c.id]||GD.ITEMS[c.id]||{}).kind||'').match(/^heal/)):[];const allPl=planned.some(c=>c.t==null);const hurt = aliveM().filter(a => !(allPl||planned.some(c=>c.t===a)) && a.hp < mhp(a) * (/H/.test(MODE)?.6:.42)).sort((a, b) => a.hp / mhp(a) - b.hp / mhp(b));
        const canSpell = !m.st.silence;
        // 蘇生
        const rv = sp.filter(([id, s]) => s.kind === 'revive' && m.mp >= s.mp && canSpell).sort((a, b) => (b[1].ratio || 0) - (a[1].ratio || 0));
        if (dead.length && rv.length) { cmds.push({ type: 'spell', m, id: rv[0][0], t: dead[0] }); continue; }
        if (dead.length && S.items.aed > 0 && !cmds.some(c => c.type === 'item' && c.id === 'aed')) { cmds.push({ type: 'item', m, id: 'aed', t: dead[0] }); continue; }
        // 回復
        const hl = sp.filter(([id, s]) => (s.kind === 'heal' || s.kind === 'healp') && m.mp >= s.mp && canSpell);
        if (hurt.length) {
          const groupHurt = !allPl && aliveM().filter(a => a.hp < mhp(a) * (/H/.test(MODE)?.75:.6)).length >= 2;
          const all = hl.filter(([id, s]) => s.tgt === 'allies' || s.kind === 'healp').sort((a, b) => b[1].pw[0] - a[1].pw[0]);
          const one = hl.filter(([id, s]) => !(s.tgt === 'allies' || s.kind === 'healp')).sort((a, b) => b[1].pw[0] - a[1].pw[0]);
          if (groupHurt && all.length) { cmds.push({ type: 'spell', m, id: all[0][0], t: null }); continue; }
          if (one.length) { const need = mhp(hurt[0]) - hurt[0].hp; const fit = one.find(([id, s]) => s.pw[0] * 0.9 >= Math.min(need, 300)) || one[0]; cmds.push({ type: 'spell', m, id: fit[0], t: hurt[0] }); continue; }
          if (hurt[0].hp < mhp(hurt[0]) * 0.3) { const its = ['hap', 'fgel', 'xgum', 'gum'].filter(i => S.items[i] > 0 && !cmds.some(c => c.type === 'item' && c.id === i)); if (its.length) { cmds.push({ type: 'item', m, id: its.includes('xgum') && mhp(hurt[0]) > 120 ? 'xgum' : its[its.length - 1], t: hurt[0] }); continue; } }
        }
        // 攻撃:いちばん 効く 手
        const mpReserve = hl.length ? Math.max(...hl.map(([, s]) => s.mp)) * 2 : 0;
        let best = { score: 0, cmd: null };
        const weakest = al.slice().sort((a, b) => a.hp - b.hp)[0];
        for (const e of al) { const d = estPhys(m, e)*hitMul(e,'phys'); if (d > best.score) best = { score: d * (e === weakest ? 1.05 : 1), cmd: { type: 'attack', m, t: e } }; }
        const intM = 1 + E(m, 'int') / 220;
        const extra = boss ? 1.25 : 1.6; // 雑魚戦では MPを 惜しむ
        for (const [id, s] of sp) {
          if (s.kind !== 'dmg' || m.mp < s.mp || !canSpell) continue; if (m.mp - s.mp < mpReserve && !boss) continue;
          const per = (s.pw[0] + s.pw[1]) / 2 * intM; const ts = s.tgt === 'enemies' ? al : s.tgt === 'group' ? al.filter(e => e.def.name === al[0].def.name) : [weakest];
          const tot = ts.reduce((a, e) => a + Math.min(e.hp, per * elemMul(e, s.elem)*hitMul(e,'mag',s.elem)), 0);
          if (tot > best.score * extra) best = { score: tot / extra, cmd: { type: 'spell', m, id, t: s.tgt === 'group' ? ts : weakest } };
        }
        for (const [id, s] of sk) {
          if (!(s.kind === 'phys' || s.kind === 'multi') || m.mp < s.mp) continue; if (m.mp - s.mp < mpReserve && !boss) continue;
          const hits = s.hits ? (s.hits[0] + s.hits[1]) / 2 : 1; const ts = s.tgt === 'enemies' ? al : s.tgt === 'random' ? [weakest] : s.tgt === 'group' ? al.filter(e => e.def.name === al[0].def.name) : [weakest];
          const tot = ts.reduce((a, e) => a + Math.min(e.hp * 1.2, estPhys(m, e)*hitMul(e,'phys') * (s.mul || 1) * hits), 0);
          const cost = s.mp ? extra : 1;
          if (tot > best.score * cost) best = { score: tot / cost, cmd: { type: 'skill', m, id, t: s.tgt === 'group' ? ts : weakest } };
        }
        cmds.push(best.cmd || { type: 'attack', m, t: weakest });
      }
      return cmds;
    }
    async function fight(troop, o) {
      const v0=VT,ord0=S.party.slice(); BT.gate=0; BT.maxHit=0;partyM().forEach(m=>m._ent=0); BT.resv={}; BT.kt=0;BT.ktN=0;BT.lure=0;BT.ktHold=false;BT.ktBad=1;BT.swT=0;BT.ent={}; BT.en = troop; BT.boss = !!o.boss; BT.r = o.r; BT.turn = 0; BT.escTry = 0; BT.anims = []; BT.fx = []; BT.pops = [];
      BT.pbuf = {}; for (const m of partyM()) { BT.pbuf[m.id] = { atk: 0, def: 0 }; m.defend = false; }
      let res = null;
      while (!res && BT.turn < 80) {
        BT.turn++; const patient=S.diff==='patient';
        if(patient){if(BT.turn%2===1)ktAnswer(true)}
        else if(BT.boss||BT.turn===1){let pok=BT.boss&&QACC!=null?QACC:ACC,bet=false;if(BETS){const sure=Math.random()<.4;pok=sure?.95:((BT.boss&&QACC!=null?QACC:ACC)-.38)/.6;bet=sure&&(BT.kt||0)<2}ktAnswer(Math.random()<pok,bet)}
        BT.ktHold=/H/.test(SMX)?false:ktAutoHold();
        const w0=/G/.test(MODE);const cmds = MODE==='smart'||MODE==='turtle' ? smartCmds() : MODE&&!/^man/.test(MODE) ? autoCmds() : ai(o.boss);
        BT.mul=ktFire(); if(BT.ktN>=2){KTN[BT.ktN]=(KTN[BT.ktN]||0)+1} if(BT.ktN>=3)for(const m of aliveM())m.hp=Math.min(mhp(m),m.hp+Math.round(mhp(m)*.2));
        res = await actionPhase(cmds);
      }
      S.party.splice(0,S.party.length,...ord0);for (const m of partyM()) { m.st = {}; m.defend = false; }
      if (res === 'win') { const g0=S.gold; await victory(); GV+=S.gold-g0; for(const e of BT.en) XV+=e.exp; }
      const dead=battleM().filter(m=>m.hp<=0).length; const hpp=battleM().reduce((a,m)=>a+Math.max(0,m.hp)/mhp(m),0)/battleM().length; return { res: res || 'timeout', turns: BT.turn, dead, hpp, vt:VT-v0 , maxHit:BT.maxHit};
    }
    // 戦闘の あとの 手当て(回復呪文 → 薬)。MPが 尽きたら 宿へ 戻る(数える)
    let innTrips = 0, wipes = 0;
    function restAfter() {
      for (let guard = 0; guard < 20; guard++) {
        const hurt = partyM().filter(a => a.hp > 0 && a.hp < mhp(a) * 0.65).sort((a, b) => a.hp / mhp(a) - b.hp / mhp(b));
        const dead = partyM().filter(a => a.hp <= 0);
        if (!hurt.length && !dead.length) return;
        let done = false;
        for (const m of partyM()) {
          if (m.hp <= 0) continue;
          const sp = knownSpells(m).map(id => [id, GD.SPELLS[id]]);
          if (dead.length) { const rv = sp.find(([id, s]) => s.kind === 'revive' && m.mp >= s.mp); if (rv) { m.mp -= rv[1].mp; dead[0].hp = Math.max(1, Math.round(mhp(dead[0]) * rv[1].ratio)); done = true; break; } }
          const hl = sp.filter(([id, s]) => s.kind === 'heal' && m.mp >= s.mp).sort((a, b) => a[1].mp - b[1].mp);
          if (hurt.length && hl.length) { const [id, s] = hl.find(([id, s]) => s.pw[0] >= (mhp(hurt[0]) - hurt[0].hp) * 0.6) || hl[hl.length - 1]; m.mp -= s.mp; const t = s.tgt === 'allies' ? partyM().filter(a => a.hp > 0) : [hurt[0]]; for (const a of t) a.hp = Math.min(mhp(a), a.hp + (s.pw[0] >= 999 ? 9999 : (s.pw[0] + s.pw[1]) / 2 * (1 + E(m, 'int') / 600))); done = true; break; }
        }
        if (!done) {
          const lowMP = partyM().every(m => { const hl = knownSpells(m).map(id => GD.SPELLS[id]).filter(s => s.kind === 'heal'); return !hl.length || m.mp < Math.min(...hl.map(s => s.mp)); });
          const crit = dead.length || partyM().some(a => a.hp < mhp(a) * 0.35);
          if (crit && lowMP) { innTrips++; healAll(); return; }
          return;
        }
      }
    }
    // ---- 物語の 流れ ----
    const JOIN = { 0: [['masha', 2]], 1: [['rin', 6]], 3: [['ganz', 16]], 4: [['nox', 24]], 5: [['salt', 30]], 6: [['nox', 36]], 8: [['rin', 40]] };
    const LEAVE = { 5: ['nox'], 6: ['rin'] };
    const YAMI = [['puru'],['pokkle'],['ciel'],['kohaku'],['grin'],['yata'],['iwao'],['lux']], ORD=['hero','ganz','rin','salt','nox','masha','puru','kohaku','grin','iwao','yata','lux','pokkle','ciel'];
    const order=()=>S.party.sort((a,b)=>ORD.indexOf(a)-ORD.indexOf(b)); const yami=(k,d)=>{if(!window.NOY)(YAMI[k]||[]).forEach(id=>{if(!S.party.includes(id)){joinParty(id,1);setLevel(S.mem[id],Math.max(1,S.mem.hero.lv-d));}});order();};
    const NB = PACE_NEW?[20,19,13,21,21,21,20,21,19]:[20,19,13,29,21,26,21,29,19];
    function shop(r) {
      const sh = GD.SHOPS[Math.min(7, GD.REGIONS[r].shop)];
      // 装備:戦闘に出る仲間から、武器 → 体 → 盾 → 頭 の順に 強い物を 買う
      for (const slot of ['w', 'a', 's', 'h']) for (const m of battleM()) {
        const key = slot === 'w' ? 'atk' : 'def';
        const cur = m.eq[slot] ? GD.EQUIPS[m.eq[slot]] : null; const cv = cur ? (cur[key] || 0) + (cur.int || 0) * 0.3 : 0;
        const opts = sh.equips.map(id => [id, GD.EQUIPS[id]]).filter(([id, e]) => e.slot === slot && canEquip(m, id)).sort((a, b) => ((b[1][key] || 0) + (b[1].int || 0) * 0.3) - ((a[1][key] || 0) + (a[1].int || 0) * 0.3));
        for (const [id, e] of opts) { const v = (e[key] || 0) + (e.int || 0) * 0.3; if (v <= cv) break; if (S.gold >= e.price) { S.gold -= e.price; if (m.eq[slot] && GD.EQUIPS[m.eq[slot]]) S.gold += Math.floor(GD.EQUIPS[m.eq[slot]].price / 2); m.eq[slot] = id; } break; }
      }
      // 薬
      const heal = sh.items.includes('xgum') ? 'xgum' : 'gum'; const pr = GD.ITEMS[heal].price; while ((S.items[heal] || 0) < 6 && S.gold >= pr) { S.gold -= pr; addItem(heal); }
      if (sh.items.includes('aed') && (S.items.aed || 0) < 1 && S.gold >= GD.ITEMS.aed.price) { S.gold -= GD.ITEMS.aed.price; addItem('aed'); }
    }
    const eqVal = (id, slot) => { const e = GD.EQUIPS[id]; if (!e) return 0; const key = slot === 'w' ? 'atk' : 'def'; return (e[key] || 0) + (e.int || 0) * 0.3; };
    function equipBest() {
      for (const m of battleM()) for (const slot of ['w', 'a', 's', 'h']) {
        const cur = m.eq[slot]; let best = cur, bv = cur ? eqVal(cur, slot) : 0;
        for (const id of Object.keys(S.equips)) { const e = GD.EQUIPS[id]; if (!e || e.slot !== slot || !canEquip(m, id) || !(S.equips[id] > 0)) continue; const v = eqVal(id, slot); if (v > bv) { bv = v; best = id; } }
        if (best !== cur) { if (cur) addEquip(cur, 1); addEquip(best, -1); m.eq[slot] = best; }
      }
    }
    let chestN = 0;
    async function chests(r) {
      window.getInfo = async () => { };
      const F = dunFloors(r);
      for (let f = 0; f < F; f++) { let n = 2; try { n = genDungeon(r, f).chests.length; } catch (e) { } for (let i = 0; i < n; i++) { {const g0=S.gold; await openChest(r, f, i); GC+=S.gold-g0;} chestN++; } }
    }
    const snap = () => JSON.parse(JSON.stringify({ mem: S.mem, party: S.party, items: S.items, gold: S.gold }));
    const restore = (x) => { const y = JSON.parse(JSON.stringify(x)); S.mem = y.mem; S.party = y.party; S.items = y.items; S.gold = y.gold; };
    const lvs = () => battleM().map(m => m.id[0] + m.lv).join(' ');
    if (P0) gainExp(S.mem.hero, P0);
    let studyQ = 0;
    function study(r, sessions) {
      for (let s = 0; s < sessions; s++) { let ok = 0; for (let q = 0; q < 20; q++) if (Math.random() < ACC) ok++;
        studyQ += 20; S.gold += ok * (4 + r * 3);
        for (const m of partyM()) { const need = GD.expTotal(m.lv + 1) - GD.expTotal(m.lv); const e = Math.max(2, Math.round(need * (window.KIN ? KIN.D().study : 0.03))) * ok; gainExp(m, e); } }
    }
    for (let r = 0; r <= 8; r++) {
      (JOIN[r] || []).forEach(([id, lv]) => joinParty(id, lv)); order();
      if (r === 8) { /* 最終 */ }
      healAll(); shop(r);
      if (CHESTS) { await chests(r); equipBest(); shop(r); }
      let wins = 0, loss = 0, turns = 0, dmgTaken = 0, n = 0, vtt=0;
      for (let i = 0; i < NB[r]; i++) {
        const before = battleM().reduce((a, m) => a + m.hp, 0), maxh = battleM().reduce((a, m) => a + mhp(m), 0);
        const res = await fight(makeTroop(r), { r }); if(res.res==='win'&&typeof squadRest==='function')squadRest();
        n++; turns += res.turns; vtt+=res.vt; if (res.res === 'win') wins++; else { loss++; wipes++; S.gold = Math.floor(S.gold * (1 - (window.KIN ? KIN.D().lose : 0.5))); healAll(); }
        const after = battleM().reduce((a, m) => a + Math.max(0, m.hp), 0); dmgTaken += Math.max(0, before - after) / maxh;
        restAfter();
        if (i === Math.floor(NB[r] / 2)) shop(r);
      }
      // 学院(ボスの前に STUDY 回)
      if (r > 0) study(r, STUDY);
      yami(r,3);   // 奥の 手前で 闇の 仲間を 取りもどす
      // ボス:満タンで 挑む
      shop(r); healAll();
      const pre = snap(); const def = bossDef(r); (window.DUMP=window.DUMP||[]).push(JSON.parse(JSON.stringify({r,step:S.step,def:GD.BOSSES.indexOf(def),mem:Object.fromEntries(S.party.map(i=>[i,S.mem[i]])),party:S.party,items:S.items,kz:S.kz||{},bond:S.bond||{},flags:{gzm:!!(S.flags&&S.flags.gzm),rura:!!(S.flags&&S.flags.rura)}}))); let bw = 0, bt = 0, bd=0, bh=0, bv=0, mx=0;
      const bossLv = def.ml;
      const X=[];const PM=PAIR||[TACK];for(const mode of PAIR?PAIR.slice(1).concat(PAIR[0]):[TACK]){bw=bt=bd=bh=bv=mx=0;MODE=mode;for (let k = 0; k < TRIALS; k++) { s0=((SEED*1000+r*100+k)*2654435761>>>0)||1; restore(pre); healAll(); const res = await fight([mkEnemy(def, r)], { r, boss: true }); if (res.res === 'win') bw++; bt += res.turns; bd+=res.dead; bh+=res.hpp; bv+=res.vt; mx=Math.max(mx,res.maxHit); } X.push([mode,bw,TRIALS,+(bt/TRIALS).toFixed(1)]);} MODE=TACK;
      restore(pre); healAll();
      // 本番(勝つまで:負けたら 1 回ぶん 稼いでから)
      let tries = 0, grind = 0;
      while (tries < 6) { tries++; const res = await fight([mkEnemy(def, r)], { r, boss: true }); healAll(); if (res.res === 'win') break; for (let g = 0; g < 5; g++) { await fight(makeTroop(r), { r }); grind++; restAfter(); } healAll(); }
      log.push({ r, X, party: lvs(), bossLv, rand: { n, win: wins, avgTurns: +(turns / n).toFixed(1), sec:+(vtt/n/1000).toFixed(1), hpLossPerBattle: +(dmgTaken / n * 100).toFixed(0) + '%' }, boss: { name: def.name, winRate: bw + '/' + TRIALS, avgTurns: +(bt / TRIALS).toFixed(1), dead:+(bd/TRIALS).toFixed(1), hpLeft:+(bh/TRIALS*100).toFixed(0), sec:+(bv/TRIALS/1000).toFixed(0), maxHit:mx, minMhp:Math.min(...battleM().map(mhp)) }, triesToBeat: tries, grindBattles: grind, gold: S.gold, inn: innTrips, gv:GV, gc:GC, xv:XV, wipes, studyQ, chestN, gear: battleM().map(m => ['w','a','s','h'].map(k => m.eq[k] || '-').join('/')).join(' ') });
      (LEAVE[r] || []).forEach(id => leaveParty(id));
      S.flags['boss' + r] = true;
    }
    log.push({ use, KTN, dump: DUMP }); return log;
  }, { ACC, TRIALS, SEED, DIFF, STUDY, P0, CHESTS, TUNE, TACK, TUNE2: JSON.parse(process.env.SM||'{}') });
  for (const l of out) console.log(JSON.stringify(l));
  await b.close();
})();
