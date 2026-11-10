import {
  ACCESS_RADIUS_M,
  BOARD_PENALTY_MIN,
  CAR_BASE_MIN,
  CAR_MIN_PER_KM,
  GRAVITY_KM,
  MIN_TRANSIT_KM,
  MODE_BIAS,
  MODE_SCALE_MIN,
  CAR_CAPACITY,
  SYSTEMS,
  TRIPS_PER_PERSON,
  TURNAROUND_MIN,
  maxTrains,
  WALK_DETOUR,
  WALK_KMH,
  serviceMinutes
} from './systems';
import { distM, toXY } from './geo';
import { lineTracks, serviceSpan, serviceTrains } from './network';
import type {
  Line,
  LineResult,
  OdPair,
  SegmentLoad,
  Service,
  SimResult,
  Station,
  TransferFlow,
  Zone
} from './types';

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

/** 模擬中的一條「營運線」：某路線的某個區間，只在停靠站上下車 */
type SimLine = {
  line: Line;
  svc: Service;
  /** 行駛範圍內的所有車站（含通過不停的站） */
  span: number[];
  /** 停靠站在 span 中的索引 */
  stopPos: number[];
  stops: number[];
  /** 相鄰停靠站間的距離（公里，沿途直線站距加總） */
  segKm: number[];
  spanKm: number;
  trains: number;
  roundTripMin: number;
  headwayMin: number;
  capPerHour: number;
};

function simLines(lines: Line[], stationMap: Map<number, Station>): SimLine[] {
  const out: SimLine[] = [];
  const km = (a: number, b: number) => {
    const sa = stationMap.get(a)!;
    const sb = stationMap.get(b)!;
    return distM(sa.lon, sa.lat, sb.lon, sb.lat) / 1000;
  };
  for (const line of lines) {
    if (line.stationIds.length < 2) continue;
    const sys = SYSTEMS[line.system];
    for (const svc of line.services) {
      const wanted = serviceTrains(line, svc);
      const { ids, stops: flags } = serviceSpan(line, svc);
      if (wanted < 1 || ids.length < 2) continue;
      const stopPos = flags.flatMap((f, i) => (f ? [i] : []));
      const segKm = stopPos.slice(0, -1).map((p, k) => {
        let d = 0;
        for (let i = p; i < stopPos[k + 1]; i++) d += km(ids[i], ids[i + 1]);
        return d;
      });
      const spanKm = segKm.reduce((a, b) => a + b, 0);
      const oneWay =
        (spanKm / sys.speedKmh) * 60 + (stopPos.length - 2) * sys.dwellMin;
      const roundTripMin = 2 * oneWay + 2 * TURNAROUND_MIN;
      // 同向列車不能追撞，班次受最短發車間隔限制
      const trains = Math.min(wanted, maxTrains(roundTripMin));
      const headwayMin = roundTripMin / trains;
      out.push({
        line,
        svc,
        span: ids,
        stopPos,
        stops: stopPos.map(p => ids[p]),
        segKm,
        spanKm,
        trains,
        roundTripMin,
        headwayMin,
        capPerHour: (60 / headwayMin) * line.cars * CAR_CAPACITY
      });
    }
  }
  return out;
}

/** 依各區間的停靠站流量，彙整成每條路線實體軌道區段的流量與運能 */
function summarize(
  lines: Line[],
  sls: SimLine[],
  stationMap: Map<number, Station>,
  seg: Array<Array<[number, number]>>,
  riders: number[],
  lineOd: Map<number, OdPair[]> = new Map()
): LineResult[] {
  const out: LineResult[] = [];
  for (const line of lines) {
    if (line.stationIds.length < 2) continue;
    const segments: SegmentLoad[] = [];
    const index = new Map<string, number>();
    let lengthKm = 0;
    for (const t of lineTracks(line)) {
      for (let k = 0; k < t.stationIds.length - 1; k++) {
        const a = t.stationIds[k];
        const b = t.stationIds[k + 1];
        index.set(`${a}>${b}`, segments.length);
        segments.push({ from: a, to: b, fwdA: 0, bwdA: 0, cap: 0 });
        const sa = stationMap.get(a)!;
        const sb = stationMap.get(b)!;
        lengthKm += distM(sa.lon, sa.lat, sb.lon, sb.lat) / 1000;
      }
    }
    const tph = new Array(segments.length).fill(0);
    let trainKm = 0;
    let dailyRiders = 0;
    const services = [];
    for (let si = 0; si < sls.length; si++) {
      const sl = sls[si];
      if (sl.line !== line) continue;
      for (let k = 0; k < sl.stopPos.length - 1; k++) {
        for (let i = sl.stopPos[k]; i < sl.stopPos[k + 1]; i++) {
          const fw = index.get(`${sl.span[i]}>${sl.span[i + 1]}`);
          const bw = index.get(`${sl.span[i + 1]}>${sl.span[i]}`);
          const [f, b] = seg[si][k];
          if (fw !== undefined) {
            segments[fw].fwdA += f;
            segments[fw].bwdA += b;
          } else if (bw !== undefined) {
            segments[bw].fwdA += b;
            segments[bw].bwdA += f;
          }
          const x = fw ?? bw;
          if (x !== undefined) {
            segments[x].cap += sl.capPerHour;
            tph[x] += 60 / sl.headwayMin;
          }
        }
      }
      trainKm +=
        (sl.trains * serviceMinutes(line.offPeak) * 2 * sl.spanKm) /
        sl.roundTripMin;
      dailyRiders += riders[si];
      services.push({
        serviceId: sl.svc.id,
        trains: sl.trains,
        headwayMin: sl.headwayMin,
        roundTripMin: sl.roundTripMin,
        dailyRiders: riders[si]
      });
    }
    const best = Math.max(0, ...tph);
    out.push({
      lineId: line.id,
      lengthKm,
      headwayMin: best ? 60 / best : 0,
      offPeak: line.offPeak,
      trainKm,
      segments,
      services,
      dailyRiders,
      od: lineOd.get(line.id) ?? []
    });
  }
  return out;
}

type Edge = { to: number; w: number };

export function solve(
  zi: ZoneIndex,
  stations: Station[],
  lines: Line[]
): SimResult {
  const stationMap = new Map(stations.map(s => [s.id, s]));
  const sls = simLines(lines, stationMap);
  const population = zi.pop.reduce((a, b) => a + b, 0);
  const totalTrips = 2 * TRIPS_PER_PERSON * population;
  if (!sls.length)
    return {
      lines: summarize(lines, sls, stationMap, [], []),
      stationEntries: {},
      stationBoard: {},
      stationTransfers: {},
      stationOD: {},
      odPairs: [],
      transferFlows: [],
      transferTrips: 0,
      transferWaitMin: 0,
      coverage: 0,
      totalTrips,
      population,
      transitTrips: 0
    };

  // 節點：hub(station) 0..N-1；其後為 (營運線, 停靠站序)
  const hubIndex = new Map<number, number>();
  const used = new Set<number>();
  sls.forEach(l => l.stops.forEach(id => used.add(id)));
  const hubStations = stations.filter(s => used.has(s.id));
  hubStations.forEach((s, i) => hubIndex.set(s.id, i));
  const N = hubStations.length;

  const nodeOf: number[][] = [];
  let V = N;
  sls.forEach(l => {
    nodeOf.push(l.stops.map(() => V++));
  });
  const adj: Edge[][] = Array.from({ length: V }, () => []);
  // node meta: 營運線節點 → [營運線索引, 停靠站序]
  const meta: Array<[number, number] | null> = new Array(V).fill(null);
  sls.forEach((l, li) => {
    const sys = SYSTEMS[l.line.system];
    l.stops.forEach((sid, k) => {
      const h = hubIndex.get(sid)!;
      const nd = nodeOf[li][k];
      meta[nd] = [li, k];
      adj[h].push({ to: nd, w: l.headwayMin / 2 + BOARD_PENALTY_MIN });
      adj[nd].push({ to: h, w: 0 });
      if (k < l.stops.length - 1) {
        const w = (l.segKm[k] / sys.speedKmh) * 60 + sys.dwellMin;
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

  // 路徑回溯 → 各營運線停靠站間的流量
  const seg: Array<Array<[number, number]>> = sls.map(l =>
    l.stops.slice(0, -1).map(() => [0, 0] as [number, number])
  );
  const lineRiders = new Array(sls.length).fill(0);
  const transfers = new Float64Array(N);
  const flowMap = new Map<string, TransferFlow>();
  const lineOdMap = new Map<number, Map<string, OdPair>>();
  let transferTrips = 0;
  let transferWait = 0;
  let transferCount = 0;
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
      let changed = false;
      const used = new Set<number>();
      while (cur !== a) {
        const p = prev[a * V + cur];
        if (p < 0) break;
        const mp = meta[p];
        const mc = meta[cur];
        // 中途經過的轉運節點＝在該站下車再換車
        if (!mp && p !== a && mc) {
          transfers[p] += f * 2;
          changed = true;
          const pn = prev[a * V + p];
          const before = pn >= 0 ? meta[pn] : null;
          const to = sls[mc[0]];
          transferCount += f * 2;
          transferWait += f * 2 * (to.headwayMin / 2);
          if (before) {
            const from = sls[before[0]].line.id;
            const key = `${from}>${to.line.id}@${hubStations[p].id}`;
            const hit = flowMap.get(key);
            if (hit) hit.trips += f * 2;
            else
              flowMap.set(key, {
                from,
                to: to.line.id,
                at: hubStations[p].id,
                trips: f * 2
              });
          }
        }
        if (mp && mc) {
          used.add(sls[mp[0]].line.id);
          const [li, k1] = mp;
          const k2 = mc[1];
          if (k2 === k1 + 1) seg[li][k1][0] += f;
          else if (k2 === k1 - 1) seg[li][k2][1] += f;
        } else if (mp && cur < N) {
          lineRiders[mp[0]] += f * 2;
        }
        cur = p;
      }
      if (changed) transferTrips += f * 2;
      const [lo, hi] = a < b ? [a, b] : [b, a];
      const key = `${lo}-${hi}`;
      for (const id of used) {
        const m = lineOdMap.get(id) ?? new Map<string, OdPair>();
        lineOdMap.set(id, m);
        const hit = m.get(key);
        if (hit) hit.trips += f;
        else
          m.set(key, {
            a: hubStations[lo].id,
            b: hubStations[hi].id,
            trips: f
          });
      }
    }
  }
  const top = (m: Iterable<OdPair>, n: number) =>
    [...m].sort((x, y) => y.trips - x.trips).slice(0, n);
  const lineOd = new Map<number, OdPair[]>(
    [...lineOdMap].map(([id, m]) => [id, top(m.values(), 3)])
  );
  const pairs: OdPair[] = [];
  for (let a = 0; a < N; a++)
    for (let b = a + 1; b < N; b++) {
      const trips = F[a * N + b] + F[b * N + a];
      if (trips > 0)
        pairs.push({ a: hubStations[a].id, b: hubStations[b].id, trips });
    }
  const popAll = zi.pop.reduce((x, y) => x + y, 0);
  const popCovered = accessible.reduce((x, i) => x + zi.pop[i], 0);

  const od: SimResult['stationOD'] = {};
  hubStations.forEach((st, s) => {
    const rows: { to: number; trips: number }[] = [];
    for (let t = 0; t < N; t++) {
      const trips = F[s * N + t] + F[t * N + s];
      if (t !== s && trips > 0) rows.push({ to: hubStations[t].id, trips });
    }
    od[st.id] = rows.sort((x, y) => y.trips - x.trips).slice(0, 3);
  });

  return {
    lines: summarize(lines, sls, stationMap, seg, lineRiders, lineOd),
    stationEntries: Object.fromEntries(
      hubStations.map((s, i) => [s.id, entries[i] * 2])
    ),
    stationBoard: Object.fromEntries(
      hubStations.map((s, i) => [s.id, { a: boardA[i], b: boardB[i] }])
    ),
    stationTransfers: Object.fromEntries(
      hubStations.map((s, i) => [s.id, transfers[i]])
    ),
    stationOD: od,
    odPairs: top(pairs, 10),
    transferFlows: [...flowMap.values()],
    transferTrips,
    transferWaitMin: transferCount ? transferWait / transferCount : 0,
    coverage: popAll ? popCovered / popAll : 0,
    totalTrips,
    population,
    transitTrips: transitOneWay * 2
  };
}
