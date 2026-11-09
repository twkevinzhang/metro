import {
  AUTO_STATION_SPACING_M,
  LINE_COLORS,
  MAX_TRAINS,
  MIN_STATION_SPACING_M,
  STATION_SNAP_M
} from './systems';
import { distM } from './geo';
import type { Line, Station, SystemId } from './types';

export type GameState = {
  stations: Station[];
  lines: Line[];
  activeLineId: number | null;
  nextStationId: number;
  nextLineId: number;
};

export type Store = { cur: GameState; past: GameState[]; future: GameState[] };

export type Action =
  | { type: 'add'; lon: number; lat: number }
  | { type: 'newLine' }
  | { type: 'select'; id: number }
  | { type: 'trains'; delta: number }
  | { type: 'system'; system: SystemId }
  | { type: 'removeLine' }
  | { type: 'undo' }
  | { type: 'redo' };

export const initialStore: Store = {
  cur: {
    stations: [],
    lines: [],
    activeLineId: null,
    nextStationId: 1,
    nextLineId: 1
  },
  past: [],
  future: []
};

function makeLine(s: GameState): Line {
  return {
    id: s.nextLineId,
    name: `${s.nextLineId}號線`,
    color: LINE_COLORS[(s.nextLineId - 1) % LINE_COLORS.length],
    system: 'heavy',
    stationIds: [],
    trains: 4
  };
}

function nearest(
  stations: Station[],
  lon: number,
  lat: number,
  within: number
): Station | null {
  let best: Station | null = null;
  let bd = within;
  for (const st of stations) {
    const d = distM(st.lon, st.lat, lon, lat);
    if (d <= bd) {
      bd = d;
      best = st;
    }
  }
  return best;
}

function addPoint(s: GameState, lon: number, lat: number): GameState {
  let lines = s.lines;
  let nextLineId = s.nextLineId;
  let active = lines.find(l => l.id === s.activeLineId);
  if (!active) {
    active = makeLine(s);
    lines = [...lines, active];
    nextLineId++;
  }
  const stations = [...s.stations];
  let nextStationId = s.nextStationId;
  const ids = [...active.stationIds];

  const getOrCreate = (
    plon: number,
    plat: number,
    snap: boolean
  ): Station | null => {
    const hit = snap ? nearest(stations, plon, plat, STATION_SNAP_M) : null;
    if (hit) return ids.includes(hit.id) ? null : hit;
    const st = { id: nextStationId++, lon: plon, lat: plat };
    stations.push(st);
    return st;
  };

  const last = ids.length
    ? stations.find(x => x.id === ids[ids.length - 1])!
    : null;
  const target = nearest(stations, lon, lat, STATION_SNAP_M);
  if (target && ids.includes(target.id)) return s;
  const tlon = target ? target.lon : lon;
  const tlat = target ? target.lat : lat;

  if (last) {
    const dist = distM(last.lon, last.lat, tlon, tlat);
    if (!target && dist < MIN_STATION_SPACING_M) return s;
    if (dist > AUTO_STATION_SPACING_M * 1.5) {
      const n = Math.round(dist / AUTO_STATION_SPACING_M) - 1;
      for (let k = 1; k <= n; k++) {
        const f = k / (n + 1);
        const mid = getOrCreate(
          last.lon + (tlon - last.lon) * f,
          last.lat + (tlat - last.lat) * f,
          true
        );
        if (mid) ids.push(mid.id);
      }
    }
  }
  const fin = target ?? getOrCreate(lon, lat, false)!;
  ids.push(fin.id);

  lines = lines.map(l => (l.id === active!.id ? { ...l, stationIds: ids } : l));
  if (!lines.some(l => l.id === active!.id))
    lines = [...lines, { ...active, stationIds: ids }];
  return {
    stations,
    lines,
    activeLineId: active.id,
    nextStationId,
    nextLineId
  };
}

function prune(s: GameState): GameState {
  const used = new Set(s.lines.flatMap(l => l.stationIds));
  return { ...s, stations: s.stations.filter(st => used.has(st.id)) };
}

function step(s: GameState, a: Action): GameState {
  switch (a.type) {
    case 'add':
      return addPoint(s, a.lon, a.lat);
    case 'newLine': {
      const line = makeLine(s);
      return {
        ...s,
        lines: [...s.lines, line],
        activeLineId: line.id,
        nextLineId: s.nextLineId + 1
      };
    }
    case 'select':
      return { ...s, activeLineId: a.id };
    case 'trains':
      return {
        ...s,
        lines: s.lines.map(l =>
          l.id === s.activeLineId
            ? {
                ...l,
                trains: Math.min(MAX_TRAINS, Math.max(1, l.trains + a.delta))
              }
            : l
        )
      };
    case 'system':
      return {
        ...s,
        lines: s.lines.map(l =>
          l.id === s.activeLineId ? { ...l, system: a.system } : l
        )
      };
    case 'removeLine': {
      const lines = s.lines.filter(l => l.id !== s.activeLineId);
      return prune({
        ...s,
        lines,
        activeLineId: lines.length ? lines[lines.length - 1].id : null
      });
    }
    default:
      return s;
  }
}

export function reducer(store: Store, a: Action): Store {
  if (a.type === 'undo') {
    const prev = store.past[store.past.length - 1];
    if (!prev) return store;
    return {
      cur: prev,
      past: store.past.slice(0, -1),
      future: [store.cur, ...store.future]
    };
  }
  if (a.type === 'redo') {
    const next = store.future[0];
    if (!next) return store;
    return {
      cur: next,
      past: [...store.past, store.cur],
      future: store.future.slice(1)
    };
  }
  if (a.type === 'select') return { ...store, cur: step(store.cur, a) };
  const cur = step(store.cur, a);
  if (cur === store.cur) return store;
  return { cur, past: [...store.past, store.cur], future: [] };
}
