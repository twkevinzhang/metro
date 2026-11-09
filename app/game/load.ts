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
