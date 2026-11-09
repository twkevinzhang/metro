import { toXY } from './geo';
import { hourWeights } from './load';
import type { XY } from './path';
import { trainArrivals, type LinePath } from './trains';

/** 一個點代表的乘客數 */
export const PAX_PER_DOT = 10;
const WALK_M_PER_MIN = 75; // 4.5 km/h
/** 每班車在一個車站最多帶走容量的這個比例（沿線其他站也要用掉座位） */
const BOARD_SHARE = 0.5;
const QUEUE_COLS = 6;
const QUEUE_GAP = 3.2;
const QUEUE_OFFSET = 18;
const SETTLE_MIN = 0.5;
const MAX_STEP_MIN = 1;

/** 由里走到車站的街道路徑（平面座標，公尺） */
export type Route = {
  wp: number;
  wj: number;
  len: number;
  xy: Float64Array;
  cum: Float64Array;
  acc: number;
};

export type RouteInput = {
  wp: number;
  wj: number;
  len: number;
  /** 經緯度交錯 */
  pts: Float64Array;
};

const WALK = 0;
const SETTLE = 1;
const WAIT = 2;
const GONE = 3;

type Dot = {
  sid: number;
  route: Route;
  s: number;
  seg: number;
  speed: number;
  ox: number;
  oy: number;
  state: number;
  slot: number;
  progress: number;
  x: number;
  y: number;
  fromX: number;
  fromY: number;
};

export type Frame = { p: XY; u: XY };

export function toRoute(r: RouteInput): Route {
  const n = r.pts.length / 2;
  const xy = new Float64Array(n * 2);
  const cum = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    const [x, y] = toXY(r.pts[i * 2], r.pts[i * 2 + 1]);
    xy[i * 2] = x;
    xy[i * 2 + 1] = y;
    if (i > 0) {
      cum[i] = cum[i - 1] + Math.hypot(x - xy[i * 2 - 2], y - xy[i * 2 - 1]);
    }
  }
  return { wp: r.wp, wj: r.wj, len: cum[n - 1] || r.len, xy, cum, acc: 0 };
}

export class PassengerSim {
  dots: Dot[] = [];
  private routes = new Map<number, Route[]>();
  private frames = new Map<number, Frame>();
  private paths: LinePath[] = [];
  private board = new Map<number, { a: number; b: number }>();
  private slots = new Map<number, (Dot | null)[]>();
  private order = new Map<number, Dot[]>();
  cap: number;

  constructor(cap = 2000) {
    this.cap = cap;
  }

  setNetwork(frames: Map<number, Frame>, paths: LinePath[]) {
    this.frames = frames;
    this.paths = paths;
    for (const d of this.dots) {
      if (!frames.has(d.sid)) d.state = GONE;
    }
    for (const sid of [...this.slots.keys()]) {
      if (!frames.has(sid)) {
        this.slots.delete(sid);
        this.order.delete(sid);
      }
    }
  }

  setRoutes(sid: number, routes: RouteInput[]) {
    this.routes.set(sid, routes.map(toRoute));
  }

  setBoard(board: Record<number, { a: number; b: number }> | undefined) {
    this.board = new Map(
      Object.entries(board ?? {}).map(([k, v]) => [Number(k), v])
    );
  }

  /**
   * 推進 dtMin 模擬分鐘；tNow 為時鐘（當日分鐘），列車進站時刻以同一個時鐘計算，
   * 所以乘客上車會與畫面上看到的列車對得上。
   */
  step(dtMin: number, tNow: number) {
    const dt = Math.min(Math.max(dtMin, 0), MAX_STEP_MIN);
    if (dt > 0) {
      this.spawn(dt, tNow / 60);
      this.advance(dt);
      this.boardTrains(tNow - dt, tNow);
    }
    if (this.dots.some(d => d.state === GONE)) {
      this.dots = this.dots.filter(d => d.state !== GONE);
    }
  }

  private spawn(dt: number, hour: number) {
    const { a, b } = hourWeights(hour);
    for (const [sid, routes] of this.routes) {
      const frame = this.frames.get(sid);
      const board = this.board.get(sid);
      if (!frame || !board) continue;
      for (const r of routes) {
        const perMin =
          (a * board.a * r.wp + b * board.b * r.wj) / 60 / PAX_PER_DOT;
        r.acc += perMin * dt;
        let guard = 0;
        while (r.acc >= 1 && guard++ < 50) {
          r.acc -= 1;
          if (this.dots.length >= this.cap) break;
          this.dots.push({
            sid,
            route: r,
            s: Math.random() * r.len * 0.5,
            seg: 0,
            speed: WALK_M_PER_MIN * (0.85 + Math.random() * 0.3),
            ox: (Math.random() - 0.5) * 4,
            oy: (Math.random() - 0.5) * 4,
            state: WALK,
            slot: -1,
            progress: 0,
            x: 0,
            y: 0,
            fromX: 0,
            fromY: 0
          });
          this.place(this.dots[this.dots.length - 1]);
        }
      }
    }
  }

  private place(d: Dot) {
    const { xy, cum, len } = d.route;
    const s = Math.min(d.s, len);
    let i = d.seg;
    while (i < cum.length - 2 && s > cum[i + 1]) i++;
    d.seg = i;
    const seg = cum[i + 1] - cum[i] || 1;
    const f = Math.min(1, Math.max(0, (s - cum[i]) / seg));
    d.x = xy[i * 2] + (xy[i * 2 + 2] - xy[i * 2]) * f + d.ox;
    d.y = xy[i * 2 + 1] + (xy[i * 2 + 3] - xy[i * 2 + 1]) * f + d.oy;
  }

  private slotPos(sid: number, slot: number): XY {
    const f = this.frames.get(sid)!;
    const nx = -f.u[1];
    const ny = f.u[0];
    const col = slot % QUEUE_COLS;
    const row = Math.floor(slot / QUEUE_COLS);
    const along = (col - (QUEUE_COLS - 1) / 2) * QUEUE_GAP;
    const out = QUEUE_OFFSET + row * QUEUE_GAP;
    return [
      f.p[0] + f.u[0] * along + nx * out,
      f.p[1] + f.u[1] * along + ny * out
    ];
  }

  private advance(dt: number) {
    for (const d of this.dots) {
      if (d.state === WALK) {
        d.s += d.speed * dt;
        if (d.s >= d.route.len) {
          const slots = this.slots.get(d.sid) ?? [];
          let k = slots.indexOf(null);
          if (k < 0) k = slots.length;
          slots[k] = d;
          this.slots.set(d.sid, slots);
          const q = this.order.get(d.sid) ?? [];
          q.push(d);
          this.order.set(d.sid, q);
          d.slot = k;
          d.state = SETTLE;
          d.fromX = d.x;
          d.fromY = d.y;
          d.progress = 0;
        } else {
          this.place(d);
        }
      } else if (d.state === SETTLE) {
        d.progress += dt / SETTLE_MIN;
        const [tx, ty] = this.slotPos(d.sid, d.slot);
        const f = Math.min(1, d.progress);
        d.x = d.fromX + (tx - d.fromX) * f;
        d.y = d.fromY + (ty - d.fromY) * f;
        if (d.progress >= 1) d.state = WAIT;
      }
    }
  }

  private boardTrains(t0: number, t1: number) {
    for (const ev of trainArrivals(this.paths, t0, t1)) {
      const q = this.order.get(ev.stationId);
      if (!q || !q.length) continue;
      const n = Math.min(
        q.length,
        Math.max(1, Math.floor((ev.capacity * BOARD_SHARE) / PAX_PER_DOT))
      );
      const slots = this.slots.get(ev.stationId);
      for (const d of q.splice(0, n)) {
        d.state = GONE;
        if (slots && slots[d.slot] === d) slots[d.slot] = null;
      }
    }
  }
}
