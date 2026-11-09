import { PROFILE_A, PROFILE_B } from './systems';
import type { LineResult, SegmentLoad } from './types';

function at(profile: number[], hour: number) {
  const h = Math.floor(hour) % 24;
  const f = hour - Math.floor(hour);
  return profile[h] * (1 - f) + profile[(h + 1) % 24] * f;
}

export function hourWeights(hour: number) {
  return { a: at(PROFILE_A, hour), b: at(PROFILE_B, hour) };
}

export function segmentLoadPct(seg: SegmentLoad, cap: number, hour: number) {
  const { a, b } = hourWeights(hour);
  const fwd = a * seg.fwdA + b * seg.bwdA;
  const bwd = a * seg.bwdA + b * seg.fwdA;
  return { fwd: fwd / cap, bwd: bwd / cap };
}

export function linePeak(line: LineResult) {
  let peak = 0;
  for (let h = 0; h < 24; h++) {
    for (const s of line.segments) {
      const { fwd, bwd } = segmentLoadPct(s, line.capPerHour, h);
      peak = Math.max(peak, fwd, bwd);
    }
  }
  return peak;
}

export function lineNow(line: LineResult, hour: number) {
  let m = 0;
  for (const s of line.segments) {
    const { fwd, bwd } = segmentLoadPct(s, line.capPerHour, hour);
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
