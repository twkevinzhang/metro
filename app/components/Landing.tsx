import { useEffect, useRef, useState } from 'react';
import { ArrowRight, RotateCcw, Trash2 } from 'lucide-react';
import { cn } from '@/lib/utils';
import { play } from '@/lib/audio';
import { mapView } from '@/game/mapView';
import { readSlots, removeSlot, slotData, type Summary } from '@/game/save';
import { Tap } from './Saves';
import { num, pct } from './format';

type Entry = {
  id: string;
  name: string;
  savedAt: number;
  summary: Summary | null;
  /** 存檔時的視角地點；背景以此為中心展示 3D */
  place: { lon: number; lat: number; zoom: number } | null;
};

const stamp = (ms: number) => {
  const d = new Date(ms);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getMonth() + 1)}/${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
};

function entries(): Entry[] {
  const list: Entry[] = [];
  for (const s of readSlots()) {
    const data = slotData(s);
    if (data)
      list.push({
        id: s.id,
        name: s.name,
        savedAt: s.savedAt,
        summary: data.summary,
        place: data.camera && {
          lon: data.camera.center[0],
          lat: data.camera.center[1],
          zoom: data.camera.zoom
        }
      });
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
  onOpen: (id: string) => void;
  /** 建立新存檔並進入；失敗回傳 false */
  onNew: () => boolean;
}) {
  const [list, setList] = useState(entries);
  const [picked, setPicked] = useState(list[0]?.id ?? null);
  const [failed, setFailed] = useState(false);
  const timer = useRef(0);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const current = list.find(e => e.id === picked) ?? list[0] ?? null;
  const lon = current?.place?.lon;
  const lat = current?.place?.lat;
  const zoom = current?.place?.zoom;
  // 背景展示選中存檔的視角地點；沒有存檔或沒有視角時回到台北車站
  useEffect(() => {
    mapView.focus(
      lon === undefined || lat === undefined || zoom === undefined
        ? null
        : { center: [lon, lat], zoom }
    );
  }, [lon, lat, zoom]);
  const create = () => {
    if (props.onNew()) return;
    setFailed(true);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setFailed(false), 2000);
  };

  return (
    <div className="pointer-events-none absolute inset-0 z-10 flex">
      <div className="pointer-events-auto flex h-full w-full max-w-md flex-col gap-3 p-4 sm:p-6">
        <h1 className="text-3xl font-black tracking-tight text-slate-900 drop-shadow-[0_1px_0_rgba(255,255,255,0.8)]">
          opencity 捷運規劃
        </h1>

        <div className="-mx-1 flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto px-1 py-1">
          {list.map(e => (
            <div
              key={e.id}
              role="button"
              tabIndex={0}
              onClick={() => setPicked(e.id)}
              onKeyDown={k => k.key === 'Enter' && setPicked(e.id)}
              className={cn(
                'cursor-pointer rounded-3xl bg-white/95 p-4 text-left shadow-md transition-all active:scale-[0.99]',
                e.id === picked
                  ? 'border-[3px] border-slate-900'
                  : 'border-[3px] border-transparent opacity-80 hover:opacity-100'
              )}
            >
              <div className="flex items-baseline justify-between gap-3">
                <span className="truncate text-2xl font-black text-slate-900">
                  {e.name}
                </span>
                <span className="flex shrink-0 items-center gap-2">
                  <span className="text-sm text-slate-500 tabular-nums">
                    {stamp(e.savedAt)}
                  </span>
                  <span onClick={k => k.stopPropagation()}>
                    <Tap
                      danger
                      aria="刪除"
                      label={<Trash2 />}
                      confirm="確定"
                      onConfirm={() => {
                        play('delete');
                        removeSlot(e.id);
                        setList(entries());
                      }}
                    />
                  </span>
                </span>
              </div>
              <Figures s={e.summary} />
            </div>
          ))}
        </div>

        <div className="flex gap-3">
          {current && (
            <button
              onClick={() => props.onOpen(current.id)}
              className="flex h-14 flex-1 items-center justify-between overflow-hidden rounded-2xl bg-white pl-5 text-lg font-black text-slate-900 shadow-lg active:translate-y-px"
            >
              繼續
              <span className="flex h-full w-14 items-center justify-center bg-slate-900 text-white [&_svg]:size-6">
                <ArrowRight />
              </span>
            </button>
          )}
          <button
            onClick={create}
            className={cn(
              'flex h-14 items-center justify-between overflow-hidden rounded-2xl bg-white pl-5 text-lg font-black text-slate-900 shadow-lg active:translate-y-px',
              current ? 'w-44' : 'flex-1'
            )}
          >
            {failed ? '無法建立' : current ? '新遊戲' : '開始新遊戲'}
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

export function NotFound(props: { onHome: () => void }) {
  return (
    <div className="pointer-events-none absolute inset-0 z-10 flex">
      <div className="pointer-events-auto flex h-full w-full max-w-md flex-col justify-end gap-3 p-4 sm:p-6">
        <h1 className="text-3xl font-black tracking-tight text-slate-900 drop-shadow-[0_1px_0_rgba(255,255,255,0.8)]">
          找不到存檔
        </h1>
        <button
          onClick={props.onHome}
          className="flex h-14 items-center justify-between overflow-hidden rounded-2xl bg-white pl-5 text-lg font-black text-slate-900 shadow-lg active:translate-y-px"
        >
          回首頁
          <span className="flex h-full w-14 items-center justify-center bg-slate-900 text-white [&_svg]:size-6">
            <ArrowRight />
          </span>
        </button>
      </div>
    </div>
  );
}
