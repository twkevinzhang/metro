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
import { DEFAULT_SPEED, SPEEDS } from '@/game/systems';
import { GameMap } from '@/components/GameMap';
import { trackIds, type TrackKey } from '@/game/network';
import {
  adjacentPairs,
  initialStore,
  reducer,
  TOO_CLOSE,
  type Action,
  type GameState,
  type Slot
} from '@/game/state';
import { toXY } from '@/game/geo';
import { mapView } from '@/game/mapView';
import { useNavigate, useParams, useSearchParams } from 'react-router';
import { Landing, NotFound } from '@/components/Landing';
import {
  addSlot,
  blankSave,
  overwriteSlot,
  purgeIncompatible,
  readSlot,
  readSlots,
  type SaveData,
  type Summary
} from '@/game/save';
import { Router } from '@/game/router';
import type { Routes } from '@/game/path';
import {
  DEFAULT_CONSTRAINTS,
  SiteChecker,
  type Blocked,
  type Constraints
} from '@/game/constraints';
import {
  BROWSE,
  NONE,
  defaultStationName,
  districtAt,
  formatPanel,
  parsePanel,
  type Mode,
  type Selection
} from '@/game/ui';
import { useSim } from '@/game/useSim';
import { initAudio, play, setMusic, setSfx } from '@/lib/audio';
import { withDemandPoints } from '@/game/demand';
import { computeEconomy, ratio } from '@/game/economy';
import { computeStats } from '@/game/stats';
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
    return raw
      ? { ...DEFAULT_CONSTRAINTS, ...JSON.parse(raw) }
      : DEFAULT_CONSTRAINTS;
  } catch {
    return DEFAULT_CONSTRAINTS;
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

function readFlag(key: string) {
  try {
    return localStorage.getItem(key) !== '0';
  } catch {
    return true;
  }
}

function saveFlag(key: string, v: boolean) {
  try {
    localStorage.setItem(key, v ? '1' : '0');
  } catch {
    /* 無法存取儲存空間時，僅此次有效 */
  }
}

function readTrees() {
  try {
    return localStorage.getItem('opencity.trees') !== '0';
  } catch {
    return true;
  }
}

export default function Game() {
  useState(purgeIncompatible);
  const { id } = useParams();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const [data, setData] = useState<GameData | null>(null);
  const [store, dispatch] = useReducer(reducer, initialStore);
  const [minutes, setMinutes] = useState(6 * 60);
  /** 目前已載入遊戲的存檔編號；網址在 / 或編號找不到時為 null，時鐘不走、地圖不可操作 */
  const [loaded, setLoaded] = useState<string | null>(null);
  const [missing, setMissing] = useState(false);
  const ready = !!id && loaded === id;
  const [playing, setPlaying] = useState(false);
  /** 自動存檔寫入的存檔編號；載入完成前為 null */
  const saveId = useRef<string | null>(null);
  const summaryRef = useRef<Summary | null>(null);
  const [speed, setSpeed] = useState(DEFAULT_SPEED);
  const [tilt, setTilt] = useState(false);
  const [landmarks, setLandmarks] = useState(readLandmarks);
  const [trees, setTrees] = useState(readTrees);
  const [music, setMusicOn] = useState(() => readFlag('opencity.music'));
  const [sfx, setSfxOn] = useState(() => readFlag('opencity.sfx'));
  const [mode, setMode] = useState<Mode>(BROWSE);
  const panel = useMemo(() => parsePanel(params.get('panel')), [params]);
  const [inset, setInset] = useState(220);
  const [constraints, setConstraints] = useState(readConstraints);
  const [blocked, setBlocked] = useState<Blocked | null>(null);
  const blockTimer = useRef(0);
  const checker = useMemo(() => new SiteChecker(), []);
  // 開發模式的 StrictMode 會先執行一次 cleanup，所以 Worker 在用到時才建立
  const routerRef = useRef<Router | null>(null);
  const router = () => (routerRef.current ??= new Router());
  useEffect(
    () => () => {
      routerRef.current?.dispose();
      routerRef.current = null;
    },
    []
  );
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

  /** 網址上的選取若指向已不存在的路線、車站或區域，視為沒有選取 */
  const selection = useMemo<Selection>(() => {
    const s = panel.selection;
    const ok =
      s.kind === 'line'
        ? cur.lines.some(l => l.id === s.id)
        : s.kind === 'station'
          ? cur.stations.some(t => t.id === s.id)
          : s.kind === 'district'
            ? !data || s.id < data.districts.length
            : true;
    return ok && ready ? s : NONE;
  }, [panel, cur, data, ready]);
  const writePanel = (sel: Selection, tab: string | null) =>
    setParams(
      prev => {
        const next = new URLSearchParams(prev);
        const v = formatPanel(sel, tab);
        if (v) next.set('panel', v);
        else next.delete('panel');
        return next;
      },
      { replace: true }
    );
  const setSelection = (s: Selection) => writePanel(s, null);
  const panelTab = selection === panel.selection ? panel.tab : null;
  // 清掉指向不存在物件的 ?panel=
  useEffect(() => {
    if (ready && mode.kind === 'browse' && selection !== panel.selection)
      writePanel(NONE, null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ready, selection, panel, mode]);

  const snapshot = (): SaveData => ({
    game: session?.snapshot ?? cur,
    minutes: clock.current.t,
    speed,
    constraints,
    landmarks,
    trees,
    camera: mapView.camera(),
    summary: summaryRef.current
  });
  const snapRef = useRef(snapshot);
  useEffect(() => {
    snapRef.current = snapshot;
  });
  // 放在 snapRef 更新之後：確保寫入存檔的一定是已載入的內容
  useEffect(() => {
    saveId.current = loaded;
  }, [loaded]);

  // 自動存檔：編輯中只存進入編輯前的狀態；時間與鏡頭持續在變，另以定時與離開頁面補存
  useEffect(() => {
    const t = setTimeout(
      () => saveId.current && overwriteSlot(saveId.current, snapRef.current()),
      400
    );
    return () => clearTimeout(t);
  }, [cur, session, constraints, landmarks, trees, speed, loaded]);
  useEffect(() => {
    const save = () =>
      saveId.current && overwriteSlot(saveId.current, snapRef.current());
    const id = setInterval(save, 10_000);
    const onHide = () => document.visibilityState === 'hidden' && save();
    document.addEventListener('visibilitychange', onHide);
    window.addEventListener('pagehide', save);
    return () => {
      clearInterval(id);
      document.removeEventListener('visibilitychange', onHide);
      window.removeEventListener('pagehide', save);
    };
  }, []);

  const changeConstraints = (v: Constraints) => {
    setConstraints(v);
    try {
      localStorage.setItem('opencity.constraints', JSON.stringify(v));
    } catch {
      /* 無法存取儲存空間時，僅此次有效 */
    }
  };
  const changeLandmarks = (v: boolean) => {
    setLandmarks(v);
    saveFlag('opencity.landmarks', v);
  };
  const changeTrees = (v: boolean) => {
    setTrees(v);
    saveFlag('opencity.trees', v);
  };
  /** 讀取存檔：換掉整個遊戲狀態，編輯中的內容與復原歷史一併丟棄 */
  const applySave = (d: SaveData) => {
    dispatch({ type: 'load', state: d.game });
    clock.current.t = d.minutes;
    setMinutes(d.minutes);
    setSpeed(d.speed);
    changeConstraints(d.constraints);
    changeLandmarks(d.landmarks);
    changeTrees(d.trees);
    if (d.camera) mapView.restore(d.camera);
  };
  /** 網址決定畫面：/ 是存檔清單，/save/:id 載入該存檔 */
  /* eslint-disable react-hooks/set-state-in-effect */
  useEffect(() => {
    if (saveId.current) overwriteSlot(saveId.current, snapRef.current());
    setSession(null);
    setMode(BROWSE);
    const slot = id ? readSlot(id) : null;
    setMissing(!!id && !slot);
    if (!slot) {
      setLoaded(null);
      setPlaying(false);
      mapView.intro(true);
      return;
    }
    applySave(slot.data);
    summaryRef.current = slot.data.summary;
    setLoaded(id!);
    setPlaying(true);
    mapView.intro(false);
    // 只在網址的存檔編號變動時同步；applySave 只用到 state 的 setter
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [id]);
  /* eslint-enable react-hooks/set-state-in-effect */

  useEffect(() => initAudio(), []);
  useEffect(() => setMusic(music), [music]);
  useEffect(() => setSfx(sfx), [sfx]);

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

  // 存檔卡片上的數字：編輯中路網未定案，沿用編輯前的結果
  useEffect(() => {
    if (!result || session) return;
    if (result.transitTrips <= 0) {
      summaryRef.current = { riders: 0, share: 0, ratio: null, quality: null };
      return;
    }
    const st = computeStats(cur.stations, cur.lines, result, 'all');
    summaryRef.current = {
      riders: st.riders,
      share: result.transitTrips / result.totalTrips,
      ratio: economy ? ratio(economy.total) : null,
      quality: st.quality.score
    };
  }, [cur, result, economy, session]);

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
  const flash = (b: Blocked) => {
    setBlocked(b);
    window.clearTimeout(blockTimer.current);
    blockTimer.current = window.setTimeout(() => setBlocked(null), 2500);
  };
  /**
   * 放站或移動站：開啟建設限制時，先確認站點合規並吸附到道路中心線，
   * 再沿道路為新出現的相鄰站對規劃軌道；任何一段找不到路就整個擋下。
   */
  const submit = async (action: Extract<Action, { lon: number }>) => {
    const commit = (a: Action) => {
      play('place');
      dispatch(a);
    };
    if (!constraints.enabled) return commit(action);
    const site = await checker.site(action.lon, action.lat, constraints);
    if (!site.ok)
      return flash({
        at: [action.lon, action.lat],
        message: siteMessage(constraints)
      });
    const snapped = { ...action, lon: site.at[0], lat: site.at[1] };
    const next = reducer(store, snapped).cur;
    const before = adjacentPairs(cur);
    const moved = snapped.type === 'moveStation' ? String(snapped.id) : null;
    const need = [...adjacentPairs(next)].filter(
      ([k]) => !before.has(k) || (moved && k.split('-').includes(moved))
    );
    const smap = new Map(next.stations.map(s => [s.id, s]));
    const found = await Promise.all(
      need.map(async ([k, [a, b]]) => {
        const sa = smap.get(Math.min(a, b))!;
        const sb = smap.get(Math.max(a, b))!;
        return [
          k,
          await router().route(toXY(sa.lon, sa.lat), toXY(sb.lon, sb.lat), {
            park: constraints.park,
            open: constraints.open
          })
        ] as const;
      })
    );
    if (found.some(([, pts]) => !pts))
      return flash({ at: site.at, message: '找不到可行路線' });
    commit({
      ...snapped,
      routes: Object.fromEntries(found) as Routes
    });
  };
  const placeAction = (
    lon: number,
    lat: number,
    track: TrackKey,
    at: Slot
  ): Extract<Action, { type: 'place' }> | null =>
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
    return (await checker.site(lon, lat, constraints)).ok;
  };
  /** 游標吸附到道路中心線（建設限制開啟時）；範圍內沒有可設站的路則回傳 null */
  const snap = (lon: number, lat: number, range: number) =>
    checker.snap(lon, lat, constraints, range);
  /** 換到另一個存檔：先把目前的進度寫回去 */
  const open = (to: string) => {
    if (saveId.current) overwriteSlot(saveId.current, snapRef.current());
    navigate(`/save/${to}`);
  };
  /** 開新遊戲：立刻建立存檔並進入；已滿或空間不足時回傳 false */
  const create = () => {
    const sid = addSlot(
      `存檔 ${readSlots().length + 1}`,
      blankSave(constraints, landmarks, trees)
    );
    if (sid) navigate(`/save/${sid}`);
    return !!sid;
  };
  const onHeight = useCallback((h: number) => setInset(h), []);

  return (
    <div className="fixed inset-0 overflow-hidden bg-slate-100 font-sans">
      {data && (
        <div className={ready ? undefined : 'pointer-events-none'}>
          <GameMap
            data={data}
            stations={cur.stations}
            lines={cur.lines}
            routes={cur.routes}
            result={result}
            hour={hour}
            mode={mode}
            selection={selection}
            inset={inset}
            tilt={tilt}
            onTilt={setTilt}
            landmarks={landmarks}
            trees={trees}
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
            snap={snap}
            buildable={
              constraints.enabled
                ? {
                    road: constraints.road,
                    park: constraints.park,
                    open: constraints.open
                  }
                : null
            }
            blocked={blocked}
          />
        </div>
      )}
      {!id && <Landing onOpen={open} onNew={create} />}
      {id && missing && <NotFound onHome={() => navigate('/')} />}
      {ready && (
        <>
          <ClockBar
            minutes={minutes}
            playing={playing}
            speed={speed}
            onPlay={() => setPlaying(p => !p)}
            onSpeed={() => setSpeed(s => (s + 1) % SPEEDS.length)}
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
            landmarks={landmarks}
            trees={trees}
            music={music}
            sfx={sfx}
            onMusic={v => {
              setMusicOn(v);
              saveFlag('opencity.music', v);
            }}
            onSfx={v => {
              setSfxOn(v);
              saveFlag('opencity.sfx', v);
            }}
            constraints={constraints}
            onConstraints={changeConstraints}
            onLandmarks={changeLandmarks}
            onTrees={changeTrees}
            snapshot={() => snapRef.current()}
            dispatch={dispatch}
            onSelect={setSelection}
            tab={panelTab}
            onTab={t => writePanel(selection, t)}
            saveId={id!}
            onOpen={open}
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
            onSave={() => {
              play('done');
              finish(true);
            }}
            onCancel={() => finish(false)}
            onHeight={onHeight}
          />
        </>
      )}
    </div>
  );
}
