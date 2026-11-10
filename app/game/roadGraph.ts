import { toXY } from './geo';
import {
  cellAt,
  cellCenter,
  segmentFree,
  walkable,
  type FreeArea
} from './freeArea';
import type { XY } from './path';
import { roadUsable } from './roadRules';

/**
 * 道路中心線路網：把 roads.json 的線段建成圖，用 A* 找兩點之間沿道路的路徑。
 * 只收估計路寬達標的道路（見 roadRules.ts）；國道、快速道路、匝道與路寬不明的路段不納入。
 */
/** 路網端點吸附到其他道路的距離（公尺）；OSM 的 T 字路口常在簡化後失去共用頂點 */
const JOIN_M = 4;
const CELL = 50;
/** 站不在道路上時，連到最近道路的最大距離（公尺） */
export const STUB_MAX_M = 150;
/** 路徑長度上限：兩點直線距離的倍數 */
export const MAX_DETOUR = 2;
/** 拉直時一次最多往後看幾個路徑點 */
const STRAIGHT_WINDOW = 40;
/**
 * 拉直時，直線可以偏離道路邊緣的距離（公尺）。並排車道合併後的中線在路口會左右錯開約 15–25 m，
 * 直線要容許這個誤差才拉得直；代價是轉彎處最多多抄 6 m。
 */
const STRAIGHT_SLACK_M = 6;
/** 道路邊切成的最大長度（公尺） */
const SUB_M = 25;
/** 道路進出公園、山坡的最大距離（公尺） */
const ENTRY_M = 20;
/** 簡化中繼點的容許誤差（公尺） */
const SIMPLIFY_M = 1.5;

export type RoadFeature = {
  properties: { c: string; w?: number };
  geometry: { coordinates: [number, number][] };
};

export type RoadGraph = {
  x: Float64Array;
  y: Float64Array;
  adj: { to: number; w: number }[][];
  /** 以格子索引的線段：[a 節點, b 節點, 道路編號] */
  grid: Map<number, [number, number, number][]>;
  /** 各道路的半寬（公尺），以道路編號索引 */
  half: number[];
};

const key = (cx: number, cy: number) => cx * 1_000_003 + cy;

export function project(p: XY, a: XY, b: XY): { q: XY; d: number } {
  const dx = b[0] - a[0];
  const dy = b[1] - a[1];
  const len2 = dx * dx + dy * dy;
  const t = len2
    ? Math.max(0, Math.min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / len2))
    : 0;
  const q: XY = [a[0] + t * dx, a[1] + t * dy];
  return { q, d: Math.hypot(p[0] - q[0], p[1] - q[1]) };
}

export function buildRoadGraph(features: RoadFeature[]): RoadGraph {
  const ids = new Map<string, number>();
  const xs: number[] = [];
  const ys: number[] = [];
  const ways: number[][] = [];
  const half: number[] = [];
  for (const f of features) {
    if (!roadUsable(f.properties.c, f.properties.w)) continue;
    const way: number[] = [];
    for (const [lon, lat] of f.geometry.coordinates) {
      // 圖磚座標有量化誤差；約 1 m 內視為同一點
      const qx = Math.round(lon * 1e5);
      const qy = Math.round(lat * 1e5);
      const k = `${qx}:${qy}`;
      let id = ids.get(k);
      if (id === undefined) {
        id = xs.length;
        ids.set(k, id);
        const p = toXY(qx / 1e5, qy / 1e5);
        xs.push(p[0]);
        ys.push(p[1]);
      }
      if (way[way.length - 1] !== id) way.push(id);
    }
    if (way.length >= 2) {
      ways.push(way);
      half.push((f.properties.w ?? 0) / 2);
    }
  }
  // 長邊切成 SUB_M 一段的中間節點：公園邊界旁的道路上任何一處都能走進園內，不只路口。
  // 格子索引與端點吸附仍用原始線段，切段只影響圖的相連方式。
  const inner: number[][] = [];
  for (const way of ways)
    for (let i = 1; i < way.length; i++) {
      const a = way[i - 1];
      const b = way[i];
      const k = Math.ceil(Math.hypot(xs[b] - xs[a], ys[b] - ys[a]) / SUB_M);
      const mid: number[] = [];
      for (let j = 1; j < k; j++) {
        mid.push(xs.length);
        xs.push(xs[a] + ((xs[b] - xs[a]) * j) / k);
        ys.push(ys[a] + ((ys[b] - ys[a]) * j) / k);
      }
      inner.push(mid);
    }
  const n = xs.length;
  const x = Float64Array.from(xs);
  const y = Float64Array.from(ys);
  const adj: { to: number; w: number }[][] = Array.from(
    { length: n },
    () => []
  );
  const link = (a: number, b: number) => {
    if (a === b) return;
    const w = Math.hypot(x[a] - x[b], y[a] - y[b]);
    adj[a].push({ to: b, w });
    adj[b].push({ to: a, w });
  };
  const grid = new Map<number, [number, number, number][]>();
  let si = 0;
  for (let wi = 0; wi < ways.length; wi++) {
    const way = ways[wi];
    for (let i = 1; i < way.length; i++) {
      const a = way[i - 1];
      const b = way[i];
      let last = a;
      for (const m of inner[si++]) {
        link(last, m);
        last = m;
      }
      link(last, b);
      const seg: [number, number, number] = [a, b, wi];
      const x0 = Math.floor(Math.min(x[a], x[b]) / CELL);
      const x1 = Math.floor(Math.max(x[a], x[b]) / CELL);
      const y0 = Math.floor(Math.min(y[a], y[b]) / CELL);
      const y1 = Math.floor(Math.max(y[a], y[b]) / CELL);
      for (let cx = x0; cx <= x1; cx++)
        for (let cy = y0; cy <= y1; cy++) {
          const k = key(cx, cy);
          const list = grid.get(k);
          if (list) list.push(seg);
          else grid.set(k, [seg]);
        }
    }
  }
  // 端點吸附：連到其他道路最近線段的兩端
  for (let wi = 0; wi < ways.length; wi++) {
    for (const e of [ways[wi][0], ways[wi][ways[wi].length - 1]]) {
      const p: XY = [x[e], y[e]];
      let best: { seg: [number, number, number]; d: number } | null = null;
      for (let dx = -1; dx <= 1; dx++)
        for (let dy = -1; dy <= 1; dy++) {
          const list = grid.get(
            key(Math.floor(p[0] / CELL) + dx, Math.floor(p[1] / CELL) + dy)
          );
          for (const seg of list ?? []) {
            if (seg[2] === wi) continue;
            const { d } = project(
              p,
              [x[seg[0]], y[seg[0]]],
              [x[seg[1]], y[seg[1]]]
            );
            if (d <= JOIN_M && (!best || d < best.d)) best = { seg, d };
          }
        }
      if (best) {
        link(e, best.seg[0]);
        link(e, best.seg[1]);
      }
    }
  }
  return { x, y, adj, grid, half };
}

/** p 是否落在某條道路的路寬內 */
function onRoad(g: RoadGraph, p: XY): boolean {
  const cx = Math.floor(p[0] / CELL);
  const cy = Math.floor(p[1] / CELL);
  for (let dx = -1; dx <= 1; dx++)
    for (let dy = -1; dy <= 1; dy++)
      for (const [a, b, wi] of g.grid.get(key(cx + dx, cy + dy)) ?? [])
        if (
          project(p, [g.x[a], g.y[a]], [g.x[b], g.y[b]]).d <=
          g.half[wi] + STRAIGHT_SLACK_M
        )
          return true;
  return false;
}

/**
 * 路徑沿路口與並排車道會產生左右蛇行：只要兩點之間的直線整段都還在路寬內，
 * 就直接連起來。轉彎處直線會離開路面，所以保留。
 * 有可穿越的公園、山坡時，落在可通行格子內也算在範圍內；否則只要規劃範圍內有一小塊公園，
 * 整條路徑都不會被拉直，路口的左右拐彎就留下來了。
 */
function straighten(g: RoadGraph, pts: XY[], free: FreeArea | null): XY[] {
  const out: XY[] = [pts[0]];
  let i = 0;
  while (i < pts.length - 1) {
    let j = Math.min(pts.length - 1, i + STRAIGHT_WINDOW);
    for (; j > i + 1; j--) {
      const p = pts[i];
      const q = pts[j];
      const n = Math.max(
        1,
        Math.ceil(Math.hypot(q[0] - p[0], q[1] - p[1]) / 4)
      );
      let ok = true;
      for (let k = 1; k < n && ok; k++) {
        const x = p[0] + ((q[0] - p[0]) * k) / n;
        const y = p[1] + ((q[1] - p[1]) * k) / n;
        ok = onRoad(g, [x, y]) || (!!free && walkable(free, x, y));
      }
      if (ok) break;
    }
    out.push(pts[j]);
    i = j;
  }
  return out;
}

type Hit = { q: XY; a: number; b: number; d: number };

/** 離 p 最近的道路線段（半徑 maxD 內） */
function nearest(g: RoadGraph, p: XY, maxD: number): Hit | null {
  const r = Math.ceil(maxD / CELL);
  const cx = Math.floor(p[0] / CELL);
  const cy = Math.floor(p[1] / CELL);
  let best: Hit | null = null;
  for (let dx = -r; dx <= r; dx++)
    for (let dy = -r; dy <= r; dy++)
      for (const [a, b] of g.grid.get(key(cx + dx, cy + dy)) ?? []) {
        const { q, d } = project(p, [g.x[a], g.y[a]], [g.x[b], g.y[b]]);
        if (d <= maxD && (!best || d < best.d)) best = { q, a, b, d };
      }
  return best;
}

/** 二元堆積（最小堆） */
class Heap {
  private items: [number, number][] = [];
  get size() {
    return this.items.length;
  }
  push(pri: number, v: number) {
    const a = this.items;
    a.push([pri, v]);
    let i = a.length - 1;
    while (i > 0) {
      const p = (i - 1) >> 1;
      if (a[p][0] <= a[i][0]) break;
      [a[p], a[i]] = [a[i], a[p]];
      i = p;
    }
  }
  pop(): [number, number] {
    const a = this.items;
    const top = a[0];
    const last = a.pop()!;
    if (a.length) {
      a[0] = last;
      let i = 0;
      for (;;) {
        const l = 2 * i + 1;
        const r = l + 1;
        let m = i;
        if (l < a.length && a[l][0] < a[m][0]) m = l;
        if (r < a.length && a[r][0] < a[m][0]) m = r;
        if (m === i) break;
        [a[m], a[i]] = [a[i], a[m]];
        i = m;
      }
    }
    return top;
  }
}

function simplify(pts: XY[]): XY[] {
  if (pts.length <= 2) return pts;
  const keep = new Uint8Array(pts.length);
  keep[0] = keep[pts.length - 1] = 1;
  const stack: [number, number][] = [[0, pts.length - 1]];
  while (stack.length) {
    const [s, e] = stack.pop()!;
    let far = -1;
    let dmax = SIMPLIFY_M;
    for (let i = s + 1; i < e; i++) {
      const d = project(pts[i], pts[s], pts[e]).d;
      if (d > dmax) {
        dmax = d;
        far = i;
      }
    }
    if (far >= 0) {
      keep[far] = 1;
      stack.push([s, far], [far, e]);
    }
  }
  return pts.filter((_, i) => keep[i]);
}

const len = (pts: XY[]) =>
  pts.reduce(
    (s, p, i) =>
      i ? s + Math.hypot(p[0] - pts[i - 1][0], p[1] - pts[i - 1][1]) : 0,
    0
  );

type Step = { p: XY; cell: boolean };

/**
 * 走過可通行區的那一段用直線拉直：從 i 起，找最遠且整段在可通行區內的 j。
 * 道路節點之間的邊不動。
 */
function smoothRuns(seq: Step[], free: FreeArea | null): XY[] {
  const out: XY[] = [];
  let i = 0;
  while (i < seq.length) {
    out.push(seq[i].p);
    if (i + 1 >= seq.length) break;
    if (!free || (!seq[i].cell && !seq[i + 1].cell)) {
      i++;
      continue;
    }
    let k = i + 1;
    while (k < seq.length && seq[k].cell) k++;
    let j = Math.min(k, seq.length - 1);
    while (j > i + 1 && !segmentFree(free, seq[i].p, seq[j].p)) j--;
    i = j;
  }
  return out;
}

/**
 * 從 a 走到 b，回傳兩站之間的中繼點（不含 a、b 本身）。
 * 可走的地方：道路中心線，以及 free 內的可通行格子（公園、山坡），兩者成本相同。
 * 站不在道路或可通行區內時，先接一段直線到最近道路（上限 STUB_MAX_M）；
 * 找不到路，或路徑超過直線距離的 MAX_DETOUR 倍，回傳 null。
 */
export function routeBetween(
  g: RoadGraph,
  a: XY,
  b: XY,
  free: FreeArea | null = null
): XY[] | null {
  const from = nearest(g, a, STUB_MAX_M);
  const to = nearest(g, b, STUB_MAX_M);
  const cellOf = (p: XY) => {
    const c = free ? cellAt(free, p[0], p[1]) : -1;
    return free && c >= 0 && free.walk[c] ? c : -1;
  };
  const fromCell = cellOf(a);
  const toCell = cellOf(b);
  if ((!from && fromCell < 0) || (!to && toCell < 0)) return null;
  const straight = Math.hypot(a[0] - b[0], a[1] - b[1]);
  const cap = straight * MAX_DETOUR;
  const d = (p: XY, q: XY) => Math.hypot(p[0] - q[0], p[1] - q[1]);

  let seq: Step[];
  if (!free && from && to && from.a === to.a && from.b === to.b) {
    seq = [from.q, to.q].map(p => ({ p, cell: false }));
  } else {
    const n = g.x.length;
    const cells = free ? free.w * free.h : 0;
    const S = n + cells;
    const T = S + 1;
    const dist = new Float64Array(T + 1).fill(Infinity);
    const prev = new Int32Array(T + 1).fill(-1);
    const done = new Uint8Array(T + 1);
    const heap = new Heap();
    const pos = (v: number): XY =>
      v < n ? [g.x[v], g.y[v]] : cellCenter(free!, v - n);
    const relax = (u: number, v: number, w: number) => {
      const nd = dist[u] + w;
      if (nd < dist[v]) {
        dist[v] = nd;
        prev[v] = u;
        heap.push(nd + (v === T ? 0 : d(pos(v), b)), v);
      }
    };

    // 道路節點離可通行格 ENTRY_M 以內時，與最近的一格相連；公園邊界外側的道路由此走進園內
    const roadCell = new Int32Array(free ? n : 0).fill(-1);
    const cellRoads = new Map<number, number[]>();
    if (free) {
      const r = Math.ceil(ENTRY_M / free.cs);
      for (let v = 0; v < n; v++) {
        const ix = Math.floor((g.x[v] - free.ox) / free.cs);
        const iy = Math.floor((g.y[v] - free.oy) / free.cs);
        let best = -1;
        let bd = ENTRY_M;
        for (let dy = -r; dy <= r; dy++)
          for (let dx = -r; dx <= r; dx++) {
            const jx = ix + dx;
            const jy = iy + dy;
            if (jx < 0 || jy < 0 || jx >= free.w || jy >= free.h) continue;
            const c = jy * free.w + jx;
            if (!free.walk[c]) continue;
            const q = cellCenter(free, c);
            const dd = Math.hypot(q[0] - g.x[v], q[1] - g.y[v]);
            if (dd <= bd) {
              bd = dd;
              best = c;
            }
          }
        if (best < 0) continue;
        roadCell[v] = best;
        const list = cellRoads.get(best);
        if (list) list.push(v);
        else cellRoads.set(best, [v]);
      }
    }

    dist[S] = 0;
    if (from) {
      const stub = d(a, from.q);
      for (const v of [from.a, from.b]) relax(S, v, stub + d(from.q, pos(v)));
    }
    if (fromCell >= 0)
      relax(S, n + fromCell, d(a, cellCenter(free!, fromCell)));
    const tail = new Map<number, number>();
    if (to) {
      const stub = d(to.q, b);
      for (const v of [to.a, to.b]) tail.set(v, d(pos(v), to.q) + stub);
    }
    if (toCell >= 0) tail.set(n + toCell, d(cellCenter(free!, toCell), b));

    while (heap.size) {
      const [pri, u] = heap.pop();
      if (u === T) break;
      if (pri > cap) return null;
      if (done[u]) continue;
      done[u] = 1;
      if (u < n) {
        for (const { to: v, w } of g.adj[u]) relax(u, v, w);
        if (free && roadCell[u] >= 0)
          relax(u, n + roadCell[u], d(pos(u), cellCenter(free, roadCell[u])));
      } else if (free && u < S) {
        const c = u - n;
        const ix = c % free.w;
        const iy = Math.floor(c / free.w);
        for (let dy = -1; dy <= 1; dy++)
          for (let dx = -1; dx <= 1; dx++) {
            const jx = ix + dx;
            const jy = iy + dy;
            if (
              (!dx && !dy) ||
              jx < 0 ||
              jy < 0 ||
              jx >= free.w ||
              jy >= free.h
            )
              continue;
            const j = jy * free.w + jx;
            if (free.walk[j])
              relax(u, n + j, dx && dy ? free.cs * Math.SQRT2 : free.cs);
          }
        for (const v of cellRoads.get(c) ?? []) relax(u, v, d(pos(u), pos(v)));
      }
      const t = tail.get(u);
      if (t !== undefined) relax(u, T, t);
    }
    if (prev[T] < 0) return null;
    const nodes: number[] = [];
    for (let v = prev[T]; v !== S; v = prev[v]) nodes.push(v);
    nodes.reverse();
    seq = nodes.map(v => ({ p: pos(v), cell: v >= n }));
    if (nodes[0] < n && from) seq.unshift({ p: from.q, cell: false });
    if (nodes[nodes.length - 1] < n && to) seq.push({ p: to.q, cell: false });
  }

  const full: XY[] = [a, ...smoothRuns(seq, free), b];
  const route = straighten(g, full, free);
  if (len(full) > cap) return null;
  const out: XY[] = [];
  for (const p of simplify(route).slice(1, -1)) {
    const last = out[out.length - 1] ?? a;
    // 太靠近前一點或終點的點沒有意義，還會讓曲線打結
    if (
      Math.hypot(p[0] - last[0], p[1] - last[1]) >= 1 &&
      Math.hypot(p[0] - b[0], p[1] - b[1]) >= 1
    )
      out.push(p);
  }
  return out;
}
