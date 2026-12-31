// ふっかつのじゅもんの 画面。長い 文字を 指でも 貼れる ように、ツクール版と 同じく ブラウザの 入力欄を 使う(js/kinri.js JUMON.show / input)。
mergeInto(LibraryManager.library, {
DrJumon_Open: function (input, codePtr, headPtr, namePtr) {
  var J = window.DRJM = window.DRJM || {}; if (J.el) J.el.remove();
  var code = UTF8ToString(codePtr), head = UTF8ToString(headPtr), name = UTF8ToString(namePtr); J.ev = '';
  if (!document.getElementById('drjm-css')) {
    var st = document.createElement('style'); st.id = 'drjm-css';
    st.textContent = '#drjm{position:fixed;inset:0;z-index:50;display:flex;align-items:center;justify-content:center;padding:max(8px,env(safe-area-inset-top)) max(8px,env(safe-area-inset-right)) max(8px,env(safe-area-inset-bottom)) max(8px,env(safe-area-inset-left));box-sizing:border-box;background:rgba(0,0,0,.45);font-family:"M PLUS Rounded 1c","Hiragino Maru Gothic ProN","Noto Sans JP",sans-serif;color:#fff;user-select:none;-webkit-user-select:none}' +
     '#drjm .w{box-sizing:border-box;width:100%;max-width:720px;max-height:100%;height:560px;display:flex;flex-direction:column;overflow-y:auto;padding:14px 18px;background:linear-gradient(180deg,#1e3074,#0c1440);border:3px solid #e6eaf6;border-radius:8px}' +
     '#drjm .ttl{font-size:20px;font-weight:bold;color:#ffe08a;margin-bottom:6px}#drjm .n{font-size:14px;line-height:1.5;color:#c8d0e8}' +
     '#drjm button{min-height:46px;min-width:48px;font:16px inherit;font-family:inherit;color:#fff;cursor:pointer;touch-action:manipulation}' +
     '#drjm .big{display:flex;gap:10px;margin:12px 0 6px;flex-wrap:wrap}#drjm .big button{flex:1 1 170px;padding:12px 8px;background:#2c4cb0;border:2px solid #e6eaf6;border-radius:12px}#drjm .big b{display:block;font-size:19px}#drjm .big small{display:block;font-size:12px;color:#cfe0ff;margin-top:3px}' +
     '#drjm .w>*{flex-shrink:0}#drjm .m{min-height:1.5em;font-size:15px;line-height:1.5;color:#ffe08a;white-space:pre-line}#drjm details{flex:1 0 auto}#drjm summary{cursor:pointer;padding:13px 0;font-size:15px;color:#b4ccff}' +
     '#drjm textarea{box-sizing:border-box;width:100%;flex:1 1 120px;min-height:110px;margin:10px 0 6px;padding:8px 12px;font:17px/1.55 inherit;font-family:inherit;letter-spacing:1px;color:#fff;background:rgba(0,0,24,.6);border:2px solid #aab;border-radius:6px;resize:none;user-select:text;-webkit-user-select:text}#drjm details textarea{height:190px}' +
     '#drjm .b{display:flex;gap:10px;justify-content:flex-end;margin-top:auto;padding-top:6px;position:sticky;bottom:-14px;margin-bottom:-14px;padding-bottom:14px;background:#0d1546}#drjm .b button{padding:6px 16px;background:rgba(255,255,255,.14);border:1px solid #ccd;border-radius:6px}#drjm .b .ok{background:#2c4cb0;border:2px solid #e6eaf6}#drjm button:focus-visible{outline:3px solid #ffd66e}' +
     '@media (max-height:420px){#drjm .w{padding:8px 14px}#drjm .big{margin:6px 0 4px}#drjm .big button{padding:6px}#drjm textarea{min-height:80px}}';
    document.head.appendChild(st);
  }
  var el = J.el = document.createElement('div'); el.id = 'drjm';
  el.innerHTML = input
    ? '<div class="w"><div class="ttl">ふっかつのじゅもんを いれてください</div><div class="n">控えた じゅもんを 貼りつけるか、保存した ファイルを 読み込みます(空白・改行・カタカナは そのままで かまいません)。ツクール版の じゅもんも 使えます。</div><textarea spellcheck="false" autocomplete="off" placeholder="ここに じゅもんを 貼りつける"></textarea><div class="m"></div><div class="b"><button class="fl">ファイルから</button><button class="ok">ふっかつ</button><button class="cc">もどる</button></div></div>'
    : '<div class="w"><div class="ttl">ふっかつのじゅもん</div><div class="n">いまの 冒険を 文字に した 控えです。ブラウザの 記録が 消えても、タイトルの「ふっかつのじゅもん」から 再開できます。ツクール版でも 使えます。</div><div class="big"><button class="cp"><b>コピーする</b><small>メモや メッセージに 貼って 残す</small></button><button class="dl"><b>ファイルに 保存</b><small>テキスト ファイルで 残す</small></button>' + (navigator.share ? '<button class="sh"><b>ほかの アプリへ 送る</b><small>共有の 画面を 開く</small></button>' : '') + '</div><div class="m"></div><details><summary>文字を 見る(' + code.replace(/\s/g, '').length + '文字)</summary><textarea readonly spellcheck="false"></textarea></details><div class="b"><button class="cc">とじる</button></div></div>';
  var ta = el.querySelector('textarea'), msg = J.msg = el.querySelector('.m'), on = function (s, f) { var b = el.querySelector(s); if (b) b.addEventListener('click', function (e) { e.stopPropagation(); f(); }); };
  J.nav = function (d) { var l = Array.from(el.querySelectorAll('button,summary')), i = l.indexOf(document.activeElement); if (!d) { if (i >= 0) l[i].click(); return; } l[i < 0 ? 0 : (i + d + l.length) % l.length].focus(); };
  J.ta = ta; if (!input) ta.value = code; else if (J.keep) ta.value = J.keep;
  ['keydown', 'keyup', 'keypress', 'pointerdown', 'pointerup', 'mousedown', 'mouseup', 'touchstart', 'touchend', 'wheel'].forEach(function (k) { el.addEventListener(k, function (e) { if (k === 'keydown') { if (e.key === 'Escape') { e.preventDefault(); J.ev = 'close'; } else if (e.target !== ta && /^Arrow/.test(e.key)) { e.preventDefault(); J.nav(/Up|Left/.test(e.key) ? -1 : 1); } } e.stopPropagation(); }); });
  on('.cc', function () { J.ev = 'close'; }); on('.ok', function () { J.keep = ta.value; J.ev = 'ok'; });
  on('.cp', function () {
    var good = 'コピーしました。メモ帳などに 貼りつけて 保管してください。', bad = '文字を 選びました。長押し(右クリック)で コピーしてください。', sel = function () { var d = el.querySelector('details'), was = d.open; d.open = true; var ok = false; try { ta.focus(); ta.select(); ta.setSelectionRange(0, ta.value.length); ok = document.execCommand('copy'); } catch (e) { } if (ok) d.open = was; msg.textContent = ok ? good : bad; };
    try { navigator.clipboard.writeText(ta.value).then(function () { msg.textContent = good; }, sel); } catch (e) { sel(); }
  });
  on('.dl', function () { var ok = false; try { var a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([head + '\n----------\n' + code + '\n'], { type: 'text/plain;charset=utf-8' })); a.download = name; document.body.appendChild(a); a.click(); setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 1000); ok = true; } catch (e) { } msg.textContent = ok ? 'ファイルを 保存しました(保存されない ときは「コピー」を 使ってください)。' : 'この 環境では ファイルに 保存できません。「コピー」を 使ってください。'; });
  on('.sh', function () { navigator.share({ title: 'ふっかつのじゅもん', text: code }).catch(function () { }); });
  on('.fl', function () { var f = document.createElement('input'); f.type = 'file'; f.accept = '.txt,text/plain'; f.onchange = function () { var x = f.files && f.files[0]; if (!x) return; var r = new FileReader(); r.onload = function () { ta.value = String(r.result || ''); msg.textContent = 'ファイルを 読みました。「ふっかつ」を 押してください。'; }; r.readAsText(x); }; f.click(); });
  (document.fullscreenElement || document.body).appendChild(el);
  setTimeout(function () { try { (input ? ta : el.querySelector('.cp')).focus(); } catch (e) { } }, 50);
},
DrJumon_Event: function () { var J = window.DRJM || {}, v = J.ev || ''; J.ev = ''; if (v === 'ok') v = 'ok' + (J.ta ? J.ta.value : ''); var n = lengthBytesUTF8(v) + 1, p = _malloc(n); stringToUTF8(v, p, n); return p; },
DrJumon_Nav: function (d) { var J = window.DRJM; if (J && J.el && J.nav) J.nav(d); },
DrJumon_Msg: function (p) { var J = window.DRJM; if (J && J.msg) J.msg.textContent = UTF8ToString(p); },
DrJumon_Close: function (keep) { var J = window.DRJM; if (!J) return; if (!keep) J.keep = ''; if (J.el) { J.el.remove(); J.el = null; } var c = Module['canvas']; if (c) try { c.focus(); } catch (e) { } }
});
