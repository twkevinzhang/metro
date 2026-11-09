import type { Feature, FeatureCollection } from 'geojson';
import { useEffect, useRef } from 'react';
import type { GeoJSONSource, Map as MlMap, Popup } from 'maplibre-gl';
import 'maplibre-gl/dist/maplibre-gl.css';
import { addDomLabels } from './domLabels';
import { distM } from '@/game/geo';
import { ACCESS_RADIUS_M } from '@/game/systems';
import { loadColor, segmentLoadPct } from '@/game/load';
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
  onAdd: (lon: number, lat: number) => void;
};

const EMPTY = {
  type: 'FeatureCollection',
  features: []
} as FeatureCollection;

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
  onAdd
}: Props) {
  const el = useRef<HTMLDivElement>(null);
  const map = useRef<MlMap | null>(null);
  const loaded = useRef(false);
  const removeLabels = useRef<(() => void) | null>(null);
  const popup = useRef<Popup | null>(null);
  const addRef = useRef(onAdd);
  const latest = useRef({ stations, lines, result, hour, heat, activeLineId });

  const sync = () => {
    const m = map.current;
    if (!m || !loaded.current) return;
    const { stations, lines, result, hour, heat, activeLineId } =
      latest.current;
    const smap = new Map(stations.map(s => [s.id, s]));
    const lineFeatures: Feature[] = [];
    for (const l of lines) {
      const lr = result?.lines.find(r => r.lineId === l.id);
      for (let k = 0; k < l.stationIds.length - 1; k++) {
        const a = smap.get(l.stationIds[k]);
        const b = smap.get(l.stationIds[k + 1]);
        if (!a || !b) continue;
        const seg = lr?.segments[k];
        const pct =
          seg && lr
            ? segmentLoadPct(seg, lr.capPerHour, hour)
            : { fwd: 0, bwd: 0 };
        const worst = Math.max(pct.fwd, pct.bwd);
        lineFeatures.push({
          type: 'Feature',
          properties: {
            color: l.color,
            load: worst,
            loadColor: lr ? loadColor(worst) : '#ffffff',
            fwd: Math.round(pct.fwd * 100),
            bwd: Math.round(pct.bwd * 100),
            line: l.name
          },
          geometry: {
            type: 'LineString',
            coordinates: [
              [a.lon, a.lat],
              [b.lon, b.lat]
            ]
          }
        });
      }
    }
    (m.getSource('lines') as GeoJSONSource).setData({
      type: 'FeatureCollection',
      features: lineFeatures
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
        minZoom: 9,
        maxZoom: 16,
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
              paint: { 'background-color': '#f3f1ec' }
            }
          ]
        }
      });
      map.current = m;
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
        m.addSource('water', { type: 'geojson', data: base + 'water.json' });
        m.addSource('roads', { type: 'geojson', data: base + 'roads.json' });
        m.addSource('rail', { type: 'geojson', data: base + 'rail.json' });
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
          id: 'water',
          type: 'fill',
          source: 'water',
          paint: { 'fill-color': '#cfe2ee' }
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
              '#ddd8cc'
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
              'rgba(251,146,60,0.6)',
              1,
              'rgba(220,38,38,0.8)'
            ]
          }
        });
        m.addLayer({
          id: 'rail',
          type: 'line',
          source: 'rail',
          paint: {
            'line-color': '#94a3b8',
            'line-width': 1.2,
            'line-dasharray': [2, 2]
          }
        });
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
          paint: { 'fill-color': ['get', 'color'], 'fill-opacity': 0.1 }
        });
        m.addLayer({
          id: 'line-casing',
          type: 'line',
          source: 'lines',
          layout: { 'line-cap': 'round', 'line-join': 'round' },
          paint: { 'line-color': ['get', 'color'], 'line-width': 10 }
        });
        m.addLayer({
          id: 'line-load',
          type: 'line',
          source: 'lines',
          layout: { 'line-cap': 'round', 'line-join': 'round' },
          paint: { 'line-color': ['get', 'loadColor'], 'line-width': 5.5 }
        });
        m.addLayer({
          id: 'stations',
          type: 'circle',
          source: 'stations',
          paint: {
            'circle-radius': 4.5,
            'circle-color': '#fff',
            'circle-stroke-color': '#0f172a',
            'circle-stroke-width': 2
          }
        });
        m.getCanvas().style.cursor = 'crosshair';
        popup.current = new ml.Popup({
          closeButton: false,
          closeOnClick: false,
          offset: 12
        });
        m.on('mousemove', 'line-load', e => {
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
        m.on('mouseleave', 'line-load', () => popup.current?.remove());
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
  }, [data]);

  useEffect(() => {
    addRef.current = onAdd;
  });

  useEffect(() => {
    latest.current = { stations, lines, result, hour, heat, activeLineId };
    sync();
    // sync 只讀取 latest ref；僅在狀態實際變化時重繪圖層
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stations, lines, result, hour, heat, activeLineId]);

  return (
    <div className="absolute inset-0">
      <div ref={el} className="h-full w-full" />
    </div>
  );
}
