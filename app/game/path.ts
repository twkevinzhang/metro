import type { Line, Station } from './types';
import { toXY } from './geo';

export type XY = [number, number];

/** 通過每個車站的平滑路徑（以公尺為單位的平面座標） */
export type SmoothPath = {
  pts: XY[];
  /** 各車站在 pts 中的索引 */
  stationIdx: number[];
  /** pts 的累積曲線距離 */
  cum: number[];
};

export type NetLine = { line: Line; stops: XY[]; sp: SmoothPath };

const SAMPLE_M = 30;
const ALPHA = 0.5; // 向心式 Catmull-Rom，不會在轉角處打結或過衝

const lerp = (a: XY, b: XY, t: number): XY => [
  a[0] + (b[0] - a[0]) * t,
  a[1] + (b[1] - a[1]) * t
];

function knot(a: XY, b: XY) {
  return Math.max(Math.hypot(b[0] - a[0], b[1] - a[1]) ** ALPHA, 1e-3);
}

/** Barry–Goldman 形式的向心 Catmull-Rom，在 p1→p2 之間取樣 */
function segment(p0: XY, p1: XY, p2: XY, p3: XY, n: number): XY[] {
  const t0 = 0;
  const t1 = t0 + knot(p0, p1);
  const t2 = t1 + knot(p1, p2);
  const t3 = t2 + knot(p2, p3);
  const out: XY[] = [];
  for (let i = 1; i <= n; i++) {
    const t = t1 + ((t2 - t1) * i) / n;
    const a1 = lerp(p0, p1, (t - t0) / (t1 - t0));
    const a2 = lerp(p1, p2, (t - t1) / (t2 - t1));
    const a3 = lerp(p2, p3, (t - t2) / (t3 - t2));
    const b1 = lerp(a1, a2, (t - t0) / (t2 - t0));
    const b2 = lerp(a2, a3, (t - t1) / (t3 - t1));
    out.push(lerp(b1, b2, (t - t1) / (t2 - t1)));
  }
  return out;
}

export function smoothPath(stops: XY[]): SmoothPath {
  const pts: XY[] = [stops[0]];
  const stationIdx = [0];
  for (let k = 0; k < stops.length - 1; k++) {
    const p1 = stops[k];
    const p2 = stops[k + 1];
    const p0: XY = stops[k - 1] ?? [2 * p1[0] - p2[0], 2 * p1[1] - p2[1]];
    const p3: XY = stops[k + 2] ?? [2 * p2[0] - p1[0], 2 * p2[1] - p1[1]];
    const len = Math.hypot(p2[0] - p1[0], p2[1] - p1[1]);
    const n = Math.min(60, Math.max(2, Math.ceil(len / SAMPLE_M)));
    pts.push(...segment(p0, p1, p2, p3, n));
    stationIdx.push(pts.length - 1);
  }
  const cum = [0];
  for (let i = 1; i < pts.length; i++) {
    cum.push(
      cum[i - 1] +
        Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])
    );
  }
  return { pts, stationIdx, cum };
}

/** 沿路徑累積距離 s 處的座標與單位切線 */
export function pointOn(sp: SmoothPath, s: number): { p: XY; u: XY } {
  const { pts, cum } = sp;
  let i = 0;
  while (i < pts.length - 2 && s > cum[i + 1]) i++;
  const seg = cum[i + 1] - cum[i] || 1;
  const f = Math.min(1, Math.max(0, (s - cum[i]) / seg));
  const a = pts[i];
  const b = pts[i + 1];
  const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
  return { p: lerp(a, b, f), u: [(b[0] - a[0]) / len, (b[1] - a[1]) / len] };
}

/** 車站 k 處的位置與切線（取前後取樣點的弦向） */
export function stationFrame(sp: SmoothPath, k: number): { p: XY; u: XY } {
  const i = sp.stationIdx[k];
  const a = sp.pts[Math.max(0, i - 1)];
  const b = sp.pts[Math.min(sp.pts.length - 1, i + 1)];
  const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
  return { p: sp.pts[i], u: [(b[0] - a[0]) / len, (b[1] - a[1]) / len] };
}

/** 把路網轉成每條線的平滑路徑；少於兩站的線略過 */
export function buildNetwork(stations: Station[], lines: Line[]): NetLine[] {
  const smap = new Map(stations.map(s => [s.id, s]));
  const out: NetLine[] = [];
  for (const line of lines) {
    const stops = line.stationIds
      .map(id => smap.get(id))
      .filter((s): s is Station => !!s)
      .map(s => toXY(s.lon, s.lat));
    if (stops.length < 2) continue;
    out.push({ line, stops, sp: smoothPath(stops) });
  }
  return out;
}

/** 每個車站的位置與軌道切線；同一車站被多條線經過時取第一條 */
export function stationFrames(net: NetLine[]): Map<number, { p: XY; u: XY }> {
  const out = new Map<number, { p: XY; u: XY }>();
  for (const { line, sp } of net) {
    line.stationIds.forEach((id, k) => {
      if (!out.has(id)) out.set(id, stationFrame(sp, k));
    });
  }
  return out;
}
