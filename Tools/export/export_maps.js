// マップの書き出し:地面PNG・物体PNG・通行可否・イベント・歩行シート
// 使い方: NODE_PATH=$(npm root -g) node export_maps.js [mapId ...]
//   引数なし = 第1段階の既定(T0, F0, D0_0, D0_1, I0_castle, I0_academy, I0_inn, I0_item)
'use strict';
const path = require('path');
const fs = require('fs');
const { launch, OUT, writeJSON, writeDataURL } = require('./lib');

const DEFAULT = ['T0', 'F0', 'D0_0', 'D0_1', 'I0_castle', 'I0_academy', 'I0_inn', 'I0_item'];

async function exportMap(p, id, charsIndex) {
  const r = await p.evaluate(async (id) => {
    const m = getMap(id);
    setMap(id, 0, 0, 'down');
    const M = CUR;
    const evs = EVS.slice();
    // 通行可否(マスそのもの。イベントによるふさがりは events の block で別に持つ)
    EVS = []; let pass = '';
    for (let y = 0; y < M.h; y++) for (let x = 0; x < M.w; x++) pass += passable(x, y) ? '1' : '0';
    EVS = evs;
    const trans = await EXP.probeTransfers(M);
    // 描画
    const R = EXP.renderMap(M);
    const uniq = new Map(); const objects = [];
    for (const o of R.objs) {
      const url = o.canvas.toDataURL('image/png'); let n = uniq.get(url); if (n == null) { n = uniq.size; uniq.set(url, n); }
      const rec = { n, x: o.x, y: o.y, w: o.w, h: o.h, footY: o.footY, layer: o.layer, kind: o.kind, key: o.key };
      if (o.splitY != null) rec.splitY = o.splitY; if (o.tile) rec.tile = o.tile;
      objects.push(rec);
    }
    // イベント
    const sheets = {}; const sheetHash = {};
    const safeKey = (s) => String(s).replace(/[^A-Za-z0-9_]/g, '_');
    const events = [];
    for (const e of evs) {
      const s = e.spr || null; const ev = { x: e.x, y: e.y, dir: e.dir || null, block: e.block !== false };
      if (s && s.type === 'chest') ev.kind = 'chest'; else if (s && s.type === 'barrier') ev.kind = 'barrier'; else if (e.boss) ev.kind = 'boss';
      else if (s && s.type === 'glow') ev.kind = 'circle'; else if (e.npc) ev.kind = 'npc'; else if (!s && (e.act || e.touch)) ev.kind = 'examine'; else ev.kind = 'other';
      ev.npc = !!e.npc;
      if (e.wander) ev.wander = true; if (e.stroll) { ev.stroll = true; ev.range = e.range; } if (e.fixDir) ev.fixDir = true; if (e.qid) ev.qid = e.qid; if (e.cond) ev.conditional = true;
      if (e.touch) ev.onTouch = true;
      if (s) ev.spr = JSON.parse(JSON.stringify(s));
      if (s && ['person', 'char', 'nk', 'vx', 'ura', 'uraW', 'kin', 'mon', 'chest'].includes(s.type)) {
        let base = s.type === 'person' ? s.kind : s.type === 'char' ? 'party_' + s.id : s.type === 'chest' ? 'chest' + (s.open ? '_open' : '') : s.type + '_' + (s.id || s.kind || s.k || s.fam || 'x');
        base = safeKey(base);
        const sh = EXP.eventSheet(e);
        if (sh) {
          const url = sh.canvas.toDataURL('image/png');
          let key = sheetHash[url];
          if (!key) { key = base; let i = 2; while (sheets[key]) key = base + '_' + (i++); sheets[key] = { url, fw: sh.fw, fh: sh.fh, src: s }; sheetHash[url] = key; }
          ev.sprite = 'chars/' + key;
        }
      }
      const fn = e.act || e.touch;
      if (fn && EXP.isSafeAct(fn)) { const lines = await EXP.captureSay(fn, e); ev.lines = lines.flatMap(t => t.split('\f')); }
      else if (fn) { ev.act = 'unsafe'; ev.actSource = fn.toString().slice(0, 160); }
      events.push(ev);
    }
    for (const t of trans) {
      const ev = { x: t.x, y: t.y, dir: null, kind: tAt(M, t.x, t.y) === T.DOOR ? 'door' : (tAt(M, t.x, t.y) === T.STAIRU || tAt(M, t.x, t.y) === T.STAIRD) ? 'stairs' : 'transfer', npc: false, block: false, onTouch: true };
      if (t.to) ev.to = t.to; if (t.lines.length) ev.lines = t.lines.flatMap(s => s.split('\f'));
      events.push(ev);
    }
    const TN = {}; for (const k in T) TN[T[k]] = k;
    const enc = M.enc ? { region: M.encReg, stepsBase: M.kind === 'dungeon' ? 22 : 30, formula: 'max(6, round(randInt(base*0.6, base*1.4) / OPT.enc))' } : null;
    return {
      id: M.id, name: M.name, kind: M.kind, role: M.role || M.type || null, r: M.r, w: M.w, h: M.h, ts: TS, pass, bgm: M.bgm || null, bgs: M.bgs || null, encounter: enc,
      tiles: M.t.slice(), tileNames: TN, objects, events, lights: R.lights, err: R.err,
      groundURL: R.ground.toDataURL('image/png'), spriteURLs: [...uniq.keys()], sheets,
      extra: { town: M.town || null, dun: M.dun || null, tower: M.tower || null, castle: M.castle ? { x: M.castle.x, y: M.castle.y, w: M.castle.w, h: M.castle.h } : null, up: M.up || null, down: M.down || null, bossAt: M.bossAt || null, exitAt: M.exitAt || null, entry: M.entry || null, exit: M.exit || null, floors: M.kind === 'dungeon' ? dunFloors(M.r) : null }
    };
  }, id);
  // 書き出し
  writeDataURL(`maps/${id}_ground.png`, r.groundURL);
  r.spriteURLs.forEach((u, n) => writeDataURL(`maps/${id}_o${n}.png`, u));
  // 古い物体PNGの掃除
  const dir = path.join(OUT, 'maps');
  for (const f of fs.readdirSync(dir)) { const mm = f.match(new RegExp('^' + id + '_o(\\d+)\\.png(\\.meta)?$')); if (mm && +mm[1] >= r.spriteURLs.length) fs.unlinkSync(path.join(dir, f)); }
  for (const [key, s] of Object.entries(r.sheets)) {
    if (!charsIndex[key]) { writeDataURL(`chars/${key}.png`, s.url); charsIndex[key] = { file: `chars/${key}`, fw: s.fw, fh: s.fh, cols: 3, rows: 4, src: s.src, usedIn: [] }; }
    if (!charsIndex[key].usedIn.includes(id)) charsIndex[key].usedIn.push(id);
  }
  const json = {
    id: r.id, name: r.name, kind: r.kind, role: r.role, region: r.r, w: r.w, h: r.h, ts: r.ts, pass: r.pass,
    ground: `maps/${id}_ground`,
    objects: r.objects.map(o => Object.assign({ sprite: `maps/${id}_o${o.n}` }, o, { n: undefined })),
    events: r.events, bgm: r.bgm, bgs: r.bgs, encounter: r.encounter, lights: r.lights,
    tiles: r.tiles, tileNames: r.tileNames, extra: r.extra
  };
  writeJSON(`maps/${id}.json`, json);
  return { id, w: r.w, h: r.h, objects: r.objects.length, uniqSprites: r.spriteURLs.length, events: r.events.length, err: r.err };
}

(async () => {
  const ids = process.argv.slice(2).length ? process.argv.slice(2) : DEFAULT;
  const { b, p, errs } = await launch();
  await p.addScriptTag({ path: path.join(__dirname, 'inject.js') });
  const ciPath = path.join(OUT, 'chars/index.json');
  let ci = fs.existsSync(ciPath) ? JSON.parse(fs.readFileSync(ciPath, 'utf8')) : { note: '', chars: {} };
  const charsIndex = ci.chars;
  const sum = [];
  for (const id of ids) { try { const s = await exportMap(p, id, charsIndex); sum.push(s); console.log(JSON.stringify(s)); } catch (e) { console.log('FAIL', id, e.message); sum.push({ id, fail: e.message }); } }
  ci.note = 'TK の歩行シート。1コマ fw×fh、3列(歩行パターン0,1,2)×4行(下・左・右・上)。コマの下端中央 = マスの下端中央(TK の描画位置そのまま)。影は除いてある。';
  writeJSON('chars/index.json', ci);
  console.log('page errors:', errs.length ? errs.slice(0, 10).join('\n') : 'none');
  await b.close();
})();
