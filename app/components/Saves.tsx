import { useEffect, useRef, useState, type ReactNode } from 'react';
import { ChevronLeft, Plus, Trash2 } from 'lucide-react';
import { cn } from '@/lib/utils';
import { play } from '@/lib/audio';
import {
  MAX_SLOTS,
  addSlot,
  readSlots,
  removeSlot,
  type SaveData
} from '@/game/save';

const stamp = (ms: number) => {
  const d = new Date(ms);
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(d.getMonth() + 1)}/${p(d.getDate())} ${p(d.getHours())}:${p(d.getMinutes())}`;
};

/** 二次確認按鈕：第一次點擊變成確認字樣，3 秒內再點一次才執行 */
export function Tap(props: {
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
  /** 目前遊玩中的存檔；持續自動存入，所以不能讀取或刪除 */
  currentId: string;
  snapshot: () => SaveData;
  onOpen: (id: string) => void;
  onBack: () => void;
}) {
  const { currentId, snapshot, onOpen, onBack } = props;
  const [slots, setSlots] = useState(readSlots);
  const [naming, setNaming] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  const failTimer = useRef(0);
  const refresh = () => setSlots(readSlots());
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

      {slots.map(s => {
        const here = s.id === currentId;
        return (
          <div
            key={s.id}
            className={cn(
              'flex flex-wrap items-center gap-2 rounded-xl border px-3 py-2',
              here ? 'border-slate-900' : 'border-slate-200'
            )}
          >
            <span className="min-w-0 flex-1 truncate font-semibold">
              {s.name}
            </span>
            <span className="text-sm text-slate-500 tabular-nums">
              {stamp(s.savedAt)}
            </span>
            {!here && (
              <>
                <Tap
                  label="讀取"
                  confirm="確定"
                  onConfirm={() => onOpen(s.id)}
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
              </>
            )}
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
          {failed ? '無法儲存' : '另存副本'}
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
