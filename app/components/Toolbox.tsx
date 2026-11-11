import {
  createContext,
  useContext,
  useEffect,
  useRef,
  useState,
  type PointerEvent as ReactPointerEvent,
  type WheelEvent,
  type ReactNode
} from 'react';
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
  ShieldCheck,
  Landmark,
  TreePine,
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
  SquareCheck,
  Music,
  Save,
  Volume2,
  VolumeX
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { cn } from '@/lib/utils';
import { play } from '@/lib/audio';
import {
  MAX_CARS,
  MIN_CARS,
  SYSTEMS,
  systemLabel,
  systemOfCars
} from '@/game/systems';
import { lineNow, linePeak, loadColor } from '@/game/load';
import type { Economy } from '@/game/economy';
import {
  lineStationIds,
  serviceRoute,
  serviceShare,
  serviceSpan,
  serviceTrains,
  terminalTracks,
  type TrackKey
} from '@/game/network';
import type { Constraints } from '@/game/constraints';
import type { Action } from '@/game/state';
import type { District, Line, SimResult, Station } from '@/game/types';
import type { Mode, Selection } from '@/game/ui';
import type { SaveData } from '@/game/save';
import { Excavator } from './Excavator';
import { SavesPage } from './Saves';
import { pct } from './format';
import { Dot, DistrictOps, NetworkOps, StationOps } from './Stats';

export type ToolboxProps = {
  stations: Station[];
  lines: Line[];
  result: SimResult | null;
  economy: Economy | null;
  hour: number;
  mode: Mode;
  districts: District[];
  selection: Selection;
  canUndo: boolean;
  canRedo: boolean;
  landmarks: boolean;
  trees: boolean;
  music: boolean;
  sfx: boolean;
  onMusic: (v: boolean) => void;
  onSfx: (v: boolean) => void;
  constraints: Constraints;
  onConstraints: (v: Constraints) => void;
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
  onLandmarks: (v: boolean) => void;
  onTrees: (v: boolean) => void;
  snapshot: () => SaveData;
  saveId: string;
  onOpen: (id: string) => void;
  /** 網址上的分頁；null 表示預設分頁 */
  tab: string | null;
  onTab: (t: string) => void;
  onHeight: (h: number) => void;
};

type TabDef = { id: string; label: string; icon: ReactNode };

/** 網址上的分頁不在清單內時，退回第一個 */
const pickTab = (tab: string | null, tabs: TabDef[]) =>
  tabs.find(t => t.id === tab)?.id ?? tabs[0].id;

/** 面板的兩段式收合：peek 只露出頁籤與第一排卡片，展開則顯示完整內容 */
const SheetContext = createContext<{
  peek: boolean;
  setPeek: (v: boolean) => void;
}>({ peek: false, setPeek: () => {} });

/** 上下拖曳放開後吸附到對應的一段；位移很小視為點擊，切換兩段 */
function useSheetDrag() {
  const { peek, setPeek } = useContext(SheetContext);
  const y0 = useRef<number | null>(null);
  return {
    onPointerDown(e: ReactPointerEvent<HTMLElement>) {
      if ((e.target as HTMLElement).closest('button')) return;
      y0.current = e.clientY;
      e.currentTarget.setPointerCapture(e.pointerId);
    },
    onPointerUp(e: ReactPointerEvent<HTMLElement>) {
      if (y0.current === null) return;
      const dy = e.clientY - y0.current;
      y0.current = null;
      if (Math.abs(dy) < 6) setPeek(!peek);
      else setPeek(dy > 0);
    },
    onPointerCancel() {
      y0.current = null;
    }
  };
}

function Grabber() {
  const drag = useSheetDrag();
  return (
    <div
      {...drag}
      className="-mt-1 mb-1 flex h-4 cursor-grab touch-none items-center justify-center active:cursor-grabbing"
    >
      <span className="h-1 w-10 rounded-full bg-slate-300" />
    </div>
  );
}

/** 資料夾式頁籤：作用中的顯示圖示與文字，其餘只留圖示 */
function Rail(props: {
  tabs: TabDef[];
  value: string;
  onChange: (id: string) => void;
  onClose?: () => void;
}) {
  const { peek, setPeek } = useContext(SheetContext);
  const drag = useSheetDrag();
  return (
    <div {...drag} className="flex touch-none items-start justify-between">
      <div className="flex items-start gap-1">
        {props.tabs.map(t => {
          const on = t.id === props.value;
          return (
            <button
              key={t.id}
              onClick={() => (on ? setPeek(!peek) : props.onChange(t.id))}
              aria-label={t.label}
              className={cn(
                'flex items-center gap-1.5 rounded-b-2xl px-3.5 text-sm font-semibold transition-all [&_svg]:size-5',
                on
                  ? 'h-11 bg-white text-slate-900 shadow-[0_4px_10px_-6px_rgba(0,0,0,0.25)]'
                  : 'h-9 bg-white/70 text-slate-500 backdrop-blur hover:bg-white/90'
              )}
            >
              {t.icon}
              {on && t.label}
            </button>
          );
        })}
      </div>
      <div className="flex items-start gap-1">
        {props.onClose && (
          <button
            onClick={props.onClose}
            aria-label="關閉"
            className="flex h-11 w-12 items-center justify-center rounded-b-2xl bg-white text-slate-500 shadow-[0_4px_10px_-6px_rgba(0,0,0,0.25)] hover:text-slate-900 [&_svg]:size-5"
          >
            <X />
          </button>
        )}
      </div>
    </div>
  );
}

/** 展開時頂端留白；窄螢幕底部貼近螢幕（pb-2），頂端留出左上時鐘與右上按鈕 */
const FULL =
  'min-h-[calc(100dvh-7.25rem)] max-h-[calc(100dvh-7.25rem)] min-[1000px]:min-h-[calc(100dvh-7.25rem)] min-[1000px]:max-h-[calc(100dvh-7.25rem)]';

function Panel({
  children,
  closable,
  fixed
}: {
  children: ReactNode;
  closable?: boolean;
  /** 內容本來就短、沒有可展開的部分：不顯示把手，高度由內容決定 */
  fixed?: boolean;
}) {
  const { peek } = useContext(SheetContext);
  return (
    <div
      className={cn(
        'flex flex-col overflow-hidden rounded-2xl rounded-bl-none bg-white p-3 shadow-xl transition-[min-height,max-height] duration-200',
        closable && 'rounded-br-none',
        !fixed && (peek ? 'min-h-0 max-h-[260px]' : FULL)
      )}
    >
      {!fixed && <Grabber />}
      <div className="min-h-0 flex-1 overflow-y-auto">{children}</div>
    </div>
  );
}

/** 二次確認：第一次點擊後按鈕原位變成「確定」，3 秒內再點一次才執行 */
function ConfirmButton(props: {
  label: string;
  confirmLabel: string;
  icon: ReactNode;
  compact?: boolean;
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
      onClick={() => {
        if (!armed) return setArmed(true);
        play('delete');
        props.onConfirm();
      }}
      onBlur={() => setArmed(false)}
      icon={props.icon}
      compact={props.compact}
      label={armed ? props.confirmLabel : props.label}
    />
  );
}

function ActionButton(props: {
  icon: ReactNode;
  label: string;
  tone?: 'default' | 'danger' | 'danger-solid';
  /** 圖示在左、文字在右的低矮版型 */
  compact?: boolean;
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
        'flex min-w-0 flex-1 items-center justify-center rounded-xl border px-2 text-sm font-semibold shadow-sm transition-colors active:translate-y-px disabled:opacity-40 [&_svg]:size-5',
        props.compact ? 'gap-2 py-2' : 'flex-col gap-1 py-2.5',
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

/** 滾輪在橫向捲動的列上直接左右捲 */
function wheelX(e: WheelEvent<HTMLElement>) {
  e.currentTarget.scrollLeft += e.deltaY + e.deltaX;
}

/** 收合時的路線列：單行、可橫向捲動（含滾輪），高度不隨路線數量增加 */
function LineChips(props: {
  lines: Line[];
  result: SimResult | null;
  onNew: () => void;
  onSelect: (id: number) => void;
}) {
  return (
    <div
      onWheel={wheelX}
      className="flex gap-2 overflow-x-auto pb-0.5 [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
    >
      <button
        onClick={props.onNew}
        className="flex shrink-0 items-center gap-1.5 rounded-full border border-dashed border-slate-300 px-3 py-1.5 text-sm font-semibold text-slate-700 hover:bg-slate-50 [&_svg]:size-4"
      >
        <Plus />
        新增路線
      </button>
      {props.lines.map(l => {
        const lr = props.result?.lines.find(r => r.lineId === l.id);
        const peak = lr ? linePeak(lr) : null;
        return (
          <button
            key={l.id}
            onClick={() => props.onSelect(l.id)}
            className="flex shrink-0 items-center gap-2 rounded-full border border-slate-200 px-3 py-1.5 text-sm active:bg-slate-50"
          >
            <Dot color={l.color} className="size-3" />
            <span className="font-semibold">{l.name}</span>
            <span
              className="font-semibold tabular-nums"
              style={{ color: peak === null ? undefined : loadColor(peak) }}
            >
              {peak === null ? '–' : pct(peak)}
            </span>
          </button>
        );
      })}
    </div>
  );
}

function GlobalPanel(props: ToolboxProps) {
  const { lines, result } = props;
  const { peek } = useContext(SheetContext);
  const tabs: TabDef[] = [
    { id: 'ops', label: '營運', icon: <TrendingUp /> },
    { id: 'lines', label: '路線', icon: <Route /> },
    { id: 'settings', label: '設定', icon: <Settings2 /> }
  ];
  // 存檔是設定底下的子頁，網址以 saves 表示
  const saves = props.tab === 'saves';
  const tab = saves ? 'settings' : pickTab(props.tab, tabs);
  const setTab = props.onTab;
  const setSaves = (v: boolean) => props.onTab(v ? 'saves' : 'settings');
  return (
    <>
      <Panel>
        {tab === 'ops' && <NetworkOps {...props} scope="all" peek={peek} />}
        {tab === 'lines' && peek && (
          <LineChips
            lines={lines}
            result={result}
            onNew={props.onNewLine}
            onSelect={id => props.onSelect({ kind: 'line', id })}
          />
        )}
        {tab === 'lines' && !peek && (
          <div className="flex min-h-14 flex-col gap-1.5">
            <button
              onClick={props.onNewLine}
              className="flex items-center justify-center gap-2 rounded-xl border border-dashed border-slate-300 px-3 py-2.5 font-semibold text-slate-700 hover:bg-slate-50 active:bg-slate-100 [&_svg]:size-5"
            >
              <Plus />
              新增路線
            </button>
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
        {tab === 'settings' && saves && (
          <SavesPage
            currentId={props.saveId}
            snapshot={props.snapshot}
            onOpen={props.onOpen}
            onBack={() => setSaves(false)}
          />
        )}
        {tab === 'settings' && !saves && (
          <div className="flex flex-col gap-2">
            <div className="flex gap-2">
              <ActionButton
                compact={peek}
                icon={<Landmark />}
                label={props.landmarks ? '地標：開' : '地標：關'}
                onClick={() => props.onLandmarks(!props.landmarks)}
              />
              <ActionButton
                compact={peek}
                icon={<TreePine />}
                label={props.trees ? '行道樹：開' : '行道樹：關'}
                onClick={() => props.onTrees(!props.trees)}
              />
              <ConfirmButton
                compact={peek}
                label="重新開始"
                confirmLabel="確定重來"
                icon={<RotateCcw />}
                onConfirm={() => props.dispatch({ type: 'reset' })}
              />
            </div>
            <div className="flex gap-2">
              <ActionButton
                compact
                icon={<Save />}
                label="存檔"
                onClick={() => setSaves(true)}
              />
              <ActionButton
                compact
                icon={<Music />}
                label={props.music ? '音樂：開' : '音樂：關'}
                onClick={() => props.onMusic(!props.music)}
              />
              <ActionButton
                compact
                icon={props.sfx ? <Volume2 /> : <VolumeX />}
                label={props.sfx ? '音效：開' : '音效：關'}
                onClick={() => props.onSfx(!props.sfx)}
              />
            </div>
            <div className="flex gap-2">
              <ActionButton
                compact
                icon={<ShieldCheck />}
                label={
                  props.constraints.enabled ? '建設限制：開' : '建設限制：關'
                }
                onClick={() =>
                  props.onConstraints({
                    ...props.constraints,
                    enabled: !props.constraints.enabled
                  })
                }
              />
              {props.constraints.enabled &&
                (
                  [
                    ['road', '道路'],
                    ['park', '公園'],
                    ['open', '山坡空地']
                  ] as const
                ).map(([k, label]) => (
                  <ActionButton
                    key={k}
                    compact
                    icon={
                      <span
                        className={
                          props.constraints[k]
                            ? 'text-emerald-600'
                            : 'text-slate-300'
                        }
                      >
                        ●
                      </span>
                    }
                    label={label}
                    onClick={() =>
                      props.onConstraints({
                        ...props.constraints,
                        [k]: !props.constraints[k]
                      })
                    }
                  />
                ))}
            </div>
          </div>
        )}
      </Panel>
      <Rail tabs={tabs} value={tab} onChange={setTab} />
    </>
  );
}

// ───────────────────────── 區域 ─────────────────────────

function DistrictPanel(props: ToolboxProps & { districtId: number }) {
  const d = props.districts[props.districtId];
  if (!d) return null;
  return (
    <>
      <Panel closable fixed>
        <DistrictOps
          district={d}
          stations={props.stations}
          result={props.result}
        />
      </Panel>
      <Rail
        tabs={[{ id: 'ops', label: '營運', icon: <TrendingUp /> }]}
        value="ops"
        onChange={() => {}}
        onClose={() => props.onSelect({ kind: 'none' })}
      />
    </>
  );
}

// ───────────────────────── 車站 ─────────────────────────

function StationPanel(props: ToolboxProps & { stationId: number }) {
  const { stationId, stations, lines, result } = props;
  const st = stations.find(s => s.id === stationId);
  const through = lines.filter(l => lineStationIds(l).includes(stationId));
  const [renaming, setRenaming] = useState<string | null>(null);
  const [choosing, setChoosing] = useState<Option[] | null>(null);
  const { peek } = useContext(SheetContext);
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
  const tab = pickTab(props.tab, tabs);
  const setTab = props.onTab;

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
      <span className="text-lg font-semibold">{st.name}</span>
    </div>
  );

  return (
    <>
      <Panel closable>
        {header}
        {tab === 'ops' && (
          <StationOps
            {...props}
            through={through}
            board={board}
            money={m}
            peek={peek}
          />
        )}
        {tab === 'lines' && !peek && (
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
      <Rail
        tabs={tabs}
        value={tab}
        onChange={setTab}

        onClose={() => props.onSelect({ kind: 'none' })}
      />
    </>
  );
}

// ───────────────────────── 路線 ─────────────────────────

function LinePanel(props: ToolboxProps & { lineId: number }) {
  const { lineId, lines, result, hour } = props;
  const line = lines.find(l => l.id === lineId);
  const stats = useLineStats(line, result, hour);
  const { peek } = useContext(SheetContext);
  if (!line) return null;
  const tabs: TabDef[] = [
    { id: 'ops', label: '路線營運', icon: <ChartColumn /> },
    { id: 'settings', label: '路線設定', icon: <Settings2 /> }
  ];
  const tab = pickTab(props.tab, tabs);
  const setTab = props.onTab;
  return (
    <>
      <Panel closable>
        <div className="mb-3 flex items-center gap-3">
          <span
            className="flex size-9 items-center justify-center rounded-xl text-lg font-semibold text-white shadow"
            style={{ background: line.color }}
          >
            {line.id}
          </span>
          <span className="text-lg font-semibold">{line.name}</span>
          <span className="ml-auto text-sm text-slate-500 tabular-nums">
            {lineStationIds(line).length} 站 ·{' '}
            {stats.lr ? stats.lr.lengthKm.toFixed(1) : '0.0'} 公里
          </span>
        </div>
        {tab === 'ops' && <NetworkOps {...props} scope={lineId} peek={peek} />}
        {tab === 'settings' &&
          (peek ? (
            <LineQuick {...props} line={line} />
          ) : (
            <LineSettings {...props} line={line} />
          ))}
      </Panel>
      <Rail
        tabs={tabs}
        value={tab}
        onChange={setTab}

        onClose={() => props.onSelect({ kind: 'none' })}
      />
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
  const button = useRef<HTMLButtonElement>(null);
  const [pos, setPos] = useState({ left: 0, bottom: 0 });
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
    <div ref={root} className="relative shrink-0">
      <button
        ref={button}
        onClick={() => {
          const r = button.current?.getBoundingClientRect();
          // 彈出層用 fixed 定位，才不會被收合面板的 overflow 裁掉
          if (r)
            setPos({
              left: Math.max(8, Math.min(r.left, innerWidth - 288 - 8)),
              bottom: innerHeight - r.top + 8
            });
          setOpen(o => !o);
        }}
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
        <div
          style={pos}
          className="fixed z-20 w-72 rounded-2xl bg-white p-4 shadow-xl"
        >
          <div className="text-center">
            <div
              className="text-2xl font-semibold tabular-nums"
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
      className="relative mt-4 mb-1 h-7 cursor-pointer touch-none select-none rounded-full bg-slate-100"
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

/** 收合時的路線設定：最常調的系統、列車數、班距與增站，單行、可橫向捲動 */
function LineQuick(props: ToolboxProps & { line: Line }) {
  const { line, dispatch, result } = props;
  const lr = result?.lines.find(r => r.lineId === line.id);
  return (
    <div className="flex flex-col gap-3">
      <div
        onWheel={wheelX}
        className="flex items-center justify-between gap-4 overflow-x-auto whitespace-nowrap [scrollbar-width:none] [&::-webkit-scrollbar]:hidden"
      >
        <SystemPicker
          line={line}
          onChange={cars => dispatch({ type: 'cars', lineId: line.id, cars })}
        />
        <div className="flex shrink-0 items-center gap-2">
          <span className="text-sm text-slate-500">列車</span>
          <Stepper
            label="列車"
            value={String(line.trains)}
            onMinus={() =>
              dispatch({ type: 'trains', lineId: line.id, delta: -1 })
            }
            onPlus={() =>
              dispatch({ type: 'trains', lineId: line.id, delta: 1 })
            }
          />
        </div>
        <span className="shrink-0 text-sm text-slate-500 tabular-nums">
          班距{' '}
          <b className="text-slate-900">
            {lr?.headwayMin ? lr.headwayMin.toFixed(1) : '–'}
          </b>{' '}
          分
        </span>
      </div>
      <div className="flex gap-2">
        <ActionButton
          compact
          icon={<Plus />}
          label="增站"
          onClick={() => props.onAddStation(line.id, 'trunk', 'auto')}
        />
        <ConfirmButton
          compact
          label="刪除"
          confirmLabel="確定刪除"
          icon={<Trash2 />}
          onConfirm={() => props.onRemoveLine(line.id)}
        />
      </div>
    </div>
  );
}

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
    play('done');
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
  const [peek, setPeek] = useState(true);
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
    <SheetContext.Provider value={{ peek, setPeek }}>
      <div className="pointer-events-none absolute inset-x-0 bottom-0">
        <div
          ref={root}
          className="pointer-events-auto relative mx-auto w-full max-w-xl px-3 pb-2 min-[1000px]:pb-9"
        >
          {editing ? (
            <EditBar {...props} />
          ) : selection.kind === 'station' ? (
            <StationPanel key={key} {...props} stationId={selection.id} />
          ) : selection.kind === 'district' ? (
            <DistrictPanel key={key} {...props} districtId={selection.id} />
          ) : selection.kind === 'line' ? (
            <LinePanel key={key} {...props} lineId={selection.id} />
          ) : (
            <GlobalPanel key={key} {...props} />
          )}
        </div>
      </div>
    </SheetContext.Provider>
  );
}
