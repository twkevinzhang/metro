/// <reference lib="webworker" />
import { toXY } from '@/game/geo';
import type { Zone } from '@/game/types';

/**
 * 步行路網與路徑：載入街道網路後，為每個車站算出附近各里走到車站的街道路徑。
 * 路網格式見 scripts/build_walk.py。
 */

type InMsg =
  | { type: 'init'; zones: Zone[]; url: string }
  | { type: 'routes'; stations: { id: number; lon: number; lat: number }[] };

export type WalkRoute = {
  zone: number;
  /** 以人口與就業為權重，在同一車站內各自正規化 */
  wp: number;
  wj: number;
  len: number;
  /** 經緯度交錯：lon, lat, lon, lat… 順序為由里出發走向車站 */
  pts: Float64Array;
};

const Q = 1e5;
const KX = toXY(1, 0)[0] - toXY(0, 0)[0];
const KY = toXY(0, 1)[1] - toXY(0, 0)[1];
const CELL = 150;
const ACCESS_M = 1000;
const MAX_WALK_M = 1700;
const SNAP_STATION_M = 150;
const SNAP_ZONE_M = 250;
const MAX_ROUTES = 40;

type Graph = {
  n: number;
  qx: Int32Array;
  qy: Int32Array;
  x: Float64Array;
  y: Float64Array;
  off: Int32Array;
  adj: Int32Array;
  w: Float32Array;
  cells: {
    minX: number;
    minY: number;
    w: number;
    h: number;
    off: Int32Array;
    ids: Int32Array;
  };
};

let graph: Graph | null = null;
let zones: Zone[] = [];
let zoneXY: [number, number][] = [];
const pending: Extract<InMsg, { type: 'routes' }>[] = [];

async function load(url: string): Promise<ArrayBuffer> {
  const res = await fetch(url);
  if (!res.ok) throw new Error(`walk network ${res.status}`);
  const buf = await res.arrayBuffer();
  const b = new Uint8Array(buf);
  if (b[0] === 0x1f && b[1] === 0x8b) {
    const stream = new Blob([buf])
      .stream()
      .pipeThrough(new DecompressionStream('gzip'));
    return new Response(stream).arrayBuffer();
  }
  return buf;
}

function build(buf: ArrayBuffer): Graph {
  const dv = new DataView(buf);
  const nWays = dv.getUint32(0, true);
  // 第一遍：統計點數與線段數
  let pos = 4;
  let totalPts = 0;
  for (let i = 0; i < nWays; i++) {
    const n = dv.getUint16(pos, true);
    totalPts += n;
    pos += 2 + 8 + (n - 1) * 4;
  }
  const qx = new Int32Array(totalPts);
  const qy = new Int32Array(totalPts);
  const ids = new Map<number, number>();
  const segA = new Int32Array(totalPts);
  const segB = new Int32Array(totalPts);
  let n = 0;
  let nSeg = 0;
  const idOf = (x: number, y: number) => {
    const key = x * 4194304 + y;
    let id = ids.get(key);
    if (id === undefined) {
      id = n++;
      qx[id] = x;
      qy[id] = y;
      ids.set(key, id);
    }
    return id;
  };
  pos = 4;
  for (let i = 0; i < nWays; i++) {
    const cnt = dv.getUint16(pos, true);
    let x = dv.getInt32(pos + 2, true);
    let y = dv.getInt32(pos + 6, true);
    pos += 10;
    let prev = idOf(x, y);
    for (let k = 1; k < cnt; k++) {
      x += dv.getInt16(pos, true);
      y += dv.getInt16(pos + 2, true);
      pos += 4;
      const cur = idOf(x, y);
      if (cur !== prev) {
        segA[nSeg] = prev;
        segB[nSeg] = cur;
        nSeg++;
      }
      prev = cur;
    }
  }
  const nx = new Float64Array(n);
  const ny = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    nx[i] = (qx[i] / Q) * KX;
    ny[i] = (qy[i] / Q) * KY;
  }
  const deg = new Int32Array(n + 1);
  for (let s = 0; s < nSeg; s++) {
    deg[segA[s] + 1]++;
    deg[segB[s] + 1]++;
  }
  for (let i = 0; i < n; i++) deg[i + 1] += deg[i];
  const fill = deg.slice(0, n);
  const adj = new Int32Array(nSeg * 2);
  const w = new Float32Array(nSeg * 2);
  for (let s = 0; s < nSeg; s++) {
    const a = segA[s];
    const b = segB[s];
    const len = Math.hypot(nx[a] - nx[b], ny[a] - ny[b]);
    adj[fill[a]] = b;
    w[fill[a]++] = len;
    adj[fill[b]] = a;
    w[fill[b]++] = len;
  }
  // 空間格網（counting sort）
  let minX = Infinity;
  let minY = Infinity;
  let maxX = -Infinity;
  let maxY = -Infinity;
  for (let i = 0; i < n; i++) {
    minX = Math.min(minX, nx[i]);
    minY = Math.min(minY, ny[i]);
    maxX = Math.max(maxX, nx[i]);
    maxY = Math.max(maxY, ny[i]);
  }
  const cw = Math.floor((maxX - minX) / CELL) + 1;
  const ch = Math.floor((maxY - minY) / CELL) + 1;
  const coff = new Int32Array(cw * ch + 1);
  const cellOf = (i: number) =>
    Math.floor((nx[i] - minX) / CELL) + Math.floor((ny[i] - minY) / CELL) * cw;
  for (let i = 0; i < n; i++) coff[cellOf(i) + 1]++;
  for (let i = 0; i < cw * ch; i++) coff[i + 1] += coff[i];
  const cfill = coff.slice(0, cw * ch);
  const cids = new Int32Array(n);
  for (let i = 0; i < n; i++) cids[cfill[cellOf(i)]++] = i;
  return {
    n,
    qx,
    qy,
    x: nx,
    y: ny,
    off: deg,
    adj,
    w,
    cells: { minX, minY, w: cw, h: ch, off: coff, ids: cids }
  };
}

function nearest(g: Graph, x: number, y: number, maxM: number): number {
  const c = g.cells;
  const r = Math.ceil(maxM / CELL);
  const cx = Math.floor((x - c.minX) / CELL);
  const cy = Math.floor((y - c.minY) / CELL);
  let best = -1;
  let bd = maxM;
  for (let dy = -r; dy <= r; dy++) {
    for (let dx = -r; dx <= r; dx++) {
      const gx = cx + dx;
      const gy = cy + dy;
      if (gx < 0 || gy < 0 || gx >= c.w || gy >= c.h) continue;
      const cell = gx + gy * c.w;
      for (let k = c.off[cell]; k < c.off[cell + 1]; k++) {
        const id = c.ids[k];
        const d = Math.hypot(g.x[id] - x, g.y[id] - y);
        if (d < bd) {
          bd = d;
          best = id;
        }
      }
    }
  }
  return best;
}

/** 從 src 出發、成本上限 maxCost 的最短路徑樹；回傳距離與前驅（朝向 src） */
function dijkstra(g: Graph, src: number, maxCost: number) {
  const dist = new Map<number, number>();
  const pred = new Map<number, number>();
  const heapK: number[] = [0];
  const heapV: number[] = [src];
  dist.set(src, 0);
  const push = (k: number, v: number) => {
    let i = heapK.length;
    heapK.push(k);
    heapV.push(v);
    while (i > 0) {
      const p = (i - 1) >> 1;
      if (heapK[p] <= k) break;
      heapK[i] = heapK[p];
      heapV[i] = heapV[p];
      i = p;
    }
    heapK[i] = k;
    heapV[i] = v;
  };
  const pop = (): [number, number] => {
    const k0 = heapK[0];
    const v0 = heapV[0];
    const k = heapK.pop()!;
    const v = heapV.pop()!;
    const n = heapK.length;
    if (n > 0) {
      let i = 0;
      for (;;) {
        let c = 2 * i + 1;
        if (c >= n) break;
        if (c + 1 < n && heapK[c + 1] < heapK[c]) c++;
        if (heapK[c] >= k) break;
        heapK[i] = heapK[c];
        heapV[i] = heapV[c];
        i = c;
      }
      heapK[i] = k;
      heapV[i] = v;
    }
    return [k0, v0];
  };
  while (heapK.length) {
    const [d, u] = pop();
    if (d > (dist.get(u) ?? Infinity)) continue;
    for (let e = g.off[u]; e < g.off[u + 1]; e++) {
      const v = g.adj[e];
      const nd = d + g.w[e];
      if (nd > maxCost) continue;
      if (nd < (dist.get(v) ?? Infinity)) {
        dist.set(v, nd);
        pred.set(v, u);
        push(nd, v);
      }
    }
  }
  return { dist, pred };
}

function straight(
  zone: number,
  lon: number,
  lat: number,
  dMeters: number
): WalkRoute {
  const z = zones[zone];
  return {
    zone,
    wp: z.pop,
    wj: z.jobs,
    len: dMeters * 1.3,
    pts: new Float64Array([z.lon, z.lat, lon, lat])
  };
}

function routesFor(s: { id: number; lon: number; lat: number }): WalkRoute[] {
  const g = graph!;
  const [sx, sy] = toXY(s.lon, s.lat);
  const near: { i: number; d: number }[] = [];
  for (let i = 0; i < zones.length; i++) {
    const d = Math.hypot(zoneXY[i][0] - sx, zoneXY[i][1] - sy);
    if (d <= ACCESS_M && zones[i].pop + zones[i].jobs > 0) near.push({ i, d });
  }
  near.sort(
    (a, b) =>
      zones[b.i].pop + zones[b.i].jobs - (zones[a.i].pop + zones[a.i].jobs)
  );
  const picked = near.slice(0, MAX_ROUTES);
  const src = nearest(g, sx, sy, SNAP_STATION_M);
  const out: WalkRoute[] = [];
  if (src < 0) {
    for (const { i, d } of picked) out.push(straight(i, s.lon, s.lat, d));
  } else {
    const { dist, pred } = dijkstra(g, src, MAX_WALK_M);
    for (const { i, d } of picked) {
      const zn = nearest(g, zoneXY[i][0], zoneXY[i][1], SNAP_ZONE_M);
      if (zn < 0 || !dist.has(zn)) {
        out.push(straight(i, s.lon, s.lat, d));
        continue;
      }
      const pts: number[] = [zones[i].lon, zones[i].lat];
      let cur = zn;
      for (;;) {
        pts.push(g.qx[cur] / Q, g.qy[cur] / Q);
        if (cur === src) break;
        const p = pred.get(cur);
        if (p === undefined) break;
        cur = p;
      }
      pts.push(s.lon, s.lat);
      out.push({
        zone: i,
        wp: zones[i].pop,
        wj: zones[i].jobs,
        len:
          (dist.get(zn) ?? 0) +
          Math.hypot(g.x[zn] - zoneXY[i][0], g.y[zn] - zoneXY[i][1]),
        pts: new Float64Array(pts)
      });
    }
  }
  const sp = out.reduce((a, r) => a + r.wp, 0) || 1;
  const sj = out.reduce((a, r) => a + r.wj, 0) || 1;
  for (const r of out) {
    r.wp /= sp;
    r.wj /= sj;
  }
  return out;
}

function handleRoutes(m: Extract<InMsg, { type: 'routes' }>) {
  for (const s of m.stations) {
    const routes = routesFor(s);
    self.postMessage(
      { type: 'routes', id: s.id, lon: s.lon, lat: s.lat, routes },
      { transfer: routes.map(r => r.pts.buffer) }
    );
  }
}

self.onmessage = async (e: MessageEvent<InMsg>) => {
  const m = e.data;
  if (m.type === 'init') {
    zones = m.zones;
    zoneXY = zones.map(z => toXY(z.lon, z.lat));
    try {
      graph = build(await load(m.url));
      self.postMessage({ type: 'ready', nodes: graph.n });
      for (const p of pending.splice(0)) handleRoutes(p);
    } catch (err) {
      self.postMessage({ type: 'error', message: String(err) });
    }
  } else if (graph) {
    handleRoutes(m);
  } else {
    pending.push(m);
  }
};
