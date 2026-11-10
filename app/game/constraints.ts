import { fromXY, toXY } from './geo';
import type { XY } from './path';
import { project } from './roadGraph';
import { roadUsable } from './roadRules';

/** 建設限制：站點必須落在勾選的地點之一（聯集）；開啟時軌道沿道路中心線自動規劃 */
export type Constraints = {
  enabled: boolean;
  road: boolean;
  park: boolean;
  open: boolean;
};

export const DEFAULT_CONSTRAINTS: Constraints = {
  enabled: true,
  road: true,
  park: true,
  open: true
};

/** 被建設限制擋下的位置與原因 */
export type Blocked = {
  at: [number, number];
  message: string;
};

const CELL = 100;
/** 游標吸附的距離上限（公尺）：縮得很小時不讓一個游標吸到很遠的路 */
const SNAP_MAX_M = 200;

type Poly = { box: [number, number, number, number]; rings: XY[][] };
type RoadSeg = { a: XY; b: XY; half: number };

const key = (cx: number, cy: number) => cx * 1_000_003 + cy;

function polyOf(rings: [number, number][][]): Poly {
  let x0 = Infinity;
  let y0 = Infinity;
  let x1 = -Infinity;
  let y1 = -Infinity;
  const out = rings.map(r =>
    r.map(([lon, lat]) => {
      const p = toXY(lon, lat);
      if (p[0] < x0) x0 = p[0];
      if (p[0] > x1) x1 = p[0];
      if (p[1] < y0) y0 = p[1];
      if (p[1] > y1) y1 = p[1];
      return p;
    })
  );
  return { box: [x0, y0, x1, y1], rings: out };
}

/** 奇偶規則：外環與孔洞一併處理 */
function inside(poly: Poly, p: XY): boolean {
  const [x0, y0, x1, y1] = poly.box;
  if (p[0] < x0 || p[0] > x1 || p[1] < y0 || p[1] > y1) return false;
  let hit = false;
  for (const ring of poly.rings) {
    for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
      const [xi, yi] = ring[i];
      const [xj, yj] = ring[j];
      if (
        yi > p[1] !== yj > p[1] &&
        p[0] < ((xj - xi) * (p[1] - yi)) / (yj - yi) + xi
      )
        hit = !hit;
    }
  }
  return hit;
}

export class SiteChecker {
  private roads = new Map<number, RoadSeg[]>();
  private cover: { c: string; poly: Poly }[] = [];
  private ready: Promise<void> | null = null;

  private load(): Promise<void> {
    this.ready ??= (async () => {
      const [roads, cover] = await Promise.all([
        fetch('/data/taipei/corridors.json').then(r => r.json()),
        fetch('/data/taipei/landcover.json').then(r => r.json())
      ]);
      for (const f of roads.features) {
        const width: number | undefined = f.properties.w;
        if (!roadUsable(f.properties.c, width)) continue;
        this.addRoad(
          f.geometry.coordinates.map(([lon, lat]: number[]) => toXY(lon, lat)),
          (width as number) / 2
        );
      }
      for (const f of cover.features) {
        const c = f.properties.c as string;
        if (c !== 'park' && c !== 'forest' && c !== 'green') continue;
        const g = f.geometry;
        const polys: [number, number][][][] =
          g.type === 'Polygon' ? [g.coordinates] : g.coordinates;
        for (const rings of polys) this.cover.push({ c, poly: polyOf(rings) });
      }
    })();
    return this.ready;
  }

  private addRoad(xy: XY[], half: number) {
    for (let i = 1; i < xy.length; i++) {
      const seg = { a: xy[i - 1], b: xy[i], half };
      const x0 = Math.floor((Math.min(seg.a[0], seg.b[0]) - half) / CELL);
      const x1 = Math.floor((Math.max(seg.a[0], seg.b[0]) + half) / CELL);
      const y0 = Math.floor((Math.min(seg.a[1], seg.b[1]) - half) / CELL);
      const y1 = Math.floor((Math.max(seg.a[1], seg.b[1]) + half) / CELL);
      for (let cx = x0; cx <= x1; cx++)
        for (let cy = y0; cy <= y1; cy++) {
          const k = key(cx, cy);
          const list = this.roads.get(k);
          if (list) list.push(seg);
          else this.roads.set(k, [seg]);
        }
    }
  }

  /**
   * 游標吸附：range 公尺內離 (lon, lat) 最近、可設站的道路中心線上的點；
   * 未啟用建設限制、沒勾道路或範圍內沒有可設站的道路時回傳 null（不吸附）。
   */
  async snap(
    lon: number,
    lat: number,
    rules: Constraints,
    range: number
  ): Promise<[number, number] | null> {
    if (!rules.enabled || !rules.road) return null;
    await this.load();
    const r = Math.min(range, SNAP_MAX_M);
    const p = toXY(lon, lat);
    const cx = Math.floor(p[0] / CELL);
    const cy = Math.floor(p[1] / CELL);
    const n = Math.ceil(r / CELL);
    let best: { q: XY; d: number } | null = null;
    for (let dx = -n; dx <= n; dx++)
      for (let dy = -n; dy <= n; dy++)
        for (const s of this.roads.get(key(cx + dx, cy + dy)) ?? []) {
          const hit = project(p, s.a, s.b);
          if (hit.d <= r && (!best || hit.d < best.d)) best = hit;
        }
    return best ? fromXY(best.q) : null;
  }

  /**
   * 站點位置是否符合勾選的限制，並回傳實際設站的座標：
   * 落在道路上時吸附到道路中心線，軌道才會直接穿過站；未啟用限制時原樣通過。
   */
  async site(
    lon: number,
    lat: number,
    rules: Constraints
  ): Promise<{ ok: boolean; at: [number, number] }> {
    const same = { ok: true, at: [lon, lat] as [number, number] };
    if (!rules.enabled) return same;
    await this.load();
    const p = toXY(lon, lat);
    if (rules.road) {
      const list = this.roads.get(
        key(Math.floor(p[0] / CELL), Math.floor(p[1] / CELL))
      );
      let best: { q: XY; d: number } | null = null;
      for (const s of list ?? []) {
        const r = project(p, s.a, s.b);
        if (r.d <= s.half && (!best || r.d < best.d)) best = r;
      }
      if (best) return { ok: true, at: fromXY(best.q) };
    }
    for (const { c, poly } of this.cover) {
      const hit =
        (rules.park && c === 'park') ||
        (rules.open && (c === 'forest' || c === 'green'));
      if (hit && inside(poly, p)) return same;
    }
    return { ok: false, at: [lon, lat] };
  }
}
