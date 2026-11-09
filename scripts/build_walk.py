"""Extract the walkable street network for passenger routing.

Usage: scripts/.venv/bin/python scripts/build_walk.py
Input : data/raw/taiwan-latest.osm.pbf
Output: public/data/taipei/walk.bin.gz

格式（gzip 後的原始位元組，little-endian）：
  uint32 nWays
  每條路：uint16 nPts, int32 x0, int32 y0, (nPts-1) 組 int16 dx, int16 dy
座標單位為 1e-5 度（約 1.1 m）；十字路口等共用節點保證保留，使路網在載入後以座標相等重建連通。
只收可步行且對一般乘客有意義的類型；略去 service（停車場、巷內通道）、track、path（山徑）與 steps。
"""
import gzip
import os
import struct
from collections import Counter

import osmium
import shapely

from build_data import in_bbox, PBF

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'public/data/taipei/walk.bin.gz')
KEEP = {'residential', 'unclassified', 'tertiary', 'tertiary_link', 'secondary', 'secondary_link',
        'primary', 'primary_link', 'trunk', 'trunk_link', 'living_street', 'pedestrian',
        'footway', 'cycleway'}
Q = 1e5
TOL = 1.2e-5  # 簡化容差（度，約 1.3 m）


def quant(lon, lat):
    return (round(lon * Q), round(lat * Q))


def main():
    ways = []
    use = Counter()
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    for o in fp:
        if not o.is_way():
            continue
        t = o.tags
        if t.get('highway') not in KEEP:
            continue
        if t.get('foot') == 'no' or t.get('access') in ('no', 'private'):
            continue
        try:
            pts = [quant(n.location.lon, n.location.lat) for n in o.nodes if n.location.valid()]
        except osmium.InvalidLocationError:
            continue
        # 去除連續重複點
        pts = [p for i, p in enumerate(pts) if i == 0 or p != pts[i - 1]]
        if len(pts) < 2 or not in_bbox(pts[0][0] / Q, pts[0][1] / Q):
            continue
        ways.append(pts)
        for p in set(pts):
            use[p] += 1
    print('ways', len(ways), 'nodes', len(use), 'shared', sum(1 for v in use.values() if v > 1))

    out_ways = []
    for pts in ways:
        # 在共用節點與端點切段，段內以 Douglas-Peucker 簡化，保證路口座標不被移除
        cut = [0] + [i for i in range(1, len(pts) - 1) if use[pts[i]] > 1] + [len(pts) - 1]
        simp = [pts[0]]
        for a, b in zip(cut, cut[1:]):
            piece = pts[a:b + 1]
            if len(piece) > 2:
                line = shapely.simplify(shapely.LineString(piece), TOL * Q)
                piece = [(round(x), round(y)) for x, y in line.coords]
            simp.extend(piece[1:])
        if len(simp) >= 2:
            out_ways.append(simp)

    buf = bytearray(struct.pack('<I', len(out_ways)))
    nd = 0
    for pts in out_ways:
        # 單一路徑最多 65535 點；位移超出 int16 時分段
        chunks, cur = [], [pts[0]]
        for p in pts[1:]:
            if abs(p[0] - cur[-1][0]) > 32000 or abs(p[1] - cur[-1][1]) > 32000 or len(cur) >= 65000:
                chunks.append(cur)
                cur = [cur[-1]]
            cur.append(p)
        chunks.append(cur)
        for c in chunks:
            if len(c) < 2:
                continue
            buf += struct.pack('<Hii', len(c), c[0][0], c[0][1])
            for a, b in zip(c, c[1:]):
                buf += struct.pack('<hh', b[0] - a[0], b[1] - a[1])
            nd += 1
    # 回填實際路徑數（切段可能增加）
    struct.pack_into('<I', buf, 0, nd)
    raw = bytes(buf)
    with gzip.open(OUT, 'wb', compresslevel=9) as f:
        f.write(raw)
    print('ways out', nd, 'raw MB', round(len(raw) / 1e6, 2), 'gz MB', round(os.path.getsize(OUT) / 1e6, 2))


if __name__ == '__main__':
    main()
