import type { Feature } from 'geojson';
import { toXY } from './geo';
import { DECK_TOP, quad } from './structures';
import { SYSTEMS, TURNAROUND_MIN } from './systems';
import type { Line, Station } from './types';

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

type XY = [number, number];

export type LinePath = {
  color: string;
  system: Line['system'];
  trains: number;
  pts: XY[];
  cum: number[]; // 各站的累積距離
  arrive: number[]; // 單程中抵達各站的時間（分）
  depart: number[]; // 單程中離開各站的時間（分）
  total: number;
  oneWay: number;
  roundTrip: number;
};

/** 依路網形狀與系統參數預先算好每條線的行駛時刻表；路網不變時可重用 */
export function buildPaths(stations: Station[], lines: Line[]): LinePath[] {
  const smap = new Map(stations.map(s => [s.id, s]));
  const out: LinePath[] = [];
  for (const l of lines) {
    const pts = l.stationIds
      .map(id => smap.get(id))
      .filter((s): s is Station => !!s)
      .map(s => toXY(s.lon, s.lat));
    if (pts.length < 2) continue;
    const sys = SYSTEMS[l.system];
    const cum = [0];
    const arrive = [0];
    const depart = [0];
    for (let k = 0; k < pts.length - 1; k++) {
      const len = Math.hypot(
        pts[k + 1][0] - pts[k][0],
        pts[k + 1][1] - pts[k][1]
      );
      cum.push(cum[k] + len);
      arrive.push(depart[k] + (len / 1000 / sys.speedKmh) * 60);
      depart.push(arrive[k + 1] + (k + 1 < pts.length - 1 ? sys.dwellMin : 0));
    }
    const oneWay = arrive[pts.length - 1];
    out.push({
      color: l.color,
      system: l.system,
      trains: Math.max(1, l.trains),
      pts,
      cum,
      arrive,
      depart,
      total: cum[cum.length - 1],
      oneWay,
      roundTrip: 2 * oneWay + 2 * TURNAROUND_MIN
    });
  }
  return out;
}

/** 單程中第 u 分鐘時車頭沿線距離（含站停） */
function distanceAt(p: LinePath, u: number): number {
  for (let k = 0; k < p.pts.length - 1; k++) {
    if (u <= p.arrive[k + 1]) {
      if (u < p.depart[k]) return p.cum[k];
      const run = p.arrive[k + 1] - p.depart[k] || 1;
      return p.cum[k] + ((u - p.depart[k]) / run) * (p.cum[k + 1] - p.cum[k]);
    }
  }
  return p.total;
}

function pointAt(p: LinePath, s: number): [number, number] {
  let k = 0;
  while (k < p.pts.length - 2 && s > p.cum[k + 1]) k++;
  const seg = p.cum[k + 1] - p.cum[k] || 1;
  const f = Math.min(1, Math.max(0, (s - p.cum[k]) / seg));
  const x = p.pts[k][0] + (p.pts[k + 1][0] - p.pts[k][0]) * f;
  const y = p.pts[k][1] + (p.pts[k + 1][1] - p.pts[k][1]) * f;
  const [x1] = toXY(1, 0);
  const [, y1] = toXY(0, 1);
  return [x / x1, y / y1];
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

/** 時鐘 tMin（分）時，所有列車每節車廂的立體塊 */
export function trainFeatures(paths: LinePath[], tMin: number): Feature[] {
  const out: Feature[] = [];
  for (const p of paths) {
    const { cars, len } = CONSIST[p.system];
    for (let i = 0; i < p.trains; i++) {
      const u =
        (((tMin + (i * p.roundTrip) / p.trains) % p.roundTrip) + p.roundTrip) %
        p.roundTrip;
      const turn = TURNAROUND_MIN;
      let dir = 1;
      let head: number;
      if (u < p.oneWay) {
        head = distanceAt(p, u);
      } else if (u < p.oneWay + turn) {
        head = p.total;
      } else if (u < 2 * p.oneWay + turn) {
        dir = -1;
        head = distanceAt(p, u - p.oneWay - turn);
      } else {
        dir = -1;
        head = p.total;
      }
      const phys = (x: number) => (dir > 0 ? x : p.total - x);
      for (let k = 0; k < cars; k++) {
        const h = head - k * (len + CAR_GAP);
        const a = Math.max(h - len, 0);
        if (h <= 0 || h - a < 2) continue;
        const A = pointAt(p, phys(a));
        const B = pointAt(p, phys(h));
        out.push(
          prism(
            quad(A, B, BODY_HALF_W),
            DECK_TOP,
            DECK_TOP + BODY_H,
            BODY_COLOR
          ),
          prism(
            quad(A, B, ROOF_HALF_W),
            DECK_TOP + BODY_H,
            DECK_TOP + BODY_H + ROOF_H,
            p.color
          )
        );
      }
    }
  }
  return out;
}
