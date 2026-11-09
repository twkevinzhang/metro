"""Derive hourly boarding profiles from Taipei Metro's hourly OD statistics.

Usage: scripts/.venv/bin/python scripts/build_hourly.py [data/raw/metro-od-YYYYMM.csv]
Input : 臺北捷運每日分時各站 OD 流量統計（data.gov.tw/dataset/128506 → data.taipei），單月 CSV：
        日期, 時段, 進站, 出站, 人次
Output: app/game/hourlyProfile.ts

方法：
  1. 只取平日（週一至週五），並排除日總量低於平日中位數 85% 的日子（國定假日、颱風等）。
  2. 每站計算各時段進站人次的平日平均。
  3. 以早高峰（7–9 時）與晚高峰（17–19 時）進站量的比值把車站分成：
     住宅型（早/晚 ≥ 1.5）與就業型（早/晚 ≤ 0.67）。
  4. A 向（住→工作，由住宅區出發）= 住宅型車站的進站時段分布；
     B 向（返程，由就業區出發）= 就業型車站的進站時段分布。各自正規化為每日總和 = 1。
資料中「時段」視為進站時段；跨時段旅次（如 23 時進站、0 時出站）因此歸在進站時段。
"""
import csv
import glob
import os
import statistics
import sys
from collections import defaultdict
from datetime import date

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'app/game/hourlyProfile.ts')
AM = (7, 8, 9)
PM = (17, 18, 19)
RES_RATIO = 1.5
JOB_RATIO = 1 / 1.5
MIN_DAY_SHARE = 0.85


def main():
    path = sys.argv[1] if len(sys.argv) > 1 else sorted(glob.glob(os.path.join(ROOT, 'data/raw/metro-od-*.csv')))[-1]
    month = os.path.basename(path).replace('metro-od-', '').replace('.csv', '')
    day_total = defaultdict(int)
    entries = defaultdict(lambda: defaultdict(lambda: [0] * 24))  # day -> station -> hour
    with open(path, encoding='utf-8-sig', newline='') as f:
        rd = csv.reader(f)
        next(rd)
        for d, h, a, b, n in rd:
            n = int(n)
            if n == 0:
                continue
            h = int(h)
            day_total[d] += n
            entries[d][a][h] += n

    weekdays = [d for d in day_total if date.fromisoformat(d).weekday() < 5]
    med = statistics.median(day_total[d] for d in weekdays)
    use = sorted(d for d in weekdays if day_total[d] >= MIN_DAY_SHARE * med)
    skipped = sorted(set(weekdays) - set(use))
    print('month', month, 'weekdays', len(weekdays), 'used', len(use), 'skipped', skipped)

    st = defaultdict(lambda: [0.0] * 24)
    for d in use:
        for s, hrs in entries[d].items():
            for h in range(24):
                st[s][h] += hrs[h] / len(use)

    res, job = [], []
    for s, hrs in st.items():
        am, pm = sum(hrs[h] for h in AM), sum(hrs[h] for h in PM)
        if am + pm < 1000:
            continue
        r = am / pm if pm else 99
        if r >= RES_RATIO:
            res.append(s)
        elif r <= JOB_RATIO:
            job.append(s)

    def profile(names):
        tot = [sum(st[s][h] for s in names) for h in range(24)]
        z = sum(tot)
        return [round(v / z, 5) for v in tot], z

    a, za = profile(res)
    b, zb = profile(job)
    allp, zall = profile(list(st))
    print('residential stations', len(res), 'daily entries', round(za), '| job stations', len(job), 'daily entries', round(zb), '| all', round(zall))
    print('A peak hour', max(range(24), key=lambda h: a[h]), round(max(a), 3), '| B peak hour', max(range(24), key=lambda h: b[h]), round(max(b), 3))

    def fmt(v):
        return '[\n  ' + ',\n  '.join(', '.join(f'{x:.5f}' for x in v[i:i + 6]) for i in range(0, 24, 6)) + '\n]'

    with open(OUT, 'w') as f:
        f.write(f'''// 由 scripts/build_hourly.py 產生，請勿手動修改。
// 來源：臺北捷運每日分時各站 OD 流量統計（{month}，平日 {len(use)} 天平均），
// 住宅型車站 {len(res)} 個、就業型車站 {len(job)} 個；方法見腳本說明。

/** 住→工作向（由住宅區出發）的各時段占全日比例，索引為進站時段 0–23 */
export const HOURLY_A: number[] = {fmt(a)};

/** 返程向（由就業區出發）的各時段占全日比例 */
export const HOURLY_B: number[] = {fmt(b)};

export const HOURLY_SOURCE = '臺北捷運每日分時各站 OD 流量統計 {month}（平日 {len(use)} 天）';
''')
    print('wrote', OUT)


if __name__ == '__main__':
    main()
