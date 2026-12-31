// TK(ツクール版)を Playwright で起動し、新規ゲーム開始後のマップ画面のページを返す共通処理
'use strict';
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const TK_URL = process.env.TK_URL || 'http://127.0.0.1:8791/index.html';
const OUT = path.resolve(__dirname, '../../DentalRegalia/Assets/Resources/TK');
async function boot(b, errs) {
  const p = await b.newPage({ viewport: { width: 1000, height: 760 } });
  p.on('pageerror', e => errs.push(e.stack));
  p.on('console', m => { if ((m.type() === 'error' || m.type() === 'warning') && !/404|Failed to load|読めず/.test(m.text())) errs.push(m.type() + ': ' + m.text()); });
  // 物語だけの部屋(I0_s2q・I0_s2m・I0_s2c)は、場面を流した時に作られる。作る関数を外へ出しておき、下で先に作る(配信中のファイルは変えない)
  await p.route('**/js/nakama.js*', async (rt) => {
    const r = await rt.fetch(); let t = await r.text(); const a = 'Object.assign(window.STORY2, { clinic, FUDA })', c = "BEAT('学院の 門まで 降りると、', silent);";
    if (!t.includes(a) || !t.includes(c)) errs.push('物語の部屋: nakama.js の 目印が 見つからない');
    t = t.replace(a, 'Object.assign(window.STORY2, { clinic, FUDA, clinicRoom })').replace(c, c + ' window.__miraRoom = miraRoom;');
    await rt.fulfill({ response: r, body: t });
  });
  await p.goto(TK_URL);
  await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 });
  await p.evaluate(() => MV.ready);
  await p.waitForTimeout(800); await p.keyboard.press('Shift');
  await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 }); await p.waitForTimeout(300);
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('ミオ'); S.flags.prologue = true; S.flags.kinri = true; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); });
  await p.evaluate(() => { STORY2.recallRoom(); STORY2.clinicRoom(); __miraRoom(); });
  return p;
}
function mkdirp(d) { fs.mkdirSync(d, { recursive: true }); }
// TK は 表示の時に「ボーンドラゴン」を「ボルカース」に 置きかえる(nakama.js の改名)。書き出す文にも同じ置きかえをする
const RN_OLD = 'ボーンドラゴン', RN_NEW = 'ボルカース';
function rn(s) { return typeof s === 'string' && s.indexOf(RN_OLD) >= 0 ? s.split(RN_OLD).join(RN_NEW) : s; }
function rnDeep(v) {
  if (typeof v === 'string') return rn(v);
  if (Array.isArray(v)) return v.map(rnDeep);
  if (v && typeof v === 'object') { const o = {}; for (const k of Object.keys(v)) { const nk = rn(k); if (nk !== k && Object.prototype.hasOwnProperty.call(v, nk)) continue; o[nk] = rnDeep(v[k]); } return o; }
  return v;
}
function writeJSON(rel, obj) { obj = rnDeep(obj); const f = path.join(OUT, rel); mkdirp(path.dirname(f)); fs.writeFileSync(f, JSON.stringify(obj, null, 1)); return f; }
function writeDataURL(rel, url) { const f = path.join(OUT, rel); mkdirp(path.dirname(f)); fs.writeFileSync(f, Buffer.from(url.split(',')[1], 'base64')); return f; }
async function launch() { const b = await chromium.launch(); const errs = []; const p = await boot(b, errs); return { b, p, errs }; }
// TK のソースから、閉じた関数の中の定数(const NAME = {...} / [...])を取り出す
function literal(src, name, after, env) {
  let i = after ? src.indexOf(after) : 0; if (i < 0) throw new Error('anchor not found: ' + after);
  const re = new RegExp('const\\s+' + name + '\\s*=\\s*'); re.lastIndex = 0;
  const m = re.exec(src.slice(i)); if (!m) throw new Error('const not found: ' + name);
  let p = i + m.index + m[0].length;
  if (src.startsWith('new Set(', p)) p += 8; // 中の配列を返す
  const open = src[p];
  const close = open === '{' ? '}' : open === '[' ? ']' : null; if (!close) throw new Error('not literal: ' + name);
  let d = 0, s = p, str = null;
  for (; p < src.length; p++) {
    const c = src[p];
    if (str) { if (c === '\\') p++; else if (c === str) str = null; continue; }
    if (c === '"' || c === "'" || c === '`') { str = c; continue; }
    if (c === open) d++; else if (c === close) { d--; if (d === 0) break; }
  }
  env = env || {};
  return Function(...Object.keys(env), '"use strict";return (' + src.slice(s, p + 1) + ')')(...Object.values(env));
}
module.exports = { literal, rn, rnDeep, boot, launch, OUT, writeJSON, writeDataURL, mkdirp };
