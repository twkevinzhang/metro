import { HOURLY_A, HOURLY_B } from './hourlyProfile';
import type { SystemId } from './types';

export const SYSTEMS: Record<
  SystemId,
  { label: string; capacity: number; speedKmh: number; dwellMin: number }
> = {
  heavy: { label: '高運量 6 節', capacity: 1800, speedKmh: 35, dwellMin: 1.0 },
  medium: { label: '中運量 2 節', capacity: 600, speedKmh: 28, dwellMin: 0.8 }
};

/** 月台長度（公尺），略長於編組車身：高運量 6 節約 126 m、中運量 2 節約 35 m */
export const PLATFORM_LEN: Record<SystemId, number> = {
  heavy: 134,
  medium: 46
};

/** 各系統的編組：節數與單節長度（公尺） */
export const CONSIST: Record<SystemId, { cars: number; len: number }> = {
  heavy: { cars: 6, len: 20 },
  medium: { cars: 2, len: 17 }
};
export const CAR_GAP = 1.2;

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

/** 各時段上車占全日的比例，取自臺北捷運分時進出站統計（見 hourlyProfile.ts） */
export const PROFILE_A = HOURLY_A;
export const PROFILE_B = HOURLY_B;

export const SPEEDS = [
  { label: '60×', perSec: 1 },
  { label: '240×', perSec: 4 },
  { label: '600×', perSec: 10 }
];
