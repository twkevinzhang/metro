"""Extract local streets for drawing on the base map.

Usage: scripts/.venv/bin/python scripts/build_streets.py
       node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/streets.ndjson public/tiles/s s 14
Input : data/raw/taiwan-latest.osm.pbf
Output: data/raw/streets.ndjson（每行一個 LineString，屬性 c：t = 三級道路，m = 其餘小街）

只收住宅街、未分類道路、生活街、行人專用道與三級道路；人行道、自行車道與巷內通道不畫，
否則畫面過於雜亂。主要道路（secondary 以上）已在 roads.json。
"""
import json
import os

import osmium
import shapely

from build_data import in_bbox, PBF

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'data/raw/streets.ndjson')
CLASS = {'tertiary': 't', 'tertiary_link': 't', 'residential': 'm', 'unclassified': 'm',
         'living_street': 'm', 'pedestrian': 'm'}
TOL = 1.0e-5


def main():
    n = 0
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    with open(OUT, 'w') as out:
        for o in fp:
            if not o.is_way():
                continue
            c = CLASS.get(o.tags.get('highway'))
            if not c:
                continue
            try:
                pts = [(x.location.lon, x.location.lat) for x in o.nodes if x.location.valid()]
            except osmium.InvalidLocationError:
                continue
            if len(pts) < 2 or not in_bbox(*pts[0]):
                continue
            line = shapely.simplify(shapely.LineString(pts), TOL)
            coords = [[round(x, 5), round(y, 5)] for x, y in line.coords]
            if len(coords) < 2:
                continue
            out.write(json.dumps({'type': 'Feature', 'properties': {'c': c},
                                  'geometry': {'type': 'LineString', 'coordinates': coords}},
                                 separators=(',', ':')) + '\n')
            n += 1
    print('streets', n, 'size MB', round(os.path.getsize(OUT) / 1e6, 1))


if __name__ == '__main__':
    main()
