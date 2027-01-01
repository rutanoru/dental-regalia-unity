#!/usr/bin/env python3
"""戦闘アニメ(TK anim/*.png、192px 角・1行5コマ)を Assets/Resources/TK/rtp/anim/<名>.bytes へ。
使い方: pack_anims.py /home/user/work/dr_tk2
TK は canvas の lighter(画面の色の値のまま足す)で重ねる。Unity はリニアの色で足すので、足す量を
  リニア(p) + 0.5p (p = 色 × 不透明度)
に直して透明度なしの PNG に焼く。背景の明るさ 0.15〜0.5 で TK の足し算に近くなる(厳密に同じではない)。
素材なのでコミットしない(rtp/ の外へ出さない)。"""
import sys, glob, os, io
import numpy as np
from PIL import Image
src = os.path.join(sys.argv[1], 'anim'); out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../DentalRegalia/Assets/Resources/TK/rtp/anim'); os.makedirs(out, exist_ok=True)
tot = px = 0
for f in sorted(glob.glob(src + '/*.png')):
    a = np.asarray(Image.open(f).convert('RGBA')).astype(np.float32) / 255
    p = a[..., :3] * a[..., 3:]
    lin = np.where(p <= .04045, p / 12.92, ((p + .055) / 1.055) ** 2.4)
    v = np.clip(lin + .5 * p, 0, 1); v[v < 1.5 / 255] = 0
    b = io.BytesIO(); Image.fromarray((v * 255 + .5).astype(np.uint8), 'RGB').save(b, 'PNG', optimize=True)
    n = os.path.basename(f)[:-4]; open(f'{out}/{n}.bytes', 'wb').write(b.getvalue()); tot += len(b.getvalue()); px += a.shape[0] * a.shape[1]
    assert a.shape[1] % 192 == 0 and a.shape[0] % 192 == 0, (n, a.shape)
    print(n, a.shape[1], a.shape[0], len(b.getvalue()))
print('計', tot, '画素', px)
