"""Add park polygons and busy-area (商圈) polygons to the land-cover layer.

Usage: scripts/.venv/bin/python scripts/build_overlays.py   (run after build_data.py and build_labels.py)
Inputs : data/raw/taiwan-latest.osm.pbf, public/data/taipei/{landcover,labels}.json
Outputs: public/data/taipei/landcover.json
           c='park' ：公園、花園、綠地（leisure=park/garden/recreation_ground，landuse=grass/recreation_ground/village_green）
           c='busy' ：商圈。OSM 店家、餐飲、景點等 POI（不含辦公室）的核密度（25 m 網格、σ=150 m 高斯平滑）達門檻的連續區塊
         public/data/taipei/labels.json（補上 landcover 找到、但 pois 缺少的大型公園名稱）
可重複執行：每次先移除舊的 park／busy 圖徵。名稱含 商圈／商場／夜市／老街／商店街 的景點標籤一併移除。
"""
import json
import os
import re

import numpy as np
import osmium
import shapely
from scipy.ndimage import gaussian_filter
from shapely.geometry import box, mapping
from shapely.ops import unary_union

from build_data import BBOX, KX, KY, PBF, POI_KEYS, POI_SKIP, in_bbox
from build_labels import fullwidth

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIR = os.path.join(ROOT, 'public/data/taipei')
COMMERCIAL_NAME = re.compile('商圈|商場|夜市|老街|商店街')  # 商業類名稱暫不顯示
BUSY_KEYS = tuple(k for k in POI_KEYS if k != 'office')  # 商圈不計辦公室
PARK_MIN_M2 = 1500
LABEL_MIN_M2 = 30000
LABEL_BIG_M2 = 120000
CELL_M = 25.0
BUSY_SIGMA_CELLS = 6  # 150 m
BUSY_MIN_DENSITY = 0.334  # 平滑後每格 POI 數，約 530 個/km²
BUSY_MIN_M2 = 30000
SMOOTH_DEG = 0.0004  # 約 40 m：抹平鋸齒與細縫
PARK_TAGS = {('leisure', 'park'), ('leisure', 'garden'), ('leisure', 'recreation_ground'),
             ('landuse', 'grass'), ('landuse', 'recreation_ground'), ('landuse', 'village_green')}


def round_geo(m):
    def r(c):
        return round(c, 5) if isinstance(c, (int, float)) else [r(x) for x in c]
    return {'type': m['type'], 'coordinates': r(m['coordinates'])}


def parks():
    wkb = osmium.geom.WKBFactory()
    out = []
    fp = osmium.FileProcessor(PBF).with_areas(osmium.filter.KeyFilter('leisure', 'landuse'))
    for o in fp:
        if not o.is_area():
            continue
        t = o.tags
        if not any(t.get(k) == v for k, v in PARK_TAGS):
            continue
        try:
            g = shapely.from_wkb(wkb.create_multipolygon(o))
        except RuntimeError:
            continue
        c = g.centroid
        if not (BBOX[0] <= c.x <= BBOX[2] and BBOX[1] <= c.y <= BBOX[3]):
            continue
        area = g.area * KX * KY
        if area < PARK_MIN_M2:
            continue
        g = g.simplify(0.00005)
        if g.is_empty:
            continue
        out.append((t.get('name'), area, c, g))
    return out


def busy_area():
    """POI 核密度達門檻的格子，合併並平滑成多邊形。"""
    pts = []
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter(*BUSY_KEYS))
    for o in fp:
        if not o.is_node():
            continue
        loc, t = o.location, o.tags
        if loc.valid() and in_bbox(loc.lon, loc.lat) and any(k in t and t[k] not in POI_SKIP for k in BUSY_KEYS):
            pts.append((loc.lon, loc.lat))
    x0, y0 = BBOX[0], BBOX[1]
    nx = int((BBOX[2] - x0) * KX / CELL_M) + 1
    ny = int((BBOX[3] - y0) * KY / CELL_M) + 1
    grid = np.zeros((ny, nx), dtype=np.float32)
    p = np.array(pts)
    np.add.at(grid, (((p[:, 1] - y0) * KY / CELL_M).astype(int), ((p[:, 0] - x0) * KX / CELL_M).astype(int)), 1)
    mask = gaussian_filter(grid, BUSY_SIGMA_CELLS) >= BUSY_MIN_DENSITY
    boxes = []
    for j in np.where(mask.any(axis=1))[0]:
        d = np.diff(np.concatenate([[0], mask[j].view(np.int8), [0]]))
        for s, e in zip(np.where(d == 1)[0], np.where(d == -1)[0]):
            boxes.append(box(x0 + s * CELL_M / KX, y0 + j * CELL_M / KY,
                             x0 + e * CELL_M / KX, y0 + (j + 1) * CELL_M / KY))
    g = unary_union(boxes).buffer(SMOOTH_DEG).buffer(-SMOOTH_DEG).simplify(0.0001)
    parts = list(g.geoms) if hasattr(g, 'geoms') else [g]
    return [q for q in parts if not q.is_empty and q.area * KX * KY >= BUSY_MIN_M2]


def main():
    path = os.path.join(DIR, 'landcover.json')
    data = json.load(open(path))
    feats = [f for f in data['features'] if f['properties'].get('c') not in ('park', 'busy')]
    for f in feats:
        f['properties'].pop('d', None)

    busy_parts = busy_area()
    for g in busy_parts:
        feats.append({'type': 'Feature', 'properties': {'c': 'busy'}, 'geometry': round_geo(mapping(g))})

    found = parks()
    for _, _, _, g in found:
        feats.append({'type': 'Feature', 'properties': {'c': 'park'}, 'geometry': round_geo(mapping(g))})
    data['features'] = feats
    json.dump(data, open(path, 'w'), ensure_ascii=False, separators=(',', ':'))
    print(len(busy_parts), 'busy,', len(found), 'parks')

    # 補 pois：有名字的大型公園，若 400 m 內已有同名則略過
    lpath = os.path.join(DIR, 'labels.json')
    labels = json.load(open(lpath))
    labels['pois'] = [p for p in labels['pois'] if not COMMERCIAL_NAME.search(p['n'])]
    have = {}
    for p in labels['pois']:
        have.setdefault(p['n'], []).append((p['lon'], p['lat']))
    added = 0
    for name, area, c, _ in found:
        if not name or area < LABEL_MIN_M2:
            continue
        n = fullwidth(name)
        if any(abs(x - c.x) * KX < 400 and abs(y - c.y) * KY < 400 for x, y in have.get(n, [])):
            continue
        labels['pois'].append({'n': n, 'lon': round(c.x, 5), 'lat': round(c.y, 5), 'k': 'park',
                               'r': 1 if area >= LABEL_BIG_M2 else 2, 'a': round(area)})
        have.setdefault(n, []).append((c.x, c.y))
        added += 1
    json.dump(labels, open(lpath, 'w'), ensure_ascii=False, separators=(',', ':'))
    print(added, 'park labels added')


if __name__ == '__main__':
    main()
