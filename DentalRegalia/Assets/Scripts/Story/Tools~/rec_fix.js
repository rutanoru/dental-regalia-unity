// 差しかえの 規則 913 個の 元の 文を、交流・絆・依頼・サイドストーリー・旗・顔ぶれ・地図を 変えた 状態で STORY2.fix に 通す
const { boot } = require('./rec_lib'); const fs = require('fs');
(async () => { const { b, p } = await boot();
 const F = JSON.parse(fs.readFileSync('/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/fix.json', 'utf8'));
 const un = c => Array.isArray(c) && (c[0] === 'mur' || c[0] === 'epi' || c.slice(1).some(un));
 const R = F.whole.map(e => [e[0], e[2]]).concat(F.list.map(e => [e[1], e[3]])), bad = new Set(R.filter(e => un(e[1])).map(e => e[0]));
 const keys = [...new Set(R.map(e => e[0]))].filter(k => ![...bad].some(z => k.includes(z)) && k.length >= 4);
 let seed = 7; const rnd = () => (seed = (seed * 1103515245 + 12345) % 2147483648) / 2147483648, pick = a => a[Math.floor(rnd() * a.length)];
 const FL = ['boss1', 'boss2', 'boss3', 'boss6', 'boss7', 'clear', 'fall', 'kinri', 'oath', 's2_otto', 'sword', 'ura_clear'], V = { s2_king: [0, 1, 2], s2_kr: [0, 1, 2, 3], s2_lux: [0, 1, 9], s2_nox: [0, 1, 2], s2_recall: [0, 1, 2] };
 const KL = ['king', 'nox', 'queen', 'rin', 'salt', 'vice', 'lux'], Q = ['q_r2_1', 'q_r4_2', 'q_r5_1', 'q_r6_1', 'q_r7_3'], SS = ['johan', 'kai', 'kaiFate', 'mira'], MAP = ['T0', 'F0', 'U1', 'I1_academy', 'I2_academy', 'I3_academy', 'I4_academy', 'I5_academy', 'I6_academy', 'I7_academy'], P = ['masha', 'rin', 'ganz', 'nox', 'salt', 'vice', 'puru', 'lux'];
 const sts = []; for (let i = 0; i < 60; i++) { const full = i === 1, zero = i === 0, h = () => full ? true : zero ? false : rnd() < 0.5; const s = { step: full ? 18 : zero ? 0 : Math.floor(rnd() * 19), f: {}, kl: {}, bl: {}, q: {}, ss: {}, pg: full ? 8 : zero ? 0 : pick([0, 6, 7, 8]), keep: h(), map: pick(MAP), party: ['hero'].concat(P.filter(h)) };
  FL.forEach(k => { if (h()) s.f[k] = true; }); for (const k in V) { const v = pick(V[k]); if (v && !zero) s.f[k] = v; } KL.forEach(k => { s.kl[k] = full ? 10 : zero ? 0 : Math.floor(rnd() * 11); }); s.bl.lux = full ? 10 : zero ? 0 : pick([0, 4, 5, 8]); Q.forEach(k => { if (h()) s.q[k] = pick([1, 2]); }); SS.forEach(k => { s.ss[k] = zero ? 0 : full ? 2 : pick([0, 1, 2]); }); sts.push(s); }
 const st0 = fs.readFileSync('state_ura.json', 'utf8');
 const out = await p.evaluate(([j, sts, keys]) => { const tab = [], ix = new Map(), res = []; const id = t => { if (!ix.has(t)) { ix.set(t, tab.length); tab.push(t); } return ix.get(t); };
  const err = []; for (const s of sts) { S = JSON.parse(j); SCENE = 'map'; delete S.flags.kid; for (const x of s.party) if (!S.party.includes(x)) { try { joinParty(x, 40); } catch (e) { err.push(x + e.message); } } S.party = s.party.slice(); if (!s.party.includes('lux')) delete S.mem.lux; S.flags = Object.assign({ prologue: true, mashaJoin: true }, s.f);
   S.kz = { lv: Object.assign({}, s.kl) }; S.bond = { lux: { lv: s.bl.lux, c: { towns: {}, wins: 0, clean: 0, fam: {} }, b: {} } }; S.flags.qx = {}; for (const k in s.q) S.flags.qx[k] = { s: 2, ch: s.q[k] }; const D = SIDESTORY.D(); Object.assign(D.st, s.ss); D.pg = s.pg; if (s.keep) D.keep.hairpin = true;
   try { setMap(s.map, 5, 5, 'up'); } catch (e) { CUR = { id: s.map }; } S.step = s.step; res.push(keys.map(k => id(STORY2.fix(k)))); } return { tab, res, err }; }, [st0, sts, keys]);
 let ch = 0; for (let i = 0; i < keys.length; i++) if (new Set(out.res.map(r => r[i])).size > 1) ch++;
 console.log('文', keys.length, '外した', bad.size, '状態', sts.length, '状態で変わる文', ch, '表', out.tab.length, 'err', out.err.slice(0, 5));
 fs.writeFileSync('tk_fix.json', JSON.stringify({ keys, sts, tab: out.tab, res: out.res })); await b.close(); })();
