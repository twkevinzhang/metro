"""Build map labels (districts, areas, parks, sights) for the base map.

Usage: scripts/.venv/bin/python scripts/build_labels.py
Inputs : data/raw/taiwan-latest.osm.pbf, data/raw/ris-village-113-p*.json,
         public/data/taipei/zones.json (from build_data.py)
Output : public/data/taipei/labels.json
  districts: 行政區（人口為戶政司各里加總）；中心點為里人口加權中心
  places   : OSM place=suburb/neighbourhood/quarter
  pois     : 公園、博物館、景點（r=1 較大或較知名，r=2 其餘）
OSM 名稱中的英數字轉成全形，供 MapLibre 以本機中文字型繪製（不需字型檔）。
"""
import json
import os
from collections import defaultdict

import osmium

from build_data import BBOX, COUNTY_CENTER, KX, KY, PBF, load_ris, norm

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'public/data/taipei/labels.json')
PARK_MIN_M2 = 30000
PARK_BIG_M2 = 120000
DEDUP_M = 400
MAX_POIS = 1500


def fullwidth(s):
    return ''.join(
        chr(ord(c) + 0xFEE0) if '!' <= c <= '~' else ('　' if c == ' ' else c) for c in s
    )


def inside(lon, lat):
    return BBOX[0] <= lon <= BBOX[2] and BBOX[1] <= lat <= BBOX[3]


def ring_area_m2(pts):
    s = 0.0
    for i in range(len(pts) - 1):
        s += pts[i][0] * pts[i + 1][1] - pts[i + 1][0] * pts[i][1]
    return abs(s) / 2


def districts():
    pop, _, dcounty = load_ris()
    totals = defaultdict(int)
    for (county, district, _), (_, _, p) in pop.items():
        totals[(county, district)] += p
    zones = json.load(open(os.path.join(ROOT, 'public/data/taipei/zones.json')))['rows']
    acc = defaultdict(lambda: [0.0, 0.0, 0.0])
    for name, district, lon, lat, p, _ in zones:
        cands = dcounty.get(norm(district), set())
        if not cands:
            continue
        county = min(cands, key=lambda k: (lon - COUNTY_CENTER[k][0]) ** 2 + (lat - COUNTY_CENTER[k][1]) ** 2)
        a = acc[(county, norm(district))]
        a[0] += lon * p
        a[1] += lat * p
        a[2] += p
    out = []
    for (county, district), (sx, sy, sp) in acc.items():
        if sp <= 0:
            continue
        out.append({'n': district, 'lon': round(sx / sp, 5), 'lat': round(sy / sp, 5),
                    'pop': totals.get((county, district), round(sp))})
    return out


def scan():
    places, pois = [], []
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(
        osmium.filter.KeyFilter('place', 'tourism', 'leisure'))
    for o in fp:
        t = o.tags
        name = t.get('name')
        if not name:
            continue
        if o.is_node():
            lon, lat = o.location.lon, o.location.lat
            if not o.location.valid() or not inside(lon, lat):
                continue
            if t.get('place') in ('suburb', 'neighbourhood', 'quarter') and not name.endswith(('區', '鄉', '鎮', '市')):
                places.append({'n': fullwidth(name), 'lon': round(lon, 5), 'lat': round(lat, 5)})
            tour = t.get('tourism')
            if tour in ('museum', 'gallery', 'zoo', 'theme_park'):
                pois.append({'n': fullwidth(name), 'lon': round(lon, 5), 'lat': round(lat, 5), 'k': 'museum', 'r': 2})
            elif tour == 'attraction':
                pois.append({'n': fullwidth(name), 'lon': round(lon, 5), 'lat': round(lat, 5), 'k': 'sight', 'r': 2})
        elif o.is_way():
            if t.get('leisure') != 'park':
                continue
            try:
                nodes = [n for n in o.nodes if n.location.valid()]
            except osmium.InvalidLocationError:
                continue
            if len(nodes) < 4 or nodes[0].ref != nodes[-1].ref:
                continue
            lon = sum(n.location.lon for n in nodes) / len(nodes)
            lat = sum(n.location.lat for n in nodes) / len(nodes)
            if not inside(lon, lat):
                continue
            area = ring_area_m2([(n.location.lon * KX, n.location.lat * KY) for n in nodes])
            if area < PARK_MIN_M2:
                continue
            pois.append({'n': fullwidth(name), 'lon': round(lon, 5), 'lat': round(lat, 5), 'k': 'park',
                         'r': 1 if area >= PARK_BIG_M2 else 2, 'a': round(area)})
    return places, pois


def dedup(items):
    seen, out = [], []
    for it in items:
        if any(s['n'] == it['n'] and abs(s['lon'] - it['lon']) * KX < DEDUP_M
               and abs(s['lat'] - it['lat']) * KY < DEDUP_M for s in seen):
            continue
        seen.append(it)
        out.append(it)
    return out


def main():
    d = districts()
    places, pois = scan()
    places = dedup(places)
    pois = dedup(pois)
    pois.sort(key=lambda p: (p['r'], -p.get('a', 0)))
    pois = pois[:MAX_POIS]
    for p in pois:
        p.pop('a', None)
    json.dump({'districts': d, 'places': places, 'pois': pois}, open(OUT, 'w'),
              ensure_ascii=False, separators=(',', ':'))
    print('districts', len(d), 'places', len(places), 'pois', len(pois),
          {k: sum(1 for p in pois if p['k'] == k) for k in ('park', 'museum', 'sight')},
          'size KB', os.path.getsize(OUT) // 1024)


if __name__ == '__main__':
    main()
