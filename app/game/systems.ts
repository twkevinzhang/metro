import { HOURLY_A, HOURLY_B } from './hourlyProfile';
import type { SystemId } from './types';

export const SYSTEMS: Record<
  SystemId,
  { label: string; speedKmh: number; dwellMin: number; carLen: number }
> = {
  heavy: { label: '高運量', speedKmh: 35, dwellMin: 1.0, carLen: 20 },
  medium: { label: '中運量', speedKmh: 28, dwellMin: 0.8, carLen: 17 }
};

/** 編組節數的範圍；4 節以上為高運量，3 節以下為中運量 */
export const MIN_CARS = 1;
export const MAX_CARS = 6;
export const HEAVY_MIN_CARS = 4;
export const DEFAULT_CARS = 6;
export const CAR_CAPACITY = 300;
export const CAR_GAP = 1.2;

export const systemOfCars = (cars: number): SystemId =>
  cars >= HEAVY_MIN_CARS ? 'heavy' : 'medium';
export const systemLabel = (cars: number) =>
  `${SYSTEMS[systemOfCars(cars)].label} ${cars} 節`;

/** 各節車廂長度（公尺）與編組車身全長 */
export const carLen = (cars: number) => SYSTEMS[systemOfCars(cars)].carLen;
export const trainLen = (cars: number) =>
  cars * carLen(cars) + (cars - 1) * CAR_GAP;
/** 月台長度（公尺），略長於編組車身 */
export const platformLen = (cars: number) => trainLen(cars) + 8;

/** 新路線的顏色：刻意取淺色，載客率細線在空車時與底色同色，載客率升高時才由深淺顯現 */
export const LINE_COLORS = [
  '#60a5fa',
  '#f87171',
  '#4ade80',
  '#fb923c',
  '#c084fc',
  '#22d3ee'
];

export const MAX_TRAINS = 40;

/** 每日營運時數與尖峰時段（整點起算）；尖峰以外以離峰比例減班 */
export const SERVICE_HOURS = 18;
export const PEAK_HOURS = [7, 8, 17, 18];
export const trainFactor = (hour: number, offPeak: number) =>
  PEAK_HOURS.includes(Math.floor(hour) % 24) ? 1 : offPeak;
/** 全日營運分鐘換算成尖峰等效分鐘 */
export const serviceMinutes = (offPeak: number) =>
  (PEAK_HOURS.length + (SERVICE_HOURS - PEAK_HOURS.length) * offPeak) * 60;
export const TURNAROUND_MIN = 3;
/**
 * 同向列車的最短發車間隔（分）：終點站折返要佔用月台 TURNAROUND_MIN，
 * 後一班不能在前一班離開之前進站，再留 0.5 分的安全間隔。
 */
export const MIN_HEADWAY_MIN = TURNAROUND_MIN + 0.5;
/** 一個往返週期內最多能排幾班車而不追撞 */
export const maxTrains = (roundTripMin: number) =>
  Math.max(1, Math.floor(roundTripMin / MIN_HEADWAY_MIN));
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

/** perSec：每個真實秒推進的遊戲分鐘數。10× 是一秒十秒，60× 是一秒一分鐘 */
export const SPEEDS = [
  { label: '10×', perSec: 1 / 6 },
  { label: '60×', perSec: 1 }
];
/** 預設倍速：60× */
export const DEFAULT_SPEED = 1;
