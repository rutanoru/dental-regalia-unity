// ページ内(TK)で実行:1マップ分を書き出す(inject.js / inject_story.js / sim_story.js の後に読み込む)
//  - 地面(JPEG dataURL)と、物体を 1枚に詰めたアトラス(PNG dataURL)と各物体の rect
//  - 通行可否、灯り、イベント(段階 S.step ごとの台詞・行き先・宝箱・店・宿・ボス)
(function () {
  'use strict';
  const R = window.XREC;
  const TSZ = 48;
  // 調べる物の文で、色の指定("#3c5a98" など)を文と取りちがえない(TK の propText は 7文字以上の文字列を文とみなす)
  if (typeof propText === 'function') {
    const _pt = propText;
    window.propText = function (m, p) {
      const a = p && p.a && p.a.length ? p.a[p.a.length - 1] : null;
      if (typeof a === 'string' && /^#[0-9a-fA-F]{3,8}$/.test(a)) {
        const tx = (typeof TOWN_TEXT !== 'undefined' && TOWN_TEXT[m.r]) || {};
        const f = tx[p.k]; if (f) return typeof f === 'function' ? f(p) : f;
        return GENERIC_TEXT[p.k] ? GENERIC_TEXT[p.k](p, m) : null;
      }
      return _pt.apply(this, arguments);
    };
  }
  function freeMaps(keep) { for (const k in MAPS) { const m = MAPS[k]; if (m && m !== keep) { m.canvas = null; m.canvasU = null; m.animDraw = null; m.ambient = null; delete m._dec; } } }
  function useState(key) { S = R.clone(R.SC.snaps[key]); S.name = '{H}'; }

  // ---- アトラス(棚詰め)----
  function pack(cs) {
    const items = cs.map((c, i) => ({ i, w: c.width, h: c.height })).sort((a, b) => b.h - a.h || b.w - a.w);
    const area = items.reduce((s, it) => s + (it.w + 2) * (it.h + 2), 0);
    const maxW = Math.max(...items.map(i => i.w + 2), 1);
    let W = 256; while (W < maxW || W * W < area * 1.15) W *= 2;
    W = Math.min(W, 4096); if (W < maxW) W = maxW;
    let x = 0, y = 0, rowH = 0; const rect = [];
    for (const it of items) {
      if (x + it.w + 2 > W) { x = 0; y += rowH; rowH = 0; }
      rect[it.i] = { x: x + 1, y: y + 1, w: it.w, h: it.h }; x += it.w + 2; rowH = Math.max(rowH, it.h + 2);
    }
    const H = Math.max(1, y + rowH);
    const c = EXP.nc(W, H); const g = c.getContext('2d');
    cs.forEach((cv, i) => g.drawImage(cv, rect[i].x, rect[i].y));
    return { canvas: c, rect };
  }

  const safeKey = (s) => String(s).replace(/[^A-Za-z0-9_]/g, '_');
  function sprKey(s) {
    if (!s) return null;
    return s.type === 'person' ? s.kind : s.type === 'char' ? 'party_' + s.id : s.type === 'chest' ? 'chest' : s.type + '_' + (s.id || s.kind || s.k || s.fam || 'x');
  }
  function bossInfo(troop) {
    const out = {};
    for (const t of troop || []) {
      const n = t.def || t.name; if (!n) continue;
      const bi = GD.BOSSES.findIndex(b => b.name === n); if (bi >= 0 && out.boss == null) out.boss = bi;
      if (window.URA && URA.BOSS) for (const k of Object.keys(URA.BOSS)) if (URA.BOSS[k] && URA.BOSS[k].name === n && out.uraBoss == null) out.uraBoss = k;
      if (window.KINRI && KINRI.CROW && KINRI.CROW.name === n) out.kidBoss = 'crow';
    }
    out.names = (troop || []).map(t => t.def || t.name);
    return out;
  }
  async function recordEvent(e) {
    const fn = e.act || e.touch || e.bump;
    const rec = { lines: [] };
    if (!fn) return rec;
    PL.x = e.x; PL.y = e.y + 1; PL.dir = 'up';
    const r = await R.tryAct(fn, e, 1200);
    rec.lines = r.lines;
    if (r.asks.length) rec.asks = r.asks;
    if (r.err) rec.err = r.err;
    const st = r.stop;
    if (st) {
      if (st.op === 'transfer') rec.dest = st.to;
      else if (st.op === 'shop') { rec.shop = st.kind + ':' + st.r; rec.shopTable = st.shop; }
      else if (st.op === 'inn') { rec.inn = st.price; rec.innRegion = st.r; }
      else if (st.op === 'church') rec.church = st.r;
      else if (st.op === 'academy') rec.academy = { r: st.r, circle: st.circle };
      else if (st.op === 'battle') rec.battle = Object.assign(bossInfo(st.troop), { isBoss: st.boss, r: st.r });
    }
    const d = r.delta;
    if (d.chests.length) {
      const it = Object.keys(d.items).find(k => d.items[k] > 0), eq = Object.keys(d.equips).find(k => d.equips[k] > 0);
      const id = eq || it || null;
      rec.chest = { key: d.chests[0], item: id, kind: eq ? 'equip' : it ? 'item' : null, n: eq ? d.equips[eq] : it ? d.items[it] : 0, gold: d.gold > 0 ? d.gold : 0,
        name: id ? ((GD.EQUIPS[id] || GD.ITEMS[id] || {}).name || id) : (d.gold > 0 ? d.gold + 'G' : null) };
    }
    return rec;
  }
  // 床を踏んだ時の移動(tileTouch)を試す
  async function probeTiles(m) {
    const out = [];
    for (let y = 0; y < m.h; y++) for (let x = 0; x < m.w; x++) {
      if (!isWarpTile(x, y)) continue;
      PL.x = x; PL.y = y;
      const r = await R.tryAct(() => tileTouch(x, y), null, 1200);
      if (!r.stop && !r.lines.length) continue;
      const t = tAt(m, x, y);
      const kind = t === T.DOOR ? 'door' : (t === T.STAIRU || t === T.STAIRD) ? 'stairs' : 'transfer';
      const rec = { lines: r.lines }; if (r.stop && r.stop.op === 'transfer') rec.dest = r.stop.to; if (r.asks.length) rec.asks = r.asks;
      if (!rec.dest) {
        // 先へ進むのに出来事が要る階段(禁裏の森・白の揺籃 U4)は、条件を満たした状態で行き先を求める
        const keepGL = window.NKD && NKD.gateLine, keepF = S.flags.ura_lilia;
        try { if (window.NKD) NKD.gateLine = () => null; S.flags.ura_lilia = true; const r2 = await R.tryAct(() => tileTouch(x, y), null, 1200); if (r2.stop && r2.stop.op === 'transfer') rec.gatedDest = r2.stop.to; }
        finally { if (window.NKD) NKD.gateLine = keepGL; S.flags.ura_lilia = keepF; }
      }
      out.push({ x, y, kind, rec });
    }
    return out;
  }


  // ---- ダンジョンの仕掛け(dungeon2.js の m.dg.gim / looks)----
  // 絵: 仕掛けごとに 4コマ(now = 0,150,300,450ms)を 1枚(mech)に詰める。o = タイル左上から 絵の左上までのずれ(px)
  function mechExport(M) {
    const G = M.dg; if (!G || !G.gim || !G.gim.length) return null;
    const W = M.w, OX = 96, OY = 144, CW = 240, CH = 240;
    const frames = [], sprites = {};
    const keepDG = Object.assign({}, DGF());
    const shot = (name, draw) => {
      const fr = [];
      for (const now of [1, 151, 301, 451]) {
        const c = EXP.nc(CW, CH), g = c.getContext('2d'); try { draw(g, now); } catch (e) { }
        fr.push(c);
      }
      let b = null; for (const c of fr) { const bb = EXP.bbox(c); if (!bb) continue; b = b ? { x: Math.min(b.x, bb.x), y: Math.min(b.y, bb.y), x1: Math.max(b.x1, bb.x + bb.w), y1: Math.max(b.y1, bb.y + bb.h) } : { x: bb.x, y: bb.y, x1: bb.x + bb.w, y1: bb.y + bb.h }; }
      if (!b) return;
      const w = b.x1 - b.x, h = b.y1 - b.y, still = fr.every(c => c.toDataURL() === fr[0].toDataURL());
      const idx = []; for (const c of (still ? [fr[0]] : fr)) { idx.push(frames.length); frames.push(EXP.crop(c, { x: b.x, y: b.y, w, h })); }
      sprites[name] = { frames: idx, ox: b.x - OX, oy: b.y - OY, w, h, frameMs: 150 };
    };
    const gates = [], levers = [], carts = [], floods = [];
    const sk = (v) => String(v).replace(/[^A-Za-z0-9_]/g, '_');
    for (const g of G.gim) {
      if (g.type === 'gate') {
        const base = 'gate_' + sk(g.k || 'bars') + (g.dir ? '_' + g.dir : '') + '_' + g.x + '_' + g.y;
        for (const open of [false, true]) shot(base + (open ? '_open' : '_closed'), (c, now) => { const sv = CUR; CUR = M; try { dgGateArt(c, OX, OY, { type: 'dgGate', k: g.k || 'bars', dir: g.dir, open }, now); } finally { CUR = sv; } });
        gates.push({ id: g.id, x: g.x, y: g.y, k: g.k || 'bars', dir: g.dir || null, msg: g.msg || '格子が 道を ふさいでいる。\nどこかに 開ける 仕掛けが あるはずだ。', sprClosed: base + '_closed', sprOpen: base + '_open' });
      } else if (g.type === 'lever') {
        const base = 'lever_' + sk(g.k || 'lever') + '_' + sk(g.id);
        for (const on of [false, true]) shot(base + (on ? '_on' : '_off'), (c, now) => { const D = DGF(); const kp = D[g.id]; if (on) D[g.id] = 1; else delete D[g.id]; try { dgLeverArt(c, OX, OY, { type: 'dgLever', k: g.k || 'lever', id: g.id }, now); } finally { if (kp) D[g.id] = kp; else delete D[g.id]; } });
        const o = { id: g.id, x: g.x, y: g.y, k: g.k || 'lever', sprOff: base + '_off', sprOn: base + '_on' };
        for (const k of ['ask', 'msg', 'done', 'fail', 'qoff', 'qtitle']) if (g[k] != null) o[k] = g[k];
        o.quiz = !!g.quiz; o.quake = g.quake !== false;
        // 難易度「患者様」では 問いの代わりに 言葉を読むだけ(TK kinri.js 104-108)
        if (o.quiz) { o.askPatient = '書見台に、古い 言葉が 記されている。\n読んでみますか?'; o.qoffPatient = '書見台に、古い 言葉が 記されている。\f……{H}は その 言葉を、胸の 中で じっくり かみしめた。\n扉の 紋が、静かに 白く 光った。'; o.qlead = '正解すると、扉が 開く。'; o.qok = '扉の 紋が 白く 光った!'; o.qng = '紋は 沈黙している……'; if (!o.fail) o.fail = 'もう一度 挑めば、別の 問いが 出される。'; if (!o.qtitle) o.qtitle = '試問の扉'; }
        if (!o.done) o.done = 'レバーは もう 動かない。';
        o.opens = G.gim.filter(x => x !== g && x.id === g.id).map(x => x.type);
        levers.push(o);
      } else if (g.type === 'cart') {
        for (const d of ['left', 'right', 'up', 'down']) for (const ride of [false, true]) shot('cart_' + d + (ride ? '_ride' : ''), (c, now) => { const r = dgCartArt(c, OX, OY - (ride ? 2 : 0), d, ride, now); r.front(); });
        const pt = (p) => ({ x: p.x, y: p.y, dir: p.dir, land: { x: p.land.x, y: p.land.y, dir: p.land.dir || 'down' } });
        carts.push({ a: pt(g.a), b: pt(g.b), path: g.path.map(p => [p[0], p[1]]), ask: g.ask || '古い トロッコだ。レールは 奥へと 続いている。\n乗ってみますか?', stepMs: 97 });
      } else if (g.type === 'flood') {
        floods.push({ id: g.id, tiles: g.tiles.map(i => [i % W, (i / W) | 0]) });
      }
    }
    // 水が引いた後の 地面(水盤の まわり 1マスを 含む 範囲だけ)
    const floodPNG = {};
    for (const fl of floods) {
      let x0 = 1e9, y0 = 1e9, x1 = -1, y1 = -1; for (const [x, y] of fl.tiles) { x0 = Math.min(x0, x); y0 = Math.min(y0, y); x1 = Math.max(x1, x); y1 = Math.max(y1, y); }
      x0 = Math.max(0, x0 - 1); y0 = Math.max(0, y0 - 1); x1 = Math.min(M.w - 1, x1 + 1); y1 = Math.min(M.h - 1, y1 + 1);
      DGF()[fl.id] = 1; dgSync(M);
      let dry = null; try { dry = EXP.renderMap(M).ground; } catch (e) { }
      delete DGF()[fl.id]; dgSync(M);
      if (dry) { const c = EXP.crop(dry, { x: x0 * TSZ, y: y0 * TSZ, w: (x1 - x0 + 1) * TSZ, h: (y1 - y0 + 1) * TSZ }); floodPNG[fl.id] = c.toDataURL('image/png'); }
      fl.patch = { image: 'flood_' + fl.id, x: x0, y: y0, w: x1 - x0 + 1, h: y1 - y0 + 1 };
      fl.passAfter = 'DFLOOR';
    }
    for (const k of Object.keys(DGF())) delete DGF()[k]; Object.assign(DGF(), keepDG);
    // 仕掛けが動いた後だけ 出る 調べる物(looks の cond が dgOn(id) の形)
    const looks = [];
    for (const L of G.looks) {
      if (!L.cond) continue; const t = L.cond.toString(); const m = /dgOn\('([^']+)'\)|dgOn\("([^"]+)"\)/.exec(t); if (!m) continue;
      const neg = /!\s*dgOn/.test(t); const D = DGF(); const id = m[1] || m[2]; const kp = D[id]; if (!neg) D[id] = 1;
      let text = null; try { text = typeof L.text === 'function' ? L.text() : L.text; } catch (e) { }
      if (kp) D[id] = kp; else delete D[id];
      looks.push({ x: L.x, y: L.y, block: L.block !== false, dg: id, dgOff: neg, lines: text ? String(text).split('\f') : [] });
    }
    const P = frames.length ? pack(frames) : null;
    if (P) for (const sp of Object.values(sprites)) sp.rects = sp.frames.map(i => P.rect[i]);
    for (const sp of Object.values(sprites)) delete sp.frames;
    return { mech: { flagPrefix: 'dg:', gates, levers, carts, floods, looks, sprites, image: P ? 'mech' : null, note: 'TK dungeon2.js の仕掛け。作動の記録は TK S.flags.dg[id](Unity では flags の "dg:"+id)。gate は 同じ id の lever で開く。flood は 同じ id の lever で 水が引き、tiles が 歩けるようになり patch の絵を 地面に重ねる。cart は a/b の どちらかを調べて ask→ path を stepMs ごとに進み、反対側の land に降りる。lever.quiz は 正解で作動(クイズ OFF・難易度「患者様」は qoff を読むだけ)' }, mechPNG: P ? P.canvas.toDataURL('image/png') : null, floodPNG };
  }
  // ---- 1マップ ----
  // canon: 描画に使う状態(スナップの名前)。stepKeys: [{label, snap, step}]
  // 町は 入口から入る: TK は主人公の足もとから歩ける升をたどり、建物に隠れた町人を見える升へ動かす(nakama.js unhide)。(0,0) からでは動かない
  function enterMap(id) { const t = /^T(\d)$/.exec(id), at = t ? townEntry(+t[1]) : [0, 0]; setMap(id, at[0], at[1], 'down'); }
  async function exportMap(id, canon, stepKeys, opts) {
    opts = opts || {};
    freeMaps(null);
    useState(canon);
    if (/^I/.test(id) && !S.flags.clear) delete S.flags.fall; // 部屋の 絵は 昼の 窓で 書き出す(黒い 月の 間の 窓は Unity の WorldRoomDark が 塗る)
    for (const f of opts.after || []) S.flags[f] = true; // 主を 鎮めた 後の 絵(export_after.js)
    enterMap(id);
    const M = CUR;
    const evs0 = EVS.slice();
    EVS = []; let pass = '';
    for (let y = 0; y < M.h; y++) for (let x = 0; x < M.w; x++) pass += passable(x, y) ? '1' : '0';
    EVS = evs0;
    if (M.kind === 'field' && M.r === 7 && !EXP.CAP.keepSrc) { const src = await (await fetch('js/nakama.js')).text(), i = src.indexOf('  function darkKeep(g, cx, by)'), a = src.indexOf('{', i); let d = 0, j = a; for (; i > 0 && j < src.length; j++) { if (src[j] === '{') d++; else if (src[j] === '}' && --d === 0) break; } if (i > 0) EXP.CAP.keepSrc = src.slice(i, j + 1); }
    const Rn = opts.eventsOnly ? { objs: [], ground: EXP.nc(1, 1), lights: [] } : EXP.renderMap(M);
    const uniq = new Map(); const cvs = []; const objects = [];
    for (const o of Rn.objs) {
      const url = o.canvas.toDataURL('image/png'); let n = uniq.get(url);
      if (n == null) { n = cvs.length; uniq.set(url, n); cvs.push(o.canvas); }
      const rec = { n, x: o.x, y: o.y, w: o.w, h: o.h, footY: o.footY, layer: o.layer, kind: o.kind, key: o.key };
      if (o.splitY != null) rec.splitY = o.splitY; if (o.tile) rec.tile = o.tile;
      objects.push(rec);
    }
    const P = cvs.length ? pack(cvs) : { canvas: EXP.nc(1, 1), rect: [] };
    objects.forEach(o => { o.rect = P.rect[o.n]; delete o.n; });
    const groundPNG = Rn.ground.toDataURL('image/png');
    const atlasPNG = P.canvas.toDataURL('image/png');
    const lights = Rn.lights;
    // 迷宮の暗さ(TK dgAmbient と同じ: dark = m.dg.dark ?? テーマの dark、pr = m.dg.pr || P.pr || 230、dc = P.dc || '0,0,0')
    let DGA = null;
    try { if (M.kind === 'dungeon') { const th = M.D && DGT[M.D.name] ? M.D.name : 'cave', P = DGT[th] || {}, G0 = M.dg || {}; DGA = { dark: G0.dark != null ? G0.dark : (P.dark || 0), dc: P.dc || '0,0,0', pr: G0.pr || P.pr || 230, th }; } } catch (e) { DGA = null; }
    let MX = null; try { if (M.kind === 'dungeon' && M.dg) MX = mechExport(M); } catch (e) { MX = { err: String(e && e.stack || e).slice(0, 300) }; }
    try { prerender(M); } catch (x) { }

    const per = {}; const order = [];
    const keyOf = (e) => e.x + ',' + e.y + '|' + (sprKey(e.spr) || (e.npc ? 'npc' : e.boss ? 'boss' : (e.touch && !e.act) ? 'touch' : 'ex'));
    // 段階 11(蝕の日の 一瞬)は 12 と同じに 書き出すが、12 から 出る人(TK show: q() >= 12)は 11 では 出さない(地図の 曲などを 変えるので、段階の 記録より 先に)
    const at11 = {};
    if (stepKeys.length > 1 && R.SC.snaps[12] && +stepKeys[0].step <= 11) { useState('12'); S.step = 11; enterMap(id); for (const e of EVS) { if (e.gone || e.temp) continue; if (e.cond) { let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) continue; } at11[keyOf(e)] = 1; } }
    for (const sk of stepKeys) {
      useState(sk.snap); if (sk.step != null) S.step = sk.step;
      enterMap(id);
      const m = CUR; const list = EVS.slice();
      for (const e of list) {
        if (e.gone || e.temp) continue;
        if (e.cond) { let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) continue; }
        const k = keyOf(e);
        if (!per[k]) { per[k] = { e, recs: {} }; order.push(k); }
        per[k].recs[sk.label] = await recordEvent(e);
        if (!per[k].sheet && e.spr && !['glow', 'barrier'].includes(e.spr.type)) {
          let sh = null; try { sh = EXP.eventSheet(e); } catch (x) { }
          if (sh) per[k].sheet = { url: sh.canvas.toDataURL('image/png'), fw: sh.fw, fh: sh.fh, base: safeKey(sprKey(e.spr)), src: R.clone(e.spr) };
        }
        EVS = list; CUR = m;
      }
      for (const t of await probeTiles(m)) {
        const k = t.x + ',' + t.y + '|tile';
        if (!per[k]) { per[k] = { e: { x: t.x, y: t.y, tileKind: t.kind }, recs: {} }; order.push(k); }
        per[k].recs[sk.label] = t.rec;
      }
    }
    // 旗で出る出来事(cond)の 旗名。TK の cond が「旗が立っていれば」の形のときだけ分かる(仕掛けの dgOn などは null)
    const condFlag = (e) => { if (!e.cond) return null; const t = e.cond.toString(); let m;
      if ((m = /FL\(\)\.(\w+)|S\.flags\.(\w+)/.exec(t))) return m[1] || m[2];
      if (/S\.flags\['boss' \+ r\]/.test(t)) return 'boss' + M.r; return null; };
    // 最後の段階で cond が偽のため出ていない出来事は、その旗を立てた状態でもう一度記録する(クリア後の出口の魔法陣など)
    const flagPass = {};
    { const last = stepKeys[stepKeys.length - 1];
      useState(last.snap); if (last.step != null) S.step = last.step; enterMap(id);
      const flags = new Set(); for (const e of EVS) { if (e.gone || e.temp || !e.cond) continue; let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) { const fl = condFlag(e); if (fl) flags.add(fl); } }
      if (window.EXPM_TRACE) console.warn('flagpass ' + id + ' ' + [...flags].join(','));
      for (const fl of flags) {
        useState(last.snap); if (last.step != null) S.step = last.step; S.flags[fl] = true; enterMap(id);
        const m = CUR, list = EVS.slice(), seen = new Set();
        for (const e of list) {
          if (e.gone || e.temp) continue;
          if (e.cond) { let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) continue; }
          const k = keyOf(e); seen.add(k);
          if (per[k] && per[k].recs[last.label]) continue; // 旗が無くても 出ている
          if (!per[k]) { per[k] = { e, recs: {} }; order.push(k); }
          per[k].recs['flag:' + fl] = await recordEvent(e); per[k].flag = fl; flagPass[fl] = (flagPass[fl] || 0) + 1;
          EVS = list; CUR = m;
        }
        for (const k of order) if (per[k].recs[last.label] && !per[k].e.tileKind && !seen.has(k)) per[k].hideFlag = fl; // 旗が立つと 消える(倒したボスなど)
      }
    }
    const events = order.map(k => {
      const p = per[k], e = p.e, s = e.spr || null;
      const ev = { x: e.x, y: e.y, dir: e.dir || null, block: e.tileKind ? false : e.block !== false };
      if (e.tileKind) ev.kind = e.tileKind;
      else if (s && s.type === 'chest') ev.kind = 'chest'; else if (s && s.type === 'barrier') ev.kind = 'barrier'; else if (e.boss) ev.kind = 'boss';
      else if (s && s.type === 'glow') ev.kind = 'circle'; else if (e.npc) ev.kind = 'npc'; else if (!s && (e.act || e.touch)) ev.kind = 'examine'; else ev.kind = 'other';
      ev.npc = !!e.npc;
      if (e.wander) ev.wander = true; if (e.stroll) { ev.stroll = true; ev.range = e.range; } if (e.fixDir) ev.fixDir = true; if (e.qid) ev.qid = e.qid; if (e.cond || p.flag) { ev.conditional = true; const fl = p.flag || condFlag(e); if (fl) ev.cond = { flag: fl }; } if (p.hideFlag) ev.hideWhen = { flag: p.hideFlag };
      if (e.tileKind || (e.touch && !e.act)) ev.onTouch = true; else if (e.touch) ev.alsoOnTouch = true;
      if (e.z != null) ev.z = e.z; if (e.alpha != null) ev.alpha = e.alpha;
      if (s) ev.spr = R.clone(s);
      if (p.sheet) ev.sheet = p.sheet;
      return ev;
    });
    const recs = order.map(k => stepKeys.map(sk => per[k].recs[sk.label] || null));
    const flagRecs = order.map(k => per[k].flag ? per[k].recs['flag:' + per[k].flag] : null);
    return { id: M.id, name: M.name, kind: M.kind, role: M.role || M.type || null, r: M.r, w: M.w, h: M.h, ts: TSZ, pass, bgm: M.bgm || null, bgs: M.bgs || null,
      encounter: M.enc ? { region: M.encReg, stepsBase: M.kind === 'dungeon' ? ([34, 34, 34, 50, 34, 48, 36, 56, 46][M.r] || 34) : 44, formula: 'max(16, round(rint(base*0.6, base*1.4) / OPT.enc))' } : null,
      tiles: M.t.slice(), objects, lights, err: Rn.err, groundPNG, atlasPNG, atlasW: P.canvas.width, atlasH: P.canvas.height,
      events, recs, flagRecs, at11: Object.keys(at11).length ? order.map(k => !!per[k].e.tileKind || !!at11[k]) : null, dgAmb: DGA, mech: MX && MX.mech || null, mechErr: MX && MX.err || null, mechPNG: MX && MX.mechPNG || null, floodPNG: MX && MX.floodPNG || null,
      innFront: M.kind === 'town' ? (() => { const a = TA(M.r, 'innFront', 4, 5 + TOWN_OY(M.r)); return { x: a[0], y: a[1] }; })() : null,
      extra: { town: M.town || null, dun: M.dun || null, tower: M.tower || null, castle: M.castle ? { x: M.castle.x, y: M.castle.y, w: M.castle.w, h: M.castle.h } : null, up: M.up || null, down: M.down || null, bossAt: M.bossAt || null, exitAt: M.exitAt || null, entry: M.entry || null, exit: M.exit || null, floors: M.kind === 'dungeon' && !M.ura && !M.kin ? dunFloors(M.r) : null, f: M.f != null ? M.f : null, ura: !!M.ura, kin: !!M.kin }
    };
  }
  window.EXPM = { enterMap, exportMap, freeMaps, useState, pack };
})();
