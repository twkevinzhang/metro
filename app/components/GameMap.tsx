import type { Feature, FeatureCollection } from 'geojson';
import { useEffect, useRef } from 'react';
import type {
  DataDrivenPropertyValueSpecification,
  ExpressionSpecification,
  GeoJSONSource,
  Map as MlMap,
  Popup
} from 'maplibre-gl';
import 'maplibre-gl/dist/maplibre-gl.css';
import { addDomLabels, clusterDemand } from './domLabels';
import { distM, fromXY, toXY } from '@/game/geo';
import type { Slot } from '@/game/state';
import { lineStationIds, trackIds, type TrackKey } from '@/game/network';
import type { Mode, Selection } from '@/game/ui';
import {
  buildNetwork,
  stationFrames,
  type NetLine,
  type Routes
} from '@/game/path';
import { PassengerSim, type RouteInput } from '@/game/passengers';
import { withDemandPoints } from '@/game/demand';
import {
  loadStrips,
  PLATFORM_TOP,
  platforms2d,
  staticStructures
} from '@/game/structures';
import { DotsLayer } from '@/game/dotsLayer';
import type { Blocked } from '@/game/constraints';
import { ROAD_USABLE_FILTER } from '@/game/roadRules';
import { ACCESS_RADIUS_M, platformLen } from '@/game/systems';
import { mapView, type IntroTarget } from '@/game/mapView';
import { offsetLine, trackOffsetFn } from '@/game/tracks';
import { loadShade, segmentLoadPct } from '@/game/load';
import {
  buildPaths,
  trainFeatures,
  trainFeatures2d,
  type LinePath
} from '@/game/trains';
import type {
  GameData,
  Line,
  SegmentLoad,
  SimResult,
  Station
} from '@/game/types';

/** 開場動畫的終點：台北車站 */
const INTRO_TARGET: [number, number] = [121.517, 25.0478];
const INTRO_ZOOM = 13.6;
/** 以存檔視角為目標時的縮放範圍：太遠看不出 3D，太近看不到周圍 */
const INTRO_ZOOM_MIN = 13;
const INTRO_ZOOM_MAX = 15.5;
const INTRO_RETARGET_MS = 2200;
/** 從開場進入遊戲、轉成 2D 的緩動時間 */
const SETTLE_MS = 2000;
const INTRO_MS = 3200;
/** 終點往西偏的經度，使車站落在卡片欄右側 */
const INTRO_SHIFT_DEG = 0.006;
const INTRO_PITCH = 60;
const INTRO_BEARING = -35;
/** 到站後的環繞速度（度／秒） */
const INTRO_ORBIT_DEG_S = 4;

type Props = {
  data: GameData;
  stations: Station[];
  lines: Line[];
  routes: Routes;
  result: SimResult | null;
  hour: number;
  mode: Mode;
  selection: Selection;
  /** 底部面板遮住的高度（像素），選取時用來把目標推到面板上方 */
  inset: number;
  tilt: boolean;
  landmarks: boolean;
  trees: boolean;
  clock: { current: { t: number } };
  onPickStation: (id: number) => void;
  onPickLine: (id: number) => void;
  onPickNone: (lon: number, lat: number) => void;
  onPlace: (lon: number, lat: number, track: TrackKey, at: Slot) => void;
  onMove: (lon: number, lat: number) => void;
  /** 傾斜超過門檻進入 3D、回到平面離開 3D 時回報；傾斜完全由使用者的手勢決定 */
  onTilt: (tilt: boolean) => void;
  /** 游標位置能否放站（站距與建設限制）；用於預覽點的顏色 */
  canPlace: (
    lon: number,
    lat: number,
    slot: { track: TrackKey; at: Slot } | null
  ) => Promise<boolean>;
  /** 游標吸附：range 公尺內最近的可設站中線點；不吸附時回傳 null */
  snap: (
    lon: number,
    lat: number,
    range: number
  ) => Promise<[number, number] | null>;
  /** 建設限制開啟時，勾選的可設站地點；設站模式下畫在地圖上，未開啟為 null */
  buildable: { road: boolean; park: boolean; open: boolean } | null;
  /** 剛被建設限制擋下的位置，短暫以紅色標示 */
  blocked: Blocked | null;
};

/** 傾斜角（度）超過 TILT_ON 進入 3D，低於 TILT_OFF 回到 2D */
const TILT_ON = 6;
const TILT_OFF = 3;

/** 行道樹圖磚（scripts/build_trees.py、tile_features.mjs）只涵蓋臺北市，z15 起顯示 */
const TREE_MIN_ZOOM = 15;
const TREE_BOUNDS: [number, number, number, number] = [
  121.45, 24.96, 121.67, 25.21
];

/** 設站時游標吸附到道路中心線的範圍（像素） */
const SNAP_PX = 24;
/** 觸控點選的容許半徑（像素） */
const PICK_PX = 18;
const PICK_LINE_PX = 14;

/** 乘客的點中心離地高度（公尺） */
const PERSON_HEIGHT = 0.9;

// 工作場所（估計就業人數 ≥ 20）：淺米色到橘到深紅；住宅：估計居住人數（人／棟）→ 淡灰到深灰；
// 商業建築不另上色，商業區由商圈圖層呈現
const BUILDING_COLOR: ExpressionSpecification = [
  'case',
  ['>=', ['coalesce', ['get', 'j'], 0], 20],
  [
    'interpolate',
    ['linear'],
    ['get', 'j'],
    0,
    '#e6e1d6',
    20,
    '#f1deb0',
    100,
    '#f0c066',
    400,
    '#e58a3a',
    1000,
    '#c24a14',
    2500,
    '#7a1f0a'
  ],
  [
    'interpolate',
    ['linear'],
    ['coalesce', ['get', 'p'], 0],
    0,
    '#e0ddd5',
    30,
    '#cbc9c4',
    300,
    '#9d9c9a',
    800,
    '#6e6e70'
  ]
];

const EMPTY = {
  type: 'FeatureCollection',
  features: []
} as FeatureCollection;

/** 隨縮放內插的線寬（縮放 9、13、17 的像素寬） */
const width = (
  a: number,
  b: number,
  c: number
): DataDrivenPropertyValueSpecification<number> => [
  'interpolate',
  ['linear'],
  ['zoom'],
  9,
  a,
  13,
  b,
  17,
  c
];

/** 2D 軌道各圖層與其基準透明度；傾斜放大後整組淡出 */
const LINE_LAYERS: [string, number][] = [
  ['line-outline', 1],
  ['line-white', 1],
  ['line-casing', 1],
  ['line-ties', 0.55],
  ['line-load', 1]
];

function circle(lon: number, lat: number, r: number) {
  const pts: [number, number][] = [];
  const kx = distM(lon, lat, lon + 1, lat);
  const ky = distM(lon, lat, lon, lat + 1);
  for (let i = 0; i <= 48; i++) {
    const a = (i / 48) * Math.PI * 2;
    pts.push([lon + (Math.cos(a) * r) / kx, lat + (Math.sin(a) * r) / ky]);
  }
  return pts;
}

export function GameMap({
  data,
  stations,
  lines,
  routes,
  result,
  hour,
  mode,
  selection,
  inset,
  tilt,
  landmarks,
  trees,
  clock,
  onPickStation,
  onPickLine,
  onPickNone,
  onPlace,
  onMove,
  onTilt,
  canPlace,
  snap,
  buildable,
  blocked
}: Props) {
  const el = useRef<HTMLDivElement>(null);
  const map = useRef<MlMap | null>(null);
  const loaded = useRef(false);
  const lastTilt = useRef(false);
  const paths = useRef<LinePath[]>([]);
  const lastNet = useRef<{
    stations: Station[];
    lines: Line[];
    routes: Routes;
    net: NetLine[];
  } | null>(null);
  const removeLabels = useRef<(() => void) | null>(null);
  const passengers = useRef<PassengerSim | null>(null);
  const dotsLayer = useRef<DotsLayer | null>(null);
  const walker = useRef<Worker | null>(null);
  const requested = useRef(new Set<string>());
  const popup = useRef<Popup | null>(null);
  const cb = useRef({
    onPickStation,
    onPickLine,
    onPickNone,
    onPlace,
    onMove,
    onTilt,
    canPlace,
    snap
  });
  const hoverSeq = useRef(0);
  const buildableLoaded = useRef(false);
  const latest = useRef({
    stations,
    lines,
    routes,
    result,
    hour,
    mode,
    selection,
    tilt,
    landmarks,
    trees
  });
  const insetRef = useRef(inset);

  /** 每個像素代表的公尺數（MapLibre 以 512 px 圖磚計） */
  const metersPerPx = (m: MlMap) =>
    (78271.517 * Math.cos((m.getCenter().lat * Math.PI) / 180)) /
    2 ** m.getZoom();

  /** 點到路徑（平面公尺座標）的最近距離與折線索引 */
  const nearestOnPath = (nl: NetLine, lon: number, lat: number) => {
    const [x, y] = toXY(lon, lat);
    const pts = nl.sp.pts;
    let best = { d: Infinity, idx: 0 };
    for (let i = 0; i < pts.length - 1; i++) {
      const [ax, ay] = pts[i];
      const [bx, by] = pts[i + 1];
      const dx = bx - ax;
      const dy = by - ay;
      const len2 = dx * dx + dy * dy;
      const t = len2
        ? Math.max(0, Math.min(1, ((x - ax) * dx + (y - ay) * dy) / len2))
        : 0;
      const d = Math.hypot(x - (ax + dx * t), y - (ay + dy * t));
      if (d < best.d) best = { d, idx: i };
    }
    return best;
  };

  /** 增站時，點擊位置會落在哪條軌道的哪個位置；點在軌道上為插站，否則接到端點 */
  const resolveSlot = (
    m: MlMap,
    lon: number,
    lat: number
  ): { track: TrackKey; at: Slot; anchor: [number, number] | null } | null => {
    const { mode, stations, lines } = latest.current;
    if (mode.kind !== 'newLine' && mode.kind !== 'addStation') return null;
    const line = lines.find(l => l.id === mode.lineId);
    if (!line) return null;
    if (mode.kind === 'addStation') {
      const maxD = PICK_LINE_PX * metersPerPx(m);
      let best: { nl: NetLine; d: number; idx: number } | null = null;
      for (const nl of lastNet.current?.net ?? []) {
        if (nl.line.id !== line.id) continue;
        // 延伸支線時只對該支線插站，避免點到幹線
        if (mode.track !== 'trunk' && nl.track !== mode.track) continue;
        const hit = nearestOnPath(nl, lon, lat);
        if (hit.d <= maxD && (!best || hit.d < best.d)) best = { nl, ...hit };
      }
      if (best) {
        const { sp } = best.nl;
        let k = 0;
        while (k < sp.stationIdx.length - 2 && sp.stationIdx[k + 1] <= best.idx)
          k++;
        return { track: best.nl.track, at: k + 1, anchor: null };
      }
    }
    const track: TrackKey = mode.kind === 'addStation' ? mode.track : 'trunk';
    const ids = trackIds(line, track);
    const byId = new Map(stations.map(s => [s.id, s]));
    const head = track === 'trunk' ? byId.get(ids[0]) : undefined;
    const tail = byId.get(ids[ids.length - 1]);
    if (!tail) return { track, at: 'tail', anchor: null };
    const end =
      mode.kind === 'addStation' && mode.end !== 'auto'
        ? mode.end
        : head &&
            distM(head.lon, head.lat, lon, lat) <
              distM(tail.lon, tail.lat, lon, lat)
          ? 'head'
          : 'tail';
    const st = end === 'head' && head ? head : tail;
    return { track, at: end, anchor: [st.lon, st.lat] };
  };

  /** 向步行路徑 worker 要求新車站附近的街道路徑 */
  const requestRoutes = (stations: Station[], ids: Set<number>) => {
    const fresh = stations.filter(s => {
      if (!ids.has(s.id)) return false;
      const key = `${s.id}:${s.lon.toFixed(5)}:${s.lat.toFixed(5)}`;
      if (requested.current.has(key)) return false;
      requested.current.add(key);
      return true;
    });
    if (fresh.length)
      walker.current?.postMessage({ type: 'routes', stations: fresh });
  };

  const sync = () => {
    const m = map.current;
    if (!m || !loaded.current) return;
    const {
      stations,
      lines,
      routes,
      result,
      hour,
      mode,
      selection,
      tilt,
      landmarks,
      trees
    } = latest.current;
    let cached = lastNet.current;
    if (
      !cached ||
      cached.stations !== stations ||
      cached.lines !== lines ||
      cached.routes !== routes
    ) {
      const net = buildNetwork(stations, lines, routes);
      cached = { stations, lines, routes, net };
      lastNet.current = cached;
      paths.current = buildPaths(stations, lines, routes);
      const frames = stationFrames(net);
      passengers.current?.setNetwork(frames, paths.current);
      requestRoutes(stations, new Set(frames.keys()));
      (m.getSource('structures') as GeoJSONSource).setData({
        type: 'FeatureCollection',
        features: staticStructures(net)
      });
      (m.getSource('platforms') as GeoJSONSource).setData({
        type: 'FeatureCollection',
        features: platforms2d(net)
      });
    }
    const { net } = cached;
    passengers.current?.setBoard(result?.stationBoard);
    const segIndex = new Map<string, SegmentLoad>();
    for (const lr of result?.lines ?? [])
      for (const sg of lr.segments)
        segIndex.set(`${lr.lineId}:${sg.from}>${sg.to}`, sg);
    const segInfo = (nl: NetLine, k: number) => {
      const lr = result?.lines.find(r => r.lineId === nl.line.id);
      const ids = nl.line.stationIds;
      const seg = segIndex.get(`${nl.line.id}:${ids[k]}>${ids[k + 1]}`);
      const pct =
        seg && lr ? segmentLoadPct(seg, lr.offPeak, hour) : { fwd: 0, bwd: 0 };
      const shade = (v: number) => loadShade(nl.line.color, lr ? v : 0);
      return {
        // 去程在路徑右側、回程在左側，各自以該方向的載客率上色
        cf: shade(pct.fwd),
        cb: shade(pct.bwd),
        fwd: Math.round(pct.fwd * 100),
        bwd: Math.round(pct.bwd * 100),
        line: nl.line.name
      };
    };
    const lineFeatures: Feature[] = [];
    for (const nl of net) {
      const off = trackOffsetFn(nl.sp, platformLen(nl.line.cars));
      for (let k = 0; k < nl.sp.stationIdx.length - 1; k++) {
        const { cf, cb, ...info } = segInfo(nl, k);
        for (const [side, loadColor] of [
          [-1, cf],
          [1, cb]
        ] as const) {
          lineFeatures.push({
            type: 'Feature',
            properties: {
              color: nl.line.color,
              lineId: nl.line.id,
              loadColor,
              ...info
            },
            geometry: {
              type: 'LineString',
              coordinates: offsetLine(
                nl.sp,
                nl.sp.stationIdx[k],
                nl.sp.stationIdx[k + 1],
                off,
                side
              ).map(fromXY)
            }
          });
        }
      }
    }
    (m.getSource('lines') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: lineFeatures
    });
    (m.getSource('structures-load') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: loadStrips(net, (nl, k) => {
        const i = segInfo(nl, k);
        return { cf: i.cf, cb: i.cb, fwd: i.fwd, bwd: i.bwd, line: i.line };
      })
    });
    (m.getSource('stations') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: stations.map(s => ({
        type: 'Feature',
        properties: { id: s.id, name: s.name },
        geometry: { type: 'Point', coordinates: [s.lon, s.lat] }
      }))
    });

    // 影響圈只在選取車站或編輯時出現；高亮的路線為選取目標或正在編輯的路線
    const editing = mode.kind !== 'browse';
    const focusStationId =
      mode.kind === 'moveStation'
        ? mode.stationId
        : selection.kind === 'station'
          ? selection.id
          : null;
    const editLine =
      mode.kind === 'newLine' || mode.kind === 'addStation'
        ? lines.find(l => l.id === mode.lineId)
        : undefined;
    const ringStations = editLine
      ? stations.filter(s => lineStationIds(editLine).includes(s.id))
      : stations.filter(s => s.id === focusStationId);
    (m.getSource('catchment') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: ringStations.map(s => ({
        type: 'Feature',
        properties: { color: editLine?.color ?? '#475569' },
        geometry: {
          type: 'Polygon',
          coordinates: [circle(s.lon, s.lat, ACCESS_RADIUS_M)]
        }
      }))
    });
    const focus = stations.find(s => s.id === focusStationId);
    (m.getSource('sel') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: focus
        ? [
            {
              type: 'Feature',
              properties: {},
              geometry: { type: 'Point', coordinates: [focus.lon, focus.lat] }
            }
          ]
        : []
    });
    const area =
      selection.kind === 'district' ? data.districts[selection.id] : undefined;
    (m.getSource('district') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: area
        ? [
            {
              type: 'Feature',
              properties: {},
              geometry: { type: 'MultiPolygon', coordinates: area.polygons }
            }
          ]
        : []
    });
    const hlIds = editLine
      ? [editLine.id]
      : selection.kind === 'line'
        ? [selection.id]
        : focusStationId !== null
          ? lines
              .filter(l => lineStationIds(l).includes(focusStationId))
              .map(l => l.id)
          : [];
    m.setFilter('line-hl', ['in', ['get', 'lineId'], ['literal', hlIds]]);
    m.getCanvas().style.cursor = editing ? 'crosshair' : '';
    if (!editing) (m.getSource('preview') as GeoJSONSource).setData(EMPTY);
    const vis = tilt ? 'visible' : 'none';
    const vis2d = tilt ? 'none' : 'visible';
    for (const id of ['buildings', 'structures', 'structures-load', 'trains']) {
      if (m.getLayer(id)) m.setLayoutProperty(id, 'visibility', vis);
    }
    if (m.getLayer('trees'))
      m.setLayoutProperty(
        'trees',
        'visibility',
        tilt && trees ? 'visible' : 'none'
      );
    for (const id of [
      'platforms',
      'platforms-line',
      'platforms-edge',
      'trains2d',
      'trains2d-line',
      'buildings-flat'
    ]) {
      m.setLayoutProperty(id, 'visibility', vis2d);
    }
    if (lastTilt.current !== tilt) {
      lastTilt.current = tilt;
      // 傾斜且放大後改看高架，隱藏地面上的 2D 路線與站點
      const fade: DataDrivenPropertyValueSpecification<number> = tilt
        ? ['step', ['zoom'], 1, 12, 0]
        : ['step', ['zoom'], 1, 14, 0];
      for (const [id, base] of LINE_LAYERS) {
        m.setPaintProperty(id, 'line-opacity', tilt ? fade : base);
      }
      m.setPaintProperty('stations', 'circle-opacity', fade);
      m.setPaintProperty('stations', 'circle-stroke-opacity', fade);
    }
    // 人口熱點圖只在編輯時出現；一般模式以都市用地底色呈現人口密度
    m.setPaintProperty('land', 'fill-color', editing ? '#ebeae6' : '#eee8da');
    m.setPaintProperty('landcover', 'fill-color', [
      'match',
      ['get', 'c'],
      'forest',
      '#b5d18a',
      'green',
      '#bfdcaa',
      'farm',
      '#e7ebcd',
      editing ? '#ebeae6' : '#e1dcd1'
    ]);
    for (const id of ['poi-dot-1', 'poi-1', 'poi-dot-2', 'poi-2'])
      m.setLayoutProperty(id, 'visibility', landmarks ? 'visible' : 'none');
  };

  // 乘客：步行路徑 worker 與模擬；點由自訂 WebGL 圖層繪製（共用深度緩衝，會被建築遮住）
  useEffect(() => {
    const coarse = window.matchMedia('(pointer: coarse)').matches;
    const sim = new PassengerSim(coarse ? 1500 : 4000);
    passengers.current = sim;
    requested.current = new Set();
    const w = new Worker(
      new URL('../workers/walk.worker.ts', import.meta.url),
      {
        type: 'module'
      }
    );
    walker.current = w;
    w.onmessage = e => {
      if (e.data.type === 'routes') {
        sim.setRoutes(e.data.id, e.data.routes as RouteInput[]);
      } else if (e.data.type === 'error') {
        console.error('walk worker', e.data.message);
      }
    };
    w.postMessage({
      type: 'init',
      zones: withDemandPoints(data.zones, data.demand),
      url: '/data/taipei/walk.bin.gz'
    });

    const lons = new Float64Array(sim.cap);
    const lats = new Float64Array(sim.cap);
    const heights = new Float64Array(sim.cap);
    let raf = 0;
    let last = clock.current.t;
    const tick = () => {
      raf = requestAnimationFrame(tick);
      const m = map.current;
      const layer = dotsLayer.current;
      if (!m || !loaded.current || !layer) return;
      const t = clock.current.t;
      let dt = t - last;
      if (dt < 0) dt += 1440;
      last = t;
      sim.step(dt, t);
      const zoom = m.getZoom();
      let n = 0;
      if (zoom >= 12.5) {
        sim.forEachDot((x, y, level) => {
          const [lon, lat] = fromXY([x, y]);
          lons[n] = lon;
          lats[n] = lat;
          heights[n] = PERSON_HEIGHT + level * PLATFORM_TOP;
          n++;
        });
      }
      layer.size = Math.min(5, Math.max(2, (zoom - 12) * 0.8));
      layer.set(lons, lats, heights, n);
      if (dt > 0) m.triggerRepaint();
    };
    raf = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(raf);
      w.terminate();
      walker.current = null;
      passengers.current = null;
    };
  }, [data, clock]);

  useEffect(() => {
    let disposed = false;
    (async () => {
      const ml = await import('maplibre-gl');
      ml.setWorkerUrl('/vendor/maplibre/maplibre-gl-worker.mjs');
      if (disposed || !el.current) return;
      const m = new ml.Map({
        container: el.current,
        center: data.center,
        zoom: 10,
        maxZoom: 18,
        attributionControl: false,
        localIdeographFontFamily:
          "'PingFang TC','Noto Sans TC','Microsoft JhengHei','Heiti TC',sans-serif",
        style: {
          version: 8,
          glyphs: '/fonts/{fontstack}/{range}.pbf',
          sources: {},
          layers: [
            {
              id: 'bg',
              type: 'background',
              paint: { 'background-color': '#b9d0e0' }
            }
          ]
        }
      });
      map.current = m;
      // 傾斜與旋轉由手勢決定（右鍵或 Ctrl＋拖曳；觸控為兩指）。傾斜超過 TILT_ON 進入 3D，
      // 回到 TILT_OFF 以下離開 3D，兩個門檻避免在邊界來回閃動。
      let is3d = false;
      const onView = () => {
        const pitch = m.getPitch();
        const c = m.getCenter();
        mapView.report({
          center: [c.lng, c.lat],
          zoom: m.getZoom(),
          bearing: m.getBearing(),
          pitch
        });
        mapView.set({ bearing: m.getBearing(), pitch });
        const next = is3d ? pitch > TILT_OFF : pitch > TILT_ON;
        if (next !== is3d) {
          is3d = next;
          cb.current.onTilt(next);
        }
      };
      m.on('move', onView);
      mapView.setReset(() => {
        m.easeTo({ pitch: 0, bearing: 0, duration: 600 });
      });

      const [w, so, e, n] = data.bbox;
      // 以「覆蓋」而非「包含」決定縮放，使畫面內永遠不會出現資料範圍外的空白
      const coverZoom = () => {
        const box = el.current!;
        const merc = (lat: number) =>
          Math.log(Math.tan(Math.PI / 4 + (lat * Math.PI) / 360));
        const zw = Math.log2((box.clientWidth * 360) / (512 * (e - w)));
        const zh = Math.log2(
          (box.clientHeight * 2 * Math.PI) / (512 * (merc(n) - merc(so)))
        );
        return Math.max(zw, zh);
      };
      m.setMaxBounds([
        [w, so],
        [e, n]
      ]);
      m.setMinZoom(coverZoom());
      m.jumpTo({ center: data.center, zoom: Math.max(coverZoom(), 10) });
      m.on('resize', () => m.setMinZoom(coverZoom()));
      // 進入遊戲：滑順過渡到平面（傾斜 0°、正北朝上）。從存檔進入時終點是存檔的位置與縮放
      let settling = false;
      const settle = (center: [number, number], zoom: number) => {
        settling = true;
        m.easeTo({
          center,
          zoom,
          pitch: 0,
          bearing: 0,
          duration: SETTLE_MS,
          easing: t => (t < 0.5 ? 4 * t ** 3 : 1 - (-2 * t + 2) ** 3 / 2)
        });
        // 必須在啟動後才註冊：啟動時被中斷的舊動畫會同步送出 moveend
        m.once('moveend', () => (settling = false));
      };
      mapView.setApply((c, keepView) => {
        if (keepView) settle(c.center, c.zoom);
        else m.jumpTo(c);
      });
      mapView.setIntro(initial => {
        // 版面左側有卡片欄時，目標要落在畫面中間偏右；環繞時偏移跟著方位轉，目標才不會在畫面上晃
        const shift = window.innerWidth >= 768 ? INTRO_SHIFT_DEG : 0;
        const resolve = (t: IntroTarget | null): IntroTarget =>
          t
            ? {
                center: t.center,
                zoom: Math.min(INTRO_ZOOM_MAX, Math.max(INTRO_ZOOM_MIN, t.zoom))
              }
            : { center: INTRO_TARGET, zoom: INTRO_ZOOM };
        let to = resolve(initial);
        const centerFor = (bearing: number): [number, number] => {
          const r = (bearing * Math.PI) / 180;
          const k = Math.cos((to.center[1] * Math.PI) / 180);
          return [
            to.center[0] - shift * Math.cos(r),
            to.center[1] + shift * k * Math.sin(r)
          ];
        };
        let stopped = false;
        let raf = 0;
        let gen = 0;
        const orbit = () => {
          if (stopped) return;
          cancelAnimationFrame(raf);
          let last = performance.now();
          const tick = (now: number) => {
            const b =
              m.getBearing() + (INTRO_ORBIT_DEG_S * (now - last)) / 1000;
            last = now;
            m.jumpTo({ bearing: b, center: centerFor(b) });
            raf = requestAnimationFrame(tick);
          };
          raf = requestAnimationFrame(tick);
        };
        /** 飛到目標；結束後才開始環繞。新的飛行會中斷舊的，舊的結束事件以 gen 排除 */
        const fly = (bearing: number, ms: number, far: boolean) => {
          cancelAnimationFrame(raf);
          const mine = ++gen;
          const opts = {
            center: centerFor(bearing),
            zoom: to.zoom,
            pitch: INTRO_PITCH,
            bearing,
            duration: ms
          };
          if (far) m.flyTo({ ...opts, essential: true });
          else m.easeTo({ ...opts, easing: t => 1 - (1 - t) ** 3 });
          // 必須在啟動後才註冊：啟動時被中斷的舊動畫會同步送出 moveend
          m.once('moveend', () => mine === gen && orbit());
        };
        m.jumpTo({
          center: data.center,
          zoom: coverZoom(),
          bearing: 0,
          pitch: 0
        });
        fly(INTRO_BEARING, INTRO_MS, false);
        return {
          stop() {
            stopped = true;
            cancelAnimationFrame(raf);
            // 新遊戲沒有存檔視角：就地回到平面；從存檔進入時已由 apply 處理
            if (!settling) settle(to.center, m.getZoom());
          },
          retarget(t) {
            to = resolve(t);
            if (!stopped) fly(m.getBearing(), INTRO_RETARGET_MS, true);
          }
        };
      });

      m.addControl(
        new ml.AttributionControl({
          compact: true,
          customAttribution: data.attribution
        }),
        'bottom-right'
      );
      const attrib = el.current.querySelector('.maplibregl-ctrl-attrib');
      attrib?.classList.remove('maplibregl-compact-show');
      attrib?.removeAttribute('open');
      m.on('load', () => {
        const base = '/data/taipei/';
        m.addSource('land', { type: 'geojson', data: base + 'land.json' });
        m.addSource('landcover', {
          type: 'geojson',
          data: base + 'landcover.json'
        });
        m.addSource('water', { type: 'geojson', data: base + 'water.json' });
        m.addSource('roads', { type: 'geojson', data: base + 'roads.json' });
        m.addSource('zones', {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: data.zones.map(z => ({
              type: 'Feature',
              properties: { pop: z.pop, jobs: z.jobs },
              geometry: { type: 'Point', coordinates: [z.lon, z.lat] }
            }))
          }
        });
        m.addSource('demand', {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: clusterDemand(data.demand).map(h => ({
              type: 'Feature',
              properties: {
                kind: h.kinds.has('tra') ? 'tra' : [...h.kinds][0],
                pax: h.pax
              },
              geometry: { type: 'Point', coordinates: [h.lon, h.lat] }
            }))
          }
        });
        m.addSource('places', {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: data.labels.places.map(p => ({
              type: 'Feature',
              properties: { n: p.n, k: p.k, t: p.t ?? 0 },
              geometry: { type: 'Point', coordinates: [p.lon, p.lat] }
            }))
          }
        });
        m.addSource('pois', {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: data.labels.pois.map(p => ({
              type: 'Feature',
              properties: { n: p.n, k: p.k, r: p.r },
              geometry: { type: 'Point', coordinates: [p.lon, p.lat] }
            }))
          }
        });
        m.addSource('catchment', { type: 'geojson', data: EMPTY });
        m.addSource('sel', { type: 'geojson', data: EMPTY });
        m.addSource('district', { type: 'geojson', data: EMPTY });
        m.addSource('preview', { type: 'geojson', data: EMPTY });
        m.addSource('lines', { type: 'geojson', data: EMPTY });
        m.addSource('buildable', { type: 'geojson', data: EMPTY });
        m.addSource('stations', { type: 'geojson', data: EMPTY });
        m.addLayer({
          id: 'land',
          type: 'fill',
          source: 'land',
          paint: { 'fill-color': '#eee8da' }
        });
        // 商圈圖塊獨立成一層；公園畫在商圈之上
        m.addLayer({
          id: 'landcover',
          type: 'fill',
          source: 'landcover',
          filter: ['!', ['in', ['get', 'c'], ['literal', ['busy', 'park']]]],
          paint: {
            'fill-color': [
              'match',
              ['get', 'c'],
              'forest',
              '#b5d18a',
              'green',
              '#bfdcaa',
              'farm',
              '#e7ebcd',
              '#e1dcd1'
            ]
          }
        });
        m.addLayer({
          id: 'landcover-busy',
          type: 'fill',
          source: 'landcover',
          filter: ['==', ['get', 'c'], 'busy'],
          paint: { 'fill-color': '#f4e2b4' }
        });
        m.addLayer({
          id: 'landcover-park',
          type: 'fill',
          source: 'landcover',
          filter: ['==', ['get', 'c'], 'park'],
          paint: { 'fill-color': '#c9e5b3' }
        });
        m.addLayer({
          id: 'water',
          type: 'fill',
          source: 'water',
          paint: { 'fill-color': '#b9d0e0' }
        });
        m.addLayer({
          id: 'roads',
          type: 'line',
          source: 'roads',
          paint: {
            'line-color': [
              'match',
              ['get', 'c'],
              'motorway',
              '#f2c879',
              'trunk',
              '#f2c879',
              '#fbf9f3'
            ],
            'line-width': [
              'interpolate',
              ['linear'],
              ['zoom'],
              9,
              0.4,
              14,
              [
                'match',
                ['get', 'c'],
                'motorway',
                3,
                'trunk',
                3,
                'primary',
                2.4,
                1.4
              ]
            ]
          }
        });
        m.addSource('streets', {
          type: 'vector',
          tiles: [`${location.origin}/tiles/s/{z}/{x}/{y}.pbf`],
          minzoom: 14,
          maxzoom: 14,
          bounds: data.bbox
        });
        const streetWidth = (
          z14: [number, number],
          z18: [number, number]
        ): DataDrivenPropertyValueSpecification<number> => [
          'interpolate',
          ['linear'],
          ['zoom'],
          14,
          ['match', ['get', 'c'], 't', z14[0], z14[1]],
          18,
          ['match', ['get', 'c'], 't', z18[0], z18[1]]
        ];
        m.addLayer({
          id: 'streets-casing',
          type: 'line',
          source: 'streets',
          'source-layer': 's',
          minzoom: 14,
          layout: { 'line-cap': 'round', 'line-join': 'round' },
          paint: {
            'line-color': '#cdc7b9',
            'line-width': streetWidth([2.4, 1.8], [12, 9])
          }
        });
        m.addLayer({
          id: 'streets',
          type: 'line',
          source: 'streets',
          'source-layer': 's',
          minzoom: 14,
          layout: { 'line-cap': 'round', 'line-join': 'round' },
          paint: {
            'line-color': '#ffffff',
            'line-width': streetWidth([1.4, 0.9], [9.5, 6.5])
          }
        });
        m.addSource('buildings', {
          type: 'vector',
          tiles: [`${location.origin}/tiles/b/{z}/{x}/{y}.pbf`],
          minzoom: 13,
          maxzoom: 14,
          bounds: data.bbox
        });
        m.addLayer({
          id: 'buildings',
          type: 'fill-extrusion',
          source: 'buildings',
          'source-layer': 'b',
          minzoom: 13,
          layout: { visibility: 'none' },
          paint: {
            'fill-extrusion-color': BUILDING_COLOR,
            'fill-extrusion-height': ['get', 'h'],
            'fill-extrusion-base': 0,
            'fill-extrusion-opacity': 0.92,
            'fill-extrusion-vertical-gradient': true
          }
        });
        m.addLayer(
          {
            id: 'buildings-flat',
            type: 'fill',
            source: 'buildings',
            'source-layer': 'b',
            minzoom: 13,
            paint: { 'fill-color': BUILDING_COLOR }
          },
          'roads'
        );
        m.addSource('structures', { type: 'geojson', data: EMPTY });
        m.addSource('structures-load', { type: 'geojson', data: EMPTY });
        m.addSource('trains', { type: 'geojson', data: EMPTY });
        m.addSource('trains2d', { type: 'geojson', data: EMPTY });
        m.addSource('platforms', { type: 'geojson', data: EMPTY });
        for (const id of ['structures', 'structures-load', 'trains']) {
          m.addLayer({
            id,
            type: 'fill-extrusion',
            source: id,
            minzoom: 12,
            layout: { visibility: 'none' },
            paint: {
              'fill-extrusion-color': ['get', 'c'],
              'fill-extrusion-height': ['get', 't'],
              'fill-extrusion-base': ['get', 'b'],
              'fill-extrusion-opacity': 1,
              'fill-extrusion-vertical-gradient': true
            }
          });
        }
        m.addSource('trees', {
          type: 'vector',
          tiles: [`${location.origin}/tiles/t/{z}/{x}/{y}.pbf`],
          minzoom: TREE_MIN_ZOOM,
          maxzoom: TREE_MIN_ZOOM,
          bounds: TREE_BOUNDS
        });
        m.addLayer(
          {
            id: 'trees',
            type: 'fill-extrusion',
            source: 'trees',
            'source-layer': 't',
            minzoom: TREE_MIN_ZOOM,
            layout: {
              visibility:
                m.getPitch() > TILT_ON && latest.current.trees
                  ? 'visible'
                  : 'none'
            },
            paint: {
              'fill-extrusion-color': ['get', 'c'],
              'fill-extrusion-height': ['get', 't'],
              'fill-extrusion-base': ['get', 'b'],
              'fill-extrusion-opacity': 0.92,
              'fill-extrusion-vertical-gradient': true
            }
          },
          'structures'
        );
        m.addLayer({
          id: 'demand',
          type: 'circle',
          source: 'demand',
          paint: {
            'circle-radius': [
              'interpolate',
              ['linear'],
              ['get', 'pax'],
              0,
              3,
              90000,
              10
            ],
            'circle-color': [
              'match',
              ['get', 'kind'],
              ['hsr', 'tra'],
              '#0ea5e9',
              'air',
              '#8b5cf6',
              '#14b8a6'
            ],
            'circle-opacity': 0.55,
            'circle-stroke-color': '#ffffff',
            'circle-stroke-width': 1
          }
        });
        m.addLayer({
          id: 'poi-dot-1',
          type: 'circle',
          source: 'pois',
          minzoom: 12.3,
          filter: ['==', ['get', 'r'], 1],
          paint: {
            'circle-radius': 3,
            'circle-color': '#94a3b8',
            'circle-stroke-color': '#ffffff',
            'circle-stroke-width': 1
          }
        });
        m.addLayer({
          id: 'poi-1',
          type: 'symbol',
          source: 'pois',
          minzoom: 12.3,
          filter: ['==', ['get', 'r'], 1],
          layout: {
            'text-field': ['get', 'n'],
            'text-font': ['sans'],
            'text-size': 12,
            'text-anchor': 'left',
            'text-offset': [0.7, 0],
            'text-optional': true
          },
          paint: {
            'text-color': ['match', ['get', 'k'], 'park', '#15803d', '#475569'],
            'text-halo-color': '#ffffff',
            'text-halo-width': 1.4
          }
        });
        m.addLayer({
          id: 'poi-dot-2',
          type: 'circle',
          source: 'pois',
          minzoom: 13.3,
          filter: ['==', ['get', 'r'], 2],
          paint: {
            'circle-radius': 3,
            'circle-color': '#94a3b8',
            'circle-stroke-color': '#ffffff',
            'circle-stroke-width': 1
          }
        });
        m.addLayer({
          id: 'poi-2',
          type: 'symbol',
          source: 'pois',
          minzoom: 13.3,
          filter: ['==', ['get', 'r'], 2],
          layout: {
            'text-field': ['get', 'n'],
            'text-font': ['sans'],
            'text-size': 12,
            'text-anchor': 'left',
            'text-offset': [0.7, 0],
            'text-optional': true
          },
          paint: {
            'text-color': ['match', ['get', 'k'], 'park', '#15803d', '#475569'],
            'text-halo-color': '#ffffff',
            'text-halo-width': 1.4
          }
        });
        m.addSource('street-names', {
          type: 'vector',
          tiles: [`${location.origin}/tiles/n/{z}/{x}/{y}.pbf`],
          minzoom: 14,
          maxzoom: 14,
          bounds: data.bbox
        });
        // 路名 → 街名 → 巷名，隨放大逐級出現
        const nameTiers: [string, string, number][] = [
          ['r', 'road-names', 14],
          ['s', 'street-names', 15],
          ['a', 'lane-names', 16.5]
        ];
        for (const [k, id, minzoom] of nameTiers) {
          m.addLayer({
            id,
            type: 'symbol',
            source: 'street-names',
            'source-layer': 'n',
            minzoom,
            filter: ['==', ['get', 'k'], k],
            layout: {
              'symbol-placement': 'line',
              'symbol-spacing': 320,
              'text-field': ['get', 'n'],
              'text-font': ['sans'],
              'text-size': [
                'interpolate',
                ['linear'],
                ['zoom'],
                14,
                10,
                18,
                13
              ],
              'text-letter-spacing': 0.05,
              'text-padding': 4,
              'text-max-angle': 40
            },
            paint: {
              'text-color': '#6b665a',
              'text-halo-color': '#f7f4ec',
              'text-halo-width': 1.4
            }
          });
        }
        // 行政區標籤（約 13.2 級）退場後，接著顯示商圈與較大的地名（suburb／village 等）；聚落（hamlet）再放大才出現
        const placeLayers: [string, unknown[], number, string, number][] = [
          ['places-busy', ['==', ['get', 'k'], 'busy'], 13.2, '#b45309', 13],
          ['places-area', ['==', ['get', 'k'], 'area'], 13.2, '#7c8591', 12],
          [
            'places-local-1',
            ['all', ['==', ['get', 'k'], 'place'], ['==', ['get', 't'], 1]],
            13.2,
            '#7c8591',
            12
          ],
          [
            'places-local-2',
            ['all', ['==', ['get', 'k'], 'place'], ['==', ['get', 't'], 2]],
            14.5,
            '#8a929c',
            12
          ]
        ];
        for (const [id, filter, minzoom, color, size] of placeLayers) {
          m.addLayer({
            id,
            type: 'symbol',
            source: 'places',
            minzoom,
            filter: filter as never,
            layout: {
              'text-field': ['get', 'n'],
              'text-font': ['sans'],
              'text-size': size,
              'text-optional': true,
              'text-padding': 3
            },
            paint: {
              'text-color': color,
              'text-halo-color': '#ffffff',
              'text-halo-width': 1.4
            }
          });
        }
        m.addLayer({
          id: 'catchment',
          type: 'fill',
          source: 'catchment',
          paint: { 'fill-color': ['get', 'color'], 'fill-opacity': 0.05 }
        });
        m.addLayer({
          id: 'catchment-line',
          type: 'line',
          source: 'catchment',
          paint: {
            'line-color': ['get', 'color'],
            'line-width': 1.2,
            'line-opacity': 0.55
          }
        });
        const round = { 'line-cap': 'round', 'line-join': 'round' } as const;
        m.addLayer({
          id: 'line-hl',
          type: 'line',
          source: 'lines',
          layout: round,
          filter: ['in', ['get', 'lineId'], ['literal', []]],
          paint: {
            'line-color': ['get', 'color'],
            'line-opacity': 0.3,
            'line-width': width(8, 20, 38),
            'line-blur': 1
          }
        });
        // 每條軌道由外而內：灰框 → 白邊 → 線色 → 枕木紋 → 載客率細線；去程與回程各一條
        m.addLayer({
          id: 'line-outline',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: { 'line-color': '#94a3b8', 'line-width': width(2.4, 7, 13.3) }
        });
        m.addLayer({
          id: 'line-white',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: {
            'line-color': '#ffffff',
            'line-width': width(1.8, 5.7, 11.2)
          }
        });
        m.addLayer({
          id: 'line-casing',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: {
            'line-color': ['get', 'color'],
            'line-width': width(1.4, 3.6, 7.7)
          }
        });
        m.addLayer({
          id: 'line-ties',
          type: 'line',
          source: 'lines',
          minzoom: 14,
          layout: { 'line-join': 'round' },
          paint: {
            'line-color': '#ffffff',
            'line-width': width(1.4, 3.6, 7.7),
            'line-opacity': 0.55,
            'line-dasharray': [0.12, 1.1]
          }
        });
        m.addLayer({
          id: 'line-load',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: {
            'line-color': ['get', 'loadColor'],
            'line-width': width(0.6, 1.3, 2.3)
          }
        });
        m.addLayer({
          id: 'platforms',
          type: 'fill',
          source: 'platforms',
          minzoom: 14,
          filter: ['==', ['geometry-type'], 'Polygon'],
          paint: { 'fill-color': '#f7f4ec' }
        });
        m.addLayer({
          id: 'platforms-line',
          type: 'line',
          source: 'platforms',
          minzoom: 14,
          filter: ['==', ['geometry-type'], 'Polygon'],
          paint: { 'line-color': '#a8a29e', 'line-width': 1.1 }
        });
        m.addLayer({
          id: 'platforms-edge',
          type: 'line',
          source: 'platforms',
          minzoom: 15,
          filter: ['==', ['geometry-type'], 'LineString'],
          layout: { 'line-cap': 'round' },
          paint: {
            'line-color': '#f59e0b',
            'line-width': ['interpolate', ['linear'], ['zoom'], 15, 0.8, 18, 2]
          }
        });
        m.addLayer({
          id: 'trains2d',
          type: 'fill',
          source: 'trains2d',
          minzoom: 14,
          paint: { 'fill-color': ['get', 'c'], 'fill-opacity': 0.95 }
        });
        m.addLayer({
          id: 'trains2d-line',
          type: 'line',
          source: 'trains2d',
          minzoom: 14,
          paint: { 'line-color': '#ffffff', 'line-width': 1.4 }
        });
        m.addLayer({
          id: 'stations',
          type: 'circle',
          source: 'stations',
          paint: {
            'circle-radius': 4.5,
            'circle-color': '#fff',
            'circle-stroke-color': '#0f172a',
            'circle-stroke-width': 2,
            'circle-opacity': ['step', ['zoom'], 1, 14, 0],
            'circle-stroke-opacity': ['step', ['zoom'], 1, 14, 0]
          }
        });
        m.addLayer({
          id: 'station-names',
          type: 'symbol',
          source: 'stations',
          minzoom: 12.5,
          layout: {
            'text-field': ['get', 'name'],
            'text-font': ['sans'],
            'text-size': 12,
            'text-anchor': 'top',
            'text-offset': [0, 0.9],
            'text-optional': true
          },
          paint: {
            'text-color': '#0f172a',
            'text-halo-color': '#ffffff',
            'text-halo-width': 1.6
          }
        });
        m.addLayer({
          id: 'district-line',
          type: 'line',
          source: 'district',
          layout: { 'line-join': 'round' },
          paint: { 'line-color': '#0f172a', 'line-width': 2.5 }
        });
        m.addLayer({
          id: 'sel-ring',
          type: 'circle',
          source: 'sel',
          paint: {
            'circle-radius': 15,
            'circle-color': '#ffffff',
            'circle-opacity': 0.35,
            'circle-stroke-color': '#0f172a',
            'circle-stroke-width': 2.5
          }
        });
        // 建設限制：可設站的地方。公園與山坡沿用底圖的 landcover，道路依路寬畫成色帶
        m.addLayer(
          {
            id: 'buildable-area',
            type: 'fill',
            source: 'landcover',
            layout: { visibility: 'none' },
            filter: ['in', ['get', 'c'], ['literal', ['park']]],
            paint: { 'fill-color': '#8b5cf6', 'fill-opacity': 0.35 }
          },
          'district-line'
        );
        m.addLayer(
          {
            id: 'buildable-road',
            type: 'line',
            source: 'buildable',
            filter: ROAD_USABLE_FILTER,
            layout: {
              visibility: 'none',
              'line-cap': 'round',
              'line-join': 'round'
            },
            paint: {
              'line-color': '#8b5cf6',
              'line-opacity': 0.4,
              // 寬度 = 路寬（公尺）換算成像素；0.01444 與 14.79 為 z10、z20 在台北緯度的每公尺像素數
              'line-width': [
                'interpolate',
                ['exponential', 2],
                ['zoom'],
                10,
                ['*', ['get', 'w'], 0.01444],
                20,
                ['*', ['get', 'w'], 14.79]
              ]
            }
          },
          'district-line'
        );
        m.addLayer({
          id: 'preview-line',
          type: 'line',
          source: 'preview',
          filter: ['==', ['geometry-type'], 'LineString'],
          paint: {
            'line-color': '#0f172a',
            'line-width': 2.5,
            'line-dasharray': [1.5, 1.5]
          }
        });
        m.addLayer({
          id: 'preview-pt',
          type: 'circle',
          source: 'preview',
          filter: ['==', ['geometry-type'], 'Point'],
          paint: {
            'circle-radius': 6,
            'circle-color': '#ffffff',
            'circle-stroke-color': '#0f172a',
            'circle-stroke-width': 2.5
          }
        });
        m.addSource('blocked', { type: 'geojson', data: EMPTY });
        m.addLayer({
          id: 'blocked-pt',
          type: 'circle',
          source: 'blocked',
          filter: ['==', ['geometry-type'], 'Point'],
          paint: {
            'circle-radius': 9,
            'circle-color': '#dc2626',
            'circle-stroke-color': '#ffffff',
            'circle-stroke-width': 2.5
          }
        });
        popup.current = new ml.Popup({
          closeButton: false,
          closeOnClick: false,
          offset: 12
        });
        for (const layer of ['line-casing', 'structures-load']) {
          m.on('mousemove', layer, e => {
            const f = e.features?.[0];
            if (!f || latest.current.mode.kind !== 'browse') return;
            const p = f.properties as Record<string, number | string>;
            popup
              .current!.setLngLat(e.lngLat)
              .setHTML(
                `<div style="font:12px system-ui"><b>${p.line}</b><br/>順向 ${p.fwd}% · 逆向 ${p.bwd}%</div>`
              )
              .addTo(m);
          });
          m.on('mouseleave', layer, () => popup.current?.remove());
        }
        dotsLayer.current = new DotsLayer(data.center[0], data.center[1]);
        m.addLayer(dotsLayer.current);
        removeLabels.current = addDomLabels(ml, m, data);
        loaded.current = true;
        sync();
        // 閒置時先讓 worker 載入建設限制路網，首次進入編輯時不必再等
        const preload = () => {
          if (map.current !== m || buildableLoaded.current) return;
          buildableLoaded.current = true;
          (m.getSource('buildable') as GeoJSONSource).setData(
            '/data/taipei/corridors.json'
          );
        };
        if ('requestIdleCallback' in window)
          window.requestIdleCallback(preload, { timeout: 8000 });
        else setTimeout(preload, 3000);
      });
      /** 一般模式下游標位置可點選的車站或路線 */
      const pickAt = (e: {
        point: { x: number; y: number };
        lngLat: { lng: number; lat: number };
      }) => {
        let near: { id: number; d: number } | null = null;
        for (const s of latest.current.stations) {
          const p = m.project([s.lon, s.lat]);
          const d = Math.hypot(p.x - e.point.x, p.y - e.point.y);
          if (d <= PICK_PX && (!near || d < near.d)) near = { id: s.id, d };
        }
        if (near) return { kind: 'station' as const, id: near.id };
        const maxD = PICK_LINE_PX * metersPerPx(m);
        let hit: { id: number; d: number } | null = null;
        for (const nl of lastNet.current?.net ?? []) {
          const { d } = nearestOnPath(nl, e.lngLat.lng, e.lngLat.lat);
          if (d <= maxD && (!hit || d < hit.d)) hit = { id: nl.line.id, d };
        }
        return hit ? { kind: 'line' as const, id: hit.id } : null;
      };
      m.on('click', e => {
        const { mode } = latest.current;
        const { lng, lat } = e.lngLat;
        if (mode.kind === 'moveStation') return cb.current.onMove(lng, lat);
        if (mode.kind !== 'browse') {
          void cb.current.snap(lng, lat, SNAP_PX * metersPerPx(m)).then(to => {
            const [x, y] = to ?? [lng, lat];
            const slot = resolveSlot(m, x, y);
            if (slot) cb.current.onPlace(x, y, slot.track, slot.at);
          });
          return;
        }
        const hit = pickAt(e);
        if (hit?.kind === 'station') return cb.current.onPickStation(hit.id);
        if (hit?.kind === 'line') return cb.current.onPickLine(hit.id);
        cb.current.onPickNone(lng, lat);
      });
      m.on('mousemove', e => {
        const { mode } = latest.current;
        if (mode.kind === 'browse') {
          m.getCanvas().style.cursor = pickAt(e) ? 'pointer' : '';
          return;
        }
        const src = m.getSource('preview') as GeoJSONSource | undefined;
        if (!src || mode.kind === 'moveStation') return;
        const show = (at: [number, number]) => {
          const slot = resolveSlot(m, at[0], at[1]);
          const seq = ++hoverSeq.current;
          void cb.current.canPlace(at[0], at[1], slot).then(ok => {
            if (seq !== hoverSeq.current || !map.current) return;
            const c = ok ? '#0f172a' : '#dc2626';
            m.setPaintProperty('preview-pt', 'circle-stroke-color', c);
            m.setPaintProperty(
              'preview-pt',
              'circle-color',
              ok ? '#ffffff' : '#fecaca'
            );
          });
          src.setData({
            type: 'FeatureCollection',
            features: [
              {
                type: 'Feature',
                properties: {},
                geometry: { type: 'Point', coordinates: at }
              },
              ...(slot?.anchor
                ? [
                    {
                      type: 'Feature' as const,
                      properties: {},
                      geometry: {
                        type: 'LineString' as const,
                        coordinates: [slot.anchor, at]
                      }
                    }
                  ]
                : [])
            ]
          });
        };
        const raw: [number, number] = [e.lngLat.lng, e.lngLat.lat];
        show(raw);
        // 建設限制開啟時，游標靠近可設站的道路就吸附到中心線
        const mine = hoverSeq.current;
        void cb.current
          .snap(raw[0], raw[1], SNAP_PX * metersPerPx(m))
          .then(to => {
            if (to && mine === hoverSeq.current && map.current) show(to);
          });
      });
    })();
    return () => {
      disposed = true;
      mapView.setReset(null);
      mapView.setApply(null);
      mapView.setIntro(null);
      mapView.set({ bearing: 0, pitch: 0 });
      removeLabels.current?.();
      dotsLayer.current = null;
      map.current?.remove();
      map.current = null;
      loaded.current = false;
    };
    // sync 只讀取 ref，地圖只在資料變更時重建
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data]);

  useEffect(() => {
    cb.current = {
      onPickStation,
      onPickLine,
      onPickNone,
      onPlace,
      onMove,
      onTilt,
      canPlace,
      snap
    };
    insetRef.current = inset;
  });

  const browsing = mode.kind === 'browse';
  useEffect(() => {
    const m = map.current;
    const src = m?.getSource('buildable') as GeoJSONSource | undefined;
    if (!m || !src || !m.getLayer('buildable-road')) return;
    const show = !browsing && buildable !== null;
    const road = show && buildable.road;
    const types: string[] = [];
    if (show && buildable.park) types.push('park');
    if (show && buildable.open) types.push('forest', 'green');
    m.setLayoutProperty(
      'buildable-road',
      'visibility',
      road ? 'visible' : 'none'
    );
    m.setLayoutProperty(
      'buildable-area',
      'visibility',
      types.length ? 'visible' : 'none'
    );
    m.setFilter('buildable-area', ['in', ['get', 'c'], ['literal', types]]);
    if (road && !buildableLoaded.current) {
      buildableLoaded.current = true;
      // 傳網址讓 maplibre worker 自行下載、解析；過濾交給圖層 filter，主執行緒不碰 17MB
      src.setData('/data/taipei/corridors.json');
    }
  }, [
    browsing,
    buildable?.road,
    buildable?.park,
    buildable?.open,
    buildable === null
  ]);

  useEffect(() => {
    const src = map.current?.getSource('blocked') as GeoJSONSource | undefined;
    if (!src) return;
    src.setData(
      blocked
        ? {
            type: 'FeatureCollection',
            features: [
              {
                type: 'Feature' as const,
                properties: {},
                geometry: { type: 'Point' as const, coordinates: blocked.at }
              }
            ]
          }
        : EMPTY
    );
  }, [blocked]);

  useEffect(() => {
    latest.current = {
      stations,
      lines,
      routes,
      result,
      hour,
      mode,
      selection,
      tilt,
      landmarks,
      trees
    };
    sync();
    // sync 只讀取 latest ref；僅在狀態實際變化時重繪圖層
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [
    stations,
    lines,
    routes,
    result,
    hour,
    mode,
    selection,
    tilt,
    landmarks,
    trees
  ]);

  // 選取或進入編輯時，把鏡頭推到不被面板遮住的位置
  const focusKey =
    mode.kind !== 'browse'
      ? `edit:${mode.kind}`
      : selection.kind === 'none'
        ? 'none'
        : `${selection.kind}:${selection.id}`;
  useEffect(() => {
    const m = map.current;
    if (!m || !loaded.current) return;
    const { stations, selection, mode } = latest.current;
    const pad = { top: 72, bottom: insetRef.current + 16, left: 24, right: 24 };
    if (mode.kind !== 'browse' || selection.kind === 'none') {
      m.easeTo({
        padding:
          mode.kind === 'browse'
            ? { top: 0, bottom: 0, left: 0, right: 0 }
            : pad,
        duration: 300
      });
      return;
    }
    if (selection.kind === 'station') {
      const s = stations.find(x => x.id === selection.id);
      if (s)
        m.easeTo({
          center: [s.lon, s.lat],
          zoom: Math.max(m.getZoom(), 14),
          padding: pad,
          duration: 500
        });
      return;
    }
    // 區域、路線：不移動鏡頭
  }, [focusKey, data.districts]);

  // 列車動畫：逐幀（上限 30 fps）依時鐘更新；傾斜模式畫 3D 車廂，否則畫 2D 車廂
  useEffect(() => {
    let raf = 0;
    let lastT = -1;
    let lastShow = false;
    let lastTime = 0;
    const id = tilt ? 'trains' : 'trains2d';
    const other = tilt ? 'trains2d' : 'trains';
    const minZoom = tilt ? 12 : 14;
    (map.current?.getSource(other) as GeoJSONSource | undefined)?.setData(
      EMPTY
    );
    const tick = (now: number) => {
      raf = requestAnimationFrame(tick);
      const m = map.current;
      if (!m || !loaded.current || now - lastTime < 33) return;
      const t = clock.current.t;
      const show = m.getZoom() >= minZoom;
      // 暫停時時鐘不變，仍需在縮放跨過顯示門檻時更新
      if (t === lastT && show === lastShow) return;
      lastT = t;
      lastShow = show;
      lastTime = now;
      const make = tilt ? trainFeatures : trainFeatures2d;
      (m.getSource(id) as GeoJSONSource | undefined)?.setData({
        type: 'FeatureCollection',
        features: show ? make(paths.current, t) : []
      });
    };
    raf = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(raf);
      (map.current?.getSource(id) as GeoJSONSource | undefined)?.setData(EMPTY);
    };
  }, [tilt, clock]);

  return (
    <div className="absolute inset-0">
      <div ref={el} className="h-full w-full" />
      {blocked && (
        <div
          role="status"
          className="pointer-events-none absolute left-1/2 top-16 max-w-[calc(100%-2rem)] -translate-x-1/2 rounded-2xl bg-slate-900/95 px-5 py-3 text-center text-base font-bold text-white shadow-lg"
        >
          {blocked.message}
        </div>
      )}
    </div>
  );
}
