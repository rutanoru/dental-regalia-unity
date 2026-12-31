// 文の 差しかえの 規則 → Assets/Resources/Story/fix.json。TKFIX=1 で 開いた TK の LIST・WHOLE(条件は 式)と、fmt の 残りの 層を 通した 頁(post)、地図の 言葉の もとの 文(folk)
'use strict';
process.env.TKFIX = '1';
const fs = require('fs'); const { boot } = require('./rec_lib');
const RES = '/home/user/dental-regalia-unity/DentalRegalia/Assets/Resources/Story/'; const DIR = process.env.OUTDIR || RES;
const strs = (v, o) => { if (typeof v === 'string') { if (/[ぁ-んァ-ヶ一-龠]/.test(v)) o.add(v); } else if (Array.isArray(v)) v.forEach(x => strs(x, o)); else if (v && typeof v === 'object') Object.values(v).forEach(x => strs(x, o)); return o; };
(async () => {
  const raw = new Set(); let sc = 0; for (const f of ['qx', 'kz', 'bond', 'side']) strs(JSON.parse(fs.readFileSync(DIR + f + '.json', 'utf8')), raw);
  const folkAll = JSON.parse(fs.readFileSync(__dirname + '/folk_raw.json', 'utf8'));
  const { b, p } = await boot();
  const r = await p.evaluate(([raws, folkAll]) => {
    rmAllWins(); BUSY = 0; newGame('{H}'); S.flags.kinri = true; S.flags.prologue = true;
    const L = STORY2.LIST, W = STORY2.WHOLE, lw = L.map(e => e.w), ww = W.map(e => e[1]);
    const LX = L.map(e => ({ t: e.t, k: e.k, v: e.v, w: __TOF(e.w) })), WX = W.map(e => ({ k: e[0], v: e[2], w: __TOF(e[1]) }));
    const all = L.map(e => ({ get: () => e.w, set: w => e.w = w, k: e.k, v: e.v })).concat(W.map(e => ({ get: () => e[1], set: w => e[1] = w, k: e[0], v: e[2] })));
    const cond = all.filter(e => e.get()); const T = () => true, F = () => false;
    const variants = (s) => { const o = new Set(); const run = () => { try { const x = STORY2.fix(s); if (x) o.add(x); } catch (e) { } };
      cond.forEach(e => e.set(F)); run(); cond.forEach(e => e.set(T)); run();
      const seen = [s, ...o].join('\f'), rel = cond.filter(e => seen.includes(e.k) || cond.some(c => seen.includes(c.k) && c.v.includes(e.k)));
      cond.forEach(e => e.set(F)); for (const e of rel) { e.set(T); run(); e.set(F); } cond.forEach(e => e.set(T)); for (const e of rel) { e.set(F); run(); e.set(T); }
      if (rel.length < 7) for (let m = 0; m < 1 << rel.length; m++) { cond.forEach(e => e.set(F)); rel.forEach((e, i) => e.set(m >> i & 1 ? T : F)); run(); }
      return { o: [...o], rel: rel.length }; };
    const pages = new Set(); const folk = {};
    const add = (s) => { for (const v of variants(s).o.concat(s)) v.split('\f').forEach(p => pages.add(p)); };
    raws.forEach(add); STORY2.TK2.forEach(t => t.v.forEach(x => x.slice(1).forEach(s => add(s.replace(/^\(語\)/, ''))))); L.forEach(e => e.v && e.v.split('\f').forEach(p => pages.add(p))); W.forEach(e => e[2].split('\f').forEach(p => pages.add(p)));
    const skip = JSON.stringify; let nmur = 0;
    for (const k in folkAll) { const R = folkAll[k].raw; let c = 0; for (const s of R) c += variants(s).rel;
      if (!c) continue; if (R.some(s => LX.some(e => e.w && e.w[0] === 'mur' && s.includes(e.k)))) { nmur++; continue; }
      R.forEach(add); folk[k] = R; }
    L.forEach((e, i) => e.w = lw[i]); W.forEach((e, i) => e[1] = ww[i]);
    window.__NOFIX = true; const post = {}; for (const p of pages) { const v = fmt(p); if (v !== p) post[p] = v; } window.__NOFIX = false;
    const walk = STORY2.TK2.map(t => { const m = getMap(t.m), far = p => p; return { id: t.id, m: t.m, boss: m && m.bossAt ? [m.bossAt.x, m.bossAt.y, m.id[0] === 'D' && m.r < 9 ? 'boss' + m.r : null] : null, quiet: m ? [m.up, m.down, m.exitAt].filter(Boolean).map(p => [p.x, p.y]) : [], v: t.v.map(x => [__TOF(x[0]), ...x.slice(1)]) }; });
    return { walk, LX, WX, post, folk, n: pages.size, nmur };
  }, [[...raw], folkAll]);
  const out = { note: 'TK nakama.js story2(00_core の fix)の 差しかえの 規則。w は 条件の 式(StoryText.Cond)。', whole: r.WX.map(e => [e.k, e.v, e.w]), list: r.LX.map(e => [e.t, e.k, e.v, e.w]), post: r.post, folk: r.folk, walk: r.walk };
  const bad = JSON.stringify(out).match(/\["\?"[^\]]*/g); if (bad) console.log('知らない 条件', bad.slice(0, 5));
  fs.writeFileSync(DIR + 'fix.json', JSON.stringify(out)); console.log('fix.json', fs.statSync(DIR + 'fix.json').size, 'whole', out.whole.length, 'list', out.list.length, 'post', Object.keys(out.post).length, '/', r.n, 'folk', Object.keys(out.folk).length, 'mur', r.nmur);
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
