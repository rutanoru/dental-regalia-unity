// 仲間の 並び(fol)だけを、仲間を 集め直して から 取った 記録(rec_clean.json)から 写す。文と 枝は いまの 台本の まま。
// 前の 記録は 枝を たどり直す 時に 前の 回の 並びと「並び済み」の 印が 残り、並ぶ 時機が 早い・控えが 初めから 居る 誤りが あった(rec_lib.js R.run)
const TXT = new Set(['say', 'narr', 'choice']), VIS = new Set(['see', 'evs']);
const kids = o => [...(o.of && typeof o.of === 'object' && !Array.isArray(o.of) ? Object.values(o.of) : []), ...(Array.isArray(o.branches) ? o.branches : []), o.els, o.ops].filter(Array.isArray);
const key = o => o.op + '|' + (o.t || o.q || '');
// 実行順に 並べる:文の 前に 起きる fol と、その 間の 命令の 名
function collect(ops) {
  const M = new Map(), prev = new Map();
  const go = (L, pend) => { for (const o of L) {
    if (TXT.has(o.op)) { const k = key(o), v = JSON.stringify(pend.map(p => ({ list: p.list, btw: p.btw }))); if (!M.has(k)) M.set(k, new Map()); M.get(k).set(v, (M.get(k).get(v) || 0) + 1); pend = []; }
    else if (o.op === 'fol') pend = pend.concat([{ list: o.list, btw: [] }]);
    else if (!VIS.has(o.op) && o.op !== 'case') pend = pend.map(p => ({ list: p.list, btw: p.btw.concat(o.op) }));
    if (o.op === 'case') { let last = pend; for (const b of Object.values(o.of)) go(b, pend); last = go(o.ops || [], pend); pend = last; }
    else for (const b of kids(o)) go(b, []);
  } return pend; };
  go(ops, []); return M; }
function apply(ops, clean, id, log) {
  const M = collect(clean); let rm = 0, ins = 0, amb = 0, keep = 0;
  const first = (L, i) => { for (; i < L.length; i++) { const o = L[i]; if (TXT.has(o.op)) return key(o); if (o.op === 'case') { const a = first(o.ops || [], 0); if (a) return a; for (const b of Object.values(o.of)) { const c = first(b, 0); if (c) return c; } } else for (const b of kids(o)) { const c = first(b, 0); if (c) return c; } } return null; };
  const del = (L, after) => { for (let i = L.length - 1; i >= 0; i--) { const o = L[i]; if (o.op === 'fol') { const k = first(L, i + 1) || after; if (k && !M.has(k)) { keep++; continue; } L.splice(i, 1); rm++; } else for (const b of kids(o)) del(b, first(L, i + 1) || after); } };
  del(ops, null);
  const put = (L) => { for (let i = 0; i < L.length; i++) { const o = L[i]; for (const b of kids(o)) put(b);
    if (!TXT.has(o.op)) continue; const m = M.get(key(o)); if (!m) continue; const vs = [...m.keys()].filter(v => v !== '[]'); if (!vs.length) continue;
    if (m.size > 1) { amb++; log.push(id + ' いく通りも ' + key(o).slice(0, 30) + ' ' + [...m.entries()].map(e => e[1] + ':' + e[0].slice(0, 150)).join(' / ')); }
    for (const f of JSON.parse([...m.entries()].filter(e => e[0] !== '[]').sort((a, b) => b[1] - a[1])[0][0])) { let j = i, n = f.btw.length; while (n > 0 && j > 0) { const q = L[j - 1]; if (VIS.has(q.op)) { j--; continue; } if (q.op !== f.btw[n - 1]) break; j--; n--; }
      L.splice(j, 0, { op: 'fol', list: f.list, at: (L[j] || o).at }); i++; ins++; } } };
  put(ops); return { rm, ins, amb, keep }; }
module.exports = { apply, collect };
