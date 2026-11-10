import { ratio, type Money } from '@/game/economy';

export const pct = (v: number) => `${Math.round(v * 100)}%`;
export const num = (v: number) => Math.round(v).toLocaleString();
export const ratioColor = (m: Money | undefined) => {
  const r = m ? ratio(m) : null;
  return r === null ? undefined : r >= 1 ? '#16a34a' : '#dc2626';
};
export const ratioText = (m: Money | undefined) => {
  const r = m ? ratio(m) : null;
  return r === null ? '–' : pct(r);
};
export const share = (part: number | undefined, whole: number | undefined) =>
  part === undefined || !whole ? '–' : pct(part / whole);

export const one = (v: number) => v.toFixed(1);
export const pct1 = (v: number) => `${(v * 100).toFixed(1)}%`;
export const wan = (v: number) => `${(v / 10000).toFixed(1)} 萬`;
