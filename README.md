# opencity

在真實城市地圖上規劃捷運路網的 Web 遊戲。第一版 POC 只做台北：建站、連線、看載客率。

## 範圍

- 城市：北北基桃（臺北市、新北市、基隆市、桃園市）完整範圍；地圖範圍見 `scripts/build_data.py` 的 `BBOX`，其中新竹、宜蘭等鄰近縣市只繪製陸地，沒有人口與需求
- 功能：建站、連線、系統與列車數設定、路段載客率、收支比（紅綠字，無資金與失敗結局）、時鐘與倍速
- 不含：成就、登入、排行榜
- 收支模型為暫定假設（參數見 `app/game/economy.ts`），不含建設費，未依實際票價與成本校準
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
| 各里就業（營業家數估計） | 財政部全國營業（稅籍）登記資料集（[eip.fia.gov.tw/data/BGMOPEN1.zip](https://eip.fia.gov.tw/data/BGMOPEN1.zip)，含地址與組織別；不含公家機關、診所與多數學校） |
| 各校學生數（就學） | 教育部統計處：大專院校校別學生數（[data.gov.tw/6231](https://data.gov.tw/dataset/6231)）、各級學校縣市別學生人數（[data.gov.tw/40121](https://data.gov.tw/dataset/40121)），113 學年 |
| 一天中各時段的上車分布 | 臺北捷運每日分時各站 OD 流量統計（[data.gov.tw/128506](https://data.gov.tw/dataset/128506)，資料由 [data.taipei](https://data.taipei) 提供）；使用 2025 年 10 月 |
| 3D 地圖上的行道樹位置 | 臺北市人行道固定設施物_樹穴（[data.gov.tw/134908](https://data.gov.tw/dataset/134908)，新工處，TWD97；取 5 萬株樹穴質心，不含花圃） |
| 3D 地圖上的公園樹位置與高度 | [High Resolution Canopy Height Maps by WRI and Meta](https://registry.opendata.aws/dataforgood-fb-forests/)（1 m 樹冠高度，CC BY 4.0，影像 Maxar）；只取臺北市公園與綠地內的樹頂，為模型推算的近似位置，不是樹籍 |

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

右上角的立方體按鈕切換俯視與傾斜（55°）。縮放 ≥13 時建築依用途上色：辦公室與工業區建築依估計就業人數（淺米色→橙→深紅），住宅依估計居住人數（淡灰→深灰），商業建築不另上色（商業區由商圈圖層呈現）。俯視為平面足跡，傾斜時為 MapLibre `fill-extrusion` 建築，牆面上亮下暗。

- `scripts/build_buildings.py` 從 OSM 取出建物足跡（單一路徑與關聯建模的建物，約 21 萬棟），高度依序取 `height` 標籤、`building:levels × 3.2 m`、建物類型預設值；每棟另算屬性 `p`（估計居住人數）與 `j`（估計就業人數）：`j` 取自 `data/raw/workplaces.json`，由 `scripts/build_workplaces.py` 把稅籍登記的營業地址（縣市＋區＋路街＋門牌）比對 OSM 門牌點得到座標（約 89% 的登記比得到，路名的「５段」與「五段」先統一），再落入建物足跡（足跡外 50 m 內歸最近者（門牌點多標在臨路門口））加總；每家人數沿用 `build_jobs.py` 的假設，再依行政區縮放成該區就業人數，所以加總低於區總數（距建物超過 50 m 者不計，約 83% 的就業人數落入建物）。`j ≥ 20` 視為工作場所，不分配居住人口，其餘各里戶政人口依「足跡面積 × 樓層數」分配給該里內的住宅類建物（里內無住宅類建物時分配給全部），加總等於戶政人口；里界多邊形與人口對照沿用 `build_data.py` 的 `load_zones()`，所以重新產生建築要等候約 1 分鐘。
- `scripts/build_park_trees.py` 以 Range 讀取 WRI/Meta 樹冠高度圖（COG，只取臺北市範圍的列，不下載整個 710 MB 檔案），在公園與綠地多邊形內找平滑後高度 ≥ 3 m 的局部高點當樹頂（最小間距約 6 m），輸出 `data/raw/park_trees.json`（約 1.6 萬株）。需要 `rasterio`、`scipy`、`shapely`。
- `scripts/build_trees.py` 合併樹穴質心（`data/raw/tree_pits.json`，EPSG:3826 轉 WGS84）與公園樹頂，每株產生樹幹加三層樹冠共 4 個多邊形（`data/raw/trees.ndjson`），再以 `tile_features.mjs` 切成只含臺北市的 z15 向量圖磚 `public/tiles/t/`（約 10 MB、644 個檔）；前端傾斜且 zoom ≥ 15 時顯示，可在設定面板關閉。微小幾何要設 `TILE_TOLERANCE=0`、`TILE_EXTENT=8192`，否則簡化會吃掉樹幹。
- `scripts/tile_features.mjs`（通用的 NDJSON 切圖磚腳本）切成 z13、z14 向量圖磚，輸出到 `public/tiles/b/`（約 21 MB、2600 個檔）。範圍外擴一格並為空白圖磚寫入合法的空檔，避免靜態主機對不存在的路徑回傳 index.html。
- 高度為估算值，沒有逐棟核對。

### 路線曲線與 2D 外觀

路線改為通過每個車站的平滑曲線（`app/game/path.ts`，向心式 Catmull-Rom，約每 30 m 取樣），2D 與 3D 共用同一條路徑。

- 2D 每條軌道由外而內：灰框、白邊、線色、枕木紋（縮放 ≥14）、載客率細線，去程與回程各一條；車站為兩軌之間的圓角島式月台，車輛為線色淡化的車廂加白邊（縮放 ≥14）；服務範圍為細線圓圈。
- 列車站間行駛時間仍以**直線站距**計算（與模擬的班距與載客率一致），只是沿曲線行走，所以曲線路徑上的實際速度略高於標稱速度。
- 曲線只是視覺，模擬的站距、路線長度與載客率沒有改用曲線長度。
- 站很密且轉得很急時，曲線可能出現小幅迴環，我沒有特別限制。

### 雙軌與站體

每條路線是**雙軌**（`app/game/tracks.ts`）：去程走路徑右側、回程走左側，站內兩軌張開、中間夾一座**島式月台**（`app/game/station.ts`、`app/game/structures.ts`）：

- 站外兩軌各離中線 2.5 m；進站前在月台兩端各 50 m 內平滑張開到 5.25 m，月台寬 5.5 m、長度配合編組（高運量 134 m、中運量 46 m）。橋面站外約 10.5 m、站內 16 m 寬。
- 列車在終點站折返時，於停靠的最後一段時間橫移換軌；橫移會穿過島式月台所在的位置，這只是視覺，沒有另外畫渡線。
- 同向列車不會追撞：每條路線的班次上限為 ⌊往返週期 ÷ 3.5 分⌋（終點站折返佔用 3 分鐘再留 0.5 分的安全間隔）。這個上限**同時作用在模擬與畫面**，所以班次調太高時，運能與成本都以上限計算。
- 不同區間（快、慢車）共用同一條路線時，仍可能在同向軌道上互相穿過，沒有處理超車。
- 3D 為高架站：島式月台、中線窄雨棚（兩側等車的乘客從上方看得到）、月台底下的橋墩；載客率色帶沿每條軌道中心各一條。
- 等車格位在島式月台上，每半邊兩排（靠月台邊緣先填），最小間距 2.3 m，**靠近車門的格位先填**，排滿後延伸到橋面外側的地面腹地。
- 乘客從哪一側走來就站月台的哪一半；上車時走到列車所在軌道那一側的月台邊緣、離自己最近的車門。
- 3D 時等車的點仍畫在地面座標，所以會出現在高架月台的正下方，不在月台上。

### 乘客

地圖上的小黑點是乘客（`app/game/passengers.ts`），2D 與 3D 都會顯示（縮放 ≥12.5）：從附近的里沿街道走向車站、在站旁排成方陣等車、列車進站時上車並消失。

- **繪製**：自訂 MapLibre WebGL 圖層（`app/game/dotsLayer.ts`），與 3D 建築共用深度緩衝，所以會被建築、橋面遮住；每個點有高度，在月台等車與上車的乘客站在高架島式月台上（月台外的排隊溢出列留在地面）。

- **一個點代表的人數是動態的**：流量小時一點一人，總流量大到放不下才合併（上限 4000 點、觸控裝置 1500 點，每點最多代表 60 人）。
- **生成量**取自模擬輸出的各站各方向上車人數（`stationBoard`），依時段曲線分配：住→工作向由人口分配到各里，返程向由就業分配。
- **走路路徑**：`scripts/build_walk.py` 把底圖有畫出的車行街道與行人專用道（住宅街、各級道路、生活街）輸出成 `walk.bin.gz`（約 1.4 MB），讓乘客走在看得見的路上；不含人行道、自行車道、service 巷道、山徑與樓梯。`app/workers/walk.worker.ts` 載入後建圖，為每個車站做最短路徑，算出附近各里走到車站的街道路徑。乘客從里的位置出發，沿街連續走向車站，才會形成成串的人流。
- **等車與上車**：到站後在島式月台上等車（見上節「雙軌與站體」）；列車減速停穩後，依排隊順序（先到先上）在停靠時間內逐一走向各節車廂的車門，上車後消失。每班車最多帶走容量的一半（沿線其他站也要用掉座位）。這只是視覺，**不回饋模擬**，載客率仍由原模擬計算。
- 點畫在地圖上方的畫布，3D 時**不會被建築擋住**。
- 街道底圖（`scripts/build_streets.py`）畫住宅街、未分類道路、生活街、行人專用道與三級道路，縮放 ≥14 顯示，圖磚約 2 MB；沒有畫人行道與街名。乘客的路徑包含人行道與行人穿越，所以偶爾會走在沒畫出的人行道上。
- 沒有「下車出站」的乘客。
- 街道路網載入約需 2 秒（桌機實測），手機未測；載入完成前不會有乘客。

### 高架軌道

傾斜模式下，玩家規劃的路線以高架呈現（`app/game/structures.ts`）：橋面（線色）、頂面載客率色帶、每 28 m 一根橋墩，車站有月台、雨棚與四根柱子。縮放 ≥12 時隱藏地面上的 2D 路線與站點圓點。

### 列車

傾斜模式、縮放 ≥12 時，每條線的列車（`app/game/trains.ts`）沿橋面行駛：數量與班距沿用模擬的列車數與週轉時間，依班距均勻分布。2D 縮放 ≥14 時同樣顯示。高運量為 6 節、中運量為 2 節，每節單獨一塊（白色車身、線色車頂）。

- **站停與加減速**：列車以車身中心對準月台中心停靠；站間行駛時間的前後各 25% 為加速與減速（梯形速度曲線），其餘等速巡航；停靠時間高運量 1.0 分鐘、中運量 0.8 分鐘，終點站 3 分鐘後折返。這比之前的 0.5、0.4 分鐘長，因為倍速下太短看不到乘客上車，所以模擬的班距與週轉時間也略為拉長。
- **回程**：回程使用反向時刻表，停靠在真正的車站上（先前回程是用去程的站距鏡像計算，停靠位置會偏離車站）。
- **月台長度**：高運量 134 m、中運量 46 m，略長於編組車身。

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

## 音樂與音效

`app/lib/audio.ts` 用 Web Audio 即時合成 lofi 背景音樂（Cmaj7→Am7→Dm7→G7 循環）與設站、完成、確定刪除三種音效，沒有音檔。瀏覽器要求使用者手勢，第一次點擊後才開始播；設定面板可分別開關，狀態存 `localStorage`。

## 時段分布的依據

`scripts/build_hourly.py` 以臺北捷運 2025 年 10 月的每日分時各站 OD 資料（約 830 萬筆）推導一天中各時段的上車比例，輸出 `app/game/hourlyProfile.ts`（原始 CSV 約 300 MB，放在 `data/raw/`，不納入版本控制）。

1. 只取平日（週一至週五），並排除日總量低於平日中位數 85% 的日子；本月自動排除了 10/6（中秋）、10/10（國慶）、10/24（光復節補假），與實際假日吻合。
2. 每站計算各時段進站人次的平日平均（全站合計約 229 萬人次／日）。
3. 以早高峰（7–9 時）與晚高峰（17–19 時）的進站量比值分類：早／晚 ≥ 1.5 為**住宅型**車站（47 站），≤ 0.67 為**就業型**車站（39 站）。
4. **A 向**（住→工作，由住宅區出發）取住宅型車站的進站時段分布，**B 向**（返程，由就業區出發）取就業型車站的分布。A 向早高峰在 8 時（占全日 21.5%），B 向晚高峰在 18 時（16.6%）；凌晨 1–5 時為 0（捷運停駛）。

限制：

- 只有平日；時鐘沒有星期的概念，週末的曲線不同，目前沒有。
- 這是臺北捷運乘客的分布，用來代表整個都會區的大眾運輸使用時段。
- 資料中「時段」視為進站時段；住宅型與就業型是依進站量比值的粗略分類，不是土地使用資料。
- 時段曲線只決定「每個時段有多少人出現」，**列車班距與車輛數不隨時段調整**：尖峰與離峰班次相同，且列車全天運行（實際捷運約 00:30–06:00 停駛）。

## 模型假設

- 就業：RIS 沒有里別就業數。`build_data.py` 先以 OSM 建物樓地板面積與 POI 數粗估；`build_jobs.py` 再以營業登記家數（依組織別假設每家人數：股份有限公司 8、有限公司 5、獨資 1.5 等，同址第 6 家起計 10%，地址含里名者 76% 直接歸戶，其餘按區內比例分攤）加上 OSM 醫院院區面積估計的醫院人員，縮放到總人口的 0.5 倍；再加上實際學生數（大專依校別人數對應 OSM 校地，幼兒園至高中職把縣市學生數分到同縣市同級校地）。公家機關未單獨計入，各校教職員、醫院床數無資料。每家人數與醫院人員係數為假設值。
- 需求：重力模型（距離衰減 8 km），每人每日各方向 1.8 趟；日內分布取自臺北捷運分時進出站統計（見下節），不是憑空假設。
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
scripts/.venv/bin/pip install osmium shapely numpy scipy
scripts/.venv/bin/python scripts/build_data.py
scripts/.venv/bin/python scripts/build_demand.py
scripts/.venv/bin/python scripts/build_labels.py
scripts/.venv/bin/python scripts/build_places.py
scripts/.venv/bin/python scripts/build_overlays.py
scripts/.venv/bin/python scripts/build_districts.py
scripts/.venv/bin/python scripts/build_jobs.py    # 需先下載營業登記與教育部學生數到 data/raw/biz/（moe_college.csv、moe_county.csv 為上列兩資料集的 CSV）
scripts/.venv/bin/python scripts/build_workplaces.py   # 稅籍地址 → 座標（約 3 分鐘）
scripts/.venv/bin/python scripts/build_buildings.py
scripts/.venv/bin/python scripts/build_roads.py   # roads.json 與 tertiary.json（含估計路寬 w）
python3 scripts/build_corridors.py                # corridors.json：並排道路合併後的路網，軌道規劃與設站專用
scripts/.venv/bin/python scripts/build_walk.py
node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/buildings.ndjson public/tiles/b b 13,14
scripts/.venv/bin/python scripts/build_streets.py
node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/streets.ndjson public/tiles/s s 14
scripts/.venv/bin/python scripts/build_streetnames.py
node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/streetnames.ndjson public/tiles/n n 14
scripts/.venv/bin/python scripts/build_park_trees.py
scripts/.venv/bin/python scripts/build_trees.py
TILE_BBOX=121.45,24.96,121.67,25.21 TILE_EXTENT=8192 TILE_TOLERANCE=0 node --max-old-space-size=6144 scripts/tile_features.mjs data/raw/trees.ndjson public/tiles/t t 15
```

建設限制的路寬：設站與自動規劃的高架軌道共用同一個條件——估計路寬 ≥ 14 m（4 車道 × 3.5 m，使用者指定，`app/game/roadRules.ts`），不看道路等級；等級只用來排除國道、快速道路與匝道。OSM 幾乎沒有 `width`，`scripts/road_width.py` 由 `lanes` 估計，車道數是唯一的被乘數：寬度 = 車道數 × 3.5 m，不加邊距、分隔島，不設上限。同一條路常被拆成多條 way（兩個行向各一條單行道，加側車道、公車專用道），所以沿線每 20 m 取一個剖面，把 60 m 內並排、方向相近的同名車行道的 `lanes` 加總，再取各剖面最大值。沒有 `lanes` 的路段不做同路名推估，直接依等級給預設車道數：primary 8（28 m）、secondary 6（21 m）、tertiary 4（14 m）；國道與快速道路沒有 `lanes` 就不給寬度，匝道一律不給。寫入 `roads.json` 與 `tertiary.json` 的 `w`。站內橋面寬 16 m，14 m 的路兩側各懸挑約 1 m，懸挑量未與站體設計核對。並排道路（邊緣空隙 = 中心距 − 兩側路寬各半 ≤ 3.5 m，或 ≤ 30 m 且路名相同；方向近平行，不看行向）由 `scripts/road_merge.py` 移到同一條中心線（兩條都保留、座標重疊，路網拓撲不變），路寬取兩者較大值，輸出 `corridors.json`；設站與自動規劃讀它，底圖仍畫 `roads.json`。皆為估計值，非實測。

`build_places.py` 重建 `labels.json` 的 `places`：商圈與知名地區（橘色）、聚落與小地名（灰色），放大到行政區名稱隱藏後才顯示。

`build_overlays.py` 在 `landcover.json` 補上公園綠地與商圈（OSM 店家、餐飲、景點等 POI（不含辦公室）的核密度，25 m 網格、σ=150 m，≥ 約 530 個/km² 的連續區塊，泛黃色），並補上 `labels.json` 缺少的大型公園名稱；`build_districts.py` 輸出行政區界 `districts.json`（點選區域時顯示總覽）。兩者皆自 OSM 取資料。

`build_streetnames.py` 輸出有名稱的道路（路名、街名、巷弄名），地圖放大到一定程度才依序顯示。

`build_demand.py` 另需 `data/raw/` 內的 `hsr-motc.txt`（由 MOTC 月報 PDF 以 `pdftotext -layout` 轉出）、`tra-<年>.json`（Wikimedia Commons `jsondata` API）、`airport-latest.bin`（民航局 ODS）、`port.csv`。

## 待驗證

1. 模型人口與就業分布是否合理（與實際通勤熱點比對）。
2. 載客率校準是否貼近實際捷運運量。
3. 需求點的等效換算與台鐵 30% 城際比例是否合理。
4. 是否擴大範圍以納入桃園機場與基隆港。
5. 部署到 Cloudflare Pages 後的資料載入時間。
