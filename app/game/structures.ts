import type { Feature } from 'geojson';
import { fromXY } from './geo';
import { pointOn, stationFrame, type NetLine, type XY } from './path';
import {
  DECK_SHOULDER,
  ISLAND_HALF,
  TRAIN_HALF_W,
  trackOffsetFn
} from './tracks';
import { platformLen as platformLenOf } from './systems';

// 比實際高架（約 12 m）略高，市中心的高樓才不會把橋面完全擋住
export const DECK_BASE = 20;
export const DECK_TOP = 23;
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
/** 島式月台的雨棚只蓋中線一窄條，兩側等車的乘客從上方仍看得到 */
const CANOPY_HALF = 0.6;
const CANOPY_POST_LATERAL = 0.6;
/** 載客率色帶：沿每條軌道中心的窄帶 */
const STRIP_HALF_W = 0.9;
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

/**
 * 沿 a→b 的帶狀多邊形：兩端各自有橫向中心位置（lat）與半寬（hw），
 * 用來畫隨站內外變寬的橋面、護欄與載客率色帶；兩端各外延 ext 公尺。
 */
function bandXY(
  a: XY,
  b: XY,
  latA: number,
  latB: number,
  hwA: number,
  hwB: number,
  ext = 0
): Ring {
  const dx = b[0] - a[0];
  const dy = b[1] - a[1];
  const len = Math.hypot(dx, dy) || 1;
  const u: XY = [dx / len, dy / len];
  const n: XY = [-u[1], u[0]];
  const s: XY = [a[0] - u[0] * ext, a[1] - u[1] * ext];
  const e: XY = [b[0] + u[0] * ext, b[1] + u[1] * ext];
  const c = (p: XY, lat: number) =>
    fromXY([p[0] + n[0] * lat, p[1] + n[1] * lat]);
  const ring = [
    c(s, latA + hwA),
    c(e, latB + hwB),
    c(e, latB - hwB),
    c(s, latA - hwA)
  ];
  return [...ring, ring[0]];
}

const deckHalf = (off: number) => off + TRAIN_HALF_W + DECK_SHOULDER;

/** 橋面、橋墩、車站月台與雨棚；只取決於路網形狀，與載客率無關 */
export function staticStructures(net: NetLine[]): Feature[] {
  const out: Feature[] = [];
  for (const { line, sp } of net) {
    const platformLen = platformLenOf(line.cars);
    const canopyLen = platformLen - 10;
    const off = trackOffsetFn(sp, platformLen);
    for (let i = 0; i < sp.pts.length - 1; i++) {
      const a = sp.pts[i];
      const b = sp.pts[i + 1];
      const ha = deckHalf(off(sp.cum[i]));
      const hb = deckHalf(off(sp.cum[i + 1]));
      out.push(
        prism(bandXY(a, b, 0, 0, ha, hb, 1), DECK_BASE, DECK_TOP, DECK_COLOR)
      );
      for (const side of [1, -1]) {
        out.push(
          prism(
            bandXY(
              a,
              b,
              side * (ha - RAIL_HALF_W),
              side * (hb - RAIL_HALF_W),
              RAIL_HALF_W,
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
      // 島式月台、中線窄雨棚、月台邊緣的黃色安全線
      out.push(
        prism(
          quadXY(at(-platformLen / 2), at(platformLen / 2), ISLAND_HALF),
          DECK_BASE,
          PLATFORM_TOP,
          '#e2e8f0'
        ),
        prism(
          quadXY(at(-canopyLen / 2), at(canopyLen / 2), CANOPY_HALF),
          CANOPY_BASE,
          CANOPY_TOP,
          '#94a3b8'
        )
      );
      for (const side of [1, -1]) {
        out.push(
          prism(
            quadXY(
              at(-platformLen / 2 + 2, side * (ISLAND_HALF - 0.4)),
              at(platformLen / 2 - 2, side * (ISLAND_HALF - 0.4)),
              0.3
            ),
            PLATFORM_TOP,
            PLATFORM_TOP + 0.06,
            '#f59e0b'
          )
        );
        // 雨棚的柱子
        for (
          let a = -canopyLen / 2 + 3;
          a <= canopyLen / 2 - 3 + 1e-6;
          a += 22
        ) {
          out.push(
            box(
              at(a, side * CANOPY_POST_LATERAL),
              u,
              POST_HALF,
              PLATFORM_TOP,
              CANOPY_BASE,
              '#94a3b8'
            )
          );
        }
      }
      // 月台底下的橋墩
      for (const a of [-platformLen / 2 + 3, 0, platformLen / 2 - 3]) {
        out.push(box(at(a), u, PIER_HALF, 0, DECK_BASE, PIER_COLOR));
      }
    });
  }
  return out;
}

/**
 * 橋面頂部的載客率色帶：每條軌道一條（去程在右、回程在左），每個車站間區段各一個顏色。
 * pick 回傳 cf（去程）與 cb（回程）兩個顏色與其他屬性。
 */
export function loadStrips(
  net: NetLine[],
  pick: (netLine: NetLine, k: number) => Record<string, string | number>
): Feature[] {
  const out: Feature[] = [];
  for (const nl of net) {
    const { sp, line } = nl;
    const off = trackOffsetFn(sp, platformLenOf(line.cars));
    for (let k = 0; k < sp.stationIdx.length - 1; k++) {
      const { cf, cb, ...rest } = pick(nl, k);
      for (const [side, c] of [
        [-1, cf],
        [1, cb]
      ] as const) {
        const props = { ...rest, c, b: DECK_TOP, t: DECK_TOP + 0.5 };
        for (let i = sp.stationIdx[k]; i < sp.stationIdx[k + 1]; i++) {
          out.push({
            type: 'Feature',
            properties: props,
            geometry: {
              type: 'Polygon',
              coordinates: [
                bandXY(
                  sp.pts[i],
                  sp.pts[i + 1],
                  side * off(sp.cum[i]),
                  side * off(sp.cum[i + 1]),
                  STRIP_HALF_W,
                  STRIP_HALF_W,
                  STRIP_JOIN
                )
              ]
            }
          });
        }
      }
    }
  }
  return out;
}

/** 2D 站體：兩軌之間一座圓角島式月台，兩側邊緣有黃色安全線 */
export function platforms2d(net: NetLine[]): Feature[] {
  const out: Feature[] = [];
  for (const { line, sp } of net) {
    const len = platformLenOf(line.cars);
    sp.stationIdx.forEach((_, k) => {
      const { p, u } = stationFrame(sp, k);
      const n: XY = [-u[1], u[0]];
      out.push({
        type: 'Feature',
        properties: {},
        geometry: {
          type: 'Polygon',
          coordinates: [capsule(p, u, len, ISLAND_HALF)]
        }
      });
      for (const side of [1, -1]) {
        const mid = (along: number): XY => [
          p[0] + u[0] * along + n[0] * side * (ISLAND_HALF - 0.5),
          p[1] + u[1] * along + n[1] * side * (ISLAND_HALF - 0.5)
        ];
        out.push({
          type: 'Feature',
          properties: {},
          geometry: {
            type: 'LineString',
            coordinates: [
              fromXY(mid(-len / 2 + ISLAND_HALF)),
              fromXY(mid(len / 2 - ISLAND_HALF))
            ]
          }
        });
      }
    });
  }
  return out;
}
