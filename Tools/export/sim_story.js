// ページ内(TK)で実行:ふつうに遊んだときの物語の進み方を、TK の関数そのものを呼んで再現する。
// 各 S.step の「その段階で遊んでいる時の状態 S」を REC.SC.snaps[step] に取り、
// 途中の場面(台詞・語り・選択肢など)を REC.SC.scenes に記録する。inject_story.js の後に読み込む。
(function () {
  'use strict';
  const R = window.XREC;
  const bossFloor = (r) => { for (let f = dunFloors(r) - 1; f >= 0; f--) { const m = getMap('D' + r + '_' + f); if (m && m.bossAt) return m; } return null; };
  function freeMaps() { for (const k in MAPS) { const m = MAPS[k]; if (m && m !== CUR) { m.canvas = null; m.canvasU = null; m.animDraw = null; m.ambient = null; delete m._dec; } } }
  async function go(id, x, y, dir) { freeMaps(); console.log('SIM go '+id+' step='+S.step+' mem='+(performance.memory?Math.round(performance.memory.usedJSHeapSize/1e6):0)); await R.scene('enter_' + id + '_s' + S.step, () => transfer(id, x, y, dir || 'down')); }
  async function goField(r) { const f = getMap('F' + r); await go(f.id, f.entry ? f.entry.x : 1, f.entry ? f.entry.y : 10, 'right'); }
  async function goTown(r) { const [ex, ey] = townEntry(r); await go('T' + r, ex, ey, 'up'); }
  async function goBoss(r) {
    const d0 = getMap('D' + r + '_0'); await go(d0.id, d0.up.x, d0.up.y, 'down');
    const m = bossFloor(r); if (m.id !== d0.id) await go(m.id, m.bossAt.x, m.bossAt.y + 1, 'up');
    PL.x = m.bossAt.x; PL.y = m.bossAt.y + 1; PL.dir = 'up';
  }
  const steps = [];
  async function run() {
    const log = R.SC.log;
    // 新しく始める(名前は {H} のまま残るように)
    rmAllWins(); BUSY = 0; newGame('{H}'); SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH);
    // 幼いころの序章(禁裏の森)→ 森の入口まで
    await R.scene('prologue_kid', () => prologue());
    R.snap('kid'); log.push('kid at ' + (CUR && CUR.id));
    // 森の奥の碑・ヤミガラス(K0)→ 本編の序章(朝)
    { const m = getMap('K0'); setMap('K0', m.bossAt.x, m.bossAt.y + 1, 'up'); await R.scene('kid_crow', () => KINRI.crowEvent()); }
    log.push('after kid: step=' + S.step + ' map=' + (CUR && CUR.id) + ' prologue=' + S.flags.prologue);
    if (!S.flags.prologue) await R.scene('prologue', () => prologue());
    // 段階 0: 平原でマーシャ → はじまりの洞窟
    await goField(0); // マーシャ救出(onMapEnter)
    R.snap(0);
    const doBoss = async (r) => { console.log('SIM boss '+r); await goBoss(r); await R.scene('boss' + r, () => bossEvent(r)); };
    await doBoss(0);                                   // → 1(王都の地下牢 → 平原)
    for (let q = 1; q <= 17; q++) {
      if (S.step !== q) { log.push('step mismatch: want ' + q + ' got ' + S.step); if (S.step > q) continue; }
      R.snap(q);
      const before = S.step;
      if (q === 1 || q === 3 || q === 5 || q === 7 || q === 9) { const r = (q + 1) / 2; await goField(r); await goTown(r); }
      else if (q === 2 || q === 4 || q === 6 || q === 8 || q === 10) { const r = q / 2; await goField(r); await doBoss(r); }
      else if (q === 11) { await goField(0); await goTown(0); }
      else if (q === 12) { await goField(6); await goTown(6); }
      else if (q === 13) { await goField(6); await doBoss(6); }
      else if (q === 14) { await goField(7); await goTown(7); }
      else if (q === 15) { await goField(7); await doBoss(7); }
      else if (q === 16) { await goField(3); await goTown(3); }
      else if (q === 17) {
        await goField(3); await goTown(3); await goField(7);
        await R.scene('castleGate', () => castleGate());
        const d0 = getMap('D8_0'); await go(d0.id, d0.up.x, d0.up.y, 'down');
        await doBoss(8);
      }
      log.push('q' + q + ': ' + before + ' -> ' + S.step);
    }
    R.snap(18);
    // クリア後(叡智の塔の虚無の王)
    { const keep = R.clone(S); await doBoss(9); R.snap('afterTower'); S = keep; }
    return log;
  }
  // 選択肢の「いいえ」側(同じ問いが3回目なら「はい」)。場面を記録だけして状態は戻す
  async function alt(name, setup, fn) {
    const keep = R.clone(S), keepMap = CUR ? CUR.id : null;
    try { await setup(); } catch (e) { }
    const sc = await R.scene(name + '_alt', fn, { pick: (t, c, n) => n >= 3 ? 0 : c.length - 1 });
    S = keep; return sc;
  }
  window.SIM = { run, alt, bossFloor, go, goField, goTown, goBoss };
})();
