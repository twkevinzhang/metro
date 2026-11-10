import { Navigation2, Pause, Play } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { SPEEDS } from '@/game/systems';
import { mapView, useMapView } from '@/game/mapView';
import type { HeatMode } from './GameMap';

export function ClockBar(props: {
  minutes: number;
  playing: boolean;
  speed: number;
  heat: HeatMode;
  editing: boolean;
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
      <div className="flex items-start gap-2">
        <Compass />
        {props.editing && (
          <div className="pointer-events-auto flex items-center rounded-full bg-white/95 p-1 shadow-md">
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
        )}
      </div>
    </div>
  );
}

/** 指北針：地圖傾斜或旋轉時才出現，點一下回到平面與正北 */
function Compass() {
  const { bearing, pitch } = useMapView();
  if (Math.abs(bearing) < 0.5 && pitch < 0.5) return null;
  return (
    <div className="pointer-events-auto flex items-center rounded-full bg-white/95 p-1 shadow-md">
      <Button
        size="icon"
        variant="ghost"
        className="rounded-full"
        onClick={() => mapView.reset()}
        aria-label="回到平面與正北"
      >
        <Navigation2
          style={{ transform: `rotate(${-bearing}deg)` }}
          className="fill-current"
        />
      </Button>
    </div>
  );
}
