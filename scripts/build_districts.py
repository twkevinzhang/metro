"""Build district boundaries (行政區界) for the area overview on the map.

Usage: scripts/.venv/bin/python scripts/build_districts.py
Input : data/raw/taiwan-latest.osm.pbf
Output: public/data/taipei/districts.json
  rows: [縣市, 區名, 面積 km², 多邊形]；多邊形為 [[環, ...], ...]，座標取小數 5 位並簡化
"""
import json
import os

import osmium
from shapely.geometry import MultiPolygon, shape
from shapely.ops import unary_union

from build_data import BBOX, COUNTIES, KX, KY, PBF

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'public/data/taipei/districts.json')
SIMPLIFY_DEG = 0.0003  # 約 30 m


def collect():
    counties, districts = {}, []
    fp = osmium.FileProcessor(PBF).with_locations().with_areas(
        osmium.filter.TagFilter(('boundary', 'administrative')))
    for o in fp:
        if not o.is_area():
            continue
        t = o.tags
        level, name = t.get('admin_level'), t.get('name')
        if not name or level not in ('4', '7') or (level == '7' and not name.endswith(('區', '鄉', '鎮', '市'))):
            continue
        try:
            geom = shape(json.loads(osmium.geom.GeoJSONFactory().create_multipolygon(o)))
        except Exception:
            continue
        if level == '4' and name in COUNTIES:
            counties.setdefault(name, []).append(geom)
        elif level == '7':
            districts.append((name, geom))
    return {k: unary_union(v) for k, v in counties.items()}, districts


def main():
    counties, districts = collect()
    rows = []
    for name, geom in districts:
        c = geom.representative_point()
        county = next((k for k, g in counties.items() if g.contains(c)), None)
        if county is None or not (BBOX[0] <= c.x <= BBOX[2] and BBOX[1] <= c.y <= BBOX[3]):
            continue
        geom = geom.simplify(SIMPLIFY_DEG, preserve_topology=True)
        polys = list(geom.geoms) if isinstance(geom, MultiPolygon) else [geom]
        # 面積：以公尺座標估算
        area = sum(
            abs(__import__('shapely').affinity.scale(p, KX, KY, origin=(0, 0)).area) for p in polys
        ) / 1e6
        rings = [
            [[[round(x, 5), round(y, 5)] for x, y in ring.coords]
             for ring in [p.exterior, *p.interiors]]
            for p in polys
        ]
        rows.append([county, name, round(area, 2), rings])
    rows.sort(key=lambda r: (r[0], r[1]))
    json.dump({'fields': ['county', 'name', 'areaKm2', 'polygons'], 'rows': rows},
              open(OUT, 'w'), ensure_ascii=False, separators=(',', ':'))
    print(len(rows), 'districts', os.path.getsize(OUT) // 1024, 'KB')


if __name__ == '__main__':
    main()
