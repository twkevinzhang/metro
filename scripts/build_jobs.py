"""Re-estimate each village's jobs (就業 + 就學 destinations) from registries instead of flat OSM POIs.

Usage: scripts/.venv/bin/python scripts/build_jobs.py   (run after build_data.py and build_districts.py)
Inputs : data/raw/biz/BGMOPEN1.csv    財政部全國營業（稅籍）登記資料，含地址、組織別
         data/raw/biz/moe_college.csv 教育部大專院校校別學生數（113 學年）
         data/raw/biz/moe_county.csv  教育部各級學校縣市別學生人數（113 學年）
         data/raw/taiwan-latest.osm.pbf（學校、醫院位置）
         public/data/taipei/{zones,districts}.json
Output : public/data/taipei/zones.json 的 jobs 欄（其餘欄不動，可重複執行）
  jobs = 就業人數估計 + 在學學生數
  就業 = 營業登記（依組織別估人數，同址第 6 家起只計 10%，以地址的縣市＋區＋里歸戶；無里名者按該區已歸戶比例分攤）
         ＋ 醫院人員（院區面積估計，單院上限 6,000），全體縮放到 人口 × JOBS_PER_PERSON
  就學 = 大專：教育部各校學生數對應 OSM 校地；幼兒園、國小、國中、高中職：各縣市學生數分配到該縣市同級 OSM 校地
稅籍資料不含公家機關、診所與多數學校，故學校與醫院另計；政府機關未計入（已含在縮放後的總量內）。
"""
import csv
import json
import os
import re
from collections import defaultdict

import numpy as np
import osmium
import shapely
from shapely.geometry import Polygon, shape
from shapely.strtree import STRtree

from build_data import COUNTIES, JOBS_PER_PERSON, KX, KY, PBF, load_admin, norm

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DATA = os.path.join(ROOT, 'public/data/taipei')
RAW = os.path.join(ROOT, 'data/raw/biz')
# 每個登記營業人的估計從業人數（假設值）
ORG_STAFF = {'股份有限公司': 8, '有限公司': 5, '本國公司設立之分公司': 8, '外國公司在台之分公司': 10,
             '外國公司在台之辦事處': 5, '合夥': 3, '有限合夥': 3, '獨資': 1.5, '合作社': 5, '其他': 3}
HOSPITAL_M2_PER_STAFF = 25.0  # 院區面積每 25 m² 一人
HOSPITAL_MAX_STAFF = 6000  # 單一醫院上限
SHARED_ADDR_FULL = 5  # 同一登記地址前 5 家全額計入，其餘以 10% 計（共享辦公與設籍用地址）
SCHOOL_AREA_CAP = 60000  # m²，超過者以此計，避免大校地獨吃名額
LEVELS = [('kg', re.compile('幼兒園|幼稚園|托兒')),
          ('elem', re.compile('國民小學|國小|小學')),
          ('jr', re.compile('國民中學|國中')),
          ('hs', re.compile('高級中學|高級中等|高中|高職|高工|高商|商工|工商|家商|農工|海事|工農|家政|中學|附中|女中'))]
COUNTY_COLS = {'kg': ['幼兒園[人]'], 'elem': ['國小[人]'], 'jr': ['國中[人]'],
               'hs': ['高級中等學校-普通科[人]', '高級中等學校-專業群科[人]', '高級中等學校-綜合高中[人]']}
COLLEGE_CODE = {'03 桃園市': '桃園市', '01 新北市': '新北市', '17 基隆市': '基隆市', '30 臺北市': '臺北市'}
ADDR = re.compile('^(' + '|'.join(COUNTIES) + r')(.{1,3}?[區鄉鎮市])([^\d０-９鄰路街段巷弄號大道]{1,5}?[里村])?')


def school_level(name):
    for k, pat in LEVELS:
        if pat.search(name):
            return k
    return None


def load_zones():
    zf = json.load(open(os.path.join(DATA, 'zones.json')))
    rows = zf['rows']
    dj = json.load(open(os.path.join(DATA, 'districts.json')))
    dgeoms = [(r[0], r[1], shapely.union_all([Polygon(p[0], p[1:]) for p in r[3]])) for r in dj['rows']]
    dtree = STRtree([g for _, _, g in dgeoms])
    _, villages = load_admin()
    by_key = {(norm(n), round(g.centroid.x, 5), round(g.centroid.y, 5)): g for n, g in villages}
    zones = []
    for i, r in enumerate(rows):
        pt = shapely.Point(r[2], r[3])
        j = dtree.query(pt, predicate='within')
        county = dgeoms[int(j[0])][0] if len(j) else None
        zones.append({'i': i, 'county': county, 'district': r[1], 'name': r[0], 'pop': r[4],
                      'geom': by_key.get((norm(r[0]), r[2], r[3]))})
    return zf, zones


def locate(zones):
    """OSM 點 → 里 index；先比里界，找不到就取最近的里中心。"""
    polys = [z['geom'] for z in zones if z['geom'] is not None]
    owner = [z['i'] for z in zones if z['geom'] is not None]
    tree = STRtree(polys)
    cx = np.array([z['geom'].centroid.x if z['geom'] is not None else 0 for z in zones])
    cy = np.array([z['geom'].centroid.y if z['geom'] is not None else 0 for z in zones])

    def f(x, y):
        h = tree.query(shapely.Point(x, y), predicate='within')
        if len(h):
            return owner[int(h[0])]
        d = (cx - x) ** 2 * KX ** 2 + (cy - y) ** 2 * KY ** 2
        return int(np.argmin(d)) if d.min() < 1500 ** 2 else None
    return f


def business(zones):
    key = {(z['county'], norm(z['district']), norm(z['name'])): z['i'] for z in zones}
    dist = defaultdict(list)
    for z in zones:
        dist[(z['county'], norm(z['district']))].append(z['i'])
    w = np.zeros(len(zones))
    pool = defaultdict(float)
    seen = defaultdict(int)
    n = hit = 0
    with open(os.path.join(RAW, 'BGMOPEN1.csv'), encoding='utf-8') as f:
        for r in csv.reader(f):
            m = ADDR.match(r[0])
            if not m:
                continue
            n += 1
            staff = ORG_STAFF.get(r[6], 3)
            seen[r[0]] += 1
            if seen[r[0]] > SHARED_ADDR_FULL:
                staff *= 0.1
            d = (m.group(1), norm(m.group(2)))
            i = key.get((d[0], d[1], norm(m.group(3)))) if m.group(3) else None
            if i is None:
                pool[d] += staff
            else:
                hit += 1
                w[i] += staff
    for d, v in pool.items():
        ids = dist.get(d, [])
        base = sum(w[i] for i in ids)
        for i in ids:
            w[i] += v * (w[i] / base if base else 1 / len(ids))
    print(' registry rows', n, 'matched to 里', hit, f'({hit / n:.0%})', 'headcount', round(w.sum()))
    return w


def osm_sites():
    wkb = osmium.geom.WKBFactory()
    out = []
    fp = osmium.FileProcessor(PBF).with_locations().with_areas(
        osmium.filter.KeyFilter('amenity', 'building'))
    for o in fp:
        t = o.tags
        a = t.get('amenity')
        if a not in ('school', 'kindergarten', 'college', 'university', 'hospital') or not t.get('name'):
            continue
        if o.is_area():
            try:
                g = shapely.from_wkb(wkb.create_multipolygon(o))
            except RuntimeError:
                continue
            c, area = g.centroid, g.area * KX * KY
        elif o.is_node() and o.location.valid():
            c, area = o.location, 0.0
            c = shapely.Point(c.lon, c.lat)
        else:
            continue
        out.append({'n': t['name'], 'a': a, 'x': c.x, 'y': c.y, 'area': area})
    return out


def dedupe(sites):
    """同名且 400 m 內只留面積最大者（校地與建物會重複標示）。"""
    keep = []
    for s in sorted(sites, key=lambda s: -s['area']):
        if any(k['n'] == s['n'] and abs(k['x'] - s['x']) * KX < 400 and abs(k['y'] - s['y']) * KY < 400 for k in keep):
            continue
        keep.append(s)
    return keep


def students(zones, sites, where):
    s = np.zeros(len(zones))
    county_of = lambda i: zones[i]['county']

    # 大專：校別學生數
    col = defaultdict(int)
    for r in csv.DictReader(open(os.path.join(RAW, 'moe_college.csv'), encoding='utf-8-sig')):
        if r['學年度'] == '113' and r['縣市名稱'] in COLLEGE_CODE:
            col[r['學校名稱']] += int(r['總計'] or 0)
    colleges = [x for x in sites if x['a'] in ('college', 'university')]
    matched = placed = 0
    for name, total in col.items():
        cand = [x for x in colleges if x['n'] == name or x['n'].startswith(name) or name.startswith(x['n'])]
        if not cand:
            continue
        matched += 1
        placed += total
        ws = [max(x['area'], 1000) for x in cand]
        for x, wt in zip(cand, ws):
            i = where(x['x'], x['y'])
            if i is not None:
                s[i] += total * wt / sum(ws)
    print(' colleges matched', matched, 'of', len(col), 'students placed', round(placed), 'of', sum(col.values()))

    # 幼兒園至高中職：縣市學生數 → 同級 OSM 校地
    cnt = {}
    for r in csv.DictReader(open(os.path.join(RAW, 'moe_county.csv'), encoding='utf-8-sig')):
        if r['學年度'] == '113':
            cnt[r['縣市別']] = r
    by = defaultdict(list)
    for x in sites:
        if x['a'] in ('school', 'kindergarten'):
            lv = school_level(x['n'])
            if lv:
                i = where(x['x'], x['y'])
                if i is not None:
                    by[(county_of(i), lv)].append((i, min(max(x['area'], 3000), SCHOOL_AREA_CAP)))
    for (county, lv), items in sorted(by.items(), key=lambda kv: str(kv[0])):
        if county not in cnt:
            continue
        total = sum(int(cnt[county][c]) for c in COUNTY_COLS[lv])
        tw = sum(wt for _, wt in items)
        for i, wt in items:
            s[i] += total * wt / tw
        print(f'  {county} {lv}: {len(items)} sites, {total} students')
    return s


def main():
    zf, zones = load_zones()
    where = locate(zones)
    print('business registry')
    bw = business(zones)
    sites = dedupe(osm_sites())
    print(' OSM sites', len(sites))

    hosp = np.zeros(len(zones))
    for x in sites:
        if x['a'] == 'hospital' and x['area'] >= 500:
            i = where(x['x'], x['y'])
            if i is not None:
                hosp[i] += min(x['area'] / HOSPITAL_M2_PER_STAFF, HOSPITAL_MAX_STAFF)
    print(' hospital staff estimate', round(hosp.sum()))

    stu = students(zones, sites, where)
    pop = np.array([z['pop'] for z in zones], dtype=float)
    work = bw + hosp
    work = work / work.sum() * pop.sum() * JOBS_PER_PERSON
    jobs = work + stu
    for z, j in zip(zones, jobs):
        zf['rows'][z['i']][5] = int(round(j))
    json.dump(zf, open(os.path.join(DATA, 'zones.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    print('workers', round(work.sum()), 'students', round(stu.sum()), 'jobs', round(jobs.sum()))
    top = np.argsort(-jobs)[:8]
    print('top:', [(zones[i]['district'], zones[i]['name'], round(jobs[i])) for i in top])


if __name__ == '__main__':
    main()
