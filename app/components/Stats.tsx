import { ChevronRight } from 'lucide-react';
import { useMemo, type ReactNode } from 'react';
import { cn } from '@/lib/utils';
import { ratio, type Money } from '@/game/economy';
import {
  num,
  one,
  pct,
  pct1,
  ratioColor,
  ratioText,
  share,
  wan
} from './format';
import { loadColor } from '@/game/load';
import { lineStationIds } from '@/game/network';
import { CHART_HOURS, computeStats, type Stats } from '@/game/stats';
import { PROFILE_A, PROFILE_B, trainFactor } from '@/game/systems';
import { districtAt } from '@/game/ui';
import type { District, Line } from '@/game/types';
import type { ToolboxProps } from './Toolbox';

export function Dot({
  color,
  className
}: {
  color: string;
  className?: string;
}) {
  return (
    <span
      className={cn('inline-block size-3 shrink-0 rounded-full', className)}
      style={{ background: color }}
    />
  );
}

export function Section({
  title,
  children
}: {
  title: string;
  children: ReactNode;
}) {
  return (
    <div className="mb-4 last:mb-0">
      <div className="mb-1.5 text-xs font-medium tracking-wider text-slate-400">
        {title}
      </div>
      {children}
    </div>
  );
}

export function Card(props: {
  label: string;
  children: ReactNode;
  className?: string;
  aside?: string;
}) {
  return (
    <div
      className={cn('rounded-2xl border border-slate-200 p-3', props.className)}
    >
      <div className="flex items-baseline justify-between">
        <span className="text-xs text-slate-500">{props.label}</span>
        {props.aside && (
          <span className="text-xs text-slate-400 tabular-nums">
            {props.aside}
          </span>
        )}
      </div>
      {props.children}
    </div>
  );
}

/** 車站營運：摘要、逐時進出站與主要目的站、經過的路線、候車品質 */
export function StationOps(
  props: ToolboxProps & {
    stationId: number;
    through: Line[];
    board: { a: number; b: number } | undefined;
    money: Money | undefined;
    peek?: boolean;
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
  if (props.peek)
    return (
      <PeekRow>
        <Headline
          compact
          label="日運量"
          value={result ? num(result.stationEntries[stationId] ?? 0) : '–'}
        />
        {through.length > 1 && (
          <Headline compact label="轉乘" value={num(transfers)} />
        )}
        <Headline
          compact
          label="票收佔比"
          value={share(money?.revenue, sum?.revenue)}
        />
        <Headline
          compact
          label="成本佔比"
          value={share(money?.cost, sum?.cost)}
        />
      </PeekRow>
    );
  return (
    <div className="flex flex-col">
      <Section title="摘要">
        <div className="grid grid-cols-2 gap-2">
          <Card label="日運量">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {result ? num(result.stationEntries[stationId] ?? 0) : '–'}
            </div>
            {morningIn > 0 && (
              <div className="mt-0.5 text-xs text-slate-500 tabular-nums">
                早尖峰進出比 1 : {(morningOut / morningIn).toFixed(1)}
              </div>
            )}
          </Card>
          {through.length > 1 && (
            <Card label="轉乘">
              <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                {num(transfers)}
              </div>
              <div className="mt-0.5 truncate text-xs text-slate-500">
                {through.map(l => l.name).join('・')}
              </div>
            </Card>
          )}
          <Card label="票收佔比">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {share(money?.revenue, sum?.revenue)}
            </div>
          </Card>
          <Card label="成本佔比">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {share(money?.cost, sum?.cost)}
            </div>
          </Card>
        </div>
      </Section>
      <Section title="人流">
        <div className="flex flex-col gap-2">
          <Card
            label="逐時進出站"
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
            <Card label="主要目的站" aside="每日人次">
              <div className="mt-1.5 flex flex-col gap-1.5">
                {dest.map(d => (
                  <div key={d.to} className="flex items-center gap-2">
                    <span className="flex-1 truncate">{nameOf(d.to)}</span>
                    <span className="font-semibold tabular-nums">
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
                className="flex items-center gap-3 rounded-2xl border border-slate-200 px-3 py-3 text-left active:bg-slate-100"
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
          <Card label="月台滯留" aside={`${String(worst).padStart(2, '0')} 時`}>
            <div className="mt-1 flex items-baseline gap-1">
              <span className="text-[28px] font-semibold leading-none tabular-nums">
                {num(waiting(worst))}
              </span>
              <span className="text-sm text-slate-400">人</span>
            </div>
          </Card>
          <Card label="月台等候時間">
            <div className="mt-1 flex items-baseline gap-1">
              <span className="text-[28px] font-semibold leading-none tabular-nums">
                {avgWait.toFixed(1)}
              </span>
              <span className="text-sm text-slate-400">分鐘</span>
            </div>
          </Card>
        </div>
      </Section>
    </div>
  );
}

// ───────────────────────── 全域與路線營運 ─────────────────────────

type Row = { dot?: string; label: string; value: string; color?: string };

/** 橫向比例條：mark 為 0–1 之間的刻度位置（例如收支比 100%） */
function Meter(props: { value: number; color: string; mark?: number }) {
  return (
    <div className="relative mt-2 h-2 overflow-hidden rounded-full bg-slate-200">
      <div
        className="h-full rounded-full"
        style={{
          width: `${Math.min(1, Math.max(0, props.value)) * 100}%`,
          background: props.color
        }}
      />
      {props.mark !== undefined && (
        <span
          className="absolute inset-y-0 w-px bg-white"
          style={{ left: `${props.mark * 100}%` }}
        />
      )}
    </div>
  );
}

function ListCard(props: {
  label: string;
  aside?: string;
  rows: Row[];
  onRow?: (i: number) => void;
}) {
  if (!props.rows.length) return null;
  return (
    <Card label={props.label} aside={props.aside}>
      <div className="mt-1.5 flex flex-col">
        {props.rows.map((r, i) => (
          <button
            key={i}
            disabled={!props.onRow}
            onClick={() => props.onRow?.(i)}
            className="flex items-center gap-2 py-1.5 text-left disabled:cursor-default"
          >
            {r.dot && <Dot color={r.dot} className="size-3" />}
            <span className="min-w-0 flex-1 truncate">{r.label}</span>
            <span
              className="font-semibold tabular-nums"
              style={{ color: r.color }}
            >
              {r.value}
            </span>
          </button>
        ))}
      </div>
    </Card>
  );
}

function HourBars(props: {
  values: number[];
  now: number;
  color: string;
  /** 固定的最大值；未提供時取資料最大值 */
  max?: number;
}) {
  const max =
    props.max ?? Math.max(1e-9, ...CHART_HOURS.map(h => props.values[h]));
  return (
    <>
      <div className="mt-2 flex h-20 items-end gap-0.5">
        {CHART_HOURS.map(h => (
          <div
            key={h}
            className={cn(
              'flex h-full flex-1 items-end rounded-sm',
              h === props.now && 'bg-slate-200'
            )}
          >
            <div
              className="w-full rounded-t-sm"
              style={{
                height: `${Math.min(1, props.values[h] / max) * 100}%`,
                background: props.color
              }}
            />
          </div>
        ))}
      </div>
      <div className="mt-1 flex justify-between text-xs text-slate-500 tabular-nums">
        <span>06</span>
        <span>12</span>
        <span>18</span>
        <span>00</span>
      </div>
    </>
  );
}

function QualityCard(props: { q: Stats['quality']; compact?: boolean }) {
  const { q } = props;
  const parts: [string, number, string][] = [
    ['候車', q.wait, '#fca5a5'],
    ['轉乘', q.transfer, '#f87171'],
    ['站立擁擠', q.crowd, '#dc2626']
  ];
  return (
    <Card label="品質分">
      <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
        {q.score}
      </div>
      <div className="mt-2 flex h-2 overflow-hidden rounded-full bg-slate-200">
        <div className="bg-emerald-600" style={{ width: `${q.score}%` }} />
        {parts.map(([k, v, c]) => (
          <div key={k} style={{ width: `${v}%`, background: c }} />
        ))}
      </div>
      <div className="mt-1.5 flex flex-wrap gap-x-3 text-xs text-slate-600">
        {parts.map(([k, v, c]) => (
          <span key={k} className="flex items-center gap-1">
            <span className="size-2 rounded-sm" style={{ background: c }} />
            {k} −{v}
          </span>
        ))}
      </div>
    </Card>
  );
}

function CityHeader(props: { population: number; children?: ReactNode }) {
  return (
    <div className="px-1 py-1">
      <div className="flex items-baseline gap-2">
        <span className="text-2xl font-semibold">台北</span>
        <span className="text-sm text-slate-500 tabular-nums">
          {(props.population / 10000).toFixed(1)} 萬人
        </span>
      </div>
      {props.children}
    </div>
  );
}

export function Headline(props: {
  label: string;
  value: string;
  unit?: string;
  color?: string;
  compact?: boolean;
}) {
  return (
    <div>
      <div className="text-xs text-slate-500">{props.label}</div>
      <div
        className={cn(
          'whitespace-nowrap font-semibold leading-none tabular-nums',
          props.compact ? 'mt-1.5 text-xl' : 'mt-2 text-[28px]'
        )}
        style={{ color: props.color }}
      >
        {props.value}
        {props.unit && (
          <span className="ml-1 text-xs text-slate-400">{props.unit}</span>
        )}
      </div>
    </div>
  );
}

/** 面板收合時的一排關鍵數字 */
function PeekRow({ children }: { children: ReactNode }) {
  return (
    <div className="grid auto-cols-fr grid-flow-col gap-2">{children}</div>
  );
}

type OpsProps = ToolboxProps & { scope: 'all' | number; peek?: boolean };

/** 全域與路線共用的營運統計；路線層只彙整該路線 */
export function NetworkOps(props: OpsProps) {
  const { stations, lines, result, economy, scope, hour } = props;
  const stats = useMemo(
    () => (result ? computeStats(stations, lines, result, scope) : null),
    [stations, lines, result, scope]
  );
  if (!result || !stats) return <div className="h-14" />;
  if (result.transitTrips <= 0) {
    if (scope !== 'all') return <div className="h-14" />;
    const compact = !!props.peek;
    const row = (
      <>
        <Headline compact={compact} label="日運量" value="0" />
        <Headline
          compact={compact}
          label="佔有率"
          value="0.0%"
          color="#047857"
        />
        <Headline compact={compact} label="收支比" value="–" />
        <Headline compact={compact} label="品質分" value="–" />
      </>
    );
    return compact ? (
      <PeekRow>{row}</PeekRow>
    ) : (
      <CityHeader population={result.population}>
        <div className="mt-3 grid grid-cols-4 gap-2">{row}</div>
      </CityHeader>
    );
  }

  const scoped = lines.filter(l => scope === 'all' || l.id === scope);
  const nameOf = (id: number) => stations.find(s => s.id === id)?.name ?? '';
  const lineOf = (id: number) => lines.find(l => l.id === id);
  const colorOfStation = (id: number) =>
    lines.find(l => lineStationIds(l).includes(id))?.color;
  const now = Math.floor(hour) % 24;
  const money =
    scope === 'all' ? economy?.total : economy?.lines.get(scope as number);
  const r = money ? ratio(money) : null;
  const ranks = lines
    .map(l => [l.id, economy?.lines.get(l.id)] as const)
    .filter((x): x is readonly [number, Money] => !!x[1])
    .sort((a, b) => (ratio(b[1]) ?? 0) - (ratio(a[1]) ?? 0));
  const rank = ranks.findIndex(x => x[0] === scope) + 1;
  const t = stats.transfer;
  const totalRevenue = economy?.total.revenue ?? 0;
  const totalCost = economy?.total.cost ?? 0;
  const lineRes =
    scope === 'all' ? null : result.lines.find(x => x.lineId === scope);
  const line = scope === 'all' ? null : lineOf(scope);

  if (props.peek)
    return (
      <PeekRow>
        <Headline compact label="日運量" value={num(stats.riders)} />
        {scope === 'all' ? (
          <Headline
            compact
            label="佔有率"
            value={`${((result.transitTrips / result.totalTrips) * 100).toFixed(2)}%`}
          />
        ) : (
          <Headline
            compact
            label="尖峰混雜率"
            value={pct1(stats.peakLoad.pct)}
            color={loadColor(stats.peakLoad.pct)}
          />
        )}
        <Headline
          compact
          label="收支比"
          value={ratioText(money)}
          color={ratioColor(money)}
        />
        <Headline compact label="品質分" value={String(stats.quality.score)} />
      </PeekRow>
    );

  const stationRows: Row[] = stats.topStations.map(s => ({
    dot: colorOfStation(s.id),
    label: nameOf(s.id),
    value: num(s.entries)
  }));
  const revenueStations = [...(economy?.stations ?? [])]
    .filter(([id]) => scope === 'all' || lineStationIds(line!).includes(id))
    .sort((a, b) => b[1].revenue - a[1].revenue)
    .slice(0, 3);

  return (
    <div className="flex flex-col">
      <Section title="摘要">
        <div className="grid grid-cols-2 gap-2">
          <Card label="日運量">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {num(stats.riders)}
            </div>
            {scope !== 'all' && (
              <div className="mt-0.5 text-xs text-slate-500 tabular-nums">
                全網 {share(stats.riders, result.transitTrips)}
              </div>
            )}
          </Card>
          {scope === 'all' ? (
            <Card label="佔有率">
              <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                {((result.transitTrips / result.totalTrips) * 100).toFixed(2)}%
              </div>
              <Meter
                value={result.transitTrips / result.totalTrips}
                color="#059669"
              />
            </Card>
          ) : (
            <Card label="尖峰混雜率">
              <div
                className="mt-2 text-[28px] font-semibold leading-none tabular-nums"
                style={{ color: loadColor(stats.peakLoad.pct) }}
              >
                {pct1(stats.peakLoad.pct)}
              </div>
              <div className="mt-0.5 text-xs text-slate-500">
                {stats.peakLoad.hour} 時
              </div>
            </Card>
          )}
          <Card label="收支比">
            <div
              className="mt-2 text-[28px] font-semibold leading-none tabular-nums"
              style={{ color: ratioColor(money) }}
            >
              {ratioText(money)}
            </div>
            <Meter
              value={(r ?? 0) / 2}
              mark={0.5}
              color={r !== null && r >= 1 ? '#16a34a' : '#dc2626'}
            />
            {scope !== 'all' && rank > 0 && (
              <div className="mt-1 text-xs text-slate-500">
                {ranks.length} 線中第 {rank}
              </div>
            )}
          </Card>
          <QualityCard q={stats.quality} />
        </div>
      </Section>

      <Section title="人流">
        <div className="flex flex-col gap-2">
          <Card label="時段旅次" aside={`尖峰 ${stats.peakTripHour} 時`}>
            <HourBars values={stats.hourlyTrips} now={now} color="#047857" />
          </Card>
          {scope === 'all' && (
            <Card label="運具構成">
              <Meter
                value={result.transitTrips / result.totalTrips}
                color="#059669"
              />
              <div className="mt-1.5 flex gap-4 text-xs text-slate-600 tabular-nums">
                <span>
                  捷運{' '}
                  {((result.transitTrips / result.totalTrips) * 100).toFixed(1)}
                  %
                </span>
                <span>
                  其他{' '}
                  {(
                    100 -
                    (result.transitTrips / result.totalTrips) * 100
                  ).toFixed(1)}
                  %
                </span>
                <span>車站涵蓋人口 {pct1(result.coverage)}</span>
              </div>
            </Card>
          )}
          <ListCard
            label="起訖區間"
            aside="每日人次"
            rows={stats.od.map(o => ({
              dot: colorOfStation(o.a),
              label: `${nameOf(o.a)} — ${nameOf(o.b)}`,
              value: num(o.trips)
            }))}
          />
          <ListCard label="車站概覽" rows={stationRows} />
          {scope === 'all' && (
            <ListCard
              label="路線概覽"
              rows={result.lines.map(lr => ({
                dot: lineOf(lr.lineId)?.color,
                label: lineOf(lr.lineId)?.name ?? '',
                value: num(lr.dailyRiders)
              }))}
              onRow={i =>
                props.onSelect({ kind: 'line', id: result.lines[i].lineId })
              }
            />
          )}
        </div>
      </Section>

      {t.total > 0 && (
        <Section title="轉乘">
          <div className="flex flex-col gap-2">
            <div className="grid grid-cols-2 gap-2">
              <Card label="平均轉乘次數">
                <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                  {t.avg.toFixed(2)}
                </div>
              </Card>
              <Card label="轉乘人次">
                <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                  {num(t.total)}
                </div>
              </Card>
              <Card label="轉乘率">
                <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                  {pct1(t.rate)}
                </div>
              </Card>
              <Card label="轉乘等候時間">
                <div className="mt-1 flex items-baseline gap-1">
                  <span className="text-[28px] font-semibold leading-none tabular-nums">
                    {one(t.waitMin)}
                  </span>
                  <span className="text-sm text-slate-400">分鐘</span>
                </div>
              </Card>
            </div>
            <ListCard
              label="轉乘方向"
              rows={t.directions.map(d => ({
                dot: lineOf(d.from)?.color,
                label: `${lineOf(d.from)?.name} → ${lineOf(d.to)?.name}`,
                value: num(d.trips)
              }))}
            />
            <ListCard
              label="轉乘路線"
              rows={t.routes.map(d => ({
                dot: lineOf(d.from)?.color,
                label: `${lineOf(d.from)?.name} – ${lineOf(d.to)?.name}`,
                value: num(d.trips)
              }))}
            />
            <ListCard
              label="轉乘車站"
              rows={t.stations.map(s => ({
                dot: colorOfStation(s.id),
                label: nameOf(s.id),
                value: num(s.trips)
              }))}
            />
          </div>
        </Section>
      )}

      <Section title="服務">
        <div className="flex flex-col gap-2">
          <Card
            label="逐時混雜率"
            aside={`最高 ${stats.peakLoad.hour} 時 ${pct1(stats.peakLoad.pct)}`}
          >
            <HourBars
              values={stats.hourlyLoad}
              now={now}
              color="#d97706"
              max={Math.max(1, stats.peakLoad.pct)}
            />
          </Card>
          {scope === 'all' && (
            <ListCard
              label="線路擁擠"
              aside="時段・混雜率"
              rows={stats.lineLoads.map(x => ({
                dot: lineOf(x.lineId)?.color,
                label: `${lineOf(x.lineId)?.name} ${x.hour} 時`,
                value: pct1(x.pct),
                color: loadColor(x.pct)
              }))}
            />
          )}
          <ListCard
            label="區間混雜率"
            aside="尖峰"
            rows={stats.segments.map(s => ({
              dot: lineOf(s.lineId)?.color,
              label: `${nameOf(s.from)} – ${nameOf(s.to)}`,
              value: pct1(s.pct),
              color: loadColor(s.pct)
            }))}
          />
          <div className="grid grid-cols-2 gap-2">
            <Card
              label="月台滯留"
              aside={
                stats.worstPlatform
                  ? `${stats.worstPlatform.hour} 時`
                  : undefined
              }
            >
              <div className="mt-1 flex items-baseline gap-1">
                <span className="text-[28px] font-semibold leading-none tabular-nums">
                  {num(stats.worstPlatform?.people ?? 0)}
                </span>
                <span className="text-sm text-slate-400">人</span>
              </div>
              {stats.worstPlatform && (
                <div className="mt-0.5 truncate text-xs text-slate-500">
                  {nameOf(stats.worstPlatform.stationId)}
                </div>
              )}
            </Card>
            <Card label="平均候車時間">
              <div className="mt-1 flex items-baseline gap-1">
                <span className="text-[28px] font-semibold leading-none tabular-nums">
                  {one(stats.waitMin)}
                </span>
                <span className="text-sm text-slate-400">分鐘</span>
              </div>
            </Card>
            <Card label="擠不上車比例">
              <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                {pct1(stats.overload)}
              </div>
            </Card>
            <Card label="平均載客率">
              <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
                {pct1(stats.avgLoad)}
              </div>
            </Card>
            {lineRes && line && (
              <>
                <Card label="尖峰班距">
                  <div className="mt-1 flex items-baseline gap-1">
                    <span className="text-[28px] font-semibold leading-none tabular-nums">
                      {one(lineRes.headwayMin)}
                    </span>
                    <span className="text-sm text-slate-400">分</span>
                  </div>
                </Card>
                <Card label="離峰班距">
                  <div className="mt-1 flex items-baseline gap-1">
                    <span className="text-[28px] font-semibold leading-none tabular-nums">
                      {one(lineRes.headwayMin / Math.max(0.1, line.offPeak))}
                    </span>
                    <span className="text-sm text-slate-400">分</span>
                  </div>
                </Card>
              </>
            )}
          </div>
        </div>
      </Section>

      <Section title="營收">
        <div className="flex flex-col gap-2">
          {money && (
            <Card label="收支構成">
              <div className="mt-1.5 flex flex-col gap-1.5 text-sm">
                <div className="flex items-center gap-2">
                  <span className="w-8 text-slate-500">票收</span>
                  <span className="font-semibold tabular-nums">
                    {wan(money.revenue)}
                  </span>
                </div>
                <div className="flex items-center gap-2">
                  <span className="w-8 text-slate-500">成本</span>
                  <span className="font-semibold tabular-nums">
                    {wan(money.cost)}
                  </span>
                  {scope === 'all' && economy && totalCost > 0 && (
                    <span className="ml-auto text-xs text-slate-500 tabular-nums">
                      列車 {pct(economy.split.train / totalCost)}・車站{' '}
                      {pct(economy.split.station / totalCost)}
                    </span>
                  )}
                </div>
              </div>
            </Card>
          )}
          {scope === 'all' && (
            <ListCard
              label="路線"
              aside="票收佔比・收支比"
              rows={scoped.map(l => {
                const m = economy?.lines.get(l.id);
                return {
                  dot: l.color,
                  label: l.name,
                  value: `${share(m?.revenue, totalRevenue)}・${ratioText(m)}`
                };
              })}
            />
          )}
          <ListCard
            label="車站"
            aside="日運量・票收佔比"
            rows={revenueStations.map(([id, m]) => ({
              dot: colorOfStation(id),
              label: nameOf(id),
              value: `${num(result.stationEntries[id] ?? 0)}・${share(m.revenue, totalRevenue)}`
            }))}
          />
        </div>
      </Section>

      <Section title="路網">
        <div className="grid grid-cols-2 gap-2">
          <Card label="車站">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {new Set(scoped.flatMap(lineStationIds)).size}
            </div>
          </Card>
          <Card label={scope === 'all' ? '路線' : '區間'}>
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {scope === 'all' ? scoped.length : (line?.services.length ?? 0)}
            </div>
          </Card>
          <Card label="列車">
            <div className="mt-2 text-[28px] font-semibold leading-none tabular-nums">
              {scoped.reduce((x, l) => x + l.trains, 0)}
            </div>
          </Card>
          <Card label="總里程">
            <div className="mt-1 flex items-baseline gap-1">
              <span className="text-[28px] font-semibold leading-none tabular-nums">
                {one(
                  result.lines
                    .filter(x => scope === 'all' || x.lineId === scope)
                    .reduce((a, x) => a + x.lengthKm, 0)
                )}
              </span>
              <span className="text-sm text-slate-400">公里</span>
            </div>
          </Card>
        </div>
        {scope === 'all' && (
          <div className="mt-2 flex flex-col gap-2">
            <ListCard
              label="各線里程"
              aside="公里"
              rows={result.lines.map(x => ({
                dot: lineOf(x.lineId)?.color,
                label: lineOf(x.lineId)?.name ?? '',
                value: one(x.lengthKm)
              }))}
            />
            <ListCard
              label="列車使用"
              aside="車廂・列車"
              rows={scoped.map(l => ({
                dot: l.color,
                label: l.name,
                value: `${l.cars}・${l.trains}`
              }))}
            />
          </div>
        )}
      </Section>
    </div>
  );
}

/** 區域總覽：人口、區內車站帶來的日運量與占全區旅次的比例、活動密度 */
export function DistrictOps(props: {
  district: District;
  stations: ToolboxProps['stations'];
  result: ToolboxProps['result'];
}) {
  const { district: d, stations, result } = props;
  const index = useMemo(() => [d], [d]);
  const riders = result
    ? stations
        .filter(s => districtAt(index, s.lon, s.lat) === 0)
        .reduce((a, s) => a + (result.stationEntries[s.id] ?? 0), 0)
    : 0;
  const trips = result
    ? (result.totalTrips * d.pop) / (result.population || 1)
    : 0;
  const density = (d.pop + d.jobs) / d.areaKm2;
  return (
    <div className="px-1 py-1">
      <div className="flex items-baseline gap-1.5 text-2xl font-semibold">
        <span>台北</span>
        <span className="text-slate-400">›</span>
        <span>
          {d.county}
          {d.name}
        </span>
      </div>
      <div className="mt-3 grid grid-cols-4 gap-2">
        <Headline label="人口" value={(d.pop / 10000).toFixed(1)} unit="萬人" />
        <Headline label="區域日運量" value={num(riders)} />
        <Headline
          label="區域佔有率"
          value={pct1(trips > 0 ? riders / trips : 0)}
          color="#047857"
        />
        <Headline
          label="活動密度"
          value={(density / 10000).toFixed(1)}
          unit="萬人/km²"
        />
      </div>
    </div>
  );
}
