// TK が 実際に 描く 敵の 絵の うち、書き出しに 無い もの(手続きで 作られる 絵)を TK を 動かして PNG に する
//  門送りの祖 ガイウス:nakama.js 2650 ensureArt で en_13_Dullahan を GRAD.ghost(keep 0.3・左右反転)で 塗りかえた 絵
//  → Assets/Scripts/Battle/Resources/BattleArt/ub_gaius.png
// 実行: export NODE_PATH=$(npm root -g); node Assets/Tests/Battle/Fixtures/capture_tk_art.js(TK を 127.0.0.1:8791 で 配信中に)
const path0 = require('path');
const { boot } = require(path0.resolve(__dirname, '../../../../../Tools/export/lib.js'));
const { chromium } = require('playwright'); const fs = require('fs');
const OUT = path0.resolve(__dirname, '../../../Scripts/Battle/Resources/BattleArt');
(async () => {
  const b = await chromium.launch(); const errs = [];
  const p = await boot(b, errs);
  await p.evaluate(() => MV.ready);
  const r = await p.evaluate(() => {
    const I = MV.img;
    // TK の enemyImage が 使う 絵が もう あれば それ(ensureArt 済み)、無ければ nakama.js 2629-2646 と 同じ 式で 作る
    let c = I.en_U_gaius;
    if (!c) {
      const src = I.en_13_Dullahan, stops = [[0, [10, 16, 34]], [0.3, [60, 80, 120]], [0.6, [170, 200, 230]], [1, [250, 252, 255]]], keep = 0.3;
      c = document.createElement('canvas'); c.width = src.width; c.height = src.height; const g = c.getContext('2d');
      g.translate(c.width, 0); g.scale(-1, 1); g.drawImage(src, 0, 0);
      const d = g.getImageData(0, 0, c.width, c.height), px = d.data;
      for (let i = 0; i < px.length; i += 4) {
        if (!px[i + 3]) continue;
        const L = (0.299 * px[i] + 0.587 * px[i + 1] + 0.114 * px[i + 2]) / 255;
        let j = 0; while (j < stops.length - 2 && L > stops[j + 1][0]) j++;
        const [a0, c0] = stops[j], [a1, c1] = stops[j + 1], t = Math.max(0, Math.min(1, (L - a0) / (a1 - a0 || 1)));
        for (let k = 0; k < 3; k++) px[i + k] = Math.round((c0[k] + (c1[k] - c0[k]) * t) * (1 - keep) + px[i + k] * keep);
      }
      g.setTransform(1, 0, 0, 1, 0, 0); g.putImageData(d, 0, 0);
    }
    const cv = c instanceof HTMLCanvasElement ? c : (() => { const x = document.createElement('canvas'); x.width = c.width; x.height = c.height; x.getContext('2d').drawImage(c, 0, 0); return x; })();
    return { gaius: cv.toDataURL('image/png'), w: cv.width, h: cv.height, had: !!I.en_U_gaius };
  });
  fs.writeFileSync(path0.join(OUT, 'ub_gaius.png'), Buffer.from(r.gaius.split(',')[1], 'base64'));
  // 序章の 相手(nk_data.js KID_FOES):TK の enemyImage が 返す 絵そのもの(grin/iwao/lux は nakama.js 140-165 foeCanvas、
  //  蝕の しずくは mvassets.js 88 の 種族の 絵 FAM_IMG.jelly を 色相 pal*47°)
  const kid = await p.evaluate(() => {
    const o = {};
    for (const k in NKD.KID_FOES) {
      const c = enemyImage(NKD.KID_FOES[k]); if (!c) continue;
      const x = document.createElement('canvas'); x.width = c.width; x.height = c.height; x.getContext('2d').drawImage(c, 0, 0);
      o[k] = x.toDataURL('image/png');
    }
    return o;
  });
  for (const k in kid) fs.writeFileSync(path0.join(OUT, 'kid_' + k + '.png'), Buffer.from(kid[k].split(',')[1], 'base64'));
  console.log('kid', Object.keys(kid).join(','));
  console.log('gaius', r.w, r.h, 'TKに既にあった:', r.had, 'errs', errs.length);
  await b.close();
})();
