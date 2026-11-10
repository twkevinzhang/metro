"""Rebuild place-name labels from OSM.

Usage: scripts/.venv/bin/python scripts/build_places.py   (run after build_labels.py and build_overlays.py)
Input : data/raw/taiwan-latest.osm.pbf, public/data/taipei/{zones,labels,landcover}.json
Output: public/data/taipei/labels.json（取代 places；k 為 'busy'、'area' 或 'place'）
  busy : 商圈名稱。商圈＝landcover.json 中 c='busy' 的黃色區塊。
         區塊內若有名稱含 商圈／商場／夜市／老街／商店街 的 OSM 節點或商業用地、市集、商場，
         全部列出（近距離、名稱實質相同者只留一筆）；沒有的區塊，改用區內最大的地名
         （suburb／neighbourhood／quarter > village > hamlet／locality，同級取周邊人口多者）。
  area : place=suburb/neighbourhood/quarter（地區名，例如天母、立農、加蚋子）
  place: place=village（t=1）、hamlet/locality/square（t=2）；t 決定地圖出現的縮放層級。
         同名取最高一級；800 m 內各里人口低於 3,000 的偏遠地名不輸出
已作為商圈名稱的地名，不再重複輸出為 area／place。
OSM 名稱中的英數字轉成全形，供本機中文字型繪製。
"""
import json
import os
import re

import osmium
import shapely
from shapely.geometry import Point, shape
from shapely.strtree import STRtree

from build_data import BBOX, KX, KY, PBF
from build_labels import dedup, fullwidth

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'public/data/taipei/labels.json')
NEAR_M = 1500
POP_RADIUS_M = 800
MIN_LOCAL_POP = 3000  # 周邊人口低於此值的偏遠小地名不輸出
COMMERCIAL_NAME = re.compile('商圈|商場|夜市|老街|商店街')
BUSY_PLACE = {'suburb', 'neighbourhood', 'quarter'}
LOCAL_TIER = {'village': 1, 'hamlet': 2, 'locality': 2, 'square': 2}
MAX_LEN = 9
NOISE_NAME = re.compile('導覽|接待|牌樓|指示|地圖|停車|服務|施工|工程')
BUSY_RANK = {'suburb': 0, 'neighbourhood': 0, 'quarter': 0, 'village': 1, 'hamlet': 2, 'locality': 2}
BUSY_NEAR_M = 400
ADMIN_SUFFIX = re.compile('[區鄉鎮市]$')


def inside(lon, lat):
    return BBOX[0] <= lon <= BBOX[2] and BBOX[1] <= lat <= BBOX[3]


def pop_fn():
    zones = json.load(open(os.path.join(ROOT, 'public/data/taipei/zones.json')))['rows']
    cell = 1000
    grid = {}
    for r in zones:
        x, y = r[2] * KX, r[3] * KY
        grid.setdefault((int(x // cell), int(y // cell)), []).append((x, y, r[4]))

    def pop(lon, lat):
        x, y = lon * KX, lat * KY
        s = 0
        for i in (-1, 0, 1):
            for j in (-1, 0, 1):
                for px, py, p in grid.get((int(x // cell) + i, int(y // cell) + j), ()):
                    if (px - x) ** 2 + (py - y) ** 2 <= POP_RADIUS_M ** 2:
                        s += p
        return s

    return pop


def clean_busy_name(name):
    name = re.sub(r'[（(][^）)]*[）)]', '', name).replace('觀光', '').replace('観光', '')
    return re.sub(r'\s+', ' ', name).strip()


def main():
    areas, local = [], []
    pool = []  # 所有地名節點，供沒有商業名稱的商圈取名
    commercial = []

    def put(out, name, lon, lat, k, t=None):
        if not name or len(name) > MAX_LEN or not inside(lon, lat):
            return
        out.append({'n': fullwidth(name), 'lon': round(lon, 5), 'lat': round(lat, 5), 'k': k, **({'t': t} if t else {})})

    wkb = osmium.geom.WKBFactory()
    fp = osmium.FileProcessor(PBF).with_locations().with_areas(
        osmium.filter.KeyFilter('place', 'landuse', 'amenity', 'tourism', 'shop'))
    for o in fp:
        tags = o.tags
        name = tags.get('name')
        if not name:
            continue
        if o.is_node():
            if not o.location.valid():
                continue
            lon, lat = o.location.lon, o.location.lat
            place = tags.get('place')
            if COMMERCIAL_NAME.search(name):
                ok = (place or tags.get('amenity') == 'marketplace' or tags.get('tourism') in ('attraction', 'information')
                      or tags.get('shop') in ('mall', 'department_store'))
                if ok:
                    commercial.append((name, lon, lat))
                continue
            if ' ' in name or chr(0x3000) in name or ADMIN_SUFFIX.search(name):
                continue
            if place in BUSY_PLACE:
                put(areas, name, lon, lat, 'area')
            elif place in LOCAL_TIER:
                put(local, name, lon, lat, 'place', LOCAL_TIER[place])
            if place in BUSY_RANK and inside(lon, lat) and not name.endswith('里'):
                pool.append((name, lon, lat, BUSY_RANK[place]))
        elif o.is_area() and COMMERCIAL_NAME.search(name):
            if not (tags.get('landuse') in ('retail', 'commercial') or tags.get('amenity') == 'marketplace'
                    or tags.get('shop') in ('mall', 'department_store')):
                continue
            try:
                c = shapely.from_wkb(wkb.create_multipolygon(o)).centroid
            except RuntimeError:
                continue
            commercial.append((name, c.x, c.y))

    pop = pop_fn()

    # 商圈：landcover 的黃色區塊
    lc = json.load(open(os.path.join(ROOT, 'public/data/taipei/landcover.json')))
    polys = [shape(f['geometry']) for f in lc['features'] if f['properties'].get('c') == 'busy']
    ctree = STRtree([Point(x, y) for _, x, y in commercial])
    ptree = STRtree([Point(x, y) for _, x, y, _ in pool])
    busy = []
    for poly in polys:
        found = [commercial[i] for i in ctree.query(poly, predicate='contains')]
        found = [(clean_busy_name(n), x, y) for n, x, y in found if not NOISE_NAME.search(n)]
        if found:
            busy.extend({'n': n, 'lon': x, 'lat': y} for n, x, y in found if n)
            continue
        cand = [pool[i] for i in ptree.query(poly, predicate='contains')]
        if cand:
            n, x, y, _ = min(cand, key=lambda c: (c[3], -pop(c[1], c[2])))
            busy.append({'n': n, 'lon': x, 'lat': y})
    # 近距離且名稱相同者只留一筆
    named = []
    for b in sorted(busy, key=lambda b: len(b['n'])):
        if any(q['n'] == b['n'] and abs(q['lon'] - b['lon']) * KX < BUSY_NEAR_M
               and abs(q['lat'] - b['lat']) * KY < BUSY_NEAR_M for q in named):
            continue
        named.append(b)
    busy = [{'n': fullwidth(b['n']), 'lon': round(b['lon'], 5), 'lat': round(b['lat'], 5), 'k': 'busy'}
            for b in named if len(b['n']) <= MAX_LEN + 3]

    areas = dedup(areas)
    # 同名時取最高一級：先放第一級（village），第二級同名且 NEAR_M 內者略過
    local.sort(key=lambda p: p['t'])
    kept = []
    for p in local:
        if any(q['n'] == p['n'] and abs(q['lon'] - p['lon']) * KX < NEAR_M
               and abs(q['lat'] - p['lat']) * KY < NEAR_M for q in areas + kept):
            continue
        kept.append(p)
    local = [p for p in kept if pop(p['lon'], p['lat']) >= MIN_LOCAL_POP]
    # 已是商圈名稱的地名不重複輸出
    def taken(p):
        return any(b['n'] == p['n'] and abs(b['lon'] - p['lon']) * KX < NEAR_M
                   and abs(b['lat'] - p['lat']) * KY < NEAR_M for b in busy)
    places = busy + [p for p in areas + local if not taken(p)]
    labels = json.load(open(OUT))
    labels['places'] = places
    json.dump(labels, open(OUT, 'w'), ensure_ascii=False, separators=(',', ':'))
    print('busy', len(busy), 'of', len(polys), 'polygons; area', sum(p['k'] == 'area' for p in places),
          'place', sum(p['k'] == 'place' for p in places), 'size KB', os.path.getsize(OUT) // 1024)


if __name__ == '__main__':
    main()
