import { PROFILE_A, PROFILE_B, trainFactor } from './systems';
import type { LineResult, SegmentLoad } from './types';

/**
 * 時段 h 的值代表 [h, h+1) 整點區間，所以以區間中心（h + 0.5）為節點內插，
 * 這樣 8:30 取到 8 時段的值，8:00 則是 7 與 8 時段的中間。
 */
function at(profile: number[], hour: number) {
  const x = (((hour - 0.5) % 24) + 24) % 24;
  const h = Math.floor(x);
  const f = x - h;
  return profile[h] * (1 - f) + profile[(h + 1) % 24] * f;
}

export function hourWeights(hour: number) {
  return { a: at(PROFILE_A, hour), b: at(PROFILE_B, hour) };
}

/** 區段在時段 hour 的載客率；離峰時運能依路線的離峰比例下降 */
export function segmentLoadPct(
  seg: SegmentLoad,
  offPeak: number,
  hour: number
) {
  const { a, b } = hourWeights(hour);
  const cap = seg.cap * trainFactor(hour, offPeak);
  if (cap <= 0) return { fwd: 0, bwd: 0 };
  const fwd = a * seg.fwdA + b * seg.bwdA;
  const bwd = a * seg.bwdA + b * seg.fwdA;
  return { fwd: fwd / cap, bwd: bwd / cap };
}

export function linePeak(line: LineResult) {
  let peak = 0;
  for (let h = 0; h < 24; h++) peak = Math.max(peak, lineNow(line, h));
  return peak;
}

export function lineNow(line: LineResult, hour: number) {
  let m = 0;
  for (const s of line.segments) {
    const { fwd, bwd } = segmentLoadPct(s, line.offPeak, hour);
    m = Math.max(m, fwd, bwd);
  }
  return m;
}

export function loadColor(pct: number) {
  if (pct < 0.4) return '#22c55e';
  if (pct < 0.7) return '#eab308';
  if (pct < 1) return '#f97316';
  return '#dc2626';
}

const hexToHsl = (hex: string): [number, number, number] => {
  const n = parseInt(hex.slice(1), 16);
  const r = ((n >> 16) & 255) / 255;
  const g = ((n >> 8) & 255) / 255;
  const b = (n & 255) / 255;
  const max = Math.max(r, g, b);
  const min = Math.min(r, g, b);
  const l = (max + min) / 2;
  if (max === min) return [0, 0, l];
  const d = max - min;
  const sat = l > 0.5 ? d / (2 - max - min) : d / (max + min);
  const h =
    max === r
      ? (g - b) / d + (g < b ? 6 : 0)
      : max === g
        ? (b - r) / d + 2
        : (r - g) / d + 4;
  return [h * 60, sat, l];
};

const hslToHex = (h: number, s: number, l: number) => {
  const f = (n: number) => {
    const k = (n + h / 30) % 12;
    const a = s * Math.min(l, 1 - l);
    const v = l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1));
    return Math.round(v * 255)
      .toString(16)
      .padStart(2, '0');
  };
  return `#${f(0)}${f(8)}${f(4)}`;
};

/** 載客率深淺目標：滿載時的明度 */
const FULL_LIGHTNESS = 0.2;

/**
 * 載客率細線的顏色：保留路線色的色相，載客率 0% 時等於路線色（與底下的線色同色，看不出來），
 * 隨載客率升高逐步加深，≥ 100% 最深。
 */
export function loadShade(lineColor: string, pct: number) {
  const [h, s, l] = hexToHsl(lineColor);
  const t = Math.max(0, Math.min(1, pct));
  return hslToHex(h, s, l + (Math.min(l, FULL_LIGHTNESS) - l) * t);
}
