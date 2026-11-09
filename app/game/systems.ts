import type { SystemId } from './types';

export const SYSTEMS: Record<
  SystemId,
  { label: string; capacity: number; speedKmh: number; dwellMin: number }
> = {
  heavy: { label: '高運量 6 節', capacity: 1800, speedKmh: 35, dwellMin: 0.5 },
  medium: { label: '中運量 2 節', capacity: 600, speedKmh: 28, dwellMin: 0.4 }
};

export const LINE_COLORS = [
  '#2563eb',
  '#dc2626',
  '#16a34a',
  '#ea580c',
  '#9333ea',
  '#0891b2'
];

export const MAX_TRAINS = 40;
export const TURNAROUND_MIN = 3;
export const STATION_SNAP_M = 250;
export const AUTO_STATION_SPACING_M = 1100;
export const MIN_STATION_SPACING_M = 350;

// 乘客指派參數
export const ACCESS_RADIUS_M = 1000;
export const WALK_KMH = 4.5;
export const WALK_DETOUR = 1.3;
export const TRIPS_PER_PERSON = 1.8;
export const GRAVITY_KM = 8;
export const MIN_TRANSIT_KM = 0.8;
export const CAR_BASE_MIN = 6;
export const CAR_MIN_PER_KM = 3.25;
export const MODE_SCALE_MIN = 12;
export const MODE_BIAS = -0.3;
export const BOARD_PENALTY_MIN = 1;

const A_RAW = [
  0.2, 0.1, 0.1, 0.2, 0.5, 2, 6, 14, 20, 10, 5, 4, 4, 4, 4, 4, 5, 6, 5, 3, 2,
  1.5, 1, 0.5
];
const B_RAW = [
  0.5, 0.3, 0.2, 0.2, 0.3, 0.5, 1, 2, 3, 3, 3, 4, 4, 4, 4, 5, 8, 13, 16, 11, 7,
  5, 3, 1.5
];
const norm = (a: number[]) => {
  const s = a.reduce((x, y) => x + y, 0);
  return a.map(v => v / s);
};
export const PROFILE_A = norm(A_RAW);
export const PROFILE_B = norm(B_RAW);

export const SPEEDS = [
  { label: '60×', perSec: 1 },
  { label: '240×', perSec: 4 },
  { label: '600×', perSec: 10 }
];
