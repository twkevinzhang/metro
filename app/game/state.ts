import {
  DEFAULT_CARS,
  LINE_COLORS,
  MAX_CARS,
  MAX_TRAINS,
  MIN_CARS,
  MIN_STATION_SPACING_M,
  STATION_SNAP_M,
  systemOfCars
} from './systems';
import { distM } from './geo';
import { lineStationIds, lineTracks, trackIds, type TrackKey } from './network';
import { routeKey, type Routes } from './path';
import type { Line, Service, Station } from './types';

export type GameState = {
  stations: Station[];
  lines: Line[];
  nextStationId: number;
  nextLineId: number;
  /** 相鄰兩站之間沿道路的中繼點；沒有時兩站直接連曲線 */
  routes: Routes;
};

/** 放站被站距規則擋下時的提示 */
export const TOO_CLOSE = `離車站太近：需相距至少 ${MIN_STATION_SPACING_M} 公尺`;

export type Store = { cur: GameState; past: GameState[]; future: GameState[] };

/** 站在軌道中的位置：頭端、尾端，或插入到指定索引（軌道站序，支線含接點站） */
export type Slot = 'head' | 'tail' | number;

export type ServiceDraft = Pick<Service, 'name' | 'branchId' | 'stops'>;

export type Action =
  | { type: 'newLine' }
  | { type: 'newBranch'; lineId: number; fromStationId: number }
  | {
      type: 'place';
      lineId: number;
      track: TrackKey;
      lon: number;
      lat: number;
      name: string;
      at: Slot;
      routes?: Routes;
    }
  | {
      type: 'moveStation';
      id: number;
      lon: number;
      lat: number;
      routes?: Routes;
    }
  | { type: 'renameStation'; id: number; name: string }
  | { type: 'removeStation'; id: number }
  | { type: 'removeLine'; id: number }
  | { type: 'trains'; lineId: number; delta: number }
  | { type: 'offPeak'; lineId: number; delta: number }
  | { type: 'cars'; lineId: number; cars: number }
  | { type: 'addService'; lineId: number; draft: ServiceDraft }
  | {
      type: 'updateService';
      lineId: number;
      serviceId: number;
      draft: ServiceDraft;
    }
  | { type: 'removeService'; lineId: number; serviceId: number }
  | { type: 'share'; lineId: number; serviceId: number; delta: number }
  | { type: 'restore'; state: GameState; pastLen: number }
  | { type: 'load'; state: GameState }
  | { type: 'reset' }
  | { type: 'undo' }
  | { type: 'redo' };

export const EMPTY_STATE: GameState = {
  stations: [],
  lines: [],
  nextStationId: 1,
  nextLineId: 1,
  routes: {}
};

export const initialStore: Store = { cur: EMPTY_STATE, past: [], future: [] };

/** 比例以 10% 為一格，避免浮點誤差累積 */
const STEP = 0.1;
const snap = (v: number) => Math.round(v * 10) / 10;

function makeLine(s: GameState): Line {
  return {
    id: s.nextLineId,
    name: `${s.nextLineId}號線`,
    color: LINE_COLORS[(s.nextLineId - 1) % LINE_COLORS.length],
    cars: DEFAULT_CARS,
    system: systemOfCars(DEFAULT_CARS),
    stationIds: [],
    branches: [],
    services: [{ id: 1, name: '主線', branchId: null, stops: 'all', share: 1 }],
    trains: 4,
    offPeak: 1,
    nextSubId: 2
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

const mapLine = (s: GameState, id: number, f: (l: Line) => Line) => ({
  ...s,
  lines: s.lines.map(l => (l.id === id ? f(l) : l))
});

/** 把軌道站序寫回路線：幹線直接取代，支線去掉開頭的接點站 */
function writeTrack(line: Line, key: TrackKey, ids: number[]): Line {
  if (key === 'trunk') return { ...line, stationIds: ids };
  return {
    ...line,
    branches: line.branches.map(b =>
      b.id === key ? { ...b, stationIds: ids.slice(1) } : b
    )
  };
}

/** 在軌道上放一個站：點到既有站就串接，否則新建；支線不能接在接點站之前 */
function place(s: GameState, a: Extract<Action, { type: 'place' }>): GameState {
  const line = s.lines.find(l => l.id === a.lineId);
  if (!line) return s;
  const byId = new Map(s.stations.map(st => [st.id, st]));
  const target = nearestStation(s.stations, a.lon, a.lat, STATION_SNAP_M);
  if (target && lineStationIds(line).includes(target.id)) return s;

  const ids = [...trackIds(line, a.track)];
  if (a.track !== 'trunk' && !ids.length) return s;
  const min = a.track === 'trunk' ? 0 : 1;
  const index = Math.max(
    min,
    a.at === 'head'
      ? 0
      : a.at === 'tail'
        ? ids.length
        : Math.min(a.at, ids.length)
  );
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
    ...mapLine(s, line.id, l => writeTrack(l, a.track, ids)),
    stations,
    nextStationId,
    routes: { ...s.routes, ...a.routes }
  };
}

/**
 * 整理路線：移除空支線與其區間、停靠站不足的區間；
 * 支線的接點站不在幹線上時一併移除該支線。
 */
function tidy(line: Line): Line {
  const trunk = new Set(line.stationIds);
  const branches = line.branches.filter(
    b => b.stationIds.length > 0 && trunk.has(b.fromStationId)
  );
  const ok = new Set(branches.map(b => b.id));
  const all = new Set(lineStationIds({ ...line, branches }));
  const services = line.services
    .map((sv, i) =>
      i === 0 || sv.stops === 'all'
        ? sv
        : { ...sv, stops: sv.stops.filter(id => all.has(id)) }
    )
    .filter(
      (sv, i) =>
        i === 0 ||
        ((sv.branchId === null || ok.has(sv.branchId)) &&
          (sv.stops === 'all' || sv.stops.length >= 2))
    );
  return { ...line, branches, services };
}

/** 移除沒有任何路線經過的車站 */
function prune(s: GameState): GameState {
  const used = new Set(s.lines.flatMap(lineStationIds));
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
    case 'newBranch':
      // 新支線附帶一個「幹線＋支線」全停的區間，分配剩餘比例中的三成
      return mapLine(s, a.lineId, l => {
        const id = l.nextSubId;
        const used = l.services.slice(1).reduce((x, sv) => x + sv.share, 0);
        return {
          ...l,
          branches: [
            ...l.branches,
            { id, fromStationId: a.fromStationId, stationIds: [] }
          ],
          services: [
            ...l.services,
            {
              id: id + 1,
              name: `支線 ${l.branches.length + 1}`,
              branchId: id,
              stops: 'all',
              share: snap(Math.min(0.3, 1 - used))
            }
          ],
          nextSubId: id + 2
        };
      });
    case 'place':
      return place(s, a);
    case 'moveStation':
      return {
        ...s,
        stations: s.stations.map(st =>
          st.id === a.id ? { ...st, lon: a.lon, lat: a.lat } : st
        ),
        // 站移動後，舊的中繼點不再適用
        routes: {
          ...Object.fromEntries(
            Object.entries(s.routes).filter(
              ([k]) => !k.split('-').includes(String(a.id))
            )
          ),
          ...a.routes
        }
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
          .map(l =>
            tidy({
              ...l,
              stationIds: l.stationIds.filter(id => id !== a.id),
              branches: l.branches.map(b => ({
                ...b,
                stationIds: b.stationIds.filter(id => id !== a.id)
              }))
            })
          )
          .filter(l => l.stationIds.length >= 2)
      });
    case 'removeLine':
      return prune({ ...s, lines: s.lines.filter(l => l.id !== a.id) });
    case 'trains':
      return mapLine(s, a.lineId, l => ({
        ...l,
        trains: Math.min(MAX_TRAINS, Math.max(1, l.trains + a.delta))
      }));
    case 'offPeak':
      return mapLine(s, a.lineId, l => ({
        ...l,
        offPeak: snap(Math.min(1, Math.max(STEP, l.offPeak + a.delta * STEP)))
      }));
    case 'cars':
      return mapLine(s, a.lineId, l => {
        const cars = Math.min(MAX_CARS, Math.max(MIN_CARS, Math.round(a.cars)));
        return { ...l, cars, system: systemOfCars(cars) };
      });
    case 'addService':
      return mapLine(s, a.lineId, l => ({
        ...l,
        services: [...l.services, { ...a.draft, id: l.nextSubId, share: 0 }],
        nextSubId: l.nextSubId + 1
      }));
    case 'updateService':
      return mapLine(s, a.lineId, l =>
        tidy({
          ...l,
          services: l.services.map((sv, i) =>
            i > 0 && sv.id === a.serviceId ? { ...sv, ...a.draft } : sv
          )
        })
      );
    case 'removeService':
      return mapLine(s, a.lineId, l => ({
        ...l,
        services: l.services.filter((sv, i) => i === 0 || sv.id !== a.serviceId)
      }));
    case 'share':
      return mapLine(s, a.lineId, l => {
        const others = l.services
          .slice(1)
          .reduce((x, sv) => x + (sv.id === a.serviceId ? 0 : sv.share), 0);
        return {
          ...l,
          services: l.services.map((sv, i) =>
            i > 0 && sv.id === a.serviceId
              ? {
                  ...sv,
                  share: snap(
                    Math.min(1 - others, Math.max(0, sv.share + a.delta * STEP))
                  )
                }
              : sv
          )
        };
      });
    default:
      return s;
  }
}

/** 目前路網中相鄰車站的鍵（同一對站被多條線共用時只算一次） */
export function adjacentPairs(s: GameState): Map<string, [number, number]> {
  const out = new Map<string, [number, number]>();
  for (const line of s.lines)
    for (const t of lineTracks(line))
      for (let i = 1; i < t.stationIds.length; i++)
        out.set(routeKey(t.stationIds[i - 1], t.stationIds[i]), [
          t.stationIds[i - 1],
          t.stationIds[i]
        ]);
  return out;
}

/** 丟掉已經不相鄰的站對的中繼點 */
function pruneRoutes(s: GameState): GameState {
  const keys = Object.keys(s.routes);
  if (!keys.length) return s;
  const adj = adjacentPairs(s);
  if (keys.every(k => adj.has(k))) return s;
  return {
    ...s,
    routes: Object.fromEntries(
      keys.filter(k => adj.has(k)).map(k => [k, s.routes[k]])
    )
  };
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
  if (a.type === 'load') return { cur: a.state, past: [], future: [] };
  if (a.type === 'reset') return initialStore;
  const cur = pruneRoutes(step(store.cur, a));
  if (cur === store.cur) return store;
  return { cur, past: [...store.past, store.cur], future: [] };
}
