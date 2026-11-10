import { useMemo, useState } from 'react';
import { ArrowRight, RotateCcw } from 'lucide-react';
import { cn } from '@/lib/utils';
import {
  readAuto,
  readSlots,
  slotData,
  type SaveData,
  type Summary
} from '@/game/save';
import { num, pct } from './format';

type Entry = {
  id: string;
  name: string;
  savedAt: number;
  data: SaveData;
};

const stamp = (ms: number) => {
  const d = new Date(ms);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getMonth() + 1)}/${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
};

function entries(): Entry[] {
  const auto = readAuto();
  const list: Entry[] = auto
    ? [{ id: 'auto', name: '自動存檔', savedAt: auto.savedAt, data: auto.data }]
    : [];
  for (const s of readSlots()) {
    const data = slotData(s);
    if (data) list.push({ id: s.id, name: s.name, savedAt: s.savedAt, data });
  }
  return list.sort((a, b) => b.savedAt - a.savedAt);
}

function Figures({ s }: { s: Summary | null }) {
  const cells: [string, string][] = [
    ['日運量', s ? num(s.riders) : '–'],
    ['佔有率', s ? `${(s.share * 100).toFixed(1)}%` : '–'],
    ['收支比', s?.ratio != null ? pct(s.ratio) : '–'],
    ['品質分', s?.quality != null ? String(s.quality) : '–']
  ];
  return (
    <div className="mt-3 grid grid-cols-4 gap-2 border-t border-slate-200 pt-3">
      {cells.map(([label, value]) => (
        <div key={label}>
          <div className="text-xs text-slate-500">{label}</div>
          <div className="text-lg font-bold tabular-nums text-slate-900">
            {value}
          </div>
        </div>
      ))}
    </div>
  );
}

export function Landing(props: {
  onContinue: (d: SaveData) => void;
  onNew: () => void;
}) {
  const list = useMemo(() => entries(), []);
  const [picked, setPicked] = useState(list[0]?.id ?? null);
  const current = list.find(e => e.id === picked) ?? null;

  return (
    <div className="pointer-events-none absolute inset-0 z-10 flex">
      <div className="pointer-events-auto flex h-full w-full max-w-md flex-col gap-3 p-4 sm:p-6">
        <h1 className="text-3xl font-black tracking-tight text-slate-900 drop-shadow-[0_1px_0_rgba(255,255,255,0.8)]">
          opencity 捷運規劃
        </h1>

        <div className="-mx-1 flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto px-1 py-1">
          {list.map(e => (
            <button
              key={e.id}
              onClick={() => setPicked(e.id)}
              className={cn(
                'rounded-3xl bg-white/95 p-4 text-left shadow-md transition-all active:scale-[0.99]',
                e.id === picked
                  ? 'border-[3px] border-slate-900'
                  : 'border-[3px] border-transparent opacity-80 hover:opacity-100'
              )}
            >
              <div className="flex items-baseline justify-between gap-3">
                <span className="truncate text-2xl font-black text-slate-900">
                  {e.name}
                </span>
                <span className="shrink-0 text-sm text-slate-500 tabular-nums">
                  {stamp(e.savedAt)}
                </span>
              </div>
              <Figures s={e.data.summary} />
            </button>
          ))}
        </div>

        <div className="flex gap-3">
          {current && (
            <button
              onClick={() => props.onContinue(current.data)}
              className="flex h-14 flex-1 items-center justify-between overflow-hidden rounded-2xl bg-white pl-5 text-lg font-black text-slate-900 shadow-lg active:translate-y-px"
            >
              繼續
              <span className="flex h-full w-14 items-center justify-center bg-slate-900 text-white [&_svg]:size-6">
                <ArrowRight />
              </span>
            </button>
          )}
          <button
            onClick={props.onNew}
            className={cn(
              'flex h-14 items-center justify-between overflow-hidden rounded-2xl bg-white pl-5 text-lg font-black text-slate-900 shadow-lg active:translate-y-px',
              current ? 'w-44' : 'flex-1'
            )}
          >
            {current ? '新遊戲' : '開始新遊戲'}
            <span
              className={cn(
                'flex h-full w-14 items-center justify-center [&_svg]:size-6',
                current
                  ? 'bg-slate-200 text-slate-700'
                  : 'bg-slate-900 text-white'
              )}
            >
              {current ? <RotateCcw /> : <ArrowRight />}
            </span>
          </button>
        </div>
      </div>
    </div>
  );
}
