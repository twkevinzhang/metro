import { useEffect, useRef, useState, type ReactNode } from 'react';
import { ChevronLeft, Plus, RefreshCw, Trash2 } from 'lucide-react';
import { cn } from '@/lib/utils';
import { play } from '@/lib/audio';
import {
  MAX_SLOTS,
  addSlot,
  overwriteSlot,
  readAuto,
  readSlots,
  removeSlot,
  slotData,
  type SaveData
} from '@/game/save';

const stamp = (ms: number) => {
  const d = new Date(ms);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getMonth() + 1)}/${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
};

/** 二次確認按鈕：第一次點擊變成確認字樣，3 秒內再點一次才執行 */
function Tap(props: {
  label: ReactNode;
  confirm: string;
  danger?: boolean;
  aria?: string;
  disabled?: boolean;
  onConfirm: () => void;
}) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(false), 3000);
    return () => clearTimeout(t);
  }, [armed]);
  return (
    <button
      aria-label={props.aria}
      disabled={props.disabled}
      onClick={() => {
        if (!armed) return setArmed(true);
        setArmed(false);
        props.onConfirm();
      }}
      onBlur={() => setArmed(false)}
      className={cn(
        'flex h-9 min-w-14 items-center justify-center rounded-xl border px-3 text-sm font-semibold shadow-sm active:translate-y-px disabled:opacity-40 [&_svg]:size-4',
        armed
          ? 'border-red-600 bg-red-600 text-white'
          : cn(
              'border-slate-200 bg-white',
              props.danger ? 'text-red-600' : 'text-slate-800'
            )
      )}
    >
      {armed ? props.confirm : props.label}
    </button>
  );
}

export function SavesPage(props: {
  snapshot: () => SaveData;
  onLoad: (d: SaveData) => void;
  onBack: () => void;
}) {
  const { snapshot, onLoad, onBack } = props;
  const [slots, setSlots] = useState(readSlots);
  const [auto, setAuto] = useState(readAuto);
  const [naming, setNaming] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  const failTimer = useRef(0);
  const refresh = () => {
    setSlots(readSlots());
    setAuto(readAuto());
  };
  const fail = () => {
    setFailed(true);
    window.clearTimeout(failTimer.current);
    failTimer.current = window.setTimeout(() => setFailed(false), 2000);
  };
  useEffect(() => () => window.clearTimeout(failTimer.current), []);

  const create = () => {
    const name = (naming ?? '').trim();
    if (!name) return;
    if (addSlot(name, snapshot())) {
      play('done');
      setNaming(null);
      refresh();
    } else fail();
  };

  return (
    <div className="flex flex-col gap-2">
      <button
        onClick={onBack}
        className="flex items-center gap-1 self-start rounded-lg py-1 pr-2 text-sm font-semibold text-slate-600 active:bg-slate-100 [&_svg]:size-5"
      >
        <ChevronLeft />
        存檔
      </button>

      {auto && (
        <div className="flex items-center gap-2 rounded-xl border border-slate-200 px-3 py-2">
          <RefreshCw className="size-4 text-slate-400" />
          <span className="flex-1 font-semibold">自動存檔</span>
          <span className="text-sm text-slate-500 tabular-nums">
            {stamp(auto.savedAt)}
          </span>
          <Tap
            label="讀取"
            confirm="確定"
            onConfirm={() => onLoad(auto.data)}
          />
        </div>
      )}

      {slots.map(s => {
        const data = slotData(s);
        return (
          <div
            key={s.id}
            className="flex flex-wrap items-center gap-2 rounded-xl border border-slate-200 px-3 py-2"
          >
            <span className="min-w-0 flex-1 truncate font-semibold">
              {s.name}
            </span>
            <span className="text-sm text-slate-500 tabular-nums">
              {stamp(s.savedAt)}
            </span>
            <Tap
              label="讀取"
              confirm="確定"
              disabled={!data}
              onConfirm={() => data && onLoad(data)}
            />
            <Tap
              label="覆蓋"
              confirm="確定"
              onConfirm={() => {
                if (overwriteSlot(s.id, snapshot())) {
                  play('done');
                  refresh();
                } else fail();
              }}
            />
            <Tap
              danger
              aria="刪除"
              label={<Trash2 />}
              confirm="確定"
              onConfirm={() => {
                play('delete');
                removeSlot(s.id);
                refresh();
              }}
            />
          </div>
        );
      })}

      {naming === null ? (
        <button
          disabled={slots.length >= MAX_SLOTS}
          onClick={() => setNaming(`存檔 ${slots.length + 1}`)}
          className="flex items-center justify-center gap-2 rounded-xl border border-dashed border-slate-300 px-3 py-2.5 font-semibold text-slate-700 hover:bg-slate-50 active:bg-slate-100 disabled:opacity-40 [&_svg]:size-5"
        >
          <Plus />
          {failed ? '無法儲存' : '新存檔'}
          <span className="ml-auto text-sm font-normal text-slate-500 tabular-nums">
            {slots.length}/{MAX_SLOTS}
          </span>
        </button>
      ) : (
        <form
          className="flex gap-2"
          onSubmit={e => {
            e.preventDefault();
            create();
          }}
        >
          <input
            autoFocus
            value={naming}
            maxLength={20}
            onFocus={e => e.currentTarget.select()}
            onChange={e => setNaming(e.target.value)}
            onKeyDown={e => e.key === 'Escape' && setNaming(null)}
            aria-label="存檔名稱"
            className="h-10 min-w-0 flex-1 rounded-xl border border-slate-300 px-3 font-semibold outline-none focus:border-slate-900"
          />
          <button
            type="submit"
            className="h-10 rounded-xl bg-slate-900 px-4 text-sm font-semibold text-white active:translate-y-px"
          >
            {failed ? '失敗' : '儲存'}
          </button>
        </form>
      )}
    </div>
  );
}
