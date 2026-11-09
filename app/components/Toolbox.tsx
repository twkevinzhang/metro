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
  ChartColumn,
  ChevronDown,
  ChevronLeft,
  ChevronUp,
  GitFork,
  Ellipsis,
  Square,
  SquareCheck
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { cn } from '@/lib/utils';
import {
  PROFILE_A,
  PROFILE_B,
  trainFactor,
  MAX_CARS,
  MIN_CARS,
  SYSTEMS,
  systemLabel,
  systemOfCars
} from '@/game/systems';
import { lineNow, linePeak, loadColor } from '@/game/load';
import { ratio, type Economy, type Money } from '@/game/economy';
import {
  lineStationIds,
  serviceRoute,
  serviceShare,
  serviceSpan,
  serviceTrains,
  terminalTracks,
  type TrackKey
} from '@/game/network';
import type { Action } from '@/game/state';
import type { Line, SimResult, Station } from '@/game/types';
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
  onAddStation: (
    lineId: number,
    track: TrackKey,
    end: 'auto' | 'head' | 'tail'
  ) => void;
  onAddBranch: (lineId: number, stationId: number) => void;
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
  /** 頁籤列右端的浮動按鈕（怪手），貼著面板右上角 */
  fab?: ReactNode;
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
      <div className="flex items-end gap-1">
        {props.fab}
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

type WithFab = { fab: ReactNode };

function GlobalPanel(props: ToolboxProps & WithFab) {
  const { lines, result, hour } = props;
  const [tab, setTab] = useState('ops');
  const tabs: TabDef[] = [
    { id: 'ops', label: '營運', icon: <TrendingUp /> },
    { id: 'lines', label: '路線', icon: <Route /> },
    { id: 'settings', label: '設定', icon: <Settings2 /> }
  ];
  return (
    <>
      <Rail tabs={tabs} value={tab} onChange={setTab} fab={props.fab} />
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
                    {lineStationIds(l).length} 站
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

// ───────────────────────── 車站營運 ─────────────────────────

const CHART_HOURS = Array.from({ length: 18 }, (_, i) => i + 6);

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <div className="mb-4 last:mb-0">
      <div className="mb-1.5 text-sm font-semibold text-slate-500">{title}</div>
      {children}
    </div>
  );
}

function Card(props: {
  label: string;
  color: string;
  children: ReactNode;
  className?: string;
  aside?: string;
}) {
  return (
    <div className={cn('rounded-2xl bg-slate-100 p-3', props.className)}>
      <div className="flex items-baseline justify-between">
        <span className="text-sm font-semibold" style={{ color: props.color }}>
          {props.label}
        </span>
        {props.aside && (
          <span className="text-xs text-slate-500 tabular-nums">
            {props.aside}
          </span>
        )}
      </div>
      {props.children}
    </div>
  );
}

/** 車站營運：摘要、逐時進出站與主要目的站、經過的路線、候車品質 */
function StationOps(
  props: ToolboxProps & {
    stationId: number;
    through: Line[];
    board: { a: number; b: number } | undefined;
    money: Money | undefined;
  }
) {
  const { stationId, stations, through, board, money, result, hour } = props;
  const a = board?.a ?? 0;
  const b = board?.b ?? 0;
  // 進站：住→工作向在早高峰、返程向在晚高峰；出站則相反
  const inflow = (h: number) => a * PROFILE_A[h] + b * PROFILE_B[h];
  const outflow = (h: number) => b * PROFILE_A[h] + a * PROFILE_B[h];
  const top = Math.max(
    1e-9,
    ...CHART_HOURS.map(h => Math.max(inflow(h), outflow(h)))
  );
  const now = Math.floor(hour) % 24;
  const total = (h: number) => inflow(h) + outflow(h);
  const peak = CHART_HOURS.reduce(
    (best, h) => (total(h) > total(best) ? h : best),
    CHART_HOURS[0]
  );
  const morningIn = inflow(7) + inflow(8);
  const morningOut = outflow(7) + outflow(8);

  // 候車：每分鐘進站人數 × 平均候車時間（各線班距合併後的一半）
  const frequency = (h: number) =>
    through.reduce((x, l) => {
      const lr = result?.lines.find(r => r.lineId === l.id);
      return lr?.headwayMin ? x + trainFactor(h, l.offPeak) / lr.headwayMin : x;
    }, 0);
  const waiting = (h: number) => {
    const f = frequency(h);
    return f > 0 ? inflow(h) / 60 / (2 * f) : 0;
  };
  const worst = CHART_HOURS.reduce(
    (best, h) => (waiting(h) > waiting(best) ? h : best),
    CHART_HOURS[0]
  );
  const tapIns = CHART_HOURS.reduce((x, h) => x + inflow(h), 0);
  const avgWait = tapIns
    ? CHART_HOURS.reduce((x, h) => {
        const f = frequency(h);
        return f > 0 ? x + (inflow(h) / tapIns) * (1 / (2 * f)) : x;
      }, 0)
    : 0;

  const transfers = result?.stationTransfers[stationId] ?? 0;
  const dest = result?.stationOD[stationId] ?? [];
  const nameOf = (id: number) => stations.find(s => s.id === id)?.name ?? '';
  const sum = props.economy?.total;
  return (
    <div className="flex flex-col">
      <Section title="摘要">
        <div className="grid grid-cols-2 gap-2">
          <Card label="日運量" color="#047857">
            <div className="mt-1 text-3xl font-bold tabular-nums">
              {result ? num(result.stationEntries[stationId] ?? 0) : '–'}
            </div>
            {morningIn > 0 && (
              <div className="mt-0.5 text-xs text-slate-500 tabular-nums">
                早尖峰進出比 1 : {(morningOut / morningIn).toFixed(1)}
              </div>
            )}
          </Card>
          {through.length > 1 && (
            <Card label="轉乘" color="#047857">
              <div className="mt-1 text-3xl font-bold tabular-nums">
                {num(transfers)}
              </div>
              <div className="mt-0.5 truncate text-xs text-slate-500">
                {through.map(l => l.name).join('・')}
              </div>
            </Card>
          )}
          <Card label="票收佔比" color="#0369a1">
            <div className="mt-1 text-3xl font-bold tabular-nums">
              {share(money?.revenue, sum?.revenue)}
            </div>
          </Card>
          <Card label="成本佔比" color="#0369a1">
            <div className="mt-1 text-3xl font-bold tabular-nums">
              {share(money?.cost, sum?.cost)}
            </div>
          </Card>
        </div>
      </Section>
      <Section title="人流">
        <div className="flex flex-col gap-2">
          <Card
            label="逐時進出站"
            color="#047857"
            aside={tapIns > 0 ? `尖峰 ${peak} 時` : undefined}
          >
            <div className="relative mt-2 h-28">
              <div className="absolute inset-x-0 top-1/2 border-t border-slate-300" />
              <div className="absolute inset-0 flex gap-0.5">
                {CHART_HOURS.map(h => (
                  <div
                    key={h}
                    className={cn(
                      'flex flex-1 flex-col rounded-sm',
                      h === now && 'bg-slate-200'
                    )}
                  >
                    <div className="flex flex-1 items-end">
                      <div
                        className="w-full rounded-t-sm bg-emerald-700"
                        style={{ height: `${(inflow(h) / top) * 100}%` }}
                      />
                    </div>
                    <div className="flex flex-1 items-start">
                      <div
                        className="w-full rounded-b-sm bg-emerald-300"
                        style={{ height: `${(outflow(h) / top) * 100}%` }}
                      />
                    </div>
                  </div>
                ))}
              </div>
            </div>
            <div className="mt-1 flex justify-between text-xs text-slate-500 tabular-nums">
              <span>06</span>
              <span>12</span>
              <span>18</span>
              <span>00</span>
            </div>
            <div className="mt-1.5 flex gap-4 text-xs text-slate-600">
              <span className="flex items-center gap-1.5">
                <span className="size-2 rounded-sm bg-emerald-700" />
                進站
              </span>
              <span className="flex items-center gap-1.5">
                <span className="size-2 rounded-sm bg-emerald-300" />
                出站
              </span>
            </div>
          </Card>
          {dest.length > 0 && (
            <Card label="主要目的站" color="#047857" aside="每日人次">
              <div className="mt-1.5 flex flex-col gap-1.5">
                {dest.map(d => (
                  <div key={d.to} className="flex items-center gap-2">
                    <span className="flex-1 truncate font-semibold">
                      {nameOf(d.to)}
                    </span>
                    <span className="font-bold tabular-nums">
                      {num(d.trips)}
                    </span>
                  </div>
                ))}
              </div>
            </Card>
          )}
        </div>
      </Section>
      <Section title="經過的路線">
        <div className="flex flex-col gap-1.5">
          {through.map(l => {
            const lr = result?.lines.find(r => r.lineId === l.id);
            return (
              <button
                key={l.id}
                onClick={() => props.onSelect({ kind: 'line', id: l.id })}
                className="flex items-center gap-3 rounded-2xl bg-slate-100 px-3 py-3 text-left active:bg-slate-200"
              >
                <Dot color={l.color} className="size-4" />
                <span className="flex-1 font-semibold">{l.name}</span>
                <span className="text-sm text-slate-500 tabular-nums">
                  {lr ? num(lr.dailyRiders) : '–'}
                </span>
                <ChevronRight className="size-4 text-slate-400" />
              </button>
            );
          })}
        </div>
      </Section>
      <Section title="品質分">
        <div className="flex flex-col gap-2">
          <Card
            label="月台滯留"
            color="#b45309"
            aside={`${String(worst).padStart(2, '0')} 時`}
          >
            <div className="mt-1 flex items-baseline gap-1">
              <span className="text-3xl font-bold tabular-nums">
                {num(waiting(worst))}
              </span>
              <span className="text-sm text-slate-500">人</span>
            </div>
          </Card>
          <Card label="月台等候時間" color="#b45309">
            <div className="mt-1 flex items-baseline gap-1">
              <span className="text-3xl font-bold tabular-nums">
                {avgWait.toFixed(1)}
              </span>
              <span className="text-sm text-slate-500">分鐘</span>
            </div>
          </Card>
        </div>
      </Section>
    </div>
  );
}

function StationPanel(props: ToolboxProps & WithFab & { stationId: number }) {
  const { stationId, stations, lines, result } = props;
  const st = stations.find(s => s.id === stationId);
  const through = lines.filter(l => lineStationIds(l).includes(stationId));
  const [tab, setTab] = useState('ops');
  const [renaming, setRenaming] = useState<string | null>(null);
  const [choosing, setChoosing] = useState<Option[] | null>(null);
  if (!st) return null;

  type Option = { line: Line; run: () => void };
  // 端點可延伸；幹線中段可分出支線
  const ends: Option[] = through.flatMap(l =>
    terminalTracks(l, stationId).map(t => ({
      line: l,
      run: () => props.onAddStation(l.id, t.key, t.end)
    }))
  );
  const forks: Option[] = through
    .filter(l => {
      const k = l.stationIds.indexOf(stationId);
      return k > 0 && k < l.stationIds.length - 1;
    })
    .map(l => ({ line: l, run: () => props.onAddBranch(l.id, stationId) }));
  const pick = (opts: Option[]) =>
    opts.length === 1 ? opts[0].run() : setChoosing(opts);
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
        fab={props.fab}
        onClose={() => props.onSelect({ kind: 'none' })}
      />
      <Panel>
        {header}
        {tab === 'ops' && (
          <div className="max-h-[46vh] overflow-y-auto">
            <StationOps {...props} through={through} board={board} money={m} />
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
                    {systemLabel(l.cars)}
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
                {choosing.map((o, i) => (
                  <ActionButton
                    key={i}
                    icon={<Dot color={o.line.color} className="size-5" />}
                    label={o.line.name}
                    onClick={() => {
                      setChoosing(null);
                      o.run();
                    }}
                  />
                ))}
                <ActionButton
                  icon={<X />}
                  label="返回"
                  onClick={() => setChoosing(null)}
                />
              </div>
            ) : (
              <div className="flex gap-2">
                {ends.length > 0 && (
                  <ActionButton
                    icon={<Spline />}
                    label="延伸"
                    onClick={() => pick(ends)}
                  />
                )}
                {forks.length > 0 && (
                  <ActionButton
                    icon={<GitFork />}
                    label="支線"
                    onClick={() => pick(forks)}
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

function LinePanel(props: ToolboxProps & WithFab & { lineId: number }) {
  const { lineId, lines, result, hour } = props;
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
        fab={props.fab}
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
            {lineStationIds(line).length} 站 ·{' '}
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
        {tab === 'settings' && <LineSettings {...props} line={line} />}
      </Panel>
    </>
  );
}

// ───────────────────────── 路線設定 ─────────────────────────

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex min-h-11 items-center gap-3">
      <span className="w-9 shrink-0 text-sm text-slate-500">{label}</span>
      {children}
    </div>
  );
}

function Stepper(props: {
  value: string;
  onMinus: () => void;
  onPlus: () => void;
  label: string;
}) {
  return (
    <div className="flex items-center gap-1.5">
      <Button
        size="icon-lg"
        variant="outline"
        className="rounded-full"
        aria-label={`減少${props.label}`}
        onClick={props.onMinus}
      >
        <Minus />
      </Button>
      <span className="min-w-12 text-center text-lg font-semibold tabular-nums">
        {props.value}
      </span>
      <Button
        size="icon-lg"
        variant="outline"
        className="rounded-full"
        aria-label={`增加${props.label}`}
        onClick={props.onPlus}
      >
        <Plus />
      </Button>
    </div>
  );
}

function SubHeader({ title, onBack }: { title: string; onBack: () => void }) {
  return (
    <div className="mb-2 flex items-center gap-2">
      <Button
        size="icon-lg"
        variant="outline"
        className="rounded-full"
        aria-label="返回"
        onClick={onBack}
      >
        <ChevronLeft />
      </Button>
      <span className="text-base font-bold">{title}</span>
    </div>
  );
}

/** 系統：按鈕顯示目前編組，點開後以滑桿選擇節數 */
function SystemPicker(props: { line: Line; onChange: (cars: number) => void }) {
  const { line } = props;
  const [open, setOpen] = useState(false);
  const root = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const away = (e: PointerEvent) => {
      if (!root.current?.contains(e.target as Node)) setOpen(false);
    };
    const esc = (e: KeyboardEvent) => e.key === 'Escape' && setOpen(false);
    document.addEventListener('pointerdown', away);
    document.addEventListener('keydown', esc);
    return () => {
      document.removeEventListener('pointerdown', away);
      document.removeEventListener('keydown', esc);
    };
  }, [open]);
  return (
    <div ref={root} className="relative">
      <button
        onClick={() => setOpen(o => !o)}
        aria-expanded={open}
        className="flex h-10 items-center gap-2 rounded-full border border-slate-200 bg-white px-4 text-base font-semibold shadow-sm"
      >
        {systemLabel(line.cars)}
        {open ? (
          <ChevronUp className="size-4" />
        ) : (
          <ChevronDown className="size-4" />
        )}
      </button>
      {open && (
        <div className="absolute bottom-full left-0 z-20 mb-2 w-72 rounded-2xl bg-white p-4 shadow-xl">
          <div className="text-center">
            <div
              className="text-2xl font-bold tabular-nums"
              style={{ color: line.color }}
            >
              {line.cars} 節
            </div>
            <div className="text-sm font-semibold text-slate-600">
              {SYSTEMS[systemOfCars(line.cars)].label}
            </div>
          </div>
          <CarSlider
            value={line.cars}
            color={line.color}
            onChange={props.onChange}
          />
        </div>
      )}
    </div>
  );
}

const THUMB = 36;

function CarSlider(props: {
  value: number;
  color: string;
  onChange: (v: number) => void;
}) {
  const ref = useRef<HTMLDivElement>(null);
  const span = MAX_CARS - MIN_CARS;
  const at = (v: number) => (v - MIN_CARS) / span;
  const set = (e: React.PointerEvent) => {
    const r = ref.current!.getBoundingClientRect();
    const f = Math.min(
      1,
      Math.max(0, (e.clientX - r.left - THUMB / 2) / (r.width - THUMB))
    );
    const v = MIN_CARS + Math.round(f * span);
    if (v !== props.value) props.onChange(v);
  };
  const x = (f: number) => `calc(${THUMB / 2}px + (100% - ${THUMB}px) * ${f})`;
  return (
    <div
      ref={ref}
      role="slider"
      aria-label="編組節數"
      aria-valuemin={MIN_CARS}
      aria-valuemax={MAX_CARS}
      aria-valuenow={props.value}
      onPointerDown={e => {
        e.currentTarget.setPointerCapture(e.pointerId);
        set(e);
      }}
      onPointerMove={e => e.buttons && set(e)}
      className="relative mt-3 h-10 cursor-pointer touch-none select-none rounded-full bg-slate-100"
    >
      <div
        className="absolute inset-y-0 left-0 rounded-full"
        style={{ width: x(at(props.value)), background: props.color }}
      />
      {Array.from({ length: span + 1 }, (_, i) => (
        <span
          key={i}
          className="absolute top-1/2 size-1.5 -translate-x-1/2 -translate-y-1/2 rounded-full"
          style={{
            left: x(i / span),
            background: i <= props.value - MIN_CARS ? '#fff' : '#94a3b8'
          }}
        />
      ))}
      <span
        className="absolute top-1/2 -translate-x-1/2 -translate-y-1/2 rounded-full bg-white shadow-md"
        style={{ left: x(at(props.value)), width: THUMB, height: THUMB }}
      />
    </div>
  );
}

type SettingsView =
  | { kind: 'main' }
  | { kind: 'service'; id: number | null }
  | { kind: 'trains' };

function LineSettings(props: ToolboxProps & { line: Line }) {
  const { line, dispatch, result } = props;
  const [view, setView] = useState<SettingsView>({ kind: 'main' });
  const lr = result?.lines.find(r => r.lineId === line.id);
  const back = () => setView({ kind: 'main' });
  if (view.kind === 'service')
    return (
      <ServiceEditor
        key={view.id ?? 'new'}
        {...props}
        serviceId={view.id}
        onBack={back}
      />
    );
  if (view.kind === 'trains') return <TrainConfig {...props} onBack={back} />;
  return (
    <div className="flex flex-col gap-2">
      <Row label="系統">
        <SystemPicker
          line={line}
          onChange={cars => dispatch({ type: 'cars', lineId: line.id, cars })}
        />
      </Row>
      <Row label="區間">
        <div className="flex flex-1 flex-wrap gap-1.5">
          {line.services.map((sv, i) => (
            <button
              key={sv.id}
              disabled={i === 0}
              onClick={() => setView({ kind: 'service', id: sv.id })}
              className="h-9 rounded-full border-2 px-3.5 text-sm font-bold"
              style={
                i === 0
                  ? {
                      background: line.color,
                      borderColor: line.color,
                      color: '#fff'
                    }
                  : { borderColor: line.color, color: line.color }
              }
            >
              {sv.name}
            </button>
          ))}
        </div>
        <Button
          size="icon-lg"
          variant="outline"
          className="rounded-full"
          aria-label="新增區間"
          onClick={() => setView({ kind: 'service', id: null })}
        >
          <Plus />
        </Button>
      </Row>
      <Row label="列車">
        <Stepper
          label="列車"
          value={String(line.trains)}
          onMinus={() =>
            dispatch({ type: 'trains', lineId: line.id, delta: -1 })
          }
          onPlus={() => dispatch({ type: 'trains', lineId: line.id, delta: 1 })}
        />
        <Button
          size="icon-lg"
          variant="outline"
          className="rounded-full"
          aria-label="列車配置"
          onClick={() => setView({ kind: 'trains' })}
        >
          <Ellipsis />
        </Button>
        <span className="ml-auto text-sm text-slate-500 tabular-nums">
          班距{' '}
          <b className="text-slate-900">
            {lr?.headwayMin ? lr.headwayMin.toFixed(1) : '–'}
          </b>{' '}
          分
        </span>
      </Row>
      <div className="mt-1 flex gap-2">
        <ActionButton
          icon={<Plus />}
          label="增站"
          onClick={() => props.onAddStation(line.id, 'trunk', 'auto')}
        />
        <ConfirmButton
          label="刪除路線"
          confirmLabel="確定刪除"
          icon={<Trash2 />}
          onConfirm={() => props.onRemoveLine(line.id)}
        />
      </div>
    </div>
  );
}

/** 區間編輯：選擇行駛路徑（幹線或某條支線）並勾選停靠站 */
function ServiceEditor(
  props: ToolboxProps & {
    line: Line;
    serviceId: number | null;
    onBack: () => void;
  }
) {
  const { line, stations, dispatch, serviceId, onBack } = props;
  const existing = line.services.find(sv => sv.id === serviceId);
  const [branchId, setBranchId] = useState<number | null>(
    existing?.branchId ?? null
  );
  const route = serviceRoute(line, { ...line.services[0], branchId });
  const [stops, setStops] = useState<Set<number>>(
    () =>
      new Set(
        existing && existing.stops !== 'all'
          ? existing.stops
          : serviceRoute(line, { ...line.services[0], branchId })
      )
  );
  const name = (id: number) => stations.find(s => s.id === id)?.name ?? '';
  const branch = line.branches.find(b => b.id === branchId);
  const chosen = route.filter(id => stops.has(id));
  const toggle = (id: number) =>
    setStops(prev => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  const done = () => {
    const draft = {
      name: existing?.name ?? `區間 ${line.services.length}`,
      branchId,
      stops: chosen
    };
    dispatch(
      existing
        ? {
            type: 'updateService',
            lineId: line.id,
            serviceId: existing.id,
            draft
          }
        : { type: 'addService', lineId: line.id, draft }
    );
    onBack();
  };
  return (
    <div className="flex flex-col gap-2">
      <SubHeader title={existing?.name ?? '區間'} onBack={onBack} />
      {line.branches.length > 0 && (
        <div className="flex flex-wrap gap-1.5">
          {[null, ...line.branches.map(b => b.id)].map((id, i) => (
            <Button
              key={id ?? 'trunk'}
              className="rounded-full"
              variant={branchId === id ? 'default' : 'outline'}
              onClick={() => {
                setBranchId(id);
                setStops(
                  new Set(
                    serviceRoute(line, { ...line.services[0], branchId: id })
                  )
                );
              }}
            >
              {i === 0 ? '幹線' : `支線 ${i}`}
            </Button>
          ))}
        </div>
      )}
      <div className="max-h-56 overflow-y-auto rounded-xl border border-slate-200">
        {route.map(id => {
          const on = stops.has(id);
          return (
            <button
              key={id}
              onClick={() => toggle(id)}
              className="flex w-full items-center gap-3 border-b border-slate-100 px-3 py-2.5 text-left last:border-b-0 [&_svg]:size-6"
            >
              {on ? (
                <SquareCheck style={{ color: line.color }} />
              ) : (
                <Square className="text-slate-300" />
              )}
              <span className={cn('font-semibold', !on && 'text-slate-400')}>
                {name(id)}
              </span>
            </button>
          );
        })}
      </div>
      <div className="flex gap-2">
        {branch && (
          <ActionButton
            icon={<GitFork />}
            label="只跑支線"
            onClick={() =>
              setStops(new Set([branch.fromStationId, ...branch.stationIds]))
            }
          />
        )}
        <ActionButton
          icon={<Check />}
          label="完成"
          disabled={chosen.length < 2}
          onClick={done}
        />
        {existing ? (
          <ConfirmButton
            label="刪除"
            confirmLabel="確定刪除"
            icon={<Trash2 />}
            onConfirm={() => {
              dispatch({
                type: 'removeService',
                lineId: line.id,
                serviceId: existing.id
              });
              onBack();
            }}
          />
        ) : (
          <ActionButton icon={<X />} label="取消" onClick={onBack} />
        )}
      </div>
    </div>
  );
}

/** 列車配置：尖峰列車數、離峰比例、各區間分配 */
function TrainConfig(props: ToolboxProps & { line: Line; onBack: () => void }) {
  const { line, stations, result, dispatch, onBack } = props;
  const lr = result?.lines.find(r => r.lineId === line.id);
  const name = (id: number | undefined) =>
    stations.find(s => s.id === id)?.name ?? '';
  const offTrains = Math.round(line.trains * line.offPeak);
  const offHeadway =
    lr?.headwayMin && line.offPeak > 0 ? lr.headwayMin / line.offPeak : null;
  const headway = (v: number | null | undefined) =>
    v ? `班距 ${v.toFixed(1)} 分` : '';
  return (
    <div className="flex flex-col gap-1">
      <SubHeader title="列車配置" onBack={onBack} />
      <div className="flex min-h-12 items-center gap-3">
        <span className="flex-1 font-semibold">尖峰列車</span>
        <Stepper
          label="尖峰列車"
          value={String(line.trains)}
          onMinus={() =>
            dispatch({ type: 'trains', lineId: line.id, delta: -1 })
          }
          onPlus={() => dispatch({ type: 'trains', lineId: line.id, delta: 1 })}
        />
        <span className="w-24 text-right text-sm tabular-nums text-slate-500">
          {headway(lr?.headwayMin)}
        </span>
      </div>
      <div className="flex min-h-12 items-center gap-3">
        <span className="flex-1 font-semibold">離峰比例</span>
        <Stepper
          label="離峰比例"
          value={pct(line.offPeak)}
          onMinus={() =>
            dispatch({ type: 'offPeak', lineId: line.id, delta: -1 })
          }
          onPlus={() =>
            dispatch({ type: 'offPeak', lineId: line.id, delta: 1 })
          }
        />
        <span className="w-24 text-right text-sm tabular-nums text-slate-500">
          {offTrains} 列
          <br />
          {headway(offHeadway)}
        </span>
      </div>
      <div className="mt-2 flex flex-col gap-1 border-t border-slate-100 pt-2">
        {line.services.map((sv, i) => {
          const span = serviceSpan(line, sv).ids;
          const r = lr?.services.find(x => x.serviceId === sv.id);
          return (
            <div key={sv.id} className="flex min-h-12 items-center gap-3">
              <span className="min-w-0 flex-1">
                <span className="block truncate font-semibold">{sv.name}</span>
                <span className="block truncate text-xs text-slate-500">
                  {name(span[0])}—{name(span[span.length - 1])}
                </span>
              </span>
              {i === 0 ? (
                <span className="min-w-12 text-center text-lg font-semibold tabular-nums">
                  {pct(serviceShare(line, sv))}
                </span>
              ) : (
                <Stepper
                  label={`${sv.name}比例`}
                  value={pct(sv.share)}
                  onMinus={() =>
                    dispatch({
                      type: 'share',
                      lineId: line.id,
                      serviceId: sv.id,
                      delta: -1
                    })
                  }
                  onPlus={() =>
                    dispatch({
                      type: 'share',
                      lineId: line.id,
                      serviceId: sv.id,
                      delta: 1
                    })
                  }
                />
              )}
              <span className="w-24 text-right text-sm tabular-nums text-slate-500">
                {serviceTrains(line, sv)} 列
                <br />
                {headway(r?.headwayMin)}
              </span>
            </div>
          );
        })}
      </div>
    </div>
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
  const count = line ? lineStationIds(line).length : 0;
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
            {count} 站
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

  const fab = (
    <button
      onClick={props.onNewLine}
      aria-label="蓋新路線"
      className={cn(
        'mb-2 flex size-14 items-center justify-center rounded-full bg-amber-400 text-slate-900 shadow-xl active:translate-y-px',
        props.lines.length === 0 && 'animate-pulse ring-4 ring-amber-300/60'
      )}
    >
      <Excavator className="size-8" />
    </button>
  );

  return (
    <div className="pointer-events-none absolute inset-x-0 bottom-0">
      <div
        ref={root}
        className="pointer-events-auto relative mx-auto w-full max-w-xl px-3 pb-9"
      >
        {editing ? (
          <EditBar {...props} />
        ) : selection.kind === 'station' ? (
          <StationPanel
            key={key}
            {...props}
            fab={fab}
            stationId={selection.id}
          />
        ) : selection.kind === 'line' ? (
          <LinePanel key={key} {...props} fab={fab} lineId={selection.id} />
        ) : (
          <GlobalPanel key={key} {...props} fab={fab} />
        )}
      </div>
    </div>
  );
}
