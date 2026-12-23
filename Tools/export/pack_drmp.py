#!/usr/bin/env python3
"""export_maps.js の中間物(.work/maps/<id>/map.json, ground.png, atlas.png)を .drmp にまとめる。
形式(docs/PHASE2.md): "DRMP" | uint32 version=1 | uint32 jsonLen | json(UTF-8) | uint32 imageCount | (uint32 len | bytes) x imageCount
- 地面: JPEG(品質 85 前後。1ファイル 3MB を超えるなら品質を下げる)
- アトラス: 256色パレット PNG(アルファ付き)。色の誤差が大きい場合は RGBA のまま(最適化 PNG)
使い方: python3 pack_drmp.py [id ...]   (引数なし = .work/maps にある全部)
"""
import io, json, os, struct, sys
from PIL import Image
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.join(HERE, '.work', 'maps')
OUT = os.path.join(HERE, '..', '..', 'DentalRegalia', 'Assets', 'StreamingAssets', 'tk', 'maps')
MAX_FILE = 3 * 1024 * 1024


def jpg(im, q):
    b = io.BytesIO()
    im.convert('RGB').save(b, 'JPEG', quality=q, optimize=True, progressive=False, subsampling=2)
    return b.getvalue()


def atlas_png(im):
    """256色に減らす。不透明な画素のうち、誤差(RGBA のどれか)が 24 を超える画素が 2% を超えたら減色しない"""
    a = np.asarray(im).astype(np.int16)
    q = im.quantize(256, method=Image.Quantize.FASTOCTREE, dither=Image.Dither.NONE)
    back = np.asarray(q.convert('RGBA')).astype(np.int16)
    op = a[..., 3] > 0
    bad = (np.abs(back - a).max(axis=2) > 24) & op
    frac = float(bad.sum()) / max(1, int(op.sum()))
    b = io.BytesIO()
    if frac <= 0.02:
        q.save(b, 'PNG', optimize=True)
        return b.getvalue(), 'p256', frac
    im.save(b, 'PNG', optimize=True)
    return b.getvalue(), 'rgba', frac


def pack(mid):
    d = os.path.join(WORK, mid)
    js = json.load(open(os.path.join(d, 'map.json'), encoding='utf-8'))
    g = Image.open(os.path.join(d, 'ground.png')).convert('RGB')
    at = Image.open(os.path.join(d, 'atlas.png')).convert('RGBA')
    ab, amode, frac = atlas_png(at)
    q = 85
    gb = jpg(g, q)
    while len(gb) + len(ab) > MAX_FILE - 200_000 and q > 60:
        q -= 5
        gb = jpg(g, q)
    js['images'] = [
        {'name': 'ground', 'fmt': 'jpg', 'w': g.width, 'h': g.height, 'quality': q},
        {'name': 'atlas', 'fmt': 'png', 'w': at.width, 'h': at.height, 'mode': amode},
    ]
    # ダンジョンの仕掛け: 仕掛けの絵(mech)と、水が引いた後の地面(flood_<id>)
    extra = []
    for f in sorted(os.listdir(d)):
        if f == 'mech.png' or (f.startswith('flood_') and f.endswith('.png')):
            im = Image.open(os.path.join(d, f)).convert('RGBA')
            b = io.BytesIO()
            if f == 'mech.png':
                eb, mode, _ = atlas_png(im)
            else:
                eb, mode = jpg(im, 85), 'jpg'
            js['images'].append({'name': f[:-4], 'fmt': 'png' if f == 'mech.png' else 'jpg', 'w': im.width, 'h': im.height, 'mode': mode})
            extra.append(eb)
    jb = json.dumps(js, ensure_ascii=False, separators=(',', ':')).replace('ボーンドラゴン', 'ボルカース').encode('utf-8')
    out = io.BytesIO()
    out.write(b'DRMP')
    out.write(struct.pack('<II', 1, len(jb)))
    out.write(jb)
    imgs = [gb, ab] + extra
    out.write(struct.pack('<I', len(imgs)))
    for x in imgs:
        out.write(struct.pack('<I', len(x)))
        out.write(x)
    os.makedirs(OUT, exist_ok=True)
    data = out.getvalue()
    with open(os.path.join(OUT, mid + '.drmp'), 'wb') as f:
        f.write(data)
    return {'id': mid, 'bytes': len(data), 'json': len(jb), 'ground': len(gb), 'q': q, 'atlas': len(ab), 'atlasMode': amode, 'atlasErr': round(frac, 4), 'atlasWH': [at.width, at.height], 'extra': len(extra)}


def main():
    ids = sys.argv[1:] or sorted(os.listdir(WORK))
    tot = 0
    rows = []
    for mid in ids:
        if not os.path.exists(os.path.join(WORK, mid, 'map.json')):
            print('skip', mid)
            continue
        r = pack(mid)
        rows.append(r)
        tot += r['bytes']
        print(json.dumps(r, ensure_ascii=False))
    print('maps', len(rows), 'total MB', round(tot / 1024 / 1024, 2), 'max MB', round(max([r['bytes'] for r in rows] or [0]) / 1024 / 1024, 2))
    json.dump(rows, open(os.path.join(HERE, '.work', 'pack_report.json'), 'w'), ensure_ascii=False, indent=0)


if __name__ == '__main__':
    main()
