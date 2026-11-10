import type { Feature } from 'geojson';
import {
  pathOf,
  stationFrame,
  type Routes,
  type SmoothPath,
  type XY
} from './path';
import { TRAIN_HALF_W, offsetAt, trackOffsetFn } from './tracks';
import { serviceSpan, serviceTrains } from './network';
import { DECK_TOP, quadXY } from './structures';
import { doorOffsets } from './station';
import {
  CAR_CAPACITY,
  CAR_GAP,
  SYSTEMS,
  TURNAROUND_MIN,
  carLen,
  maxTrains,
  platformLen,
  trainLen,
  trainFactor
} from './systems';
import type { Line, Station } from './types';

const BODY_HALF_W = TRAIN_HALF_W;
const BODY_H = 4.0;
const ROOF_HALF_W = 1.5;
const ROOF_H = 0.8;
const BODY_COLOR = '#ffffff';
// 站外兩軌相距 5 m，2D 車廂不能比 4.4 m 寬，否則錯車時會疊在一起
const CAR_2D_HALF_W = 2.2;
/** 站間行駛時間中，加速與減速各佔的比例；其餘為等速巡航 */
const ACCEL_FRACTION = 0.25;

/** 沿行進方向的時刻表：各站的行進距離與抵達、離開時間（分） */
type Leg = { cum: number[]; arrive: number[]; depart: number[] };

export type LinePath = {
  color: string;
  cars: number;
  /** 尖峰列車數；離峰依 offPeak 減班 */
  trains: number;
  offPeak: number;
  sp: SmoothPath;
  /** 沿路徑距離處，軌道中心離中線的距離（站內張開、站外靠近） */
  off: (s: number) => number;
  stationIds: number[];
  /** 各站是否停靠（快車通過不停） */
  stopsAt: boolean[];
  fwd: Leg;
  /** 回程：站序反向，行進距離從終點站算起 */
  rev: Leg;
  total: number;
  oneWay: number;
  roundTrip: number;
};

/** 時間比例 f 對應的距離比例：加速、巡航、減速三段（梯形速度曲線） */
function easeTrapezoid(f: number, q = ACCEL_FRACTION): number {
  if (f <= 0) return 0;
  if (f >= 1) return 1;
  const k = 2 * q * (1 - q);
  if (f < q) return (f * f) / k;
  if (f < 1 - q) return q / (2 * (1 - q)) + (f - q) / (1 - q);
  const g = 1 - f;
  return 1 - (g * g) / k;
}

function makeLeg(
  cum: number[],
  straight: number[],
  speedKmh: number,
  dwell: number,
  stopsAt: boolean[]
): Leg {
  const arrive = [0];
  const depart = [0];
  const n = cum.length;
  for (let k = 0; k < n - 1; k++) {
    arrive.push(depart[k] + (straight[k] / 1000 / speedKmh) * 60);
    depart.push(arrive[k + 1] + (k + 1 < n - 1 && stopsAt[k + 1] ? dwell : 0));
  }
  return { cum, arrive, depart };
}

/**
 * 預先算好每個區間的行駛時刻表；路網不變時可重用。
 * 站間行駛時間以直線站距計算（與模擬一致），只是沿曲線行走；通過站不停車。
 */
export function buildPaths(
  stations: Station[],
  lines: Line[],
  routes?: Routes
): LinePath[] {
  const smap = new Map(stations.map(s => [s.id, s]));
  const out: LinePath[] = [];
  for (const line of lines) {
    if (line.stationIds.length < 2) continue;
    const sys = SYSTEMS[line.system];
    for (const svc of line.services) {
      const trains = serviceTrains(line, svc);
      const { ids, stops: stopsAt } = serviceSpan(line, svc);
      const path = trains >= 1 ? pathOf(smap, ids, routes) : null;
      if (!path) continue;
      const { stops, sp } = path;
      const n = stops.length;
      const total = sp.cum[sp.cum.length - 1];
      const cumF = sp.stationIdx.map(i => sp.cum[i]);
      const straight = stops
        .slice(0, -1)
        .map((p, k) =>
          Math.hypot(stops[k + 1][0] - p[0], stops[k + 1][1] - p[1])
        );
      const cumR = cumF.map((_, j) => total - cumF[n - 1 - j]);
      const fwd = makeLeg(cumF, straight, sys.speedKmh, sys.dwellMin, stopsAt);
      const rev = makeLeg(
        cumR,
        straight.slice().reverse(),
        sys.speedKmh,
        sys.dwellMin,
        stopsAt.slice().reverse()
      );
      const oneWay = fwd.arrive[n - 1];
      const roundTrip = 2 * oneWay + 2 * TURNAROUND_MIN;
      out.push({
        color: line.color,
        cars: line.cars,
        // 同向列車不能追撞，班次受最短發車間隔限制（與模擬一致）
        trains: Math.min(trains, maxTrains(roundTrip)),
        offPeak: line.offPeak,
        sp,
        off: trackOffsetFn(sp, platformLen(line.cars)),
        stationIds: ids,
        stopsAt,
        fwd,
        rev,
        total,
        oneWay,
        roundTrip
      });
    }
  }
  return out;
}

/** 時鐘 tMin 時在線上運行的列車數 */
const activeTrains = (p: LinePath, tMin: number) =>
  Math.max(1, Math.round(p.trains * trainFactor(tMin / 60, p.offPeak)));

/** 該行駛方向上，第 u 分鐘時列車中心的行進距離：站停時不動，站間加速、巡航、減速 */
function distanceAt(leg: Leg, u: number): number {
  const n = leg.cum.length;
  for (let k = 0; k < n - 1; k++) {
    if (u <= leg.arrive[k + 1]) {
      if (u <= leg.depart[k]) return leg.cum[k];
      const f = (u - leg.depart[k]) / (leg.arrive[k + 1] - leg.depart[k] || 1);
      return leg.cum[k] + easeTrapezoid(f) * (leg.cum[k + 1] - leg.cum[k]);
    }
  }
  return leg.cum[n - 1];
}

type Car = { a: XY; b: XY; color: string };

const smoothstep = (x: number) => {
  const t = Math.min(1, Math.max(0, x));
  return t * t * (3 - 2 * t);
};
/** 折返停靠中，列車橫移換軌的時間範圍（佔停靠時間的比例）；晚於乘客上車的時段 */
const SLIDE_FROM = 0.78;
const SLIDE_TO = 0.98;

/** 時鐘 tMin（分）時，所有列車每一節車廂的起訖點（平面座標） */
function cars(paths: LinePath[], tMin: number): Car[] {
  const out: Car[] = [];
  for (const p of paths) {
    const n = p.cars;
    const len = carLen(p.cars);
    const half = trainLen(p.cars) / 2;
    const count = activeTrains(p, tMin);
    for (let i = 0; i < count; i++) {
      const u =
        (((tMin + (i * p.roundTrip) / count) % p.roundTrip) + p.roundTrip) %
        p.roundTrip;
      let dir = 1;
      let center: number;
      // 靠右行駛：去程走路徑右側（−1），回程走左側（+1）；折返時在終點站橫移換軌
      let lane = -1;
      const slide = (x: number) =>
        smoothstep((x - SLIDE_FROM) / (SLIDE_TO - SLIDE_FROM));
      if (u < p.oneWay) {
        center = distanceAt(p.fwd, u);
      } else if (u < p.oneWay + TURNAROUND_MIN) {
        center = p.fwd.cum[p.fwd.cum.length - 1];
        lane = -1 + 2 * slide((u - p.oneWay) / TURNAROUND_MIN);
      } else if (u < 2 * p.oneWay + TURNAROUND_MIN) {
        dir = -1;
        lane = 1;
        center = distanceAt(p.rev, u - p.oneWay - TURNAROUND_MIN);
      } else {
        dir = -1;
        lane =
          1 - 2 * slide((u - 2 * p.oneWay - TURNAROUND_MIN) / TURNAROUND_MIN);
        center = p.rev.cum[p.rev.cum.length - 1];
      }
      const phys = (x: number) => (dir > 0 ? x : p.total - x);
      const at = (s: number) => offsetAt(p.sp, s, lane * p.off(s));
      for (let k = 0; k < n; k++) {
        const h = center + half - k * (len + CAR_GAP);
        out.push({
          a: at(phys(h - len)),
          b: at(phys(h)),
          color: p.color
        });
      }
    }
  }
  return out;
}

const prism = (
  ring: [number, number][],
  b: number,
  t: number,
  c: string
): Feature => ({
  type: 'Feature',
  properties: { b, t, c },
  geometry: { type: 'Polygon', coordinates: [ring] }
});

/** 3D：白色車身加線色車頂 */
export function trainFeatures(paths: LinePath[], tMin: number): Feature[] {
  const out: Feature[] = [];
  for (const c of cars(paths, tMin)) {
    out.push(
      prism(
        quadXY(c.a, c.b, BODY_HALF_W),
        DECK_TOP,
        DECK_TOP + BODY_H,
        BODY_COLOR
      ),
      prism(
        quadXY(c.a, c.b, ROOF_HALF_W),
        DECK_TOP + BODY_H,
        DECK_TOP + BODY_H + ROOF_H,
        c.color
      )
    );
  }
  return out;
}

function tint(hex: string, amount: number): string {
  const n = Number.parseInt(hex.slice(1), 16);
  const mix = (v: number) => Math.round(v + (255 - v) * amount);
  return `rgb(${mix((n >> 16) & 255)},${mix((n >> 8) & 255)},${mix(n & 255)})`;
}

/** 2D：車廂為線色淡化後的長方形，白邊由圖層繪製 */
export function trainFeatures2d(paths: LinePath[], tMin: number): Feature[] {
  return cars(paths, tMin).map(c => ({
    type: 'Feature',
    properties: { c: tint(c.color, 0.62) },
    geometry: {
      type: 'Polygon',
      coordinates: [quadXY(c.a, c.b, CAR_2D_HALF_W)]
    }
  }));
}

export type Arrival = {
  stationId: number;
  capacity: number;
  /** 列車停穩的時刻（分，時鐘） */
  t: number;
  /** 停靠時間（分） */
  dwell: number;
  /** 各節車廂中心相對於車站中心的沿軌距離（公尺），即車門位置 */
  doors: number[];
  /** 列車停靠的軌道在路徑的哪一側：−1 右、+1 左，與 u 一起決定車門在月台的哪一邊 */
  side: number;
  /** 該路徑在車站處的行進切線 */
  u: XY;
};

/**
 * 時鐘由 t0 走到 t1（分，連續不折返）之間，哪些列車停穩進站。
 * 每班列車每個週期在每站進站兩次（去程、回程）；兩端終點站各一次，停靠 TURNAROUND_MIN。
 */
export function trainArrivals(
  paths: LinePath[],
  t0: number,
  t1: number
): Arrival[] {
  const out: Arrival[] = [];
  if (t1 <= t0) return out;
  for (const p of paths) {
    const capacity = p.cars * CAR_CAPACITY;
    const doors = doorOffsets(p.cars);
    const n = p.stationIds.length;
    const count = activeTrains(p, t0);
    for (let i = 0; i < count; i++) {
      const offset = (i * p.roundTrip) / count;
      for (let k = 0; k < n; k++) {
        if (!p.stopsAt[k]) continue;
        const tangent = stationFrame(p.sp, k).u;
        const stops: { u: number; dwell: number; side: number }[] = [];
        if (k >= 1) {
          stops.push({
            side: -1,
            u: p.fwd.arrive[k],
            dwell:
              k === n - 1 ? TURNAROUND_MIN : p.fwd.depart[k] - p.fwd.arrive[k]
          });
        }
        const j = n - 1 - k;
        if (j >= 1) {
          stops.push({
            side: 1,
            u: p.oneWay + TURNAROUND_MIN + p.rev.arrive[j],
            dwell:
              j === n - 1 ? TURNAROUND_MIN : p.rev.depart[j] - p.rev.arrive[j]
          });
        }
        for (const s of stops) {
          const m = Math.floor((t0 - offset - s.u) / p.roundTrip) + 1;
          const T = offset + s.u + m * p.roundTrip;
          if (T > t0 && T <= t1) {
            out.push({
              stationId: p.stationIds[k],
              capacity,
              t: T,
              dwell: s.dwell,
              doors,
              side: s.side,
              u: tangent
            });
          }
        }
      }
    }
  }
  return out;
}
