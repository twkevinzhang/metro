# opencity

在真實城市地圖上規劃捷運路網的 Web 遊戲。第一版 POC 只做台北：建站、連線、看載客率。

## 範圍

- 城市：北北基桃（臺北市、新北市、基隆市、桃園市）完整範圍；地圖範圍見 `scripts/build_data.py` 的 `BBOX`，其中新竹、宜蘭等鄰近縣市只繪製陸地，沒有人口與需求
- 功能：建站、連線、系統與列車數設定、路段載客率、時鐘與倍速
- 不含：經營收益、成就、登入、排行榜
- 部署：Cloudflare Pages（純靜態，無後端）

## 技術

React Router（SPA 模式）、TypeScript、Tailwind、shadcn/ui、MapLibre GL。乘客指派在 Web Worker 執行。底圖由預處理的 GeoJSON 自行繪製，不依賴外部圖磚。

## POC 資料源

| 用途 | 來源 |
| --- | --- |
| 行政界、道路、步行路網、建物足跡、土地使用、POI、水體、地名、既有捷運線與站 | OpenStreetMap，經 Geofabrik 台灣每日匯出檔（[下載頁](https://download.geofabrik.de/asia/taiwan.html)） |
| 機場旅客量 | 民航局「民航運輸各機場營運量」（[data.gov.tw/31915](https://data.gov.tw/dataset/31915)） |
| 港口旅客量 | 臺灣港務公司國際商港旅客人數（[data.gov.tw/8366](https://data.gov.tw/dataset/8366)） |
| 高鐵各站進出量 | 交通部統計查詢網 |
| 台鐵各站進出量 | 台鐵統計年報表 6，取自 [Wikimedia Commons 轉錄](https://commons.wikimedia.org/wiki/Data:Taiwan_Railway_station_ridership/2024.tab) |
| 每個里的人口 | 內政部戶政司的里別人口（[RIS 開放資料 ODRP019，113 年](https://www.ris.gov.tw/rs-opendata/api/v1/datastore/ODRP019/113)） |

OSM 資料依 ODbL 1.0 授權，頁面必須標註 © OpenStreetMap contributors。其餘為政府公開統計，使用前確認各資料集的授權條款。

## 需求點（高鐵、台鐵、機場、港口）

`scripts/build_demand.py` 把旅客量換算成每日進出人次，只保留範圍內的點，輸出 `demand.json`，模型以等效人口與就業加入（單向各取 pax/4，總進出量等於 pax）。

| 類型 | 取用年份 | 說明 |
| --- | --- | --- |
| 高鐵（台北、板橋、南港、桃園） | 2017–2019、2023–2024 | MOTC 月報只到 2024；2016 年南港僅半年，不採用 |
| 台鐵（範圍內 30 站） | 2017–2019、2023–2025 | 只取 30% 視為城際需求，其餘為通勤，已由人口模型產生（暫定） |
| 機場（桃園、松山） | 2016–2019、2023–2025 | 民航局表 3 旅客人數 |
| 港口（基隆港、台北港） | 113 年 | 台北港僅約 8 人次／日，幾乎無影響 |

機場與港口的座標為手動填入，未對照 OSM。

## 底圖

全部由 OSM 預處理成 GeoJSON，不使用外部圖磚：

- 陸地為各里邊界的聯集，其餘為海（藍色）；是否沿海岸線僅目視確認過。
- 土地利用分四類著色：森林與灌木、草地與濕地、農地、居住商業工業；面積過小的塊會略去以控制檔案大小。
- 沒有地形起伏或高度資料。

## 3D 建築

右上角的立方體按鈕切換俯視與傾斜（55°）。傾斜時，縮放 ≥13 會顯示 MapLibre `fill-extrusion` 建築，牆面上亮下暗。

- `scripts/build_buildings.py` 從 OSM 取出建物足跡（單一路徑的建物，約 21 萬棟），高度依序取 `height` 標籤、`building:levels × 3.2 m`、建物類型預設值；以關聯建模的複雜建物目前略去。
- `scripts/tile_features.mjs`（通用的 NDJSON 切圖磚腳本）切成 z13、z14 向量圖磚，輸出到 `public/tiles/b/`（約 12 MB、2600 個檔）。範圍外擴一格並為空白圖磚寫入合法的空檔，避免靜態主機對不存在的路徑回傳 index.html。
- 高度為估算值，沒有逐棟核對。

### 路線曲線與 2D 外觀

路線改為通過每個車站的平滑曲線（`app/game/path.ts`，向心式 Catmull-Rom，約每 30 m 取樣），2D 與 3D 共用同一條路徑。

- 2D 軌道由外而內：灰框、白邊、線色、枕木紋（縮放 ≥14）、載客率細線；車站為圓角長條月台，車輛為線色淡化的車廂加白邊（縮放 ≥14）；服務範圍為細線圓圈。
- 列車站間行駛時間仍以**直線站距**計算（與模擬的班距與載客率一致），只是沿曲線行走，所以曲線路徑上的實際速度略高於標稱速度。
- 曲線只是視覺，模擬的站距、路線長度與載客率沒有改用曲線長度。
- 站很密且轉得很急時，曲線可能出現小幅迴環，我沒有特別限制。

### 乘客

地圖上的小黑點是乘客（`app/game/passengers.ts`），2D 與 3D 都會顯示（縮放 ≥12.5）：從附近的里沿街道走向車站、在站旁排成方陣等車、列車進站時上車並消失。

- **一個點約代表 10 人**，上限 2000 點（觸控裝置 1000 點）。
- **生成量**取自模擬輸出的各站各方向上車人數（`stationBoard`），依時段曲線分配：住→工作向由人口分配到各里，返程向由就業分配。
- **走路路徑**：`scripts/build_walk.py` 把可步行街道（住宅、各級道路、人行道、行人專用道、自行車道）輸出成 `walk.bin.gz`（約 2.4 MB）。`app/workers/walk.worker.ts` 載入後建圖，為每個車站做最短路徑，算出附近各里走到車站的街道路徑。排除 service 巷道、山徑與樓梯。
- **上車**：列車進站時依同一個時鐘，帶走最多容量一半的點（沿線其他站也要用掉座位）。這只是視覺，**不回饋模擬**，載客率仍由原模擬計算。
- 點畫在地圖上方的畫布，3D 時**不會被建築擋住**。
- 街道底圖（`scripts/build_streets.py`）畫住宅街、未分類道路、生活街、行人專用道與三級道路，縮放 ≥14 顯示，圖磚約 2 MB；沒有畫人行道與街名。乘客的路徑包含人行道與行人穿越，所以偶爾會走在沒畫出的人行道上。
- 沒有「下車出站」的乘客。
- 街道路網載入約需 2 秒（桌機實測），手機未測；載入完成前不會有乘客。

### 高架軌道

傾斜模式下，玩家規劃的路線以高架呈現（`app/game/structures.ts`）：橋面（線色）、頂面載客率色帶、每 28 m 一根橋墩，車站有月台、雨棚與四根柱子。縮放 ≥12 時隱藏地面上的 2D 路線與站點圓點。

### 列車

傾斜模式、縮放 ≥12 時，每條線的列車（`app/game/trains.ts`）沿橋面行駛：數量與班距沿用模擬的列車數與週轉時間，依班距均勻分布；中間站停靠 0.5 分鐘，終點停靠 3 分鐘後折返。高運量為 6 節、中運量為 2 節，每節單獨一塊（白色車身、線色車頂）。

- 時鐘每幀推進，列車位置由時鐘決定，所以倍速與暫停會同步；畫面數字與載客率另以 250 ms 節流。
- 動畫上限 30 fps，每次整批重送列車幾何。
- 最大縮放由 16 提高到 18，否則列車在畫面上只有幾個像素寬。
- 沒有車門、轉向架等細節，轉彎處的車廂以弦線近似。

- 橋面高度為 20–23 m，比實際高架（約 12 m）高，否則市中心的高樓會把它完全擋住。
- 全線一律高架，沒有地下段；轉彎處的橋面是各段矩形的疊合，沒有圓弧。
- 傾斜時點擊放站，座標取自地面平面，點在建築上時位置會與視覺上的落點有落差。

## 地名標籤

`scripts/build_labels.py` 輸出 `labels.json`：行政區（人口為戶政司各里加總）、OSM 地區名、較大的公園、博物館與景點。底圖沒有字型檔，因此：

- 行政區與交通樞紐（含人口、日運量）用網頁元素疊在地圖上，並以螢幕座標做重疊過濾。
- 地區、公園、景點用 MapLibre 文字圖層，以 `localIdeographFontFamily` 呼叫系統中文字型；名稱中的英數字轉為全形，避免缺字。
- 大型公園若在 OSM 是關聯（relation）而非單一路徑，目前不會出現。

## 模型假設

- 就業：RIS 沒有里別就業數，以 OSM 建物樓地板面積（依建物類型加權）與 POI 數估算各里就業權重，總就業定為總人口的 0.5 倍。
- 需求：重力模型（距離衰減 8 km），每人每日各方向 1.8 趟；日內分布分為通勤與返家兩條曲線。
- 步行：以直線距離乘 1.3 的繞行係數，未使用步行路網；車站服務半徑 1000 m。
- 運具選擇：以大眾運輸與汽機車的旅行時間差做 logit 分配。
- 載客率：路段流量除以每小時單向運能（列車數、班距、車廂容量）。
- 參數為粗略校準，未對照實際運量。

## 指令

```bash
npm install
npm run dev
npm run build
```

重建資料（需先下載 `data/raw/taiwan-latest.osm.pbf` 與 RIS 里別人口，並建立 `scripts/.venv`）：

```bash
scripts/.venv/bin/pip install osmium shapely numpy
scripts/.venv/bin/python scripts/build_data.py
scripts/.venv/bin/python scripts/build_demand.py
scripts/.venv/bin/python scripts/build_labels.py
scripts/.venv/bin/python scripts/build_buildings.py
scripts/.venv/bin/python scripts/build_walk.py
node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/buildings.ndjson public/tiles/b b 13,14
scripts/.venv/bin/python scripts/build_streets.py
node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/streets.ndjson public/tiles/s s 14
```

`build_demand.py` 另需 `data/raw/` 內的 `hsr-motc.txt`（由 MOTC 月報 PDF 以 `pdftotext -layout` 轉出）、`tra-<年>.json`（Wikimedia Commons `jsondata` API）、`airport-latest.bin`（民航局 ODS）、`port.csv`。

## 待驗證

1. 模型人口與就業分布是否合理（與實際通勤熱點比對）。
2. 載客率校準是否貼近實際捷運運量。
3. 需求點的等效換算與台鐵 30% 城際比例是否合理。
4. 是否擴大範圍以納入桃園機場與基隆港。
5. 部署到 Cloudflare Pages 後的資料載入時間。
