import { useSyncExternalStore } from 'react';

/**
 * 地圖目前的方位角與傾斜角（度）。拖動地圖時每一格都會更新，
 * 所以放在 React 之外，只讓訂閱它的小元件（指北針）重畫。
 */
export type MapView = { bearing: number; pitch: number };

let view: MapView = { bearing: 0, pitch: 0 };
let reset: (() => void) | null = null;
const subs = new Set<() => void>();

export const mapView = {
  set(next: MapView) {
    if (
      Math.abs(next.bearing - view.bearing) < 0.05 &&
      Math.abs(next.pitch - view.pitch) < 0.05
    )
      return;
    view = next;
    subs.forEach(f => f());
  },
  /** 註冊「回到平面與正北」的動作，由地圖提供 */
  setReset(fn: (() => void) | null) {
    reset = fn;
  },
  reset() {
    reset?.();
  }
};

export const useMapView = () =>
  useSyncExternalStore(
    cb => {
      subs.add(cb);
      return () => {
        subs.delete(cb);
      };
    },
    () => view,
    () => view
  );
