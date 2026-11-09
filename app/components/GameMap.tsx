import type { Feature, FeatureCollection } from 'geojson';
import { useEffect, useRef } from 'react';
import type {
  DataDrivenPropertyValueSpecification,
  GeoJSONSource,
  Map as MlMap,
  Popup
} from 'maplibre-gl';
import 'maplibre-gl/dist/maplibre-gl.css';
import { addDomLabels } from './domLabels';
import { distM } from '@/game/geo';
import { fromXY } from '@/game/geo';
import { buildNetwork, stationFrames, type NetLine } from '@/game/path';
import { PassengerSim, type RouteInput } from '@/game/passengers';
import { withDemandPoints } from '@/game/demand';
import { loadStrips, platforms2d, staticStructures } from '@/game/structures';
import { ACCESS_RADIUS_M } from '@/game/systems';
import { loadColor, segmentLoadPct } from '@/game/load';
import {
  buildPaths,
  trainFeatures,
  trainFeatures2d,
  type LinePath
} from '@/game/trains';
import type { GameData, Line, SimResult, Station } from '@/game/types';

export type HeatMode = 'pop' | 'jobs' | 'off';

type Props = {
  data: GameData;
  stations: Station[];
  lines: Line[];
  result: SimResult | null;
  hour: number;
  heat: HeatMode;
  activeLineId: number | null;
  tilt: boolean;
  clock: { current: { t: number } };
  onAdd: (lon: number, lat: number) => void;
};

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
  result,
  hour,
  heat,
  activeLineId,
  tilt,
  clock,
  onAdd
}: Props) {
  const el = useRef<HTMLDivElement>(null);
  const map = useRef<MlMap | null>(null);
  const loaded = useRef(false);
  const lastTilt = useRef(false);
  const paths = useRef<LinePath[]>([]);
  const lastNet = useRef<{
    stations: Station[];
    lines: Line[];
    net: NetLine[];
  } | null>(null);
  const removeLabels = useRef<(() => void) | null>(null);
  const passengers = useRef<PassengerSim | null>(null);
  const walker = useRef<Worker | null>(null);
  const requested = useRef(new Set<string>());
  const popup = useRef<Popup | null>(null);
  const addRef = useRef(onAdd);
  const latest = useRef({
    stations,
    lines,
    result,
    hour,
    heat,
    activeLineId,
    tilt
  });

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
    const { stations, lines, result, hour, heat, activeLineId, tilt } =
      latest.current;
    let cached = lastNet.current;
    if (!cached || cached.stations !== stations || cached.lines !== lines) {
      const net = buildNetwork(stations, lines);
      cached = { stations, lines, net };
      lastNet.current = cached;
      paths.current = buildPaths(net);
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
    const segInfo = (nl: NetLine, k: number) => {
      const lr = result?.lines.find(r => r.lineId === nl.line.id);
      const seg = lr?.segments[k];
      const pct =
        seg && lr
          ? segmentLoadPct(seg, lr.capPerHour, hour)
          : { fwd: 0, bwd: 0 };
      const worst = Math.max(pct.fwd, pct.bwd);
      return {
        loadColor: lr ? loadColor(worst) : '#ffffff',
        fwd: Math.round(pct.fwd * 100),
        bwd: Math.round(pct.bwd * 100),
        line: nl.line.name
      };
    };
    const lineFeatures: Feature[] = [];
    for (const nl of net) {
      for (let k = 0; k < nl.sp.stationIdx.length - 1; k++) {
        lineFeatures.push({
          type: 'Feature',
          properties: { color: nl.line.color, ...segInfo(nl, k) },
          geometry: {
            type: 'LineString',
            coordinates: nl.sp.pts
              .slice(nl.sp.stationIdx[k], nl.sp.stationIdx[k + 1] + 1)
              .map(fromXY)
          }
        });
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
        return { c: i.loadColor, fwd: i.fwd, bwd: i.bwd, line: i.line };
      })
    });
    (m.getSource('stations') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: stations.map(s => ({
        type: 'Feature',
        properties: { id: s.id },
        geometry: { type: 'Point', coordinates: [s.lon, s.lat] }
      }))
    });
    const active = lines.find(l => l.id === activeLineId);
    (m.getSource('catchment') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: stations.map(s => ({
        type: 'Feature',
        properties: {
          color: active?.stationIds.includes(s.id) ? active.color : '#64748b'
        },
        geometry: {
          type: 'Polygon',
          coordinates: [circle(s.lon, s.lat, ACCESS_RADIUS_M)]
        }
      }))
    });
    const vis = tilt ? 'visible' : 'none';
    const vis2d = tilt ? 'none' : 'visible';
    for (const id of ['buildings', 'structures', 'structures-load', 'trains']) {
      m.setLayoutProperty(id, 'visibility', vis);
    }
    for (const id of [
      'platforms',
      'platforms-line',
      'platforms-edge',
      'trains2d',
      'trains2d-line'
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
      m.easeTo({ pitch: tilt ? 55 : 0, duration: 700 });
    }
    m.setPaintProperty('heat', 'heatmap-opacity', heat === 'off' ? 0 : 0.75);
    m.setPaintProperty('heat', 'heatmap-weight', [
      'interpolate',
      ['linear'],
      ['get', heat === 'jobs' ? 'jobs' : 'pop'],
      0,
      0,
      heat === 'jobs' ? 30000 : 15000,
      1
    ]);
  };

  // 乘客：步行路徑 worker、模擬與疊在地圖上的畫布
  useEffect(() => {
    const host = el.current?.parentElement;
    if (!host) return;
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

    const canvas = document.createElement('canvas');
    canvas.style.cssText =
      'position:absolute;inset:0;width:100%;height:100%;pointer-events:none;';
    host.appendChild(canvas);
    const ctx = canvas.getContext('2d')!;
    let raf = 0;
    let last = clock.current.t;
    const tick = () => {
      raf = requestAnimationFrame(tick);
      const m = map.current;
      if (!m || !loaded.current) return;
      const t = clock.current.t;
      let dt = t - last;
      if (dt < 0) dt += 1440;
      last = t;
      sim.step(dt, t);
      const cw = host.clientWidth;
      const ch = host.clientHeight;
      const dpr = window.devicePixelRatio || 1;
      if (
        canvas.width !== Math.round(cw * dpr) ||
        canvas.height !== Math.round(ch * dpr)
      ) {
        canvas.width = Math.round(cw * dpr);
        canvas.height = Math.round(ch * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, cw, ch);
      const zoom = m.getZoom();
      if (zoom < 12.5) return;
      const r = Math.min(2.3, Math.max(1, (zoom - 12) * 0.38));
      ctx.fillStyle = 'rgba(17,17,17,0.9)';
      ctx.beginPath();
      for (const d of sim.dots) {
        const [lon, lat] = fromXY([d.x, d.y]);
        const p = m.project([lon, lat]);
        if (p.x < -5 || p.y < -5 || p.x > cw + 5 || p.y > ch + 5) continue;
        ctx.moveTo(p.x + r, p.y);
        ctx.arc(p.x, p.y, r, 0, Math.PI * 2);
      }
      ctx.fill();
    };
    raf = requestAnimationFrame(tick);
    return () => {
      cancelAnimationFrame(raf);
      w.terminate();
      walker.current = null;
      passengers.current = null;
      canvas.remove();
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
            features: data.demand.map(d => ({
              type: 'Feature',
              properties: { kind: d.kind, pax: d.pax },
              geometry: { type: 'Point', coordinates: [d.lon, d.lat] }
            }))
          }
        });
        m.addSource('places', {
          type: 'geojson',
          data: {
            type: 'FeatureCollection',
            features: data.labels.places.map(p => ({
              type: 'Feature',
              properties: { n: p.n },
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
        m.addSource('lines', { type: 'geojson', data: EMPTY });
        m.addSource('stations', { type: 'geojson', data: EMPTY });
        m.addLayer({
          id: 'land',
          type: 'fill',
          source: 'land',
          paint: { 'fill-color': '#eee8da' }
        });
        m.addLayer({
          id: 'landcover',
          type: 'fill',
          source: 'landcover',
          paint: {
            'fill-color': [
              'match',
              ['get', 'c'],
              'forest',
              '#c3d79b',
              'green',
              '#d6e4b6',
              'farm',
              '#e7ebcd',
              '#e1dcd1'
            ]
          }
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
        m.addLayer({
          id: 'heat',
          type: 'heatmap',
          source: 'zones',
          paint: {
            'heatmap-weight': [
              'interpolate',
              ['linear'],
              ['get', 'pop'],
              0,
              0,
              15000,
              1
            ],
            'heatmap-radius': [
              'interpolate',
              ['linear'],
              ['zoom'],
              9,
              14,
              13,
              40,
              16,
              90
            ],
            'heatmap-intensity': 1,
            'heatmap-opacity': 0.75,
            'heatmap-color': [
              'interpolate',
              ['linear'],
              ['heatmap-density'],
              0,
              'rgba(253,224,71,0)',
              0.2,
              'rgba(253,224,71,0.35)',
              0.5,
              'rgba(251,160,40,0.55)',
              1,
              'rgba(234,110,20,0.75)'
            ]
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
            'fill-extrusion-color': '#d9d5cc',
            'fill-extrusion-height': ['get', 'h'],
            'fill-extrusion-base': 0,
            'fill-extrusion-opacity': 0.92,
            'fill-extrusion-vertical-gradient': true
          }
        });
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
              'hsr',
              '#f97316',
              'tra',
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
        m.addLayer({
          id: 'places',
          type: 'symbol',
          source: 'places',
          minzoom: 11.5,
          layout: {
            'text-field': ['get', 'n'],
            'text-font': ['sans'],
            'text-size': 13,
            'text-optional': true
          },
          paint: {
            'text-color': '#b45309',
            'text-halo-color': '#ffffff',
            'text-halo-width': 1.4
          }
        });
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
        // 軌道由外而內：灰框 → 白邊 → 線色 → 枕木紋 → 載客率細線
        m.addLayer({
          id: 'line-outline',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: { 'line-color': '#94a3b8', 'line-width': width(3.4, 10, 19) }
        });
        m.addLayer({
          id: 'line-white',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: { 'line-color': '#ffffff', 'line-width': width(2.6, 8.2, 16) }
        });
        m.addLayer({
          id: 'line-casing',
          type: 'line',
          source: 'lines',
          layout: round,
          paint: {
            'line-color': ['get', 'color'],
            'line-width': width(2, 5.2, 11)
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
            'line-width': width(2, 5.2, 11),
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
            'line-width': width(0.8, 1.8, 3.2)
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
        m.getCanvas().style.cursor = 'crosshair';
        popup.current = new ml.Popup({
          closeButton: false,
          closeOnClick: false,
          offset: 12
        });
        for (const layer of ['line-casing', 'structures-load']) {
          m.on('mousemove', layer, e => {
            const f = e.features?.[0];
            if (!f) return;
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
        removeLabels.current = addDomLabels(ml, m, data);
        loaded.current = true;
        sync();
      });
      m.on('click', e => addRef.current(e.lngLat.lng, e.lngLat.lat));
    })();
    return () => {
      disposed = true;
      removeLabels.current?.();
      map.current?.remove();
      map.current = null;
      loaded.current = false;
    };
    // sync 只讀取 ref，地圖只在資料變更時重建
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [data]);

  useEffect(() => {
    addRef.current = onAdd;
  });

  useEffect(() => {
    latest.current = {
      stations,
      lines,
      result,
      hour,
      heat,
      activeLineId,
      tilt
    };
    sync();
    // sync 只讀取 latest ref；僅在狀態實際變化時重繪圖層
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stations, lines, result, hour, heat, activeLineId, tilt]);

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
    </div>
  );
}
