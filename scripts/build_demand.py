"""Build demand points (HSR, TRA, airport, port) from public ridership statistics.

Usage: scripts/.venv/bin/python scripts/build_demand.py
Inputs : data/raw/{hsr-motc.txt, tra-<year>.json, airport-latest.bin, port.csv},
         public/data/taipei/stations.json (from build_data.py)
Output : public/data/taipei/demand.json  (points inside BBOX only, pax = persons/day, in + out)
"""
import csv
import json
import os
import re
import xml.etree.ElementTree as ET
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RAW = os.path.join(ROOT, 'data/raw')
OUT = os.path.join(ROOT, 'public/data/taipei')
from build_data import BBOX  # noqa: E402  與地圖資料共用同一範圍
TRA_INTERCITY_SHARE = 0.3  # 其餘視為通勤，已由人口模型產生
PRE_COVID = (2016, 2017, 2018, 2019)
POST_COVID = (2023, 2024, 2025)


def norm(s):
    return s.replace('臺', '台').strip()


def inside(lon, lat):
    return BBOX[0] <= lon <= BBOX[2] and BBOX[1] <= lat <= BBOX[3]


def avg(vals):
    return sum(vals) / len(vals)


# ---------- HSR: MOTC 表 2-9（萬人次，進站 + 出站） ----------
def load_hsr():
    # 表 2-9 分兩張：第一張為總計、南港、臺北、板橋；續表為桃園、新竹、苗栗、臺中…
    tables = [{}, {}]
    for line in open(os.path.join(RAW, 'hsr-motc.txt'), encoding='utf-8'):
        m = re.match(r'^\s*\d{3}年\s+(\d{4})\s+(.*)$', line)
        if not m:
            continue
        nums = [None if x in ('－', '-') else int(x.replace(',', '')) for x in m.group(2).split()]
        year = int(m.group(1))
        if len(nums) < 8:
            continue
        for t in tables:
            if year not in t:  # 同一年份第一次出現在第一張，第二次在續表
                t[year] = nums
                break
    cols = {'南港': (0, 2, 3), '台北': (0, 4, 5), '板橋': (0, 6, 7), '桃園': (1, 0, 1)}  # (表, 進站欄, 出站欄)
    out = {}
    for name, (ti, a, b) in cols.items():
        t = tables[ti]
        use = [y for y in t if y in PRE_COVID + POST_COVID and y != 2016 and None not in (t[y][a], t[y][b])]
        out[name] = (avg([(t[y][a] + t[y][b]) * 10000 / 365 for y in use]), sorted(use))
    return out


# ---------- TRA: Wikimedia Commons 轉錄（人次，上車 + 下車） ----------
def load_tra():
    per = {}
    years = []
    for y in PRE_COVID + POST_COVID:
        p = os.path.join(RAW, f'tra-{y}.json')
        if not os.path.exists(p) or y == 2016:
            continue
        rows = json.load(open(p))['jsondata']['data']
        years.append(y)
        for r in rows:
            if r[0] and r[1]:
                per.setdefault(norm(r[1]), []).append((r[2] + r[3]) / 365)
    return {k: avg(v) for k, v in per.items()}, years


# ---------- 機場：民航局表 3 ODS ----------
def load_airport():
    T = '{urn:oasis:names:tc:opendocument:xmlns:table:1.0}'
    X = '{urn:oasis:names:tc:opendocument:xmlns:text:1.0}'
    root = ET.fromstring(zipfile.ZipFile(os.path.join(RAW, 'airport-latest.bin')).read('content.xml'))
    tab = root.find('.//' + T + 'table')
    rows = []
    for r in tab.findall(T + 'table-row'):
        cells = []
        for c in r:
            if c.tag not in (T + 'table-cell', T + 'covered-table-cell'):
                continue
            rep = int(c.get(T + 'number-columns-repeated', '1'))
            txt = ''.join(''.join(p.itertext()) for p in c.findall(X + 'p'))
            cells += [txt] * min(rep, 40)
        rows.append(cells)
    header = next(r for r in rows if '1.臺灣桃園國際機場' in r)
    # 每個機場佔 5 欄：架次、旅客合計、過境、出入境、貨運；旅客合計在群組起點 + 1
    cols = {'桃園': header.index('1.臺灣桃園國際機場') + 1, '松山': header.index('3.臺北松山國際機場') + 1}
    out = {}
    for name, col in cols.items():
        vals, ys = [], []
        for r in rows:
            m = re.fullmatch(r'(\d{2,3})年', r[0]) if r else None
            if not m:
                continue
            y = int(m.group(1)) + 1911
            if y in PRE_COVID + POST_COVID and r[col] not in ('', '-'):
                vals.append(int(r[col].replace(',', '')) / 365)
                ys.append(y)
        out[name] = (avg(vals), ys)
    return out


# ---------- 港口：臺灣港務公司（113 年 1–12 月加總） ----------
def load_port():
    r = list(csv.reader(open(os.path.join(RAW, 'port.csv'), encoding='utf-8-sig')))
    h = r[0]
    out = {}
    for name, col in (('基隆港', h.index('基隆港總計人次')), ('台北港', h.index('臺北港總計人次'))):
        total = sum(int(x[col] or 0) for x in r[1:] if x[0].startswith('113'))
        out[name] = total / 365
    return out


def main():
    stations = json.load(open(os.path.join(OUT, 'stations.json')))
    points, dropped = [], []

    zones = json.load(open(os.path.join(OUT, 'zones.json')))['rows']

    def near_zone(lon, lat, km=3.0):
        # 範圍內只保留四縣市；新竹、宜蘭等鄰近縣市的車站附近沒有里資料
        return any(abs(z[2] - lon) * 100.9 < km and abs(z[3] - lat) * 110.5 < km for z in zones)

    def add(name, kind, lon, lat, pax, note):
        rec = {'name': name, 'kind': kind, 'lon': lon, 'lat': lat, 'pax': round(pax), 'note': note}
        (points if inside(lon, lat) and near_zone(lon, lat) else dropped).append(rec)

    hsr = load_hsr()
    for s in stations:
        if s['network'] == '台灣高鐵' and norm(s['name']) in hsr:
            v, ys = hsr[norm(s['name'])]
            add('高鐵' + s['name'], 'hsr', s['lon'], s['lat'], v, f'高鐵 {ys}')

    tra, tra_years = load_tra()
    for s in stations:
        if s['network'] == '臺鐵' and norm(s['name']) in tra:
            add('台鐵' + s['name'], 'tra', s['lon'], s['lat'], tra[norm(s['name'])] * TRA_INTERCITY_SHARE,
                f'台鐵 {tra_years} × {TRA_INTERCITY_SHARE}')

    ap = load_airport()
    add('松山機場', 'air', 121.5513, 25.0695, ap['松山'][0], f'民航局 {ap["松山"][1]}')
    add('桃園機場', 'air', 121.2330, 25.0777, ap['桃園'][0], f'民航局 {ap["桃園"][1]}')
    pt = load_port()
    add('基隆港', 'port', 121.7403, 25.1328, pt['基隆港'], '港務公司 113 年')
    add('台北港', 'port', 121.3746, 25.1569, pt['台北港'], '港務公司 113 年')

    json.dump(points, open(os.path.join(OUT, 'demand.json'), 'w'), ensure_ascii=False, separators=(',', ':'))
    print('in bbox:', len(points))
    for p in sorted(points, key=lambda x: -x['pax']):
        print(f"  {p['kind']:4} {p['name']:8} {p['pax']:>8,}/日  {p['note']}")
    print('outside bbox (dropped):')
    for p in dropped:
        print(f"  {p['kind']:4} {p['name']:8} {p['pax']:>8,}/日")


if __name__ == '__main__':
    main()
