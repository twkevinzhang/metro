"""Extract building footprints with estimated heights for 3D extrusion.

Usage: scripts/.venv/bin/python scripts/build_buildings.py
Input : data/raw/taiwan-latest.osm.pbf
Output: data/raw/buildings.ndjson  (one GeoJSON Feature per line; tiled by tile_buildings.mjs)

高度（公尺）優先序：OSM height 標籤 → building:levels × 3.2 → 依建物類型的預設值。
只處理單一路徑（way）的建物；以關聯（relation）建模的複雜建物目前略去。
"""
import json
import os
import re

import osmium

from build_data import BBOX, KX, KY, PBF, in_bbox

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'data/raw/buildings.ndjson')
LEVEL_M = 3.2
MIN_AREA_M2 = 30
MAX_AREA_M2 = 200000
MAX_H = 300
TYPE_H = {
    'house': 7, 'detached': 7, 'terrace': 9, 'semidetached_house': 8, 'residential': 12,
    'apartments': 20, 'dormitory': 15, 'commercial': 18, 'retail': 10, 'office': 36,
    'industrial': 9, 'warehouse': 8, 'factory': 9, 'hospital': 25, 'school': 12,
    'university': 15, 'public': 12, 'civic': 12, 'government': 15, 'hotel': 30,
    'church': 12, 'temple': 10, 'shed': 3, 'garage': 3, 'garages': 3, 'roof': 4,
    'service': 4, 'yes': 12,
}
DEFAULT_H = 10
NUM = re.compile(r'^\s*(\d+(?:\.\d+)?)')


def number(v):
    m = NUM.match(v or '')
    return float(m.group(1)) if m else None


def height(t):
    h = number(t.get('height'))
    if h:
        return h
    lv = number(t.get('building:levels'))
    if lv:
        return lv * LEVEL_M
    return TYPE_H.get(t.get('building'), DEFAULT_H)


def ring_area_m2(pts):
    s = 0.0
    for i in range(len(pts) - 1):
        s += pts[i][0] * KX * pts[i + 1][1] * KY - pts[i + 1][0] * KX * pts[i][1] * KY
    return abs(s) / 2


def main():
    n = 0
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('building'))
    with open(OUT, 'w') as out:
        for o in fp:
            if not o.is_way():
                continue
            b = o.tags.get('building')
            if not b or b == 'no':
                continue
            try:
                pts = [(n_.location.lon, n_.location.lat) for n_ in o.nodes if n_.location.valid()]
            except osmium.InvalidLocationError:
                continue
            if len(pts) < 4 or pts[0] != pts[-1] or not in_bbox(*pts[0]):
                continue
            area = ring_area_m2(pts)
            if area < MIN_AREA_M2 or area > MAX_AREA_M2:
                continue
            h = min(height(o.tags), MAX_H)
            ring = [[round(x, 5), round(y, 5)] for x, y in pts]
            out.write(json.dumps({'type': 'Feature', 'properties': {'h': round(h, 1)},
                                  'geometry': {'type': 'Polygon', 'coordinates': [ring]}},
                                 separators=(',', ':')) + '\n')
            n += 1
    print('buildings', n, 'size MB', round(os.path.getsize(OUT) / 1e6, 1), 'bbox', BBOX)


if __name__ == '__main__':
    main()
