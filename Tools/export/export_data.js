// データ・敵の戦闘絵・戦闘背景・仲間の歩行シートの書き出し
// 使い方: NODE_PATH=$(npm root -g) node export_data.js
'use strict';
const path = require('path');
const fs = require('fs');
const { launch, OUT, writeJSON, writeDataURL } = require('./lib');

(async () => {
  const { b, p, errs } = await launch();
  await p.addScriptTag({ path: path.join(__dirname, 'inject.js') });
  const r = await p.evaluate(() => {
    const clone = (v) => JSON.parse(JSON.stringify(v === undefined ? null : v)); // 関数は落ちる
    const out = { files: {} };
    // ---------- 敵 ----------
    OPT.sv = false; // 正面戦闘の大きさ(通常 210px・ボス 360px が上限)で書き出す
    const art = ENEMY_ART.MAP, bart = ENEMY_ART.BOSS || {};
    const famIdx = {};
    const img = (def, file) => {
      let c = enemyImage(def), procedural = false;
      if (!c) { const sc = def.boss ? Math.round((def.size || 5) * 2.5) : (def.metal ? 5 : 6); c = SPR.monster(def.fam, def.pal, sc); procedural = true; }
      out.files['enemies/' + file + '.png'] = c.toDataURL('image/png');
      return { image: 'enemies/' + file, imageW: c.width, imageH: c.height, procedural, inArtMap: def.boss ? !!bart[def.name] : !!art[def.name], art: (def.boss ? bart[def.name] : art[def.name]) || null };
    };
    const regionsOf = (m) => m.reg;
    out.monsters = GD.MONSTERS.map((m, i) => {
      const st = GD.monStats(m);
      const file = 'm' + String(i).padStart(2, '0') + '_' + m.fam;
      return Object.assign({ index: i, file }, clone(m), { family: clone(GD.FAMILY[m.fam]), stats: st }, img(m, file));
    });
    { const m = GD.RARE; const st = GD.monStats(m); out.rare = Object.assign({ file: 'rare_' + m.fam }, clone(m), { family: clone(GD.FAMILY[m.fam] || null), stats: st }, img(m, 'rare_' + m.fam)); }
    out.bosses = GD.BOSSES.map((m, i) => {
      const d = Object.assign({ boss: true }, m); const st = GD.monStats(d); const file = 'b' + String(i).padStart(2, '0') + '_' + m.fam;
      return Object.assign({ index: i, file }, clone(m), { family: clone(GD.FAMILY[m.fam]), stats: st }, img(d, file));
    });
    out.bossByRegion = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9].map(r => { const b = bossDef(r); return { region: r, boss: b.name, bossIndex: GD.BOSSES.indexOf(b) }; });
    out.eacts = clone(GD.EACTS); out.family = clone(GD.FAMILY);
    // ---------- 仲間 ----------
    out.party = {
      MAX_LV: GD.MAX_LV, STAT: clone(GD.STAT), statShort: clone(GD.STAT_SHORT),
      formulas: {
        classStat: GD.classStat.toString(), expTotal: GD.expTotal.toString(), spForLevel: GD.spForLevel.toString(),
        note: 'classStat(cls,key,L) = round(g[0] + g[1]*(L-1) + g[2]*(L-1)^1.5)。g は classes[cls].g[key]'
      },
      classes: clone(GD.CLASSES), learn: clone(GD.LEARN), startEquip: clone(START_EQ), equipLetter: clone(EQ_LETTER), memberName: clone(MEMBER_NAME),
      newGame: { gold: 40, items: { gum: 3 }, party: ['hero'], heroLevel: 1, note: 'state.js newGame()。仲間の加入時レベル = max(lvMin, round(平均Lv-1))' },
      expTable: Array.from({ length: GD.MAX_LV }, (_, i) => GD.expTotal(i + 1)),
      statTable: {}
    };
    for (const id of Object.keys(GD.CLASSES)) { const t = {}; for (const k of Object.keys(GD.CLASSES[id].g || {})) t[k] = Array.from({ length: GD.MAX_LV }, (_, i) => GD.classStat(id, k, i + 1)); out.party.statTable[id] = t; }
    out.items = { items: clone(GD.ITEMS), equips: clone(GD.EQUIPS), shops: clone(GD.SHOPS), materials: clone(GD.MATERIALS), matByRegion: clone(GD.MAT_BY_REGION), matDropRate: GD.MAT_DROP_RATE, recipes: clone(GD.RECIPES) };
    out.skills = { spells: clone(GD.SPELLS), skills: clone(GD.SKILLS), learn: clone(GD.LEARN), renkei: clone(GD.RENKEI) };
    out.regions = GD.REGIONS.map((rg, i) => Object.assign({ index: i }, clone(rg), {
      monsters: GD.MONSTERS.map((m, j) => m.reg === i ? j : -1).filter(j => j >= 0),
      monsterNames: GD.MONSTERS.filter(m => m.reg === i).map(m => m.name),
      troopMax: i === 0 ? '(平均Lv<3 なら 2、それ以外 3)' : i <= 2 ? 3 : 4,
      rareChance: i >= 1 ? 1 / 32 : 0, dungeonFloors: dunFloors(i)
    }));
    out.troopRule = { source: makeTroop.toString().slice(0, 1200), note: '地域 r>=9(叡智の塔)は r=8 の敵を Lv+30 で使う(mkEnemy)' };
    // ---------- 戦闘背景 ----------
    const keepCUR = CUR; const bb = {};
    BT.en = []; BT.finalPhase = false;
    for (let rr = 0; rr <= 9; rr++) for (const dun of [false, true]) {
      CUR = dun ? { kind: 'dungeon', r: rr, f: 0, id: 'D' + rr + '_0' } : { kind: 'field', r: rr, id: 'F' + rr };
      const c = battleBack(rr, dun); const name = (dun ? 'dungeon_' : 'field_') + rr;
      out.files['battlebacks/' + name + '.png'] = c.toDataURL('image/png');
      bb[name] = { region: rr, inDungeon: dun, nbbKey: nbbKey(rr, dun), source: NBB[nbbKey(rr, dun)] ? 'TK 1枚絵(NBB)' : (MV.img['bb_' + ((dun ? BB_DUN : BB_FIELD)[rr] || [])[0]] ? 'RTP' : '手続き描画(battle.js battleBack)') };
    }
    for (const k of Object.keys(NBB)) { const c = EXP.nc(SW, SH); c.getContext('2d').drawImage(NBB[k], 0, 0, SW, SH); out.files['battlebacks/nbb_' + k + '.png'] = c.toDataURL('image/png'); bb['nbb_' + k] = { nbbKey: k, source: 'TK 1枚絵(NBB)' }; }
    CUR = keepCUR;
    out.battlebacks = { size: [SW, SH], list: bb, rule: nbbKey.toString() };
    // ---------- 仲間の歩行シート ----------
    out.partySheets = {};
    for (const id of Object.keys(GD.CLASSES)) { const s = EXP.partySheet(id); if (!s) continue; out.partySheets['party_' + id] = { url: s.canvas.toDataURL('image/png'), fw: s.fw, fh: s.fh }; }
    return out;
  });
  let total = 0;
  for (const [f, u] of Object.entries(r.files)) { writeDataURL(f, u); total++; }
  writeJSON('data/monsters.json', { note: 'GD.MONSTERS。stats は GD.monStats() の計算結果。image は Resources/TK からのパス(拡張子なし)。procedural=true は手続き描画(SPR.monster)', monsters: r.monsters, rare: r.rare, eacts: r.eacts, family: r.family });
  writeJSON('data/bosses.json', { bosses: r.bosses, byRegion: r.bossByRegion });
  writeJSON('data/party.json', r.party);
  writeJSON('data/items.json', r.items);
  writeJSON('data/skills.json', r.skills);
  writeJSON('data/regions.json', { regions: r.regions, troopRule: r.troopRule });
  writeJSON('battlebacks/index.json', r.battlebacks);
  // 歩行シート
  const ciPath = path.join(OUT, 'chars/index.json');
  const ci = fs.existsSync(ciPath) ? JSON.parse(fs.readFileSync(ciPath, 'utf8')) : { note: '', chars: {} };
  for (const [key, s] of Object.entries(r.partySheets)) { writeDataURL(`chars/${key}.png`, s.url); ci.chars[key] = Object.assign(ci.chars[key] || { usedIn: [] }, { file: `chars/${key}`, fw: s.fw, fh: s.fh, cols: 3, rows: 4, src: { type: 'char', id: key.slice(6) } }); }
  writeJSON('chars/index.json', ci);
  console.log('files', total, 'party sheets', Object.keys(r.partySheets).join(','));
  console.log('procedural monsters:', r.monsters.filter(m => m.procedural).map(m => m.name).join(',') || 'none');
  console.log('not in ENEMY_ART.MAP:', r.monsters.filter(m => !m.inArtMap).map(m => m.name).join(','));
  console.log('procedural bosses:', r.bosses.filter(m => m.procedural).map(m => m.name).join(','), '| rare', r.rare.name, r.rare.procedural);
  console.log('bb:', JSON.stringify(r.battlebacks.list));
  console.log('page errors:', errs.length ? errs.slice(0, 10).join('\n') : 'none');
  await b.close();
})();
