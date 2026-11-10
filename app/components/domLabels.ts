import type { Map as MlMap, Marker } from 'maplibre-gl';
import { distM } from '@/game/geo';
import type { DemandPoint, GameData } from '@/game/types';

type Ml = typeof import('maplibre-gl');

const HALO =
  '-1px -1px 0 #fff, 1px -1px 0 #fff, -1px 1px 0 #fff, 1px 1px 0 #fff, 0 0 4px #fff';

type Item = {
  el: HTMLElement;
  /** 實際可見的內容框；位移（transform）加在內層時，量測要用它而不是外層容器 */
  box: HTMLElement;
  minZoom: number;
  maxZoom: number;
  priority: number;
};

function label(lines: string[], size: number, weight: number, color: string) {
  const el = document.createElement('div');
  el.style.cssText = `pointer-events:none;text-align:center;line-height:1.2;white-space:nowrap;font-weight:${weight};font-size:${size}px;color:${color};text-shadow:${HALO};`;
  lines.forEach((t, i) => {
    const row = document.createElement('div');
    row.textContent = t;
    if (i > 0)
      row.style.cssText = `font-size:${size - 3}px;font-weight:500;color:#64748b;`;
    el.appendChild(row);
  });
  return el;
}

function wan(n: number) {
  if (n >= 10000) {
    const v = n / 10000;
    return `${v >= 20 ? Math.round(v) : v.toFixed(1)} 萬`;
  }
  return `${(n / 1000).toFixed(1)} 千`;
}

function popWan(n: number) {
  const v = n / 10000;
  return v >= 10 ? String(Math.round(v)) : v.toFixed(1);
}

const norm = (s: string) => s.replace('臺', '台');

export type Hub = {
  name: string;
  lon: number;
  lat: number;
  pax: number;
  kinds: Set<string>;
};

function hubLabel(h: Hub) {
  const base = h.name.replace(/^(高鐵|台鐵)/, '');
  const rail = ['hsr', 'tra']
    .filter(k => h.kinds.has(k))
    .map(k => (k === 'hsr' ? '高鐵' : '台鐵'));
  const title = rail.length ? `${rail.join('/')} ${norm(base)}` : base;
  return title;
}

/** 近距離的高鐵、台鐵合併成同一個樞紐標籤 */
export function clusterDemand(points: DemandPoint[]): Hub[] {
  const hubs: Hub[] = [];
  for (const p of [...points].sort((a, b) => b.pax - a.pax)) {
    const hit = hubs.find(
      h =>
        distM(h.lon, h.lat, p.lon, p.lat) < 500 &&
        p.kind !== 'air' &&
        !h.kinds.has('air')
    );
    if (hit) {
      hit.pax += p.pax;
      hit.kinds.add(p.kind);
    } else {
      hubs.push({
        name: p.name,
        lon: p.lon,
        lat: p.lat,
        pax: p.pax,
        kinds: new Set([p.kind])
      });
    }
  }
  return hubs;
}

/** 行政區（含人口）與交通樞紐（含日運量）標籤；數量少，用網頁元素以便顯示一般字型的數字 */
export function addDomLabels(ml: Ml, map: MlMap, data: GameData) {
  const markers: Marker[] = [];
  const items: Item[] = [];
  const add = (
    lon: number,
    lat: number,
    el: HTMLElement,
    minZoom: number,
    maxZoom: number,
    priority: number,
    box: HTMLElement = el
  ) => {
    markers.push(
      new ml.Marker({ element: el, anchor: 'center' })
        .setLngLat([lon, lat])
        .addTo(map)
    );
    items.push({ el, box, minZoom, maxZoom, priority });
  };

  for (const d of data.labels.districts) {
    add(
      d.lon,
      d.lat,
      label([d.n, `${popWan(d.pop)} 萬人`], 15, 700, '#334155'),
      0,
      13.2,
      d.pop
    );
  }
  for (const h of clusterDemand(data.demand)) {
    const minZoom = h.pax >= 10000 ? 0 : h.pax >= 2000 ? 11.5 : 13;
    const el = label([hubLabel(h), wan(h.pax)], 13, 600, '#9a3412');
    el.style.transform = 'translateY(22px)';
    const wrap = document.createElement('div');
    wrap.appendChild(el);
    add(h.lon, h.lat, wrap, minZoom, 99, h.pax * 3, el);
  }

  const byPriority = [...items].sort((a, b) => b.priority - a.priority);
  /** 依優先序保留不互相重疊的標籤 */
  const update = () => {
    const z = map.getZoom();
    const visible = byPriority.filter(it => z >= it.minZoom && z < it.maxZoom);
    for (const it of items)
      it.el.style.display = visible.includes(it) ? '' : 'none';
    const kept: DOMRect[] = [];
    for (const it of visible) {
      const b = it.box.getBoundingClientRect();
      const r = new DOMRect(b.x - 3, b.y - 2, b.width + 6, b.height + 4);
      const hit = kept.some(
        k =>
          r.left < k.right &&
          r.right > k.left &&
          r.top < k.bottom &&
          r.bottom > k.top
      );
      if (hit) it.el.style.display = 'none';
      else kept.push(r);
    }
  };
  map.on('moveend', update);
  map.on('resize', update);
  map.once('idle', update);
  void document.fonts?.ready.then(update);
  update();
  return () => {
    map.off('moveend', update);
    map.off('resize', update);
    markers.forEach(m => m.remove());
  };
}
