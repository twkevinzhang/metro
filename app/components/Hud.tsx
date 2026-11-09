import {
  Box,
  Minus,
  Pause,
  Play,
  Plus,
  Redo2,
  Trash2,
  Undo2
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs';
import { cn } from '@/lib/utils';
import { SPEEDS, SYSTEMS } from '@/game/systems';
import { lineNow, linePeak, loadColor } from '@/game/load';
import type { Action } from '@/game/state';
import type { Line, SimResult, Station, SystemId } from '@/game/types';
import type { HeatMode } from './GameMap';

export function ClockBar(props: {
  minutes: number;
  playing: boolean;
  speed: number;
  heat: HeatMode;
  tilt: boolean;
  onTilt: () => void;
  onPlay: () => void;
  onSpeed: () => void;
  onHeat: (h: HeatMode) => void;
}) {
  const h = Math.floor(props.minutes / 60) % 24;
  const m = Math.floor(props.minutes % 60);
  const heats: Array<[HeatMode, string]> = [
    ['pop', '人口'],
    ['jobs', '就業'],
    ['off', '關']
  ];
  return (
    <div className="pointer-events-none absolute inset-x-0 top-0 flex items-start justify-between gap-2 p-3">
      <div className="pointer-events-auto flex items-center gap-1 rounded-full bg-white/95 p-1 shadow-md">
        <Button
          size="icon"
          variant="ghost"
          className="rounded-full"
          onClick={props.onPlay}
          aria-label="播放"
        >
          {props.playing ? <Pause /> : <Play />}
        </Button>
        <span className="min-w-14 text-center text-lg font-semibold tabular-nums">
          {String(h).padStart(2, '0')}:{String(m).padStart(2, '0')}
        </span>
        <Button
          variant="ghost"
          className="rounded-full px-3 tabular-nums"
          onClick={props.onSpeed}
        >
          {SPEEDS[props.speed].label}
        </Button>
      </div>
      <div className="pointer-events-auto flex items-center rounded-full bg-white/95 p-1 shadow-md">
        <Button
          size="icon"
          variant={props.tilt ? 'default' : 'ghost'}
          className="rounded-full"
          onClick={props.onTilt}
          aria-label="3D"
        >
          <Box />
        </Button>
        {heats.map(([k, label]) => (
          <Button
            key={k}
            size="sm"
            variant={props.heat === k ? 'default' : 'ghost'}
            className="rounded-full"
            onClick={() => props.onHeat(k)}
          >
            {label}
          </Button>
        ))}
      </div>
    </div>
  );
}

const pct = (v: number) => `${Math.round(v * 100)}%`;

export function BottomPanel(props: {
  lines: Line[];
  stations: Station[];
  activeLineId: number | null;
  result: SimResult | null;
  busy: boolean;
  hour: number;
  canUndo: boolean;
  canRedo: boolean;
  dispatch: (a: Action) => void;
}) {
  const { lines, activeLineId, result, hour, dispatch } = props;
  const active = lines.find(l => l.id === activeLineId) ?? null;
  const lr = result?.lines.find(r => r.lineId === activeLineId);

  return (
    <div className="pointer-events-auto absolute inset-x-0 bottom-0 mx-auto w-full max-w-2xl px-2 pb-8 sm:px-3">
      <div className="rounded-2xl bg-white/97 p-3 shadow-xl backdrop-blur">
        <Tabs defaultValue="build">
          <div className="flex items-center justify-between gap-2">
            <TabsList>
              <TabsTrigger value="build">建設</TabsTrigger>
              <TabsTrigger value="stats">統計</TabsTrigger>
            </TabsList>
            <div className="flex items-center gap-1">
              <Button
                size="icon"
                variant="outline"
                disabled={!props.canUndo}
                onClick={() => dispatch({ type: 'undo' })}
                aria-label="復原"
              >
                <Undo2 />
              </Button>
              <Button
                size="icon"
                variant="outline"
                disabled={!props.canRedo}
                onClick={() => dispatch({ type: 'redo' })}
                aria-label="重做"
              >
                <Redo2 />
              </Button>
              <Button
                size="icon"
                variant="outline"
                disabled={!active}
                onClick={() => dispatch({ type: 'removeLine' })}
                aria-label="刪除路線"
              >
                <Trash2 />
              </Button>
            </div>
          </div>

          <TabsContent value="build" className="mt-3 flex flex-col gap-3">
            <div className="flex flex-wrap items-center gap-2">
              {lines.map(l => (
                <button
                  key={l.id}
                  onClick={() => dispatch({ type: 'select', id: l.id })}
                  className={cn(
                    'flex items-center gap-2 rounded-full border px-3 py-1 text-sm font-medium',
                    l.id === activeLineId
                      ? 'border-slate-900 bg-slate-900 text-white'
                      : 'bg-white'
                  )}
                >
                  <span
                    className="size-3 rounded-full"
                    style={{ background: l.color }}
                  />
                  {l.name}
                </button>
              ))}
              {lines.length < 6 && (
                <Button
                  size="icon"
                  variant="outline"
                  className="rounded-full"
                  onClick={() => dispatch({ type: 'newLine' })}
                  aria-label="新增路線"
                >
                  <Plus />
                </Button>
              )}
            </div>
            {active && (
              <>
                <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                  <div className="flex gap-1">
                    {(Object.keys(SYSTEMS) as SystemId[]).map(id => (
                      <Button
                        key={id}
                        size="sm"
                        variant={active.system === id ? 'default' : 'outline'}
                        onClick={() => dispatch({ type: 'system', system: id })}
                      >
                        {SYSTEMS[id].label}
                      </Button>
                    ))}
                  </div>
                  <div className="flex items-center gap-2">
                    <Button
                      size="icon"
                      variant="outline"
                      onClick={() => dispatch({ type: 'trains', delta: -1 })}
                      aria-label="減少列車"
                    >
                      <Minus />
                    </Button>
                    <span className="min-w-8 text-center text-lg font-semibold tabular-nums">
                      {active.trains}
                    </span>
                    <Button
                      size="icon"
                      variant="outline"
                      onClick={() => dispatch({ type: 'trains', delta: 1 })}
                      aria-label="增加列車"
                    >
                      <Plus />
                    </Button>
                  </div>
                </div>
                <div className="flex gap-6 text-sm tabular-nums">
                  <Stat label="站" value={String(active.stationIds.length)} />
                  <Stat
                    label="公里"
                    value={lr ? lr.lengthKm.toFixed(1) : '0.0'}
                  />
                  <Stat
                    label="班距 分"
                    value={lr ? lr.headwayMin.toFixed(1) : '–'}
                  />
                  <Stat
                    label="尖峰載客率"
                    value={lr ? pct(linePeak(lr)) : '–'}
                    color={lr ? loadColor(linePeak(lr)) : undefined}
                  />
                </div>
              </>
            )}
          </TabsContent>

          <TabsContent value="stats" className="mt-3 flex flex-col gap-3">
            {result && result.transitTrips > 0 ? (
              <>
                <div className="flex gap-6 text-sm tabular-nums">
                  <Stat
                    label="日運量"
                    value={Math.round(result.transitTrips).toLocaleString()}
                  />
                  <Stat
                    label="運具占比"
                    value={`${((result.transitTrips / result.totalTrips) * 100).toFixed(2)}%`}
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
                          <span
                            className="size-3 rounded-full"
                            style={{ background: l.color }}
                          />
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
                        <span className="w-20 text-right tabular-nums text-slate-500">
                          {Math.round(r.dailyRiders).toLocaleString()}
                        </span>
                      </div>
                    );
                  })}
                </div>
              </>
            ) : (
              <div className="h-12" />
            )}
          </TabsContent>
        </Tabs>
      </div>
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
      <span className="text-xl font-semibold" style={{ color }}>
        {value}
      </span>
      <span className="text-xs text-slate-500">{label}</span>
    </div>
  );
}
