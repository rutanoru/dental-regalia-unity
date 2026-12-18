// TK(ツクール版)を Playwright で起動し、新規ゲーム開始後のマップ画面のページを返す共通処理
'use strict';
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const TK_URL = 'http://127.0.0.1:8791/index.html';
const OUT = path.resolve(__dirname, '../../DentalRegalia/Assets/Resources/TK');
async function boot(b, errs) {
  const p = await b.newPage({ viewport: { width: 1000, height: 760 } });
  p.on('pageerror', e => errs.push(e.stack));
  p.on('console', m => { if ((m.type() === 'error' || m.type() === 'warning') && !/404|Failed to load|読めず/.test(m.text())) errs.push(m.type() + ': ' + m.text()); });
  await p.goto(TK_URL);
  await p.waitForFunction(() => typeof KIN === 'object' && SCENE === 'title', null, { timeout: 60000 });
  await p.evaluate(() => MV.ready);
  await p.waitForTimeout(800); await p.keyboard.press('Shift');
  await p.waitForFunction(() => document.querySelector('.tcmd'), null, { timeout: 20000 }); await p.waitForTimeout(300);
  await p.evaluate(() => { rmAllWins(); BUSY = 0; newGame('ミオ'); S.flags.prologue = true; S.flags.kinri = true; SCENE = 'map'; IN.stack.length = 0; IN.stack.push(MAPH); });
  return p;
}
function mkdirp(d) { fs.mkdirSync(d, { recursive: true }); }
function writeJSON(rel, obj) { const f = path.join(OUT, rel); mkdirp(path.dirname(f)); fs.writeFileSync(f, JSON.stringify(obj, null, 1)); return f; }
function writeDataURL(rel, url) { const f = path.join(OUT, rel); mkdirp(path.dirname(f)); fs.writeFileSync(f, Buffer.from(url.split(',')[1], 'base64')); return f; }
async function launch() { const b = await chromium.launch(); const errs = []; const p = await boot(b, errs); return { b, p, errs }; }
module.exports = { boot, launch, OUT, writeJSON, writeDataURL, mkdirp };
