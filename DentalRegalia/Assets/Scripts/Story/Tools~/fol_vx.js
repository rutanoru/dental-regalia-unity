// vx_road の 並び:顔ぶれ・回想の 組ごとの 記録(rec_vxc.json)から 文の 前へ 置く。組で 違う 所は 顔ぶれの 枝(case)で 分ける
const TXT = new Set(['say', 'narr', 'choice', 'roam']), VIS = new Set(['see', 'evs']); const key = o => o.op + '|' + (o.t || o.q || o.goal || '');
const S = f => JSON.stringify(f.map(z => [z.id, z.x, z.y, z.dir]));
// roam(歩く 区間)も 文と 同じに 扱う:その 前に 出した 仲間(地下へ 王妃に ついて 来る 騎士)を 落とさない
// opt.from:この 命令の 後だけ(town3_s16 の 町の 出口の 後)。記録の 側も その 後だけ 渡す
module.exports = function (ops, runs, log, opt) {
  const from = opt && opt.from;
  // 組ごと:文 → その 文の 直前までに 起きた fol(間の 命令の 名つき)。同じ 文が 二度 出る 時は 回数で 分ける
  const R = runs.map(r => { const M = new Map(), n = {}; let pend = []; const go = L => { for (const o of L) { if (o.op === 'fol') pend = [{ list: o.list, btw: [] }]; else if (TXT.has(o.op)) { const k0 = key(o); n[k0] = (n[k0] || 0) + 1; M.set(k0 + '#' + n[k0], pend); pend = []; } else if (!VIS.has(o.op)) pend = pend.map(p => ({ list: p.list, btw: p.btw.concat(o.op) })); if (o.op === 'roam') for (const q of o.spots || []) go(q.first || []); } }; go(r.ops); return { r, M }; });
  let rm = 0, ins = 0, split = 0, none = 0;
  const kids = o => [...(o.of && !Array.isArray(o.of) ? Object.values(o.of) : []), ...(Array.isArray(o.branches) ? o.branches : []), o.els, o.ops].filter(Array.isArray);
  // 回想の 旗と vxLuxMet は 途中で 変わる:最初の 枝は 始めの 値、後の 枝は 途中で 見たか(1=断った、2=見た。nakama.js:5731)・会ったか(いつも 真)で 照らす
  const ok = (r, path) => path.every(([f, v, raw], i) => { const first = path.findIndex(q => q[0] === f) === i; return f === '@lux' ? r.lux === v : f === '@ciel' ? r.ciel === v : f === 's2_recall' ? (first ? r.rc === undefined || r.rc === v : r.rec === undefined || r.rec === (raw === '2' || raw === '!1')) : f === 'vxLuxMet' ? !first || r.met === undefined || !!r.met === v : true; });
  // 実行順に たどり、from を 過ぎた 所に 印(枝は 枝ごと)
  const ON = new Set(), mark = (L, on) => { for (const o of L) { if (on) ON.add(o); if (from && from(o)) { on = true; continue; } if (o.op === 'case') { const a = on; let any = false; for (const b of Object.values(o.of)) any = mark(b, a) || any; on = mark(o.ops, a) || any; } else for (const b of kids(o)) mark(b, on); } return on; }; mark(ops, !from);
  const del = L => { for (let i = L.length - 1; i >= 0; i--) { if (L[i].op === 'fol') { if (ON.has(L[i])) { L.splice(i, 1); rm++; } } else kids(L[i]).forEach(del); } }; del(ops);
  const put = (L, path, seen) => { for (let i = 0; i < L.length; i++) { const o = L[i];
    if (o.op === 'case') { const s0 = Object.assign({}, seen); for (const [v, b] of Object.entries(o.of)) put(b, path.concat([[o.flag, v !== 'false', v]]), Object.assign({}, s0)); put(o.ops, path.concat(Object.keys(o.of).length === 1 ? [[o.flag, Object.keys(o.of)[0] === 'false', '!' + Object.keys(o.of)[0]]] : []), seen); continue; }
    if (TXT.has(o.op) && ON.has(o)) { const k0 = key(o); seen[k0] = (seen[k0] || 0) + 1; const k = k0 + '#' + seen[k0], C = R.filter(q => ok(q.r, path) && q.M.has(k)); if (!C.length) { none++; if (!o.__q) log.push('記録に 無い 文 ' + k.slice(0, 40) + ' ' + JSON.stringify(path)); }
      else { const tree = (C, vars) => { { const ne = C.filter(c => c.M.get(k).length), el = C.filter(c => !c.M.get(k).length); if (ne.length && el.length && el.every(e => ne.some(q => q.r.lux === e.r.lux && q.r.ciel === e.r.ciel))) C = ne; }   // 答えに よって 先に 並んで いる だけ(位置は 同じ)
          const u = new Map(C.map(c => [JSON.stringify(c.M.get(k).map(p => S(p.list))), c])); if (u.size === 1) return C[0].M.get(k).map(p => ({ op: 'fol', list: p.list })); for (const v of vars) { const A = C.filter(c => v[1](c.r)), B = C.filter(c => !v[1](c.r)); if (!A.length || !B.length) continue; split++; return [{ op: 'case', flag: v[0], of: { true: tree(A, vars.filter(w => w !== v)) }, ops: tree(B, vars.filter(w => w !== v)) }]; } log.push('分けられない ' + k.slice(0, 40) + ' ' + JSON.stringify(path) + ' ' + [...u.keys()].map(x => x.slice(0, 200)).join(' // ')); return C[0].M.get(k).map(p => ({ op: 'fol', list: p.list })); };
        const T = tree(C, [['@lux', r => r.lux], ['@ciel', r => r.ciel]]).filter(x => x.op === 'fol' || x.op === 'case');
        if (T.length) { const btw = (C.find(c => c.M.get(k).length) || C[0]).M.get(k)[0]; let j = i, n = btw ? btw.btw.length : 0; while (n > 0 && j > 0) { const q = L[j - 1]; if (VIS.has(q.op)) { j--; continue; } if (q.op !== btw.btw[n - 1]) break; j--; n--; } const at = (L[j] || o).at; const st = x => { x.at = at; kids(x).forEach(b => b.forEach(st)); }; T.forEach(st); L.splice(j, 0, ...T); i += T.length; ins++; } } }
    { const B = kids(o), s0 = Object.assign({}, seen); B.forEach((b, j) => { const q = Object.assign({}, s0); put(b, path, q); if (!j) Object.assign(seen, q); }); } } };   // 答えの 枝は 枝ごとに 数える(同じ 文が どの 枝にも ある)
  put(ops, [], {}); return { rm, ins, split, none }; };
