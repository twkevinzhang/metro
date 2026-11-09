import type { Feature } from 'geojson';
import { toXY } from './geo';
import type { Line, Station } from './types';

/** 高架結構尺寸（公尺） */
// 比實際高架（約 12 m）略高，市中心的高樓才不會把橋面完全擋住
export const DECK_BASE = 20;
export const DECK_TOP = 23;
const DECK_HALF_W = 5;
const PIER_SPACING = 28;
const PIER_HALF = 1.1;
const PIER_COLOR = '#8f8b84';
const PLATFORM_LEN = 90;
const PLATFORM_HALF_W = 9;
const PLATFORM_TOP = DECK_TOP + 0.6;
const CANOPY_LEN = 80;
const CANOPY_HALF_W = 7;
const CANOPY_BASE = DECK_TOP + 3.2;
const CANOPY_TOP = CANOPY_BASE + 0.7;
const POST_HALF = 0.5;

type XY = [number, number];

const KX = toXY(1, 0)[0] - toXY(0, 0)[0];
const KY = toXY(0, 1)[1] - toXY(0, 0)[1];
const toLngLat = (p: XY): [number, number] => [p[0] / KX, p[1] / KY];

/** 以 a→b 為軸、半寬 halfW 的矩形環（經緯度），兩端各外延 ext 公尺 */
export function quad(
  a: [number, number],
  b: [number, number],
  halfW: number,
  ext = 0
): [number, number][] {
  const pa = toXY(a[0], a[1]);
  const pb = toXY(b[0], b[1]);
  const dx = pb[0] - pa[0];
  const dy = pb[1] - pa[1];
  const len = Math.hypot(dx, dy) || 1;
  const u: XY = [dx / len, dy / len];
  const n: XY = [-u[1], u[0]];
  const s: XY = [pa[0] - u[0] * ext, pa[1] - u[1] * ext];
  const e: XY = [pb[0] + u[0] * ext, pb[1] + u[1] * ext];
  const c = (p: XY, sign: number): [number, number] =>
    toLngLat([p[0] + n[0] * halfW * sign, p[1] + n[1] * halfW * sign]);
  const ring = [c(s, 1), c(e, 1), c(e, -1), c(s, -1)];
  return [...ring, ring[0]];
}

function prism(
  ring: [number, number][],
  base: number,
  top: number,
  color: string
): Feature {
  return {
    type: 'Feature',
    properties: { b: base, t: top, c: color },
    geometry: { type: 'Polygon', coordinates: [ring] }
  };
}

/** 沿 u 方向、以 p 為中心的方柱 */
function box(
  p: XY,
  u: XY,
  half: number,
  base: number,
  top: number,
  color: string
): Feature {
  const a = toLngLat([p[0] - u[0] * half, p[1] - u[1] * half]);
  const b = toLngLat([p[0] + u[0] * half, p[1] + u[1] * half]);
  return prism(quad(a, b, half), base, top, color);
}

/** 橋面、橋墩、車站月台與雨棚；只取決於路網形狀，與載客率無關 */
export function staticStructures(
  stations: Station[],
  lines: Line[]
): Feature[] {
  const smap = new Map(stations.map(s => [s.id, s]));
  const out: Feature[] = [];
  for (const l of lines) {
    const pts = l.stationIds
      .map(id => smap.get(id))
      .filter((s): s is Station => !!s);
    for (let k = 0; k < pts.length - 1; k++) {
      const a: [number, number] = [pts[k].lon, pts[k].lat];
      const b: [number, number] = [pts[k + 1].lon, pts[k + 1].lat];
      out.push(prism(quad(a, b, DECK_HALF_W), DECK_BASE, DECK_TOP, l.color));
      const pa = toXY(a[0], a[1]);
      const pb = toXY(b[0], b[1]);
      const len = Math.hypot(pb[0] - pa[0], pb[1] - pa[1]) || 1;
      const u: XY = [(pb[0] - pa[0]) / len, (pb[1] - pa[1]) / len];
      for (let d = PIER_SPACING / 2; d < len; d += PIER_SPACING) {
        out.push(
          box(
            [pa[0] + u[0] * d, pa[1] + u[1] * d],
            u,
            PIER_HALF,
            0,
            DECK_BASE,
            PIER_COLOR
          )
        );
      }
    }
    pts.forEach((s, k) => {
      const nb = pts[k + 1] ?? pts[k - 1];
      if (!nb) return;
      const p = toXY(s.lon, s.lat);
      const q = toXY(nb.lon, nb.lat);
      const sign = pts[k + 1] ? 1 : -1;
      const len = Math.hypot(q[0] - p[0], q[1] - p[1]) || 1;
      const u: XY = [
        (sign * (q[0] - p[0])) / len,
        (sign * (q[1] - p[1])) / len
      ];
      const n: XY = [-u[1], u[0]];
      const at = (along: number, lateral = 0): [number, number] =>
        toLngLat([
          p[0] + u[0] * along + n[0] * lateral,
          p[1] + u[1] * along + n[1] * lateral
        ]);
      out.push(
        prism(
          quad(at(-PLATFORM_LEN / 2), at(PLATFORM_LEN / 2), PLATFORM_HALF_W),
          DECK_BASE,
          PLATFORM_TOP,
          '#e2e8f0'
        )
      );
      out.push(
        prism(
          quad(at(-CANOPY_LEN / 2), at(CANOPY_LEN / 2), CANOPY_HALF_W),
          CANOPY_BASE,
          CANOPY_TOP,
          '#94a3b8'
        )
      );
      for (const along of [-CANOPY_LEN / 2 + 4, CANOPY_LEN / 2 - 4]) {
        for (const lateral of [-CANOPY_HALF_W + 1, CANOPY_HALF_W - 1]) {
          const c = toXY(...at(along, lateral));
          out.push(box(c, u, POST_HALF, PLATFORM_TOP, CANOPY_BASE, '#94a3b8'));
        }
      }
    });
  }
  return out;
}
