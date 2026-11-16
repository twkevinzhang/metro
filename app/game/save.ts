import { version as APP_VERSION } from '../../package.json';
import { DEFAULT_CONSTRAINTS, type Constraints } from './constraints';
import type { Camera } from './mapView';
import { EMPTY_STATE, type GameState } from './state';
import { DEFAULT_SPEED, SPEEDS } from './systems';

/** 存檔卡片上的四個數字；路網還沒跑完模擬時為 null */
export type Summary = {
  riders: number;
  /** 0–1 */
  share: number;
  ratio: number | null;
  quality: number | null;
};

/** 存檔內容：路網與當下的畫面設定（音樂、音效是裝置偏好，不在其中） */
export type SaveData = {
  game: GameState;
  minutes: number;
  speed: number;
  constraints: Constraints;
  landmarks: boolean;
  trees: boolean;
  camera: Camera | null;
  summary: Summary | null;
};

export type SaveRecord = {
  /** 存檔當下的遊戲版本 */
  v: string;
  savedAt: number;
  data: SaveData;
};

export type Slot = SaveRecord & { id: string; name: string };

export const MAX_SLOTS = 20;

const AUTO_KEY = 'metro.save.auto';
const SLOTS_KEY = 'metro.save.slots';

// 專案由 opencity 改名為 metro：把舊鍵搬到新鍵，既有存檔與偏好不遺失
if (typeof localStorage !== 'undefined') {
  try {
    for (let i = localStorage.length - 1; i >= 0; i--) {
      const old = localStorage.key(i);
      if (!old?.startsWith('opencity.')) continue;
      const next = `metro.${old.slice('opencity.'.length)}`;
      if (localStorage.getItem(next) === null) {
        localStorage.setItem(next, localStorage.getItem(old)!);
      }
      localStorage.removeItem(old);
    }
  } catch {
    // 儲存空間不可用時略過
  }
}

/** 主版號相同才相容；小版本與修補版的存檔一律保留 */
const major = (v: string) => v.split('.')[0];
const compatible = (v: unknown): v is string =>
  typeof v === 'string' && major(v) === major(APP_VERSION);

function read(key: string): unknown {
  try {
    const raw = localStorage.getItem(key);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

function write(key: string, value: unknown | null): boolean {
  try {
    if (value === null) localStorage.removeItem(key);
    else localStorage.setItem(key, JSON.stringify(value));
    return true;
  } catch {
    return false;
  }
}

const num = (v: unknown, fallback: number) =>
  typeof v === 'number' && Number.isFinite(v) ? v : fallback;

const flag = (v: unknown) => v !== false;

function summary(v: unknown): Summary | null {
  const o = v as Partial<Summary> | null;
  if (!o || typeof o.riders !== 'number' || typeof o.share !== 'number')
    return null;
  return {
    riders: o.riders,
    share: o.share,
    ratio: typeof o.ratio === 'number' ? o.ratio : null,
    quality: typeof o.quality === 'number' ? o.quality : null
  };
}

function camera(c: unknown): Camera | null {
  const o = c as Partial<Camera> | null;
  if (
    !o ||
    !Array.isArray(o.center) ||
    o.center.length !== 2 ||
    !o.center.every(x => typeof x === 'number' && Number.isFinite(x))
  )
    return null;
  return {
    center: [o.center[0], o.center[1]],
    zoom: num(o.zoom, 12),
    bearing: num(o.bearing, 0),
    pitch: num(o.pitch, 0)
  };
}

/**
 * 讀檔時補齊缺少的欄位：之後的小版本新增設定時，舊存檔以預設值補上。
 * 若某次小更新必須改動既有欄位的意義，在這裡依 record.v 轉換。
 */
function normalize(rec: SaveRecord): SaveData | null {
  const d = rec.data as Partial<SaveData> | undefined;
  const g = d?.game as Partial<GameState> | undefined;
  if (!g || !Array.isArray(g.stations) || !Array.isArray(g.lines)) return null;
  return {
    game: {
      ...EMPTY_STATE,
      ...g,
      stations: g.stations,
      lines: g.lines,
      routes: g.routes ?? {}
    },
    minutes: num(d?.minutes, 6 * 60),
    speed: SPEEDS[num(d?.speed, -1)] ? (d!.speed as number) : DEFAULT_SPEED,
    constraints: { ...DEFAULT_CONSTRAINTS, ...d?.constraints },
    landmarks: flag(d?.landmarks),
    trees: flag(d?.trees),
    camera: camera(d?.camera),
    summary: summary(d?.summary)
  };
}

function records(raw: unknown): Slot[] {
  return Array.isArray(raw)
    ? raw.filter(s => s && typeof s.id === 'string' && compatible(s.v))
    : [];
}

/** 啟動時呼叫：主版號不同的存檔直接移除；舊版的單一自動存檔轉成一般存檔 */
export function purgeIncompatible() {
  const raw = read(SLOTS_KEY);
  const kept = records(raw);
  const auto = read(AUTO_KEY) as SaveRecord | null;
  if (auto && compatible(auto.v) && kept.length < MAX_SLOTS)
    kept.push({ id: newId(), name: '自動存檔', ...auto });
  if (auto) write(AUTO_KEY, null);
  if (auto || (Array.isArray(raw) && kept.length !== raw.length))
    write(SLOTS_KEY, kept);
}

const newId = () =>
  `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

export const record = (data: SaveData): SaveRecord => ({
  v: APP_VERSION,
  savedAt: Date.now(),
  data
});

export const readSlots = (): Slot[] => records(read(SLOTS_KEY));

export function slotData(slot: Slot): SaveData | null {
  return normalize(slot);
}

export function readSlot(
  id: string
): { name: string; savedAt: number; data: SaveData } | null {
  const slot = readSlots().find(s => s.id === id);
  const data = slot && normalize(slot);
  return slot && data ? { name: slot.name, savedAt: slot.savedAt, data } : null;
}

/** 新增存檔並回傳編號，已滿或空間不足時回傳 null */
export function addSlot(name: string, data: SaveData): string | null {
  const slots = readSlots();
  if (slots.length >= MAX_SLOTS) return null;
  const id = newId();
  return write(SLOTS_KEY, [...slots, { id, name, ...record(data) }])
    ? id
    : null;
}

/** 把目前內容寫回既有存檔，名稱不變 */
export function overwriteSlot(id: string, data: SaveData): boolean {
  return write(
    SLOTS_KEY,
    readSlots().map(s => (s.id === id ? { ...s, ...record(data) } : s))
  );
}

export const removeSlot = (id: string) =>
  write(
    SLOTS_KEY,
    readSlots().filter(s => s.id !== id)
  );

/** 新遊戲的初始內容 */
export const blankSave = (
  constraints: Constraints,
  landmarks: boolean,
  trees: boolean
): SaveData => ({
  game: EMPTY_STATE,
  minutes: 6 * 60,
  speed: DEFAULT_SPEED,
  constraints,
  landmarks,
  trees,
  camera: null,
  summary: null
});
