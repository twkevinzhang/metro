/// <reference lib="webworker" />
import { buildZoneIndex, solve, type ZoneIndex } from '@/game/sim';
import type { Line, Station, Zone } from '@/game/types';

type InMsg =
  | { type: 'init'; zones: Zone[] }
  | { type: 'solve'; id: number; stations: Station[]; lines: Line[] };

let zi: ZoneIndex | null = null;

self.onmessage = (e: MessageEvent<InMsg>) => {
  const m = e.data;
  if (m.type === 'init') {
    zi = buildZoneIndex(m.zones);
    self.postMessage({ type: 'ready' });
  } else if (zi) {
    self.postMessage({
      type: 'result',
      id: m.id,
      result: solve(zi, m.stations, m.lines)
    });
  }
};
