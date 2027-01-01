// 叡智の問いの 問題(オリジナル data/qb.js + 国試過去問 kako/k110〜k119.js)を、TK の 読む 順の まま 1 つに まとめる。
//   node quiz_bank.js <ツクール版のフォルダ>
//   → Assets/Scripts/Battle/Resources/BattleQuiz/quiz.txt … 欄は \x1f、問題は \x1e で 区切る: id s t q e r a(「0,2」) c…
//   → Assets/Tests/Battle/Fixtures/tk_quiz.txt       … 照合用。TK の 中身から 直に 取った 指紋(id と 64bit FNV-1a)
const fs = require('fs'), path = require('path'), vm = require('vm');
const D = process.argv[2], A = path.join(__dirname, '../../DentalRegalia/Assets');
if (!D) throw new Error('ツクール版の フォルダを 渡す');
const c = vm.createContext({}); c.window = c;
const run = s => vm.runInContext(s, c);
run(fs.readFileSync(path.join(D, 'data/qb.js'), 'utf8'));
// kakoAdd は TK の js/state.js の 物を そのまま 使う
run('var KAKO_LIST=[];' + fs.readFileSync(path.join(D, 'js/state.js'), 'utf8').match(/function kakoAdd[\s\S]*?\n}\n/)[0]);
for (const m of fs.readFileSync(path.join(D, 'index.html'), 'utf8').matchAll(/src="(kako\/k\d+\.js)"/g)) run(fs.readFileSync(path.join(D, m[1]), 'utf8'));
const QB = JSON.parse(run('JSON.stringify(QB)')), F = '\x1f', R = '\x1e';
for (const q of QB) {
  const k = Object.keys(q).sort().join(); if (k !== 'a,c,e,id,q,r,s,t' && k !== 'a,c,e,id,q,s,t') throw new Error(q.id + ' 知らない 欄 ' + k);
  if (/[\x1e\x1f]/.test([q.id, q.s, q.t, q.q, q.e, q.r, ...q.c].join(''))) throw new Error(q.id + ' 区切りの 字');
}
fs.writeFileSync(path.join(A, 'Scripts/Battle/Resources/BattleQuiz/quiz.txt'), QB.map(q => [q.id, q.s, q.t, q.q, q.e || '', q.r || '', q.a.join(), ...q.c].join(F)).join(R));
const fnv = s => { let h = 0xcbf29ce484222325n; for (const b of Buffer.from(s)) h = BigInt.asUintN(64, (h ^ BigInt(b)) * 0x100000001b3n); return h.toString(16).padStart(16, '0'); };
fs.writeFileSync(path.join(A, 'Tests/Battle/Fixtures/tk_quiz.txt'), QB.map(q => q.id + ' ' + fnv(`id=${q.id}\ns=${q.s}\nt=${q.t}\nq=${q.q}\ne=${q.e || ''}\nr=${q.r || ''}\na=${q.a}\n` + q.c.map((x, i) => `c${i}=${x}\n`).join(''))).join('\n') + '\n');
console.log(QB.length + ' 問(過去問 ' + QB.filter(q => /^K\d+-/.test(q.id)).length + ')');
