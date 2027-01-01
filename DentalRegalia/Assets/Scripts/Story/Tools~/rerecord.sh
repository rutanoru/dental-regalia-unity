#!/bin/bash
# 物語の 台本(Resources/Story/story_events.json)を TK から 全部 取り直す(1 本で)。
#   bash rerecord.sh [TK の フォルダ]        既定 /home/user/work/dr_tk2(公開版。書きかえない)
# 要るもの: node と playwright(chromium)、python3 と Pillow。Unity Editor は 開いたままで よい(最後に 取りこみを 頼む)。
# 流れ: TK を 8791 で 配信(動いて いなければ 立てて 終わりに 止める)→ rec_main → rec_extra → rec_kid → rec_nk → rec_s2 → rec_x4 → rec_x5 → rec_exit → rec_exit2 → rec_vxc(この順。
#       rec_extra は rec_main の 書く state_*.json を 読む)→ build_story(足りない 歩行シートを 書き出す)→ 絵を 詰める → build_story → 試験の 基準
# 注意: rec_lib は 枝ごとに 仲間を 集め直す(2027-01-01)。いまの 台本は この 直しの 前の 記録に 並びだけ 写した もの(mergef.js・fol_clean.js)で、通しの 取り直しは まだ 試して いない。
#       町の人の 話し手の 答え(Editor/tk_speaker.json)は spk_gen.js → spk_talk.js(spk_pre.json を 読む)で 別に 取る
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
PROJ=$(cd "$HERE/../../../.." && pwd)          # DentalRegalia(Unity の プロジェクト)
REPO=$(cd "$PROJ/.." && pwd)
export TK=${1:-${TK:-/home/user/work/dr_tk2}}
PORT=${PORT:-8791}
export TK_URL="http://127.0.0.1:$PORT/index.html"
export NODE_PATH=${NODE_PATH:-$(npm root -g)}
WORK=${WORK:-$(mktemp -d /tmp/dr_rerecord.XXXXXX)}
echo "TK=$TK  作業=$WORK"

SRV=
if ! curl -sf -o /dev/null "$TK_URL"; then
  (cd "$TK" && exec python3 -m http.server "$PORT" --bind 127.0.0.1 > "$WORK/http.log" 2>&1) & SRV=$!
  trap '[ -n "$SRV" ] && kill $SRV 2>/dev/null' EXIT
  for i in $(seq 1 50); do curl -sf -o /dev/null "$TK_URL" && break; sleep 0.2; done
fi

cp "$HERE"/rec_lib.js "$HERE"/rec_main.js "$HERE"/rec_extra.js "$HERE"/rec_kid.js "$HERE"/rec_nk.js "$HERE"/rec_s2.js "$HERE"/rec_x4.js "$HERE"/rec_x5.js "$HERE"/rec_exit.js "$HERE"/rec_exit2.js "$HERE"/rec_vxc.js "$HERE"/fol_vx.js "$HERE"/build_story.js "$WORK"/
cd "$WORK"
for r in rec_main rec_extra rec_kid rec_nk rec_s2 rec_x4 rec_x5 rec_exit rec_exit2 rec_vxc; do echo "== $r"; node $r.js > $r.log 2>&1 || { tail -20 $r.log; exit 1; }; done

# 1 回目: 足りない 歩行シートを 調べる(missing_sheets.json)
OUT="$WORK/story_events.try.json" ALLOW_MISSING=1 node build_story.js | tail -3
if [ -s missing_sheets.json ] && [ "$(cat missing_sheets.json)" != "[]" ]; then
  echo "== 歩行シートを 足す"
  (cd "$REPO/Tools/export" && node export_actor_sheets.js "$WORK/missing_sheets.json" && python3 -I pack_textures.py)
fi
# 2 回目: 本番(足りない シートが あれば 止まる)
rm -f missing_sheets.json
node build_story.js | tail -3
# 試験の 基準(人物・演出の 命令を 抜いた 台本。WorldStoryActorTests が 比べる)
python3 - "$PROJ/Assets/Resources/Story/story_events.json" "$HERE/story_events.noactor.json" <<'PY'
import json,sys
A={'actor','move','face','exit','emote','heroAt','heroHide','place','alpha','spr','fol','evSpr','stage','cam','camTint','camScript','evs','see'}
T={'fade','flash','shake'}
def st(x):
  if isinstance(x,list): return [st(o) for o in x if not (isinstance(o,dict) and o.get('op') in A)]
  if isinstance(x,dict): return {k:st(v) for k,v in x.items() if k!='at' and not (k=='ms' and x.get('op') in T)}
  return x
new=st(json.load(open(sys.argv[1])))
try:
  old=json.load(open(sys.argv[2])); ch=[k for k in set(old.get('scripts',{}))|set(new.get('scripts',{})) if json.dumps(old['scripts'].get(k),sort_keys=True)!=json.dumps(new['scripts'].get(k),sort_keys=True)]
  print('台詞・旗などが 前と 変わった 台本:', len(ch), ' '.join(sorted(ch)[:40]))
except Exception as e: print('前の 基準なし', e)
json.dump(new,open(sys.argv[2],'w'),ensure_ascii=False,indent=1)
PY
echo "== Unity に 取りこませる"
if command -v unity >/dev/null || [ -x "$HOME/.local/bin/unity" ]; then
  export PATH=$HOME/.local/bin:$PATH
  (cd "$PROJ" && unity command script eval --caller plugin --skill unity-cli --code 'UnityEditor.AssetDatabase.Refresh(); return "ok";') || echo "(取りこみは Editor で Refresh を)"
fi
echo "できた: $PROJ/Assets/Resources/Story/story_events.json(記録は $WORK)"
