// 把 data/raw/buildings.ndjson 切成向量圖磚（圖層名 b、屬性 h = 高度公尺）。
// 用法：node --max-old-space-size=6144 scripts/tile_buildings.mjs
import { createReadStream, mkdirSync, rmSync, writeFileSync, statSync } from 'node:fs';
import { createInterface } from 'node:readline';
import geojsonvt from 'geojson-vt';
import vtpbf from 'vt-pbf';

const BBOX = [120.95, 24.6, 122.02, 25.31];
const ZOOMS = [13, 14];
const OUT = 'public/tiles/b';

const features = [];
for await (const line of createInterface({ input: createReadStream('data/raw/buildings.ndjson') })) {
  if (line) features.push(JSON.parse(line));
}
console.log('features', features.length);

const index = new geojsonvt(
  { type: 'FeatureCollection', features },
  { maxZoom: Math.max(...ZOOMS), indexMaxZoom: 12, indexMaxPoints: 0, tolerance: 2, extent: 4096, buffer: 32 }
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
      const buf = vtpbf.fromGeojsonVt({ b: tile && tile.features.length ? tile : { features: [] } }, { version: 2 });
      mkdirSync(`${OUT}/${z}/${x}`, { recursive: true });
      writeFileSync(`${OUT}/${z}/${x}/${y}.pbf`, buf);
      files++;
      bytes += buf.length;
    }
  }
  console.log('z', z, 'files so far', files, 'MB', (bytes / 1e6).toFixed(1));
}
console.log('done files', files, 'MB', (bytes / 1e6).toFixed(1));
