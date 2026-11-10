"""Locate registered businesses (稅籍登記) on the map by their address, for per-building jobs.

Usage: scripts/.venv/bin/python scripts/build_workplaces.py   (run after build_jobs.py; before build_buildings.py)
Inputs : data/raw/biz/BGMOPEN1.csv  財政部全國營業（稅籍）登記資料（含地址、組織別）
         data/raw/taiwan-latest.osm.pbf  OSM 的門牌點（addr:full 或 addr:street＋addr:housenumber）
         public/data/taipei/zones.json   各里就業人數（build_jobs.py 的結果）
Output : data/raw/workplaces.json  [[lon, lat, 估計就業人數], ...]
地址 → 座標：以「縣市＋區＋路街＋門牌號」比對 OSM 門牌點（樓層與里、鄰略去）；比對不到的登記不輸出，
  該區的就業人數仍由 build_jobs.py 以里為單位計入。
人數：每家登記營業人依組織別估計從業人數（沿用 build_jobs.py 的假設與同址折減），再依行政區縮放，
  使「該區所有登記營業人」的合計等於該區 zones.json 的就業人數；因此逐棟數字加總會低於區總數，差額為比對不到的部分。
"""
import csv
import json
import os
import re
from collections import defaultdict

import osmium

from build_data import BBOX, COUNTIES, PBF, norm
from build_jobs import ORG_STAFF, SHARED_ADDR_FULL, load_zones

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RAW = os.path.join(ROOT, 'data/raw')
OUT = os.path.join(RAW, 'workplaces.json')

HALF = str.maketrans('０１２３４５６７８９－―–—‐−', '0123456789------')
CITY = '|'.join(COUNTIES + ('台北市', '台中市', '台南市'))
ADDR = re.compile(r'(' + CITY + r')(.{1,3}?[區鄉鎮市])(?:[^\d路街段巷弄號]{1,4}?[里村])?(?:\d+鄰)?(.*?)(\d+(?:[-之]\d+)?)號')


def key_of(addr):
    """地址 → (縣市, 區, 路街, 門牌)；無法解析回傳 None。"""
    m = ADDR.search(addr.translate(HALF))
    if not m:
        return None
    city, dist, street, num = m.groups()
    street = re.sub(r'\d+鄰', '', street)
    street = re.sub(r'[^一-鿿\d]', '', street).replace('台', '臺')
    street = re.sub(r'(\d)段', lambda m: '一二三四五六七八九'[int(m.group(1)) - 1] + '段' if m.group(1) != '0' else '0段', street)  # 稅籍寫「５段」，OSM 寫「五段」
    if re.match(r'^.{1,4}?里.+[路街道]', street):
        street = re.sub(r'^.{0,4}?里(?=.{2,}[路街道段])', '', street)
    return city.replace('台', '臺'), norm(dist), street, num.replace('之', '-')


def address_points():
    idx = {}
    fp = osmium.FileProcessor(PBF).with_locations()
    for o in fp:
        if not o.is_node() or not o.location.valid():
            continue
        t = o.tags
        if 'addr:full' not in t and 'addr:housenumber' not in t:
            continue
        lon, lat = o.location.lon, o.location.lat
        if not (BBOX[0] <= lon <= BBOX[2] and BBOX[1] <= lat <= BBOX[3]):
            continue
        a = t.get('addr:full')
        if not a and 'addr:street' in t:
            a = f"{t.get('addr:city', '')}{t.get('addr:district', '')}{t['addr:street']}{t['addr:housenumber']}號"
        k = key_of(a) if a else None
        if k and k not in idx:
            idx[k] = (round(lon, 6), round(lat, 6))
    return idx


def main():
    print('pass 1: OSM address points')
    idx = address_points()
    print(' address keys', len(idx))

    zf, zones = load_zones()
    zone_jobs = defaultdict(float)
    for z in zones:
        zone_jobs[(z['county'], norm(z['district']))] += zf['rows'][z['i']][5]

    print('pass 2: registry')
    seen = defaultdict(int)
    raw_total = defaultdict(float)  # 區內所有登記營業人的估計人數
    located = []  # (區鍵, lon, lat, 估計人數)
    n = 0
    with open(os.path.join(RAW, 'biz/BGMOPEN1.csv'), encoding='utf-8') as f:
        for r in csv.reader(f):
            k = key_of(r[0])
            if not k or k[0] not in COUNTIES:
                continue
            n += 1
            staff = ORG_STAFF.get(r[6], 3)
            seen[r[0]] += 1
            if seen[r[0]] > SHARED_ADDR_FULL:
                staff *= 0.1
            d = (k[0], k[1])
            raw_total[d] += staff
            p = idx.get(k)
            if p:
                located.append((d, p[0], p[1], staff))
    print(' rows', n, 'located', len(located), f'({len(located) / n:.0%})')

    merged = defaultdict(float)
    for d, x, y, s in located:
        scale = zone_jobs[d] / raw_total[d] if raw_total[d] else 0
        merged[(x, y)] += s * scale
    out = [[x, y, round(v, 1)] for (x, y), v in merged.items()]
    json.dump(out, open(OUT, 'w'), separators=(',', ':'))
    print(' points', len(out), 'jobs', round(sum(p[2] for p in out)), 'of', round(sum(zone_jobs.values())))


if __name__ == '__main__':
    main()
