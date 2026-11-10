import { CAR_GAP, carLen, platformLen } from './systems';

import { DECK_HALF_AT_STATION, ISLAND_HALF } from './tracks';

/**
 * 站體：兩條軌道在站內張開，中間是一座島式月台（見 tracks.ts）。
 * 距離皆為離路線中線的側向公尺數；月台兩半各自以正值計。
 */
export { ISLAND_HALF };
/** 乘客上車前走到的位置：月台邊緣、列車旁 */
export const DOOR_LATERAL = ISLAND_HALF - 0.25;

/** 等車格位的最小間距，大於畫面上點的直徑，點才不會疊在一起 */
const CELL_SPACING = 2.3;
/** 島式月台每半邊的等車排數與離中心線的距離（邊緣先填）；月台寬 5.5 m，只容得下兩排 */
const PLATFORM_ROWS = [2.35, 1.0];
const CELL_ROW_STEP = 2.1;
/** 月台排滿後向外延伸的列數：站在橋面外側地面的腹地 */
const CELL_ROWS_TOTAL = 8;
const CELL_ROWS_ON_PLATFORM = PLATFORM_ROWS.length;

export type Cell = { along: number; lateral: number; onPlatform: boolean };

/** 各節車廂的車門位置：相對於車站中心的沿軌距離 */
export function doorOffsets(cars: number): number[] {
  const len = carLen(cars);
  return Array.from(
    { length: cars },
    (_, k) => (k - (cars - 1) / 2) * (len + CAR_GAP)
  );
}

const cache = new Map<number, Cell[]>();

/**
 * 單側的等車格位（島式月台的一半，或橋面外側地面），依「靠近車門」排序：先填滿車門附近、
 * 靠月台邊緣的格子，人多時才向兩端與外側擴散。lateral 為正值（離路線中線的距離）。
 */
export function waitingCells(cars: number): Cell[] {
  const hit = cache.get(cars);
  if (hit) return hit;
  const half = platformLen(cars) / 2 - 3;
  const doors = doorOffsets(cars);
  const cells: (Cell & { priority: number })[] = [];
  for (let r = 0; r < CELL_ROWS_TOTAL; r++) {
    const lateral =
      r < CELL_ROWS_ON_PLATFORM
        ? PLATFORM_ROWS[r]
        : DECK_HALF_AT_STATION +
          1 +
          (r - CELL_ROWS_ON_PLATFORM) * CELL_ROW_STEP;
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
  cache.set(cars, cells);
  return cells;
}
