import { useEffect, useRef, useState } from 'react';
import type { Line, SimResult, Station, Zone } from './types';

export function useSim(
  zones: Zone[] | null,
  stations: Station[],
  lines: Line[]
) {
  const [result, setResult] = useState<SimResult | null>(null);
  const [busy, setBusy] = useState(false);
  const worker = useRef<Worker | null>(null);
  const ready = useRef(false);
  const seq = useRef(0);
  const pending = useRef<{ stations: Station[]; lines: Line[] } | null>(null);

  const post = (st: Station[], ls: Line[]) => {
    const id = ++seq.current;
    setBusy(true);
    worker.current?.postMessage({ type: 'solve', id, stations: st, lines: ls });
  };

  useEffect(() => {
    if (!zones) return;
    const w = new Worker(new URL('../workers/sim.worker.ts', import.meta.url), {
      type: 'module'
    });
    worker.current = w;
    w.onmessage = e => {
      if (e.data.type === 'ready') {
        ready.current = true;
        if (pending.current)
          post(pending.current.stations, pending.current.lines);
      } else if (e.data.type === 'result' && e.data.id === seq.current) {
        setResult(e.data.result);
        setBusy(false);
      }
    };
    w.postMessage({ type: 'init', zones });
    return () => {
      w.terminate();
      worker.current = null;
      ready.current = false;
    };
  }, [zones]);

  useEffect(() => {
    pending.current = { stations, lines };
    if (!ready.current) return;
    const t = setTimeout(() => post(stations, lines), 120);
    return () => clearTimeout(t);
  }, [stations, lines]);

  return { result, busy };
}
