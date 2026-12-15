# 捷運賭局與公車轉乘 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 捷運變成高門檻、高持有成本、高回報的決定：造價與維護大幅提高、可發建設公債、車站帶動地價、公車能接駁；規劃錯會破產。

**Architecture:** `Budget` 新增公債清單與新的破產規則。捷運的每個花錢動作多一個「發債」旗標，經由同一個付款函式。捷運站加成比照公園的 `_parkBonus[]`。公車與捷運的行程串接沿用兩邊既有的乘客狀態機：一段結束時把人交給下一段。

**Tech Stack:** C# / .NET 10（`sim/`、`sim.tests/`），Godot 4.8 .NET（`game/Scripts/`），`tools/bench`。

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 17.4、17.5、17.6、17.7 節。**前置：** `2026-12-16-industry-and-congestion.md` 全部完成（本計畫的數值依賴它 Task 7 量到的平台期收入）。

## Global Constraints

- 環境：每個 shell 先 `. scripts/env.sh`。測試 `dotnet test`；遊戲 `$GODOT --path game`。
- 一個遊戲日 = 72,000 ticks。測試檔內宣告 `const int Day = 1440 * SimClock.TicksPerGameMinute;`。
- Shell 是 zsh：glob 加引號；不要用 `path`、`status` 當變數名。
- 提交前先載入 `/make-git` 技能並照做。同一行不可同時有 `git commit` 與 `grep -n`。
- 數值是起始值；Task 5 用 bench 調整後回寫規格 17.4 的表。
- 常駐畫面只用圖示與數字；文字只放卡片、對話框與懸停提示。新字串在 `L10n.cs` 補中英兩種並掛 `Tip`。介面中文用「捷運」。
- 不要關使用者正在執行的遊戲。

## Review Focus

1. 昨日收入為 0（新城市）時發債：拒絕並發出 `NotEnoughMoney`，什麼都沒蓋。→ Task 1、Task 2
2. 現金為負但還沒借滿貸款：照樣累計負債天數；借款使現金轉正後歸零。→ Task 1
3. 刪除一條還在還債的路線：公債繼續還到期滿，不退費。→ Task 2
4. 舊存檔裡已有的捷運線：讀檔不補收造價，但從當天起照新費率付維護。→ Task 2
5. 轉乘途中下一段消失（捷運線被刪、站被拆）：乘客改開車到目的地，不會卡住或消失。→ Task 4

---

### Task 1: 公債與新的破產規則

**Files:**
- Modify: `sim/Budget.cs`, `sim/Buildings.cs`（`Specs` 常數）, `sim/SaveGame.cs`, `sim/SimWorld.cs`（`Restore`）
- Test: `sim.tests/City/BudgetTests.cs`, `sim.tests/City/SaveGameTests.cs`

**Interfaces — Produces:**

```csharp
// Specs
public const int BankruptDays = 5;                 // was 3
public const int BondDays = 30;
public const double BondInterest = 0.15;
public const int BondCapIncomeMultiple = 15;

// Budget
public sealed class Bond { public long Daily; public int DaysLeft; }
public readonly List<Bond> Bonds;
public long BondOutstanding { get; }               // Σ Daily × DaysLeft
public long BondDaily { get; }                     // Σ Daily
public long BondRoom { get; }                      // max(0, LastIncome × 15 − BondOutstanding)
public bool CanIssueBond(long amount);             // amount > 0 && amount × 1.15 <= BondRoom
public bool IssueBond(long amount);                // adds a bond with Daily = ceil(amount × 1.15 / 30); Money is untouched
// SaveGame.Data
public List<long[]>? Bonds { get; set; }           // [Daily, DaysLeft] each
```

**Rules:**
- `Settle` adds `BondDaily` to `LastExpense`, then decrements every bond's `DaysLeft` and drops the finished ones.
- `NegativeDays` counts consecutive settles that end with `Money < 0`, whatever `Loans` is. `NegativeDays >= 5` → bankrupt.

- [ ] **Step 1: Write the failing tests** (replace `ThreeDaysNegativeWithMaxLoans_Bankrupt` and `NegativeWithoutMaxLoans_NotBankrupt` with the first two):

```csharp
[Fact] public void FiveDaysNegative_Bankrupt_WhateverTheLoans()
{
    var b = new Budget { Money = -1 };
    for (var i = 0; i < 4; i++) Assert.False(b.Settle(0, 0));
    Assert.True(b.Settle(0, 0));
    Assert.True(b.Bankrupt);
}

[Fact] public void LoanThatLiftsCashAboveZero_ResetsTheCount()
{
    var b = new Budget { Money = -1 };
    for (var i = 0; i < 4; i++) b.Settle(0, 0);
    b.TakeLoan();                                   // +50,000
    Assert.False(b.Settle(0, 0));
    Assert.Equal(0, b.NegativeDays);
}

[Fact] public void Bond_IsRepaidOverThirtyDays_WithFifteenPercent()
{
    var b = new Budget { Money = 0, LastIncome = 100_000 };
    Assert.True(b.IssueBond(600_000));
    Assert.Equal(0, b.Money);
    Assert.Equal(23_000, b.BondDaily);              // 600,000 × 1.15 / 30
    b.Settle(100_000, 0);
    Assert.Equal(77_000, b.Money);
    for (var i = 0; i < 29; i++) b.Settle(100_000, 0);
    Assert.Empty(b.Bonds);
    Assert.Equal(0, b.BondDaily);
}

[Fact] public void Bond_CappedAtFifteenTimesYesterdaysIncome()
{
    var b = new Budget { LastIncome = 10_000 };     // room 150,000
    Assert.True(b.CanIssueBond(130_000));           // 149,500 with interest
    Assert.False(b.CanIssueBond(131_000));
    Assert.True(b.IssueBond(100_000));
    Assert.False(b.CanIssueBond(40_000));
}

[Fact] public void Bond_RefusedWhenThereWasNoIncome()
{
    var b = new Budget { LastIncome = 0 };
    Assert.False(b.IssueBond(1_000));
    Assert.Empty(b.Bonds);
}
```

In `SaveGameTests.cs`: issue a bond, round-trip, assert `BondDaily` and `BondOutstanding` are equal before and after; and a save with `Bonds = null` loads with no bonds.

- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~BudgetTests"` — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 建設公債；現金連續五天為負即破產`

---

### Task 2: 捷運造價、持有成本、每線收支

**Files:**
- Modify: `sim/Metro.cs`, `sim/SimWorld.Metro.cs`, `sim/Commands.cs`, `sim/DemoCity.cs`
- Test: `sim.tests/Transit/MetroLineTests.cs`, `sim.tests/City/MetroTests.cs`

**Interfaces — Produces:**

```csharp
// MetroNetwork
public const int StationCost = 120_000, StationUpkeep = 3_000;
public const int LineCostPerCell = 2_500, TunnelUpkeepPerCell = 50;
public const int TrainCost = 20_000, TrainUpkeep = 2_000;
public const int Fare = 3;
public int TunnelCells { get; }                    // distinct tunnelled station pairs, Manhattan cells; recomputed in Touch()
// MetroLine
public long IncomeYesterday, CostYesterday;        // fares credited to the line first boarded; trains + its tunnels (shared tunnel split evenly) + its stations (shared station split evenly)
public int BreakEvenRiders => (int)Math.Ceiling(CostYesterday / (double)MetroNetwork.Fare);
// SimWorld
public bool PlaceStation(Int2 cell, bool bond = false);
public bool CreateMetroLine(Int2[] stations, bool loop, bool bond = false);
public void SetMetroTrains(int lineId, int count, bool bond = false);
public long QuoteMetroLine(Int2[] stations, bool loop);          // new tunnels + DefaultTrains × TrainCost
public long QuoteMetroLineDaily(Int2[] stations, bool loop);     // new tunnel upkeep + DefaultTrains × TrainUpkeep
internal bool Pay(long cost, bool bond);                         // bond ? Budget.IssueBond(cost) : Budget.TrySpend(cost)
// Commands gain the flag, default false
public sealed record PlaceStation(Int2 Cell, bool Bond = false);
public sealed record CreateMetroLine(Int2[] Stations, bool Loop, bool Bond = false);
public sealed record SetMetroTrains(int Line, int Trains, bool Bond = false);
```

**Rules:**
- Every metro purchase goes through `Pay`; failure emits `NotEnoughMoney` and changes nothing.
- Raising a line's trains charges `TrainCost` per added train; if `Pay` fails the count stays. Lowering refunds nothing.
- `MetroDaily` expense: `TotalTrains × TrainUpkeep + TunnelCells × TunnelUpkeepPerCell` (station upkeep already comes through `Specs.UtilityUpkeep`).
- Deleting a line or demolishing a station refunds nothing and leaves bonds alone.
- `Restore` never charges for lines found in a save.
- `DemoCity` pays for its line in cash; raise its starting money by the new cost so opening cash is unchanged.

- [ ] **Step 1: Write the failing tests** (helper `MetroTown()` — the existing two-or-three-station fixture in `MetroLineTests.cs`, with `Budget.Money = 2_000_000` and stations 20 cells apart):

```csharp
[Fact] public void Station_Costs120k()
{
    var w = SimWorld.CreateNew(3); w.Budget.Money = 200_000;
    Assert.True(w.PlaceStation(new(50, 50)));
    Assert.Equal(80_000, w.Budget.Money);
    Assert.False(w.PlaceStation(new(70, 50)));                    // 80k left
}

[Fact] public void NewLine_ChargesTunnelsAndTheFirstTwoTrains()
{
    var w = MetroTown(); var before = w.Budget.Money;             // stations at x = 40 and x = 60
    Assert.Equal(20 * 2_500 + 2 * 20_000, w.QuoteMetroLine([new(40, 50), new(60, 50)], false));
    Assert.True(w.CreateMetroLine([new(40, 50), new(60, 50)], false));
    Assert.Equal(before - 90_000, w.Budget.Money);
}

[Fact] public void AddingATrain_Costs20k_RemovingRefundsNothing()
{
    var w = MetroTown(); w.CreateMetroLine([new(40, 50), new(60, 50)], false);
    var id = w.Metro.Lines[0].Id; var before = w.Budget.Money;
    w.SetMetroTrains(id, 3); Assert.Equal(before - 20_000, w.Budget.Money);
    w.SetMetroTrains(id, 1); Assert.Equal(before - 20_000, w.Budget.Money);
}

[Fact] public void AddingATrain_WithoutMoney_KeepsTheCount()
{
    var w = MetroTown(); w.CreateMetroLine([new(40, 50), new(60, 50)], false);
    w.Budget.Money = 0; w.SetMetroTrains(w.Metro.Lines[0].Id, 5);
    Assert.Equal(2, w.Metro.Lines[0].Trains);
}

[Fact] public void DailyUpkeep_IsStationsTunnelsAndTrains()
{
    var w = MetroTown(); w.CreateMetroLine([new(40, 50), new(60, 50)], false);
    for (var i = 0; i < Day; i++) w.Step();
    Assert.Equal(2 * 3_000 + 20 * 50 + 2 * 2_000, w.Budget.LastExpense);   // fixture has no roads or other buildings
    Assert.Equal(20, w.Metro.TunnelCells);
}

[Fact] public void BondedLine_LeavesCashAlone_AndSurvivesDeletion()        // Review Focus 3
{
    var w = MetroTown(); w.Budget.LastIncome = 100_000; var before = w.Budget.Money;
    Assert.True(w.CreateMetroLine([new(40, 50), new(60, 50)], false, bond: true));
    Assert.Equal(before, w.Budget.Money);
    Assert.Equal(3_450, w.Budget.BondDaily);                                // 90,000 × 1.15 / 30
    w.DeleteMetroLine(w.Metro.Lines[0].Id);
    Assert.Equal(3_450, w.Budget.BondDaily);
}

[Fact] public void Bond_WithNoIncome_BuildsNothing()                       // Review Focus 1
{
    var w = MetroTown(); w.Budget.LastIncome = 0;
    Assert.False(w.CreateMetroLine([new(40, 50), new(60, 50)], false, bond: true));
    Assert.Empty(w.Metro.Lines);
}

[Fact] public void LoadedLine_IsNotChargedAgain_ButPaysUpkeep()            // Review Focus 4
{
    var w = MetroTown(); w.CreateMetroLine([new(40, 50), new(60, 50)], false);
    var r = SimWorld.Restore(SaveGame.Capture(w));
    Assert.Equal(w.Budget.Money, r.Budget.Money);
    for (var i = 0; i < Day; i++) r.Step();
    Assert.True(r.Budget.LastExpense >= 11_000);
}
```

If the fixture's `DailyUpkeep` total differs because it does contain roads or utilities, assert the difference between a day with the line and a day without it instead.

- [ ] **Step 2: Run** — Expected: build fails.
- [ ] **Step 3: Implement.** Update existing metro tests whose money assertions used the old prices.
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 捷運造價與持有成本大幅提高，可發債，列車需購置`

---

### Task 3: 車站帶動地價

**Files:**
- Modify: `sim/SimWorld.Civic.cs`（`RecomputeCivic`、`LandValueAt`）, `sim/SimWorld.City.cs`（`ViewBonus`、非住宅地價）, `sim/Metro.cs`
- Test: `sim.tests/City/CivicTests.cs`

**Interfaces — Produces:**

```csharp
// MetroNetwork
public const float StationLandBonus = 0.10f;       // within WalkRadiusCells (6) of a station that is on a line
// SimWorld
public float StationBonusAt(Int2 c);
```

**Rules:** only stations served by at least one line give the bonus. `ViewBonus` adds it; industrial buildings now also get `ViewBonus` in their daily land value (they got none). `LandValueAt` adds it next to `_parkBonus`. Recompute on `Metro.Touch()` and in `RecomputeCivic`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void ServedStation_LiftsLandWithinSixCells()
{
    var w = MetroTown(); w.CreateMetroLine([new(40, 50), new(60, 50)], false);
    Assert.Equal(0.10f, w.StationBonusAt(new(46, 50)), 3);
    Assert.Equal(0f, w.StationBonusAt(new(47, 50)), 3);
    Assert.Equal(0.60f, w.LandValueAt(Grid.Index(44, 50)), 2);    // bare land 0.5 + 0.1
}

[Fact] public void StationWithoutALine_GivesNothing()
{
    var w = SimWorld.CreateNew(3); w.Budget.Money = 500_000;
    w.PlaceStation(new(50, 50));
    Assert.Equal(0f, w.StationBonusAt(new(51, 50)));
}
```

- [ ] **Step 2: Run** — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 有路線的捷運站提高周邊地價`

---

### Task 4: 公車轉乘捷運

**Files:**
- Modify: `sim/SimWorld.City.cs`（`StartTrip`）, `sim/SimWorld.Bus.cs`, `sim/SimWorld.Metro.cs`, `sim/Bus.cs`, `sim/Metro.cs`
- Create: `sim/SimWorld.Transit.cs`（組合行程的估時與串接）
- Test: `sim.tests/Transit/TransferTests.cs`

**Interfaces — Produces:**

```csharp
// SimWorld.Transit.cs
public const int TransferCells = 2;                               // a bus stop within 2 cells (Manhattan) of a served station is its interchange
internal readonly record struct TransitPlan(int BusIn1, int BusIn2, int Station1, int Station2, int BusOut1, int BusOut2);   // −1 where a leg is on foot
private float TransitSeconds(int from, int to, out TransitPlan plan);   // best bus→metro→bus door-to-door seconds, +inf when no leg uses a bus or no metro
internal void StartTransitTrip(int token, int from, int to, TransitPlan plan, double now);
public int TransfersToday { get; }                                // riders handed from a bus to a train or back
```

**Rules:**
- A plan has exactly one metro part and a bus leg at one or both ends; the pure-bus and pure-metro options stay as they are. `TransitSeconds` adds the three parts with each part's own waiting estimate plus the walks between stop and station.
- `StartTrip` compares car, bus, metro and transit with the existing car-free and driver rules; transit wins when it is the smallest and under the same limit metro uses.
- Chaining: `BusRider` and `MetroRider` each gain `int NextTo` (final destination cell, −1 when this is the last part) and `TransitPlan Plan`. When a bus rider with `NextTo >= 0` alights, they walk to the station and join `ArriveAtStation`; when a metro rider with a bus leg left walks out, they walk to the stop and join the bus queue. `Start` is carried through so the whole trip counts toward the commute. Each part charges its own fare.
- If the next part is gone or unreachable when the rider gets there (line deleted, station demolished, stop removed), they drive from that point with the existing fallback of the part they just left.
- Give-up rules of each part are unchanged.

- [ ] **Step 1: Write the failing tests.** Fixture `TransferTown()`: an east–west street 60 cells long with power and water; housing at the west end 15 cells from station A (outside its 6-cell walk); a bus stop by the housing and one 1 cell from station A; a bus line between the two stops; station B at the east end with jobs (manufacturing land) beside it; a metro line A–B with 2 trains; `Budget.Money = 5_000_000`.

```csharp
[Fact] public void CarFreeCommuter_TakesBusThenMetro()
{
    var w = TransferTown();
    for (var i = 0; i < Day * 5; i++) w.Step();
    Assert.True(w.TransfersToday + TransfersOverRun(w) > 0);
    Assert.True(w.Buses.RidersYesterday > 0);
    Assert.True(w.Metro.RidersYesterday > 0);
}

[Fact] public void WithoutTheBusLine_ThoseCommutersDoNotReachTheMetro()
{
    var w = TransferTown(busLine: false);
    for (var i = 0; i < Day * 5; i++) w.Step();
    Assert.Equal(0, w.TransfersToday);
    Assert.True(w.Metro.RidersYesterday < RidersWithBus);          // measure RidersWithBus from the first fixture in the same test class
}

[Fact] public void MetroLineDeletedMidTrip_RidersStillArrive()      // Review Focus 5
{
    var w = TransferTown();
    for (var i = 0; i < Day * 3 + 8 * 60 * SimClock.TicksPerGameMinute; i++) w.Step();   // 08:00 on day 4... rush hour
    var employedBefore = w.Employed;
    w.DeleteMetroLine(w.Metro.Lines[0].Id);
    for (var i = 0; i < Day; i++) w.Step();
    Assert.Equal(0, w.MetroTripsInProgress);
    Assert.True(w.Employed >= employedBefore * 0.9);
}
```

`TransfersOverRun` and `RidersWithBus` are local helpers of the test class: sample `TransfersToday` just before each midnight, and the metro ridership measured from the with-bus fixture.

- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~TransferTests"` — Expected: build fails.
- [ ] **Step 3: Implement** `sim/SimWorld.Transit.cs` and the rider hand-offs.
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Bench the cost:** `dotnet run -c Release --project tools/bench -- 3` — Expected: `worst1x-sec` no more than 20% above the value before this task (record both in the commit body if it moved).
- [ ] **Step 6: Commit** — `feat(sim): 公車可接駁捷運，一趟行程頭尾各一段公車`

---

### Task 5: 賭局情境與平衡

**Files:**
- Modify: `tools/bench/Program.cs`, `sim/Metro.cs`（數值）, `docs/superpowers/specs/2026-12-15-opencity-design.md`（17.4 表與基準）

**Interfaces — Produces:** `tools/bench` 新情境 `--scenario=metro-good|metro-bad`；每天多印一行：

```
       budget: cash=… in=… out=… bond=…/day left=… negDays=… | metro: riders=… income=… cost=… breakEven=…
```

- 兩者都從前一份計畫的 `boom` 情境跑到第 20 天（已進平台期）開始。
- `metro-good`：發債蓋一條 4 站、3 列車的線，穿過最大的產業用地與最大的住宅區，並在兩個端點站旁各設一條接駁公車線；再跑 40 天。
- `metro-bad`：發債蓋同樣規模的線，四站都放在距任何建築 10 格以上的空地；再跑 20 天，不做任何調整。

- [ ] **Step 1: Implement** the two scenarios and the output line.
- [ ] **Step 2: Run both and record.**

```bash
dotnet run -c Release --project tools/bench -- 60 --scenario=metro-good
dotnet run -c Release --project tools/bench -- 40 --scenario=metro-bad
```

Acceptance (spec 17.7):
- `metro-good`：平均通勤低於平台期；第 60 天人口比第 20 天多三成以上；公債還清後每日淨收入（`in − out`）高於第 20 天；全程不破產。
- `metro-bad`：15 天內 `Bankrupt`。
- 第一條線的造價約為平台期 10 天淨收入、每日持有成本約為淨收入三成：以前一份計畫 Task 7 量到的平台期數字換算，等比例調整 `StationCost`、`LineCostPerCell`、`TrainCost` 與三個維護費（維持它們之間現在的比例）。
- `metro-bad` 撐過 15 天：先提高維護費；仍不行則把 `BondInterest` 提高到 0.25。`metro-good` 破產：降低造價，不要動票價以外的回報。

- [ ] **Step 3: Write back** the final numbers to the table in spec 17.4, and update the money assertions in the Task 2 tests to the new constants (compute from the constants, not literals, where the test is about the formula).
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): bench 加入捷運成功與失敗情境，數值依平台期收入定案`

---

### Task 6: 遊戲：確認對話框、路線收支、公債

**Files:**
- Modify: `game/Scripts/Hud.cs`, `game/Scripts/HudData.cs`, `game/Scripts/ToolController.cs`, `game/Scripts/Main.cs`（`UxTour`、`Playtest`）, `game/Scripts/L10n.cs`, `game/Scripts/Icons.cs`, `game/Scripts/Domains.cs`, `README.md`

**What to build:**
- Placing a station and finishing a line open `Hud.Ask` before sending the command:

```
┌ 興建捷運路線 ───────────────────┐
│ 造價          $ 690,000          │
│ 每日持有成本  $  21,000          │
│ 打平人次      7,000 人／日        │
│                                  │
│ ( ) 付現    現金 $ 412,000  ✕ 不足 │
│ (•) 發債    每日還款 $ 26,450 × 30 │
│             可發額度 $ 1,095,000  │
│                                  │
│        [ 取消 ]   [ 興建 ]        │
└──────────────────────────────────┘
```

  - Cash is preselected when it covers the cost, otherwise bond. An option that cannot pay is disabled with its reason; 興建 is disabled when neither can.
  - The same dialog (cost and daily lines only) when the train slider is raised.
- Line panel adds: 昨日票收、昨日成本、打平人次, with the net shown green or red.
- Budget panel adds a bond row: 每日還款、剩餘天數（最長的一筆）、未還總額；and the count of consecutive negative days as `n / 5` in red when `n > 0`.
- Metro domain map: a view "車站地價加成" tinting cells with `StationBonusAt > 0`; bus stops that are interchanges get a transfer mark in both the metro and bus maps.
- Bankruptcy warning toast on the first negative day: 現金為負，連續 5 天將破產.
- All strings zh and en in `L10n.cs`, each control with `Tip`.

- [ ] **Step 1:** Implement dialog and command flags. `dotnet build game` — Expected: 0 errors.
- [ ] **Step 2:** Implement panels, map view and toast.
- [ ] **Step 3:** Add to `UxTour`: the dialog in cash state, the dialog in bond-only state, the line panel with a loss-making line, the budget panel with a bond. Run `$GODOT --path game -- --ux=/tmp/opencity-ux` and look at each new image in both languages.
- [ ] **Step 4:** `Playtest` already draws a metro line: make it pass through the dialog (confirm with cash) and print `metroCost=` and `bondDaily=`. Run `$GODOT --path game -- --playtest=/tmp/opencity-play` — Expected: `metroLines=1`, `metroCost=` > 0.
- [ ] **Step 5:** Update `README.md` metro paragraph: cost, bonds, bankruptcy after five negative days, bus feeders.
- [ ] **Step 6: Commit** — `feat(game): 捷運興建確認與發債、路線收支、公債與破產倒數`

---

### Task 7: 整體驗證

- [ ] **Step 1:** `dotnet test` — Expected: all pass.
- [ ] **Step 2:** `$GODOT --path game -- --playtest=/tmp/opencity-play` — Expected: no error in the log.
- [ ] **Step 3:** `$GODOT --path game -- --fps` with no other opencity running — within 10% of the figure recorded at the end of the previous plan.
- [ ] **Step 4:** Load a save from before this plan that has a metro line — Expected: loads, cash unchanged, the line runs and the next daily settle shows the new upkeep.
- [ ] **Step 5:** `scripts/export.sh`, then the exported mac app with `--ux=/tmp/opencity-ux-export` — Expected: same images as Task 6. If the script stops because the game is running from `build/`, report it.
- [ ] **Step 6:** Update project memory (`opencity-desktop-city-builder.md`): 現況、回復方式、未驗證項（Windows 實機、數值是否好玩要等使用者試玩）。
