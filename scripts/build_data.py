"""Preprocess OSM (Geofabrik) + RIS village population into static files for the game.

Usage: scripts/.venv/bin/python scripts/build_data.py
Inputs : data/raw/taiwan-latest.osm.pbf, data/raw/ris-village-113-p*.json
Outputs: public/data/taipei/{zones,roads,water,rail,meta}.json
"""
import glob
import json
import math
import os
import re
from collections import Counter, defaultdict

import osmium
import shapely
from shapely.geometry import shape
from shapely.strtree import STRtree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PBF = os.path.join(ROOT, 'data/raw/taiwan-latest.osm.pbf')
OUT = os.path.join(ROOT, 'public/data/taipei')
BBOX = (120.95, 24.60, 122.02, 25.31)  # lon0, lat0, lon1, lat1（臺北、新北、基隆、桃園完整範圍，含鄰近縣市陸地）
COUNTIES = ('臺北市', '新北市', '基隆市', '桃園市')
# 不同縣市有同名行政區（如中正區、中山區、信義區）時，以最近的縣市中心判定
COUNTY_CENTER = {'臺北市': (121.54, 25.06), '新北市': (121.50, 24.98),
                 '基隆市': (121.74, 25.13), '桃園市': (121.30, 24.97)}
MAP_CENTER = [121.45, 25.02]
JOBS_PER_PERSON = 0.5  # assumption: total jobs = 0.5 * population

KX = 111320 * math.cos(math.radians(25.05))
KY = 110540


def in_bbox(lon, lat):
    return BBOX[0] <= lon <= BBOX[2] and BBOX[1] <= lat <= BBOX[3]


def norm(s):
    return s.replace('臺', '台').strip()


# ---------- RIS village population ----------
def load_ris():
    pop = {}
    dup = set()
    dcounty = defaultdict(set)
    for p in sorted(glob.glob(os.path.join(ROOT, 'data/raw/ris-village-113-p*.json'))):
        for r in json.load(open(p))['responseData']:
            area = r['區域別']
            county = next((c for c in COUNTIES if area.startswith(c)), None)
            if not county:
                continue
            district = area[len(county):]
            total = sum(
                int(r[k] or 0)
                for k in r
                if k.endswith('_男') or k.endswith('_女')
            )
            dcounty[norm(district)].add(county)
            key = (county, norm(district), norm(r['村里名稱']))
            if key in pop:
                dup.add(key)
            pop[key] = (county, district, total)
    return pop, dup, dcounty


# ---------- pass 1: villages / districts ----------
def load_admin():
    wkb = osmium.geom.WKBFactory()
    districts, villages = [], []
    fp = osmium.FileProcessor(PBF).with_areas(osmium.filter.KeyFilter('boundary'))
    for o in fp:
        if not o.is_area() or o.tags.get('boundary') != 'administrative':
            continue
        lvl = o.tags.get('admin_level')
        if lvl not in ('7', '9'):
            continue
        name = o.tags.get('name', '')
        try:
            geom = shapely.from_wkb(wkb.create_multipolygon(o))
        except RuntimeError:
            continue
        c = geom.centroid
        if not in_bbox(c.x, c.y):
            continue
        (districts if lvl == '7' else villages).append((name, geom))
    return districts, villages


# ---------- pass 2: buildings, POIs, roads, rail ----------
BUILDING_FACTOR = {
    'residential': 0.02, 'apartments': 0.02, 'house': 0.02, 'detached': 0.02,
    'dormitory': 0.02, 'terrace': 0.02, 'semidetached_house': 0.02,
    'yes': 0.12,
    'commercial': 1.0, 'retail': 1.0, 'supermarket': 1.0, 'mall': 1.0,
    'office': 1.2, 'industrial': 0.35, 'factory': 0.35, 'warehouse': 0.35,
    'hotel': 0.5, 'hospital': 0.8, 'school': 0.7, 'university': 0.7,
    'college': 0.7, 'kindergarten': 0.7, 'public': 0.9, 'civic': 0.9,
    'government': 0.9, 'train_station': 0.5, 'transportation': 0.5,
}
DEFAULT_FACTOR = 0.1
DEFAULT_LEVELS = {'commercial': 5, 'retail': 3, 'office': 8, 'industrial': 2, 'yes': 3,
                  'apartments': 7, 'residential': 5}
POI_KEYS = ('shop', 'office', 'amenity', 'tourism')
POI_SKIP = {'bench', 'parking', 'parking_space', 'waste_basket', 'bicycle_parking',
            'shelter', 'toilets', 'drinking_water', 'post_box', 'recycling',
            'motorcycle_parking', 'vending_machine', 'telephone', 'clock', 'fountain'}
POI_AREA = 60.0
ROAD_CLASSES = {'motorway', 'trunk', 'primary', 'secondary',
                'motorway_link', 'trunk_link', 'primary_link'}


def ring_area_m2(nodes):
    pts = [(n.lon * KX, n.lat * KY) for n in nodes]
    s = 0.0
    for i in range(len(pts) - 1):
        s += pts[i][0] * pts[i + 1][1] - pts[i + 1][0] * pts[i][1]
    return abs(s) / 2


def scan():
    buildings = []  # (lon, lat, floor_area_weighted)
    pois = []
    roads = []
    rail_ways = []
    stations = []
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(
        osmium.filter.KeyFilter('building', 'shop', 'office', 'amenity', 'tourism',
                                'highway', 'railway', 'public_transport'))
    for o in fp:
        t = o.tags
        if o.is_node():
            loc = o.location
            if not loc.valid() or not in_bbox(loc.lon, loc.lat):
                continue
            if t.get('railway') == 'station' or (
                    t.get('public_transport') == 'station' and t.get('station') in ('subway', 'light_rail')):
                if t.get('station') in ('subway', 'light_rail') or t.get('railway') == 'station':
                    stations.append({'name': t.get('name', ''), 'lon': round(loc.lon, 5),
                                     'lat': round(loc.lat, 5), 'kind': t.get('station', 'rail'),
                                     'network': t.get('network', '')})
            if any(k in t and t[k] not in POI_SKIP for k in POI_KEYS):
                pois.append((loc.lon, loc.lat))
        elif o.is_way():
            try:
                nodes = [n for n in o.nodes if n.location.valid()]
            except osmium.InvalidLocationError:
                continue
            if len(nodes) < 2:
                continue
            c = nodes[0].location
            if not in_bbox(c.lon, c.lat):
                continue
            b = t.get('building')
            if b and b != 'no' and nodes[0].ref == nodes[-1].ref and len(nodes) >= 4:
                area = ring_area_m2([n.location for n in nodes])
                if area < 5 or area > 200000:
                    continue
                try:
                    levels = float(t.get('building:levels', ''))
                except ValueError:
                    levels = DEFAULT_LEVELS.get(b, 3)
                levels = min(max(levels, 1), 60)
                f = BUILDING_FACTOR.get(b, DEFAULT_FACTOR)
                cx = sum(n.location.lon for n in nodes) / len(nodes)
                cy = sum(n.location.lat for n in nodes) / len(nodes)
                buildings.append((cx, cy, area * levels * f))
                continue
            hw = t.get('highway')
            if hw in ROAD_CLASSES:
                pl = shapely.geometry.LineString([(n.location.lon, n.location.lat) for n in nodes]).simplify(0.00003)
                roads.append({'c': hw, 'p': [[round(x, 5), round(y, 5)] for x, y in pl.coords]})
                continue
            rw = t.get('railway')
            if rw in ('subway', 'light_rail', 'rail') and t.get('service') is None:
                rail_ways.append({'k': rw,
                                  'p': [[round(n.location.lon, 5), round(n.location.lat, 5)] for n in nodes]})
    return buildings, pois, roads, rail_ways, stations


# ---------- pass 3: water ----------
def scan_water():
    wkb = osmium.geom.WKBFactory()
    out = []
    fp = osmium.FileProcessor(PBF).with_areas(osmium.filter.KeyFilter('natural', 'waterway'))
    for o in fp:
        if not o.is_area():
            continue
        t = o.tags
        if t.get('natural') != 'water' and t.get('waterway') != 'riverbank':
            continue
        try:
            g = shapely.from_wkb(wkb.create_multipolygon(o))
        except RuntimeError:
            continue
        c = g.centroid
        if not in_bbox(c.x, c.y) or g.area * KX * KY < 20000:
            continue
        g = g.simplify(0.00005)
        if g.is_empty:
            continue
        out.append(shapely.geometry.mapping(g))
    return out


# ---------- pass 4: 土地利用（底圖著色） ----------
# 類別 → (最小面積 m²)；面積過小的塊在此縮放下看不到，略去以控制檔案大小
LANDCOVER = {
    'forest': ({('natural', 'wood'), ('landuse', 'forest'), ('natural', 'scrub')}, 30000),
    'green': ({('natural', 'grassland'), ('landuse', 'meadow'), ('natural', 'wetland')}, 30000),
    'farm': ({('landuse', 'farmland')}, 40000),
    'urban': ({('landuse', 'residential'), ('landuse', 'commercial'), ('landuse', 'industrial'),
               ('landuse', 'retail')}, 15000),
}


def scan_landcover():
    wkb = osmium.geom.WKBFactory()
    out = []
    fp = osmium.FileProcessor(PBF).with_areas(osmium.filter.KeyFilter('landuse', 'natural'))
    for o in fp:
        if not o.is_area():
            continue
        t = o.tags
        cls = next((c for c, (keys, _) in LANDCOVER.items()
                    if any(t.get(k) == v for k, v in keys)), None)
        if not cls:
            continue
        try:
            g = shapely.from_wkb(wkb.create_multipolygon(o))
        except RuntimeError:
            continue
        c = g.centroid
        if not in_bbox(c.x, c.y) or g.area * KX * KY < LANDCOVER[cls][1]:
            continue
        g = g.simplify(0.0003)
        if g.is_empty:
            continue
        out.append((cls, shapely.geometry.mapping(g)))
    return out


def round_geo(m):
    def r(c):
        if isinstance(c, (int, float)):
            return round(c, 5)
        return [r(x) for x in c]
    return {'type': m['type'], 'coordinates': r(m['coordinates'])}


def main():
    os.makedirs(OUT, exist_ok=True)
    pop, dup, dcounty = load_ris()
    print('RIS villages (雙北):', len(pop), 'dup keys:', len(dup))

    print('pass 1: admin boundaries')
    districts, villages = load_admin()
    print(' districts', len(districts), 'villages in bbox', len(villages))
    dtree = STRtree([g for _, g in districts])

    zones, unmatched = [], []
    for name, g in villages:
        c = g.centroid
        idx = dtree.query(c, predicate='within')
        dname = districts[int(idx[0])][0] if len(idx) else ''
        cands = dcounty.get(norm(dname), set())
        if not cands:
            unmatched.append((dname, name))
            continue
        county = min(cands, key=lambda k: (c.x - COUNTY_CENTER[k][0]) ** 2 + (c.y - COUNTY_CENTER[k][1]) ** 2)
        key = (county, norm(dname), norm(name))
        if key in dup or key not in pop:
            unmatched.append(key)
            continue
        county, district, p = pop[key]
        zones.append({'name': name, 'district': district, 'county': county,
                      'lon': c.x, 'lat': c.y, 'pop': p, 'geom': g})
    print(' matched zones', len(zones), 'unmatched', len(unmatched), unmatched[:8])

    print('pass 2: buildings / POIs / roads / rail')
    buildings, pois, roads, rail_ways, stations = scan()
    print(' buildings', len(buildings), 'pois', len(pois), 'roads', len(roads),
          'rail ways', len(rail_ways), 'stations', len(stations))

    # jobs weight per zone
    ztree = STRtree([z['geom'] for z in zones])
    wsum = [0.0] * len(zones)
    pts = shapely.points([(b[0], b[1]) for b in buildings])
    qi, zi = ztree.query(pts, predicate='within')
    for i, j in zip(qi, zi):
        wsum[j] += buildings[i][2]
    ppts = shapely.points(pois)
    qi, zi = ztree.query(ppts, predicate='within')
    for i, j in zip(qi, zi):
        wsum[j] += POI_AREA
    total_pop = sum(z['pop'] for z in zones)
    total_w = sum(wsum) or 1
    total_jobs = total_pop * JOBS_PER_PERSON
    for z, w in zip(zones, wsum):
        z['jobs'] = round(w / total_w * total_jobs)
    print(' total pop', total_pop, 'total jobs', round(total_jobs))

    print('pass 3: water')
    water = scan_water()
    print(' water polygons', len(water))

    print('pass 4: land (village union) / landcover')
    land = shapely.unary_union([g for _, g in villages]).buffer(0.0003).simplify(0.0004)
    cover = scan_landcover()
    print(' land parts', len(land.geoms) if hasattr(land, 'geoms') else 1, 'landcover', len(cover))

    zones_out = {
        'fields': ['name', 'district', 'lon', 'lat', 'pop', 'jobs'],
        'rows': [[z['name'], z['district'], round(z['lon'], 5), round(z['lat'], 5), z['pop'], z['jobs']]
                 for z in zones]
    }
    json.dump(zones_out, open(os.path.join(OUT, 'zones.json'), 'w'), ensure_ascii=False, separators=(',', ':'))

    def feat(g, props):
        return {'type': 'Feature', 'properties': props, 'geometry': g}

    json.dump({'type': 'FeatureCollection', 'features': [
        feat({'type': 'LineString', 'coordinates': r['p']}, {'c': r['c']}) for r in roads]},
        open(os.path.join(OUT, 'roads.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    json.dump({'type': 'FeatureCollection', 'features': [feat(round_geo(w), {}) for w in water]},
              open(os.path.join(OUT, 'water.json'), 'w'), separators=(',', ':'))
    json.dump({'type': 'FeatureCollection', 'features': [
        feat({'type': 'LineString', 'coordinates': r['p']}, {'k': r['k']}) for r in rail_ways]},
        open(os.path.join(OUT, 'rail.json'), 'w'), separators=(',', ':'))
    json.dump({'type': 'Feature', 'properties': {}, 'geometry': round_geo(shapely.geometry.mapping(land))},
              open(os.path.join(OUT, 'land.json'), 'w'), separators=(',', ':'))
    json.dump({'type': 'FeatureCollection', 'features': [feat(round_geo(g), {'c': c}) for c, g in cover]},
              open(os.path.join(OUT, 'landcover.json'), 'w'), separators=(',', ':'))
    json.dump(stations, open(os.path.join(OUT, 'stations.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    json.dump({
        'bbox': BBOX,
        'center': MAP_CENTER,
        'zones': len(zones), 'pop': total_pop, 'jobs': round(total_jobs),
        'jobsPerPerson': JOBS_PER_PERSON,
        'attribution': '© OpenStreetMap contributors (ODbL 1.0)；人口：內政部戶政司村里戶數及人口數（113 年）'
    }, open(os.path.join(OUT, 'meta.json'), 'w'), ensure_ascii=False, indent=1)
    for f in sorted(os.listdir(OUT)):
        print(f, os.path.getsize(os.path.join(OUT, f)) // 1024, 'KB')


if __name__ == '__main__':
    main()
