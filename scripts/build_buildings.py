"""Extract building footprints with estimated heights and resident counts.

Usage: scripts/.venv/bin/python scripts/build_buildings.py
Input : data/raw/taiwan-latest.osm.pbf
Output: data/raw/buildings.ndjson  (one GeoJSON Feature per line; tiled by tile_features.mjs)
        屬性 h＝高度（m）、p＝估計居住人數、j＝估計就業人數（稅籍登記依地址落在該建物內者加總，> 0 才輸出）

高度（公尺）優先序：OSM height 標籤 → building:levels × 3.2 → 依建物類型的預設值。
只處理單一路徑（way）的建物；以關聯（relation）建模的複雜建物目前略去。
就業：data/raw/workplaces.json（build_workplaces.py 以稅籍地址比對 OSM 門牌點得到的座標與人數），
落在建物足跡內（或 12 m 內最近者）的點加總成 j。j ≥ 20 視為工作場所：不分配居住人口，畫面以橘紅色呈現。
人口：每個里的戶政人口，依「足跡面積 × 樓層數（高度 ÷ 3.2）」分配給該里內的住宅類建物（排除工作場所）；
里內沒有任何住宅可用的建物時改分配給全部建物。
"""
import json
import os
import re

import osmium
import shapely
from shapely.strtree import STRtree

from build_data import BBOX, KX, KY, PBF, in_bbox, load_zones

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
WORKPLACE_MIN_JOBS = 20  # 建物內估計就業人數達此值視為工作場所
SNAP_DEG = 0.0001  # 約 11 m：門牌點落在建物外時，歸給最近的建物
NON_RESIDENT = {'commercial', 'retail', 'office', 'industrial', 'warehouse', 'factory', 'hospital', 'school',
                'university', 'public', 'civic', 'government', 'hotel', 'church', 'temple', 'shed', 'garage',
                'garages', 'roof', 'service', 'kindergarten', 'train_station', 'transportation', 'parking',
                'carport', 'greenhouse', 'barn', 'farm_auxiliary', 'stable', 'cowshed', 'sty', 'hut', 'cabin',
                'supermarket', 'mall', 'sports_hall', 'stadium', 'grandstand', 'museum', 'theatre', 'hangar',
                'storage_tank', 'silo', 'construction', 'ruins', 'bunker', 'tower', 'bridge', 'toilets',
                'kiosk', 'pavilion', 'gatehouse', 'chapel', 'mosque', 'shrine', 'temple', 'cathedral'}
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
    zones, _ = load_zones()
    ztree = STRtree([z['geom'] for z in zones])
    feats = []  # (ring, h, building, area)
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('building'))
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
        feats.append(([[round(x, 5), round(y, 5)] for x, y in pts], h, b, area))

    # 稅籍登記（已轉成座標）落入建物 → 建物就業人數
    polys = shapely.polygons([shapely.linearrings(f[0]) for f in feats])
    btree = STRtree(polys)
    wp = json.load(open(os.path.join(ROOT, 'data/raw/workplaces.json')))
    wpts = shapely.points([(x, y) for x, y, _ in wp])
    jobs = [0.0] * len(feats)
    qi, bi = btree.query(wpts, predicate='within')
    placed = set()
    for i, b in zip(qi, bi):
        if int(i) in placed:
            continue
        placed.add(int(i))
        jobs[int(b)] += wp[int(i)][2]
    rest = [i for i in range(len(wp)) if i not in placed]
    if rest:
        qi, bi = btree.query_nearest(wpts[rest], max_distance=SNAP_DEG, all_matches=False)
        for i, b in zip(qi, bi):
            jobs[int(b)] += wp[rest[int(i)]][2]
    print('workplace points', len(wp), 'inside', len(placed), 'jobs placed', round(sum(jobs)))

    # 里人口依住宅類建物樓地板面積分配（工作場所不分配）
    cent = shapely.points([(sum(p[0] for p in f[0]) / len(f[0]), sum(p[1] for p in f[0]) / len(f[0])) for f in feats])
    qi, zi = ztree.query(cent, predicate='within')
    zone_of = {}
    for i, j in zip(qi, zi):
        zone_of.setdefault(int(i), int(j))
    wres = [0.0] * len(zones)
    wall = [0.0] * len(zones)
    weight = []
    resident = []
    for i, (_, h, b, area) in enumerate(feats):
        w = area * max(1.0, h / LEVEL_M)
        weight.append(w)
        ok = b not in NON_RESIDENT and jobs[i] < WORKPLACE_MIN_JOBS
        resident.append(ok)
        j = zone_of.get(i)
        if j is None:
            continue
        wall[j] += w
        if ok:
            wres[j] += w

    n = 0
    with open(OUT, 'w') as out:
        for i, (ring, h, b, _) in enumerate(feats):
            j = zone_of.get(i)
            people = 0
            if j is not None:
                if wres[j] > 0:
                    people = zones[j]['pop'] * weight[i] / wres[j] if resident[i] else 0
                elif wall[j] > 0:
                    people = zones[j]['pop'] * weight[i] / wall[j]
            props = {'h': round(h, 1), 'p': round(people)}
            if jobs[i] >= 1:
                props['j'] = round(jobs[i])
            out.write(json.dumps({'type': 'Feature', 'properties': props,
                                  'geometry': {'type': 'Polygon', 'coordinates': [ring]}},
                                 separators=(',', ':')) + '\n')
            n += 1
    print('buildings', n, 'size MB', round(os.path.getsize(OUT) / 1e6, 1), 'bbox', BBOX)


if __name__ == '__main__':
    main()
