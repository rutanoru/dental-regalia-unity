#!/bin/bash
# TK から Unity 用データを全部書き出す(TK を http://127.0.0.1:8791 で配信中・Unity Editor 起動中であること)
#   1. マップ一覧(Resources/TK/maps/index.json、名前つき)
#   2. マップ(.work/maps → StreamingAssets/tk/maps/*.drmp)
#   3. データ・敵の絵・顔・歩行シート・戦闘背景・pic/deco(Resources/TK)
#   4. 物語(Resources/TK/data/story.json)
#   5. 検査(drmp の中身)→ 絵を TkTexture 用 .bytes に詰める → Unity で取り込み・176マップを MapPackLoader.Parse で検査
set -e
cd "$(dirname "$0")"
export NODE_PATH=$(npm root -g)
node export_index.js
node export_maps.js "$@"             # 全マップで 約3分(メモリが足りれば --part=i/n で分けて同時に流し、merge_chars.js でまとめてもよい)
python3 pack_drmp.py > /dev/null
node export_index.js                 # exported(drmp がある)を反映
node export_data.js                  # gd/shops/ura/monsters/bosses/party/items/skills/regions・enemies・faces・walk・battlebacks・pic/deco
node export_story.js
node export_extra_chars.js           # 町に出ない 物語・追加の人物・クエスト用の歩行シート(verum, s_spear など)
node export_scene.js                 # その場で描いている挿絵(写真の絵は dr_tk2/img/scene/*.jpg を Resources/TK/scene へ置く)
node export_props.js                 # 物語の小道具(s2…)
python3 export_busts.py              # 会話窓の立ち絵
python3 check_maps.py
python3 -I pack_textures.py          # Resources/TK の新しい png/jpg を .bytes に(元の絵は art/TK へ)
export PATH=$HOME/.local/bin:$PATH
cd ../../DentalRegalia
unity command script eval --caller plugin --skill unity-cli --code 'UnityEditor.AssetDatabase.Refresh(); return "ok";'
unity command script eval --caller plugin --skill unity-cli --timeout 600 --code "$(cat ../Tools/export/unity_verify_maps.cs.txt)"
