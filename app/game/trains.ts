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

export type LinePath = {
  color: string;
  system: Line['system'];
  trains: number;
  sp: SmoothPath;
  stationIds: number[];
  /** 各站的曲線距離 */
  stationCum: number[];
  arrive: number[]; // 單程中抵達各站的時間（分）
  depart: number[]; // 單程中離開各站的時間（分）
  total: number;
  oneWay: number;
  roundTrip: number;
};

/**
 * 預先算好每條線的行駛時刻表；路網不變時可重用。
 * 站間行駛時間以直線站距計算（與模擬的 lineTiming 一致），只是沿曲線行走。
 */
export function buildPaths(net: NetLine[]): LinePath[] {
  return net.map(({ line, stops, sp }) => {
    const sys = SYSTEMS[line.system];
    const arrive = [0];
    const depart = [0];
    for (let k = 0; k < stops.length - 1; k++) {
      const len = Math.hypot(
        stops[k + 1][0] - stops[k][0],
        stops[k + 1][1] - stops[k][1]
      );
      arrive.push(depart[k] + (len / 1000 / sys.speedKmh) * 60);
      depart.push(
        arrive[k + 1] + (k + 1 < stops.length - 1 ? sys.dwellMin : 0)
      );
    }
    const oneWay = arrive[stops.length - 1];
    return {
      color: line.color,
      system: line.system,
      trains: Math.max(1, line.trains),
      sp,
      stationIds: line.stationIds.slice(),
      stationCum: sp.stationIdx.map(i => sp.cum[i]),
      arrive,
      depart,
      total: sp.cum[sp.cum.length - 1],
      oneWay,
      roundTrip: 2 * oneWay + 2 * TURNAROUND_MIN
    };
  });
}

/** 單程中第 u 分鐘時車頭沿曲線的距離（含站停） */
function distanceAt(p: LinePath, u: number): number {
  const n = p.stationCum.length;
  for (let k = 0; k < n - 1; k++) {
    if (u <= p.arrive[k + 1]) {
      if (u < p.depart[k]) return p.stationCum[k];
      const run = p.arrive[k + 1] - p.depart[k] || 1;
      return (
        p.stationCum[k] +
        ((u - p.depart[k]) / run) * (p.stationCum[k + 1] - p.stationCum[k])
      );
    }
  }
  return p.total;
}

type Car = { a: XY; b: XY; color: string };

/** 時鐘 tMin（分）時，所有列車每一節車廂的起訖點（平面座標） */
function cars(paths: LinePath[], tMin: number): Car[] {
  const out: Car[] = [];
  for (const p of paths) {
    const { cars: n, len } = CONSIST[p.system];
    for (let i = 0; i < p.trains; i++) {
      const u =
        (((tMin + (i * p.roundTrip) / p.trains) % p.roundTrip) + p.roundTrip) %
        p.roundTrip;
      let dir = 1;
      let head: number;
      if (u < p.oneWay) {
        head = distanceAt(p, u);
      } else if (u < p.oneWay + TURNAROUND_MIN) {
        head = p.total;
      } else if (u < 2 * p.oneWay + TURNAROUND_MIN) {
        dir = -1;
        head = distanceAt(p, u - p.oneWay - TURNAROUND_MIN);
      } else {
        dir = -1;
        head = p.total;
      }
      const phys = (x: number) => (dir > 0 ? x : p.total - x);
      for (let k = 0; k < n; k++) {
        const h = head - k * (len + CAR_GAP);
        const a = Math.max(h - len, 0);
        if (h <= 0 || h - a < 2) continue;
        out.push({
          a: pointOn(p.sp, phys(a)).p,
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

export type Arrival = { stationId: number; capacity: number };

/**
 * 時鐘由 t0 走到 t1（分，連續不折返）之間，哪些列車進站。
 * 每班列車每個週期在每站進站兩次（去程、回程）。capacity 為單班車的載客量。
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
    for (let i = 0; i < p.trains; i++) {
      const offset = (i * p.roundTrip) / p.trains;
      for (let k = 0; k < p.stationIds.length; k++) {
        const times = [
          p.arrive[k],
          p.oneWay + TURNAROUND_MIN + (p.oneWay - p.depart[k])
        ];
        for (const u of times) {
          const m = Math.floor((t0 - offset - u) / p.roundTrip) + 1;
          const T = offset + u + m * p.roundTrip;
          if (T > t0 && T <= t1) {
            out.push({ stationId: p.stationIds[k], capacity });
          }
        }
      }
    }
  }
  return out;
}
