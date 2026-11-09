import { useEffect, useMemo, useReducer, useRef, useState } from 'react';
import { BottomPanel, ClockBar } from '@/components/Hud';
import { SPEEDS } from '@/game/systems';
import { GameMap, type HeatMode } from '@/components/GameMap';
import { initialStore, reducer } from '@/game/state';
import { useSim } from '@/game/useSim';
import { withDemandPoints } from '@/game/demand';
import type { DemandPoint, GameData, Labels, Zone } from '@/game/types';

async function loadData(): Promise<GameData> {
  const [zr, demand, labels, meta] = await Promise.all([
    fetch('/data/taipei/zones.json').then(r => r.json()),
    fetch('/data/taipei/demand.json').then(
      r => r.json() as Promise<DemandPoint[]>
    ),
    fetch('/data/taipei/labels.json').then(r => r.json() as Promise<Labels>),
    fetch('/data/taipei/meta.json').then(r => r.json())
  ]);
  const zones: Zone[] = zr.rows.map(
    (r: [string, string, number, number, number, number]) => ({
      name: r[0],
      district: r[1],
      lon: r[2],
      lat: r[3],
      pop: r[4],
      jobs: r[5]
    })
  );
  return {
    zones,
    demand,
    labels,
    bbox: meta.bbox,
    center: meta.center,
    attribution: meta.attribution
  };
}

export default function Index() {
  const [data, setData] = useState<GameData | null>(null);
  const [store, dispatch] = useReducer(reducer, initialStore);
  const [minutes, setMinutes] = useState(6 * 60);
  const [playing, setPlaying] = useState(true);
  const [speed, setSpeed] = useState(0);
  const [heat, setHeat] = useState<HeatMode>('pop');
  const [tilt, setTilt] = useState(false);
  const clock = useRef({ t: 6 * 60 });
  const zones = useMemo(
    () => (data ? withDemandPoints(data.zones, data.demand) : null),
    [data]
  );
  const { cur } = store;
  const { result, busy } = useSim(zones, cur.stations, cur.lines);

  useEffect(() => {
    loadData().then(setData);
  }, []);

  // 時鐘每幀推進（列車動畫要平滑）；畫面上的數字與載客率另以 250 ms 節流更新
  useEffect(() => {
    let raf = 0;
    let last = performance.now();
    const tick = (now: number) => {
      const dt = (now - last) / 1000;
      last = now;
      if (playing) {
        clock.current.t = (clock.current.t + SPEEDS[speed].perSec * dt) % 1440;
      }
      raf = requestAnimationFrame(tick);
    };
    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [playing, speed]);

  useEffect(() => {
    const id = setInterval(() => setMinutes(clock.current.t), 250);
    return () => clearInterval(id);
  }, []);

  const hour = (Math.round(minutes / 5) * 5) / 60;

  return (
    <div className="fixed inset-0 overflow-hidden bg-slate-100 font-sans">
      {data && (
        <GameMap
          data={data}
          stations={cur.stations}
          lines={cur.lines}
          result={result}
          hour={hour}
          heat={heat}
          activeLineId={cur.activeLineId}
          tilt={tilt}
          clock={clock}
          onAdd={(lon, lat) => dispatch({ type: 'add', lon, lat })}
        />
      )}
      <ClockBar
        minutes={minutes}
        playing={playing}
        speed={speed}
        heat={heat}
        tilt={tilt}
        onTilt={() => setTilt(t => !t)}
        onPlay={() => setPlaying(p => !p)}
        onSpeed={() => setSpeed(s => (s + 1) % SPEEDS.length)}
        onHeat={setHeat}
      />
      <BottomPanel
        lines={cur.lines}
        stations={cur.stations}
        activeLineId={cur.activeLineId}
        result={result}
        busy={busy}
        hour={hour}
        canUndo={store.past.length > 0}
        canRedo={store.future.length > 0}
        dispatch={dispatch}
      />
    </div>
  );
}
