import type { Feature } from 'geojson';
import { pointOn, type NetLine, type SmoothPath, type XY } from './path';
import { DECK_TOP, quadXY } from './structures';
import { SYSTEMS, TURNAROUND_MIN } from './systems';
import type { Line } from './types';

/** 各系統的編組：節數與單節長度（公尺） */
const CONSIST = {
  heavy: { cars: 6, len: 20 },
  medium: { cars: 2, len: 17 }
} as const;
const CAR_GAP = 1.2;
const BODY_HALF_W = 2.0;
const BODY_H = 4.0;
const ROOF_HALF_W = 1.5;
const ROOF_H = 0.8;
const BODY_COLOR = '#ffffff';
const CAR_2D_HALF_W = 2.6;
/** 站間行駛時間中，加速與減速各佔的比例；其餘為等速巡航 */
const ACCEL_FRACTION = 0.25;

/** 沿行進方向的時刻表：各站的行進距離與抵達、離開時間（分） */
type Leg = { cum: number[]; arrive: number[]; depart: number[] };

export type LinePath = {
  color: string;
  system: Line['system'];
  trains: number;
  sp: SmoothPath;
  stationIds: number[];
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
  dwell: number
): Leg {
  const arrive = [0];
  const depart = [0];
  const n = cum.length;
  for (let k = 0; k < n - 1; k++) {
    arrive.push(depart[k] + (straight[k] / 1000 / speedKmh) * 60);
    depart.push(arrive[k + 1] + (k + 1 < n - 1 ? dwell : 0));
  }
  return { cum, arrive, depart };
}

/**
 * 預先算好每條線的行駛時刻表；路網不變時可重用。
 * 站間行駛時間以直線站距計算（與模擬的 lineTiming 一致），只是沿曲線行走。
 */
export function buildPaths(net: NetLine[]): LinePath[] {
  return net.map(({ line, stops, sp }) => {
    const sys = SYSTEMS[line.system];
    const n = stops.length;
    const total = sp.cum[sp.cum.length - 1];
    const cumF = sp.stationIdx.map(i => sp.cum[i]);
    const straight = stops
      .slice(0, -1)
      .map((p, k) =>
        Math.hypot(stops[k + 1][0] - p[0], stops[k + 1][1] - p[1])
      );
    const cumR = cumF.map((_, j) => total - cumF[n - 1 - j]);
    const fwd = makeLeg(cumF, straight, sys.speedKmh, sys.dwellMin);
    const rev = makeLeg(
      cumR,
      straight.slice().reverse(),
      sys.speedKmh,
      sys.dwellMin
    );
    const oneWay = fwd.arrive[n - 1];
    return {
      color: line.color,
      system: line.system,
      trains: Math.max(1, line.trains),
      sp,
      stationIds: line.stationIds.slice(),
      fwd,
      rev,
      total,
      oneWay,
      roundTrip: 2 * oneWay + 2 * TURNAROUND_MIN
    };
  });
}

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

function trainLength(system: Line['system']) {
  const { cars, len } = CONSIST[system];
  return cars * len + (cars - 1) * CAR_GAP;
}

/** 時鐘 tMin（分）時，所有列車每一節車廂的起訖點（平面座標） */
function cars(paths: LinePath[], tMin: number): Car[] {
  const out: Car[] = [];
  for (const p of paths) {
    const { cars: n, len } = CONSIST[p.system];
    const half = trainLength(p.system) / 2;
    for (let i = 0; i < p.trains; i++) {
      const u =
        (((tMin + (i * p.roundTrip) / p.trains) % p.roundTrip) + p.roundTrip) %
        p.roundTrip;
      let dir = 1;
      let center: number;
      if (u < p.oneWay) {
        center = distanceAt(p.fwd, u);
      } else if (u < p.oneWay + TURNAROUND_MIN) {
        center = p.fwd.cum[p.fwd.cum.length - 1];
      } else if (u < 2 * p.oneWay + TURNAROUND_MIN) {
        dir = -1;
        center = distanceAt(p.rev, u - p.oneWay - TURNAROUND_MIN);
      } else {
        dir = -1;
        center = p.rev.cum[p.rev.cum.length - 1];
      }
      const phys = (x: number) => (dir > 0 ? x : p.total - x);
      for (let k = 0; k < n; k++) {
        const h = center + half - k * (len + CAR_GAP);
        out.push({
          a: pointOn(p.sp, phys(h - len)).p,
          b: pointOn(p.sp, phys(h)).p,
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
    const capacity = SYSTEMS[p.system].capacity;
    const { cars: nCars, len } = CONSIST[p.system];
    const doors = Array.from(
      { length: nCars },
      (_, k) => (k - (nCars - 1) / 2) * (len + CAR_GAP)
    );
    const n = p.stationIds.length;
    for (let i = 0; i < p.trains; i++) {
      const offset = (i * p.roundTrip) / p.trains;
      for (let k = 0; k < n; k++) {
        const stops: { u: number; dwell: number }[] = [];
        if (k >= 1) {
          stops.push({
            u: p.fwd.arrive[k],
            dwell:
              k === n - 1 ? TURNAROUND_MIN : p.fwd.depart[k] - p.fwd.arrive[k]
          });
        }
        const j = n - 1 - k;
        if (j >= 1) {
          stops.push({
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
              doors
            });
          }
        }
      }
    }
  }
  return out;
}
