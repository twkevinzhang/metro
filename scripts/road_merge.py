"""把並排的道路併到同一條中心線，供軌道自動規劃與設站使用（輸出 corridors.json）。

配對規則：兩條線上的點，若方向近乎平行，且「邊緣空隙」= 中心距 − w₁/2 − w₂/2 ≤ GAP_M，
就視為同一條路（不看名稱與行向）；空隙在 GAP_NAMED_M 內但名稱相同的，也視為同一條路。配對到的點移到兩者的中點，路寬取兩者較大值。
兩條車道都保留，只是座標重疊在中線上：拓撲與原路網相同，路口與橫向街道不會斷開；
同一個原始座標（路口頂點）在所有路上移到同一處。
夾在兩段已配對之間、空隙略大的未配對段，若同名且大多找得到對象，也補成配對。
配對段要串成夠長的鏈（MIN_RUN_PTS 個取樣點）才算數，避免路口附近的巧合。
"""
import math

GAP_M = 3.5
# 同名道路（兩側各有一條，中間隔著寬分隔島、高架等）可放寬到這個空隙
GAP_NAMED_M = 30
STEP_M = 10
COS_PARALLEL = math.cos(math.radians(30))
CELL_M = 80
MIN_RUN_PTS = 20
FILL_PTS = 4
# 緊鄰已配對段（夾在中間，或接在端點）的未配對段：最長取樣點數，與同名時放寬到的空隙
SANDWICH_PTS = 60
GAP_SANDWICH_M = 60
KX = 111320 * math.cos(math.radians(25.05))
KY = 110540
CLASSES = ('primary', 'secondary', 'tertiary')


def _xy(p):
    return [(x * KX, y * KY) for x, y in p]


def _ll(p):
    return [[round(x / KX, 5), round(y / KY, 5)] for x, y in p]


def _resample(pts):
    """沿線每 STEP_M 取一點（含端點），附該段方向"""
    out = []
    for a, b in zip(pts, pts[1:]):
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L == 0:
            continue
        d = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
        n = max(1, int(L // STEP_M))
        for k in range(n):
            f = k / n
            out.append(((a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f), d))
    out.append((pts[-1], out[-1][1] if out else (1.0, 0.0)))
    return out


def merge(records):
    """records: [{'c','p','w'?}]（p 為 lon/lat）。回傳合併後的 records 與統計。"""
    roads = []
    for r in records:
        if r['c'] in CLASSES and r.get('w'):
            pts = _resample(_xy(r['p']))
            if len(pts) >= 2:
                roads.append({'c': r['c'], 'w': r['w'], 'pts': pts, 'n': r.get('n', '')})

    grid = {}
    for i, r in enumerate(roads):
        for j, (p, _) in enumerate(r['pts']):
            grid.setdefault((int(p[0] // CELL_M), int(p[1] // CELL_M)), []).append((i, j))

    # 每個點的配對對象：(對方路, 對方點)
    partner = [[None] * len(r['pts']) for r in roads]
    for i, r in enumerate(roads):
        for j, (p, d) in enumerate(r['pts']):
            cx, cy = int(p[0] // CELL_M), int(p[1] // CELL_M)
            best = None
            for gx in (cx - 1, cx, cx + 1):
                for gy in (cy - 1, cy, cy + 1):
                    for k, m in grid.get((gx, gy), ()):
                        if k == i:
                            continue
                        q, e = roads[k]['pts'][m]
                        dist = math.hypot(q[0] - p[0], q[1] - p[1])
                        gap = dist - r['w'] / 2 - roads[k]['w'] / 2
                        if gap > GAP_NAMED_M:
                            continue
                        if gap > GAP_M and (not r['n'] or r['n'] != roads[k]['n']):
                            continue
                        if abs(d[0] * e[0] + d[1] * e[1]) < COS_PARALLEL:
                            continue
                        if best is None or dist < best[0]:
                            best = (dist, k, m)
            if best:
                partner[i][j] = (best[1], best[2])

    # 配對中斷很短（路口、取樣誤差）且前後是同一條路：補成連續，避免一條路被切成碎段
    for i, r in enumerate(roads):
        n = len(r['pts'])
        j = 0
        while j < n:
            if partner[i][j] is not None:
                j += 1
                continue
            k = j
            while k < n and partner[i][k] is None:
                k += 1
            if 0 < j and k < n and k - j <= FILL_PTS:
                a, b = partner[i][j - 1], partner[i][k]
                if a[0] == b[0]:
                    for t in range(j, k):
                        f = (t - j + 1) / (k - j + 1)
                        partner[i][t] = (a[0], round(a[1] + (b[1] - a[1]) * f))
            j = k

    # 夾層補配對：一段未配對的點，至少有一端緊鄰已配對段（同一條路被小差距切開，例如
    # 空隙剛好超過 GAP_NAMED_M；或路口前後的幾個取樣點），改用放寬的空隙、但必須同名再找一次，讓中線連續穿過。
    def find_named(i, p, d, name):
        cx, cy = int(p[0] // CELL_M), int(p[1] // CELL_M)
        best = None
        for gx in (cx - 1, cx, cx + 1):
            for gy in (cy - 1, cy, cy + 1):
                for k, m in grid.get((gx, gy), ()):
                    if k == i or roads[k]['n'] != name:
                        continue
                    q, e = roads[k]['pts'][m]
                    dist = math.hypot(q[0] - p[0], q[1] - p[1])
                    if dist - roads[i]['w'] / 2 - roads[k]['w'] / 2 > GAP_SANDWICH_M:
                        continue
                    if abs(d[0] * e[0] + d[1] * e[1]) < COS_PARALLEL:
                        continue
                    if best is None or dist < best[0]:
                        best = (dist, k, m)
        return best

    for i, r in enumerate(roads):
        if not r['n']:
            continue
        n = len(r['pts'])
        j = 0
        while j < n:
            if partner[i][j] is not None:
                j += 1
                continue
            k = j
            while k < n and partner[i][k] is None:
                k += 1
            if (0 < j or k < n) and k - j <= SANDWICH_PTS:
                found = [find_named(i, r['pts'][t][0], r['pts'][t][1], r['n']) for t in range(j, k)]
                # 缺口內大多數點都找得到對象才補，避免只補到零星幾點
                if sum(f is not None for f in found) >= 0.8 * (k - j):
                    for t, f in zip(range(j, k), found):
                        if f is not None:
                            partner[i][t] = (f[1], f[2])
            j = k

    # 配對段（run）串成鏈：段與其配對對象相連，頭尾接在同一路口的段也相連；
    # 整條鏈太短多半是路口附近的巧合，取消。真正的雙向車道會跨過好幾條 way 連成長鏈。
    run_of = [[-1] * len(r['pts']) for r in roads]
    runs = []
    for i, r in enumerate(roads):
        n = len(r['pts'])
        j = 0
        while j < n:
            if partner[i][j] is None:
                j += 1
                continue
            k = j
            while k < n and partner[i][k] is not None:
                k += 1
            for t in range(j, k):
                run_of[i][t] = len(runs)
            runs.append((i, j, k))
            j = k
    up = list(range(len(runs)))

    def find(x):
        while up[x] != x:
            up[x] = up[up[x]]
            x = up[x]
        return x

    ends = {}
    for rid, (i, j, k) in enumerate(runs):
        pts = roads[i]['pts']
        for t in range(j, k):
            pr = partner[i][t]
            other = run_of[pr[0]][pr[1]]
            if other >= 0:
                up[find(rid)] = find(other)
        for touch, q in ((j == 0, pts[0][0]), (k == len(pts), pts[-1][0])):
            if touch:
                key = (round(q[0]), round(q[1]))
                if key in ends:
                    up[find(rid)] = find(ends[key])
                else:
                    ends[key] = rid
    size = {}
    for rid, (i, j, k) in enumerate(runs):
        size[find(rid)] = size.get(find(rid), 0) + k - j
    for rid, (i, j, k) in enumerate(runs):
        if size[find(rid)] < MIN_RUN_PTS:
            for t in range(j, k):
                partner[i][t] = None

    # 配對點移到與配對對象的中點；兩條車道都保留（不刪除），拓撲與原路網完全相同，
    # 只是座標重疊在中線上，所以路口與橫向街道的連接不會斷。
    # 同一個原始座標（路口頂點）在所有路上都移到同一處，才不會裂開。
    def qk(p):
        return (round(p[0] * 2), round(p[1] * 2))

    final = {}
    for i, r in enumerate(roads):
        for j, (p, _) in enumerate(r['pts']):
            pr = partner[i][j]
            if pr:
                q = roads[pr[0]]['pts'][pr[1]][0]
                final.setdefault(qk(p), ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2))

    out = []
    merged_pts = 0
    for i, r in enumerate(roads):
        run, w, state = [], r['w'], None
        for j, (p, _) in enumerate(r['pts']):
            pr = partner[i][j]
            if pr is None:
                st, pw = 'own', r['w']
            else:
                st, pw = 'mid', max(r['w'], roads[pr[0]]['w'])
                merged_pts += 1
            pt = final.get(qk(p), p)
            if st != state or pw != w:
                if len(run) > 1:
                    out.append({'c': r['c'], 'w': w, 'p': run})
                run = [run[-1]] if run else []
                state, w = st, pw
            if not run or run[-1] != pt:
                run.append(pt)
        if len(run) > 1:
            out.append({'c': r['c'], 'w': w, 'p': run})
    return [{'c': o['c'], 'w': o['w'], 'p': _ll(o['p'])} for o in out], merged_pts
