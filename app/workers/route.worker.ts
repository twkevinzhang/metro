/// <reference lib="webworker" />
import {
  buildRoadGraph,
  routeBetween,
  type RoadFeature,
  type RoadGraph
} from '@/game/roadGraph';
import { rasterize, type FreePoly } from '@/game/freeArea';
import { toXY } from '@/game/geo';
import type { XY } from '@/game/path';

/**
 * 沿道路中心線找兩點之間的路徑。
 * 路網 = roads.json 與 tertiary.json 中估計路寬達標的道路（見 roadRules.ts）。
 */
export type RouteReq = {
  id: number;
  a: XY;
  b: XY;
  /** 可穿越的面：公園、山坡空地（設定中勾選的類型） */
  free: { park: boolean; open: boolean };
};
export type RouteRes = { id: number; pts: XY[] | null };

let base: RoadFeature[] | null = null;
let graph: RoadGraph | null = null;
let queue = Promise.resolve();
let cover: Promise<{ c: string; poly: FreePoly }[]> | null = null;

/** 公園與山坡的多邊形（平面座標），第一次用到時才載入 */
const loadCover = () =>
  (cover ??= fetch('/data/taipei/landcover.json')
    .then(r => r.json())
    .then(j => {
      const out: { c: string; poly: FreePoly }[] = [];
      for (const f of j.features) {
        const c = f.properties.c as string;
        if (c !== 'park' && c !== 'forest' && c !== 'green') continue;
        const g = f.geometry;
        const polys: [number, number][][][] =
          g.type === 'Polygon' ? [g.coordinates] : g.coordinates;
        for (const rings of polys) {
          const xy = rings.map(r => r.map(([lon, lat]) => toXY(lon, lat)));
          const box: FreePoly['box'] = [
            Infinity,
            Infinity,
            -Infinity,
            -Infinity
          ];
          for (const ring of xy)
            for (const [x, y] of ring) {
              if (x < box[0]) box[0] = x;
              if (y < box[1]) box[1] = y;
              if (x > box[2]) box[2] = x;
              if (y > box[3]) box[3] = y;
            }
          out.push({ c, poly: { rings: xy, box } });
        }
      }
      return out;
    }));

async function handle({ id, a, b, free }: RouteReq) {
  if (!base) {
    const [a, b] = await Promise.all(
      ['roads', 'tertiary'].map(n =>
        fetch(`/data/taipei/${n}.json`).then(r => r.json())
      )
    );
    base = [...a.features, ...b.features] as RoadFeature[];
  }
  const roads = base;
  // 繞行上限為直線的 2 倍，橢圓離兩點連線最遠約 0.87 倍直線距離
  const m = Math.hypot(a[0] - b[0], a[1] - b[1]) * 0.9 + 200;
  graph ??= buildRoadGraph(roads);
  const polys =
    free.park || free.open
      ? (await loadCover())
          .filter(
            ({ c }) =>
              (free.park && c === 'park') ||
              (free.open && (c === 'forest' || c === 'green'))
          )
          .map(x => x.poly)
      : [];
  const area = polys.length
    ? rasterize(polys, [
        Math.min(a[0], b[0]) - m,
        Math.min(a[1], b[1]) - m,
        Math.max(a[0], b[0]) + m,
        Math.max(a[1], b[1]) + m
      ])
    : null;
  const res: RouteRes = { id, pts: routeBetween(graph, a, b, area) };
  self.postMessage(res);
}

self.onmessage = (e: MessageEvent<RouteReq>) => {
  queue = queue.then(() => handle(e.data));
};
