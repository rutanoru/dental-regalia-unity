// 物語や 依頼の 進み具合で 家具・病人・小物が 変わる 部屋(TK interior.js の when / topFn / sleeperFn / kf …)の 差分だけを 書き出す。
//   もとの 地図(StreamingAssets/tk/maps/<id>.drmp)は そのまま。Resources/TK/scene/room_variants.json(どの 状態で 何を 消し 何を 置くか)と、絵 1 枚 room_variants_atlas.bytes
// 使い方: NODE_PATH=$(npm root -g) node export_variants.js && python3 -c "import pack_textures as p;p.one(('scene','scene/room_variants_atlas.png'))"
'use strict';
const path = require('path'), fs = require('fs'); const { chromium } = require('playwright'); const { boot, OUT } = require('./lib');
const PACKS = path.resolve(OUT, '../../StreamingAssets/tk/maps');
const SERA = [null, 'wife', 'mimi', 'half', 'late'], EM = [null, 'good'];
// 変わる もとは、全 107 部屋で 旗・段階・依頼を 1 つずつ 動かして 絵を 比べて 調べた。「st.x:1,3」= 依頼の 段を 1 以上・3 以上で 分ける。ph は 0(結末の 前)か 2(clear)
const L = {
  I0_castle: { ph: [0, 2] }, I0_emma: { ph: [0, 2], 'end.emma': EM, 'st.emma:1,2,3': [0, 1, 2, 3] }, I6_tobias: { ph: [0, 2], 'end.emma': EM, 'st.emma:2': [0, 2] },
  I1_kaihome: { 'end.kai': [null, 'stay', 'go'], 'st.kaiFate:4': [0, 4] }, I2_perihome: { ph: [0, 2], 'end.peri': [null, 'lie', 'truth'] }, I3_forge: { ph: [0, 2] }, I3_bolthome: { 'st.bolt:2': [0, 2] },
  I4_clinic: { ph: [0, 2], boss4: [0, 1] }, I4_gord: { boss4: [0, 1], 'end.sera': SERA }, I4_serahome: { boss4: [0, 1], 'end.sera': SERA }, I4_lunahome: { noxConfess: [0, 1] },
  I6_church: { ph: [0, 2], boss6: [0, 1] },
  // 部屋の ほか: カストの 大炉(巨人を 倒すまで 黒い 炎)・森の 祠・氷の 玉座の 間に 散る 花びら
  T3: { 'step:6': [5, 6] }, F1: { boss1: [0, 1] }, D5_4: { ph: [0, 2], broken: [0, 1] }, I7_johanhome: { ph: [0, 2], 'end.johan': [null, 'keep', 'academy'] },
};
(async () => {
  const b = await chromium.launch(); const errs = []; const p = await boot(b, errs);
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) await p.addScriptTag({ path: path.join(__dirname, f) });
  await p.evaluate(() => SIM.run());
  const base = {}; for (const id in L) { const f = fs.readFileSync(path.join(PACKS, id + '.drmp')), j = JSON.parse(f.subarray(12, 12 + f.readUInt32LE(8)).toString('utf8')); base[id] = { first: String(j.firstStep), pass: j.pass, obj: j.objects.map(o => [o.x, o.y, o.w, o.h, o.layer].join()) }; }
  const r = await p.evaluate(([L, base]) => {
    const R = XREC, cvs = [], uniq = new Map(), out = {}, log = [];
    const put = (c) => { const u = c.toDataURL(); let n = uniq.get(u); if (n == null) { n = cvs.length; uniq.set(u, n); cvs.push(c); } return n; };
    const shot = (id, first, set) => {
      for (const k in MAPS) { const m = MAPS[k]; if (m) { m.canvas = null; m.canvasU = null; m.animDraw = null; m.ambient = null; delete m._dec; } }
      S = R.clone(R.SC.snaps[first]); S.name = '{H}'; delete S.flags.fall; const ss = S.flags.ss = S.flags.ss || {}; ss.st = ss.st || {}; ss.end = ss.end || {};
      for (const k in set) { const v = set[k];
        if (k === 'ph') { if (v === 2) { S.flags.fall = true; S.flags.clear = true; } else { delete S.flags.fall; delete S.flags.clear; } }
        else if (k.startsWith('end.')) { if (v) ss.end[k.slice(4)] = v; else delete ss.end[k.slice(4)]; }
        else if (k.startsWith('step:')) S.step = v;
        else if (k.startsWith('st.')) ss.st[k.slice(3).split(':')[0]] = v;
        else if (v) S.flags[k] = true; else delete S.flags[k]; }
      const at = /^T/.test(id) ? townArrive(+id[1]) : [0, 0]; setMap(id, at[0], at[1], 'down'); const M = CUR, e0 = EVS; EVS = []; let pass = ''; for (let y = 0; y < M.h; y++) for (let x = 0; x < M.w; x++) pass += passable(x, y) ? '1' : '0'; EVS = e0;
      const cold = new Set((M.furn || []).filter(f => !f._off && f.o && f.o.coldFn && f.o.coldFn()).map(f => f.x + ',' + f.y));
      const Rn = EXP.renderMap(M);
      return { pass, ground: Rn.ground, objs: Rn.objs.map(o => { const rec = { x: o.x, y: o.y, w: o.w, h: o.h, footY: o.footY, layer: o.layer, kind: o.kind, key: o.key }; if (o.splitY != null) rec.splitY = o.splitY; if (o.tile) { rec.tile = o.tile; if (cold.has(o.tile.x + ',' + o.tile.y)) rec.key = o.key + '_cold'; } return { rec, c: o.canvas, id: JSON.stringify(rec) + o.canvas.toDataURL() }; }) };
    };
    for (const id in L) {
      const vars = Object.keys(L[id]), B = shot(id, base[id].first, {}), gb = B.ground.getContext('2d').getImageData(0, 0, B.ground.width, B.ground.height);
      const okB = B.pass === base[id].pass && JSON.stringify(B.objs.map(o => [o.rec.x, o.rec.y, o.rec.w, o.rec.h, o.rec.layer].join())) === JSON.stringify(base[id].obj);
      const states = {}, list = [], seen = new Map();
      let combos = [{}]; for (const v of vars) combos = combos.flatMap(c => L[id][v].map(x => ({ ...c, [v]: x })));
      for (const c of combos) {
        const T = shot(id, base[id].first, c), have = T.objs.map(o => o.id), bh = B.objs.map(o => o.id);
        const hide = bh.map((h, i) => have.includes(h) ? -1 : i).filter(i => i >= 0), add = T.objs.filter(o => !bh.includes(o.id)).map(o => ({ ...o.rec, n: put(o.c) }));
        const g = T.ground, d = g.getContext('2d').getImageData(0, 0, g.width, g.height); let x0 = 1e9, y0 = 1e9, x1 = -1, y1 = -1;
        for (let i = 0, q = 0; i < d.data.length; i += 4, q++) { if (d.data[i] !== gb.data[i] || d.data[i + 1] !== gb.data[i + 1] || d.data[i + 2] !== gb.data[i + 2]) { const x = q % g.width, y = (q / g.width) | 0; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; } else d.data[i + 3] = 0; }
        if (x1 >= 0) { const w = x1 - x0 + 1, h = y1 - y0 + 1, pc = EXP.nc(w, h); pc.getContext('2d').putImageData(d, -x0, -y0); add.unshift({ x: x0, y: y0, w, h, footY: y1 + 1, layer: 'flat', kind: 'wall', key: null, n: put(pc) }); }
        const pass = []; for (let i = 0; i < T.pass.length; i++) if (T.pass[i] !== B.pass[i]) pass.push([i, +T.pass[i]]);
        const v = { hide, add, pass }, js = JSON.stringify(v); if (!hide.length && !add.length && !pass.length) continue;
        let n = seen.get(js); if (n == null) { n = list.length; seen.set(js, n); list.push(v); }
        states[vars.map(k => c[k] == null ? '-' : k.startsWith('step:') ? (c[k] >= +k.slice(5) ? k.slice(5) : 0) : c[k]).join('|')] = n;
      }
      out[id] = { vars, states, list }; log.push(id + ' もとが 書き出しと 同じ:' + okB + ' 組 ' + combos.length + ' ちがう 絵 ' + list.length);
    }
    const P = EXPM.pack(cvs); for (const id in out) for (const v of out[id].list) for (const o of v.add) { o.rect = P.rect[o.n]; delete o.n; }
    return { out, log, png: P.canvas.toDataURL('image/png'), size: [P.canvas.width, P.canvas.height, cvs.length] };
  }, [L, base]);
  console.log(r.log.join('\n'), r.size);
  fs.writeFileSync(OUT + '/scene/room_variants.json', '{\n' + Object.keys(r.out).map(k => ' ' + JSON.stringify(k) + ':' + JSON.stringify(r.out[k])).join(',\n') + '\n}\n');
  fs.writeFileSync(OUT + '/scene/room_variants_atlas.png', Buffer.from(r.png.split(',')[1], 'base64'));
  if (errs.length) console.log(errs.filter(e => !/readback/.test(e)).slice(0, 3)); await b.close();
})();
