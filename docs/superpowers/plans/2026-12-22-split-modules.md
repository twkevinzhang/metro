# 模擬核心拆成 12 個模組 Implementation Plan

> **For agentic workers:** 使用者已選定執行方式：主對話指揮多個 session，每個 session 只做指派給它的那一組，在自己的 worktree 與分支工作。步驟用 checkbox 追蹤。

**Goal:** 把 `sim/` 拆成 12 個互不引用、各自可用假輸入測試的專案，城市行為逐位元不變。

**Architecture:** 每個模組是 `modules/OpenCity.<名稱>` 的 csproj，只引用 `modules/OpenCity.Core`。`sim/` 的 `SimWorld` 依原本順序呼叫模組、傳遞結果，並保留給 `game/` 用的門面。

**Tech Stack:** C# / .NET 10、xUnit 2.9.3、Godot 4.8 .NET（`game/`，不改）

**Spec:** `docs/superpowers/specs/2026-12-22-split-modules-design.md`

## Global Constraints

- 不改玩法、數值、存檔格式、`game/`。發現既有錯誤只回報，不修。
- 逐位元相同：亂數抽取順序、浮點運算順序、迴圈順序、容器與增刪順序都不能變。不可把依序相減改成先加總。
- 模組 csproj 只能引用 `OpenCity.Core`；模組測試 csproj 只能引用自己的模組與 `Core`。
- 命名空間一律 `OpenCity.Sim`。`net10.0`、`ImplicitUsings`、`Nullable` 都開。
- 模組裡不得出現 `SimWorld`、`Building`，也不得持有它們的委派來繞過邊界。輸入只有純資料、`ITravelTimes`、`IBuildings`、傳入的 `Random` 與唯一一個接收函式。
- **只有主對話能跑 `bench check`、`bench sweep`、遊戲與 `sim.tests`。** 各組只能 `dotnet build` 與 `dotnet test modules.tests/<自己的專案>`。
- 搬檔用 `git mv`。註解風格照現有程式：英文、說明原因，不寫流水帳。
- commit 前讀 `~/.claude/skills/make-git/SKILL.md`：中文 Conventional Commits，結尾 `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`。不推送、不合併、不 rebase。
- 不得向使用者提問；有疑問寫在最後的回報裡，由主對話處理。
- 不新增 Markdown 檔，不改這份計畫。

## Review Focus

1. 拆除建築後編號被重用：新建築不得帶著舊狀態，但 `_lorryOut` 照舊保留（`Building` 狀態由 Task 2 的測試釘住，`_lorryOut` 由工業組釘住）。
2. 起訖同格的行程在 `Dispatch` 呼叫當下就抵達：登記必須先於派車（Task 3）。
3. 行程進行中道路或車主消失：每一趟只能得到一個結果或明確被撤回，不能兩次、也不能無聲消失（交通組、大眾運輸組）。
4. 讀檔後模組狀態要與存檔前一致，舊存檔缺欄位時沿用現在的預設值（每一組）。
5. 單獨 `new Building { ... }` 仍能讀寫所有欄位（Task 2）。

---

## 階段一：基礎（一組，依序）

### Task 1: `Core` 專案

**Files:**
- Create: `modules/OpenCity.Core/OpenCity.Core.csproj`（`InternalsVisibleTo`：`OpenCity.Sim`、`OpenCity.Sim.Tests`、`OpenCity.Core.Tests`）
- Move (`git mv`): `sim/Grid.cs`、`sim/Time.cs`、`sim/Roads.cs`、`sim/Pathfinder.cs` → `modules/OpenCity.Core/`
- Create: `modules/OpenCity.Core/Kinds.cs`（`ZoneType`、`BuildingKind`、`IndustryKind`、`ExitReason`、`ShopMode`、`UpgradeNeed` 從原檔搬來）、`VehicleKinds.cs`、`Reach.cs`、`RoadComponents.cs`、`Contracts.cs`、`Trips.cs`、`Shared.cs`
- Create: `modules.tests/OpenCity.Core.Tests/`，搬入 `sim.tests/Roads/RoadNetworkTests.cs` 中不需要城市的測試
- Modify: `opencity.slnx`、`sim/OpenCity.Sim.csproj`、`sim/SimWorld*.cs`、`sim/Buildings.cs`、`sim/MetroTrack.cs`

**Interfaces — Produces:**

```csharp
public static class VehicleKinds { public const byte Car = 0, Commuter = 1, Truck = 2, Garbage = 3, Bus = 4, Police = 5, Visitor = 6, FireEngine = 7, Ambulance = 8; }

public static class Reach   // 由 SimWorld.Civic.cs 的 InReach / Mark / Spread 搬來，算式一字不改
{
    public static bool Covers(Int2 lot, int size, Int2 cell, int radius);
    public static void Mark(Int2 lot, int size, int radius, bool[] near);
    public static void Spread(Int2 lot, int size, int radius, float bonus, float[] into);
}

public sealed class RoadComponents(RoadNetwork roads) { public void Recompute(); public int Of(int roadCell); }
public static class Edge { public static Dir4 SideOf(int gate); }          // 原 SimWorld.GateSide

public static class Shared   // 兩個以上模組共用的數字
{
    public const float CommuteFailMinutes = 90f;   // Specs.CommuteFailMinutes
    public const float FreeFlowSpeed = 11f;        // IndustrySpecs.FreeFlowSpeed 的現值
    public const float FreightAwful = 4f;         // IndustrySpecs.FreightAwful 的現值
    public const float BusLaneBoost = 1.3f;        // Traffic.cs BusPaths
}

public interface ITravelTimes { float TravelSeconds(int from, int to); int NextLink(int from, int to); float LinkCost(int link); }  // Pathfinder 實作它

public readonly record struct Lot(int Id, int Seed, Int2 Cell, int Size, BuildingKind Kind, ZoneType Zone, IndustryKind Industry, bool Low, int AccessCell);

public interface IBuildings
{
    int Count { get; }                 // 編號上限；可能有空號
    bool Exists(int id);
    Lot Lot(int id);
    byte Level(int id);
    int Occupants(int id);
    int Capacity(int id);
    bool Abandoned(int id);
    bool HasUtilities(int id);
}

public readonly record struct WorkDay(int Due, int Arrived, float CommuteSum, int CommuteCount) { public float Attendance { get; } }
```

`SimWorld.Kind*`、`SimWorld.GateSide`、`SimWorld.ComponentOf`、`Specs.CommuteFailMinutes`、`IndustrySpecs.FreeFlowSpeed`、`IndustrySpecs.FreightAwful` 保留為轉接；前面的常數必須仍是 `const`，因為 `game/Scripts/VehicleRenderer.cs` 用在 `case`。

- [ ] 寫測試 `ReachTests`：2×2 的 lot 在 (10,10)、半徑 3，`Covers` 對 (14,10) 為真、(15,10) 為假；`Mark` 標到的格子集合等於逐格呼叫 `Covers` 的集合。
- [ ] 寫測試 `RoadComponentsTests`：兩段不相連的路編號不同，接起來後相同，非道路為 -1。
- [ ] 寫測試 `WorkDayTests`：`(10,4,…)` → 0.4；`(0,0,…)` → 1；`(2,3,…)` → 1。
- [ ] 確認測試因型別不存在而編譯失敗，再建專案並搬移。
- [ ] `dotnet build opencity.slnx -c Release`、`dotnet build game`、`dotnet test modules.tests/OpenCity.Core.Tests` 都是 0 錯誤。
- [ ] Commit：`refactor(sim): 把格子、道路、找路與共用型別移到 Core 專案`

### Task 2: 12 個模組的空殼與建築狀態

**Files:**
- Create: 每個模組 `modules/OpenCity.<M>/OpenCity.<M>.csproj` 與 `modules.tests/OpenCity.<M>.Tests/`，`<M>` = `Traffic Transit Residents Travel Land Homes Shops Industry Finance Civic Utilities Garbage`
- Create: 下表各狀態類別，各放在自己的模組
- Modify: `sim/Buildings.cs`、`sim/OpenCity.Sim.csproj`（引用全部模組）、`opencity.slnx`
- Create: `sim/BuildingView.cs`、`sim.tests/Core/ModuleBoundaryTests.cs`、`sim.tests/Core/BuildingStateTests.cs`

模組 csproj 的 `InternalsVisibleTo` 只有自己的測試專案；`Traffic` 另加 `OpenCity.Sim.Tests`。空殼的測試專案先不放測試。

**Interfaces — Produces:** 每個狀態類別是 `public sealed class`，成員名與 `Building` 現在的欄位同名、同型別、同初值，註解一起搬。

| 類別 | 成員 |
|---|---|
| `LandState` | `Level LandValue OwnValue BadDays AbandonedDays Abandoned Exit Attendance CommuteYesterday` |
| `StaffState`（Residents） | `Occupants ArrivalsToday DueToday CommuteSumToday CommuteCountToday` |
| `UtilityState` | `Powered Watered Sewered` |
| `GarbageState` | `Garbage LastCollectedDay TrashPile CollectedToday` |
| `CivicState` | `Education VisitorsToday VisitorsYesterday Crime CrimeHeat FireRisk Health` |
| `FirmState`（Industry） | `FreightMean FreightActualToday FreightTripsToday FreightRatio DeliveriesToday LastDeliveryRatio ServedMalls` |
| `MallState`（Shops） | `CustomersToday CustomersBound Stock OnTheWay EmptyToday EmptyYesterday OutsideLoadsToday ParkLoadsToday RecentOutsideLoads RecentParkLoads ArrivedBy ArrivedByYesterday RecentCustomers OpenAllDay Grace WeakDays` |
| `TaxState`（Finance） | `TaxPaid` |
| `BoardingState`（Transit） | `BoardedToday BoardedYesterday` |

`Building` 每種狀態各有一個唯讀屬性，建構時就建立；舊欄位改成同名轉發屬性。`Id Cell Size Kind Zone Industry Low Seed AccessCell` 留在 `Building`，加 `public Lot Lot { get; }` 現算。`BuildingView : IBuildings` 包住 `SimWorld.Buildings`，每次現查。`MallState.Grace` 的初值 4 天（`CommerceSpecs.GraceDays` 的現值）改由 `Shops` 持有，`CommerceSpecs.GraceDays` 轉接。

- [ ] 寫測試 `ModuleBoundaryTests`：讀 `modules/*/*.csproj`，`Core` 沒有 `ProjectReference`，其餘剛好只有 `OpenCity.Core`；`modules.tests/*/*.csproj` 只有自己的模組與 `Core`；模組數為 13。

```csharp
[Fact] public void AModule_KnowsNothingButCore()
[Fact] public void TheTestsOfAModule_NeedNoOtherModule()
```

- [ ] 寫測試 `BuildingStateTests`：

```csharp
[Fact] public void ABuildingOfNoCity_HoldsItsOwnFigures()   // new Building { Level = 2, Powered = true, Occupants = 5 } 讀回相同；HasUtilities 為 false，再設 Watered 後為 true
[Fact] public void ANewBuildingUnderAnOldNumber_StartsAfresh() // 蓋、設 CrimeHeat=0.3f、拆、重蓋同編號 → CrimeHeat==0
```

- [ ] 確認前者因專案不存在失敗，再實作。
- [ ] 建置 `opencity.slnx` 與 `game`，0 錯誤；`dotnet test sim.tests --filter "ModuleBoundaryTests|BuildingStateTests"` 通過（只有這兩個類別，不跑整套）。
- [ ] Commit：`refactor(sim): 建立 12 個模組專案，建築狀態改由各模組定義`

### Task 3: 行程用途取代負數車主

**Files:**
- Create in `modules/OpenCity.Core/Trips.cs`；`modules.tests/OpenCity.Core.Tests/TripOwnerTests.cs`
- Create: `sim/SimWorld.Trips.cs`
- Modify: 所有 `Traffic.Spawn`、`EnterCity` 呼叫處，`SimWorld.City.cs` 的 `OnArrive`

**Interfaces — Produces:**

```csharp
public enum TripPurpose : byte { Person, Passing, Garbage, Delivery, Freight, Patrol, Fire, Ambulance, Visitor, Bus, Party }

public readonly record struct TripOwner(TripPurpose Purpose, int Id)
{
    /// 與現在相同的整數：Person=Id，Passing=-1，其餘 = 基準 - Id
    public int Number { get; }
    public static TripOwner Of(int number);   // 門檻順序照 SimWorld.City.cs 的 OnArrive；-2..-999 視為 Passing
}
public readonly record struct TripRequest(TripOwner Owner, byte Kind, int From, int To, bool FromOutside = false, int DepotCell = -1);
public enum TripOutcome : byte { Arrived, NoRoute, RoadGone, TurnedBack, GaveUp, GateClosed }
public readonly record struct TripResult(TripOwner Owner, TripOutcome Outcome, float Seconds) { public bool Failed => Outcome != TripOutcome.Arrived; }

// SimWorld.Trips.cs
private void Dispatch(in TripRequest trip);                                  // FromOutside → EnterCity，否則 Traffic.Spawn(..., Clock.PhysicsSeconds)
private void OnArrive(int owner, bool failed, float travelPhysics);          // TripOwner.Of → switch(Purpose) → 原本的 On…Arrive
private void FinishTrip(int token, bool failed, float travelPhysics);        // 原 OnArrive 的居民部分；直接回報居民結果的地方改呼叫它
```

基準：Garbage -1000、Delivery -400_000_000、Freight -500_000_000、Patrol -600_000_000、Fire -700_000_000、Ambulance -750_000_000、Visitor -800_000_000、Bus -1_000_000_000、Party -1_500_000_000。`…OwnerBase` 常數只留給還沒改寫的測試。`DepotCell` 這一步只填值、不使用；公車出廠填總站路格，回廠填目的格，其餘 -1。

- [ ] 寫測試：每種用途 `Of(new TripOwner(p, id).Number)` 還原相同值，`id` 取 0、1、99_999；`Of(-1).Purpose == Passing`；`Of(7) == (Person, 7)`。
- [ ] 寫測試 `sim.tests/City/SupplyTests.cs`：貨源與商場同一路格時，訂貨後 `DeliveriesOut == 0` 且庫存增加；若現有測試已涵蓋就沿用，回報測試名。
- [ ] 實作，建置 0 錯誤，跑 `OpenCity.Core.Tests`。
- [ ] Commit：`refactor(sim): 行程帶著用途上路，不再用負數範圍猜車主`

### Task 4: 依未來擁有者切開 `SimWorld.City.cs`

**Files:** `sim/SimWorld.City.cs` 只留 `CityStep`、`OnMinute`、`AfterRoadsChanged`、`Prebuild`。其餘原封不動搬到：

| 新檔 | 內容 |
|---|---|
| `SimWorld.Utilities.cs` | `_powerSpare` 等欄位、`*Reaches`、`*Spare`、`RecomputeUtilities`、`Supply` |
| `SimWorld.Demand.cs` | `UpdateDemand`、`Demand` |
| `SimWorld.Growth.cs` | `Grow`、`Build`、`CanGrow`、`UpgradeNeeds`、`Abandon` |
| `SimWorld.Jobs.cs` | `MoveIn`、`NextCommuter`、`NewResident`、`MatchJobs`、`QuitJob`、`FinishTrip` |
| `SimWorld.Travel.cs` | `StartTrip`、`TripChoice`、`TransitOffer`、`FindTransit`、`ChooseTrip`、`Choose`、`TripBetween`、`CellOf` |
| `SimWorld.Freight.cs` | `SendFreight`、`FreightDestinations` |
| `SimWorld.Day.cs` | `DailyStep`、`DensityTax` |

- [ ] 只搬不改；`git diff --color-moved` 除了檔頭與 `using` 之外沒有新增或刪除的邏輯。
- [ ] 建置 `opencity.slnx` 與 `game`，0 錯誤。
- [ ] Commit：`refactor(sim): 依功能切開 SimWorld.City`

**階段關卡（主對話）：** `bench check --against=build/check` 全部 `same` → 跑完整測試 → 併入 `split-modules`。

---

## 每個模組組別的共同步驟

Task 5–14 都照這個順序，每組做完才回報：

1. 讀設計文件、本計畫的 Global Constraints、指派給自己的那一節，以及盤點報告中自己的部分（`/private/tmp/claude-501/s/202576924283/scratchpad/rep-*.md`）。
2. 先寫模組測試，用假輸入，預期值取自現在的程式。看它因型別不存在而失敗。
3. 把規則搬進模組；`SimWorld` 對應的檔案只剩傳遞資料。公開成員名稱留在 `SimWorld` 當轉接。
4. 自己擁有的 `Specs` / `IndustrySpecs` / `CommerceSpecs` 常數搬到模組，原處改成 `public const … = <模組>.…`。埋在公式裡的數字命名成常數，值與型別（`float`／`double`）不變。
5. 需要存檔的狀態由模組提供擷取與還原，`SaveGame.Data` 的欄位不變。
6. 把清單中的整城規則測試改寫成模組測試；原測試留著。
7. `dotnet build opencity.slnx -c Release`、`dotnet build game`、自己的模組測試都通過才 commit。
8. 回報：分支與 commit、公開介面、`SimWorld.cs`／`Buildings.cs`／`SaveGame.cs`／`SimWorld.Actions.cs` 改了哪幾行、改寫了哪些測試、不確定是否逐位元相同的地方。

共用檔只改屬於自己欄位或自己模組呼叫的行，不重排、不順手整理。

## 階段二：第一批（4 組並行）

基礎階段留下的決定：
- `IndustryBlock` 屬 `Core`（土地、工業、商業都用），由主對話在開工前搬好。
- 型別以程式為準：`ITravelTimes.TravelSeconds`、`SimWorld.View` 是 `IBuildings`、`TripOwner.Number` 是車主整數。
- 已知錯誤照舊保留，拆完才修（使用者決定）：`SolidTraffic.Rebuild` 沒把正轉進建築的車重新登記進 `_onLeg`，之後 `Remove` 丟 `KeyNotFoundException`。搬移時不要修，也不要讓它換個時點或例外型別發生。

### Task 5: `Traffic`

**擁有檔案：** `Traffic.cs`、`Traffic.Leap.cs`、`SolidTraffic.cs`、`RigidBodies.cs`、`SimWorld.Gates.cs`、`SimWorld.Terrain.cs` 的 `ThroughTraffic`、`SimWorld.Trips.cs`

**Produces:**
- `Traffic(RoadNetwork roads, RoadComponents components, Action<TripResult> report)`；出入口、`GateFor`、`GateWait`、過境車流搬入。過境的 `Random(12345)` 留在模組內。
- `void Send(in TripRequest trip, double now)`、`void Recall(IReadOnlySet<TripOwner> owners)`、`void Redirect(...)`、`ITravelTimes Drives`、`ITravelTimes Buses`、`void SetLot(int cell, LotKind lot)`（取代 `HasLot`；`enum LotKind : byte { None, Building, BusDepot }`）、`double SignalCycle`、`bool FixedSignals`
- `public static class SignalTimetable`：固定號誌的純計算，可單獨測。
- `Traffic.Spawn(int…)`、`OnArrive` 為既有測試保留成 `internal` 轉接。
- 刪除 `StepGates` 裡對 `People.TryResolve` 的查詢，前提是先證明進城車主沒有非負數。

**測試：** `SolidTrafficTests` 11 個、`TrafficTests` 9 個、`GateTests` 的 7 個、`TuningTests` 的號誌週期、`BusTests` 的公車專用道 2 個、`LeapTests` 的路口估算。另加：直路一台車回一次 `Arrived`；斷路立即 `NoRoute`；60 台從兩線道出入口每分鐘放行 2 台；關閉出入口後排隊車改道或回 `GateClosed`；行進中拆路每趟剛好一個結果。

### Task 6: `Transit`

**擁有檔案：** `Bus.cs`、`Metro.cs`、`MetroTrack.cs`、`SimWorld.Bus.cs`、`SimWorld.Metro.cs`、`SimWorld.Transit.cs`

**Produces:** `BusService`、`MetroService`、`TransferPlanner` 三個互不引用的類別，外層 `TransitSystem`；輸入 `Station(int Id, Int2 Cell, bool IsPortal, int AccessCell)`、`Depot(int Id, int AccessCell)`；輸出經單一 `Action<TransitEvent>`：`BusGo(TripRequest)`、`BusRecall(TripOwner)`、`RideArrived(int Token, float Seconds)`、`Stranded(int Token, int From, int To, double Start)`。`RidePlan` 在 `Core` 定案，內容對 `Travel` 不透明。公車路徑用自建的 `Pathfinder` 與 `Shared.BusLaneBoost`。車站加成輸出 `float[] StationLift`。

**不搬：** 扣款、放建築、公車專用道畫線、`DriveOn`、`HireByMetro`、車輛快照合成。每 tick 先地鐵後公車。

**測試：** 盤點報告 B 第 8 節列出的可改寫測試。另加：途中刪線，每名乘客剛好一個結果。

### Task 7: `Civic` 與 `Garbage`

**擁有檔案：** `SimWorld.Civic.cs`、`SimWorld.Safety.cs`、`SimWorld.Emergency.cs`、`SimWorld.Leisure.cs`、`SimWorld.Services.cs`

**Produces:** `Civic`：`Coverage`、`Safety`、`Emergency`、`Visitors` 四個互不引用的類別；`Survey()` 與 `Assess()` 兩步，中間由 `SimWorld` 重算地價。`Garbage`：`GarbageTrucks` 與日結。派車經單一 `Action<ServiceOrder>`：`Go(TripRequest)`、`Recall(TripOwner)`、`BurnedDown(int Id)`。治安與訪客共用 `Seed*31+7`，消防醫療用 `Seed*31+11`，抽取順序照盤點報告 A 第 6 節。垃圾日結用日結當下的人數；扣分先讀舊的 `TrashPile`。

**測試：** 盤點報告 A 第 8 節列出的可改寫測試與 6 個假輸入例子。

### Task 8: `Finance` 與 `Utilities`

**擁有檔案：** `Budget.cs`、`SimWorld.Utilities.cs`、`SimWorld.Land.cs` 的稅額算式

**Produces:** `Budget` 搬入 `Finance`；`static class TaxRules { const int NeutralRate = 9; const float PressurePerPoint = 0.04f; static float Pressure(int rate) }`，取代四處重複，算式型別與運算順序照原樣；`TaxBase` 收稅額輸入。`Utilities`：`PowerGrid` 類別，`Recompute(...)`、`Reserve(int load, …)`、三種 `Spare` 與 `Reaches`；路口與廠房資料由協調者傳入。讀檔不還原 `PaidToday` 的行為照舊。

**測試：** `BudgetTests` 9 個；另加：兩座電廠一段路、用量超過時先到先得；斷路後另一側沒電；`Pressure(9)==0`、`Pressure(10)==0.04f`。

**階段關卡（主對話）：** 依 Traffic → Finance/Utilities → Civic/Garbage → Transit 逐一合併，每併一組跑一次 `check`；四組都過後跑完整測試。

## 階段三：第二批（3 組並行）

第一批留下的決定（起點 `split-modules` 的 `a5ed700`）：
- 寫入 `BuildingAt` 一律用 `Occupy(cell, id)`，否則車子不會開進那棟建築。
- 稅壓一律用 `Finance` 的 `TaxRules.Pressure`；其他模組不能引用 `Finance`，由協調者算好傳入。
- 模組要取得每棟建築的狀態時，用 `sim/StateView.cs`。
- 用電量規則在 `UtilitySpecs`，`IndustrySpecs.LoadPerLevel` 只是轉接，工業組不要搬它。
- `SimWorld.Day.cs`、`SimWorld.Demand.cs` 屬 Task 11；Task 9、10 只做接線必要的修改。
- 街角小店用到的 `ResidentsInReach` 留給 Task 12 處理。

### Task 9: `Residents` 與 `Travel`

**擁有檔案：** `Residents.cs`、`SimWorld.People.cs`、`SimWorld.Jobs.cs`、`SimWorld.Travel.cs`、`SimWorld.Carpool.cs`、`SimWorld.Portal.cs`、`SimWorld.Shopping.cs` 的居民行程、`SimWorld.Footfall.cs` 的時間表

**Produces:** `Residents`：名冊、分鐘桶、找工作、`WorkDay Close(int id)`、`Evict`、`LayOff`。`Travel`：`TripChooser.Choose(...)`（純函式）、`Carpool`（輸出 `Action<CarLeaves>`）、`ShopTimes`。想購物時經接收函式送出 `WantsToShop(int Resident, int HomeBlock, bool CarFree)`；協調者當場問 `PickMall`（這一批仍在 `sim/`），再呼叫 `Residents.GoShopping(int resident, int mall)`，mall 為 -1 表示沒有選到。`Tuning.CarSeats` 轉接到 `Carpool`。

**測試：** 盤點報告第 8 節的 6 個例子與可改寫清單。

### Task 10: `Industry`

**擁有檔案：** `Industry.cs`、`SimWorld.Industry.cs`、`SimWorld.Freight.cs`

**Produces:** `IndustryDemand`、`FirmRules`（進駐與 `ExitReasonOf`）、`FreightDesk`（派工廠貨車、記分）。輸入 `Offer(int Source, int Cell, float Seconds)`、`WorkDay`、稅壓與原始稅率；輸出 `Action<TripRequest>`。`_lorryOut` 在建築拆除時不清除。土地估值算式（`LandValueAt`）與上班時段抽籤不屬於本組。

**測試：** 盤點報告列出的 `IndustryTests`；另加：`WorkDay(10,4,…)` 且其他條件良好 → `ExitReason.Attendance`；拆除後同編號重建，仍記著在外的貨車。

### Task 11: `Land` 與 `Homes`

**擁有檔案：** `SimWorld.Land.cs`、`SimWorld.Growth.cs`、`SimWorld.Demand.cs`、`SimWorld.Day.cs`、`SimWorld.Terrain.cs` 的分區資料、`LandValueAt`

**Produces:** `LandValue`、`DerelictClock`、`UpgradeRules` 屬 `Land`；`HomeDemand`、`HomeValue` 屬 `Homes`。`Grow` 與 `DailyStep` 的迴圈留在 `sim/`，亂數位置不變。

**測試：** 自有 0.95 且附近無小店 → 0.70；自有 0.5 加成 0.2 → 0.7；廢棄第 3 天要求拆除；平均通勤 80 分是壞日子；無人通勤則自有地價不動。

**階段關卡（主對話）：** 依 Residents/Travel → Industry → Land/Homes 合併，每組一次 `check`，最後一次完整測試。

## 階段四：第三批（2 組並行）

第二批留下的決定（起點 `split-modules` 的 `964800a`）：
- 居民送出 `WantsToShop`（帶住家建築編號），協調者問商場後呼叫 `Life.GoShopping`；`Commuted` 事件已由居民模組記過工作地點，工業只累計產業總數。
- 購物時間表 `ShopTimes` 已在 `Travel`；`ShopFromMinute`、`ShopToMinute` 在 `Core` 的 `Shared`。
- 地價在 `Land`（`LandValue`、`LandSpecs`），`IndustrySpecs`、`Specs` 裡的同名常數只是轉接。

### Task 12: `Shops`

**擁有檔案：** `Commerce.cs`、`SimWorld.Shopping.cs`、`SimWorld.Footfall.cs`、`SimWorld.CornerShops.cs`、`SimWorld.Supply.cs`

**Produces:** `Malls`（`Pick`、`Arrive`、日結與縮編）、`Restocking`（`_deliveries`、`_gateRatio`、`Order(in MallOffer, ReadOnlySpan<Offer>)`、`Finish(TripResult)`）、`CornerShops`。票號先登記，再由協調者派車。

**測試：** 庫存低於一半就訂；兩個貨源取較快者，同秒數時取園區；連續 4 個弱日且抽中 → 縮編；庫存 0 → `Empty`；全部客滿 → -1 且記一次被拒。

### Task 13: 參數命名與測試對照

把搬移後仍沒有名字的平衡數字命名，值不變。列出每個已被模組測試取代的整城測試與取代它的測試名稱，只列在回報裡，不刪測試。

### Task 14: 收尾（主對話）

拆完並通過關卡後，另開修正：上述 `SolidTraffic.Rebuild` 的錯誤（先寫會失敗的測試），再重錄 `roads` 基準。

- [x] 重複的 `ParkingSeconds`、`DriverSlack` 與只剩測試在用的成員已清掉；`IndustryBlocks()` 的多餘計算每 300 步約 1～2 毫秒，決定不改。
- [x] 運算量：拆開量後沒有整體變慢，先前的 5% 是量測誤差。
- [x] 移除沒有人用的轉接；`SimWorld` 只剩順序、傳遞、玩家操作、存檔與門面。
- [x] 更新 `README.md` 的專案結構與測試指令。
- [x] `check` 全部 `same`、完整測試通過、`game` 編譯 0 錯誤。
- [ ] 把可刪的整城測試清單、合併回 `main` 與推送交使用者決定。

### Task 15: 錄車流、重播（拆完後，使用者 2026-12-22 同意排入）

**前提：** Task 14 收尾完成，且 `SolidTraffic.Rebuild` 的錯誤已修好。開工前先補簡短設計給使用者核准；要跑模擬另外取得同意。

**目的：** 調交通數值時只跑 `OpenCity.Traffic`，不必重跑整座城市。

- **錄：** 整城跑一次，存下路網與每趟車的出發時間、起點、終點、車種、車主、是否從城外進來。
- **重播：** 只用交通模組重播選定時段，可一次比較多組參數，輸出平均車速、行車時間、塞車路段。
- **可調：** 號誌週期、車速、路口、出入口放行量、過境車流。每車人數、貨車數、出車頻率不屬交通模組，只能按比例增減錄下的車流，輸出要標明是粗估。
- **驗收：** 參數不變時，重播與整城同一時段的結果對照，列出差距；量出重播耗時。
- **限制：** 重播沒有人的反應（改搭地鐵、辭職），選定數值後仍要整城跑一次確認。
