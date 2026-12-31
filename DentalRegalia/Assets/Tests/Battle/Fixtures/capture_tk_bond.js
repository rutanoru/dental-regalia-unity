// TK を 動かして 序章の 相手(nk_data.js NKD.KID_FOES → kid_foes.json)と 絆(nk_data.js NKD.BOND)・交流(nakama.js KZ.CH)の うち 戦闘に 要る 分(技の 表)を 書き出す
//  → Assets/Scripts/Battle/Resources/BattleData/bond_skills.json
// 実行: export NODE_PATH=$(npm root -g); node Assets/Tests/Battle/Fixtures/capture_tk_bond.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(process.env.LIB || path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
const { chromium } = require('playwright'); const fs = require('fs');
const OUT = path0.resolve(__dirname, '../../../Scripts/Battle/Resources/BattleData/bond_skills.json');
(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.evaluate(() => MV.ready);
  const out = await p.evaluate(() => {
    const N = window.NKD, K = window.KZ, o = { note: 'TK nk_data.js NKD.BOND(絆:段ごとの rew.sk / rew.hsk)と nakama.js KZ.CH(交流:段ごとの rw.sk)。capture_tk_bond.js で 機械的に 取った', BOND_MAX: N.BOND_MAX, BOND_SPELLS: Object.keys(N.BOND_SPELLS || {}), bond: {}, kz: {} };
    for (const id in N.BOND) o.bond[id] = N.BOND[id].map(s => ({ sk: (s.rew && s.rew.sk) || null, hsk: (s.rew && s.rew.hsk) || null }));
    for (const id in K.CH) o.kz[id] = { npc: !!K.CH[id].npc, st: (K.CH[id].st || []).map(s => (s.rew && s.rew.sk) || null) };
    o.kidFoes = JSON.parse(JSON.stringify(N.KID_FOES));
    o.kidQuiz = JSON.parse(JSON.stringify(KINRI.KQ));
    o.dark = {}; for (const id of N.ORDER) if (N.MON[id] && N.MON[id].dark) o.dark[id] = N.darkDef(id);
    o.order = ['puru', 'yata', 'grin', 'pokkle', 'iwao', 'kohaku', 'ciel', 'lux'];   // nk_data.js 43 ORDER(関数の 中の 定数なので 写し)
    return o;
  });
  const kf = out.kidFoes; delete out.kidFoes;
  fs.writeFileSync(path0.join(__dirname, 'tk_kidquiz.json'), JSON.stringify(out.kidQuiz, null, 1)); delete out.kidQuiz; const dk = out.dark; delete out.dark;
  fs.writeFileSync(path0.join(path0.dirname(OUT), 'kid_foes.json'), JSON.stringify({ note: 'TK nk_data.js NKD.KID_FOES(序章で 戦う 相手)と NKD.darkDef(id)(闇に 堕ちた 仲間)。capture_tk_bond.js で 機械的に 取った', KID_FOES: kf, DARK: dk }, null, 1));
  fs.writeFileSync(OUT, JSON.stringify(out, null, 1));
  console.log('bond', Object.keys(out.bond).length, 'kz', Object.keys(out.kz).length, 'max', out.BOND_MAX, 'spells', out.BOND_SPELLS.join(','), 'errs', errs.length);
  await b.close();
})();
