"""重建 roads.json（國道、快速道路、primary、secondary 與匝道，供底圖與自動規劃）與
tertiary.json（三級道路），兩者都帶估計路寬 w（見 road_width.py）。

Usage: scripts/.venv/bin/python scripts/build_roads.py
"""
import json
import os

import osmium

from build_data import in_bbox, OUT, PBF, ROAD_CLASSES
from road_width import road_record


def dump(name, records):
    feats = []
    for r in records:
        props = {'c': r['c']}
        if 'w' in r:
            props['w'] = r['w']
        feats.append({'type': 'Feature', 'properties': props,
                      'geometry': {'type': 'LineString', 'coordinates': r['p']}})
    json.dump({'type': 'FeatureCollection', 'features': feats},
              open(os.path.join(OUT, name), 'w'), ensure_ascii=False, separators=(',', ':'))
    print(name, len(feats), 'with width', sum('w' in r for r in records))


def main():
    records = []
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    for o in fp:
        if not o.is_way() or o.tags.get('highway') not in ROAD_CLASSES | {'tertiary'}:
            continue
        try:
            nodes = [(n.location.lon, n.location.lat) for n in o.nodes if n.location.valid()]
        except osmium.InvalidLocationError:
            continue
        if len(nodes) < 2 or not in_bbox(*nodes[0]):
            continue
        records.append(road_record(o.tags, nodes))
    dump('roads.json', [r for r in records if r['c'] != 'tertiary'])
    dump('tertiary.json', [r for r in records if r['c'] == 'tertiary'])


if __name__ == '__main__':
    main()
