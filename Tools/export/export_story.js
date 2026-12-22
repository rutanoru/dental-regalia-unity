// 物語のデータ(story.json)の書き出し。
//   STORY(data/story.js の値に shinen.js・nakama.js・npc2.js などが手を入れた後の、実行時の最終の値)
//   + BOSS_PRE9(main.js)+ 幕間 INTER(shinen.js の定数)+ 物語を通しで遊んだときの場面の記録(sim_story.js)
// 文は TK の画面と同じ変換(fmt:改名・誤字の手直し。仲間の会話と目的は fixDir も)を通す。主人公の名前は {H} のまま。
// 使い方: NODE_PATH=$(npm root -g) node export_story.js
'use strict';
const path = require('path');
const http = require('http');
const { chromium } = require('playwright');
const { boot, writeJSON, literal } = require('./lib');
const get = u => new Promise((res, rej) => http.get(u, r => { let b = ''; r.setEncoding('utf8'); r.on('data', c => b += c); r.on('end', () => res(b)); }).on('error', rej));

async function simPage(b, policy) {
  const errs = []; const p = await boot(b, errs);
  for (const f of ['inject.js', 'inject_story.js', 'sim_story.js']) await p.addScriptTag({ path: path.join(__dirname, f) });
  // policy 'last' … 選択肢は いちばん後ろ(「いいえ」側。同じ問いの3回目からは最初の選択肢)
  if (policy === 'last') await p.evaluate(() => { window.XREC_PICK = (t, c, n) => n >= 3 ? 0 : c.length - 1; });
  const log = await p.evaluate(() => SIM.run());
  return { p, errs, log };
}

(async () => {
  const t0 = Date.now();
  const sh = await get('http://127.0.0.1:8791/js/shinen.js');
  const SONG1 = literal(sh.replace(/const SONG1 = ('[^']*');/, 'const SONG1 = [$1];'), 'SONG1', null)[0];
  const SONG2 = literal(sh.replace(/const SONG2 = ('[^']*');/, 'const SONG2 = [$1];'), 'SONG2', null)[0];
  const INTER_RAW = literal(sh, 'INTER', '//  4. 幕間', { SONG1, SONG2 });
  const INTER_BGM = literal(sh, 'INTER_BGM', '//  4. 幕間');
  const b = await chromium.launch();
  const [A, B] = await Promise.all([simPage(b, 'first'), simPage(b, 'last')]);
  const r = await A.p.evaluate(([INTER_RAW, INTER_BGM, SONG1, SONG2]) => {
    const clone = v => JSON.parse(JSON.stringify(v === undefined ? null : v));
    const disp = s => { try { const r = fmt(s); return typeof r === 'string' ? r : s; } catch (e) { return s; } };
    const deep = (v, f) => typeof v === 'string' ? f(v) : Array.isArray(v) ? v.map(x => deep(x, f)) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, deep(x, f)])) : v;
    const st = clone(STORY);
    const out = {
      STEPS: deep(st.STEPS, s => disp(fixDir(s))),          // main.js boot で goal に fixDir 済み(念のため もう一度)
      SYNOPSIS: deep(st.SYNOPSIS, s => disp(fixDir(s))),
      CROWN_NAMES: deep(st.CROWN_NAMES, disp),
      PARTY_TALK: deep(st.PARTY_TALK, s => disp(fixDir(s))),  // main.js partyTalk は fixDir してから 出す
      TOWNSFOLK: deep(st.TOWNSFOLK, disp),
      NOX_TOWN: deep(st.NOX_TOWN, disp),
      BOSS_PRE: deep(st.BOSS_PRE, disp),
      BOSS_PRE9: disp(BOSS_PRE9)
    };
    for (const k of Object.keys(st)) if (!(k in out)) out[k] = deep(st[k], disp);
    const TRIG = { verm: 'boss0 のあと(afterBoss0:王都の外れ → 内銘 → 幕間)', gate: 'boss2 のあと(段階 5 へ)', mira: 'boss3 のあと(段階 7 へ)', king: 'boss4 のあと(ノクスの告白 → 段階 9)', pray: 'boss6 のあと(段階 14 へ)' };
    out.INTER = Object.fromEntries(Object.entries(INTER_RAW).map(([k, seq]) => [k, { trigger: TRIG[k] || null, flag: 'il_' + k, bgm: INTER_BGM[k] || null, seq: seq.map(([t, s]) => ({ op: t === 'n' ? 'narrate' : 'say', text: disp(s) })) }]));
    out.SONG1 = disp(SONG1); out.SONG2 = disp(SONG2);
    return out;
  }, [INTER_RAW, INTER_BGM, SONG1, SONG2]);
  const SA = await A.p.evaluate(() => ({ scenes: XREC.SC.scenes, log: XREC.SC.log, steps: Object.keys(XREC.SC.snaps) }));
  const SB = await B.p.evaluate(() => ({ scenes: XREC.SC.scenes, log: XREC.SC.log }));
  // 選択肢の後ろ側を選んだときに 中身が変わる場面だけ 残す
  const sig = s => JSON.stringify(s.ops);
  const byName = {}; for (const s of SA.scenes) byName[s.name] = sig(s);
  const alt = SB.scenes.filter(s => s.ops.some(o => o.op === 'ask') && byName[s.name] !== sig(s));
  const story = Object.assign({
    _note: '物語のデータ。文は TK の画面と同じ変換(fmt。仲間の会話・目的・あらすじは fixDir も)を通した後のもの。{H} は主人公の名前。骨竜と魔王の改名(ボルカース・カリオストロ)は反映済み',
    _sources: {
      STEPS: 'data/story.js STORY.STEPS(main.js boot で goal に fixDir)',
      SYNOPSIS: 'data/story.js STORY.SYNOPSIS + shinen.js 「2. データの書きかえ」の Object.assign(D.SYN) + nakama.js の あらすじの手直し(4948〜)+ main.js boot の fixDir',
      CROWN_NAMES: 'data/story.js STORY.CROWN_NAMES',
      PARTY_TALK: 'data/story.js STORY.PARTY_TALK + shinen.js(D.PT)+ nakama.js(仲間の魔物 N.TALK・vice 473)+ npc2.js(masha 129)。main.js partyTalk で fixDir',
      TOWNSFOLK: 'data/story.js STORY.TOWNSFOLK + shinen.js(D.FOLK)+ nakama.js 4954 の手直し',
      NOX_TOWN: 'data/story.js STORY.NOX_TOWN', BOSS_PRE: 'data/story.js STORY.BOSS_PRE + shinen.js(D.PRE)+ nakama.js 486', BOSS_PRE9: 'main.js 293 const BOSS_PRE9',
      INTER: 'shinen.js 「4. 幕間」 const INTER / INTER_BGM(SONG1/SONG2 は shinen.js の定数)。再生は interlude(key):旗 il_<key> が無ければ 一度だけ',
      scenes: 'sim_story.js:TK の関数(prologue・KINRI.crowEvent・transfer の onMapEnter・bossEvent・castleGate ほか)を そのまま呼んで 通しで遊び、say/narrate/ask/getInfo/曲/絵/移動/戦闘などを 順に記録。選択肢は 最初の選択肢(同じ問いの くり返しは 次の選択肢)',
      scenesAlt: '同じ通しを 選択肢の いちばん後ろを選んで 流し、中身が変わった場面だけ'
    }
  }, r, { scenes: SA.scenes, scenesAlt: alt, simLog: SA.log, stepsReached: SA.steps });
  writeJSON('data/story.json', story);
  const ops = SA.scenes.reduce((n, s) => n + s.ops.length, 0);
  const errsc = SA.scenes.filter(s => s.error || s.timeout).map(s => s.name + ':' + (s.error || 'timeout').slice(0, 80));
  console.log(`story.json: STEPS ${r.STEPS.length}・SYNOPSIS ${Object.keys(r.SYNOPSIS).length}・PARTY_TALK ${Object.keys(r.PARTY_TALK).length}人・INTER ${Object.keys(r.INTER).length}・場面 ${SA.scenes.length}(ops ${ops})・別の選択 ${alt.length} 場面・段階 ${SA.steps.join(',')}・${((Date.now() - t0) / 1000).toFixed(1)}s`);
  if (errsc.length) console.log('場面のエラー:', errsc.join(' | '));
  console.log('page errors:', A.errs.concat(B.errs).slice(0, 8).join('\n') || 'none');
  await b.close();
})().catch(e => { console.error(e); process.exit(1); });
