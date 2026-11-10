import type { Line, Station } from './types';
import { toXY } from './geo';
import { lineTracks, type TrackKey } from './network';
import { platformLen } from './systems';

export type XY = [number, number];

/**
 * 相鄰兩站之間沿道路的中繼點（平面座標），key 為 routeKey；
 * 點的順序是由較小的站號走向較大的站號。
 */
export type Routes = Record<string, XY[]>;

export const routeKey = (a: number, b: number) =>
  a < b ? `${a}-${b}` : `${b}-${a}`;

/** 由站 a 走向站 b 的中繼點 */
function viaOf(routes: Routes | undefined, a: number, b: number): XY[] {
  const pts = routes?.[routeKey(a, b)];
  if (!pts) return [];
  return a < b ? pts : [...pts].reverse();
}

/** 通過每個車站的平滑路徑（以公尺為單位的平面座標） */
export type SmoothPath = {
  pts: XY[];
  /** 各車站在 pts 中的索引 */
  stationIdx: number[];
  /** pts 的累積曲線距離 */
  cum: number[];
};

/** 一條實體軌道（幹線或支線）；line.stationIds 為該軌道的站序 */
export type NetLine = {
  line: Line;
  track: TrackKey;
  stops: XY[];
  sp: SmoothPath;
};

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

/**
 * stops 為各車站；via[k] 是第 k 站到第 k+1 站之間的中繼點，曲線會依序通過它們。
 * stationIdx 只記車站在 pts 中的索引。
 */
export function smoothPath(stops: XY[], via: XY[][] = []): SmoothPath {
  const ctrl: XY[] = [];
  const isStop: boolean[] = [];
  stops.forEach((p, k) => {
    ctrl.push(p);
    isStop.push(true);
    for (const v of via[k] ?? []) {
      ctrl.push(v);
      isStop.push(false);
    }
  });
  const pts: XY[] = [ctrl[0]];
  const stationIdx = [0];
  for (let k = 0; k < ctrl.length - 1; k++) {
    const p1 = ctrl[k];
    const p2 = ctrl[k + 1];
    const p0: XY = ctrl[k - 1] ?? [2 * p1[0] - p2[0], 2 * p1[1] - p2[1]];
    const p3: XY = ctrl[k + 2] ?? [2 * p2[0] - p1[0], 2 * p2[1] - p1[1]];
    const len = Math.hypot(p2[0] - p1[0], p2[1] - p1[1]);
    const n = Math.min(60, Math.max(2, Math.ceil(len / SAMPLE_M)));
    pts.push(...segment(p0, p1, p2, p3, n));
    if (isStop[k + 1]) stationIdx.push(pts.length - 1);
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

/**
 * 沿路徑累積距離 s 處的座標與單位切線；超出兩端時沿端點切線外推，
 * 讓停在終點站的列車（車身比月台長）仍有合理的位置。
 */
export function pointOn(sp: SmoothPath, s: number): { p: XY; u: XY } {
  const { pts, cum } = sp;
  const dir = (a: XY, b: XY): XY => {
    const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    return [(b[0] - a[0]) / len, (b[1] - a[1]) / len];
  };
  const n = pts.length;
  const total = cum[n - 1];
  if (s <= 0) {
    const u = dir(pts[0], pts[1]);
    return { p: [pts[0][0] + u[0] * s, pts[0][1] + u[1] * s], u };
  }
  if (s >= total) {
    const u = dir(pts[n - 2], pts[n - 1]);
    const d = s - total;
    return { p: [pts[n - 1][0] + u[0] * d, pts[n - 1][1] + u[1] * d], u };
  }
  let i = 0;
  while (i < n - 2 && s > cum[i + 1]) i++;
  const seg = cum[i + 1] - cum[i] || 1;
  const f = (s - cum[i]) / seg;
  return { p: lerp(pts[i], pts[i + 1], f), u: dir(pts[i], pts[i + 1]) };
}

/** 車站切線取站前後各這麼遠（公尺）的弦向：島式月台是長直條，不能跟著端點附近的小彎轉 */
const FRAME_SPAN_M = 25;

/**
 * 車站 k 處的位置與切線：取沿路徑前後各 FRAME_SPAN_M 的弦向；
 * 終點站只有一側，改取另一側 2 倍距離，方向才是進站的走向而不是最後一小段的朝向。
 */
export function stationFrame(sp: SmoothPath, k: number): { p: XY; u: XY } {
  const i = sp.stationIdx[k];
  const total = sp.cum[sp.cum.length - 1];
  const s = sp.cum[i];
  let s0 = s - FRAME_SPAN_M;
  let s1 = s + FRAME_SPAN_M;
  if (s0 < 0) {
    s1 = Math.min(total, s1 + (0 - s0));
    s0 = 0;
  }
  if (s1 > total) {
    s0 = Math.max(0, s0 - (s1 - total));
    s1 = total;
  }
  const a = pointOn(sp, s0).p;
  const b = pointOn(sp, s1).p;
  const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
  return { p: sp.pts[i], u: [(b[0] - a[0]) / len, (b[1] - a[1]) / len] };
}

/** 站序轉成平滑路徑；少於兩站時回傳 null */
export function pathOf(
  smap: Map<number, Station>,
  ids: number[],
  routes?: Routes
): { stops: XY[]; sp: SmoothPath } | null {
  const stops = ids
    .map(id => smap.get(id))
    .filter((s): s is Station => !!s)
    .map(s => toXY(s.lon, s.lat));
  if (stops.length < 2 || stops.length !== ids.length) return null;
  const via = ids.slice(0, -1).map((id, k) => viaOf(routes, id, ids[k + 1]));
  return { stops, sp: smoothPath(stops, via) };
}

/** 把路網轉成每條軌道（幹線、支線）的平滑路徑 */
export function buildNetwork(
  stations: Station[],
  lines: Line[],
  routes?: Routes
): NetLine[] {
  const smap = new Map(stations.map(s => [s.id, s]));
  const out: NetLine[] = [];
  for (const line of lines) {
    for (const t of lineTracks(line)) {
      const p = pathOf(smap, t.stationIds, routes);
      if (p)
        out.push({
          line: { ...line, stationIds: t.stationIds },
          track: t.key,
          ...p
        });
    }
  }
  return out;
}

/** 每個車站的位置、軌道切線與月台長度；同一車站被多條線經過時取最長的月台 */
export function stationFrames(
  net: NetLine[]
): Map<number, { p: XY; u: XY; len: number; cars: number }> {
  const out = new Map<number, { p: XY; u: XY; len: number; cars: number }>();
  for (const { line, sp } of net) {
    const len = platformLen(line.cars);
    line.stationIds.forEach((id, k) => {
      const prev = out.get(id);
      if (!prev) out.set(id, { ...stationFrame(sp, k), len, cars: line.cars });
      else if (len > prev.len) {
        prev.len = len;
        prev.cars = line.cars;
      }
    });
  }
  return out;
}
