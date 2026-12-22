mergeInto(LibraryManager.library, {
  // PlayerPrefs(IndexedDB)は ページの URL から保存先が決まり、公開版を 更新すると 見えなくなる。
  // そのため ブラウザの localStorage に 決まった名前で 直接しまう。
  DRSave_Get: function (k) {
    var v = null;
    try { v = window.localStorage.getItem("DRU_" + UTF8ToString(k)); } catch (e) { }
    if (v === null) return 0;
    var n = lengthBytesUTF8(v) + 1, p = _malloc(n);
    stringToUTF8(v, p, n);
    return p;
  },
  DRSave_Free: function (p) { _free(p); },
  DRSave_Set: function (k, v) {
    try { window.localStorage.setItem("DRU_" + UTF8ToString(k), UTF8ToString(v)); return 1; } catch (e) { return 0; }
  },
  DRSave_Del: function (k) { try { window.localStorage.removeItem("DRU_" + UTF8ToString(k)); } catch (e) { } }
});
