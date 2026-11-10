// 把 NDJSON（每行一個 GeoJSON Feature）切成向量圖磚。
// 用法：node --max-old-space-size=6144 scripts/tile_features.mjs <輸入> <輸出目錄> <圖層名> <縮放，逗號分隔>
// 可選環境變數：TILE_BBOX=w,s,e,n 只輸出該範圍；TILE_EXTENT 圖磚座標精度（預設 4096）；TILE_TOLERANCE 簡化容差（預設 2，微小幾何請用 0）
// 例：建築  data/raw/buildings.ndjson public/tiles/b b 13,14
//     街道  data/raw/streets.ndjson   public/tiles/s s 14
import { createReadStream, mkdirSync, rmSync, writeFileSync, statSync } from 'node:fs';
import { createInterface } from 'node:readline';
import geojsonvt from 'geojson-vt';
import vtpbf from 'vt-pbf';

const BBOX = process.env.TILE_BBOX
  ? process.env.TILE_BBOX.split(',').map(Number)
  : [120.95, 24.6, 122.02, 25.31];
const EXTENT = Number(process.env.TILE_EXTENT ?? 4096);
const TOLERANCE = Number(process.env.TILE_TOLERANCE ?? 2);
const [INPUT, OUT, LAYER, ZOOM_ARG] = process.argv.slice(2);
if (!INPUT || !OUT || !LAYER || !ZOOM_ARG) {
  console.error('用法：node scripts/tile_features.mjs <輸入> <輸出目錄> <圖層名> <縮放>');
  process.exit(1);
}
const ZOOMS = ZOOM_ARG.split(',').map(Number);

const features = [];
for await (const line of createInterface({ input: createReadStream(INPUT) })) {
  if (line) features.push(JSON.parse(line));
}
console.log('features', features.length);

const index = new geojsonvt(
  { type: 'FeatureCollection', features },
  { maxZoom: Math.max(...ZOOMS), indexMaxZoom: 12, indexMaxPoints: 0, tolerance: TOLERANCE, extent: EXTENT, buffer: 32 }
);

const lon2x = (lon, z) => Math.floor(((lon + 180) / 360) * 2 ** z);
const lat2y = (lat, z) => {
  const r = (lat * Math.PI) / 180;
  return Math.floor(((1 - Math.log(Math.tan(r) + 1 / Math.cos(r)) / Math.PI) / 2) * 2 ** z);
};

rmSync(OUT, { recursive: true, force: true });
let files = 0;
let bytes = 0;
for (const z of ZOOMS) {
  // 範圍外擴一格並為空白圖磚寫入合法的空檔：靜態主機對不存在的路徑可能回傳 index.html
  const [x0, x1] = [lon2x(BBOX[0], z) - 1, lon2x(BBOX[2], z) + 1];
  const [y0, y1] = [lat2y(BBOX[3], z) - 1, lat2y(BBOX[1], z) + 1];
  for (let x = x0; x <= x1; x++) {
    for (let y = y0; y <= y1; y++) {
      const tile = index.getTile(z, x, y);
      const buf = vtpbf.fromGeojsonVt(
        { [LAYER]: tile && tile.features.length ? tile : { features: [] } },
        { version: 2, extent: EXTENT }
      );
      mkdirSync(`${OUT}/${z}/${x}`, { recursive: true });
      writeFileSync(`${OUT}/${z}/${x}/${y}.pbf`, buf);
      files++;
      bytes += buf.length;
    }
  }
  console.log('z', z, 'files so far', files, 'MB', (bytes / 1e6).toFixed(1));
}
console.log('done files', files, 'MB', (bytes / 1e6).toFixed(1));
