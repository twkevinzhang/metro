"""Detect tree tops inside Taipei parks from the Meta/WRI 1 m canopy height map.

Usage: scripts/.venv/bin/python scripts/build_park_trees.py
Input : https://dataforgood-fb-data.s3.amazonaws.com/forests/v1/alsgedi_global_v6_float/chm/132123122.tif
        （COG 以 Range 讀取，只取臺北市範圍的列；EPSG:3857、約 1.19 m、uint8 公尺）
        public/data/taipei/landcover.json（公園 park / 綠地 green 多邊形）、districts.json（臺北市界）
Output: data/raw/park_trees.json  ([lon, lat, 高度 m] 展平成一維陣列)

樹頂 = 平滑後樹冠高度的局部極大值，且高度 ≥ MIN_H；只保留落在公園／綠地內者。
位置是模型推算的近似值，不是樹籍。
"""
import json
import os

import numpy as np
import rasterio
from pyproj import Transformer
from rasterio.features import rasterize
from rasterio.windows import Window
from scipy import ndimage as ndi
from shapely.geometry import Point, shape
from shapely.ops import transform, unary_union

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
URL = ('https://dataforgood-fb-data.s3.amazonaws.com/forests/v1/'
       'alsgedi_global_v6_float/chm/132123122.tif')
OUT = os.path.join(ROOT, 'data/raw/park_trees.json')
MIN_H = 3       # 公尺，低於此視為灌木或草地
SIGMA = 1.0     # 像素
PEAK_WIN = 5    # 像素，約 6 m：樹頂最小間距
CHUNK = 1500    # 每次處理的列數
PAD = 12

to3857 = Transformer.from_crs(4326, 3857, always_xy=True)
to4326 = Transformer.from_crs(3857, 4326, always_xy=True)

with open(os.path.join(ROOT, 'public/data/taipei/districts.json'), encoding='utf-8') as f:
    rows = json.load(f)['rows']
city = unary_union([
    shape({'type': 'MultiPolygon', 'coordinates': r[3]}).buffer(0)
    for r in rows if r[0] == '臺北市'
])

with open(os.path.join(ROOT, 'public/data/taipei/landcover.json'), encoding='utf-8') as f:
    feats = json.load(f)['features']
parks = []
for ft in feats:
    if ft['properties'].get('c') not in ('park', 'green'):
        continue
    g = shape(ft['geometry']).buffer(0)
    if g.is_empty or not city.contains(g.representative_point()):
        continue
    parks.append(transform(to3857.transform, g))
print(len(parks), 'park polygons in Taipei')

minx, miny, maxx, maxy = unary_union(parks).bounds
out = []
with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN='EMPTY_DIR',
                  CPL_VSIL_CURL_ALLOWED_EXTENSIONS='.tif'):
    with rasterio.open(URL) as ds:
        inv = ~ds.transform
        c0, r1 = inv * (minx, miny)
        c1, r0 = inv * (maxx, maxy)
        c0, c1 = int(max(c0, 0)), int(min(c1, ds.width))
        r0, r1 = int(max(r0, 0)), int(min(r1, ds.height))
        print('rows', r0, r1, 'cols', c0, c1)
        for ra in range(r0, r1, CHUNK):
            rb = min(ra + CHUNK, r1)
            wa, wb = max(ra - PAD, 0), min(rb + PAD, ds.height)
            win = Window(c0, wa, c1 - c0, wb - wa)
            a = ds.read(1, window=win).astype('float32')
            tr = ds.window_transform(win)
            mask = rasterize(parks, out_shape=a.shape, transform=tr, fill=0,
                             default_value=1, dtype='uint8').astype(bool)
            if not mask.any():
                continue
            sm = ndi.gaussian_filter(a, SIGMA)
            pk = (sm == ndi.maximum_filter(sm, size=PEAK_WIN)) & (sm >= MIN_H) & mask
            pk[:ra - wa] = False
            pk[rb - wa:] = False
            ys, xs = np.nonzero(pk)
            for y, x in zip(ys, xs):
                X, Y = tr * (x + 0.5, y + 0.5)
                lon, lat = to4326.transform(X, Y)
                out.append((round(lon, 5), round(lat, 5), int(round(float(sm[y, x])))))
            print(f'rows {ra}-{rb}: {len(out)} trees', flush=True)

flat = [v for t in out for v in t]
with open(OUT, 'w') as f:
    json.dump(flat, f, separators=(',', ':'))
print(len(out), 'trees', os.path.getsize(OUT), 'bytes')
