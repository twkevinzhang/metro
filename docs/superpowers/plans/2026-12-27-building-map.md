# 建築地圖與廢棄前紀錄 Implementation Plan

> **For agentic workers:** 用 superpowers:executing-plans 或 superpowers:subagent-driven-development 逐項執行。

**Goal:** 點任何一棟住商工建築都能打開它自己的地圖；廢棄後看得到廢棄前最多 4 天的通勤、貨運與客源。

**Architecture:** 白天把每一趟上班、送貨、購物的結果寫進全市的 `TripLog`，每小時把路段壅塞寫進 `JamLog`。半夜替壞日子的建築建立 `PastDay`，再分批用共用的 `WayMap` 算出路線。畫面新增 `Domain.Building`，現在的路線與過去的路線走同一個 renderer。

**Tech Stack:** C#、.NET、Godot 4、xUnit

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 48 節（沿用第 42、47 節）

## Global Constraints

- 工作目錄 `.claude/worktrees/building-map`，分支 `feat/building-map`。
- 本專案停用 superpowers 的測試步驟：不先寫失敗的測試、不跑基準測試。測試只在 Task 7 跑一次便宜的。
- 紀錄不得使用 `Rng`、不得改變模擬狀態。查路線用自己的 `Pathfinder`，公車查詢包在 `Transit.Buses.Aside`。
- 最多留 `MoveOut.Days`（4）天。
- 文字一律經 `L10n`，中英都要；畫面不放說明句，補充放滑鼠提示。
- 紅色與黃色只用在塞住的路段與警示。
- 每個 Task 結束只編譯；提交要等使用者開口，並先引入 make-git。

## Review Focus

- 白天存檔再讀檔：當天前半的趟次不能不見。
- 建築拆掉後，新建築用同一個編號：不能看到前一棟的紀錄。
- 半夜剛過、路線還沒算完就點開或存檔：要先算完，不是空白。
- 另一端的建築已拆，或員工住在外地：不出錯，人數仍算進去。
- 玩家先拆路再查看：壅塞仍是當時的樣子。

---

### Task 1: 抽出共用的路線計算

**Files:** Create `sim/WayMap.cs`；Modify `sim/CommuteWatch.cs`

**Interfaces — Produces:**
- `CommuteStretch(ShopMode Mode, Vector3 A, Vector3 B, int People, float Jam = 0)`
- `sealed class WayMap`：`Begin(SimWorld w, Pathfinder drives, Func<int, float>? jam)`、`bool Add(SimWorld w, int resident, int from, int to, ShopMode? way, bool commute)`（找不到路回傳 false）、`void Drive(int fromCell, int toCell, int people)`、`void Finish(SimWorld w)`、`IReadOnlyCollection<CommuteStretch> Stretches`、`int[] ByMode`

- [ ] 把 `Lay` 以下到 `Spot` 的路線計算（`WayOf`、`Along`、`RideBus`、`RideMetro`、`Walk`、`Tread`、`Cut`、`Join` 與快取）搬進 `WayMap`；`CommuteWatch` 只留「看誰」與「人在哪」。
- [ ] `Along` 開車與公車的路段用 `jam(link)` 填 `Jam`，`link` 是實際行進方向的那一條（`Pathfinder.NextLink`），對向的壅塞不算；兩個方向都有人走時取較塞的；走路與捷運為 0。
- [ ] `CommuteWatch` 對外的成員與數字不變。編譯 `sim`、`game`。

### Task 2: 記下每一趟與每小時的路況

**Files:** Create `sim/TripLog.cs`、`sim/JamLog.cs`；Modify `modules/OpenCity.Residents/ResidentEvent.cs`、`ResidentLife.Day.cs`、`modules/OpenCity.Industry/FreightDesk.cs`、`modules/OpenCity.Shops/Restocking.cs`、`sim/SimWorld.People.cs`、`SimWorld.Shopping.cs`、`SimWorld.Supply.cs`、`SimWorld.Freight.cs`、`SimWorld.Actions.cs`、`SimWorld.Day.cs`、`modules.tests/OpenCity.Residents.Tests/ShoppingTests.cs:248`

**Interfaces — Produces:**
- 事件 `WentToWork(int Resident, int Home, int Job, ShopMode Way, float Minutes, bool Bad)`，在 `CountCommute` 裡、`Quit` 之前送出；`Commuted` 保留不動。
- `MissedMall(int Resident, int Mall, ShopMode By)`
- `Commute(int Resident, int Home, int Job, ShopMode Way, byte Hour, bool Bad)`
- `Haul(int From, int To, int FromCell, int ToCell, float Free, float Took, byte Day, byte Hour, bool Failed)`；`From`／`To` 是建築編號，城外為 `TripLog.Outside = -2`
- `Visit(int Resident, int Home, int Mall, ShopMode Way, byte Day, byte Hour, VisitEnd End)`；`enum VisitEnd : byte { Served, Empty, Missed }`
- `Day` 只分今天與昨天。日與小時由 `TripLog` 自己蓋章，不看 `Clock.Day`：`DailyStep` 執行時時鐘已經是明天，`CountStuck` 送出的趟次仍要算前一天的 23 點。
- `TripLog`：`List<Commute> Commutes`（只有今天）、`List<Haul> Hauls`、`List<Visit> Visits`（今天與昨天）、`void DayEnds()`（在 `DailyStep` 最後呼叫）、`void Forget(int building)`（改成 `Gone = int.MinValue`）、`byte[] Capture()`、`void Restore(byte[])`
- `JamLog`：`void Read(SimWorld w, int hour)`、`float At(int link, int hour)`、`float Speed(int link, int hour)`、`void DayEnds()`（今天變昨天）、`byte[] Capture()`、`void Restore(byte[])`

- [ ] 貨運：`FreightDesk` 建構子加 `Action<HaulEnded>? ended`，在 `Arrived` 結束與 `CountStuck` 各送一筆；`Round` 多記倉儲編號。工廠直送商場的 `To` 由 `OnLorryArrive` 從 `_factoryLoads` 補上。
- [ ] 補貨：`Restocking` 加同樣的回呼，倉儲與城外來的都送；被取消的不送。
- [ ] 購物：`ArriveAtMall` 依 `MallVisit` 記 `Served`／`Empty`，`MissedMall` 記 `Missed`。
- [ ] `HourEnds` 與半夜的最後一小時各呼叫一次 `JamLog.Read`，每個路段一個 byte。
- [ ] `Demolish` 呼叫 `TripLog.Forget`。編譯全部專案。

### Task 3: 半夜留下壞日子

**Files:** Create `sim/PastDay.cs`、`sim/SimWorld.PastDays.cs`；Modify `sim/Buildings.cs`、`sim/SimWorld.Day.cs`、`sim/SimWorld.Derelict.cs`、`sim/SimWorld.Growth.cs`、`sim/SimWorld.City.cs`、`sim/LastDay.cs`

**Interfaces — Consumes:** Task 1 `WayMap`、Task 2 `TripLog`／`JamLog`

**Produces:**
- `enum TripView : byte { Commute, Freight, Customers }`
- `sealed class PastDay`：`int Day`、`ExitReason Why`、`bool Powered, Watered`、`int Due, Arrived, Late`、`float Attendance, Commute, FreightRatio, Stranded`、`int Delivered, Undelivered`、`int Served, LeftEmpty, Missed, Needed`、`CommuteStretch[] Ways(TripView v)`、`int[] Ends(TripView v)`（格子編號，不是建築編號）、`int[] ByMode(TripView v)`
- `Building.Past`：`List<PastDay>`，舊的在前
- `SimWorld.PastDaysOf(int building) : IReadOnlyList<PastDay>`（還沒算的路線先算）
- `static TripView[] SimWorld.ViewsOf(Building b)`（照 48.2 的表）
- `static TripView SimWorld.ViewFor(ExitReason why)`：`Freight`→貨運、`Customers`→客源、其餘→通勤

- [ ] `void KeepDay(Building b)` 每晚每棟最多存一份，一定在 `Abandon` 之前；數字取 `b.*` 裡判定用的同一份。壞日子在 `DerelictClock.CloseDay` 之後存。來客不足的商場在 `ReviewMall` 裡、`_malls.Review` 更新 `WeakDays` 之後存，當晚已存過就略過，並把 `Why` 設為 `Customers`（已是壞日子的保留原來的原因）。
- [ ] `Late` 是有結果但超時或到不了的人；「沒出門或還在路上」由 `Due - Arrived - Late` 得出，最小 0。公寓沒有 `Due`，用有結果的趟數。
- [ ] 不壞也不弱的日子清空；`Reopen` 清空；抗議中不動。
- [ ] 存的當下就把這棟的趟次從 `TripLog` 複製到 `PastDay` 的待算清單，因為 `DayEnds` 會清掉。全市只掃一次，用當晚要存的建築編號分組。
- [ ] 待算的建築排進佇列。每個 `CityStep` 做到 20 毫秒為止，至少一棟；`JamLog` 的昨天留到佇列清空。
- [ ] 路線依趟次的小時分組，用 `JamLog.Speed` 當 `Pathfinder` 的車速，換小時就加 `Epoch`。
- [ ] `Merge`：同方式、同人數、同壅塞、首尾相接且同方向的路段併成一段。
- [ ] `LastDay` 加 `float Stranded => _sum[IdleSteps] > 0 ? _sum[Idle] / _sum[IdleSteps] : 0`。編譯。

### Task 4: 存檔

**Files:** Modify `sim/SaveGame.cs`、`sim/SimWorld.cs`、`sim/PastDay.cs`

**Interfaces — Produces:** `SaveGame` 加 `byte[]? Trips`、`byte[]? Jams`；`BuildingData` 加 `byte[]? Past`。三者皆 null 時不寫出。

- [ ] 二進位格式開頭放一個版本 byte；座標以半公尺存成 `short`，高度與壅塞各一個 byte。內容先用 `DeflateStream` 壓過。版本不認得就當沒有紀錄。
- [ ] `Capture` 先把佇列算完。舊存檔三個欄位都是 null，讀進來是空紀錄。編譯。

### Task 5: 建築地圖的視角與路線

**Files:** Create `sim/BuildingWatch.cs`、`game/Scripts/BuildingMapPanel.cs`；Modify `game/Scripts/Domains.cs`、`CommuteRenderer.cs`、`Hud.cs`、`Main.cs`、`L10n.cs`、`Icons.cs`

**Interfaces — Consumes:** `SimWorld.PastDaysOf`、`ViewsOf`、`ViewFor`、`CommuteWatch`

**Produces:**
- `BuildingWatch`：`void Follow(SimWorld w, int building, TripView view, int day)`（`day` 為 -1 表示現在，否則是 `Past` 的索引）、`Stretches`、`Ends`、`Version`、`PastDay? Shown`、`IReadOnlyList<int> Days`、`TripView[] Views`
- `Domain.Building`，視角 `building.commute`、`building.freight`、`building.customers`
- `Main.ShowBuildingMap()` 取代 `ShowCommutes()`
- `Domains.PastIndex`（-1 是現在）

- [ ] 使用中的通勤仍由 `CommuteWatch` 供應，含正在路上的人；貨運與客源由 `BuildingWatch` 用過去 24 小時的 `TripLog` 計算，每遊戲小時最多重算一次。
- [ ] 視角鈕只列 `Views` 裡有的；時間列只在廢棄時出現，按鈕寫第幾天。
- [ ] `CommuteRenderer.Band` 遇到 `Jam > 0.35` 時，在路線上方疊一條路況色帶，顏色用 `Domains.Grade(1 - Jam)`。
- [ ] `Domains` 依 `Ends` 與選中的建築上色，沿用 `BuildingTint`；廢棄的建築照原分區顏色。
- [ ] 取消選取時離開；`Domain.Building` 不出現在工具列，`ScopeOf` 回傳 null。
- [ ] `Main.cs:776` 與 `MainShots.cs:542` 逐一打開所有領域的截圖流程要跳過或先選一棟建築。編譯。

### Task 6: 卡片

**Files:** Modify `game/Scripts/StatusCard.cs`、`HudData.cs`、`L10n.cs`

**Interfaces — Consumes:** `SimWorld.PastDaysOf`、`Main.ShowBuildingMap()`

- [ ] `BuildingInfo` 加 `float[] Trend`（依 `Exit` 取四天的數字）、`(int Day, bool Power, bool Water)[] Cuts`、`bool HasPast`。
- [ ] 按鈕文字「建築地圖／Building map」；提示「這棟的通勤、貨運與客人從哪來／Where this building's staff, goods and customers come from」。
- [ ] 廢棄卡片多一列：到班 `82→64→41→12%`、通勤 `28→35→41→45 分`、貨運 `2.1→3.0→3.4→3.8 倍`、來客 `310→240→180→150`；缺水缺電寫「第 44–47 天缺電」。
- [ ] 廢棄且 `HasPast` 為 false 時按鈕變灰，提示「廢棄時還沒有留紀錄／Closed before records were kept」。編譯。

### Task 7: 測試與截圖

**Files:** Create `sim.tests/City/PastDayTests.cs`、`game/Scripts/MainShots.BuildingMap.cs`；Modify `game/Scripts/Main.cs`

- [ ] `PastDayTests`，沿用 `MallTown` 與 `DerelictTests.Street`：
  - `FourBadDays_AreAllKept_AndTheFirstHasThoseWhoQuitLater`（驗收 2、3）
  - `OneGoodDay_ForgetsThem`、`ComingBack_ForgetsThem`、`ANewBuildingUnderTheNumber_HasNone`（驗收 5）
  - `RoadsPulledDownLater_ChangeNothingInTheRecord`（驗收 4）
  - `SavedAtNoon_TheDayIsWhole`、`SavedRightAfterMidnight_TheWaysAreThere`、`AnOldSave_HasNone`（驗收 6）
  - `AnEndThatIsGone_StillCounts`
  - `AMallThatIsShortOfStaffAndCustomers_KeepsOneRecordANight`
  - `ALorryStuckAtMidnight_CountsForTheDayThatEnds`
  - `EveryKindOfBuilding_HasItsViews`（驗收 1）
- [ ] 截圖指令 `--building-map=資料夾`，headless 不搶滑鼠：使用中的公寓、商場、工廠，以及各原因的廢棄建築，中英各一輪，1280×720。看過每一張。

**便宜的測試計畫（宣告完成前跑）**

- 編譯一次。
- `PastDayTests`、`CommuteWatchTests`、`DerelictTests`、`LastDayTests`、`SaveGameTests`。
- `modules.tests` 的 Residents、Industry、Shops。
- 量一次半夜分批的最長時間，與 80 棟廢棄時的存檔增加量。

**相對完整的測試計畫（要先問使用者）**

- 驗收 7：小城同一個種子跑 5 天，加入前後逐棟比對。
- 完整整合測試；三座示範城市的整城模擬。
