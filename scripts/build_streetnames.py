"""Extract named streets for road-name labels on the base map.

Usage: scripts/.venv/bin/python scripts/build_streetnames.py
       node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/streetnames.ndjson public/tiles/n n 14
Input : data/raw/taiwan-latest.osm.pbf
Output: data/raw/streetnames.ndjson（每行一個 LineString，屬性 n：路名，k：層級）
  k = r：主要道路與三級道路（路名）
      s：其餘有名稱的街道（街名）
      a：名稱含巷、弄（巷名）
與 build_streets.py 相同，只收會畫在底圖上的道路類型，避免標籤沒有對應的線。
OSM 名稱中的英數字轉成全形，供 MapLibre 以本機中文字型繪製。
"""
import json
import os

import osmium
import shapely

from build_data import in_bbox, PBF
from build_labels import fullwidth

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'data/raw/streetnames.ndjson')
MAIN = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary'}
LOCAL = {'residential', 'unclassified', 'living_street', 'pedestrian'}
TOL = 1.0e-5


def main():
    n = 0
    counts = {'r': 0, 's': 0, 'a': 0}
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    with open(OUT, 'w') as out:
        for o in fp:
            if not o.is_way():
                continue
            hw = o.tags.get('highway')
            name = o.tags.get('name')
            if not name or (hw not in MAIN and hw not in LOCAL):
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
            k = 'a' if name.endswith(('巷', '弄')) else ('r' if hw in MAIN else 's')
            counts[k] += 1
            out.write(json.dumps({'type': 'Feature', 'properties': {'n': fullwidth(name), 'k': k},
                                  'geometry': {'type': 'LineString', 'coordinates': coords}},
                                 ensure_ascii=False, separators=(',', ':')) + '\n')
            n += 1
    print('named streets', n, counts, 'size MB', round(os.path.getsize(OUT) / 1e6, 1))


if __name__ == '__main__':
    main()
