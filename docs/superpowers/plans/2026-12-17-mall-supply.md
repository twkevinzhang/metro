# 商場進貨：物流倉儲與外地貨車 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 商場有庫存，靠貨車補貨；貨由車程最短的城內物流園區或外地出入口送來，缺貨時客人空手而回，來客率下降後走第 19 節的降級流程。

**Architecture:** 規則全在 `sim/`。新檔 `sim/SimWorld.Supply.cs` 管叫貨、挑來源、送達與作廢；庫存消耗放在既有的 `ArriveAtMall`；工廠貨車改道在既有的 `SendFreight`。貨車用新的 owner 區段 `DeliveryOwnerBase`，和垃圾車一樣用字典記每一趟。`game/Scripts/` 只讀結果。

**Tech Stack:** C# / .NET 10（`sim/`、xUnit 的 `sim.tests/`）、Godot 4.8 .NET（`game/Scripts/`）、`tools/bench`。

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 20 節；商場規則在第 19.2 節，出入口在第 18.2 節，時空跳躍在第 18.14 節。

## Global Constraints

- 每個 shell 先 `. scripts/env.sh`。測試 `dotnet test`；遊戲 `$GODOT --path game`。
- 一個遊戲分鐘 = 50 ticks，城市步 = 300 ticks（6 遊戲分鐘），一天 = 72,000 ticks。
- 只有商場（`Building.IsMall`）有庫存；巷口小店不碰。
- 庫存上限 = `CommerceSpecs.CustomersNeeded(level)`（5／25／100）；一車 = 上限的 1/4，至少 1；庫存加在途低於上限一半時叫一車。
- 物流運能：每級每天 8 車。
- 亂數只用 `SimWorld.Rng`。給畫面用的查詢不得改動模擬狀態。
- `SaveGame.FormatVersion` 維持 1；新欄位可省略，舊存檔照讀（商場庫存視為滿、在途 0）。列舉只能往後加。
- 常駐畫面只用圖示與數字；文字只放卡片、面板與懸停提示。新字串在 `game/Scripts/L10n.cs` 補中英兩種。綠色是好、紅色是壞。
- 同一個 worktree 有另一個工作（時空跳躍）在改 `game/Scripts/Hud*.cs`、`L10n.cs`、`Main*.cs`、`JumpCurtain.cs`。開工前 `git status`，那些檔案有未提交的修改就先停，問使用者；永遠只 `git add` 本計畫改的檔案。
- 提交前載入 `/make-git` 並照做，訊息用中文。不要關掉或覆蓋使用者正在執行的遊戲。
- shell 是 zsh：glob 加引號；不要用 `path`、`status` 當變數名。

## Review Focus

1. 貨車在路上時商場被拆、歇業，編號又被新建築重用：貨不能補進新建築，在途數不殘留。→ Task 2
2. 路網剛斷、沒有出入口也沒有物流園區：不派車、不丟例外，庫存只減不增。→ Task 2
3. 物流園區在貨車途中被拆或歇業：送達仍然補貨（貨已在車上），但不再記到那座園區的貨運分數上。→ Task 3
4. 白天存檔再讀：庫存、在途數與當日計數接續；在途的車在讀檔後消失，在途數歸零，商場下一個城市步重新叫貨。→ Task 4
5. 時空跳躍中商場整批送到或整批缺貨：推算行程也會回呼抵達，跳 3 天後缺貨人數與慢慢等同一數量級。→ Task 5

## 檔案分工

| 檔案 | 責任 |
|---|---|
| Modify `sim/Commerce.cs` | 庫存常數與 `StockCap`、`LoadSize` |
| Modify `sim/Industry.cs` | `DeliveriesPerLevel` |
| Modify `sim/Buildings.cs` | 商場與物流的新欄位 |
| Modify `sim/SimWorld.Shopping.cs` | 到店消耗庫存、空手回家、午夜結算、降級補滿 |
| Modify `sim/SimWorld.Footfall.cs` | `MallGrew` 補滿庫存 |
| Create `sim/SimWorld.Supply.cs` | 叫貨、挑來源、派車、送達、作廢 |
| Modify `sim/SimWorld.City.cs` | `CityStep` 呼叫叫貨、`OnArrive` 分派、`SendFreight` 改道、拆除時作廢 |
| Modify `sim/SimWorld.Industry.cs` | 抽出貨運紀錄共用函式 |
| Modify `sim/SaveGame.cs` | 新欄位存讀 |
| Modify `game/Scripts/HudData.cs`、`StatusCard.cs`、`Bubbles.cs`、`Domains.cs`、`L10n.cs` | 面板、提示、氣泡、人潮視角標記 |
| Create `sim.tests/City/SupplyTests.cs` | 本計畫的模擬測試 |
| Modify `tools/bench/Scenarios.cs`、`Program.cs` | 缺貨情境與校準 |

---

### Task 1: 庫存與空手而回

**Files:**
- Modify: `sim/Commerce.cs`、`sim/Buildings.cs`、`sim/SimWorld.Shopping.cs`、`sim/SimWorld.Footfall.cs`
- Test: `sim.tests/City/SupplyTests.cs`

**Interfaces:**
- Produces:
  - `CommerceSpecs.StockCap(int level) => CustomersNeeded(level)`、`CommerceSpecs.LoadSize(int level) => Math.Max(1, StockCap(level) / 4)`、`const float ReorderShare = 0.5f`
  - `Building.Stock`、`Building.OnTheWay`（int，份）、`Building.EmptyToday`、`Building.EmptyYesterday`（int，人）
  - 新建 `Building` 的 `Stock` 預設 0；開幕、升級（`MallGrew`）與降級（`ReviewMall`）時設成 `StockCap(Level)`

本任務還沒有貨車，所以測試要自己設定庫存，也要用夠短的時間（一天內）避免庫存自然見底。

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void OpenedMall_StartsFull()
{   // MallTown.Grow 不會呼叫 MallGrew；用 w.Build 之後的真實開幕：劃地、跑到它自己長出來
    var w = MallTown.Create();
    w.PaintZone(new(46, MallTown.Y - 1), new(46, MallTown.Y - 1), ZoneType.Commercial, false);
    w.RunTo(2, 12);
    var m = w.At(46);
    Assert.True(m is { IsMall: true }, "mall grew");
    // 開幕或升級時補滿；之後只被今天的客人用掉
    Assert.True(m.Stock + m.CustomersToday >= CommerceSpecs.StockCap(m.Level), $"{m.Stock} + {m.CustomersToday}");
}

[Fact] public void EachCustomer_TakesOne()
{
    var w = MallTown.Create(malls: [(46, 3)]);
    var m = w.At(46); m.Stock = 1000;
    w.RunTo(1, 20);
    Assert.Equal(1000 - m.CustomersToday, m.Stock);
}

[Fact] public void EmptyMall_SendsCustomersHomeEmptyHanded()
{
    var w = MallTown.Create(malls: [(46, 3)]);
    var m = w.At(46); m.Stock = 0;
    w.RunTo(1, 20);
    Assert.Equal(0, m.CustomersToday);
    Assert.True(m.EmptyToday > 0);
    Assert.DoesNotContain(ResidentState.Shop, w.People.State);
    w.RunTo(2, 0);
    Assert.Equal(0, m.RecentCustomers[0]);
    Assert.True(m.EmptyYesterday > 0);
}

[Fact] public void ShrunkMall_IsRestocked()
{
    var w = MallTown.Create(homes: 2, factories: 2, malls: [(46, 3)]);
    var m = w.At(46);
    w.RunTo(14, 0);   // 人太少，依第 19.2 節降級
    Assert.True(m.Level < 3);
    // 降級當下補滿；之後被客人用掉一些，但不超過上限
    Assert.InRange(m.Stock, 0, CommerceSpecs.StockCap(m.Level));
}
```

- [ ] **Step 2: Run** `dotnet test --filter SupplyTests` — Expected: FAIL（`Stock` 未定義）。
- [ ] **Step 3: Implement**
  - `Commerce.cs` 加上 Interfaces 列的常數與函式。
  - `Buildings.cs` 加四個欄位，各附一行 `<summary>`。
  - `ArriveAtMall`：商場還在、未廢棄時，`Stock <= 0` 就 `EmptyToday++`、`CustomersBound--`（不低於 0），居民改 `FromShop` 直接 `StartTrip` 回家；否則 `Stock--` 再照舊計客。
  - `CloseTheTill`：`EmptyYesterday = EmptyToday; EmptyToday = 0;`，不論是否整天營業。
  - `MallGrew` 與 `ReviewMall` 降級分支：`Stock = StockCap(Level)`。不要放進 `MallResized`，它在讀檔後重建時（`Footfall.cs` 的重建迴圈）也會被呼叫。
- [ ] **Step 4: Run** `dotnet test` — Expected: SupplyTests PASS。既有的商場測試若因為庫存從 0 開始而失敗（`MallTown.Grow` 直接設等級，不經過 `MallGrew`），在 `MallTown.Grow` 對商場設 `b.Stock = 1_000_000`，讓舊測試不受進貨影響；Task 2 起要測進貨的測試自己改回去。
- [ ] **Step 5: Commit** `feat(city): 商場有庫存，缺貨時客人空手而回`

---

### Task 2: 叫貨與外地貨車

**Files:**
- Create: `sim/SimWorld.Supply.cs`
- Modify: `sim/SimWorld.City.cs`（`CityStep`、`OnArrive`、`Abandon`）、`sim/SimWorld.Actions.cs`（拆除）、`sim/SimWorld.Move.cs`（搬移）
- Test: `sim.tests/City/SupplyTests.cs`

**Interfaces:**
- Consumes: Task 1 的欄位與常數；`GateFor(cell, who, inbound: true)`、`GateWait(gate)`、`EnterCity(gate, dest, owner, kind)`、`Traffic.Paths.TravelSeconds`、`Traffic.Redirect`
- Produces（`SimWorld.Supply.cs`）：
  - `internal const int DeliveryOwnerBase = -400_000_000;`（介於貨運 −5 億與垃圾車 −1000 之間；`OnArrive` 在貨運分支之後、垃圾車分支之前判斷 `token <= DeliveryOwnerBase`）
  - `private sealed class Delivery { int Id, Mall, Park /* -1 = 外地 */, Gate, Load; float Free; bool Void; }`、`Dictionary<int, Delivery> _deliveries`
  - `private void RestockMalls()`：每個城市步，對每間營業中（`IsOpen`）的商場，`Stock + OnTheWay < StockCap * ReorderShare` 時叫一車
  - `private bool Order(Building mall)`：挑來源並派車，成功時 `OnTheWay += Load`
  - `private void OnDeliveryArrive(int id, bool failed, float travel)`
  - `private void VoidDeliveries(int mallId)`：該商場的在途車標成作廢，`Traffic.Redirect` 改開到來源或出入口，`OnTheWay = 0`
  - `public int DeliveriesOut => _deliveries.Count`
  - `private readonly Dictionary<int, float> _gateRatio`：每個出入口最近一次外地送貨的實際倍率，預設 1

挑來源的估計：外地 = `(TravelSeconds(gate, mall) + GateWait(gate)) × _gateRatio[gate]`，其中 `gate = GateFor(mall.AccessCell, mall.Id, true)`；Task 3 再加入物流園區。都到不了就不派車。外地車用 `EnterCity(gate, mall.AccessCell, DeliveryOwnerBase - id, KindTruck)`。送達時：作廢的只移除紀錄；成功則 `Stock = Min(cap, Stock + Load)`；成功或失敗都 `OnTheWay -= Load`（不低於 0），並把實際時間 ÷ `Free` 寫回 `_gateRatio`，失敗記為 `IndustrySpecs.FreightAwful`。`Free` = 曼哈頓距離 × `Grid.CellMeters / IndustrySpecs.FreeFlowSpeed`，與 `SendLorry` 同算法。

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void SmallTown_IsSuppliedFromOutside()           // 驗收 20.6-1 的單元版
{
    var w = MallTown.Create(malls: [(46, 3), (48, 2)]);
    foreach (var m in w.Malls()) m.Stock = 0;                   // 取消 Task 1 的保護
    w.RunTo(6, 0);
    Assert.All(w.Malls(), m => Assert.True(m.Stock > 0 && m.EmptyYesterday < m.RecentCustomers[0] / 10));
}

[Fact] public void CutOff_NoTrucks_StockOnlyFalls()           // Review Focus 2
{
    var w = MallTown.Create(malls: [(46, 3)]);
    var m = w.At(46); m.Stock = 30;
    var gap = new Int2(SimWorld.StreetEndX + 1, MallTown.Y);
    w.Bulldoze(gap, gap);                                       // 唯一通往高速公路的路
    w.RunTo(2, 0);
    Assert.Equal(0, w.DeliveriesOut);
    Assert.True(m.Stock < 30);
}

[Fact] public void DemolishedMall_GetsNoGoods_AndNewBuildingInheritsNothing()   // Review Focus 1
{
    var w = MallTown.Create(malls: [(46, 3)]);
    var m = w.At(46); m.Stock = 0;
    Assert.True(w.RunUntil(() => w.DeliveriesOut > 0, MallTown.Day));
    w.Bulldoze(m.Cell, m.Cell);
    var b = MallTown.Grow(w, m.Cell, ZoneType.Residential, 1);  // 編號可能重用
    w.RunUntil(() => w.DeliveriesOut == 0, MallTown.Day);
    Assert.Equal((0, 0), (b.Stock, b.OnTheWay));
}
```

`MallTown.RunUntil(this SimWorld w, Func<bool> done, int maxTicks) -> bool`：每 tick 檢查，成立就回 true，跑滿回 false。

- [ ] **Step 2: Run** — Expected: FAIL（`DeliveriesOut` 未定義）。
- [ ] **Step 3: Implement** `SimWorld.Supply.cs` 照 Interfaces；`CityStep` 在 `SendFreight()` 之後呼叫 `RestockMalls()`；`Abandon`、拆除與搬移商場時呼叫 `VoidDeliveries`。`MallTown.Grow` 的 `Stock = 1_000_000` 保留，進貨測試自行歸零。
- [ ] **Step 4: Run** `dotnet test` — Expected: 全部 PASS。
- [ ] **Step 5: Commit** `feat(city): 商場庫存不足時向外地叫貨`

---

### Task 3: 物流園區送貨，工廠貨車改道

**Files:**
- Modify: `sim/SimWorld.Supply.cs`、`sim/SimWorld.Industry.cs`、`sim/SimWorld.City.cs`（`SendFreight`、午夜重設）、`sim/Industry.cs`、`sim/Buildings.cs`
- Test: `sim.tests/City/SupplyTests.cs`、既有 `IndustryTests.cs`

**Interfaces:**
- Consumes: Task 2 的 `Order`、`Delivery`、`OnDeliveryArrive`
- Produces:
  - `IndustrySpecs.DeliveriesPerLevel = 8`
  - `Building.DeliveriesToday`（物流，今日已派車數，午夜歸零）、`Building.LastDeliveryRatio = 1f`（物流，最近一次送貨的實際倍率）
  - `SimWorld.Industry.cs`：把 `SendLorry` 的 `FreightMean` 更新與 `OnLorryArrive` 的累計抽成 `private static void NoteFreightSent(Building firm, float free)` 與 `private static void NoteFreightDone(Building firm, bool failed, float travel)`，三處共用
  - `Building.OutsideLoadsToday`、`ParkLoadsToday`（int）與 `RecentOutsideLoads`、`RecentParkLoads`（int[]，新到舊最多 3 天，在 `CloseTheTill` 滾動）；成功送達時依來源 +1
  - 測試用擴充方法（放 `MallTown`）：`ParkLoadsYesterday(this Building m) => m.RecentParkLoads.FirstOrDefault()`、`OutsideLoadsYesterday` 同理
  - `private int NearestPark(int cell)`：估計車程最短、營業中、連通的物流園區 id，沒有則 -1（只看車程，不看運能；給工廠送貨用）

規則（第 20.3 節）：
- `Order` 的候選加上物流園區：`Industry == Logistics`、未廢棄、有水電、`Occupants > 0`、`DeliveriesToday < Level × DeliveriesPerLevel`、`TravelSeconds` 有限。估計 = `TravelSeconds(park, mall) × park.LastDeliveryRatio`。與外地比，取小者。派園區車用 `Traffic.Spawn(park.AccessCell, mall.AccessCell, DeliveryOwnerBase - id, KindTruck, now)`，`DeliveriesToday++`、`NoteFreightSent(park, free)`。
- 園區車送達：補貨同 Task 2；園區仍在且仍是同一座（`Delivery` 記下派車時的 `park.Seed` 比對）才 `NoteFreightDone` 並更新 `LastDeliveryRatio`。
- `SendFreight`：物流不再自己隨機發車（它的車改由叫貨產生），但城裡沒有商場時照舊開往出入口。製造與電子：`NearestPark(b.AccessCell)` 有就送去，沒有就開往出入口；兩者都不通照現行規則記為失敗。去掉現行 70／30 的隨機分配。

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void NearPark_BeatsJammedOutside()
{
    var w = MallTown.Create(malls: [(110, 3)]);
    var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);   // 新增小工具
    var m = w.At(110); m.Stock = 0;
    w.RunTo(3, 0);
    Assert.True(park.DeliveriesToday + park.FreightTripsToday > 0);
    Assert.True(m.ParkLoadsYesterday() > m.OutsideLoadsYesterday());
}

[Fact] public void ParkAtCapacity_RestGoesOutside()            // 驗收 20.6-4
{
    var w = MallTown.Create(malls: [(108, 3), (109, 3), (110, 3), (111, 3)]);
    var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 1);
    foreach (var m in w.Malls()) m.Stock = 0;
    w.RunTo(2, 0);
    Assert.True(park.DeliveriesToday <= IndustrySpecs.DeliveriesPerLevel);
    Assert.All(w.Malls(), m => Assert.True(m.Stock > 0));
}

[Fact] public void Factories_ShipToPark_NotToShops()
{
    var w = MallTown.Create(malls: [(46, 3)]);
    var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 1);
    w.Run(MallTown.Day / 2);
    Assert.DoesNotContain(w.FreightDestinations, d => d == w.At(46).AccessCell);
    Assert.Contains(park.AccessCell, w.FreightDestinations);
}

[Fact] public void ParkDemolishedMidTrip_StillDelivers_ButIsNotScored()   // Review Focus 3
{
    var w = MallTown.Create(malls: [(110, 3)]);
    var park = MallTown.GrowIndustry(w, new(112, MallTown.Y + 1), IndustryKind.Logistics, 2);
    var m = w.At(110); m.Stock = 0;
    Assert.True(w.RunUntil(() => m.OnTheWay > 0 && park.DeliveriesToday > 0, MallTown.Day));
    w.Bulldoze(park.Cell, park.Cell);
    var again = MallTown.GrowIndustry(w, park.Cell, IndustryKind.Logistics, 1);
    w.RunUntil(() => m.Stock > 0, MallTown.Day);
    Assert.True(m.Stock > 0);
    Assert.Equal(0, again.FreightTripsToday);
}
```

測試小工具：`MallTown.GrowIndustry(w, cell, kind, level) -> Building` 與 `Grow` 相同，但用產業劃設並設定 `Industry`；`SimWorld.FreightDestinations`（`internal List<int>`，`SendFreight` 每派一車就記下目的地格子，每個城市步開頭清空），只給測試讀。

- [ ] **Step 2: Run** — Expected: FAIL。
- [ ] **Step 3: Implement** 照 Interfaces 與規則。
- [ ] **Step 4: Run** `dotnet test` — Expected: 全部 PASS。`IndustryTests` 若因去掉 70／30 而改變，只能改測試裡的期待值，並在提交訊息寫明原因；規則以第 20.3 節為準。
- [ ] **Step 5: Commit** `feat(city): 物流園區就近送貨，工廠貨車改送物流`

---

### Task 4: 存檔

**Files:**
- Modify: `sim/SaveGame.cs`
- Test: `sim.tests/City/SaveGameTests.cs`

**Interfaces:**
- Produces: `MallData.Stock`（int?，null = 舊存檔 → 滿）、`MallData.Empty`（[今日, 昨日]）、`MallData.Loads`（近 3 天各來源車數：`int[]`，依序 外地今日、園區今日、外地近 3 天、園區近 3 天，可省略）；`BuildingData.Deliveries`（物流今日派車數）、`BuildingData.DeliveryRatio`（float?）

在途的車不存：讀檔後 `OnTheWay = 0`、`_deliveries` 清空、`_gateRatio` 清空（Review Focus 4）。

- [ ] **Step 1: Write the failing tests**：`Supply_SurvivesSaveAndLoad`（庫存、空手、園區派車數讀回相同；`OnTheWay == 0`；跑 1 個城市步後有新的叫貨）與 `OldSave_MallsStartFull`（移除 `Stock` 欄位的 JSON 讀回，`Stock == StockCap(Level)`）。
- [ ] **Step 2: Run** — Expected: FAIL。
- [ ] **Step 3: Implement**
- [ ] **Step 4: Run** `dotnet test` — Expected: 全部 PASS。
- [ ] **Step 5: Commit** `feat(save): 存讀商場庫存與物流派車數`

---

### Task 5: 介面

**Files:**
- Modify: `sim/Buildings.cs`、`sim/SimWorld.Supply.cs`、`game/Scripts/HudData.cs`、`StatusCard.cs`、`Bubbles.cs`、`Domains.cs`、`L10n.cs`

**Interfaces:**
- Consumes: Task 3 的 `RecentOutsideLoads`、`RecentParkLoads`、`DeliveriesToday`
- Produces（sim）：`Building.ServedMalls`（物流今日送過的商場 id，`HashSet<int>`，午夜清空，不存檔）
- Produces（game）：`HudData.Selected` 加 `Stock`、`StockCap`、`OutsideShare`（0..1，近 3 天）、`EmptyYesterday`、`Deliveries`、`DeliveryCap`、`ServedMalls`；`Bubbles.Problem.Unstocked` 加在 `Count` 之前

畫面（第 20.4 節）：
- 商場面板第二排：📦 庫存長條（`Stock / StockCap`）、🚚 外地 % 與 🏭 城內 %、🚫 昨日空手人數（0 時不顯示）。
- 提示：昨日空手人數 ≥ 昨日來客的 20%，且是最急的問題時，說缺貨；`OutsideShare > 0.5` 時建議附近蓋物流園區，否則指向路況。
- 物流面板：今日派車數／運能、今天送過幾家商場。
- 氣泡 `Unstocked`：商場 `Stock == 0`。
- 人潮視角：缺貨的商場在長條旁加缺貨圖示。
- L10n 新鍵（中／英）：`supply.stock` 庫存／Stock、`supply.outside` 外地／Outside、`supply.park` 物流園區／Logistics park、`supply.empty` 空手而回／Left empty-handed、`tip.unstocked.park` 貨常常晚到，附近蓋物流園區／Goods arrive late: build a logistics park nearby、`tip.unstocked.road` 貨車塞在路上／Lorries are stuck in traffic、`bubble.Unstocked` 缺貨／Out of stock、`supply.deliveries` 今日送貨／Deliveries today。

- [ ] **Step 1: Write the failing test**（sim 部分）：`LoadsAreCountedBySource`：只有外地供貨時 `RecentParkLoads` 全 0、`RecentOutsideLoads[0] > 0`。
- [ ] **Step 2: Run** — Expected: FAIL。
- [ ] **Step 3: Implement** sim 欄位與計數，再做 game 端。
- [ ] **Step 4: Verify** `dotnet test` 全 PASS；`dotnet build game` 無錯誤；遊戲實機截圖：商場面板（有缺貨、無缺貨）、物流面板、缺貨氣泡，中英文各一張，日夜各一張。
- [ ] **Step 5: Commit** `feat(hud): 商場面板顯示庫存與貨源，缺貨提示指向物流`

---

### Task 6: bench 情境與校準

**Files:**
- Modify: `tools/bench/Scenarios.cs`、`tools/bench/Program.cs`

新情境（都在 `Program.cs` 的情境表登記，輸出每天的空手人數、庫存為 0 的商場數、外地／園區車數）：
- `supply-small`：`Village()` 不蓋物流 30 天 → 驗收 20.6-1：沒有商場因缺貨降級。
- `supply-jam`：`BoomLarge()`，高速公路塞到外地車晚到；第 15 天在最缺貨的商場旁劃 2 級物流 → 驗收 20.6-2：之後 10 天空手人數減少 80% 以上。
- `supply-cut`：`BoomLarge()` 第 5 天拆掉所有出入口道路、沒有物流 → 驗收 20.6-3：商場依序降級；任一天同時歇業的商場不超過一半。
- 既有第 17.7、18.11、19.6 情境全部重跑 → 驗收 20.6-5。
- 時空跳躍：`supply-jam` 跳 3 天與慢慢跑 3 天比較空手人數 → 驗收 20.6-8。

- [ ] **Step 1: Run** 全部情境，記錄前後對照。
- [ ] **Step 2: 校準**：只能調第 20.7 節列的數值（庫存上限、一車份量、叫貨門檻、物流運能）。`supply-jam` 塞不到讓外地車晚到時，照驗收 20.6-6 停下來，把量到的數字回報使用者，不改規則。
- [ ] **Step 3: 效能**：大城市一整天總耗時相對 4d278e7 增加不超過 10%，最慢一秒不超過 10%，幀率下降不超過 5%（驗收 20.6-7）。
- [ ] **Step 4: Commit** `test(bench): 加入商場缺貨與物流情境`，訊息附上校準前後的數字。
