// sidestory.js(と shinen.js の DRS 部分)の 会話関数を、小さな 文の木(JSON)に 機械で 直す → ss_code.json
// 文・順番・分かれ道は TK の ソースそのまま。直せない 書き方が あれば bad に 出す。
'use strict';
const fs = require('fs');
const ts = require(require('child_process').execSync('npm root -g').toString().trim() + '/typescript');
const SRC = fs.readFileSync('/home/user/work/dr_tk2/js/sidestory.js', 'utf8');
const sf = ts.createSourceFile('s.js', SRC, ts.ScriptTarget.ES2020, true, ts.ScriptKind.JS);
const bad = []; let tmp = 0;
const K = ts.SyntaxKind;
const txt = n => n.getText(sf);
const line = n => sf.getLineAndCharacterOfPosition(n.getStart(sf)).line + 1;
function calleeName(c) { return txt(c).replace(/\s+/g, ''); }
// 式。hoist には await A.ask(...) / reward など 待つ 呼び出しを 前の 文として 積む
function E(n, hoist) {
  switch (n.kind) {
    case K.StringLiteral: case K.NoSubstitutionTemplateLiteral: return { s: n.text };
    case K.NumericLiteral: return { n: +n.text };
    case K.TrueKeyword: return { b: true }; case K.FalseKeyword: return { b: false };
    case K.NullKeyword: return { nul: 1 };
    case K.Identifier: return n.text === 'undefined' ? { nul: 1 } : { v: n.text };
    case K.ParenthesizedExpression: return E(n.expression, hoist);
    case K.TemplateExpression: { const p = [{ s: n.head.text }]; for (const sp of n.templateSpans) { p.push(E(sp.expression, hoist)); p.push({ s: sp.literal.text }); } return { tpl: p }; }
    case K.ArrayLiteralExpression: return { arr: n.elements.map(x => E(x, hoist)) };
    case K.PrefixUnaryExpression: if (n.operator === K.ExclamationToken) return { not: E(n.operand, hoist) }; if (n.operator === K.MinusToken) return { op: '-', l: { n: 0 }, r: E(n.operand, hoist) }; break;
    case K.BinaryExpression: return { op: ts.tokenToString(n.operatorToken.kind), l: E(n.left, hoist), r: E(n.right, hoist) };
    case K.ConditionalExpression: return { q: E(n.condition, hoist), y: E(n.whenTrue, hoist), no: E(n.whenFalse, hoist) };
    case K.PropertyAccessExpression: return { get: E(n.expression, hoist), k: n.name.text };
    case K.ElementAccessExpression: return { get: E(n.expression, hoist), i: E(n.argumentExpression, hoist) };
    case K.AwaitExpression: {
      const t = '$t' + (tmp++); const inner = n.expression;
      if (inner.kind !== K.CallExpression) break;
      hoist.push({ t: 'let', v: t, e: E(inner, hoist), wait: 1 }); return { v: t };
    }
    case K.CallExpression: {
      const nm = calleeName(n.expression);
      if (n.expression.kind === K.PropertyAccessExpression && !/^A\.|^Math\./.test(nm)) {
        const obj = n.expression.expression, m = n.expression.name.text;
        if (m === 'sort' && /Math\.random/.test(txt(n))) return { call: 'shuffle', a: [E(obj.kind === K.CallExpression ? obj.expression.expression : obj, hoist)] };
        if (m === 'every' && txt(n.arguments[0]) === 'A.has') return { call: 'everyHas', a: [E(obj, hoist)] };
        return { meth: m, o: E(obj, hoist), a: n.arguments.map(x => E(x, hoist)) };
      }
      return { call: nm, a: n.arguments.map(x => E(x, hoist)) };
    }
    case K.ArrowFunction: case K.FunctionExpression: return { fn: F(n) };
    case K.ObjectLiteralExpression: { const o = {}; for (const p of n.properties) o[p.name.text] = p.initializer ? E(p.initializer, hoist) : { v: p.name.text }; return { obj: o }; }
  }
  bad.push(line(n) + ' 式 ' + K[n.kind] + ' ' + txt(n).slice(0, 80)); return { bad: txt(n).slice(0, 80) };
}
function S(n, out) {
  switch (n.kind) {
    case K.Block: for (const s of n.statements) S(s, out); return;
    case K.EmptyStatement: return;
    case K.VariableStatement: for (const d of n.declarationList.declarations) { const h = []; const e = d.initializer ? E(d.initializer, h) : { nul: 1 }; out.push(...h); if (d.name.kind === K.Identifier) out.push({ t: 'let', v: d.name.text, e }); else bad.push(line(n) + ' 分割代入'); } return;
    case K.ExpressionStatement: {
      const x = n.expression;
      if (x.kind === K.BinaryExpression && x.operatorToken.kind === K.EqualsToken) { const h = []; const r = E(x.right, h); out.push(...h); out.push({ t: 'set', to: E(x.left, []), e: r }); return; }
      if (x.kind === K.PostfixUnaryExpression || (x.kind === K.PrefixUnaryExpression && x.operator === K.PlusPlusToken)) { out.push({ t: 'set', to: E(x.operand, []), e: { op: '+', l: E(x.operand, []), r: { n: 1 } } }); return; }
      const inner = x.kind === K.AwaitExpression ? x.expression : x;
      if (inner.kind === K.CallExpression) { const h = []; const e = E(inner, h); out.push(...h); out.push({ t: 'do', e, wait: x.kind === K.AwaitExpression ? 1 : 0 }); return; }
      break;
    }
    case K.IfStatement: { const h = []; const c = E(n.expression, h); out.push(...h); const a = []; S(n.thenStatement, a); const b = []; if (n.elseStatement) S(n.elseStatement, b); out.push({ t: 'if', c, y: a, no: b }); return; }
    case K.ReturnStatement: { const h = []; const e = n.expression ? E(n.expression, h) : null; out.push(...h); out.push({ t: 'ret', e }); return; }
    case K.ForOfStatement: { const v = n.initializer.declarations[0].name.text; const h = []; const o = E(n.expression, h); out.push(...h); const b = []; S(n.statement, b); out.push({ t: 'forof', v, o, body: b }); return; }
    case K.ForStatement: { const d = []; S(ts.factory ? n.initializer && ts.factory.createVariableStatement(undefined, n.initializer) : n.initializer, d); break; }
    case K.WhileStatement: { const h = []; const c = E(n.expression, h); if (h.length) break; const b = []; S(n.statement, b); out.push({ t: 'while', c, body: b }); return; }
    case K.BreakStatement: out.push({ t: 'break' }); return;
    case K.TryStatement: S(n.tryBlock, out); return;   // TK は 失敗を 握りつぶすだけ
  }
  bad.push(line(n) + ' 文 ' + K[n.kind] + ' ' + txt(n).slice(0, 80));
}
function F(fn) {
  const params = fn.parameters.map(p => p.name.text); const body = [];
  if (fn.body.kind === K.Block) S(fn.body, body); else { const h = []; const e = E(fn.body, h); body.push(...h); body.push({ t: 'ret', e }); }
  return { p: params, body };
}
// 取り出す
const out = { npc: [], night: [], fn: {}, data: {} };
function visit(n) {
  if (n.kind === K.CallExpression && txt(n.expression) === 'addNPC') {
    const o = {}; for (const p of n.arguments[0].properties) { const k = p.name.text; const v = p.initializer;
      if (k === 'show' || k === 'talk') o[k] = v.kind === K.Identifier ? { ref: v.text } : F(v); else o[k] = eval('(' + txt(v) + ')'); }
    out.npc.push(o);
  }
  if (n.kind === K.FunctionDeclaration && n.name && ['readPage', 'travelerTalk', 'pageReact', 'nightTalk', 'journal', 'keepsakes', 'epilogue', 'reward'].includes(n.name.text)) out.fn[n.name.text] = F(n);
  if (n.kind === K.VariableDeclaration && n.name.kind === K.Identifier) {
    const nm = n.name.text;
    if (['PAGES', 'BOLT_Q', 'TOWN'].includes(nm)) out.data[nm] = eval('(' + txt(n.initializer) + ')');
    if (nm === 'NIGHT') for (const el of n.initializer.elements) { const o = {}; for (const p of el.properties) { const k = p.name.text; o[k] = k === 'run' ? F(p.initializer) : eval('(' + txt(p.initializer) + ')'); } out.night.push(o); }
  }
  ts.forEachChild(n, visit);
}
visit(sf);
fs.writeFileSync(__dirname + '/ss_code.json', JSON.stringify({ out, bad }, null, 0));
console.log('npc', out.npc.length, 'night', out.night.length, 'fn', Object.keys(out.fn).join(','), 'bad', bad.length); console.log(bad.join('\n'));
