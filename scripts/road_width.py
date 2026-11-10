"""道路路寬估計（公尺）：該路所有車道的車道數合計 × 3.5 m，供建設限制判斷站體放得下與否。

OSM 幾乎沒有 width 標籤，但多數幹道有 lanes。同一條路常被拆成多條 way：兩個行向各一條單行道，
再加側車道（service）、公車專用道（busway）等，所以不能只看單一 way 的 lanes：
- 取 way 沿線每 SAMPLE_M 一個剖面，把與它並排的同名道路（距離 NEAR_M 內、方向相近、剖面落在
  對方內部而非端點，頭尾相接的延續路段不算）的車道數加總，再取各剖面最大值。
- 單行道的 lanes 是該行向的車道數，雙向道的 lanes 是兩向合計。
- 不含人行道、分隔島與路肩（OSM 沒有這些資料）。
寬度的唯一被乘數是車道數：不加邊距、不加分隔島、不設上限。
沒有 lanes 時不做任何推估，直接依等級給預設車道數（primary 8、secondary 6、tertiary 4），
寬度 = 預設車道數 × 3.5；其他等級（國道、快速道路）沒有 lanes 就不給寬度，匝道一律不給。
"""
import math
import shapely

LANE_M = 3.5
SAMPLE_M = 20
NEAR_M = 60
END_M = 10
COS_PARALLEL = math.cos(math.radians(30))
KX = 111320 * math.cos(math.radians(25.05))
KY = 110540
# 計入剖面的道路類型：車行道、側車道、公車專用道；不含人行道、自行車道與匝道
CARRIAGEWAY = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified',
               'residential', 'living_street', 'service', 'busway'}

# 沒有 lanes 時的預設車道數
DEFAULT_LANES = {'primary': 8, 'secondary': 6, 'tertiary': 4}

_index = None


def _lanes(tags):
    try:
        n = float(str(tags.get('lanes', '')).split(';')[0])
    except ValueError:
        return None
    return n if n >= 1 else None


def _oneway(tags):
    return tags.get('oneway') in ('yes', '1', 'true')


def _xy(nodes):
    return [(x * KX, y * KY) for x, y in nodes]


def _build_index():
    """掃描一次 PBF，收集有路名的車行道（依路名分組）與無名的主要單行道（成對時用）。"""
    import osmium
    from build_data import in_bbox, PBF
    by_name, unnamed = {}, []
    fp = osmium.FileProcessor(PBF).with_locations().with_filter(osmium.filter.KeyFilter('highway'))
    for o in fp:
        if not o.is_way():
            continue
        t = o.tags
        hw = t.get('highway')
        if hw not in CARRIAGEWAY:
            continue
        name = t.get('name')
        if not name and not (hw in ('primary', 'secondary') and _oneway(t)):
            continue
        try:
            pts = [(n.location.lon, n.location.lat) for n in o.nodes if n.location.valid()]
        except osmium.InvalidLocationError:
            continue
        if len(pts) < 2 or not in_bbox(*pts[0]):
            continue
        way = {'hw': hw, 'lanes': _lanes(t), 'pts': _xy(pts)}
        if name:
            by_name.setdefault(name, []).append(way)
        else:
            unnamed.append(way)
    return by_name, unnamed


def _along(pts):
    cum = [0.0]
    for a, b in zip(pts, pts[1:]):
        cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    return cum


def _nearest(p, pts, cum):
    """p 到折線的最近點：回傳 (距離, 沿線位置, 該段方向單位向量)"""
    best = (1e18, 0.0, (1.0, 0.0))
    for i in range(len(pts) - 1):
        a, b = pts[i], pts[i + 1]
        dx, dy = b[0] - a[0], b[1] - a[1]
        l2 = dx * dx + dy * dy
        t = max(0.0, min(1.0, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l2)) if l2 else 0.0
        d = math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)
        if d < best[0]:
            L = math.sqrt(l2) or 1.0
            best = (d, cum[i] + t * L, (dx / L, dy / L))
    return best


def _samples(pts):
    """沿折線每 SAMPLE_M 一點（至少中點），附該處的方向單位向量"""
    cum = _along(pts)
    total = cum[-1]
    n = max(1, int(total // SAMPLE_M))
    out = []
    for k in range(n):
        s = total * (k + 0.5) / n
        i = max(j for j in range(len(cum) - 1) if cum[j] <= s) if total else 0
        a, b = pts[i], pts[i + 1]
        L = cum[i + 1] - cum[i] or 1.0
        f = (s - cum[i]) / L
        out.append(((a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f),
                    ((b[0] - a[0]) / L, (b[1] - a[1]) / L)))
    return out


def _same(a, b):
    return a[0] == b[0] and a[-1] == b[-1]


def total_lanes(tags, nodes):
    """這條 way 所在剖面的車道總數（含並排的同名車行道）；找不到車道數時回傳 None"""
    global _index
    own = _lanes(tags)
    if own is None:
        return None
    if _index is None:
        _index = _build_index()
    by_name, unnamed = _index
    pts = _xy(nodes)
    name = tags.get('name')
    if name:
        partners = by_name.get(name, [])
    elif _oneway(tags):
        partners = [w for w in unnamed if w['hw'] == tags.get('highway')]
    else:
        partners = []
    partners = [(w, _along(w['pts'])) for w in partners if w['lanes'] and not _same(w['pts'], pts)]
    best = own
    for p, d in _samples(pts):
        total = own
        for w, cum in partners:
            dist, s, u = _nearest(p, w['pts'], cum)
            if (dist <= NEAR_M and END_M < s < cum[-1] - END_M
                    and abs(u[0] * d[0] + u[1] * d[1]) >= COS_PARALLEL):
                total += w['lanes']
        best = max(best, total)
    return best


def road_width(tags, nodes):
    hw = tags.get('highway', '')
    if hw.endswith('_link'):
        return None
    if _lanes(tags) is None:
        lanes = DEFAULT_LANES.get(hw)
    else:
        lanes = total_lanes(tags, nodes)
    return round(lanes * LANE_M) if lanes else None


def road_record(tags, nodes):
    """道路輸出記錄；nodes 為有效座標的 (lon, lat)"""
    pl = shapely.geometry.LineString(nodes).simplify(0.00003)
    rec = {'c': tags['highway'], 'p': [[round(x, 5), round(y, 5)] for x, y in pl.coords]}
    w = road_width(tags, nodes)
    if w:
        rec['w'] = w
    return rec
