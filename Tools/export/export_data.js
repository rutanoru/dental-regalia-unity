// データ(gd/shops/ura/monsters/bosses/party/items/skills/regions)・敵の戦闘絵・戦闘背景(jpg)・
// 歩行シート(仲間/ボス)・顔(faces)の書き出し。TK の最新の状態(nakama.js 等の差し替え後)から取る。
// 使い方: NODE_PATH=$(npm root -g) node export_data.js [gd|faces|ura|enemies|walk|bb ...](省略で全部)
'use strict';
const path = require('path');
const fs = require('fs');
const http = require('http');
const { launch, OUT, writeJSON, writeDataURL, mkdirp, rn, literal } = require('./lib');

const ONLY = new Set(process.argv.slice(2));
const want = k => ONLY.size === 0 || ONLY.has(k);
const get = u => new Promise((res, rej) => http.get(u, r => { let b = ''; r.setEncoding('utf8'); r.on('data', c => b += c); r.on('end', () => res(b)); }).on('error', rej));
function writeRaw(rel, obj) { const f = path.join(OUT, rel); mkdirp(path.dirname(f)); fs.writeFileSync(f, JSON.stringify(obj, null, 1)); return f; }
function rmGlob(dir, re) { if (!fs.existsSync(dir)) return 0; let n = 0; for (const f of fs.readdirSync(dir)) if (re.test(f)) { fs.unlinkSync(path.join(dir, f)); n++; } return n; }

(async () => {
  const t0 = Date.now();
  const nak = await get('http://127.0.0.1:8791/js/nakama.js');
  const kst = await get('http://127.0.0.1:8791/js/kinri_story.js');
  const SRC = {
    URA_POOL: literal(nak, 'POOL', "const DUN_NAME = '白の揺籃'"),
    URA_LVUP: literal(nak, 'LVUP', "const DUN_NAME = '白の揺籃'"),
    URA_WSZ: literal(nak, 'WSZ', 'const ART_SRC'), URA_WSH: literal(nak, 'WSH', 'const ART_SRC'),
    EN2_SZ: literal(nak, 'SZ', 'const BW = {'), EN2_SH: literal(nak, 'SH', 'const BW = {'),
    CROW: literal(kst, 'CROW', '//  6. 物語'),
    GENERIC: literal(nak, 'GENERIC', '顔グラと 歩き絵を そろえる')
  };
  const { b, p, errs } = await launch();
  await p.addScriptTag({ path: path.join(__dirname, 'inject.js') });
  await p.evaluate(() => Promise.all([MV.ready, URA.artLoad]).then(() => new Promise(r => setTimeout(r, 500))));
  const done = [];
  const say = (s) => { console.log(`[${((Date.now() - t0) / 1000).toFixed(1)}s] ${s}`); done.push(s); };

  // ================= gd.json / party / items / skills / regions / shops =================
  if (want('gd')) {
    const r = await p.evaluate(() => {
      const clone = v => JSON.parse(JSON.stringify(v === undefined ? null : v));
      const gd = {}, fns = {};
      for (const k of Object.keys(GD)) { const v = GD[k]; if (typeof v === 'function') fns[k] = v.toString(); else gd[k] = clone(v); }
      // 戦闘の読み込み(BattleData.cs)が使う 難易度・経験値の係数・ボス/地域の補正(kinri.js)と 仲間の表(state.js)
      Object.assign(gd, {
        DIFFS: clone(KIN.DIFFS), DIFF_ORDER: clone(KIN.ORDER), EXPK: clone(KIN.EXPK), BOSS_FIX: clone(KIN.BOSS_FIX), REG_FIX: clone(KIN.REG_FIX),
        MEMBER_NAME: clone(MEMBER_NAME), START_EQ: clone(START_EQ), EQ_LETTER: clone(EQ_LETTER),
        EXP_TABLE: Array.from({ length: GD.MAX_LV }, (_, i) => GD.expTotal(i + 1)),
        INN_PRICE: Array.from({ length: 10 }, (_, r) => innPrice(r)),
        PACE: KIN.PACE, PACE_R: clone(KIN.PACE_R), GOLD_R: clone(KIN.GOLD_R), WEAK_MARK: 1
      });
      fns.kin_expCurve = KIN.expCurve.toString(); fns.innPrice = innPrice.toString(); fns.makeTroop = makeTroop.toString(); fns.mkEnemy = mkEnemy.toString();
      gd._fnSource = fns;
      gd._note = 'TK の GD(関数は _fnSource に文字列で)+ KIN.DIFFS/EXPK/BOSS_FIX/REG_FIX(kinri.js)+ MEMBER_NAME/START_EQ/EQ_LETTER(state.js)。名前は ボルカースに 改名済み';
      // 店:menu.js shopService と同じ絞りこみ(道具屋=sh.items / 武器屋=slot w / 防具屋=slot w 以外)
      const shops = {}; // 形は {"item:<r>":{kind,items:[{id,name,price}]}, "weapon:<r>":{kind,equips:[...]}, ...}。売値 = floor(price/2)、price 0 は売れない
      for (let rr = 0; rr < GD.REGIONS.length; rr++) {
        const sh = GD.SHOPS[GD.REGIONS[rr].shop]; if (!sh) continue;
        const ent = id => { const it = GD.ITEMS[id] || GD.EQUIPS[id]; return { id, name: it.name, price: it.price }; };
        shops['item:' + rr] = { kind: 'item', region: rr, shop: GD.REGIONS[rr].shop, items: sh.items.map(ent) };
        shops['weapon:' + rr] = { kind: 'weapon', region: rr, shop: GD.REGIONS[rr].shop, equips: sh.equips.filter(id => GD.EQUIPS[id].slot === 'w').map(ent) };
        shops['armor:' + rr] = { kind: 'armor', region: rr, shop: GD.REGIONS[rr].shop, equips: sh.equips.filter(id => GD.EQUIPS[id].slot !== 'w').map(ent) };
      }
      const party = {
        MAX_LV: GD.MAX_LV, STAT: clone(GD.STAT), statShort: clone(GD.STAT_SHORT),
        formulas: { classStat: GD.classStat.toString(), expTotal: GD.expTotal.toString(), spForLevel: GD.spForLevel && GD.spForLevel.toString(), note: 'classStat(cls,key,L) = round(g[0] + g[1]*(L-1) + g[2]*(L-1)^1.5)。g は classes[cls].g[key]' },
        classes: clone(GD.CLASSES), learn: clone(GD.LEARN), startEquip: clone(START_EQ), equipLetter: clone(EQ_LETTER), memberName: clone(MEMBER_NAME),
        newGame: { gold: 40, items: { gum: 3 }, party: ['hero'], heroLevel: 1, note: 'state.js newGame()' },
        expTable: gd.EXP_TABLE, statTable: {}
      };
      for (const id of Object.keys(GD.CLASSES)) { const t = {}; for (const k of Object.keys(GD.CLASSES[id].g || {})) t[k] = Array.from({ length: GD.MAX_LV }, (_, i) => GD.classStat(id, k, i + 1)); party.statTable[id] = t; }
      const items = { items: clone(GD.ITEMS), equips: clone(GD.EQUIPS), shops: clone(GD.SHOPS), materials: clone(GD.MATERIALS), matByRegion: clone(GD.MAT_BY_REGION), matDropRate: GD.MAT_DROP_RATE, recipes: clone(GD.RECIPES) };
      const skills = { spells: clone(GD.SPELLS), skills: clone(GD.SKILLS), learn: clone(GD.LEARN), renkei: clone(GD.RENKEI) };
      const regions = GD.REGIONS.map((rg, i) => Object.assign({ index: i }, clone(rg), {
        monsters: GD.MONSTERS.map((m, j) => m.reg === i ? j : -1).filter(j => j >= 0), monsterNames: GD.MONSTERS.filter(m => m.reg === i).map(m => m.name),
        dungeonFloors: dunFloors(i), innPrice: innPrice(i)
      }));
      return { gd, shops, party, items, skills, regions, troopSrc: makeTroop.toString() };
    });
    writeJSON('data/gd.json', r.gd);
    writeJSON('data/shops.json', r.shops);
    writeJSON('data/party.json', r.party);
    writeJSON('data/items.json', r.items);
    writeJSON('data/skills.json', r.skills);
    writeJSON('data/regions.json', { regions: r.regions, troopRule: { source: r.troopSrc } });
    say(`gd.json(キー ${Object.keys(r.gd).length})・shops.json(${Object.keys(r.shops).length} 店)・party/items/skills/regions`);
  }

  // ================= faces =================
  if (want('faces')) {
    const r = await p.evaluate(async () => {
      const files = {}, info = {};
      const toURL = (im, w, h, sx, sy, sw, sh) => { const c = document.createElement('canvas'); c.width = w; c.height = h; const g = c.getContext('2d'); g.imageSmoothingQuality = 'high'; g.drawImage(im, sx || 0, sy || 0, sw || im.naturalWidth || im.width, sh || im.naturalHeight || im.height, 0, 0, w, h); return c.toDataURL('image/png'); };
      const ready = im => im && (im.complete === undefined || (im.complete && im.naturalWidth));
      for (let k = 0; k < 40 && Object.keys(IMG).some(n => /^(face|stand)_/.test(n) && !ready(IMG[n])); k++) await new Promise(r => setTimeout(r, 100));
      for (const n of Object.keys(IMG)) {
        const m = /^(face|stand)_(.+)$/.exec(n); if (!m) continue; const im = IMG[n]; if (!ready(im)) { info[n] = 'not loaded'; continue; }
        const w = im.naturalWidth || im.width, h = im.naturalHeight || im.height;
        if (m[1] === 'face') { const s = Math.min(w, h); files[m[2]] = toURL(im, s, s, 0, 0, s, s); info[m[2]] = { src: 'IMG.' + n, size: s }; }
        else { files['stand_' + m[2]] = toURL(im, w, h); info['stand_' + m[2]] = { src: 'IMG.' + n, w, h }; }
      }
      // ツクールの顔シート(4×2)は 1つずつ切り出す:<シート>_<番号>
      for (const n of Object.keys(MV.img)) {
        if (!/^fc_/.test(n)) continue; const im = MV.img[n]; if (!ready(im)) continue; const sheet = n.slice(3);
        const w = im.naturalWidth || im.width, h = im.naturalHeight || im.height, cw = Math.floor(w / 4), ch = Math.floor(h / 2), s = Math.min(cw, ch);
        for (let i = 0; i < 8; i++) { files[sheet + '_' + i] = toURL(im, s, s, (i % 4) * cw, Math.floor(i / 4) * ch, s, s); info[sheet + '_' + i] = { src: 'MV.img.' + n + '[' + i + ']', size: s }; }
      }
      const key = v => v == null ? null : typeof v === 'string' ? v : Array.isArray(v) ? v[0] + '_' + v[1] : null;
      const index = {};
      for (const [n, v] of Object.entries(FACE_BY_NAME)) { const k = key(v); if (k) index[n] = k; }
      for (const [n, v] of Object.entries(NAME_FACE)) { const k = key(v); if (k) index[n] = k; } // parseSpeaker は NAME_FACE を先に見る
      index['{H}'] = 'hero';
      const kinds = {};
      for (const [k, c] of Object.entries(typeof MV_CHAR === 'object' ? MV_CHAR : {})) if (c && /^SF_Actor[123]$/.test(c[0])) kinds[k] = c[0] + '_' + c[1];
      return { files, info, index, kinds, heroName: heroName() };
    });
    const dir = path.join(OUT, 'faces'); mkdirp(dir);
    rmGlob(dir, /\.png$/);
    for (const [k, u] of Object.entries(r.files)) writeDataURL(`faces/${k}.png`, u);
    // 改名した名前(ボルカース等)でも引けるように。旧名の鍵も残す
    const idx = {}; for (const [n, k] of Object.entries(r.index)) { idx[n] = k; const nn = rn(n); if (!(nn in r.index)) idx[nn] = k; }
    const missing = Object.entries(idx).filter(([, k]) => !r.files[k]);
    writeRaw('faces/index.json', idx);
    writeRaw('faces/kinds.json', {
      _note: '名前が役目だけの人(generic)や、顔の表に無い人が最初の話し手のとき、話しかけた相手の歩行の種類(spr.kind)から顔を決める(nakama.js parseSpeaker の差し替え)。kind → 顔キー',
      kinds: r.kinds, generic: SRC.GENERIC, genericPrefix: '^(非番の|新入りの|見張りの|年寄りの)\\s*',
      rule: 'name が {H}/NAME_FACE にあればそれ。無ければ generic か prefix 一致なら kinds[spr.kind](無ければ顔なし)。そうでなく 顔が無く、その会話の最初の話し手なら kinds[spr.kind]'
    });
    writeRaw('faces/files.json', r.info);
    say(`faces: png ${Object.keys(r.files).length} 枚(顔 ${Object.keys(r.files).filter(k => !/^stand_/.test(k)).length}・立ち絵 ${Object.keys(r.files).filter(k => /^stand_/.test(k)).length})・index ${Object.keys(idx).length} 名・kinds ${Object.keys(r.kinds).length}` + (missing.length ? ` ・絵の無い鍵: ${missing.map(x => x.join('=')).join(',')}` : ''));
  }

  // ================= 敵の戦闘絵 + monsters/bosses/ura =================
  if (want('enemies') || want('ura')) {
    const r = await p.evaluate((SRC) => {
      const clone = v => JSON.parse(JSON.stringify(v === undefined ? null : v));
      OPT.sv = false; // 正面戦闘の大きさ(通常 210px・ボス 360px が上限)
      const files = {}, index = {};
      const img = (def, file) => {
        let c = enemyImage(def), procedural = false;
        if (!c) { const sc = def.boss ? Math.round((def.size || 5) * 2.5) : (def.metal ? 5 : 6); c = SPR.monster(def.fam, def.pal, sc); procedural = true; }
        if (c instanceof HTMLImageElement) { const cc = document.createElement('canvas'); cc.width = c.naturalWidth; cc.height = c.naturalHeight; cc.getContext('2d').drawImage(c, 0, 0); c = cc; }
        files['enemies/' + file + '.png'] = c.toDataURL('image/png'); index[def.name] = file;
        const art = (def.boss ? ENEMY_ART.BOSS[def.name] : ENEMY_ART.MAP[def.name]) || (def.boss ? BOSS_IMG[def.name] : null) || null;
        return { image: 'enemies/' + file, imageW: c.width, imageH: c.height, procedural, art };
      };
      const pad = i => String(i).padStart(2, '0');
      const monsters = GD.MONSTERS.map((m, i) => { const file = 'm' + pad(i) + '_' + m.fam; return Object.assign({ index: i, file }, clone(m), { family: clone(GD.FAMILY[m.fam]), stats: GD.monStats(m) }, img(m, file)); });
      const rare = (() => { const m = GD.RARE, file = 'rare_' + m.fam; return Object.assign({ file }, clone(m), { family: clone(GD.FAMILY[m.fam] || null), stats: GD.monStats(m) }, img(m, file)); })();
      const bosses = GD.BOSSES.map((m, i) => { const d = Object.assign({ boss: true }, m), file = 'b' + pad(i) + '_' + m.fam; return Object.assign({ index: i, file }, clone(m), { family: clone(GD.FAMILY[m.fam]), stats: GD.monStats(d) }, img(d, file)); });
      const crow = Object.assign({}, SRC.CROW); if (window.NKD) { crow.ml = NKD.CROW_ML; crow.hpM = NKD.CROW_HPM; crow.acts = ['atk', 'double', 'atk', 'glare', 'double']; }
      const extra = { kidCrow: Object.assign({ file: 'kid_crow', note: 'kinri_story.js CROW(禁裏の森のボス)+ NKD の補正' }, crow, img(crow, 'kid_crow')) };
      if (window.VX && VX.BOSS) extra.vice = Object.assign({ file: 'b_vice', note: 'nakama.js VX.BOSS(黒槍のヴァイス)' }, clone(VX.BOSS), img(VX.BOSS, 'b_vice'));
      const byRegion = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9].map(r => { const bb = bossDef(r); return { region: r, boss: bb.name, bossIndex: GD.BOSSES.indexOf(bb) }; });
      // 裏ダンジョン(王城の地下〈白の揺籃〉)
      const MON = {}, BOSS = {}, IMAGES = {};
      let ui = 0; for (const [n, d] of Object.entries(URA.MON)) { const file = 'u' + pad(ui++) + '_' + d.fam; MON[n] = Object.assign(clone(d), { stats: GD.monStats(d) }, img(d, file)); IMAGES[n] = MON[n].image; }
      for (const [k, d] of Object.entries(URA.BOSS)) { const file = 'ub_' + k; BOSS[k] = Object.assign(clone(d), { stats: GD.monStats(d) }, img(d, file)); IMAGES[d.name] = BOSS[k].image; }
      IMAGES[GD.RARE.name] = rare.image;
      const ura = {
        _note: 'nakama.js の URA(王城の地下〈白の揺籃〉)。POOL/LVUP はソースの定数。makeTroop の差し替え: kinds = shuffle(POOL[f]).slice(0, rint(1,2)); n = rint(f===0?1:2, f>=4?3:4); 各体 ml += LVUP[f]; 1/24 で最後の1体を GD.RARE に',
        FLOORS: clone(URA.FLOORS), MON, BOSS, POOL: SRC.URA_POOL, LVUP: SRC.URA_LVUP, RARE_CHANCE: 1 / 24,
        BOSS_FLOOR: { gaius: 2, c1: 5, c2: 5, c3: 5 }, IMAGES, ART: clone(Object.fromEntries(Object.keys(URA.MON).map(n => [n, ENEMY_ART.MAP[n] || null]))),
        troopRule: { kinds: 'shuffle(POOL[f]).slice(0, rint(1,2))', count: 'rint(f===0?1:2, f>=4?3:4)', ml: 'def.ml + LVUP[f]', rare: '1/24 で最後の1体を GD.RARE' }
      };
      return { files, index, monsters, rare, bosses, extra, byRegion, ura, eacts: clone(GD.EACTS), family: clone(GD.FAMILY) };
    }, SRC);
    const edir = path.join(OUT, 'enemies'); mkdirp(edir);
    const keep = new Set(Object.keys(r.files).map(f => path.basename(f)));
    let removed = 0; for (const f of fs.readdirSync(edir)) if (/\.png$/.test(f) && !keep.has(f)) { fs.unlinkSync(path.join(edir, f)); if (fs.existsSync(path.join(edir, f + '.meta'))) fs.unlinkSync(path.join(edir, f + '.meta')); removed++; }
    for (const [f, u] of Object.entries(r.files)) writeDataURL(f, u);
    writeJSON('enemies/index.json', r.index); // rnDeep で ボルカース名になる(旧名は TK でも表示されない)
    writeJSON('data/monsters.json', { note: 'GD.MONSTERS(最新 TK)。stats は GD.monStats()。image は Resources/TK からのパス(拡張子なし)', monsters: r.monsters, rare: r.rare, eacts: r.eacts, family: r.family });
    writeJSON('data/bosses.json', { bosses: r.bosses, byRegion: r.byRegion, extra: r.extra });
    writeJSON('data/ura.json', r.ura);
    say(`敵の絵 ${Object.keys(r.files).length} 枚(通常 ${r.monsters.length}・ボス ${r.bosses.length}・裏 ${Object.keys(r.ura.MON).length}+${Object.keys(r.ura.BOSS).length}・他 ${2 + Object.keys(r.extra).length})・古い絵 ${removed} 枚削除・ura.json・enemies/index.json`);
    const proc = r.monsters.concat(r.bosses).filter(m => m.procedural).map(m => m.name); if (proc.length) say('手続き描画: ' + proc.join(','));
  }

  // ================= 歩行シート =================
  if (want('walk')) {
    const r = await p.evaluate(async (SRC) => {
      const files = {}, idx = { _note: '96px 3列×4段(下・左・右・上)。drawSize = 描く大きさ(px、タイル48)、shadowW = 影の楕円の半径。足もとは タイル下端から 2px 上(py+46)', boss: {}, ura: {}, enemy: {} };
      const url = im => { const c = document.createElement('canvas'); c.width = im.naturalWidth || im.width; c.height = im.naturalHeight || im.height; c.getContext('2d').drawImage(im, 0, 0); return c.toDataURL('image/png'); };
      for (const [k, im] of Object.entries(EN2_WALK.WIMG)) { files[k] = url(im); idx.boss[k] = { file: 'walk/' + k, cell: 96, drawSize: SRC.EN2_SZ[k] || 100, shadowW: SRC.EN2_SH[k] || 20 }; }
      idx.byDungeon = clone(EN2_WALK.BW);
      for (const [k, im] of Object.entries(URA.UIMG)) { if (!/^W_/.test(k)) continue; const s = k.slice(2); files[k] = url(im); idx.ura[k] = { file: 'walk/' + k, cell: 96, drawSize: SRC.URA_WSZ[s] || 116, shadowW: SRC.URA_WSH[s] || 22, aura: /^k\d$/.test(s) }; }
      // 描きおろしの魔物の歩行(img/enemy/walk_*.png、64px 3列×4段)
      const names = ['01_Goblin', '02_Slime', '03_Skeleton', '04_Werewolf', '05_Demon', '06_DarkCrow', '07b_BlackKnight', '07d_BlackKnight_Unmasked', '08_Vampire', '09_Medusa', '10_DarkElf', '11_Minotaur', '12_Necromancer', '13_Dullahan', '14_Harpy', '15_Arachne', '16_Chimera', '17_Wyvern'];
      for (const n of names) enemyWalk(n);
      for (let k = 0; k < 50 && names.some(n => !enemyWalk(n)); k++) await new Promise(r => setTimeout(r, 100));
      for (const n of names) { const im = enemyWalk(n); if (!im) continue; files['en_' + n] = url(im); idx.enemy['en_' + n] = { file: 'walk/en_' + n, cell: 64 }; }
      return { files, idx };
      function clone(v) { return JSON.parse(JSON.stringify(v)); }
    }, SRC);
    const dir = path.join(OUT, 'walk'); mkdirp(dir);
    for (const [k, u] of Object.entries(r.files)) writeDataURL(`walk/${k}.png`, u);
    writeJSON('walk/index.json', r.idx);
    say(`walk: ${Object.keys(r.files).length} 枚(ボス ${Object.keys(r.idx.boss).length}・裏 ${Object.keys(r.idx.ura).length}・魔物 ${Object.keys(r.idx.enemy).length})`);
  }

  // ================= 戦闘背景(jpg)・仲間の歩行シート =================
  if (want('bb')) {
    const r = await p.evaluate(() => {
      const files = {}, list = {}; const keepCUR = CUR, keepFlags = Object.assign({}, S.flags);
      const jpg = c => c.toDataURL('image/jpeg', 0.85);
      BT.en = []; BT.finalPhase = false;
      for (let rr = 0; rr <= 9; rr++) for (const dun of [false, true]) {
        CUR = dun ? { kind: 'dungeon', r: rr, f: 0, id: 'D' + rr + '_0' } : { kind: 'field', r: rr, id: 'F' + rr };
        const name = (dun ? 'dungeon_' : 'field_') + rr; files[name] = jpg(battleBack(rr, dun));
        list[name] = { region: rr, inDungeon: dun, nbbKey: nbbKey(rr, dun) };
      }
      // 蝕まれた世界(fall 〜 clear の間のフィールド、r<=6 は 荒野)
      S.flags.fall = true; S.flags.clear = false;
      for (let rr = 0; rr <= 6; rr++) { CUR = { kind: 'field', r: rr, id: 'F' + rr }; const name = 'field_' + rr + '_fall'; files[name] = jpg(battleBack(rr, false)); list[name] = { region: rr, inDungeon: false, fall: true, nbbKey: nbbKey(rr, false) }; }
      S.flags = keepFlags;
      // 1枚絵(NBB)と その加工(白亜 hallP/forestP/throneP・変身後 throneF)
      for (const k of Object.keys(NBB)) { const c = EXP.nc(SW, SH); c.getContext('2d').drawImage(NBB[k], 0, 0, SW, SH); files['nbb_' + k] = jpg(c); list['nbb_' + k] = { nbbKey: k }; }
      for (const k of ['hallP', 'forestP', 'throneP']) { CUR = { kind: 'dungeon', ura: true, uraBg: k, r: 8, f: 0 }; files['nbb_' + k] = jpg(mvBattleBack(8, true)); list['nbb_' + k] = { nbbKey: k, pale: true }; }
      CUR = { kind: 'dungeon', r: 8, f: 0 }; BT.finalPhase = true; files['nbb_throneF'] = jpg(mvBattleBack(8, true)); list['nbb_throneF'] = { nbbKey: 'throneF', dark: true }; BT.finalPhase = false;
      CUR = keepCUR;
      const sheets = {};
      for (const id of Object.keys(GD.CLASSES)) { const s = EXP.partySheet(id); if (s) sheets['party_' + id] = { url: s.canvas.toDataURL('image/png'), fw: s.fw, fh: s.fh }; }
      return { files, list, size: [SW, SH], rule: nbbKey.toString(), sheets };
    });
    const dir = path.join(OUT, 'battlebacks'); mkdirp(dir);
    let rm = 0; for (const f of fs.readdirSync(dir)) if (/\.png(\.meta)?$/.test(f)) { fs.unlinkSync(path.join(dir, f)); rm++; }
    let bytes = 0; for (const [k, u] of Object.entries(r.files)) bytes += fs.statSync(writeDataURL(`battlebacks/${k}.jpg`, u)).size;
    writeJSON('battlebacks/index.json', { size: r.size, list: r.list, rule: r.rule, note: 'jpg(q85)。Resources.Load("TK/battlebacks/<名前>")' });
    const ciPath = path.join(OUT, 'chars/index.json');
    const ci = fs.existsSync(ciPath) ? JSON.parse(fs.readFileSync(ciPath, 'utf8')) : { note: '', chars: {} };
    for (const [key, s] of Object.entries(r.sheets)) { writeDataURL(`chars/${key}.png`, s.url); ci.chars[key] = Object.assign(ci.chars[key] || { usedIn: [] }, { file: `chars/${key}`, fw: s.fw, fh: s.fh, cols: 3, rows: 4, src: { type: 'char', id: key.slice(6) } }); }
    writeJSON('chars/index.json', ci);
    say(`battlebacks: jpg ${Object.keys(r.files).length} 枚 ${(bytes / 1048576).toFixed(1)}MB(png ${rm} 個削除)・仲間の歩行 ${Object.keys(r.sheets).length}`);
  }
  // ================= 学院・宿の背景(pic)と 校章(deco) =================
  if (want('pic')) {
    // TK の showPic / #ov.acad は pic/<名前>.jpg を読むが、8791 の TK(dr_tk)には pic/ が無い。同じ絵の入った TK の配布物から取る
    const PIC_DIRS = [path.join(__dirname, 'art/TK/pic'), path.resolve(__dirname, '../../../work/dr_tk/pic'), process.env.TK_PIC_DIR || ''].concat(
      (() => { try { const base = '/tmp/claude-0/s/961023552967/scratchpad/claude-0/a/00000000-0000-0000-0000-000000000000/scratchpad/artifact-files'; return fs.readdirSync(base).map(d => path.join(base, d, 'pic')); } catch (e) { return []; } })());
    const got = [];
    for (const n of ['bg33', 'bg6']) {
      const src = PIC_DIRS.map(d => d && path.join(d, n + '.jpg')).find(f => f && fs.existsSync(f));
      if (!src) { console.log('pic が見つからない:', n); continue; }
      const dst = path.join(OUT, 'pic', n + '.jpg'); mkdirp(path.dirname(dst)); fs.copyFileSync(src, dst); got.push(n + '(' + src + ')');
    }
    const crest = await p.evaluate(async () => { for (let k = 0; k < 50 && !DECO.ready(); k++) await new Promise(r => setTimeout(r, 100)); const c = DECO.get('crest'); return c ? { url: c.toDataURL('image/png'), w: c.width, h: c.height } : null; });
    if (crest) writeDataURL('deco/crest.png', crest.url);
    say(`pic: ${got.join(', ')}・deco/crest ${crest ? crest.w + 'x' + crest.h : 'なし'}`);
  }
  console.log('page errors:', errs.length ? errs.slice(0, 10).join('\n') : 'none');
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
