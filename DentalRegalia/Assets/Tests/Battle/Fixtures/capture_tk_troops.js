// TK を 実際に 動かして 群れの 作り方(makeTroop と その 上書き)の 期待値を 取る → tk_troops.json
//  ふつう(battle.js 62)・序章の森(kinri_story.js 511)・裏ダンジョン(nakama.js 3182)と ボス(main.js 77/298)
// 実行: export NODE_PATH=$(npm root -g); node Assets/Tests/Battle/Fixtures/capture_tk_troops.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(process.env.LIB || path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
const { chromium } = require('playwright'); const fs = require('fs');
const OUT = path0.join(__dirname, 'tk_troops.json');

(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.evaluate(() => MV.ready);
  const out = await p.evaluate(() => {
    const R0 = Math.random, se0 = window.se, CUR0 = CUR;
    window.se = function () { };
    const res = { region: [], kid: [], ura: [], boss: [], extra: [] };
    const take = (list) => list.map(e => ({ name: e.def.name, hp: e.hp, atk: e.atk, exp: e.exp, gold: e.gold, ml: e.ml }));
    try {
      for (const diff of ['normal', 'ronin', 'easy', 'patient']) {
        S.diff = diff;
        // ふつう:平均Lv(控え込み)を 変えて
        for (const lv of [1, 2, 5, 12, 30]) {
          S.party = ['hero']; S.mem = { hero: mkMember('hero', lv) };
          for (let r = 0; r <= 9; r++) for (const seed of [1, 7, 42, 99, 1234, 777]) {
            Math.random = srand(seed + r * 1000 + lv);
            CUR = { id: 'F' + r, r, kind: 'field' };
            res.region.push({ diff, lv, r, seed: seed + r * 1000 + lv, troop: take(makeTroop(r)) });
          }
        }
        // 序章の森
        S.flags.kid = true;
        for (const id of ['K1', 'K2', 'K3', 'K0', 'X']) for (const seed of [3, 11, 25, 60]) {
          Math.random = srand(seed); CUR = { id, r: 0, kind: 'dungeon', kin: id !== 'X' };
          res.kid.push({ diff, id, seed, troop: take(makeTroop(0)) });
        }
        S.flags.kid = false;
        // 裏ダンジョン
        for (let f = 0; f < 6; f++) for (const seed of [5, 17, 31, 88, 123, 4321]) {
          Math.random = srand(seed + f); CUR = { id: 'U' + f, r: 0, kind: 'dungeon', ura: true, uraF: f };
          res.ura.push({ diff, f, seed: seed + f, troop: take(makeTroop(0)) });
        }
        // ボス
        CUR = CUR0;
        for (let n = 0; n < GD.BOSSES.length; n++) {
          const r = n >= 10 ? 9 : n >= 8 ? 8 : n;
          res.boss.push({ diff, n, troop: take([mkEnemy(GD.BOSSES[n], r)]) });
        }
        CUR = { id: 'U4', r: 0, kind: 'dungeon', ura: true, uraF: 4 };   // 裏(KIN.keep)
        for (const k of ['gaius', 'c1', 'c2', 'c3']) res.boss.push({ diff, ura: k, troop: take([mkEnemy(URA.BOSS[k], 0)]) });
        // 物語の ボス:ヴァイス(nakama.js 538 mkEnemy(VX.BOSS, 7))・ヤミガラス(kinri_story.js 720 mkEnemy(CROW, 0))
        CUR = CUR0;
        res.extra.push({ diff, id: 'vice', troop: take([mkEnemy(VX.BOSS, 7)]) });
        CUR = { id: 'K3', r: 0 }; S.flags.kid = true;   // 幼いころ(KIN.keep)
        res.extra.push({ diff, id: 'kid:crow', troop: take([mkEnemy(KINRI.CROW, 0)]) });
        // 序章の 台本の 戦闘(nakama.js 248-253 adapter.battle)
        for (const k of ['grin', 'iwao', 'lux']) res.extra.push({ diff, id: 'kid:' + k, troop: take([mkEnemy(NKD.KID_FOES[k], 0)]) });
        res.extra.push({ diff, id: 'kid:rot', troop: take([mkEnemy(NKD.KID_FOES.rot, 0), mkEnemy(NKD.KID_FOES.rot, 0)]) });
        CUR = CUR0; S.flags.kid = false;
        // 闇に 堕ちた 仲間(nakama.js 250 adapter.battle('dark:'+id):mkEnemy(darkDef(id), ctx.r)。r = MON[id].reg)
        for (const id of NKD.ORDER) if (NKD.MON[id] && NKD.MON[id].dark) res.extra.push({ diff, id: 'nk:' + id, r: NKD.MON[id].reg, troop: take([mkEnemy(NKD.darkDef(id), NKD.MON[id].reg)]) });
        CUR = { id: 'K3', r: 0 }; S.flags.kid = true;
        for (const seed of [2, 9, 33, 71]) {
          Math.random = srand(seed); const pool = GD.MONSTERS.filter(m => m.reg === 0 && m.ml >= 1 && m.ml <= 2);
          res.extra.push({ diff, id: 'kid:puruFoes', seed, troop: take([mkEnemy(pick(pool), 0), mkEnemy(pick(pool), 0)]) });
        }
        CUR = CUR0; S.flags.kid = false;
      }
    } finally { Math.random = R0; window.se = se0; CUR = CUR0; S.diff = 'normal'; }
    return res;
  });
  fs.writeFileSync(OUT, JSON.stringify(out));
  console.log('region', out.region.length, 'kid', out.kid.length, 'ura', out.ura.length, 'boss', out.boss.length, 'extra', out.extra.length, 'errs', errs.length);
  if (errs.length) console.log(errs.slice(0, 5).join('\n'));
  await b.close();
})();
