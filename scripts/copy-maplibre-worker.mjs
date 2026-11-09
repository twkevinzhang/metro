import { copyFileSync, mkdirSync } from 'node:fs';

const src = 'node_modules/maplibre-gl/dist/';
const dst = 'public/vendor/maplibre/';
mkdirSync(dst, { recursive: true });
for (const f of ['maplibre-gl-worker.mjs']) copyFileSync(src + f, dst + f);
