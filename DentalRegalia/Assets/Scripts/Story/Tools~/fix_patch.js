// story2 の 差しかえ(WHOLE・LIST)の 条件に 札を つけ、式として 取り出せる ように する(配る 途中の 本文だけ)
const D = {
  "() => has('masha') && !kid()": ['has', 'masha'], "() => has('vice') && !kid()": ['has', 'vice'], "() => FL('kinri')": ['f', 'kinri'],
  "() => FL('fall') && !FL('clear')": ['and', ['f', 'fall'], ['not', ['f', 'clear']]], "() => FL('clear')": ['f', 'clear'], "() => !FL('clear')": ['not', ['f', 'clear']],
  "() => FL('sword') || FL('oath')": ['or', ['f', 'sword'], ['f', 'oath']], "() => has('puru') && !kid()": ['has', 'puru'], "() => has('lux')": ['has', 'lux'],
  "() => { try { return !!S.mem.lux; } catch (e) { return false; } }": ['mem', 'lux'], "() => { try { return !!SIDESTORY.D().keep.hairpin; } catch (e) { return false; } }": ['keep', 'hairpin'],
  "() => MA() && VX()": ['and', ['has', 'masha'], ['has', 'vice']], "() => !MA() && VX()": ['and', ['not', ['has', 'masha']], ['has', 'vice']], "() => MA() !== VX()": ['xor', ['has', 'masha'], ['has', 'vice']],
  "() => !PIN()": ['not', ['keep', 'hairpin']], "() => KL('queen', 6)() || FL('clear')": ['or', ['kl', 'queen', 6], ['f', 'clear']], "() => KL('nox', 1)()": ['kl', 'nox', 1], "() => KL('luna', 1)": ['t'],
  "() => S.flags.s2_nox === 2": ['val', 's2_nox', 2], "() => S.flags.s2_king === 2": ['val', 's2_king', 2], "() => S.flags.s2_lux === 9": ['val', 's2_lux', 9],
  "() => S.flags.s2_recall === 2": ['val', 's2_recall', 2], "() => S.flags.s2_recall !== 2": ['not', ['val', 's2_recall', 2]],
  "() => N3() === 3": ['and', ['val', 's2_kr', 2], ['val', 's2_king', 2], ['val', 's2_nox', 2]],
  "() => { const s = QST('q_r5_1'); return !!(s && s.s >= 2 && s.ch); }": ['qany', 'q_r5_1'],
  "() => { try { return SIDESTORY.D().pg >= 7; } catch (e) { return false; } }": ['pg', 7], "() => !FL('fall') && !FL('clear')": ['and', ['not', ['f', 'fall']], ['not', ['f', 'clear']]],
  "() => !!CUR && /^U/.test(CUR.id)": ['map', '^U'], "() => st(16, 17)() && has('rin')": ['and', ['stp', 16, 17], ['has', 'rin']], "() => st(9, 10)()": ['stp', 9, 10],
  "() => STP() >= 9": ['stpge', 9], "() => STP() === 16": ['stpeq', 16], "() => FL('boss1')": ['f', 'boss1'], "() => FL('boss2')": ['f', 'boss2'], "() => FL('boss3')": ['f', 'boss3'],
  "() => FL('boss6')": ['f', 'boss6'], "() => FL('boss7')": ['f', 'boss7'], "() => !!S.flags.s2_otto": ['f', 's2_otto'], "() => !!S.flags.ura_clear": ['f', 'ura_clear'], "() => !!EPI": ['epi'], '() => true': ['t'], "() => !FL('s2_hide') && has('ciel') && has('lux') && BL('ciel', 6)() && BL('lux', 6)()": ['and', ['not', ['f', 's2_hide']], ['has', 'ciel'], ['has', 'lux'], ['bl', 'ciel', 6], ['bl', 'lux', 6]], '() => !S.party || S.party.length <= 1': ['alone'],
  "() => VX() && KL('vice', 7)() && !S.flags.s2_fuda": ['and', ['has', 'vice'], ['kl', 'vice', 7], ['not', ['f', 's2_fuda']]],
};
const HEAD = `window.__TAG = (f, x) => { f.x = x; return f; }; window.__LAM = ${JSON.stringify(D)}; window.__TOF = f => !f ? null : f.x || window.__LAM[f.toString()] || ['?', f.toString()];\n`;
const T = (a, b) => [a, b];
exports.list = [
  T("const both = (...f) => () => f.every(g => g());", HEAD + "  const both = (...f) => __TAG(() => f.every(g => g()), ['and', ...f.map(__TOF)]);"),
  T("const not = f => () => !f();", "const not = f => __TAG(() => !f(), ['not', __TOF(f)]);"),
  T("const KL = (id, n) => () => { try { return KZ.lv(id) >= n; } catch (e) { return false; } };", "const KL = (id, n) => __TAG(() => { try { return KZ.lv(id) >= n; } catch (e) { return false; } }, ['kl', id, n]);"),
  T("const BL = (id, n) => () => { try { return NKD.bondLv(id) >= n; } catch (e) { return false; } };", "const BL = (id, n) => __TAG(() => { try { return NKD.bondLv(id) >= n; } catch (e) { return false; } }, ['bl', id, n]);"),
  T("const QD = id => () => { const s = QST(id); return !!(s && s.s >= 2); };", "const QD = id => __TAG(() => { const s = QST(id); return !!(s && s.s >= 2); }, ['q', id]);"),
  T("const QC = (id, n) => () => { const s = QST(id); return !!(s && s.s >= 2 && s.ch === n); };", "const QC = (id, n) => __TAG(() => { const s = QST(id); return !!(s && s.s >= 2 && s.ch === n); }, ['q', id, n]);"),
  T("const KR = n => () => { try { return S.flags.s2_kr === n; } catch (e) { return false; } };", "const KR = n => __TAG(() => { try { return S.flags.s2_kr === n; } catch (e) { return false; } }, ['val', 's2_kr', n]);"),
  T("const st = (a, b) => () => STP() >= a && STP() <= (b == null ? a : b) && !FL('clear');", "const st = (a, b) => __TAG(() => STP() >= a && STP() <= (b == null ? a : b) && !FL('clear'), ['stp', a, b == null ? a : b]);"),
  T("const murAt = f => () => {", "const murAt = f => { const g = murAt0(f); g.x = ['mur', f.toString()]; return g; }; const murAt0 = f => () => {"),
  T("const SSN = (k, n) => () => { try { return ((S.flags.ss || {}).st || {})[k] >= n; } catch (e) { return false; } };", "const SSN = (k, n) => __TAG(() => { try { return ((S.flags.ss || {}).st || {})[k] >= n; } catch (e) { return false; } }, ['ss', k, n]);"),
  T("() => !!CUR && CUR.id === 'I' + r + '_academy' && !kid()", "__TAG(() => !!CUR && CUR.id === 'I' + r + '_academy' && !kid(), ['map', '^I' + r + '_academy$'])"),
  T("const cases = Array.isArray(o.after[0]) ? o.after : [[null, ...o.after]];", "const cases = Array.isArray(o.after[0]) ? o.after : [[null, ...o.after]]; q.afterCases = cases.map(c => [__TOF(c[0]), J(n, c.slice(1))]);"),
  T("const P = (...a) => () => a.every(i => has(i) || (i === 'masha' && MA()) || (i === 'vice' && VX()));", "const P = (...a) => __TAG(() => a.every(i => has(i) || (i === 'masha' && MA()) || (i === 'vice' && VX())), ['and', ...a.map(i => ['has', i])]);"),
  T("  function fix(s) {\n", "  function fix(s) {\n    if (window.__NOFIX) return s; if (window.__FIXRAW && typeof s === 'string') window.__FIXRAW.add(s);\n"),
];
