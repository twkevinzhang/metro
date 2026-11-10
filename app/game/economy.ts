import { distM } from './geo';
import { lineStationIds } from './network';
import type { Line, SimResult, Station, SystemId } from './types';

/**
 * 收支模型（暫定假設，未依實際票價與成本校準；單位新臺幣／日）。
 * 票收 = 每趟基本票價 + 每公里票價 × 乘客公里；
 * 成本 = 列車每公里營運費 × 列車公里 + 每站每日維運費。不含建設費。
 */
export const FARE_BASE = 15;
export const FARE_PER_KM = 2;
/** 每節車廂每公里營運費 */
const COST_PER_CAR_KM = 35;
const COST_PER_STATION_DAY: Record<SystemId, number> = {
  heavy: 20000,
  medium: 8000
};

export type Money = { revenue: number; cost: number };

export type Economy = {
  total: Money;
  /** 全網成本中，列車與車站各占多少 */
  split: { train: number; station: number };
  lines: Map<number, Money>;
  stations: Map<number, Money>;
};

/** 收支比；成本為 0 時無意義 */
export const ratio = (m: Money) => (m.cost > 0 ? m.revenue / m.cost : null);

export function computeEconomy(
  stations: Station[],
  lines: Line[],
  result: SimResult
): Economy {
  const byId = new Map(stations.map(s => [s.id, s]));
  const lineById = new Map(lines.map(l => [l.id, l]));
  const through = new Map<number, Line[]>();
  for (const l of result.lines) {
    const line = lineById.get(l.lineId);
    if (!line) continue;
    for (const id of lineStationIds(line))
      through.set(id, [...(through.get(id) ?? []), line]);
  }

  const trainCost = new Map<number, number>();
  const perKmRevenue = new Map<number, number>();
  for (const lr of result.lines) {
    const line = lineById.get(lr.lineId);
    if (!line) continue;
    let paxKm = 0;
    for (const seg of lr.segments) {
      const a = byId.get(seg.from);
      const b = byId.get(seg.to);
      if (a && b)
        paxKm +=
          (2 * (seg.fwdA + seg.bwdA) * distM(a.lon, a.lat, b.lon, b.lat)) /
          1000;
    }
    trainCost.set(line.id, lr.trainKm * line.cars * COST_PER_CAR_KM);
    perKmRevenue.set(line.id, FARE_PER_KM * paxKm);
  }

  const stationDay = new Map<number, number>();
  for (const [id, ls] of through)
    stationDay.set(
      id,
      Math.max(...ls.map(l => COST_PER_STATION_DAY[l.system]))
    );

  // 基本票價依各線搭乘人次分攤；乘客公里的部分直接歸屬該線
  const baseTotal = FARE_BASE * result.transitTrips;
  const riders = result.lines.reduce((a, l) => a + l.dailyRiders, 0);
  const lineMoney = new Map<number, Money>();
  for (const lr of result.lines) {
    const line = lineById.get(lr.lineId);
    if (!line) continue;
    const stationShare = lineStationIds(line).reduce(
      (a, id) => a + (stationDay.get(id) ?? 0) / (through.get(id)?.length || 1),
      0
    );
    lineMoney.set(line.id, {
      revenue:
        (perKmRevenue.get(line.id) ?? 0) +
        (riders ? (baseTotal * lr.dailyRiders) / riders : 0),
      cost: (trainCost.get(line.id) ?? 0) + stationShare
    });
  }

  const total: Money = { revenue: 0, cost: 0 };
  for (const m of lineMoney.values()) {
    total.revenue += m.revenue;
    total.cost += m.cost;
  }

  // 車站票收以進站人次占比分攤；成本為站本身維運費加上所屬路線的列車成本均分
  const tapIns = (id: number) => {
    const b = result.stationBoard[id];
    return b ? b.a + b.b : 0;
  };
  const tapTotal = [...through.keys()].reduce((a, id) => a + tapIns(id), 0);
  const stationMoney = new Map<number, Money>();
  for (const [id, ls] of through) {
    const trains = ls.reduce((a, l) => {
      const n = lineStationIds(l).length;
      return a + (n ? (trainCost.get(l.id) ?? 0) / n : 0);
    }, 0);
    stationMoney.set(id, {
      revenue: tapTotal ? (total.revenue * tapIns(id)) / tapTotal : 0,
      cost: (stationDay.get(id) ?? 0) + trains
    });
  }
  const split = {
    train: [...trainCost.values()].reduce((x, y) => x + y, 0),
    station: [...stationDay.values()].reduce((x, y) => x + y, 0)
  };
  return { total, split, lines: lineMoney, stations: stationMoney };
}
