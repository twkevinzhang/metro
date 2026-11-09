import { Box, Pause, Play } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { SPEEDS } from '@/game/systems';
import type { HeatMode } from './GameMap';

export function ClockBar(props: {
  minutes: number;
  playing: boolean;
  speed: number;
  heat: HeatMode;
  editing: boolean;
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
        {props.editing &&
          heats.map(([k, label]) => (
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
