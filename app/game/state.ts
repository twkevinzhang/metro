import {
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
  nextStationId: number;
  nextLineId: number;
};

export type Store = { cur: GameState; past: GameState[]; future: GameState[] };

/** 站在路線中的位置：頭端、尾端，或插入到指定索引 */
export type Slot = 'head' | 'tail' | number;

export type Action =
  | { type: 'newLine' }
  | {
      type: 'place';
      lineId: number;
      lon: number;
      lat: number;
      name: string;
      at: Slot;
    }
  | { type: 'moveStation'; id: number; lon: number; lat: number }
  | { type: 'renameStation'; id: number; name: string }
  | { type: 'removeStation'; id: number }
  | { type: 'removeLine'; id: number }
  | { type: 'trains'; lineId: number; delta: number }
  | { type: 'system'; lineId: number; system: SystemId }
  | { type: 'restore'; state: GameState; pastLen: number }
  | { type: 'reset' }
  | { type: 'undo' }
  | { type: 'redo' };

const EMPTY_STATE: GameState = {
  stations: [],
  lines: [],
  nextStationId: 1,
  nextLineId: 1
};

export const initialStore: Store = { cur: EMPTY_STATE, past: [], future: [] };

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

export function nearestStation(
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

/** 在路線上放一個站：點到既有站就串接，否則新建；插入時會落在相鄰兩站之間 */
function place(s: GameState, a: Extract<Action, { type: 'place' }>): GameState {
  const line = s.lines.find(l => l.id === a.lineId);
  if (!line) return s;
  const byId = new Map(s.stations.map(st => [st.id, st]));
  const target = nearestStation(s.stations, a.lon, a.lat, STATION_SNAP_M);
  if (target && line.stationIds.includes(target.id)) return s;

  const ids = [...line.stationIds];
  const index =
    a.at === 'head'
      ? 0
      : a.at === 'tail'
        ? ids.length
        : Math.min(a.at, ids.length);
  const lon = target ? target.lon : a.lon;
  const lat = target ? target.lat : a.lat;
  if (!target) {
    const near = [ids[index - 1], ids[index]]
      .map(id => (id === undefined ? undefined : byId.get(id)))
      .filter((st): st is Station => !!st);
    if (
      near.some(st => distM(st.lon, st.lat, lon, lat) < MIN_STATION_SPACING_M)
    )
      return s;
  }

  let stations = s.stations;
  let nextStationId = s.nextStationId;
  let id: number;
  if (target) {
    id = target.id;
  } else {
    id = nextStationId++;
    stations = [...stations, { id, lon, lat, name: a.name }];
  }
  ids.splice(index, 0, id);
  return {
    ...s,
    stations,
    nextStationId,
    lines: s.lines.map(l => (l.id === line.id ? { ...l, stationIds: ids } : l))
  };
}

/** 移除沒有任何路線經過的車站 */
function prune(s: GameState): GameState {
  const used = new Set(s.lines.flatMap(l => l.stationIds));
  return { ...s, stations: s.stations.filter(st => used.has(st.id)) };
}

function step(s: GameState, a: Action): GameState {
  switch (a.type) {
    case 'newLine': {
      const line = makeLine(s);
      return {
        ...s,
        lines: [...s.lines, line],
        nextLineId: s.nextLineId + 1
      };
    }
    case 'place':
      return place(s, a);
    case 'moveStation':
      return {
        ...s,
        stations: s.stations.map(st =>
          st.id === a.id ? { ...st, lon: a.lon, lat: a.lat } : st
        )
      };
    case 'renameStation': {
      const name = a.name.trim();
      if (!name) return s;
      return {
        ...s,
        stations: s.stations.map(st => (st.id === a.id ? { ...st, name } : st))
      };
    }
    case 'removeStation':
      return prune({
        ...s,
        lines: s.lines
          .map(l => ({
            ...l,
            stationIds: l.stationIds.filter(id => id !== a.id)
          }))
          .filter(l => l.stationIds.length >= 2)
      });
    case 'removeLine':
      return prune({ ...s, lines: s.lines.filter(l => l.id !== a.id) });
    case 'trains':
      return {
        ...s,
        lines: s.lines.map(l =>
          l.id === a.lineId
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
          l.id === a.lineId ? { ...l, system: a.system } : l
        )
      };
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
  if (a.type === 'restore') {
    return { cur: a.state, past: store.past.slice(0, a.pastLen), future: [] };
  }
  if (a.type === 'reset') return initialStore;
  const cur = step(store.cur, a);
  if (cur === store.cur) return store;
  return { cur, past: [...store.past, store.cur], future: [] };
}
