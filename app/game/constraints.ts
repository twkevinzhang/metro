import { VectorTile } from '@mapbox/vector-tile';
import { PbfReader } from 'pbf';
import { fromXY, toXY } from './geo';
import { PLATFORM_OUTER } from './station';
import type { XY } from './path';

/** 建設限制：站點必須落在勾選的地點之一（聯集）；高架與地面軌道不得穿越建築足跡 */
export type Constraints = {
  enabled: boolean;
  road: boolean;
  park: boolean;
  open: boolean;
};

export const NO_CONSTRAINTS: Constraints = {
  enabled: false,
  road: true,
  park: true,
  open: true
};

/** 被建設限制擋下的位置；path 為穿越建築的軌道段 */
export type Blocked = {
  at: [number, number];
  /** 顯示在紅點上的原因 */
  message: string;
  path?: [number, number][];
};

/** 站體寬度：兩側月台外緣之間 */
const STATION_WIDTH = PLATFORM_OUTER * 2;

/**
 * 依 OSM 道路等級估計路寬（含分隔島與路肩，公尺）；資料沒有實際寬度。
 * 窄於站體的道路不能設站。
 */
const ROAD_WIDTH: Record<string, number> = {
  motorway: 35,
  trunk: 32,
  primary: 28,
  secondary: 20,
  motorway_link: 12,
  trunk_link: 12,
  primary_link: 12
};

const CELL = 100;
const TILE_Z = 14;
const SAMPLE_STEP_M = 5;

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

function distToSeg(p: XY, a: XY, b: XY): number {
  const dx = b[0] - a[0];
  const dy = b[1] - a[1];
  const len2 = dx * dx + dy * dy;
  const t = len2
    ? Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / len2))
    : 0;
  return Math.hypot(p[0] - (a[0] + t * dx), p[1] - (a[1] + t * dy));
}

/** 以 SAMPLE_STEP_M 為間距加密折線 */
export function densify(pts: XY[]): XY[] {
  const out: XY[] = pts.length ? [pts[0]] : [];
  for (let i = 1; i < pts.length; i++) {
    const a = pts[i - 1];
    const b = pts[i];
    const n = Math.max(
      1,
      Math.ceil(Math.hypot(b[0] - a[0], b[1] - a[1]) / SAMPLE_STEP_M)
    );
    for (let k = 1; k <= n; k++)
      out.push([
        a[0] + ((b[0] - a[0]) * k) / n,
        a[1] + ((b[1] - a[1]) * k) / n
      ]);
  }
  return out;
}

const tileOf = (p: XY): [number, number] => {
  const [lon, lat] = fromXY(p);
  const r = (lat * Math.PI) / 180;
  const n = 2 ** TILE_Z;
  return [
    Math.floor(((lon + 180) / 360) * n),
    Math.floor(
      ((1 - Math.log(Math.tan(r) + 1 / Math.cos(r)) / Math.PI) / 2) * n
    )
  ];
};

export class SiteChecker {
  private roads = new Map<number, RoadSeg[]>();
  private cover: { c: string; poly: Poly }[] = [];
  private buildings = new Map<string, Promise<Poly[]>>();
  private ready: Promise<void> | null = null;

  private load(): Promise<void> {
    this.ready ??= (async () => {
      const [roads, cover] = await Promise.all([
        fetch('/data/taipei/roads.json').then(r => r.json()),
        fetch('/data/taipei/landcover.json').then(r => r.json())
      ]);
      for (const f of roads.features) {
        const half = (ROAD_WIDTH[f.properties.c] ?? 0) / 2;
        if (half * 2 < STATION_WIDTH) continue;
        const xy: XY[] = f.geometry.coordinates.map(([lon, lat]: number[]) =>
          toXY(lon, lat)
        );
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

  /** 站點位置是否符合勾選的限制；未啟用時一律通過 */
  async station(
    lon: number,
    lat: number,
    rules: Constraints
  ): Promise<boolean> {
    if (!rules.enabled) return true;
    await this.load();
    const p = toXY(lon, lat);
    if (rules.road) {
      const list = this.roads.get(
        key(Math.floor(p[0] / CELL), Math.floor(p[1] / CELL))
      );
      if (list?.some(s => distToSeg(p, s.a, s.b) <= s.half)) return true;
    }
    for (const { c, poly } of this.cover) {
      const hit =
        (rules.park && c === 'park') ||
        (rules.open && (c === 'forest' || c === 'green'));
      if (hit && inside(poly, p)) return true;
    }
    return false;
  }

  private tile(x: number, y: number): Promise<Poly[]> {
    const k = `${x}/${y}`;
    let hit = this.buildings.get(k);
    if (!hit) {
      hit = fetch(`/tiles/b/${TILE_Z}/${x}/${y}.pbf`)
        .then(r => (r.ok ? r.arrayBuffer() : new ArrayBuffer(0)))
        .then(buf => {
          const layer = new VectorTile(new PbfReader(buf)).layers.b;
          const out: Poly[] = [];
          for (let i = 0; layer && i < layer.length; i++) {
            const g = layer.feature(i).toGeoJSON(x, y, TILE_Z).geometry;
            if (g.type === 'Polygon')
              out.push(polyOf(g.coordinates as [number, number][][]));
            else if (g.type === 'MultiPolygon')
              for (const rings of g.coordinates)
                out.push(polyOf(rings as [number, number][][]));
          }
          return out;
        })
        .catch(() => []);
      this.buildings.set(k, hit);
    }
    return hit;
  }

  /** 折線（平面座標）是否穿過建築足跡 */
  async crossesBuilding(pts: XY[]): Promise<boolean> {
    const samples = densify(pts);
    const need = new Map<string, [number, number]>();
    for (const p of samples) {
      const t = tileOf(p);
      need.set(`${t[0]}/${t[1]}`, t);
    }
    const tiles = new Map(
      await Promise.all(
        [...need].map(
          async ([k, [x, y]]) => [k, await this.tile(x, y)] as const
        )
      )
    );
    return samples.some(p => {
      const t = tileOf(p);
      return tiles.get(`${t[0]}/${t[1]}`)?.some(poly => inside(poly, p));
    });
  }
}
