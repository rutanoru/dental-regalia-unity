// マップの書き出し(.drmp 形式。docs/PHASE2.md)
//   ページ内で TK の物語を一度ふつうに進めて(sim_story.js)各段階の状態を取り、
//   マップごとに 地面(JPEG)・物体アトラス(PNG)・通行可否・イベント(段階ごとの台詞・行き先・宝箱・店・宿・ボス)を取り出す。
//   ここでは中間物を Tools/export/.work/maps/<id>/ に書き、pack_drmp.py が .drmp にまとめる。
// 使い方: NODE_PATH=$(npm root -g) node export_maps.js [mapId ...]   (引数なし = 全マップ)
'use strict';
const path = require('path');
const fs = require('fs');
const { chromium } = require('playwright');
const { boot, OUT, writeJSON, writeDataURL, mkdirp, rnDeep } = require('./lib');
const WORK = path.join(__dirname, '.work', 'maps');
const FIRST = [0, 1, 3, 5, 7, 9, 12, 14]; // 地方 r に はじめて 入る 段階
const STEPS = Array.from({ length: 19 }, (_, i) => i);

function plan(m) {
  // 描画の代表状態と、台詞を取る段階
  const id = m.id;
  if (/^K/.test(id)) return { canon: 'kid', keys: [{ label: 'kid', snap: 'kid' }], kid: true };
  let first = 0;
  if (/^U/.test(id) || /^D9_/.test(id)) first = 18;
  else if (/^D8_/.test(id)) first = 17;
  else if (m.region != null && m.region >= 0 && m.region <= 7) first = FIRST[m.region];
  const keys = STEPS.filter(q => q >= first && q !== 11).map(q => ({ label: String(q), snap: String(q), step: q }));
  return { canon: String(first), keys, first };
}

const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
function ranges(steps) { const out = []; for (const s of steps) { const l = out[out.length - 1]; if (l && l[1] === s - 1) l[1] = s; else out.push([s, s]); } return out; }

function mergeEvent(ev, recsByLabel, pl) {
  // recsByLabel: label -> rec|null。段階 11(蝕の日の一瞬)は 12 と同じとみなす
  const bySt = {};
  if (pl.kid) { const r = recsByLabel.kid; if (r) for (let q = 0; q <= 18; q++) bySt[q] = r; }
  else for (const k of pl.keys) { const r = recsByLabel[k.label]; if (r) bySt[k.step] = r; }
  if (!pl.kid && bySt[12] && pl.first <= 11 && !recsByLabel.no11) bySt[11] = bySt[12];
  const present = Object.keys(bySt).map(Number).sort((a, b) => a - b);
  if (!present.length) return null;
  const canon = bySt[present[0]];
  const lbs = [];
  for (const q of present) {
    const r = bySt[q]; const sig = { lines: r.lines || [] }; if (r.dest) sig.dest = r.dest;
    const l = lbs[lbs.length - 1];
    if (l && l.to === q - 1 && same(l.sig, sig)) l.to = q; else lbs.push({ from: q, to: q, sig });
  }
  ev.lines = canon.lines || [];
  ev.linesByStep = lbs.map(l => Object.assign({ from: l.from, to: l.to, lines: l.sig.lines }, l.sig.dest ? { dest: l.sig.dest } : {}));
  const all = pl.kid ? [] : pl.keys.map(k => k.step).concat(pl.first <= 11 ? [11] : []).sort((a, b) => a - b);
  if (!pl.kid && present.length !== all.length) ev.steps = ranges(present).map(([a, b]) => ({ from: a, to: b }));
  if (pl.kid) ev.kidOnly = true;
  const firstWith = (f) => { for (const q of present) if (bySt[q][f] != null) return bySt[q][f]; return null; };
  const dest = firstWith('dest'); if (dest) ev.to = dest;
  else { const gd = firstWith('gatedDest'); if (gd) { ev.to = gd; ev.gated = true; } } // 出来事を済ませるまで通れない(その間は linesByStep の文が出る)
  const asks = firstWith('asks'); if (asks) ev.asks = asks;
  const shop = firstWith('shop'); if (shop) { ev.shop = shop; ev.kind = ev.kind === 'npc' ? 'npc' : ev.kind; ev.role = 'shop'; }
  const inn = firstWith('inn'); if (inn != null) { ev.inn = inn; ev.role = 'inn'; const innR = firstWith('innRegion'); if (innR != null) ev.innRegion = innR;
    // 蝕の日のあとの王都は 無料(TK innService)
    const prices = present.map(q => ({ q, p: bySt[q].inn })).filter(x => x.p != null);
    if (prices.some(x => x.p !== inn)) ev.innByStep = ranges(prices.map(x => x.q)).map(([a, b]) => ({ from: a, to: b, price: bySt[a].inn })).reduce((o, r) => { const l = o[o.length - 1]; if (l && l.price === r.price && l.to === r.from - 1) l.to = r.to; else o.push(r); return o; }, []);
  }
  const ch = firstWith('church'); if (ch != null) { ev.church = ch; ev.role = 'church'; }
  const ac = firstWith('academy'); if (ac) { ev.academy = ac; ev.role = 'academy'; }
  const bt = firstWith('battle'); if (bt) { ev.battle = bt; if (bt.boss != null) ev.boss = bt.boss; if (bt.uraBoss) ev.uraBoss = bt.uraBoss; if (bt.kidBoss) ev.kidBoss = bt.kidBoss; }
  const chest = firstWith('chest'); if (chest) ev.chest = chest;
  const errs = present.map(q => bySt[q].err).filter(Boolean); if (errs.length) ev.captureError = errs[0];
  return ev;
}

async function newPage(b, errs) {
  const p = await boot(b, errs);
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js', 'inject_maps.js']) await p.addScriptTag({ path: path.join(__dirname, f) });
  const log = await p.evaluate(() => SIM.run());
  return { p, log };
}

(async () => {
  // --part=i/n … 全マップを n 個に分けた i 番目だけ(同時に流す用。歩行シートの表は .work/chars_part<i>.json に出し、merge_chars.js でまとめる)
  const partArg = process.argv.find(a => a.startsWith('--part='));
  const part = partArg ? partArg.slice(7).split('/').map(Number) : null;
  const evOnly = process.argv.includes('--events'); // 絵は描き直さず、前の書き出しの 人・出来事だけを 入れかえる(絵が 変わっていないと 分かっているとき用)
  const want = process.argv.slice(2).filter(a => !a.startsWith('--'));
  const idx = JSON.parse(fs.readFileSync(path.join(OUT, 'maps/index.json'), 'utf8'));
  const maps = idx.maps.filter((m, i) => !m.error && (!want.length || want.includes(m.id)) && (!part || i % part[1] === part[0]));
  const ciPath = path.join(OUT, 'chars/index.json');
  const ci = fs.existsSync(ciPath) ? JSON.parse(fs.readFileSync(ciPath, 'utf8')) : { note: '', chars: {} };
  const crypto = require('crypto');
  const md5 = (b64) => crypto.createHash('md5').update(b64).digest('hex');
  // 既にある歩行シートは中身(base64)の md5 で引けるように
  const sheetHash = {};
  for (const [k, v] of Object.entries(ci.chars)) {
    const f = path.join(OUT, (v.file || 'chars/' + k) + '.png');
    if (!v.hash && fs.existsSync(f)) v.hash = md5(fs.readFileSync(f).toString('base64'));
    if (v.hash && !sheetHash[v.hash]) sheetHash[v.hash] = k; // 同じ絵に 別名があるときは 先に書き出した名で(流し直しても 名が 入れかわらない)
  }
  const b = await chromium.launch();
  let errs = [], cur = null, count = 0;
  const t0 = Date.now();
  for (const m of maps) {
    if (!cur || count >= 25) { if (cur) await cur.p.close(); errs = []; cur = await newPage(b, errs); count = 0; }
    count++;
    const pl = plan(m);
    let r;
    try { r = await cur.p.evaluate(([id, canon, keys, eventsOnly]) => EXPM.exportMap(id, canon, keys, { eventsOnly }), [m.id, pl.canon, pl.keys, evOnly]); }
    catch (e) { process.exitCode = 1; console.log('FAIL', m.id, e.message.slice(0, 300)); try { await cur.p.close(); } catch (x) { } cur = null; continue; }
    const dir = path.join(WORK, m.id); mkdirp(dir);
    if (!evOnly) {
    fs.writeFileSync(path.join(dir, 'ground.png'), Buffer.from(r.groundPNG.split(',')[1], 'base64'));
    fs.writeFileSync(path.join(dir, 'atlas.png'), Buffer.from(r.atlasPNG.split(',')[1], 'base64'));
    // ダンジョンの仕掛け(絵: mech.png、水が引いた後の地面: flood_<id>.png)
    for (const f of fs.readdirSync(dir)) if (/^(mech|flood_.*)\.png$/.test(f)) fs.unlinkSync(path.join(dir, f));
    if (r.mechPNG) fs.writeFileSync(path.join(dir, 'mech.png'), Buffer.from(r.mechPNG.split(',')[1], 'base64'));
    if (r.floodPNG) for (const [k, u] of Object.entries(r.floodPNG)) fs.writeFileSync(path.join(dir, 'flood_' + k + '.png'), Buffer.from(u.split(',')[1], 'base64'));
    }
    if (r.mechErr) console.log('  MECH_ERR', r.mechErr);
    // イベント(段階ごとにまとめる)と歩行シート
    const events = [];
    r.events.forEach((ev, i) => {
      const byLabel = {}; pl.keys.forEach((k, j) => { byLabel[k.label] = r.recs[i][j]; });
      // 旗を立てたときだけ出る出来事(ev.cond.flag)は 最後の段階の記録として扱う
      if (r.flagRecs && r.flagRecs[i] && !Object.values(byLabel).some(Boolean)) byLabel[pl.keys[pl.keys.length - 1].label] = r.flagRecs[i];
      const sh = ev.sheet; delete ev.sheet;
      if (sh) {
        const h = md5(sh.url.split(',')[1]);
        let key = sheetHash[h];
        if (!key) { key = sh.base; let n = 2; while (ci.chars[key] && ci.chars[key].hash !== h) key = sh.base + '_' + (n++); writeDataURL(`chars/${key}.png`, sh.url); ci.chars[key] = { file: `chars/${key}`, fw: sh.fw, fh: sh.fh, cols: 3, rows: 4, src: sh.src, usedIn: [], hash: h }; sheetHash[h] = key; }
        if (!ci.chars[key].usedIn.includes(m.id)) ci.chars[key].usedIn.push(m.id);
        ev.sprite = 'chars/' + key;
      }
      if (r.at11 && !r.at11[i]) byLabel.no11 = true;
      const e2 = mergeEvent(ev, byLabel, pl); if (e2) events.push(e2);
    });
    const json = {
      id: r.id, name: r.name, kind: r.kind, role: r.role, region: r.r, w: r.w, h: r.h, ts: r.ts, pass: r.pass,
      images: [{ name: 'ground', fmt: 'jpg', w: r.w * r.ts, h: r.h * r.ts }, { name: 'atlas', fmt: 'png', w: r.atlasW, h: r.atlasH }],
      objects: r.objects, events, bgm: r.bgm, bgs: r.bgs, encounter: r.encounter, lights: r.lights,
      tiles: r.tiles, extra: r.extra, stepsCaptured: pl.kid ? ['kid'] : pl.keys.map(k => k.step), firstStep: pl.kid ? null : pl.first
    };
    if (r.innFront) json.innFront = r.innFront;
    if (r.dgAmb) json.dg = r.dgAmb;
    if (r.mech) {
      json.mech = r.mech;
      // 出来事と仕掛けを結ぶ(event.mech = {type, id | cart, end})
      for (const e of events) {
        const t = e.spr && e.spr.type;
        if (t === 'dgGate') { const g = r.mech.gates.find(g => g.x === e.x && g.y === e.y); if (g) e.mech = { type: 'gate', id: g.id }; }
        else if (t === 'dgLever') { const l = r.mech.levers.find(l => l.x === e.x && l.y === e.y); if (l) e.mech = { type: 'lever', id: l.id }; }
        else if (t === 'dgCart') { const i = r.mech.carts.findIndex(c => (c.a.x === e.x && c.a.y === e.y) || (c.b.x === e.x && c.b.y === e.y)); if (i >= 0) { const c = r.mech.carts[i]; e.mech = { type: 'cart', cart: i, end: c.a.x === e.x && c.a.y === e.y ? 'a' : 'b' }; } }
      }
    }
    if (r.err) json.renderError = r.err;
    const jf = path.join(dir, 'map.json');
    fs.writeFileSync(jf, JSON.stringify(evOnly ? Object.assign(JSON.parse(fs.readFileSync(jf, 'utf8')), { events: rnDeep(json).events }) : rnDeep(json)));
    const nl = events.filter(e => e.linesByStep && e.linesByStep.length > 1).length;
    console.log(`${m.id} ${r.w}x${r.h} obj=${r.objects.length} atlas=${r.atlasW}x${r.atlasH} ev=${events.length} varying=${nl} t=${((Date.now() - t0) / 1000).toFixed(0)}s${r.err ? ' RENDER_ERR ' + String(r.err).slice(0, 120) : ''}`);
    if (errs.length) { console.log('  page errors:', errs.slice(0, 3).map(s => s.slice(0, 200)).join(' | ')); errs.length = 0; }
  }
  ci.note = 'TK の歩行シート。1コマ fw×fh、3列(歩行パターン0,1,2)×4行(下・左・右・上)。コマの下端中央 = マスの下端中央(TK の描画位置そのまま)。影は除いてある。';
  if (part) fs.writeFileSync(path.join(__dirname, '.work', `chars_part${part[0]}.json`), JSON.stringify(ci));
  else writeJSON('chars/index.json', ci);
  if (cur) await cur.p.close();
  await b.close();
})();
