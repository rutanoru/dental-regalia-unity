// 仲間・旗の 組ごとに、まとめた 台本(story_events.json)が TK の 文と 同じ 文を 出すか。試験の 正解 StoryTkCombos も 作る
const fs = require('fs'); const [, , EV, CONDS, OUTF] = process.argv; const D = JSON.parse(fs.readFileSync(EV)), rows = fs.readFileSync(CONDS, 'utf8').trim().split('\n').map(l => JSON.parse(l));
const cond = (c, s) => { if (c == null) return true; const [o, a, b] = c; switch (o) { case 'and': return c.slice(1).every(x => cond(x, s)); case 'or': return c.slice(1).some(x => cond(x, s)); case 'not': return !cond(a, s); case 'has': return s.party.has(a); case 'val': return s.f[a] === b; case 'flag': case 'f': return !!s.f[a]; case 'keep': return !!(s.f.ss && s.f.ss.keep[a]); case 'nkgot': return ['puru','yata','grin','pokkle','iwao','kohaku','ciel','lux'].filter(k => s.f['nkBack_' + k] || s.party.has(k)).length >= a; case 'kl': case 'bl': case 'q': return false; } throw new Error('式 ' + JSON.stringify(c)); };
const val = (k, s) => k[0] === '@' ? String(s.party.has(k.slice(1))) : s.f[k] == null || s.f[k] === false ? 'false' : String(s.f[k]);
function ev(L, s, out) { for (const o of L) { switch (o.op) {
  case 'say': case 'narr': for (const t of String(o.t).split('\f')) out.push(t); break;
  case 'choice': out.push('?' + o.q); ev(o.branches[0], s, out); break;
  case 'case': { const v = val(o.flag, o.at0 && s.f0 ? { party: s.party, solo: s.solo, f: s.f0 } : s), q = o.of[v] || (v === 'true' ? o.of['1'] : v !== 'false' ? o.of.true : null) || o.ops; ev(q || [], s, out); break; }
  case 'if': ev((cond(o.c, s) ? o.ops : o.els) || [], s, out); break;
  case 'menu': for (const L of [o.first[0], o.repeat[0], o.first[1], o.repeat[1]]) ev(L, s, out); break;   // 記録の 選び方 0,0,1,1,2(問いの 文は 記録に 出ない)
  case 'sideEpilogue': out.push('#EPI'); break; case 'kidCarry': out.push('#KC'); break;
  case 'flag': s.f[o.k] = o.v; break; case 'join': s.party.add(o.id); break; case 'leave': s.party.delete(o.id); break;
  case 'roam': for (const q of o.spots) { ev(q.first || [], s, out); ev(q.again || [], s, out); } for (const z of o.zones) ev(z.ops || [], s, out); break;
} } return out; }
const epi = (T) => { const a = T.indexOf('―― それぞれの その後 ――'), b = T.findIndex((t, i) => i > a && /^ひとつの 旅が 終わった。/.test(t)); return a < 0 || b < 0 ? T : [...T.slice(0, a), '#EPI', ...T.slice(b + 1)]; };
const kc = (T) => { const i = T.findIndex(t => t.startsWith('……森で 過ごした あの日の ことは')); return i < 0 ? T : [...T.slice(0, i), '#KC', ...T.slice(i + 2)]; };
const norm = (T) => kc(epi(T.filter(t => /^(say|narr|choice)\|/.test(t)).flatMap(t => t.startsWith('choice|') ? ['?' + t.slice(7)] : t.slice(t.indexOf('|') + 1).split('\f'))));
let skip = 0, n = 0, ng = 0, un = 0; const fx = [];
for (const r of rows) { if (!r.combo || /v\.nk === /.test(r.code)) continue;   // nk の 旗・顔ぶれは 準備の 前の 値。cmp_all.js で 比べる
  if (/FUDA\(2\)/.test(r.code) || (r.code === 'await onMapEnter();' && !r.combo.length)) { skip++; continue; } const B = norm(r.base); const mk = (f) => { const s = { party: new Set(r.party), f: Object.assign({ gzm: true }, r.flags, /\/\*pin\*\//.test(r.code) ? { ss: { st: {}, end: {}, keep: { hairpin: true }, night: {}, pg: 0 } } : {}) }; for (const k in f || {}) { if (k[0] === '@') f[k] ? s.party.add(k.slice(1)) : s.party.delete(k.slice(1)); else s.f[k] = f[k]; } return s; };
  let id = null, best = -1; for (const k in D.scripts) { const T = ev(D.scripts[k].ops, mk(), []); const c = B.filter(x => T.includes(x)).length - Math.abs(T.length - B.length); if (c > best) { best = c; id = k; } }
  const T0 = ev(D.scripts[id].ops, mk(), []); if (JSON.stringify(T0) !== JSON.stringify(B)) { un++; console.log('元の 道が 合わない', r.code.slice(0, 60), id, T0.length, B.length, String(T0.find((x, i) => x !== B[i])).slice(0, 80), String(B.find((x, i) => x !== T0[i])).slice(0, 80)); }
  for (const c of r.combo) { if (c.err) { console.log('流せない', id, JSON.stringify(c.f), c.err.slice(0, 80)); continue; } n++; const A = norm(c.t), id2 = id === 'castle_stairs_again' && c.f.ura_intro === false ? 'castle_stairs' : id, T = ev(D.scripts[id2].ops, mk(c.f), []); const ok = JSON.stringify(A) === JSON.stringify(T); if (!ok) { ng++; const i = A.findIndex((x, i) => x !== T[i]); console.log('NG', id, JSON.stringify(c.f), 'TK', JSON.stringify(A[i] || '').slice(0, 70), 'U', JSON.stringify(T[i] || '').slice(0, 70)); }
    fx.push({ id: id2, party: [...mk(c.f).party], f: mk(c.f).f, t: A }); } }
console.log(`組 ${n} 合わない ${ng} 元の 道の 違い ${un} 別に 見る ${skip}`); if (OUTF) fs.writeFileSync(OUTF, JSON.stringify(fx));
