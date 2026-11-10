import { PLATFORM_OUTER } from './station';

/** 站體寬度：兩側月台外緣之間 */
const STATION_WIDTH = PLATFORM_OUTER * 2;
/** 高架站可懸挑在人行道上方的距離（每側，公尺）；假設值 */
const OVERHANG = 2.5;
/** 可設站、可走高架軌道的最小路寬：站體扣掉兩側懸挑 */
export const MIN_ROAD_WIDTH = STATION_WIDTH - 2 * OVERHANG;

/** 納入考慮的道路等級；國道、快速道路與匝道不可設站，也不納入自動規劃 */
const CLASSES = new Set(['primary', 'secondary', 'tertiary']);

/**
 * 設站與自動規劃共用的道路條件：只看估計路寬 w（由 OSM 車道數估計，見 scripts/road_width.py），
 * 沒有估到路寬的路段視為不明、不可用。等級只用來排除國道與快速道路。
 */
export const roadUsable = (c: string, w: number | undefined) =>
  CLASSES.has(c) && w !== undefined && w >= MIN_ROAD_WIDTH;
