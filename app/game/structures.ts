import type { Feature } from 'geojson';
import { fromXY } from './geo';
import { pointOn, stationFrame, type NetLine, type XY } from './path';
import {
  PLATFORM_CENTER,
  PLATFORM_HALF,
  PLATFORM_INNER,
  PLATFORM_OUTER
} from './station';
import { platformLen as platformLenOf } from './systems';

// 比實際高架（約 12 m）略高，市中心的高樓才不會把橋面完全擋住
export const DECK_BASE = 20;
export const DECK_TOP = 23;
const DECK_HALF_W = 5;
const DECK_COLOR = '#d4d4d8';
/** 橋面兩側的護欄：用路線色點綴，橋身本體保持混凝土灰 */
const RAIL_HALF_W = 0.35;
const RAIL_HEIGHT = 0.7;
const PIER_SPACING = 28;
const PIER_HALF = 1.1;
const PIER_COLOR = '#8f8b84';
/** 月台表面高度（公尺） */
export const PLATFORM_TOP = DECK_TOP + 0.6;
const CANOPY_BASE = DECK_TOP + 3.2;
const CANOPY_TOP = CANOPY_BASE + 0.7;
const POST_HALF = 0.5;
/** 雨棚只蓋月台外側（離軌道中線 10.4–13.2 m），內側留空，從上方才看得到等車的乘客 */
const CANOPY_CENTER = 11.8;
const CANOPY_HALF = 1.4;
const STRIP_HALF_W = 2.4;
const STRIP_JOIN = 0.6;

type Ring = [number, number][];

/** 以 a→b 為軸、半寬 halfW 的矩形環（經緯度），兩端各外延 ext 公尺 */
export function quadXY(a: XY, b: XY, halfW: number, ext = 0): Ring {
  const dx = b[0] - a[0];
  const dy = b[1] - a[1];
  const len = Math.hypot(dx, dy) || 1;
  const u: XY = [dx / len, dy / len];
  const n: XY = [-u[1], u[0]];
  const s: XY = [a[0] - u[0] * ext, a[1] - u[1] * ext];
  const e: XY = [b[0] + u[0] * ext, b[1] + u[1] * ext];
  const c = (p: XY, sign: number) =>
    fromXY([p[0] + n[0] * halfW * sign, p[1] + n[1] * halfW * sign]);
  const ring = [c(s, 1), c(e, 1), c(e, -1), c(s, -1)];
  return [...ring, ring[0]];
}

/** 兩端為半圓的長條（膠囊形），中心 c、方向 u、總長 len、半寬 halfW */
export function capsule(c: XY, u: XY, len: number, halfW: number): Ring {
  const n: XY = [-u[1], u[0]];
  const half = Math.max(len / 2 - halfW, 0);
  const pts: XY[] = [];
  const steps = 8;
  for (let i = 0; i <= steps; i++) {
    const a = -Math.PI / 2 + (Math.PI * i) / steps;
    const x = Math.cos(a) * halfW;
    const y = Math.sin(a) * halfW;
    pts.push([
      c[0] + u[0] * (half + x) + n[0] * y,
      c[1] + u[1] * (half + x) + n[1] * y
    ]);
  }
  for (let i = 0; i <= steps; i++) {
    const a = Math.PI / 2 + (Math.PI * i) / steps;
    const x = Math.cos(a) * halfW;
    const y = Math.sin(a) * halfW;
    pts.push([
      c[0] - u[0] * half + u[0] * x + n[0] * y,
      c[1] - u[1] * half + u[1] * x + n[1] * y
    ]);
  }
  const ring = pts.map(fromXY);
  return [...ring, ring[0]];
}

function prism(ring: Ring, base: number, top: number, color: string): Feature {
  return {
    type: 'Feature',
    properties: { b: base, t: top, c: color },
    geometry: { type: 'Polygon', coordinates: [ring] }
  };
}

function box(
  p: XY,
  u: XY,
  half: number,
  base: number,
  top: number,
  color: string
): Feature {
  const a: XY = [p[0] - u[0] * half, p[1] - u[1] * half];
  const b: XY = [p[0] + u[0] * half, p[1] + u[1] * half];
  return prism(quadXY(a, b, half), base, top, color);
}

/** 橋面、橋墩、車站月台與雨棚；只取決於路網形狀，與載客率無關 */
export function staticStructures(net: NetLine[]): Feature[] {
  const out: Feature[] = [];
  for (const { line, sp } of net) {
    const platformLen = platformLenOf(line.cars);
    const canopyLen = platformLen - 10;
    for (let i = 0; i < sp.pts.length - 1; i++) {
      const a = sp.pts[i];
      const b = sp.pts[i + 1];
      out.push(
        prism(quadXY(a, b, DECK_HALF_W, 1), DECK_BASE, DECK_TOP, DECK_COLOR)
      );
      const len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
      const n: XY = [-(b[1] - a[1]) / len, (b[0] - a[0]) / len];
      const rail = DECK_HALF_W - RAIL_HALF_W;
      for (const side of [1, -1]) {
        out.push(
          prism(
            quadXY(
              [a[0] + n[0] * rail * side, a[1] + n[1] * rail * side],
              [b[0] + n[0] * rail * side, b[1] + n[1] * rail * side],
              RAIL_HALF_W,
              1
            ),
            DECK_TOP,
            DECK_TOP + RAIL_HEIGHT,
            line.color
          )
        );
      }
    }
    const total = sp.cum[sp.cum.length - 1];
    for (let d = PIER_SPACING / 2; d < total; d += PIER_SPACING) {
      const { p, u } = pointOn(sp, d);
      out.push(box(p, u, PIER_HALF, 0, DECK_BASE, PIER_COLOR));
    }
    sp.stationIdx.forEach((_, k) => {
      const { p, u } = stationFrame(sp, k);
      const n: XY = [-u[1], u[0]];
      const at = (along: number, lateral = 0): XY => [
        p[0] + u[0] * along + n[0] * lateral,
        p[1] + u[1] * along + n[1] * lateral
      ];
      for (const side of [1, -1]) {
        const c = side * PLATFORM_CENTER;
        // 側月台與雨棚
        out.push(
          prism(
            quadXY(
              at(-platformLen / 2, c),
              at(platformLen / 2, c),
              PLATFORM_HALF
            ),
            DECK_BASE,
            PLATFORM_TOP,
            '#e2e8f0'
          ),
          prism(
            quadXY(
              at(-canopyLen / 2, side * CANOPY_CENTER),
              at(canopyLen / 2, side * CANOPY_CENTER),
              CANOPY_HALF
            ),
            CANOPY_BASE,
            CANOPY_TOP,
            '#94a3b8'
          ),
          // 沿月台內緣的黃色安全線
          prism(
            quadXY(
              at(-platformLen / 2 + 2, side * (PLATFORM_INNER + 0.4)),
              at(platformLen / 2 - 2, side * (PLATFORM_INNER + 0.4)),
              0.3
            ),
            PLATFORM_TOP,
            PLATFORM_TOP + 0.06,
            '#f59e0b'
          )
        );
        // 雨棚外緣的柱子，以及月台底下的橋墩
        for (
          let a = -canopyLen / 2 + 3;
          a <= canopyLen / 2 - 3 + 1e-6;
          a += 22
        ) {
          out.push(
            box(
              at(a, side * (PLATFORM_OUTER - 0.6)),
              u,
              POST_HALF,
              PLATFORM_TOP,
              CANOPY_BASE,
              '#94a3b8'
            )
          );
        }
        for (const a of [-platformLen / 2 + 3, 0, platformLen / 2 - 3]) {
          out.push(box(at(a, c), u, PIER_HALF, 0, DECK_BASE, PIER_COLOR));
        }
      }
    });
  }
  return out;
}

/** 橋面頂部的載客率色帶；每個車站間區段一個顏色 */
export function loadStrips(
  net: NetLine[],
  pick: (netLine: NetLine, k: number) => Record<string, string | number>
): Feature[] {
  const out: Feature[] = [];
  for (const nl of net) {
    const { sp } = nl;
    for (let k = 0; k < sp.stationIdx.length - 1; k++) {
      const props = { ...pick(nl, k), b: DECK_TOP, t: DECK_TOP + 0.5 };
      for (let i = sp.stationIdx[k]; i < sp.stationIdx[k + 1]; i++) {
        out.push({
          type: 'Feature',
          properties: props,
          geometry: {
            type: 'Polygon',
            coordinates: [
              quadXY(sp.pts[i], sp.pts[i + 1], STRIP_HALF_W, STRIP_JOIN)
            ]
          }
        });
      }
    }
  }
  return out;
}

/** 2D 站體：軌道兩旁各一條圓角側月台，內緣有黃色安全線 */
export function platforms2d(net: NetLine[]): Feature[] {
  const out: Feature[] = [];
  for (const { line, sp } of net) {
    const len = platformLenOf(line.cars);
    sp.stationIdx.forEach((_, k) => {
      const { p, u } = stationFrame(sp, k);
      const n: XY = [-u[1], u[0]];
      for (const side of [1, -1]) {
        const mid = (lateral: number, along = 0): XY => [
          p[0] + u[0] * along + n[0] * side * lateral,
          p[1] + u[1] * along + n[1] * side * lateral
        ];
        out.push({
          type: 'Feature',
          properties: {},
          geometry: {
            type: 'Polygon',
            coordinates: [capsule(mid(PLATFORM_CENTER), u, len, PLATFORM_HALF)]
          }
        });
        out.push({
          type: 'Feature',
          properties: {},
          geometry: {
            type: 'LineString',
            coordinates: [
              fromXY(mid(PLATFORM_INNER + 0.5, -len / 2 + PLATFORM_HALF)),
              fromXY(mid(PLATFORM_INNER + 0.5, len / 2 - PLATFORM_HALF))
            ]
          }
        });
      }
    });
  }
  return out;
}
