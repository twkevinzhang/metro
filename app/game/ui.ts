import { distM } from './geo';
import type { TrackKey } from './network';
import type { District, GameData, Station } from './types';

/** 編輯模式：進入後所有改動都在「儲存／放棄」之間完成 */
export type Mode =
  | { kind: 'browse' }
  | { kind: 'newLine'; lineId: number }
  | {
      kind: 'addStation';
      lineId: number;
      track: TrackKey;
      end: 'auto' | 'head' | 'tail';
    }
  | { kind: 'moveStation'; stationId: number };

export type Selection =
  | { kind: 'none' }
  | { kind: 'line'; id: number }
  | { kind: 'station'; id: number }
  | { kind: 'district'; id: number };

export const BROWSE: Mode = { kind: 'browse' };
export const NONE: Selection = { kind: 'none' };

export type Panel = { selection: Selection; tab: string | null };

/**
 * 面板狀態與 ?panel= 的對應：
 * 全域面板是分頁名（ops、lines、settings、saves），其餘為 種類.編號[.分頁]。
 */
export function formatPanel(selection: Selection, tab: string | null) {
  if (selection.kind === 'none') return tab && tab !== 'ops' ? tab : null;
  const head = `${selection.kind}.${selection.id}`;
  return tab ? `${head}.${tab}` : head;
}

export function parsePanel(raw: string | null): Panel {
  if (!raw) return { selection: NONE, tab: null };
  const [kind, id, tab] = raw.split('.');
  const n = Number(id);
  if (
    (kind === 'line' || kind === 'station' || kind === 'district') &&
    Number.isInteger(n) &&
    n >= 0
  )
    return { selection: { kind, id: n }, tab: tab ?? null };
  return { selection: NONE, tab: raw };
}

/** 依序嘗試：地名（街區）、近處的知名地標、最近的里；前者命中就不看後者 */
const PLACE_RADIUS_M = 800;
const LANDMARK_RADIUS_M = 250;
const VILLAGE_RADIUS_M = 1500;
const LANDMARK_MAX_LEN = 8;

const ADMIN_SUFFIX = /[區鄉鎮市]$/;

function nearest<T>(
  items: T[],
  within: number,
  at: (t: T) => [number, number],
  lon: number,
  lat: number
): T | null {
  let best: T | null = null;
  let bd = within;
  for (const it of items) {
    const [x, y] = at(it);
    const d = distM(x, y, lon, lat);
    if (d < bd) {
      bd = d;
      best = it;
    }
  }
  return best;
}

/** 新站預設名稱；同名時加上序號 */
export function defaultStationName(
  data: GameData,
  stations: Station[],
  lon: number,
  lat: number
): string {
  const place = nearest(
    data.labels.places.filter(
      p => !p.n.includes('\u3000') && !ADMIN_SUFFIX.test(p.n)
    ),
    PLACE_RADIUS_M,
    p => [p.lon, p.lat],
    lon,
    lat
  );
  const landmark = place
    ? null
    : nearest(
        data.labels.pois.filter(
          p => p.r === 1 && p.n.length <= LANDMARK_MAX_LEN
        ),
        LANDMARK_RADIUS_M,
        p => [p.lon, p.lat],
        lon,
        lat
      );
  const village =
    place || landmark
      ? null
      : nearest(data.zones, VILLAGE_RADIUS_M, z => [z.lon, z.lat], lon, lat);
  const base =
    place?.n ?? landmark?.n ?? village?.name.replace(/里$/, '') ?? '新站';
  const taken = new Set(stations.map(s => s.name));
  if (!taken.has(base)) return base;
  for (let i = 2; ; i++) {
    const name = `${base}${i}`;
    if (!taken.has(name)) return name;
  }
}

function inRing(ring: [number, number][], lon: number, lat: number) {
  let inside = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const [xi, yi] = ring[i];
    const [xj, yj] = ring[j];
    if (
      yi > lat !== yj > lat &&
      lon < ((xj - xi) * (lat - yi)) / (yj - yi) + xi
    )
      inside = !inside;
  }
  return inside;
}

/** 點落在哪個行政區（回傳索引），不在任何區界內回傳 -1 */
export function districtAt(
  districts: District[],
  lon: number,
  lat: number
): number {
  return districts.findIndex(d => {
    const [x0, y0, x1, y1] = d.bbox;
    if (lon < x0 || lon > x1 || lat < y0 || lat > y1) return false;
    // 偶奇規則：外環與內環（孔）交疊的次數為奇數即在區內
    return d.polygons.some(
      rings => rings.filter(r => inRing(r, lon, lat)).length % 2 === 1
    );
  });
}
