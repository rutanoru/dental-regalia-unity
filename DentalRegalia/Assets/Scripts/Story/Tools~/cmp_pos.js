// TK を 実際の 速さで 流した 時の 立ち位置(tkpos.js)と、台本の 並びを 文ごとに 比べる。node cmp_pos.js <events> <台本> <pos.json> <state.json> [答え] [旗=値,…] [顔ぶれ]
const fs = require('fs'); const [,, ev, id, pf, sf, ans0, fl0, pt0] = process.argv; const D = JSON.parse(fs.readFileSync(ev)), P = JSON.parse(fs.readFileSync(pf)), St = JSON.parse(fs.readFileSync(sf)); const f = Object.assign({}, St.flags), party = new Set(pt0 ? pt0.split('+') : St.party);
for (const x of (fl0 || '').split(',').filter(Boolean)) { const [k, v] = x.split('='); f[k] = v === 'false' ? false : v === 'true' ? true : isNaN(+v) ? v : +v; }
const ans = (ans0 || '').split('+').filter(x => x !== '').map(Number); let k = 0; const N = t => String(t).replace(/\{H\}/g, 'H').replace(/^\[[^\]]*\]/, '').replace(/\s|「|」/g, '').slice(0, 26);
const out0 = [], side = []; let out = out0; let s = { m: null, h: null, f: null, a: new Map() }; const ff = { get x() { return s; } }; let solo = null;
const val = (q) => { if (q[0] === '@') return String((solo || party).has(q.slice(1))); const v = f[q]; return v == null || v === 0 || v === '' ? 'false' : String(v); };
const cond = c => { if (c == null) return true; const [o, a, b] = c; switch (o) { case 'and': return c.slice(1).every(cond); case 'or': return c.slice(1).some(cond); case 'not': return !cond(a); case 'has': return party.has(a); case 'val': return f[a] === b; case 'f': case 'flag': return !!f[a]; default: return false; } };
const DV = { up: [0, -1], down: [0, 1], left: [-1, 0], right: [1, 0] };
function go(L) { for (const o of L || []) { const A = o.a && typeof o.a === 'string' ? (o.a === 'hero' ? s.h : s.a.get(o.a)) : null;
  switch (o.op) {
    case 'say': case 'narr': for (const t of o.t.split('\f')) out.push({ t, m: s.m, h: s.h && [...s.h], f: s.f && s.f.map(q => [...q]), a: [...s.a.values()].map(q => [...q]) }); break;
    case 'roam': { const keep = { m: s.m, h: s.h, f: s.f, a: s.a }, k0 = k, o0 = out; out = side; for (const z of [...(o.spots || []), ...(o.zones || [])]) for (const L2 of [z.ops, z.first, z.again, z.act, z.repeat]) if (Array.isArray(L2)) { s.h = keep.h && [...keep.h]; s.a = new Map(keep.a); s.f = keep.f; go(L2); } out = o0; Object.assign(s, keep); k = k0; break; }
    case 'choice': { out.push({ t: o.q || o.t || '', m: s.m, h: s.h && [...s.h], f: s.f && s.f.map(q => [...q]), a: [...s.a.values()].map(q => [...q]) }); const i = k < ans.length ? ans[k] : 0; k++; go((o.branches || [])[i]); break; } case 'menu': for (const M of [o.first[0], o.repeat[0], o.first[1], o.repeat[1]]) go(M); break;
    case 'case': { const v = val(o.flag); go(o.of[v] || (v === 'true' ? o.of['1'] : v !== 'false' ? o.of.true : null) || o.ops); break; } case 'if': go(cond(o.c) ? o.ops : o.els); break; case 'once': go(o.ops); break;
    case 'flag': f[o.k] = o.v; break; case 'join': party.add(o.id); break; case 'leave': party.delete(o.id); break; case 'party': case 'kparty': break;
    case 'map': s.m = o.id; s.h = [o.x, o.y, o.dir || (s.h && s.h[2])]; s.f = null; s.a.clear(); break; case 'heroAt': if (s.h) { s.h[0] = o.x; s.h[1] = o.y; } else s.h = [o.x, o.y, 'up']; break;
    case 'see': if (o.x != null && !s.h) { s.m = o.m; s.h = [o.x, o.y, o.dir]; } break;
    case 'fol': s.f = (o.list || []).map(q => [q.id, q.x, q.y, q.dir]); break; case 'actor': s.a.set(o.a, [(o.spr || {}).kind || (o.spr || {}).id || (o.spr || {}).k || (o.spr || {}).type, o.x, o.y, o.dir || 'down']); if (!s.h) s.h = [o.x - o.rx, o.y - o.ry, 'up']; break;
    case 'exit': s.a.delete(o.a); break; case 'move': if (A) { const d = DV[o.d], z = o.a === 'hero' ? 0 : 1; A[z] += d[0]; A[z + 1] += d[1]; A[z + 2] = o.d; } break; case 'place': if (A) { const z = o.a === 'hero' ? 0 : 1; A[z] = o.x; A[z + 1] = o.y; } break; case 'face': if (A) A[o.a === 'hero' ? 2 : 3] = o.dir; break; case 'spr': if (A) A[0] = (o.spr || {}).kind || (o.spr || {}).id || (o.spr || {}).k || (o.spr || {}).type; break;
  } } }
go(D.scripts[id].ops); out = out0; let i = 0, n = 0, sn = 0; const bad = {}; const seen = [];
for (const p of P) { let j = i; while (j < out.length && N(out[j].t) !== N(p.t)) j++; if (j >= out.length) { const q = side.find(z => z.m === p.m && N(z.t) === N(p.t)); if (q) { sn++; { const a = p.f.map(z => z[0]).sort().join(), b = (q.f || []).map(z => z[0]).sort().join(); if (a !== b) console.log('  調べ物の 間の 仲間', p.t.slice(0, 12), a, b); } continue; } (bad['台本に 無い'] = bad['台本に 無い'] || []).push(p.t.slice(0, 30)); continue; } i = j + 1; const o = out[j]; n++; const e = [];
  if (o.h && !p.h[3] && (o.h[0] !== p.h[0] || o.h[1] !== p.h[1])) e.push(`主人公 TK ${p.h.slice(0, 3)} 台本 ${o.h}`); else if (o.h && !p.h[3] && o.h[2] !== p.h[2]) e.push(`主人公の 向き TK ${p.h[2]} 台本 ${o.h[2]}`);
  if (o.f) { const a = p.f.map(q => q.join()).sort().join(' '), b = o.f.map(q => q.join()).sort().join(' '); if (a !== b) e.push(`仲間 TK ${a} | 台本 ${b}`); }
  { const a = p.a.map(q => q.join()).sort(), b = o.a.map(q => q.join()).sort(); const x = a.filter(z => !b.includes(z)), y = b.filter(z => !a.includes(z)); if (x.length || y.length) e.push(`人物 TK ${x.join(' ')} | 台本 ${y.join(' ')}`); }
  for (const z of e) { const key = z.split(' ')[0]; (bad[key] = bad[key] || []).push(z); if (!seen.includes(z)) { seen.push(z); console.log(`  [${n}] ${p.m} ${N(p.t).slice(0, 16)}: ${z.slice(0, 260)}`); } } }
console.log(id, '比べた 文', n, '調べ物・道の 文', sn, '/', P.length, Object.entries(bad).map(([k, v]) => k + ' ' + v.length).join(' '));
console.log((bad['台本に 無い']||[]).map(x=>x.replace(/\n/g,' ')).join(' || '));
