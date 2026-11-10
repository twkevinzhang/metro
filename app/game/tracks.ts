import { pointOn, type SmoothPath, type XY } from './path';

/**
 * 雙軌與島式月台的橫向配置（離路線中線的公尺數）。
 * 站外兩軌靠近；進站前在 TRACK_RAMP 內張開，站內兩軌之間夾一座島式月台。
 */
export const TRAIN_HALF_W = 2.0;
/** 站外：軌道中心離中線 */
export const TRACK_OUT = 2.5;
/** 站內：軌道中心離中線 */
export const TRACK_IN = 5.25;
/** 軌道張開與收攏的漸變距離（公尺），自月台端點起算 */
export const TRACK_RAMP = 50;
/** 島式月台半寬：軌道內側的車身邊緣再內縮 0.5 m 的間隙 */
export const ISLAND_HALF = TRACK_IN - TRAIN_HALF_W - 0.5;
/** 橋面在最外側車身之外的肩寬 */
export const DECK_SHOULDER = 0.75;
/** 站內橋面半寬 */
export const DECK_HALF_AT_STATION = TRACK_IN + TRAIN_HALF_W + DECK_SHOULDER;

/**
 * 沿路徑距離 s 處，軌道中心離中線的距離。月台範圍內為 TRACK_IN，
 * 離開月台後在 TRACK_RAMP 內平滑縮到 TRACK_OUT。
 */
export function trackOffsetFn(
  sp: SmoothPath,
  platformLen: number
): (s: number) => number {
  const centers = sp.stationIdx.map(i => sp.cum[i]);
  const half = platformLen / 2;
  return s => {
    let w = 0;
    for (const c of centers) {
      const d = Math.abs(s - c) - half;
      const t = d <= 0 ? 1 : d >= TRACK_RAMP ? 0 : 1 - d / TRACK_RAMP;
      if (t > w) w = t;
    }
    const e = w * w * (3 - 2 * w);
    return TRACK_OUT + (TRACK_IN - TRACK_OUT) * e;
  };
}

/** 路徑距離 s 處、向左（+）或向右（−）橫移 lateral 公尺的點 */
export function offsetAt(sp: SmoothPath, s: number, lateral: number): XY {
  const { p, u } = pointOn(sp, s);
  return [p[0] - u[1] * lateral, p[1] + u[0] * lateral];
}

/**
 * 沿著路徑 pts[i0..i1] 的取樣點，各自橫移 side × off(s)；side 為 +1（左）或 −1（右）。
 * 橫移方向取該點前後線段的平均切線，彎處才不會出現缺口。
 */
export function offsetLine(
  sp: SmoothPath,
  i0: number,
  i1: number,
  off: (s: number) => number,
  side: number
): XY[] {
  const out: XY[] = [];
  for (let i = i0; i <= i1; i++) {
    const a = sp.pts[Math.max(0, i - 1)];
    const b = sp.pts[Math.min(sp.pts.length - 1, i + 1)];
    const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    const ux = (b[0] - a[0]) / len;
    const uy = (b[1] - a[1]) / len;
    const o = side * off(sp.cum[i]);
    out.push([sp.pts[i][0] - uy * o, sp.pts[i][1] + ux * o]);
  }
  return out;
}
