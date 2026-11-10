import { toXY } from './geo';
import { hourWeights } from './load';
import type { XY } from './path';
import { DOOR_LATERAL, waitingCells } from './station';
import { trainArrivals, type LinePath } from './trains';

/** 一個點代表的乘客數的下限與上限；流量小時一點一人，過大時才合併 */
const MAX_PAX_PER_DOT = 60;
/** 平均每位乘客從出現到上車所花的分鐘（步行約 8 分鐘加等車約 3 分鐘） */
const AVG_LIFETIME_MIN = 11;
/** 目標：畫面上的點數不超過上限的這個比例，其餘留給短時間的尖峰波動 */
const FILL_TARGET = 0.7;
const WALK_M_PER_MIN = 75; // 4.5 km/h
/** 每班車在一個車站最多帶走容量的這個比例（沿線其他站也要用掉座位） */
const BOARD_SHARE = 0.5;
/** 走到離車站中心這麼近（公尺）就開始走向等車格位，不再走進軌道走廊 */
const SETTLE_DISTANCE = 16;
const BOARD_WALK_M_PER_MIN = 150;
/** 一次停靠中，乘客依序上車所佔用的停靠時間比例 */
const BOARD_SPAN = 0.7;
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
const BOARD = 4;

type Dot = {
  sid: number;
  route: Route;
  s: number;
  seg: number;
  speed: number;
  ox: number;
  oy: number;
  state: number;
  /** 等車所在的側月台（0 或 1）與格位編號 */
  side: number;
  slot: number;
  progress: number;
  x: number;
  y: number;
  fromX: number;
  fromY: number;
  /** 上車：開始走向車門的時鐘時刻與車門位置 */
  boardAt: number;
  tx: number;
  ty: number;
};

export type Frame = { p: XY; u: XY; len: number; cars: number };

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
  private slots = new Map<number, [(Dot | null)[], (Dot | null)[]]>();
  private order = new Map<number, Dot[]>();
  cap: number;

  /** 目前一個點代表的乘客數，隨總流量動態調整 */
  paxPerDot = 1;

  constructor(cap = 4000) {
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
      this.advance(dt, tNow);
      this.boardTrains(tNow - dt, tNow);
    }
    if (this.dots.some(d => d.state === GONE)) {
      this.dots = this.dots.filter(d => d.state !== GONE);
    }
  }

  private spawn(dt: number, hour: number) {
    const { a, b } = hourWeights(hour);
    // 目前全路網每分鐘上車人數，據此決定一點代表幾人
    let perMinTotal = 0;
    for (const [sid, routes] of this.routes) {
      const board = this.board.get(sid);
      if (!this.frames.has(sid) || !board) continue;
      for (const r of routes) {
        perMinTotal += (a * board.a * r.wp + b * board.b * r.wj) / 60;
      }
    }
    const want = (perMinTotal * AVG_LIFETIME_MIN) / (this.cap * FILL_TARGET);
    this.paxPerDot = Math.min(MAX_PAX_PER_DOT, Math.max(1, Math.ceil(want)));
    for (const [sid, routes] of this.routes) {
      const frame = this.frames.get(sid);
      const board = this.board.get(sid);
      if (!frame || !board) continue;
      for (const r of routes) {
        const perMin =
          (a * board.a * r.wp + b * board.b * r.wj) / 60 / this.paxPerDot;
        r.acc += perMin * dt;
        let guard = 0;
        while (r.acc >= 1 && guard++ < 50) {
          r.acc -= 1;
          if (this.dots.length >= this.cap) break;
          this.dots.push({
            sid,
            route: r,
            // 從里的位置出發，沿街道連續走向車站，才會形成成串的人流
            s: Math.random() * Math.min(25, r.len * 0.1),
            seg: 0,
            speed: WALK_M_PER_MIN * (0.85 + Math.random() * 0.3),
            ox: (Math.random() - 0.5) * 3,
            oy: (Math.random() - 0.5) * 3,
            state: WALK,
            side: 0,
            slot: -1,
            progress: 0,
            x: 0,
            y: 0,
            fromX: 0,
            fromY: 0,
            boardAt: 0,
            tx: 0,
            ty: 0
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

  /** 島式月台上（或橋面外側地面）的等車格位：靠近車門的格子先填，每格以固定雜湊做小幅偏移，避免排成死板的格線 */
  private slotPos(sid: number, side: number, slot: number): XY {
    const f = this.frames.get(sid)!;
    const cells = waitingCells(f.cars);
    const c = cells[Math.min(slot, cells.length - 1)];
    const sign = side === 0 ? 1 : -1;
    const nx = -f.u[1];
    const ny = f.u[0];
    const h1 =
      Math.sin(slot * 12.9898 + sid * 78.233 + side * 3.1) * 43758.5453;
    const h2 = Math.sin(slot * 39.346 + sid * 11.135 + side * 7.7) * 24634.6345;
    const jx = (h1 - Math.floor(h1) - 0.5) * 0.7;
    const jy = (h2 - Math.floor(h2) - 0.5) * 0.7;
    // 超出所有格位後在最外側沿軌道方向繼續排開
    const extra = slot >= cells.length ? (slot - cells.length) * 1.1 : 0;
    const along = c.along + jx + extra;
    const lateral = sign * (c.lateral + jy);
    return [
      f.p[0] + f.u[0] * along + nx * lateral,
      f.p[1] + f.u[1] * along + ny * lateral
    ];
  }

  private advance(dt: number, tNow: number) {
    for (const d of this.dots) {
      if (d.state === BOARD) {
        this.walkToDoor(d, dt, tNow);
      } else if (d.state === WALK) {
        d.s += d.speed * dt;
        if (
          d.s >= Math.max(d.route.len - SETTLE_DISTANCE, d.route.len * 0.85)
        ) {
          const f = this.frames.get(d.sid)!;
          // 從哪一側走來就站哪一側，不穿過軌道走廊與列車
          const cross = f.u[0] * (d.y - f.p[1]) - f.u[1] * (d.x - f.p[0]);
          d.side = cross >= 0 ? 0 : 1;
          const pair = this.slots.get(d.sid) ?? [[], []];
          const slots = pair[d.side];
          let k = slots.indexOf(null);
          if (k < 0) k = slots.length;
          slots[k] = d;
          this.slots.set(d.sid, pair);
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
        const [tx, ty] = this.slotPos(d.sid, d.side, d.slot);
        const f = Math.min(1, d.progress);
        d.x = d.fromX + (tx - d.fromX) * f;
        d.y = d.fromY + (ty - d.fromY) * f;
        if (d.progress >= 1) d.state = WAIT;
      }
    }
  }

  /**
   * 逐一走訪所有點的位置（平面座標）與高度比例：0 在地面、1 在高架月台；
   * 走向月台的過程（SETTLE）依進度逐漸升高，等車與上車的乘客都在月台上。
   */
  forEachDot(cb: (x: number, y: number, level: number) => void) {
    for (const d of this.dots) {
      let level = 0;
      if (d.state === SETTLE || d.state === WAIT || d.state === BOARD) {
        // 月台排滿後溢出的人站在月台外的地面，不在月台高度
        const f = this.frames.get(d.sid);
        const cell = f ? waitingCells(f.cars)[d.slot] : undefined;
        const up = cell ? cell.onPlatform : false;
        level = up ? (d.state === SETTLE ? Math.min(1, d.progress) : 1) : 0;
      }
      cb(d.x, d.y, level);
    }
  }

  /** 排隊的乘客依序走向車門，到了就上車 */
  private walkToDoor(d: Dot, dt: number, tNow: number) {
    if (tNow < d.boardAt) return;
    const dx = d.tx - d.x;
    const dy = d.ty - d.y;
    const dist = Math.hypot(dx, dy);
    const step = BOARD_WALK_M_PER_MIN * dt;
    if (dist <= Math.max(step, 0.4)) {
      d.state = GONE;
      const pair = this.slots.get(d.sid);
      if (pair && pair[d.side][d.slot] === d) pair[d.side][d.slot] = null;
    } else {
      d.x += (dx / dist) * step;
      d.y += (dy / dist) * step;
    }
  }

  /**
   * 列車停穩後，依排隊順序（先到先上）讓乘客在停靠時間內逐一走向各節車廂的車門。
   * 每班車帶走的人數上限是容量的一半，其餘留給沿線其他站。
   */
  private boardTrains(t0: number, t1: number) {
    for (const ev of trainArrivals(this.paths, t0, t1)) {
      const q = this.order.get(ev.stationId);
      const frame = this.frames.get(ev.stationId);
      if (!q || !q.length || !frame) continue;
      const nMax = Math.max(
        1,
        Math.floor((ev.capacity * BOARD_SHARE) / this.paxPerDot)
      );
      const picks = q.splice(0, Math.min(q.length, nMax));
      const gap = (ev.dwell * BOARD_SPAN) / picks.length;
      const nx = -frame.u[1];
      const ny = frame.u[0];
      // 島式月台：不論乘客站在哪一半，都走到列車所在軌道那一側的月台邊緣上車。
      // 該路徑的行進方向可能與車站座標系相反，所以用切線內積換算左右。
      const lane =
        ev.side * (ev.u[0] * frame.u[0] + ev.u[1] * frame.u[1] >= 0 ? 1 : -1);
      picks.forEach((d, i) => {
        // 走到離自己最近的車門，不必橫越整個月台
        const along =
          (d.x - frame.p[0]) * frame.u[0] + (d.y - frame.p[1]) * frame.u[1];
        let door = ev.doors[0];
        for (const x of ev.doors) {
          if (Math.abs(x - along) < Math.abs(door - along)) door = x;
        }
        d.state = BOARD;
        d.boardAt = ev.t + 0.05 + i * gap;
        d.tx = frame.p[0] + frame.u[0] * door + nx * lane * DOOR_LATERAL;
        d.ty = frame.p[1] + frame.u[1] * door + ny * lane * DOOR_LATERAL;
      });
    }
  }
}
