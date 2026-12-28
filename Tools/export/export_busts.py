#!/usr/bin/env python3
"""会話窓の立ち絵(TK BUST_BY_NAME)を Resources/TK/faces/stand_*.png へ。このあと pack_textures.py。"""
import re,base64,io,os
from PIL import Image
TK='/home/user/work/dr_tk2'; OUT=os.path.join(os.path.dirname(os.path.abspath(__file__)),'../../DentalRegalia/Assets/Resources/TK/faces')
s=open(TK+'/js/nakama.js',encoding='utf8').read()
def put(k,im): im=im.convert('RGBA'); im.save(f'{OUT}/stand_{k}.png'); print(k,im.size)
for k in ('nataria','elfia','pumpkin','lilia'): put(k,Image.open(f'{TK}/img/nc/{k}_b.png'))
put('mashaB',Image.open(f'{TK}/img/nc/masha_b.png'))
for key,k in (('B_sel','sel'),('B_selw','selw'),('B_dr','dr'),('B_drd','drd'),('pb','priest')):
    m=re.search(r'"?\b'+key+r'"?\s*:\s*["\'](data:image/\w+;base64,[^"\']+|img/[^"\']+)["\']',s)
    if not m: print('見つからない',key); continue
    v=m[1]; put(k,Image.open(io.BytesIO(base64.b64decode(v.split(',')[1]))) if v.startswith('data:') else Image.open(f'{TK}/{v}'))
