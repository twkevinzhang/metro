import type { XY } from './path';

/**
 * 可穿越的面（公園、山坡空地）：沒有現成的路，所以在路徑附近切成方格，
 * 格子中心落在多邊形內就可通行，成本與道路相同（以長度計）。
 */
export type FreePoly = {
  box: [number, number, number, number];
  /** 外環與孔洞；奇偶規則 */
  rings: XY[][];
};

export type FreeArea = {
  ox: number;
  oy: number;
  /** 格子邊長（公尺） */
  cs: number;
  w: number;
  h: number;
  walk: Uint8Array;
};

const MIN_CELL_M = 10;
const MAX_CELLS = 1_000_000;
/** 檢查直線是否整段在可通行區內時的取樣間距 */
const SAMPLE_M = 4;

/** 在 box（平面座標）內把多邊形切成格子；沒有任何格子可通行時回傳 null */
export function rasterize(
  polys: FreePoly[],
  box: [number, number, number, number]
): FreeArea | null {
  const [x0, y0, x1, y1] = box;
  const cs = Math.max(
    MIN_CELL_M,
    Math.ceil(Math.sqrt(((x1 - x0) * (y1 - y0)) / MAX_CELLS))
  );
  const w = Math.ceil((x1 - x0) / cs);
  const h = Math.ceil((y1 - y0) / cs);
  if (w <= 0 || h <= 0) return null;
  const walk = new Uint8Array(w * h);
  let any = false;
  const xs: number[] = [];
  for (const poly of polys) {
    const [px0, py0, px1, py1] = poly.box;
    if (px1 < x0 || px0 > x1 || py1 < y0 || py0 > y1) continue;
    const r0 = Math.max(0, Math.floor((py0 - y0) / cs));
    const r1 = Math.min(h - 1, Math.floor((py1 - y0) / cs));
    for (let iy = r0; iy <= r1; iy++) {
      const y = y0 + (iy + 0.5) * cs;
      xs.length = 0;
      for (const ring of poly.rings)
        for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
          const [xi, yi] = ring[i];
          const [xj, yj] = ring[j];
          if (yi > y !== yj > y)
            xs.push(xi + ((y - yi) * (xj - xi)) / (yj - yi));
        }
      xs.sort((p, q) => p - q);
      for (let k = 0; k + 1 < xs.length; k += 2) {
        const c0 = Math.max(0, Math.ceil((xs[k] - x0) / cs - 0.5));
        const c1 = Math.min(w - 1, Math.floor((xs[k + 1] - x0) / cs - 0.5));
        for (let ix = c0; ix <= c1; ix++) {
          walk[iy * w + ix] = 1;
          any = true;
        }
      }
    }
  }
  return any ? { ox: x0, oy: y0, cs, w, h, walk } : null;
}

/** 座標所在的格子編號；範圍外為 -1 */
export function cellAt(f: FreeArea, x: number, y: number): number {
  const ix = Math.floor((x - f.ox) / f.cs);
  const iy = Math.floor((y - f.oy) / f.cs);
  return ix >= 0 && iy >= 0 && ix < f.w && iy < f.h ? iy * f.w + ix : -1;
}

export const cellCenter = (f: FreeArea, c: number): XY => [
  f.ox + ((c % f.w) + 0.5) * f.cs,
  f.oy + (Math.floor(c / f.w) + 0.5) * f.cs
];

export function walkable(f: FreeArea, x: number, y: number): boolean {
  const c = cellAt(f, x, y);
  return c >= 0 && f.walk[c] === 1;
}

/** p→q 的直線是否整段都在可通行區內 */
export function segmentFree(f: FreeArea, p: XY, q: XY): boolean {
  const n = Math.max(
    1,
    Math.ceil(Math.hypot(q[0] - p[0], q[1] - p[1]) / SAMPLE_M)
  );
  for (let k = 0; k <= n; k++)
    if (
      !walkable(
        f,
        p[0] + ((q[0] - p[0]) * k) / n,
        p[1] + ((q[1] - p[1]) * k) / n
      )
    )
      return false;
  return true;
}
