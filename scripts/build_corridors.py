"""由 roads.json 與 tertiary.json 產生 corridors.json：並排道路（邊緣空隙 ≤ 3.5 m）合併成單一中心線，
供軌道自動規劃與設站使用（合併規則見 road_merge.py）。底圖仍用原本的 roads.json。

Usage: scripts/.venv/bin/python scripts/build_corridors.py   （需先執行 build_roads.py）
"""
import json
import os

import osmium

from build_data import in_bbox, PBF, ROAD_CLASSES
from road_merge import merge

OUT = os.path.join(os.path.dirname(__file__), '..', 'public', 'data', 'taipei')


def way_names():
    """依 build_roads.py 的篩選與順序列出每條道路的路名，與 roads.json、tertiary.json 逐筆對應"""
    out = {'roads': [], 'tertiary': []}
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    for o in fp:
        hw = o.tags.get('highway') if o.is_way() else None
        if hw not in ROAD_CLASSES | {'tertiary'}:
            continue
        try:
            nodes = [n for n in o.nodes if n.location.valid()]
        except osmium.InvalidLocationError:
            continue
        if len(nodes) < 2 or not in_bbox(nodes[0].location.lon, nodes[0].location.lat):
            continue
        out['tertiary' if hw == 'tertiary' else 'roads'].append(o.tags.get('name', ''))
    return out


def main():
    names = way_names()
    recs = []
    for name in ('roads', 'tertiary'):
        feats = json.load(open(os.path.join(OUT, name + '.json')))['features']
        assert len(feats) == len(names[name]), f'{name}.json 與 OSM 篩選結果筆數不符，請先重跑 build_roads.py'
        for f, n in zip(feats, names[name]):
            p = f['properties']
            recs.append({'c': p['c'], 'w': p.get('w'), 'p': f['geometry']['coordinates'], 'n': n})
    out, merged = merge(recs)
    feats = [{'type': 'Feature', 'properties': {'c': r['c'], 'w': r['w']},
              'geometry': {'type': 'LineString', 'coordinates': r['p']}} for r in out]
    path = os.path.join(OUT, 'corridors.json')
    json.dump({'type': 'FeatureCollection', 'features': feats}, open(path, 'w'),
              ensure_ascii=False, separators=(',', ':'))
    print('corridors.json', len(feats), 'merged points', merged, round(os.path.getsize(path) / 1e6, 1), 'MB')


if __name__ == '__main__':
    main()
