import type { FilterSpecification } from 'maplibre-gl';

/** 可設站、可走高架軌道的最小路寬（公尺）；使用者指定，相當於 4 車道 × 3.5 m */
export const MIN_ROAD_WIDTH = 14;

/** 納入考慮的道路等級；國道、快速道路與匝道不可設站，也不納入自動規劃 */
const CLASSES = new Set(['primary', 'secondary', 'tertiary']);

/**
 * 設站與自動規劃共用的道路條件：只看估計路寬 w（由 OSM 車道數估計，見 scripts/road_width.py），
 * 沒有估到路寬的路段視為不明、不可用。等級只用來排除國道與快速道路。
 */
export const roadUsable = (c: string, w: number | undefined) =>
  CLASSES.has(c) && w !== undefined && w >= MIN_ROAD_WIDTH;

/** roadUsable 的 maplibre 圖層 filter 版本，讓 worker 過濾，主執行緒不必處理整份路網；缺 w 視為 0 */
export const ROAD_USABLE_FILTER = [
  'all',
  ['in', ['get', 'c'], ['literal', [...CLASSES]]],
  ['>=', ['to-number', ['get', 'w'], 0], MIN_ROAD_WIDTH]
] as FilterSpecification;
