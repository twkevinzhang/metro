import { distM } from './geo';
import type { GameData, Station } from './types';

/** 編輯模式：進入後所有改動都在「儲存／放棄」之間完成 */
export type Mode =
  | { kind: 'browse' }
  | { kind: 'newLine'; lineId: number }
  | { kind: 'addStation'; lineId: number; end: 'auto' | 'head' | 'tail' }
  | { kind: 'moveStation'; stationId: number };

export type Selection =
  | { kind: 'none' }
  | { kind: 'line'; id: number }
  | { kind: 'station'; id: number };

export const BROWSE: Mode = { kind: 'browse' };
export const NONE: Selection = { kind: 'none' };

const NAME_RADIUS_M = 600;

/** 新站預設名稱：取最近的地名或景點，同名時加上序號 */
export function defaultStationName(
  data: GameData,
  stations: Station[],
  lon: number,
  lat: number
): string {
  let best = '';
  let bd = NAME_RADIUS_M;
  const consider = (n: string, plon: number, plat: number) => {
    const d = distM(plon, plat, lon, lat);
    if (d < bd) {
      bd = d;
      best = n;
    }
  };
  for (const p of data.labels.places) consider(p.n, p.lon, p.lat);
  for (const p of data.labels.pois) consider(p.n, p.lon, p.lat);
  const base = best || '新站';
  const taken = new Set(stations.map(s => s.name));
  if (!taken.has(base)) return base;
  for (let i = 2; ; i++) {
    const name = `${base}${i}`;
    if (!taken.has(name)) return name;
  }
}
