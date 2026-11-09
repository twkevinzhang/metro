import type { Branch, Line, Service } from './types';

/** 軌道：幹線，或以接點站開頭的支線 */
export type TrackKey = 'trunk' | number;
export type Track = { key: TrackKey; stationIds: number[] };

export function branchTrack(b: Branch): number[] {
  return [b.fromStationId, ...b.stationIds];
}

export function lineTracks(line: Line): Track[] {
  const out: Track[] = [{ key: 'trunk', stationIds: line.stationIds }];
  for (const b of line.branches)
    if (b.stationIds.length)
      out.push({ key: b.id, stationIds: branchTrack(b) });
  return out;
}

export function trackIds(line: Line, key: TrackKey): number[] {
  if (key === 'trunk') return line.stationIds;
  const b = line.branches.find(x => x.id === key);
  return b ? branchTrack(b) : [];
}

/** 路線經過的所有車站（幹線與支線，不重複） */
export function lineStationIds(line: Line): number[] {
  const out = [...line.stationIds];
  for (const b of line.branches) for (const id of b.stationIds) out.push(id);
  return out;
}

export const mainService = (line: Line): Service => line.services[0];

/** 主線分得的比例＝扣除其他區間後的剩餘 */
export function serviceShare(line: Line, s: Service): number {
  if (s.id !== mainService(line).id) return s.share;
  const others = line.services.slice(1).reduce((a, x) => a + x.share, 0);
  return Math.max(0, 1 - others);
}

/** 區間分到的尖峰列車數 */
export function serviceTrains(line: Line, s: Service): number {
  return Math.round(line.trains * serviceShare(line, s));
}

/** 區間行駛的完整路徑（不論停靠）：幹線，或幹線頭端到接點再轉入支線 */
export function serviceRoute(line: Line, s: Service): number[] {
  if (s.branchId === null) return line.stationIds;
  const b = line.branches.find(x => x.id === s.branchId);
  if (!b) return line.stationIds;
  const j = line.stationIds.indexOf(b.fromStationId);
  if (j < 0) return line.stationIds;
  return [...line.stationIds.slice(0, j + 1), ...b.stationIds];
}

/** 實際行駛範圍（第一個到最後一個停靠站）與各站是否停靠 */
export function serviceSpan(
  line: Line,
  s: Service
): { ids: number[]; stops: boolean[] } {
  const route = serviceRoute(line, s);
  const set = s.stops === 'all' ? null : new Set(s.stops);
  const flags = route.map(id => !set || set.has(id));
  const first = flags.indexOf(true);
  const last = flags.lastIndexOf(true);
  if (first < 0 || first === last) return { ids: [], stops: [] };
  return {
    ids: route.slice(first, last + 1),
    stops: flags.slice(first, last + 1)
  };
}

/** 車站在某條線上是哪條軌道的端點（可延伸）；接點站本身不算 */
export function terminalTracks(
  line: Line,
  stationId: number
): { key: TrackKey; end: 'head' | 'tail' }[] {
  const out: { key: TrackKey; end: 'head' | 'tail' }[] = [];
  const t = line.stationIds;
  if (t[0] === stationId) out.push({ key: 'trunk', end: 'head' });
  if (t[t.length - 1] === stationId) out.push({ key: 'trunk', end: 'tail' });
  for (const b of line.branches) {
    if (b.stationIds[b.stationIds.length - 1] === stationId)
      out.push({ key: b.id, end: 'tail' });
  }
  return out;
}
