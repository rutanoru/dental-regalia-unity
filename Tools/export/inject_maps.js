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

  // ---- 1マップ ----
  // canon: 描画に使う状態(スナップの名前)。stepKeys: [{label, snap, step}]
  async function exportMap(id, canon, stepKeys, opts) {
    opts = opts || {};
    freeMaps(null);
    useState(canon);
    setMap(id, 0, 0, 'down');
    const M = CUR;
    const evs0 = EVS.slice();
    EVS = []; let pass = '';
    for (let y = 0; y < M.h; y++) for (let x = 0; x < M.w; x++) pass += passable(x, y) ? '1' : '0';
    EVS = evs0;
    const Rn = EXP.renderMap(M);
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
    try { prerender(M); } catch (x) { }

    const per = {}; const order = [];
    const keyOf = (e) => e.x + ',' + e.y + '|' + (sprKey(e.spr) || (e.npc ? 'npc' : e.boss ? 'boss' : (e.touch && !e.act) ? 'touch' : 'ex'));
    for (const sk of stepKeys) {
      useState(sk.snap); if (sk.step != null) S.step = sk.step;
      setMap(id, 0, 0, 'down');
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
      useState(last.snap); if (last.step != null) S.step = last.step; setMap(id, 0, 0, 'down');
      const flags = new Set(); for (const e of EVS) { if (e.gone || e.temp || !e.cond) continue; let ok = false; try { ok = !!e.cond(); } catch (x) { } if (!ok) { const fl = condFlag(e); if (fl) flags.add(fl); } }
      if (window.EXPM_TRACE) console.warn('flagpass ' + id + ' ' + [...flags].join(','));
      for (const fl of flags) {
        useState(last.snap); if (last.step != null) S.step = last.step; S.flags[fl] = true; setMap(id, 0, 0, 'down');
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
      encounter: M.enc ? { region: M.encReg, stepsBase: M.kind === 'dungeon' ? 22 : 30, formula: 'max(6, round(randInt(base*0.6, base*1.4) / OPT.enc))' } : null,
      tiles: M.t.slice(), objects, lights, err: Rn.err, groundPNG, atlasPNG, atlasW: P.canvas.width, atlasH: P.canvas.height,
      events, recs, flagRecs,
      innFront: M.kind === 'town' ? (() => { const a = TA(M.r, 'innFront', 4, 5 + TOWN_OY(M.r)); return { x: a[0], y: a[1] }; })() : null,
      extra: { town: M.town || null, dun: M.dun || null, tower: M.tower || null, castle: M.castle ? { x: M.castle.x, y: M.castle.y, w: M.castle.w, h: M.castle.h } : null, up: M.up || null, down: M.down || null, bossAt: M.bossAt || null, exitAt: M.exitAt || null, entry: M.entry || null, exit: M.exit || null, floors: M.kind === 'dungeon' && !M.ura && !M.kin ? dunFloors(M.r) : null, f: M.f != null ? M.f : null, ura: !!M.ura, kin: !!M.kin }
    };
  }
  window.EXPM = { exportMap, freeMaps, useState };
})();
