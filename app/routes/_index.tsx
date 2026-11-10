import {
  useCallback,
  useEffect,
  useMemo,
  useReducer,
  useRef,
  useState
} from 'react';
import { ClockBar } from '@/components/Hud';
import { Toolbox } from '@/components/Toolbox';
import { SPEEDS } from '@/game/systems';
import { GameMap, type HeatMode } from '@/components/GameMap';
import { trackIds, type TrackKey } from '@/game/network';
import {
  initialStore,
  reducer,
  TOO_CLOSE,
  type Action,
  type GameState,
  type Slot
} from '@/game/state';
import { buildNetwork } from '@/game/path';
import { fromXY } from '@/game/geo';
import {
  NO_CONSTRAINTS,
  SiteChecker,
  type Blocked,
  type Constraints
} from '@/game/constraints';
import {
  BROWSE,
  NONE,
  defaultStationName,
  districtAt,
  type Mode,
  type Selection
} from '@/game/ui';
import { useSim } from '@/game/useSim';
import { withDemandPoints } from '@/game/demand';
import { computeEconomy } from '@/game/economy';
import type {
  DemandPoint,
  District,
  GameData,
  Labels,
  Zone
} from '@/game/types';

async function loadData(): Promise<GameData> {
  const [zr, demand, labels, meta, dr] = await Promise.all([
    fetch('/data/taipei/zones.json').then(r => r.json()),
    fetch('/data/taipei/demand.json').then(
      r => r.json() as Promise<DemandPoint[]>
    ),
    fetch('/data/taipei/labels.json').then(r => r.json() as Promise<Labels>),
    fetch('/data/taipei/meta.json').then(r => r.json()),
    fetch('/data/taipei/districts.json').then(r => r.json())
  ]);
  const zones: Zone[] = zr.rows.map(
    (r: [string, string, number, number, number, number]) => ({
      name: r[0],
      district: r[1],
      lon: r[2],
      lat: r[3],
      pop: r[4],
      jobs: r[5]
    })
  );
  const districts: District[] = dr.rows.map(
    (r: [string, string, number, [number, number][][][]]) => {
      const pts = r[3].flatMap(p => p[0]);
      const xs = pts.map(q => q[0]);
      const ys = pts.map(q => q[1]);
      return {
        county: r[0],
        name: r[1],
        areaKm2: r[2],
        polygons: r[3],
        bbox: [
          Math.min(...xs),
          Math.min(...ys),
          Math.max(...xs),
          Math.max(...ys)
        ],
        pop: 0,
        jobs: 0
      };
    }
  );
  for (const z of zones) {
    const i = districtAt(districts, z.lon, z.lat);
    if (i >= 0) {
      districts[i].pop += z.pop;
      districts[i].jobs += z.jobs;
    }
  }
  return {
    districts,
    zones,
    demand,
    labels,
    bbox: meta.bbox,
    center: meta.center,
    attribution: meta.attribution
  };
}

function readConstraints(): Constraints {
  try {
    const raw = localStorage.getItem('opencity.constraints');
    return raw ? { ...NO_CONSTRAINTS, ...JSON.parse(raw) } : NO_CONSTRAINTS;
  } catch {
    return NO_CONSTRAINTS;
  }
}

function siteMessage(c: Constraints) {
  const names = [
    c.road && '主要道路',
    c.park && '公園',
    c.open && '山坡空地'
  ].filter(Boolean);
  return names.length ? `不可設站：需在${names.join('、')}上` : '不可設站';
}

function readLandmarks() {
  try {
    return localStorage.getItem('opencity.landmarks') !== '0';
  } catch {
    return true;
  }
}

function readTiltDefault() {
  try {
    return localStorage.getItem('opencity.tilt') === '1';
  } catch {
    return false;
  }
}

export default function Index() {
  const [data, setData] = useState<GameData | null>(null);
  const [store, dispatch] = useReducer(reducer, initialStore);
  const [minutes, setMinutes] = useState(6 * 60);
  const [playing, setPlaying] = useState(true);
  const [speed, setSpeed] = useState(0);
  const [heat, setHeat] = useState<HeatMode>('pop');
  const [tiltDefault, setTiltDefault] = useState(readTiltDefault);
  const [tilt, setTilt] = useState(tiltDefault);
  const [landmarks, setLandmarks] = useState(readLandmarks);
  const [mode, setMode] = useState<Mode>(BROWSE);
  const [selection, setSelection] = useState<Selection>(NONE);
  const [inset, setInset] = useState(220);
  const [constraints, setConstraints] = useState(readConstraints);
  const [blocked, setBlocked] = useState<Blocked | null>(null);
  const blockTimer = useRef(0);
  const checker = useMemo(() => new SiteChecker(), []);
  /** 進入編輯時的快照；放棄時還原到這裡 */
  const [session, setSession] = useState<{
    snapshot: GameState;
    baseline: number;
    back: Selection;
  } | null>(null);
  const clock = useRef({ t: 6 * 60 });
  const zones = useMemo(
    () => (data ? withDemandPoints(data.zones, data.demand) : null),
    [data]
  );
  const { cur } = store;
  const { result } = useSim(zones, cur.stations, cur.lines);

  useEffect(() => {
    loadData().then(setData);
  }, []);

  // 時鐘每幀推進（列車動畫要平滑）；畫面上的數字與載客率另以 250 ms 節流更新
  useEffect(() => {
    let raf = 0;
    let last = performance.now();
    const tick = (now: number) => {
      const dt = (now - last) / 1000;
      last = now;
      if (playing) {
        clock.current.t = (clock.current.t + SPEEDS[speed].perSec * dt) % 1440;
      }
      raf = requestAnimationFrame(tick);
    };
    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [playing, speed]);

  useEffect(() => {
    const id = setInterval(() => setMinutes(clock.current.t), 250);
    return () => clearInterval(id);
  }, []);

  const hour = (Math.round(minutes / 5) * 5) / 60;
  const economy = useMemo(
    () => (result ? computeEconomy(cur.stations, cur.lines, result) : null),
    [cur.stations, cur.lines, result]
  );

  const begin = (next: Mode, back: Selection) => {
    setSession({ snapshot: cur, baseline: store.past.length, back });
    setSelection(NONE);
    setMode(next);
  };
  const startNewLine = () => {
    const lineId = cur.nextLineId;
    begin({ kind: 'newLine', lineId }, NONE);
    dispatch({ type: 'newLine' });
  };
  const startAdd = (
    lineId: number,
    track: TrackKey,
    end: 'auto' | 'head' | 'tail'
  ) =>
    begin(
      { kind: 'addStation', lineId, track, end },
      { kind: 'line', id: lineId }
    );
  const startBranch = (lineId: number, stationId: number) => {
    const line = cur.lines.find(l => l.id === lineId);
    if (!line) return;
    begin(
      { kind: 'addStation', lineId, track: line.nextSubId, end: 'tail' },
      { kind: 'line', id: lineId }
    );
    dispatch({ type: 'newBranch', lineId, fromStationId: stationId });
  };
  const startMove = (stationId: number) =>
    begin(
      { kind: 'moveStation', stationId },
      { kind: 'station', id: stationId }
    );
  const finish = (keep: boolean) => {
    const s = session;
    setSession(null);
    if (!s) return setMode(BROWSE);
    if (!keep)
      dispatch({ type: 'restore', state: s.snapshot, pastLen: s.baseline });
    // 新路線不足 2 站、新支線沒有任何車站時，視同放棄
    const line =
      mode.kind === 'newLine' || mode.kind === 'addStation'
        ? cur.lines.find(l => l.id === mode.lineId)
        : undefined;
    const empty =
      (mode.kind === 'newLine' && (line?.stationIds.length ?? 0) < 2) ||
      (mode.kind === 'addStation' &&
        mode.track !== 'trunk' &&
        (line ? trackIds(line, mode.track).length : 0) < 2);
    const saved = mode.kind === 'newLine' && keep && !empty;
    if (keep && empty)
      dispatch({ type: 'restore', state: s.snapshot, pastLen: s.baseline });
    setMode(BROWSE);
    setSelection(saved && line ? { kind: 'line', id: line.id } : s.back);
  };
  /** 套用 next 後違反建設限制的位置；全部通過則回傳 null */
  const violation = async (next: GameState): Promise<Blocked | null> => {
    if (!constraints.enabled) return null;
    const before = new Map(cur.stations.map(s => [s.id, s]));
    const changed = next.stations.filter(s => {
      const o = before.get(s.id);
      return !o || o.lon !== s.lon || o.lat !== s.lat;
    });
    for (const s of changed)
      if (!(await checker.station(s.lon, s.lat, constraints)))
        return { at: [s.lon, s.lat], message: siteMessage(constraints) };
    const ids = new Set(changed.map(s => s.id));
    for (const nl of buildNetwork(next.stations, next.lines)) {
      const { stationIds } = nl.line;
      const { stationIdx, pts } = nl.sp;
      for (let k = 0; k < stationIds.length; k++) {
        if (!ids.has(stationIds[k])) continue;
        // 加入或移動一站，會改變前後各兩段的曲線
        const seg = pts.slice(
          stationIdx[Math.max(0, k - 2)],
          stationIdx[Math.min(stationIds.length - 1, k + 2)] + 1
        );
        if (await checker.crossesBuilding(seg)) {
          const s = next.stations.find(x => x.id === stationIds[k])!;
          return {
            at: [s.lon, s.lat],
            path: seg.map(fromXY),
            message: '軌道不得穿越建築'
          };
        }
      }
    }
    return null;
  };
  const flash = (b: Blocked) => {
    setBlocked(b);
    window.clearTimeout(blockTimer.current);
    blockTimer.current = window.setTimeout(() => setBlocked(null), 2500);
  };
  const submit = async (action: Action) => {
    const bad = await violation(reducer(store, action).cur);
    if (bad) flash(bad);
    else dispatch(action);
  };
  const placeAction = (
    lon: number,
    lat: number,
    track: TrackKey,
    at: Slot
  ): Action | null =>
    mode.kind === 'newLine' || mode.kind === 'addStation'
      ? {
          type: 'place',
          lineId: mode.lineId,
          track,
          lon,
          lat,
          at,
          name: data ? defaultStationName(data, cur.stations, lon, lat) : '新站'
        }
      : null;
  const place = (lon: number, lat: number, track: TrackKey, at: Slot) => {
    const action = placeAction(lon, lat, track, at);
    if (!action) return;
    // 站距規則在 reducer 內，被擋下時狀態不變
    if (reducer(store, action) === store)
      return flash({ at: [lon, lat], message: TOO_CLOSE });
    void submit(action);
  };
  /** 游標預覽用：這個位置能不能放站 */
  const canPlace = async (
    lon: number,
    lat: number,
    slot: { track: TrackKey; at: Slot } | null
  ) => {
    const action = slot && placeAction(lon, lat, slot.track, slot.at);
    if (action && reducer(store, action) === store) return false;
    return checker.station(lon, lat, constraints);
  };
  const onHeight = useCallback((h: number) => setInset(h), []);
  const editing = mode.kind !== 'browse';

  return (
    <div className="fixed inset-0 overflow-hidden bg-slate-100 font-sans">
      {data && (
        <GameMap
          data={data}
          stations={cur.stations}
          lines={cur.lines}
          result={result}
          hour={hour}
          heat={heat}
          mode={mode}
          selection={selection}
          inset={inset}
          tilt={tilt}
          landmarks={landmarks}
          clock={clock}
          onPickStation={id => setSelection({ kind: 'station', id })}
          onPickLine={id => setSelection({ kind: 'line', id })}
          onPickNone={(lon, lat) => {
            const i = districtAt(data.districts, lon, lat);
            setSelection(i >= 0 ? { kind: 'district', id: i } : NONE);
          }}
          onPlace={place}
          onMove={(lon, lat) =>
            mode.kind === 'moveStation' &&
            void submit({
              type: 'moveStation',
              id: mode.stationId,
              lon,
              lat
            })
          }
          canPlace={canPlace}
          blocked={blocked}
        />
      )}
      <ClockBar
        minutes={minutes}
        playing={playing}
        speed={speed}
        heat={heat}
        editing={editing}
        tilt={tilt}
        onTilt={() => setTilt(t => !t)}
        onPlay={() => setPlaying(p => !p)}
        onSpeed={() => setSpeed(s => (s + 1) % SPEEDS.length)}
        onHeat={setHeat}
      />
      <Toolbox
        stations={cur.stations}
        lines={cur.lines}
        result={result}
        economy={economy}
        hour={hour}
        mode={mode}
        districts={data?.districts ?? []}
        selection={selection}
        canUndo={store.past.length > (session?.baseline ?? 0)}
        canRedo={store.future.length > 0}
        tiltDefault={tiltDefault}
        landmarks={landmarks}
        constraints={constraints}
        onConstraints={v => {
          setConstraints(v);
          try {
            localStorage.setItem('opencity.constraints', JSON.stringify(v));
          } catch {
            /* 無法存取儲存空間時，僅此次有效 */
          }
        }}
        onLandmarks={v => {
          setLandmarks(v);
          try {
            localStorage.setItem('opencity.landmarks', v ? '1' : '0');
          } catch {
            /* 無法存取儲存空間時，僅此次有效 */
          }
        }}
        dispatch={dispatch}
        onSelect={setSelection}
        onNewLine={startNewLine}
        onAddStation={startAdd}
        onAddBranch={startBranch}
        onMoveStation={startMove}
        onRemoveLine={id => {
          dispatch({ type: 'removeLine', id });
          setSelection(NONE);
        }}
        onRemoveStation={id => {
          dispatch({ type: 'removeStation', id });
          setSelection(NONE);
        }}
        onSave={() => finish(true)}
        onCancel={() => finish(false)}
        onTiltDefault={v => {
          setTiltDefault(v);
          try {
            localStorage.setItem('opencity.tilt', v ? '1' : '0');
          } catch {
            /* 無法存取儲存空間時，僅此次有效 */
          }
        }}
        onHeight={onHeight}
      />
    </div>
  );
}
