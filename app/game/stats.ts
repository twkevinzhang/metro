import { segmentLoadPct } from './load';
import { lineStationIds } from './network';
import { PROFILE_A, PROFILE_B, trainFactor } from './systems';
import type { Line, OdPair, SimResult, Station } from './types';

/** 圖表顯示的時段：06–23 時 */
export const CHART_HOURS = Array.from({ length: 18 }, (_, i) => i + 6);

/** 品質分：100 減去各項扣分；扣分上限與係數為暫定假設，未經校準 */
export type Quality = {
  score: number;
  wait: number;
  transfer: number;
  crowd: number;
};

export type Flow = { from: number; to: number; trips: number };

export type Stats = {
  riders: number;
  hourlyTrips: number[];
  peakTripHour: number;
  hourlyLoad: number[];
  peakLoad: { hour: number; pct: number };
  /** 全日平均載客率（流量除以運能） */
  avgLoad: number;
  /** 超出運能而上不了車的人次占比 */
  overload: number;
  /** 尖峰最擁擠的區段 */
  segments: { from: number; to: number; lineId: number; pct: number }[];
  lineLoads: { lineId: number; hour: number; pct: number }[];
  /** 進站旅客的平均候車分鐘 */
  waitMin: number;
  worstPlatform: { stationId: number; hour: number; people: number } | null;
  quality: Quality;
  transfer: {
    total: number;
    trips: number;
    rate: number;
    avg: number;
    waitMin: number;
    directions: Flow[];
    routes: Flow[];
    stations: { id: number; trips: number }[];
  };
  topStations: { id: number; entries: number }[];
  od: OdPair[];
};

const clamp = (v: number, lo: number, hi: number) =>
  Math.min(hi, Math.max(lo, v));

/**
 * 彙整統計；scope 為 'all' 時涵蓋全網，否則只看該路線。
 * 候車以「進站人數 × 各線班距合併後的一半」估算。
 */
export function computeStats(
  stations: Station[],
  lines: Line[],
  result: SimResult,
  scope: 'all' | number
): Stats {
  const scoped = lines.filter(l => scope === 'all' || l.id === scope);
  const ids = new Set(scoped.map(l => l.id));
  const lrs = result.lines.filter(r => ids.has(r.lineId));
  const inScope = new Set(scoped.flatMap(lineStationIds));

  const riders =
    scope === 'all'
      ? result.transitTrips
      : (lrs.find(r => r.lineId === scope)?.dailyRiders ?? 0);
  const hourlyTrips = Array.from(
    { length: 24 },
    (_, h) => (riders * (PROFILE_A[h] + PROFILE_B[h])) / 2
  );
  const peakTripHour = CHART_HOURS.reduce(
    (b, h) => (hourlyTrips[h] > hourlyTrips[b] ? h : b),
    CHART_HOURS[0]
  );

  // 載客率：區段每小時流量與運能
  const hourlyLoad = new Array(24).fill(0);
  const segments: Stats['segments'] = [];
  const lineLoads: Stats['lineLoads'] = [];
  let flowSum = 0;
  let capSum = 0;
  let overSum = 0;
  for (const lr of lrs) {
    let linePeak = { hour: 0, pct: 0 };
    for (const seg of lr.segments) {
      let segPeak = 0;
      for (let h = 0; h < 24; h++) {
        const { fwd, bwd } = segmentLoadPct(seg, lr.offPeak, h);
        const worst = Math.max(fwd, bwd);
        hourlyLoad[h] = Math.max(hourlyLoad[h], worst);
        segPeak = Math.max(segPeak, worst);
        if (worst > linePeak.pct) linePeak = { hour: h, pct: worst };
        const cap = seg.cap * trainFactor(h, lr.offPeak);
        if (cap > 0 && h >= 6) {
          for (const r of [fwd, bwd]) {
            flowSum += r * cap;
            capSum += cap;
            overSum += Math.max(0, r - 1) * cap;
          }
        }
      }
      segments.push({
        from: seg.from,
        to: seg.to,
        lineId: lr.lineId,
        pct: segPeak
      });
    }
    lineLoads.push({ lineId: lr.lineId, ...linePeak });
  }
  segments.sort((a, b) => b.pct - a.pct);
  const peakHour = CHART_HOURS.reduce(
    (b, h) => (hourlyLoad[h] > hourlyLoad[b] ? h : b),
    CHART_HOURS[0]
  );

  // 候車：各站進站流量 × 平均候車時間
  let waitWeighted = 0;
  let tapTotal = 0;
  let worstPlatform: Stats['worstPlatform'] = null;
  for (const st of stations) {
    if (!inScope.has(st.id)) continue;
    const board = result.stationBoard[st.id];
    if (!board) continue;
    const through = scoped.filter(l => lineStationIds(l).includes(st.id));
    for (const h of CHART_HOURS) {
      const inflow = board.a * PROFILE_A[h] + board.b * PROFILE_B[h];
      const freq = through.reduce((x, l) => {
        const lr = result.lines.find(r => r.lineId === l.id);
        return lr?.headwayMin
          ? x + trainFactor(h, l.offPeak) / lr.headwayMin
          : x;
      }, 0);
      if (freq <= 0) continue;
      const wait = 1 / (2 * freq);
      waitWeighted += inflow * wait;
      tapTotal += inflow;
      const people = (inflow / 60) * wait;
      if (!worstPlatform || people > worstPlatform.people)
        worstPlatform = { stationId: st.id, hour: h, people };
    }
  }
  const waitMin = tapTotal ? waitWeighted / tapTotal : 0;

  // 轉乘
  const flows = result.transferFlows.filter(
    f => scope === 'all' || f.from === scope || f.to === scope
  );
  const total = flows.reduce((x, f) => x + f.trips, 0);
  const dir = new Map<string, Flow>();
  const route = new Map<string, Flow>();
  const at = new Map<number, number>();
  for (const f of flows) {
    if (f.from === f.to) continue;
    const dk = `${f.from}>${f.to}`;
    dir.set(dk, {
      from: f.from,
      to: f.to,
      trips: (dir.get(dk)?.trips ?? 0) + f.trips
    });
    const [lo, hi] = f.from < f.to ? [f.from, f.to] : [f.to, f.from];
    const rk = `${lo}-${hi}`;
    route.set(rk, {
      from: lo,
      to: hi,
      trips: (route.get(rk)?.trips ?? 0) + f.trips
    });
    at.set(f.at, (at.get(f.at) ?? 0) + f.trips);
  }
  const byTrips = <T extends { trips: number }>(m: Iterable<T>) =>
    [...m].sort((x, y) => y.trips - x.trips);
  const transferTrips =
    scope === 'all' ? result.transferTrips : Math.min(total, riders);
  const transferRate = riders > 0 ? transferTrips / riders : 0;

  const overload = flowSum > 0 ? overSum / flowSum : 0;
  const penalty = {
    wait: clamp(Math.round(waitMin * 3), 0, 60),
    crowd: clamp(Math.round(overload * 100), 0, 30),
    transfer: clamp(Math.round(transferRate * 100), 0, 20)
  };
  const quality: Quality = {
    ...penalty,
    score: clamp(100 - penalty.wait - penalty.crowd - penalty.transfer, 0, 100)
  };

  return {
    riders,
    hourlyTrips,
    peakTripHour,
    hourlyLoad,
    peakLoad: { hour: peakHour, pct: hourlyLoad[peakHour] },
    avgLoad: capSum > 0 ? flowSum / capSum : 0,
    overload,
    segments: segments.slice(0, 3),
    lineLoads,
    waitMin,
    worstPlatform,
    quality,
    transfer: {
      total,
      trips: transferTrips,
      rate: transferRate,
      avg: riders > 0 ? total / riders : 0,
      waitMin: result.transferWaitMin,
      directions: byTrips(dir.values()).slice(0, 3),
      routes: byTrips(route.values()).slice(0, 3),
      stations: byTrips([...at].map(([id, trips]) => ({ id, trips }))).slice(
        0,
        3
      )
    },
    topStations: [...inScope]
      .map(id => ({ id, entries: result.stationEntries[id] ?? 0 }))
      .sort((a, b) => b.entries - a.entries)
      .slice(0, 3),
    od:
      scope === 'all'
        ? result.odPairs.slice(0, 3)
        : (lrs.find(r => r.lineId === scope)?.od ?? [])
  };
}
