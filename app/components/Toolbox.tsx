import { useEffect, useRef, useState, type ReactNode } from 'react';
import {
  Check,
  ChevronRight,
  Minus,
  Move,
  Pencil,
  Plus,
  Redo2,
  RotateCcw,
  Route,
  Settings2,
  Spline,
  Trash2,
  TrendingUp,
  Undo2,
  X,
  ChartColumn
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { cn } from '@/lib/utils';
import { SYSTEMS } from '@/game/systems';
import { lineNow, linePeak, loadColor } from '@/game/load';
import { ratio, type Economy, type Money } from '@/game/economy';
import type { Action } from '@/game/state';
import type { Line, SimResult, Station, SystemId } from '@/game/types';
import type { Mode, Selection } from '@/game/ui';
import { Excavator } from './Excavator';

const pct = (v: number) => `${Math.round(v * 100)}%`;
const num = (v: number) => Math.round(v).toLocaleString();
const ratioColor = (m: Money | undefined) => {
  const r = m ? ratio(m) : null;
  return r === null ? undefined : r >= 1 ? '#16a34a' : '#dc2626';
};
const ratioText = (m: Money | undefined) => {
  const r = m ? ratio(m) : null;
  return r === null ? '–' : pct(r);
};
const share = (part: number | undefined, whole: number | undefined) =>
  part === undefined || !whole ? '–' : pct(part / whole);

export type ToolboxProps = {
  stations: Station[];
  lines: Line[];
  result: SimResult | null;
  economy: Economy | null;
  hour: number;
  mode: Mode;
  selection: Selection;
  canUndo: boolean;
  canRedo: boolean;
  tiltDefault: boolean;
  dispatch: (a: Action) => void;
  onSelect: (s: Selection) => void;
  onNewLine: () => void;
  onAddStation: (lineId: number, end: 'auto' | 'head' | 'tail') => void;
  onMoveStation: (stationId: number) => void;
  onRemoveLine: (id: number) => void;
  onRemoveStation: (id: number) => void;
  onSave: () => void;
  onCancel: () => void;
  onTiltDefault: (v: boolean) => void;
  onHeight: (h: number) => void;
};

type TabDef = { id: string; label: string; icon: ReactNode };

/** 資料夾式頁籤：作用中的顯示圖示與文字，其餘只留圖示 */
function Rail(props: {
  tabs: TabDef[];
  value: string;
  onChange: (id: string) => void;
  onClose?: () => void;
}) {
  return (
    <div className="flex items-end justify-between">
      <div className="flex items-end gap-1">
        {props.tabs.map(t => {
          const on = t.id === props.value;
          return (
            <button
              key={t.id}
              onClick={() => props.onChange(t.id)}
              aria-label={t.label}
              className={cn(
                'flex items-center gap-1.5 rounded-t-2xl px-3.5 text-sm font-semibold transition-all [&_svg]:size-5',
                on
                  ? 'h-11 bg-white text-slate-900 shadow-[0_-4px_10px_-6px_rgba(0,0,0,0.25)]'
                  : 'h-9 bg-white/70 text-slate-500 backdrop-blur hover:bg-white/90'
              )}
            >
              {t.icon}
              {on && t.label}
            </button>
          );
        })}
      </div>
      {props.onClose && (
        <button
          onClick={props.onClose}
          aria-label="關閉"
          className="mb-0 flex h-9 w-11 items-center justify-center rounded-t-2xl bg-white/70 text-slate-500 backdrop-blur hover:bg-white/90 [&_svg]:size-5"
        >
          <X />
        </button>
      )}
    </div>
  );
}

function Panel({ children }: { children: ReactNode }) {
  return (
    <div className="rounded-2xl rounded-tl-none bg-white p-3 shadow-xl">
      {children}
    </div>
  );
}

function Stat({
  label,
  value,
  color
}: {
  label: string;
  value: string;
  color?: string;
}) {
  return (
    <div className="flex flex-col">
      <span className="text-xl font-semibold tabular-nums" style={{ color }}>
        {value}
      </span>
      <span className="text-xs text-slate-500">{label}</span>
    </div>
  );
}

/** 二次確認：第一次點擊後按鈕原位變成「確定」，3 秒內再點一次才執行 */
function ConfirmButton(props: {
  label: string;
  confirmLabel: string;
  icon: ReactNode;
  onConfirm: () => void;
}) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return;
    const t = setTimeout(() => setArmed(false), 3000);
    return () => clearTimeout(t);
  }, [armed]);
  return (
    <ActionButton
      tone={armed ? 'danger-solid' : 'danger'}
      onClick={() => (armed ? props.onConfirm() : setArmed(true))}
      onBlur={() => setArmed(false)}
      icon={props.icon}
      label={armed ? props.confirmLabel : props.label}
    />
  );
}

function ActionButton(props: {
  icon: ReactNode;
  label: string;
  tone?: 'default' | 'danger' | 'danger-solid';
  disabled?: boolean;
  onClick: () => void;
  onBlur?: () => void;
}) {
  const tone = props.tone ?? 'default';
  return (
    <button
      onClick={props.onClick}
      onBlur={props.onBlur}
      disabled={props.disabled}
      className={cn(
        'flex min-w-0 flex-1 flex-col items-center justify-center gap-1 rounded-xl border px-2 py-2.5 text-sm font-semibold shadow-sm transition-colors active:translate-y-px disabled:opacity-40 [&_svg]:size-5',
        tone === 'default' && 'border-slate-200 bg-white text-slate-800',
        tone === 'danger' && 'border-slate-200 bg-white text-red-600',
        tone === 'danger-solid' && 'border-red-600 bg-red-600 text-white'
      )}
    >
      {props.icon}
      {props.label}
    </button>
  );
}

function Dot({ color, className }: { color: string; className?: string }) {
  return (
    <span
      className={cn('inline-block size-3 shrink-0 rounded-full', className)}
      style={{ background: color }}
    />
  );
}

function useLineStats(
  line: Line | undefined,
  result: SimResult | null,
  hour: number
) {
  const lr = line ? result?.lines.find(r => r.lineId === line.id) : undefined;
  return {
    lr,
    peak: lr ? linePeak(lr) : null,
    now: lr ? lineNow(lr, hour) : null
  };
}

// ───────────────────────── 全域 ─────────────────────────

function GlobalPanel(props: ToolboxProps) {
  const { lines, result, hour } = props;
  const [tab, setTab] = useState('ops');
  const tabs: TabDef[] = [
    { id: 'ops', label: '營運', icon: <TrendingUp /> },
    { id: 'lines', label: '路線', icon: <Route /> },
    { id: 'settings', label: '設定', icon: <Settings2 /> }
  ];
  return (
    <>
      <Rail tabs={tabs} value={tab} onChange={setTab} />
      <Panel>
        {tab === 'ops' &&
          (result && result.transitTrips > 0 ? (
            <div className="flex flex-col gap-3">
              <div className="flex gap-6">
                <Stat label="日運量" value={num(result.transitTrips)} />
                <Stat
                  label="運具占比"
                  value={`${((result.transitTrips / result.totalTrips) * 100).toFixed(2)}%`}
                />
                <Stat
                  label="收支比"
                  value={ratioText(props.economy?.total)}
                  color={ratioColor(props.economy?.total)}
                />
              </div>
              <div className="flex flex-col gap-2">
                {result.lines.map(r => {
                  const l = lines.find(x => x.id === r.lineId);
                  if (!l) return null;
                  const now = lineNow(r, hour);
                  return (
                    <div
                      key={r.lineId}
                      className="flex items-center gap-3 text-sm"
                    >
                      <span className="flex w-20 items-center gap-2 font-medium">
                        <Dot color={l.color} />
                        {l.name}
                      </span>
                      <div className="h-2 flex-1 overflow-hidden rounded-full bg-slate-100">
                        <div
                          className="h-full rounded-full"
                          style={{
                            width: `${Math.min(100, now * 100)}%`,
                            background: loadColor(now)
                          }}
                        />
                      </div>
                      <span className="w-12 text-right tabular-nums">
                        {pct(now)}
                      </span>
                      <span
                        className="w-14 text-right font-semibold tabular-nums"
                        style={{
                          color: ratioColor(props.economy?.lines.get(l.id))
                        }}
                      >
                        {ratioText(props.economy?.lines.get(l.id))}
                      </span>
                    </div>
                  );
                })}
              </div>
            </div>
          ) : (
            <div className="h-14" />
          ))}
        {tab === 'lines' && (
          <div className="flex min-h-14 flex-col gap-1.5">
            {lines.map(l => {
              const lr = result?.lines.find(r => r.lineId === l.id);
              const peak = lr ? linePeak(lr) : null;
              return (
                <button
                  key={l.id}
                  onClick={() => props.onSelect({ kind: 'line', id: l.id })}
                  className="flex items-center gap-3 rounded-xl border border-slate-200 px-3 py-2.5 text-left active:bg-slate-50"
                >
                  <Dot color={l.color} className="size-4" />
                  <span className="flex-1 font-semibold">{l.name}</span>
                  <span className="text-sm text-slate-500 tabular-nums">
                    {l.stationIds.length} 站
                  </span>
                  <span
                    className="w-12 text-right text-sm font-semibold tabular-nums"
                    style={{
                      color: peak === null ? undefined : loadColor(peak)
                    }}
                  >
                    {peak === null ? '–' : pct(peak)}
                  </span>
                  <ChevronRight className="size-4 text-slate-400" />
                </button>
              );
            })}
          </div>
        )}
        {tab === 'settings' && (
          <div className="flex gap-2">
            <ActionButton
              tone={props.tiltDefault ? 'default' : 'default'}
              icon={<Spline />}
              label={props.tiltDefault ? '預設 3D：開' : '預設 3D：關'}
              onClick={() => props.onTiltDefault(!props.tiltDefault)}
            />
            <ConfirmButton
              label="重新開始"
              confirmLabel="確定重來"
              icon={<RotateCcw />}
              onConfirm={() => props.dispatch({ type: 'reset' })}
            />
          </div>
        )}
      </Panel>
    </>
  );
}

// ───────────────────────── 車站 ─────────────────────────

function StationPanel(props: ToolboxProps & { stationId: number }) {
  const { stationId, stations, lines, result } = props;
  const st = stations.find(s => s.id === stationId);
  const through = lines.filter(l => l.stationIds.includes(stationId));
  const [tab, setTab] = useState('ops');
  const [renaming, setRenaming] = useState<string | null>(null);
  const [choosing, setChoosing] = useState(false);
  if (!st) return null;

  const ends = through.flatMap((l): { line: Line; end: 'head' | 'tail' }[] => {
    if (l.stationIds[0] === stationId) return [{ line: l, end: 'head' }];
    if (l.stationIds[l.stationIds.length - 1] === stationId)
      return [{ line: l, end: 'tail' }];
    return [];
  });
  const board = result?.stationBoard[stationId];
  const m = props.economy?.stations.get(stationId);
  const tabs: TabDef[] = [
    { id: 'ops', label: '車站營運', icon: <ChartColumn /> },
    { id: 'lines', label: '車站路線', icon: <Route /> }
  ];

  const header = (
    <div className="mb-3 flex items-center gap-2">
      <span className="flex items-center -space-x-1">
        {through.map(l => (
          <Dot
            key={l.id}
            color={l.color}
            className="size-4 ring-2 ring-white"
          />
        ))}
      </span>
      <span className="text-lg font-bold">{st.name}</span>
    </div>
  );

  return (
    <>
      <Rail
        tabs={tabs}
        value={tab}
        onChange={setTab}
        onClose={() => props.onSelect({ kind: 'none' })}
      />
      <Panel>
        {header}
        {tab === 'ops' && (
          <div className="flex gap-6">
            <Stat
              label="日運量"
              value={result ? num(result.stationEntries[stationId] ?? 0) : '–'}
            />
            <Stat label="早間進站" value={board ? num(board.a) : '–'} />
            <Stat
              label="票收佔比"
              value={share(m?.revenue, props.economy?.total.revenue)}
            />
            <Stat
              label="成本佔比"
              value={share(m?.cost, props.economy?.total.cost)}
            />
          </div>
        )}
        {tab === 'lines' && (
          <div className="flex flex-col gap-3">
            <div className="flex flex-col gap-1.5">
              {through.map(l => (
                <button
                  key={l.id}
                  onClick={() => props.onSelect({ kind: 'line', id: l.id })}
                  className="flex items-center gap-3 rounded-xl border border-slate-200 px-3 py-2.5 text-left active:bg-slate-50"
                >
                  <Dot color={l.color} className="size-4" />
                  <span className="flex-1 font-semibold">{l.name}</span>
                  <span className="text-sm text-slate-500">
                    {SYSTEMS[l.system].label}
                  </span>
                  <ChevronRight className="size-4 text-slate-400" />
                </button>
              ))}
            </div>
            {renaming !== null ? (
              <form
                className="flex items-center gap-2"
                onSubmit={e => {
                  e.preventDefault();
                  props.dispatch({
                    type: 'renameStation',
                    id: stationId,
                    name: renaming
                  });
                  setRenaming(null);
                }}
              >
                <input
                  autoFocus
                  value={renaming}
                  onChange={e => setRenaming(e.target.value)}
                  maxLength={12}
                  className="h-11 min-w-0 flex-1 rounded-xl border border-slate-300 px-3 text-base font-semibold outline-none focus:border-slate-900"
                />
                <Button type="submit" size="icon-lg" aria-label="確認">
                  <Check />
                </Button>
                <Button
                  type="button"
                  size="icon-lg"
                  variant="outline"
                  aria-label="取消"
                  onClick={() => setRenaming(null)}
                >
                  <X />
                </Button>
              </form>
            ) : choosing ? (
              <div className="flex gap-2">
                {ends.map(({ line, end }) => (
                  <ActionButton
                    key={line.id}
                    icon={<Dot color={line.color} className="size-5" />}
                    label={line.name}
                    onClick={() => {
                      setChoosing(false);
                      props.onAddStation(line.id, end);
                    }}
                  />
                ))}
                <ActionButton
                  icon={<X />}
                  label="返回"
                  onClick={() => setChoosing(false)}
                />
              </div>
            ) : (
              <div className="flex gap-2">
                {ends.length > 0 && (
                  <ActionButton
                    icon={<Spline />}
                    label="延伸"
                    onClick={() =>
                      ends.length === 1
                        ? props.onAddStation(ends[0].line.id, ends[0].end)
                        : setChoosing(true)
                    }
                  />
                )}
                <ActionButton
                  icon={<Move />}
                  label="移動"
                  onClick={() => props.onMoveStation(stationId)}
                />
                <ActionButton
                  icon={<Pencil />}
                  label="改名"
                  onClick={() => setRenaming(st.name)}
                />
                <ConfirmButton
                  label="刪除"
                  confirmLabel="確定刪除"
                  icon={<Trash2 />}
                  onConfirm={() => props.onRemoveStation(stationId)}
                />
              </div>
            )}
          </div>
        )}
      </Panel>
    </>
  );
}

// ───────────────────────── 路線 ─────────────────────────

function LinePanel(props: ToolboxProps & { lineId: number }) {
  const { lineId, lines, result, hour, dispatch } = props;
  const line = lines.find(l => l.id === lineId);
  const stats = useLineStats(line, result, hour);
  const [tab, setTab] = useState('ops');
  if (!line) return null;
  const tabs: TabDef[] = [
    { id: 'ops', label: '路線營運', icon: <ChartColumn /> },
    { id: 'settings', label: '路線設定', icon: <Settings2 /> }
  ];
  return (
    <>
      <Rail
        tabs={tabs}
        value={tab}
        onChange={setTab}
        onClose={() => props.onSelect({ kind: 'none' })}
      />
      <Panel>
        <div className="mb-3 flex items-center gap-3">
          <span
            className="flex size-9 items-center justify-center rounded-xl text-lg font-bold text-white shadow"
            style={{ background: line.color }}
          >
            {line.id}
          </span>
          <span className="text-lg font-bold">{line.name}</span>
          <span className="ml-auto text-sm text-slate-500 tabular-nums">
            {line.stationIds.length} 站 ·{' '}
            {stats.lr ? stats.lr.lengthKm.toFixed(1) : '0.0'} 公里
          </span>
        </div>
        {tab === 'ops' && (
          <div className="flex gap-6">
            <Stat
              label="日運量"
              value={stats.lr ? num(stats.lr.dailyRiders) : '–'}
            />
            <Stat
              label="目前載客率"
              value={stats.now === null ? '–' : pct(stats.now)}
              color={stats.now === null ? undefined : loadColor(stats.now)}
            />
            <Stat
              label="尖峰載客率"
              value={stats.peak === null ? '–' : pct(stats.peak)}
              color={stats.peak === null ? undefined : loadColor(stats.peak)}
            />
            <Stat
              label="班距 分"
              value={stats.lr ? stats.lr.headwayMin.toFixed(1) : '–'}
            />
            <Stat
              label="收支比"
              value={ratioText(props.economy?.lines.get(lineId))}
              color={ratioColor(props.economy?.lines.get(lineId))}
            />
          </div>
        )}
        {tab === 'settings' && (
          <div className="flex flex-col gap-3">
            <div className="flex items-center gap-2">
              {(Object.keys(SYSTEMS) as SystemId[]).map(id => (
                <Button
                  key={id}
                  size="lg"
                  variant={line.system === id ? 'default' : 'outline'}
                  onClick={() =>
                    dispatch({ type: 'system', lineId, system: id })
                  }
                >
                  {SYSTEMS[id].label}
                </Button>
              ))}
              <div className="ml-auto flex items-center gap-2">
                <Button
                  size="icon-lg"
                  variant="outline"
                  aria-label="減少列車"
                  onClick={() =>
                    dispatch({ type: 'trains', lineId, delta: -1 })
                  }
                >
                  <Minus />
                </Button>
                <span className="min-w-8 text-center text-xl font-semibold tabular-nums">
                  {line.trains}
                </span>
                <Button
                  size="icon-lg"
                  variant="outline"
                  aria-label="增加列車"
                  onClick={() => dispatch({ type: 'trains', lineId, delta: 1 })}
                >
                  <Plus />
                </Button>
              </div>
            </div>
            <div className="flex gap-2">
              <ActionButton
                icon={<Plus />}
                label="增站"
                onClick={() => props.onAddStation(lineId, 'auto')}
              />
              <ConfirmButton
                label="刪除路線"
                confirmLabel="確定刪除"
                icon={<Trash2 />}
                onConfirm={() => props.onRemoveLine(lineId)}
              />
            </div>
          </div>
        )}
      </Panel>
    </>
  );
}

// ───────────────────────── 編輯模式 ─────────────────────────

function EditBar(props: ToolboxProps) {
  const { mode, lines, stations, canUndo, canRedo, dispatch } = props;
  if (mode.kind === 'browse') return null;
  const line =
    mode.kind === 'moveStation'
      ? undefined
      : lines.find(l => l.id === mode.lineId);
  const station =
    mode.kind === 'moveStation'
      ? stations.find(s => s.id === mode.stationId)
      : undefined;
  const title = line?.name ?? station?.name ?? '';
  const color = line?.color ?? '#475569';
  const icon =
    mode.kind === 'newLine' ? (
      <Excavator className="size-5" />
    ) : mode.kind === 'addStation' ? (
      <Plus className="size-5" />
    ) : (
      <Move className="size-5" />
    );
  const tooFew = mode.kind === 'newLine' && (line?.stationIds.length ?? 0) < 2;
  return (
    <div className="rounded-2xl bg-white p-3 shadow-xl">
      <div className="mb-3 flex items-center gap-2">
        <span
          className="flex size-8 items-center justify-center rounded-lg text-white"
          style={{ background: color }}
        >
          {icon}
        </span>
        <span className="text-lg font-bold">{title}</span>
        {line && (
          <span className="text-sm text-slate-500 tabular-nums">
            {line.stationIds.length} 站
          </span>
        )}
        <div className="ml-auto flex items-center gap-1">
          <Button
            size="icon-lg"
            variant="outline"
            disabled={!canUndo}
            aria-label="復原"
            onClick={() => dispatch({ type: 'undo' })}
          >
            <Undo2 />
          </Button>
          <Button
            size="icon-lg"
            variant="outline"
            disabled={!canRedo}
            aria-label="重做"
            onClick={() => dispatch({ type: 'redo' })}
          >
            <Redo2 />
          </Button>
        </div>
      </div>
      <div className="flex gap-2">
        <ActionButton
          icon={<Check />}
          label="儲存"
          disabled={tooFew}
          onClick={props.onSave}
        />
        <ActionButton icon={<X />} label="放棄" onClick={props.onCancel} />
      </div>
    </div>
  );
}

// ───────────────────────── 外殼 ─────────────────────────

export function Toolbox(props: ToolboxProps) {
  const root = useRef<HTMLDivElement>(null);
  const { onHeight } = props;
  useEffect(() => {
    const el = root.current;
    if (!el) return;
    const ro = new ResizeObserver(() => onHeight(el.offsetHeight));
    ro.observe(el);
    return () => ro.disconnect();
  }, [onHeight]);

  const { mode, selection } = props;
  const editing = mode.kind !== 'browse';
  const key = editing
    ? `edit:${mode.kind}`
    : selection.kind === 'none'
      ? 'global'
      : `${selection.kind}:${selection.id}`;

  return (
    <div className="pointer-events-none absolute inset-x-0 bottom-0">
      <div
        ref={root}
        className="pointer-events-auto relative mx-auto w-full max-w-xl px-3 pb-9"
      >
        {!editing && (
          <button
            onClick={props.onNewLine}
            aria-label="蓋新路線"
            className={cn(
              'absolute right-3 bottom-full mb-3 flex size-14 items-center justify-center rounded-full bg-amber-400 text-slate-900 shadow-xl active:translate-y-px',
              props.lines.length === 0 &&
                'ring-4 ring-amber-300/60 animate-pulse'
            )}
          >
            <Excavator className="size-8" />
          </button>
        )}
        {editing ? (
          <EditBar {...props} />
        ) : selection.kind === 'station' ? (
          <StationPanel key={key} {...props} stationId={selection.id} />
        ) : selection.kind === 'line' ? (
          <LinePanel key={key} {...props} lineId={selection.id} />
        ) : (
          <GlobalPanel key={key} {...props} />
        )}
      </div>
    </div>
  );
}
