"""Build 3D tree geometry (NDJSON) from street-tree pits and park-tree tops.

Usage: scripts/.venv/bin/python scripts/build_trees.py
       TILE_BBOX=121.45,24.96,121.67,25.21 TILE_EXTENT=8192 TILE_TOLERANCE=0 \
         node scripts/tile_features.mjs data/raw/trees.ndjson public/tiles/t t 15
Input : data/raw/tree_pits.json   臺北市人行道固定設施物_樹穴（EPSG:3826，data.gov.tw/dataset/134908）
        data/raw/park_trees.json  build_park_trees.py 的輸出（[lon, lat, 高度 m] 展平）
Output: data/raw/trees.ndjson     每株 4 個 GeoJSON Polygon（樹幹＋三層樹冠），屬性 b 底、t 頂（公尺）、c 顏色

只取 Name=樹穴 的質心；花圃不是樹。街樹大小以座標雜湊在 ±15% 內變化，公園樹依偵測高度縮放。
"""
import json
import math
import os

from pyproj import Transformer

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PITS = os.path.join(ROOT, 'data/raw/tree_pits.json')
PARK = os.path.join(ROOT, 'data/raw/park_trees.json')
OUT = os.path.join(ROOT, 'data/raw/trees.ndjson')

# 半徑 r、底 b、頂 t（公尺）、顏色 c、邊數 n：樹幹加三層由寬到窄的樹冠
PARTS = [
    (0.3, 0.0, 2.2, '#5e5145', 4),
    (2.7, 2.2, 4.8, '#5c785f', 8),
    (2.0, 4.8, 6.8, '#6f8c71', 8),
    (1.2, 6.8, 8.2, '#819e82', 8),
]
D_LAT = 1 / 111320
D_LON = D_LAT / math.cos(math.radians(25.05))
RINGS = [
    [(math.cos(2 * math.pi * k / n) * r * D_LON, math.sin(2 * math.pi * k / n) * r * D_LAT) for k in range(n)]
    for r, _, _, _, n in PARTS
]


def emit(f, lon, lat, s):
    for (r, b, t, c, _), ring in zip(PARTS, RINGS):
        pts = [[round(lon + x * s, 7), round(lat + y * s, 7)] for x, y in ring]
        pts.append(pts[0])
        f.write(json.dumps({
            'type': 'Feature',
            'properties': {'b': round(b * s, 2), 't': round(t * s, 2), 'c': c},
            'geometry': {'type': 'Polygon', 'coordinates': [pts]},
        }, separators=(',', ':')) + '\n')


tf = Transformer.from_crs(3826, 4326, always_xy=True)
with open(PITS, encoding='utf-8') as f:
    pits = json.load(f)['features']
with open(PARK) as f:
    park = json.load(f)

seen = set()
n_street = n_park = 0
with open(OUT, 'w') as out:
    for ft in pits:
        p = ft['properties']
        if p.get('Name') != '樹穴':
            continue
        lon, lat = tf.transform(p['X_3826'], p['Y_3826'])
        key = (round(lon, 5), round(lat, 5))
        if key in seen:
            continue
        seen.add(key)
        h = ((n_street * 2 * 2654435761) & 0xFFFFFFFF) / 4294967296
        emit(out, key[0], key[1], 0.85 + 0.3 * h)
        n_street += 1
    for i in range(0, len(park), 3):
        emit(out, park[i], park[i + 1], min(1.6, max(0.7, park[i + 2] / 8)))
        n_park += 1
print(n_street, 'street trees,', n_park, 'park trees')
