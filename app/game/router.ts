import type { RouteReq, RouteRes } from '../workers/route.worker';
import type { XY } from './path';

/** 路徑規劃 Worker 的呼叫端；一個實例對應一個 Worker */
export class Router {
  private worker = new Worker(
    new URL('../workers/route.worker.ts', import.meta.url),
    { type: 'module' }
  );
  private pending = new Map<number, (pts: XY[] | null) => void>();
  private seq = 0;

  constructor() {
    this.worker.onmessage = (e: MessageEvent<RouteRes>) => {
      this.pending.get(e.data.id)?.(e.data.pts);
      this.pending.delete(e.data.id);
    };
  }

  /** 沿道路從 a 到 b 的中繼點；找不到可行路線時為 null */
  route(a: XY, b: XY, free: RouteReq['free']): Promise<XY[] | null> {
    const id = ++this.seq;
    return new Promise(resolve => {
      this.pending.set(id, resolve);
      this.worker.postMessage({ id, a, b, free } satisfies RouteReq);
    });
  }

  dispose() {
    this.worker.terminate();
    this.pending.clear();
  }
}
