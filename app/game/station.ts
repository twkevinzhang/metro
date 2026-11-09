import { CAR_GAP, CONSIST, PLATFORM_LEN } from './systems';
import type { SystemId } from './types';

/**
 * 站體：軌道在中央走廊，兩側各有一條側月台。
 * 距離皆為離軌道中線的側向公尺數。
 */
export const PLATFORM_INNER = 5.2;
export const PLATFORM_OUTER = 12.5;
export const PLATFORM_CENTER = (PLATFORM_INNER + PLATFORM_OUTER) / 2;
export const PLATFORM_HALF = (PLATFORM_OUTER - PLATFORM_INNER) / 2;
/** 乘客上車前走到的位置：緊貼月台內緣、列車旁 */
export const DOOR_LATERAL = PLATFORM_INNER - 0.9;

/** 等車格位的最小間距，大於畫面上點的直徑，點才不會疊在一起 */
const CELL_SPACING = 2.3;
const CELL_ROW_STEP = 2.1;
const CELL_ROWS_ON_PLATFORM = 3;
/** 月台排滿後向外延伸的列數（站在月台外的腹地） */
const CELL_ROWS_TOTAL = 8;

export type Cell = { along: number; lateral: number; onPlatform: boolean };

/** 各節車廂的車門位置：相對於車站中心的沿軌距離 */
export function doorOffsets(system: SystemId): number[] {
  const { cars, len } = CONSIST[system];
  return Array.from(
    { length: cars },
    (_, k) => (k - (cars - 1) / 2) * (len + CAR_GAP)
  );
}

const cache = new Map<SystemId, Cell[]>();

/**
 * 單側月台的等車格位，依「靠近車門」排序：先填滿車門附近、靠內緣的格子，
 * 人多時才向兩端與外側擴散。lateral 為正值（離軌道中線的距離）。
 */
export function waitingCells(system: SystemId): Cell[] {
  const hit = cache.get(system);
  if (hit) return hit;
  const half = PLATFORM_LEN[system] / 2 - 3;
  const doors = doorOffsets(system);
  const cells: (Cell & { priority: number })[] = [];
  for (let r = 0; r < CELL_ROWS_TOTAL; r++) {
    const lateral = PLATFORM_INNER + 1.2 + r * CELL_ROW_STEP;
    for (let a = -half; a <= half + 1e-6; a += CELL_SPACING) {
      const nearest = Math.min(...doors.map(d => Math.abs(d - a)));
      const outside = r >= CELL_ROWS_ON_PLATFORM ? 30 + r * 6 : 0;
      cells.push({
        along: a,
        lateral,
        onPlatform: r < CELL_ROWS_ON_PLATFORM,
        priority: nearest + r * 5 + outside
      });
    }
  }
  cells.sort((x, y) => x.priority - y.priority);
  cache.set(system, cells);
  return cells;
}
