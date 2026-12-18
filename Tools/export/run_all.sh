#!/bin/bash
# TK から Unity 用データを全部書き出す(TK を http://127.0.0.1:8791 で配信中であること)
set -e
cd "$(dirname "$0")"
export NODE_PATH=$(npm root -g)
node export_maps.js "$@"
node export_data.js
node export_index.js
# Unity Editor(起動中)へ取り込み + PNG の取り込み設定(Point・圧縮なし・Sprite Single・PPU48)
export PATH=$HOME/.local/bin:$PATH
cd ../../DentalRegalia
unity command script eval --caller plugin --skill unity-cli --code 'UnityEditor.AssetDatabase.Refresh(); return "ok";'
unity command script eval --caller plugin --skill unity-cli --code "$(cat ../Tools/export/unity_import_settings.cs.txt)"
