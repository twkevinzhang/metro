"""Extract street-tree positions from Taipei sidewalk tree-pit polygons.

Usage: scripts/.venv/bin/python scripts/build_trees.py
Input : data/raw/tree_pits.json  (臺北市人行道固定設施物_樹穴, EPSG:3826, data.gov.tw/dataset/134908)
Output: public/data/taipei/trees.json  ([lon, lat] 展平成一維陣列，小數 5 位約 1 m)

只取 Name=樹穴 的質心；花圃不是樹。
"""
import json
import os

from pyproj import Transformer

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, 'data/raw/tree_pits.json')
OUT = os.path.join(ROOT, 'public/data/taipei/trees.json')

tf = Transformer.from_crs(3826, 4326, always_xy=True)
with open(SRC, encoding='utf-8') as f:
    feats = json.load(f)['features']

seen = set()
flat = []
for ft in feats:
    p = ft['properties']
    if p.get('Name') != '樹穴':
        continue
    lon, lat = tf.transform(p['X_3826'], p['Y_3826'])
    key = (round(lon, 5), round(lat, 5))
    if key in seen:
        continue
    seen.add(key)
    flat += key

with open(OUT, 'w') as f:
    json.dump(flat, f, separators=(',', ':'))
print(len(flat) // 2, 'trees', os.path.getsize(OUT), 'bytes')
