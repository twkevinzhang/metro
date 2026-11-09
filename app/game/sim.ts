import {
  ACCESS_RADIUS_M,
  BOARD_PENALTY_MIN,
  CAR_BASE_MIN,
  CAR_MIN_PER_KM,
  GRAVITY_KM,
  MIN_TRANSIT_KM,
  MODE_BIAS,
  MODE_SCALE_MIN,
  SYSTEMS,
  TRIPS_PER_PERSON,
  TURNAROUND_MIN,
  WALK_DETOUR,
  WALK_KMH
} from './systems';
import { toXY } from './geo';
import type { Line, SimResult, Station, Zone } from './types';

export type ZoneIndex = {
  n: number;
  x: Float64Array;
  y: Float64Array;
  pop: Float64Array;
  jobs: Float64Array;
  denom: Float64Array; // Σ_k jobs_k * f(d_ik)
};

const gravity = (km: number) => Math.exp(-km / GRAVITY_KM);

export function buildZoneIndex(zones: Zone[]): ZoneIndex {
  const n = zones.length;
  const x = new Float64Array(n);
  const y = new Float64Array(n);
  const pop = new Float64Array(n);
  const jobs = new Float64Array(n);
  zones.forEach((z, i) => {
    const [px, py] = toXY(z.lon, z.lat);
    x[i] = px;
    y[i] = py;
    pop[i] = z.pop;
    jobs[i] = z.jobs;
  });
  const denom = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    let s = 0;
    for (let k = 0; k < n; k++) {
      if (k === i) continue;
      s += jobs[k] * gravity(Math.hypot(x[i] - x[k], y[i] - y[k]) / 1000);
    }
    denom[i] = s || 1;
  }
  return { n, x, y, pop, jobs, denom };
}

export function lineTiming(line: Line, stations: Map<number, Station>) {
  const sys = SYSTEMS[line.system];
  let lengthKm = 0;
  for (let k = 0; k < line.stationIds.length - 1; k++) {
    const a = toXY(
      stations.get(line.stationIds[k])!.lon,
      stations.get(line.stationIds[k])!.lat
    );
    const b = toXY(
      stations.get(line.stationIds[k + 1])!.lon,
      stations.get(line.stationIds[k + 1])!.lat
    );
    lengthKm += Math.hypot(a[0] - b[0], a[1] - b[1]) / 1000;
  }
  const stops = line.stationIds.length;
  const oneWayMin = (lengthKm / sys.speedKmh) * 60 + (stops - 2) * sys.dwellMin;
  const roundTripMin = 2 * oneWayMin + 2 * TURNAROUND_MIN;
  const headwayMin = roundTripMin / Math.max(1, line.trains);
  const capPerHour = (60 / headwayMin) * sys.capacity;
  return { lengthKm, roundTripMin, headwayMin, capPerHour, oneWayMin };
}

type Edge = { to: number; w: number };

export function solve(
  zi: ZoneIndex,
  stations: Station[],
  lines: Line[]
): SimResult {
  const active = lines.filter(l => l.stationIds.length >= 2);
  const stationMap = new Map(stations.map(s => [s.id, s]));
  const totalTrips = 2 * TRIPS_PER_PERSON * zi.pop.reduce((a, b) => a + b, 0);
  const empty: SimResult = {
    lines: active.map(l => {
      const t = lineTiming(l, stationMap);
      return {
        lineId: l.id,
        lengthKm: t.lengthKm,
        roundTripMin: t.roundTripMin,
        headwayMin: t.headwayMin,
        capPerHour: t.capPerHour,
        segments: l.stationIds.slice(0, -1).map((s, k) => ({
          from: s,
          to: l.stationIds[k + 1],
          fwdA: 0,
          bwdA: 0
        })),
        dailyRiders: 0
      };
    }),
    stationEntries: {},
    stationBoard: {},
    totalTrips,
    transitTrips: 0
  };
  if (!active.length) return empty;

  // 節點：hub(station) 0..N-1；其後為 (line, idx)
  const hubIndex = new Map<number, number>();
  const used = new Set<number>();
  active.forEach(l => l.stationIds.forEach(id => used.add(id)));
  const hubStations = stations.filter(s => used.has(s.id));
  hubStations.forEach((s, i) => hubIndex.set(s.id, i));
  const N = hubStations.length;
  const timings = new Map(active.map(l => [l.id, lineTiming(l, stationMap)]));

  const nodeOf: number[][] = [];
  let V = N;
  active.forEach(l => {
    nodeOf.push(l.stationIds.map(() => V++));
  });
  const adj: Edge[][] = Array.from({ length: V }, () => []);
  // node meta: for ls nodes → [lineIdx, k]
  const meta: Array<[number, number] | null> = new Array(V).fill(null);
  active.forEach((l, li) => {
    const sys = SYSTEMS[l.system];
    const t = timings.get(l.id)!;
    l.stationIds.forEach((sid, k) => {
      const h = hubIndex.get(sid)!;
      const nd = nodeOf[li][k];
      meta[nd] = [li, k];
      adj[h].push({ to: nd, w: t.headwayMin / 2 + BOARD_PENALTY_MIN });
      adj[nd].push({ to: h, w: 0 });
      if (k < l.stationIds.length - 1) {
        const a = stationMap.get(sid)!;
        const b = stationMap.get(l.stationIds[k + 1])!;
        const pa = toXY(a.lon, a.lat);
        const pb = toXY(b.lon, b.lat);
        const km = Math.hypot(pa[0] - pb[0], pa[1] - pb[1]) / 1000;
        const w = (km / sys.speedKmh) * 60 + sys.dwellMin;
        adj[nd].push({ to: nodeOf[li][k + 1], w });
        adj[nodeOf[li][k + 1]].push({ to: nd, w });
      }
    });
  });

  // 每個 hub 的 Dijkstra
  const T = new Float64Array(N * N).fill(Infinity);
  const prev = new Int32Array(N * V).fill(-1);
  const dist = new Float64Array(V);
  const done = new Uint8Array(V);
  for (let s = 0; s < N; s++) {
    dist.fill(Infinity);
    done.fill(0);
    dist[s] = 0;
    for (;;) {
      let u = -1;
      let best = Infinity;
      for (let v = 0; v < V; v++) {
        if (!done[v] && dist[v] < best) {
          best = dist[v];
          u = v;
        }
      }
      if (u < 0) break;
      done[u] = 1;
      for (const e of adj[u]) {
        const nd = best + e.w;
        if (nd < dist[e.to]) {
          dist[e.to] = nd;
          prev[s * V + e.to] = u;
        }
      }
    }
    for (let t = 0; t < N; t++) T[s * N + t] = dist[t];
  }

  // 每個里的可達站（最多 3 個）
  const sxy = hubStations.map(s => toXY(s.lon, s.lat));
  const accessIdx: number[][] = new Array(zi.n);
  const accessMin: number[][] = new Array(zi.n);
  const accessible: number[] = [];
  for (let i = 0; i < zi.n; i++) {
    const cand: Array<[number, number]> = [];
    for (let s = 0; s < N; s++) {
      const d = Math.hypot(zi.x[i] - sxy[s][0], zi.y[i] - sxy[s][1]);
      if (d <= ACCESS_RADIUS_M) cand.push([d, s]);
    }
    cand.sort((a, b) => a[0] - b[0]);
    const top = cand.slice(0, 3);
    accessIdx[i] = top.map(c => c[1]);
    accessMin[i] = top.map(c => ((c[0] * WALK_DETOUR) / 1000 / WALK_KMH) * 60);
    if (top.length) accessible.push(i);
  }

  // 站對站流量（A 向：住 → 工作）
  const F = new Float64Array(N * N);
  let transitOneWay = 0;
  for (const i of accessible) {
    const trips = zi.pop[i] * TRIPS_PER_PERSON;
    for (const j of accessible) {
      if (j === i) continue;
      const dKm = Math.hypot(zi.x[i] - zi.x[j], zi.y[i] - zi.y[j]) / 1000;
      if (dKm < MIN_TRANSIT_KM) continue;
      let best = Infinity;
      let ba = -1;
      let bb = -1;
      for (let p = 0; p < accessIdx[i].length; p++) {
        for (let q = 0; q < accessIdx[j].length; q++) {
          const a = accessIdx[i][p];
          const b = accessIdx[j][q];
          if (a === b) continue;
          const tt = accessMin[i][p] + T[a * N + b] + accessMin[j][q];
          if (tt < best) {
            best = tt;
            ba = a;
            bb = b;
          }
        }
      }
      if (ba < 0 || !isFinite(best)) continue;
      const car = CAR_BASE_MIN + CAR_MIN_PER_KM * dKm;
      const share =
        1 / (1 + Math.exp((best - car) / MODE_SCALE_MIN + MODE_BIAS));
      const demand = (trips * zi.jobs[j] * gravity(dKm)) / zi.denom[i];
      const flow = demand * share;
      F[ba * N + bb] += flow;
      transitOneWay += flow;
    }
  }

  // 路徑回溯 → 路段流量
  const seg: Array<Array<[number, number]>> = active.map(l =>
    l.stationIds.slice(0, -1).map(() => [0, 0] as [number, number])
  );
  const lineRiders = new Array(active.length).fill(0);
  const entries = new Float64Array(N);
  const boardA = new Float64Array(N);
  const boardB = new Float64Array(N);
  for (let a = 0; a < N; a++) {
    for (let b = 0; b < N; b++) {
      const f = F[a * N + b];
      if (f <= 0) continue;
      entries[a] += f;
      entries[b] += f;
      boardA[a] += f;
      boardB[b] += f;
      let cur = b;
      while (cur !== a) {
        const p = prev[a * V + cur];
        if (p < 0) break;
        const mp = meta[p];
        const mc = meta[cur];
        if (mp && mc) {
          const [li, k1] = mp;
          const k2 = mc[1];
          if (k2 === k1 + 1) seg[li][k1][0] += f;
          else if (k2 === k1 - 1) seg[li][k2][1] += f;
        } else if (mp && cur < N) {
          lineRiders[mp[0]] += f * 2;
        }
        cur = p;
      }
    }
  }

  const result: SimResult = {
    lines: active.map((l, li) => {
      const t = timings.get(l.id)!;
      return {
        lineId: l.id,
        lengthKm: t.lengthKm,
        roundTripMin: t.roundTripMin,
        headwayMin: t.headwayMin,
        capPerHour: t.capPerHour,
        segments: l.stationIds.slice(0, -1).map((s, k) => ({
          from: s,
          to: l.stationIds[k + 1],
          fwdA: seg[li][k][0],
          bwdA: seg[li][k][1]
        })),
        dailyRiders: lineRiders[li]
      };
    }),
    stationEntries: Object.fromEntries(
      hubStations.map((s, i) => [s.id, entries[i] * 2])
    ),
    stationBoard: Object.fromEntries(
      hubStations.map((s, i) => [s.id, { a: boardA[i], b: boardB[i] }])
    ),
    totalTrips,
    transitTrips: transitOneWay * 2
  };
  return result;
}
