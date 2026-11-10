import { useSyncExternalStore } from 'react';

/**
 * 地圖目前的方位角與傾斜角（度）。拖動地圖時每一格都會更新，
 * 所以放在 React 之外，只讓訂閱它的小元件（指北針）重畫。
 */
export type MapView = { bearing: number; pitch: number };

let view: MapView = { bearing: 0, pitch: 0 };
let reset: (() => void) | null = null;
const subs = new Set<() => void>();

/** 存檔用的完整鏡頭 */
export type Camera = {
  center: [number, number];
  zoom: number;
  bearing: number;
  pitch: number;
};

let camera: Camera | null = null;
/** 最近一次要求還原的鏡頭；地圖每次建立時都套用（開發模式的 StrictMode 會建立兩次） */
let restored: Camera | null = null;
/** keepView：只套用位置與縮放，傾斜與方位維持現狀 */
let apply: ((c: Camera, keepView?: boolean) => void) | null = null;
let wantIntro = false;
/** 播放開場動畫並回傳停止環繞的函式；拉近中的動畫不會被中斷 */
let playIntro: (() => () => void) | null = null;
let stopIntro: (() => void) | null = null;

export const mapView = {
  /** 目前鏡頭；地圖還沒回報前回傳要還原的鏡頭 */
  camera: (): Camera | null => camera ?? restored,
  report(c: Camera) {
    camera = c;
  },
  restore(c: Camera) {
    camera = null;
    restored = c;
    // 還在開場畫面時（從 landing 進入），保留開場的傾斜與方位
    apply?.(c, wantIntro);
  },
  /** 由地圖註冊鏡頭套用函式；註冊時若有要還原的鏡頭立即套用 */
  setApply(fn: ((c: Camera, keepView?: boolean) => void) | null) {
    apply = fn;
    if (fn && restored) fn(restored);
  },
  /** 開場動畫：從資料範圍全景拉近到台北車站；地圖尚未建好時，建好後立即播放 */
  intro(on: boolean) {
    wantIntro = on;
    stopIntro?.();
    stopIntro = on ? (playIntro?.() ?? null) : null;
  },
  setIntro(fn: (() => () => void) | null) {
    stopIntro?.();
    stopIntro = null;
    playIntro = fn;
    if (fn && wantIntro) stopIntro = fn();
  },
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
