// TK を 動かして 絆(nk_data.js NKD.BOND)・交流(nakama.js KZ.CH)の うち 戦闘に 要る 分(技の 表)を 書き出す
//  → Assets/Scripts/Battle/Resources/BattleData/bond_skills.json
// 実行: export NODE_PATH=$(npm root -g); node Assets/Tests/Battle/Fixtures/capture_tk_bond.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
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
    o.order = ['puru', 'yata', 'grin', 'pokkle', 'iwao', 'kohaku', 'ciel', 'lux'];   // nk_data.js 43 ORDER(関数の 中の 定数なので 写し)
    return o;
  });
  fs.writeFileSync(OUT, JSON.stringify(out, null, 1));
  console.log('bond', Object.keys(out.bond).length, 'kz', Object.keys(out.kz).length, 'max', out.BOND_MAX, 'spells', out.BOND_SPELLS.join(','), 'errs', errs.length);
  await b.close();
})();
