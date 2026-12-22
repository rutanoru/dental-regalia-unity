#!/usr/bin/env python3
"""書き出した .drmp を読み直して検査する(行き先・宝箱・店・ボス・台詞の取りこぼし)。"""
import json, os, struct, sys, collections
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'DentalRegalia', 'Assets', 'StreamingAssets', 'tk', 'maps')
maps = {}
for f in sorted(os.listdir(D)):
    if not f.endswith('.drmp'): continue
    b = open(os.path.join(D, f), 'rb').read()
    assert b[:4] == b'DRMP'
    ver, jl = struct.unpack('<II', b[4:12])
    js = json.loads(b[12:12 + jl].decode('utf-8'))
    p = 12 + jl; n = struct.unpack('<I', b[p:p + 4])[0]; p += 4
    for i in range(n):
        l = struct.unpack('<I', b[p:p + 4])[0]; p += 4 + l
    assert p == len(b), f
    maps[js['id']] = js
print('maps', len(maps))
bad = []; kinds = collections.Counter(); stat = collections.Counter()
def passable(m, x, y):
    return 0 <= x < m['w'] and 0 <= y < m['h'] and m['pass'][y * m['w'] + x] == '1'
for mid, m in maps.items():
    if 'ボーンドラゴン' in json.dumps(m, ensure_ascii=False): bad.append((mid, 'old name'))
    if m['kind'] == 'town' and 'innFront' not in m: bad.append((mid, 'no innFront'))
    for e in m['events']:
        kinds[e['kind']] += 1
        dests = ([e['to']] if e.get('to') else []) + [l['dest'] for l in e.get('linesByStep', []) if l.get('dest')]
        for t in dests:
            stat['to'] += 1
            tm = maps.get(t['map'])
            if not tm: bad.append((mid, e['x'], e['y'], 'to unknown map', t)); continue
            if not passable(tm, t['x'], t['y']): stat['to_unpassable'] += 1; bad.append((mid, e['x'], e['y'], 'to not passable', t))
        if e['kind'] in ('door', 'stairs', 'transfer') and not dests: bad.append((mid, e['x'], e['y'], e['kind'], 'no dest', e.get('lines')))
        if e['kind'] == 'chest':
            stat['chest'] += 1
            if not e.get('chest'): bad.append((mid, e['x'], e['y'], 'chest without content', e.get('lines')))
        if e['kind'] == 'boss':
            stat['boss'] += 1
            if e.get('boss') is None and not e.get('uraBoss') and not e.get('kidBoss'): bad.append((mid, e['x'], e['y'], 'boss without id', e.get('battle')))
        if e['kind'] in ('npc', 'examine') and not any(l['lines'] for l in e.get('linesByStep', [])) and not (e.get('shop') or e.get('inn') is not None or e.get('church') is not None or e.get('academy') or e.get('to') or e.get('battle')):
            bad.append((mid, e['x'], e['y'], e['kind'], 'no lines', e.get('sprite')))
        if e.get('captureError'): bad.append((mid, e['x'], e['y'], 'captureError', e['captureError'][:120]))
        for k in ('shop', 'inn', 'church', 'academy'):
            if e.get(k) is not None: stat[k] += 1
SH = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'DentalRegalia', 'Assets', 'Resources', 'TK', 'data', 'shops.json')
if os.path.exists(SH):
    shops = json.load(open(SH))
    for mid, m in maps.items():
        for e in m['events']:
            if e.get('shop') and e['shop'] not in shops: bad.append((mid, e['x'], e['y'], 'shop not in shops.json', e['shop']))
print(dict(kinds)); print(dict(stat))
print('problems', len(bad))
for x in bad[:int(sys.argv[1]) if len(sys.argv) > 1 else 60]: print(' ', x)
