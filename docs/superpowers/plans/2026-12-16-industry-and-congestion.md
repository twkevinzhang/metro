# 產業園區與塞車回饋 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 產業成為城市成長的唯一起因：玩家付費劃設四類產業用地，企業依外部景氣、租稅、通勤與貨運狀況進駐或出走；塞車使成長停在平台期。

**Architecture:** 每格多記一個產業類別（比照 `LowDensity[]`），`Zones[i]` 仍是 `Industrial`，既有的建築生成、水電、通勤邏輯照用。`DemandI` 拆成四個類別各自的需求，輸入改為景氣、稅率、通勤分數、貨運分數，與人口脫鉤。住宅需求只由空職缺拉動。

**Tech Stack:** C# / .NET 10（`sim/`，xUnit 測試在 `sim.tests/`），Godot 4.8 .NET（`game/Scripts/`），`tools/bench` 無頭平衡測試。

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 17.2、17.3、17.6、17.7 節。接續計畫：`2026-12-16-metro-gamble.md`（17.4、17.5）。

## Global Constraints

- 環境：每個 shell 先 `. scripts/env.sh`。測試 `dotnet test`；遊戲 `$GODOT --path game`。
- 一個遊戲日 = 72,000 ticks。測試檔內宣告 `const int Day = 1440 * SimClock.TicksPerGameMinute;`，本計畫的測試碼都用這個 `Day`。
- Shell 是 zsh：glob 加引號；不要用 `path`、`status` 當變數名。
- 提交前先載入 `/make-git` 技能並照做。同一行不可同時有 `git commit` 與 `grep -n`。
- 數值是起始值；Task 7 用 bench 調整，調整後回寫規格 17.2 的表。
- 常駐畫面只用圖示與數字；文字只放卡片與懸停提示。每個新按鈕、新字串在 `L10n.cs` 補中英兩種並掛 `Tip`。
- 介面中文用「捷運」，不用「地鐵」。
- 不要關使用者正在執行的遊戲；`scripts/export.sh` 遇到 `build/` 有遊戲在跑會中止，中止時回報即可。
- 新增 `.cs` 到 `game/Scripts/` 後跑一次 `$GODOT --headless --path game --import` 以產生 `.uid`，一併提交。

## Review Focus

1. 舊存檔（沒有產業欄位）讀入後，工業格全部是傳統製造，建築容量與讀檔前相同。→ Task 1
2. 錢不夠時劃設產業：一格都不變、不拆任何建築。→ Task 1
3. 某類沒有任何建築或當天沒有樣本：分數為 1、需求計算不出現 NaN 或除以零。→ Task 4、Task 5
4. 沒有高速公路的地圖（舊存檔）：物流永遠不符條件，但不當機。→ Task 3
5. 四類稅率全拉到 20%：企業分批歇業、居民失業後離開，人口不為負、不當機、20 天內模擬照常跑。→ Task 6

---

### Task 1: 產業類別、付費劃設、存檔

**Files:**
- Create: `sim/Industry.cs`, `sim.tests/City/IndustryTests.cs`
- Modify: `sim/Buildings.cs`（`Building.Industry`、`Capacity`、`UtilityLoad`）, `sim/SimWorld.Terrain.cs`（陣列）, `sim/SimWorld.Actions.cs`, `sim/SimWorld.City.cs`（`Grow`、`DailyStep`）, `sim/Commands.cs`, `sim/SaveGame.cs`, `sim/SimWorld.cs`（`Restore`）
- Test: `sim.tests/City/IndustryTests.cs`, `sim.tests/City/SaveGameTests.cs`

**Interfaces — Produces:**

```csharp
// sim/Industry.cs
public enum IndustryKind : byte { None = 0, Manufacturing = 1, Logistics = 2, Electronics = 3, Headquarters = 4 }

public static class IndustrySpecs
{
    public const int Kinds = 5;                       // array size, index by (int)IndustryKind
    public static readonly IndustryKind[] All = [IndustryKind.Manufacturing, IndustryKind.Logistics, IndustryKind.Electronics, IndustryKind.Headquarters];
    public static int Capacity(IndustryKind k, int level);   // M 10/40/120, L 6/20/60, E 16/64/200, H 30/120/400
    public static float TaxFactor(IndustryKind k);            // 1.0, 1.6, 2.2, 3.0
    public static float Pollution(IndustryKind k);            // 1, 0, 0.5, 0
    public static int LoadPerLevel(IndustryKind k);           // 2, 1, 4, 2
    public static float FreightRate(IndustryKind k);          // 0.15, 0.45, 0.05, 0
    public static int PrepCost(IndustryKind k);               // 200, 300, 600, 1200 per cell
    public static int CellUpkeep(IndustryKind k);             // 2, 3, 8, 15 per cell per day
}

// SimWorld
public IndustryKind[] Industry { get; }                                   // per cell
public long QuoteIndustry(Int2 a, Int2 b, IndustryKind kind);             // cells that would change × PrepCost
public bool PaintIndustry(Int2 a, Int2 b, IndustryKind kind);
// Building
public IndustryKind Industry;                                             // None unless Zone == Industrial
// Commands
public sealed record PaintIndustry(Int2 A, Int2 B, IndustryKind Kind) : ISimCommand;
// SaveGame.Data
public byte[]? Industry { get; set; }
```

**Rules the tests pin:**
- `PaintIndustry` skips road and water cells and hand-placed buildings, charges `PrepCost` only for cells whose kind changes, demolishes zoned buildings on changed cells, sets `Zones[i] = Industrial`, `LowDensity[i] = false`. `kind == None` is invalid (use `PaintZone(None)` to clear). Not enough money → `SimEvent.NotEnoughMoney`, nothing changes.
- `PaintZone(Industrial)` stays as the free legacy path and marks `Manufacturing`. `PaintZone` to any other zone, `Bulldoze`, `PlaceRoad`, `PlaceUtility`, `PlaceStation` clear `Industry[i]`.
- A building created on an industry cell copies the cell's kind. `Building.Capacity` and `UtilityLoad` use `IndustrySpecs` when `Industry != None`.
- `DailyStep` adds `CellUpkeep` for every industry cell, built or empty.
- Load: `Industry == null` → every `Industrial` cell and building becomes `Manufacturing`.

- [ ] **Step 1: Write the failing tests** in `sim.tests/City/IndustryTests.cs` (copy the `Town()` and `Ticks()` helpers from `CityTests.cs`):

```csharp
[Fact] public void PaintIndustry_ChargesPrepCostPerChangedCell()
{
    var w = Town(); var y = Grid.Size / 2; var before = w.Budget.Money;
    Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
    Assert.Equal(before - 10 * 600, w.Budget.Money);
    Assert.Equal(IndustryKind.Electronics, w.Industry[Grid.Index(30, y - 1)]);
    Assert.Equal(ZoneType.Industrial, w.Zones[Grid.Index(30, y - 1)]);
    Assert.True(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Electronics));
    Assert.Equal(before - 10 * 600, w.Budget.Money);            // repainting the same kind is free
}

[Fact] public void PaintIndustry_NotEnoughMoney_ChangesNothing()
{
    var w = Town(); var y = Grid.Size / 2; w.Budget.Money = 1_000;
    Assert.False(w.PaintIndustry(new(30, y - 1), new(39, y - 1), IndustryKind.Headquarters));
    Assert.Equal(1_000, w.Budget.Money);
    Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
}

[Fact] public void EmptyIndustryLand_CostsUpkeepEveryDay()
{
    var w = SimWorld.CreateEmpty(1); w.Budget.Money = 1_000_000;
    w.PaintIndustry(new(80, 80), new(89, 89), IndustryKind.Headquarters);   // 100 cells, no road: never builds
    var after = w.Budget.Money;
    Ticks(w, Day);
    Assert.Equal(after - 100 * 15, w.Budget.Money);
}

[Fact] public void IndustryBuilding_UsesKindCapacity()
{
    Assert.Equal(400, IndustrySpecs.Capacity(IndustryKind.Headquarters, 3));
    Assert.Equal(6, IndustrySpecs.Capacity(IndustryKind.Logistics, 1));
    var b = new Building { Zone = ZoneType.Industrial, Industry = IndustryKind.Electronics, Level = 2 };
    Assert.Equal(64, b.Capacity);
    Assert.Equal(8, b.UtilityLoad);
}

[Fact] public void PaintZoneResidential_ClearsIndustry()
{
    var w = Town(); var y = Grid.Size / 2;
    w.PaintIndustry(new(30, y - 1), new(30, y - 1), IndustryKind.Logistics);
    w.PaintZone(new(30, y - 1), new(30, y - 1), ZoneType.Residential);
    Assert.Equal(IndustryKind.None, w.Industry[Grid.Index(30, y - 1)]);
}
```

In `SaveGameTests.cs`:

```csharp
[Fact] public void OldSave_WithoutIndustry_LoadsAsManufacturing()
{
    var w = SimWorld.CreateNew(3);
    w.PaintZone(new(40, 40), new(41, 40), ZoneType.Industrial);
    var d = SaveGame.Capture(w); d.Industry = null;
    var r = SimWorld.Restore(d);
    Assert.Equal(IndustryKind.Manufacturing, r.Industry[Grid.Index(40, 40)]);
}

[Fact] public void Industry_RoundTrips()
{
    var w = SimWorld.CreateNew(3); w.Budget.Money = 1_000_000;
    w.PaintIndustry(new(40, 40), new(41, 40), IndustryKind.Headquarters);
    var r = SimWorld.Restore(SaveGame.Capture(w));
    Assert.Equal(IndustryKind.Headquarters, r.Industry[Grid.Index(41, 40)]);
}
```

- [ ] **Step 2: Run** `dotnet test --filter "FullyQualifiedName~IndustryTests|FullyQualifiedName~SaveGameTests"` — Expected: build fails (`IndustryKind` not defined).
- [ ] **Step 3: Implement** `sim/Industry.cs` and the modifications listed under Files.
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass (103 existing + 7 new).
- [ ] **Step 5: Commit** — `feat(sim): 四類產業用地，付費劃設與每日維護費`

---

### Task 2: 各類稅率與稅收倍率

**Files:**
- Modify: `sim/Budget.cs`, `sim/Commands.cs`, `sim/SimWorld.City.cs`（`DailyStep` 的工業稅收）, `sim/SaveGame.cs`, `sim/SimWorld.cs`（`Restore`）
- Test: `sim.tests/City/BudgetTests.cs`, `sim.tests/City/IndustryTests.cs`

**Interfaces — Produces:**

```csharp
// Budget
public readonly int[] IndustryTax;                        // length IndustrySpecs.Kinds, all 9
public int Tax(IndustryKind k);
public void SetIndustryTax(IndustryKind k, int percent);  // clamp 0..20
public int TaxI { get; }                                  // = IndustryTax[Manufacturing]; kept for existing callers
// Budget.SetTax(ZoneType.Industrial, p) sets all four kinds.
public sealed record SetIndustryTax(IndustryKind Kind, int Percent) : ISimCommand;
// SaveGame.Data
public int[]? IndustryTaxes { get; set; }                 // null → all four = Taxes[2]
```

Income of an industrial building: `Occupants × Attendance × 0.35 × Budget.Tax(b.Industry) × IndustrySpecs.TaxFactor(b.Industry) × jobTax` (drop `DensityTax` for industry).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void SetIndustryTax_IsPerKind_AndClamped()
{
    var b = new Budget();
    b.SetIndustryTax(IndustryKind.Electronics, 4);
    b.SetIndustryTax(IndustryKind.Headquarters, 99);
    Assert.Equal(4, b.Tax(IndustryKind.Electronics));
    Assert.Equal(20, b.Tax(IndustryKind.Headquarters));
    Assert.Equal(9, b.Tax(IndustryKind.Manufacturing));
}

[Fact] public void SetTaxIndustrial_SetsAllKinds()
{
    var b = new Budget(); b.SetTax(ZoneType.Industrial, 12);
    foreach (var k in IndustrySpecs.All) Assert.Equal(12, b.Tax(k));
}

[Fact] public void IndustryTaxes_RoundTrip_AndOldSaveCopiesTaxI()
{
    var w = SimWorld.CreateNew(3);
    w.Budget.SetIndustryTax(IndustryKind.Logistics, 5);
    Assert.Equal(5, SimWorld.Restore(SaveGame.Capture(w)).Budget.Tax(IndustryKind.Logistics));
    var d = SaveGame.Capture(w); d.IndustryTaxes = null; d.Taxes = [9, 9, 13];
    Assert.Equal(13, SimWorld.Restore(d).Budget.Tax(IndustryKind.Headquarters));
}
```

- [ ] **Step 2: Run** the three tests — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 產業稅率改為四類各自設定`

---

### Task 3: 進駐條件、空地地價、污染、貨車頻率、總部上班時間

**Files:**
- Modify: `sim/Industry.cs`, `sim/SimWorld.City.cs`（`Grow`、`SendFreight`、`MatchJobs`）, `sim/SimWorld.Civic.cs`（`LandValueAt`）, `sim/SimWorld.Emergency.cs`（`_industryNear` 權重）, `sim/SimWorld.Terrain.cs`（`HighwayDistance`）
- Test: `sim.tests/City/IndustryTests.cs`

**Interfaces — Produces:**

```csharp
public enum IndustryBlock : byte { None, NotIndustry, Highway, Education, LandValue }
public static class IndustrySpecs {
    public const int LogisticsHighwayCells = 20;
    public const float ElectronicsEducation = 0.4f, HeadquartersEducation = 0.75f, HeadquartersLandValue = 0.6f;
    public const int LandValueRadius = 6; public const float BareLandValue = 0.5f;
    public const int HeadquartersWorkFrom = 510, HeadquartersWorkTo = 540;   // minute of day, 8:30–9:00
}
// SimWorld
public int HighwayDistance(int cell);          // Manhattan cells to the nearest highway cell; int.MaxValue when the map has none
public float LandValueAt(int cell);            // mean LandValue of non-abandoned zoned buildings within Manhattan 6, else 0.5; plus _parkBonus[cell]; clamp 0..1
public IndustryBlock IndustryBlockAt(int cell);
```

**Rules:**
- `Grow` skips an industry cell whose `IndustryBlockAt` is not `None`. Existing buildings are not evicted when a condition later fails.
- `_industryNear` adds `Pollution(kind) / 4` per building instead of `1 / 4`.
- `SendFreight` probability is `FreightRate(kind) × Level`.
- When `MatchJobs` gives a resident a `Headquarters` job, set `WorkMinute` to a random minute in 510..540 and add the resident to that `_departWork` bucket (the old bucket entry is dropped lazily by the existing `WorkMinute[r] != minute` check).
- `LandValueAt` may be computed lazily per call; `Grow` calls it only for `Headquarters` cells.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Logistics_BlockedFarFromHighway()
{
    var w = SimWorld.CreateNew(3);
    var x = Enumerable.Range(0, Grid.Size).First(i => w.Roads.Highway[Grid.Index(i, 80)]);
    Assert.Equal(IndustryBlock.None, Block(w, x + 20, IndustryKind.Logistics));
    Assert.Equal(IndustryBlock.Highway, Block(w, x + 21, IndustryKind.Logistics));
}

[Fact] public void NoHighway_LogisticsBlocked_NoCrash()
{
    var w = SimWorld.CreateEmpty(1);
    Assert.Equal(int.MaxValue, w.HighwayDistance(Grid.Index(80, 80)));
    Assert.Equal(IndustryBlock.Highway, Block(w, 80, IndustryKind.Logistics));
}

[Fact] public void Electronics_And_Headquarters_NeedEducation()
{
    var w = SimWorld.CreateEmpty(1);                       // Education == 0
    Assert.Equal(IndustryBlock.Education, Block(w, 80, IndustryKind.Electronics));
    Assert.Equal(IndustryBlock.Education, Block(w, 80, IndustryKind.Headquarters));
    Assert.Equal(IndustryBlock.None, Block(w, 80, IndustryKind.Manufacturing));
}

[Fact] public void BareLand_IsWorthHalf()
{
    var w = SimWorld.CreateEmpty(1);
    Assert.Equal(0.5f, w.LandValueAt(Grid.Index(80, 80)), 3);
}

static IndustryBlock Block(SimWorld w, int x, IndustryKind k)
{
    w.Budget.Money = 1_000_000; w.PaintIndustry(new(x, 80), new(x, 80), k);
    return w.IndustryBlockAt(Grid.Index(x, 80));
}
```

Add one test that a `Headquarters` cell with education satisfied but bare surroundings returns `IndustryBlock.LandValue`; expose an `internal` setter or test hook for `Education` if none exists (`InternalsVisibleTo` is already used by the test project if `SaveGame.Capture` is callable from tests).

- [ ] **Step 2: Run** — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 產業進駐條件、空地地價、各類污染與貨車頻率`

---

### Task 4: 通勤分數與貨運分數

**Files:**
- Modify: `sim/Buildings.cs`（貨運累計欄位）, `sim/SimWorld.City.cs`（`SendFreight`、`OnArrive`、`DailyStep`）, `sim/Industry.cs`
- Create: `sim/SimWorld.Industry.cs`（分數、需求、出走都放這個 partial）
- Test: `sim.tests/City/IndustryTests.cs`

**Interfaces — Produces:**

```csharp
// SimWorld.Industry.cs
internal const int FreightOwnerBase = -500_000_000;       // truck owner = FreightOwnerBase - buildingId
public float CommuteMinutes(IndustryKind k);              // yesterday's mean, 0 when nobody commuted
public float FreightRatio(IndustryKind k);                // yesterday's actual / free-flow seconds, 1 when no truck ran
public float CommuteScore(IndustryKind k);                // clamp(1 - (minutes - 30) / 45, 0, 1); 1 when no sample
public float FreightScore(IndustryKind k);                // clamp(1 - (ratio - 1.5) / 2.5, 0, 1); 1 when no sample
public static float CommuteScoreOf(float minutes);        // pure, for tests
public static float FreightScoreOf(float ratio);          // pure, for tests
// Building
public float FreightFreeToday, FreightActualToday, FreightRatio = 1f;   // ratio is yesterday's
```

**Rules:**
- Trucks sent by `SendFreight` carry owner `FreightOwnerBase - b.Id`. At spawn add the trip's free-flow seconds to `b.FreightFreeToday`: Manhattan cells between origin and destination × `Grid.CellMeters` ÷ the street speed limit `Roads.SpeedLimit` returns for an uncongested two-lane link.
- In `OnArrive`, handle `token <= FreightOwnerBase` **before** the `GarbageOwnerBase` branch (garbage tokens stay above −500,000,000). On arrival add the actual seconds to `FreightActualToday`; a failed trip adds 4 × its free-flow estimate (keep the estimate per building as the day's mean when the exact trip is not known).
- Commute: in the `ToWork` arrival case, when the job building is industrial, add `min(minutes, 90)` to that kind's daily sum and count.
- `DailyStep` rolls both into yesterday's values and clears the accumulators.
- Through-traffic trucks keep owner −1 and are not counted.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(0f, 1f)] [InlineData(30f, 1f)] [InlineData(52.5f, 0.5f)] [InlineData(75f, 0f)] [InlineData(120f, 0f)]
public void CommuteScore_IsLinearBetween30And75(float minutes, float score) =>
    Assert.Equal(score, SimWorld.CommuteScoreOf(minutes), 3);

[Theory]
[InlineData(1f, 1f)] [InlineData(1.5f, 1f)] [InlineData(2.75f, 0.5f)] [InlineData(4f, 0f)] [InlineData(9f, 0f)]
public void FreightScore_IsLinearBetween1_5And4(float ratio, float score) =>
    Assert.Equal(score, SimWorld.FreightScoreOf(ratio), 3);

[Fact] public void NoSamples_ScoresAreOne()
{
    var w = SimWorld.CreateEmpty(1);
    foreach (var k in IndustrySpecs.All)
    {
        Assert.Equal(1f, w.CommuteScore(k)); Assert.Equal(1f, w.FreightScore(k));
        Assert.False(float.IsNaN(w.FreightRatio(k)));
    }
}

[Fact] public void WorkingTown_RecordsCommuteAndFreightForItsKind()
{
    var w = IndustryTown(IndustryKind.Manufacturing);       // Town() + 10 industry cells + 20 residential cells on the street
    Ticks(w, Day * 4);
    Assert.InRange(w.CommuteMinutes(IndustryKind.Manufacturing), 0.1f, 90f);
    Assert.InRange(w.FreightRatio(IndustryKind.Manufacturing), 0.5f, 4f);
    Assert.Equal(0f, w.CommuteMinutes(IndustryKind.Headquarters));
}
```

- [ ] **Step 2: Run** — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 各類產業的通勤分數與貨運分數`

---

### Task 5: 需求改由外部決定

**Files:**
- Modify: `sim/SimWorld.Industry.cs`, `sim/SimWorld.City.cs`（`UpdateDemand`、`Grow`、`MoveIn`、`MatchJobs`）, `sim/SimWorld.cs`（`DemandI`）, `sim/Industry.cs`
- Test: `sim.tests/City/IndustryTests.cs`, `sim.tests/City/CityTests.cs`, `sim.tests/City/BudgetTests.cs`

**Interfaces — Produces:**

```csharp
public static class IndustrySpecs {
    public static float CommuteWeight(IndustryKind k);    // 0.3, 0.1, 0.7, 1.0   (freight weight = 1 - commute weight)
    public static int MarketPeriodDays(IndustryKind k);   // 23, 31, 37, 43
    public const int OutsideJobs = 200;
}
public float Market(IndustryKind k);                      // 0.8 + 0.2 × sin(2π × (Clock.Day + phase) / period); phase = (Seed × 31 + (int)k × 7) mod period
public float IndustryDemand(IndustryKind k);              // −1..1
public float DemandI { get; }                             // max of the four; kept for the HUD
```

**Formulas (starting values):**

```
access_k = CommuteWeight_k × CommuteScore_k + (1 − CommuteWeight_k) × FreightScore_k
vacancy_k = (capacity_k − occupants_k) / capacity_k          over non-abandoned buildings of the kind; 0 when the kind has none
labor_k   = max(0, vacancy_k − 0.15) × 2
IndustryDemand_k = clamp(Market_k × (1.4 × access_k − 0.4) − 0.04 × (Tax_k − 9) − labor_k, −1, 1)

outsideLeft = gate connected ? max(0, 200 − OutsideJobs) : 0
DemandR = clamp((vacant + outsideLeft − unemployed) / (60 + pop × 0.15), −1, 1) − (TaxR − 9) × 0.04
DemandC = clamp((pop × 0.22 − jobsC) / (30 + pop × 0.1), −1, 1) − (TaxC − 9) × 0.04
```

- `Grow` and level-ups use `IndustryDemand(kind of the cell / building)` for industrial cells, `DemandR`/`DemandC` otherwise.
- `MoveIn` returns when `DemandR <= 0` (was `<= -0.2`).
- `MatchJobs`: `outsideJobsLeft = IndustrySpecs.OutsideJobs - OutsideJobs` (no population term).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Market_StaysBetween0_6And1_AndDependsOnlyOnSeedAndDay()
{
    var a = SimWorld.CreateEmpty(7); var b = SimWorld.CreateEmpty(7);
    foreach (var k in IndustrySpecs.All)
    {
        Assert.InRange(a.Market(k), 0.6f, 1.0f);
        Assert.Equal(a.Market(k), b.Market(k));
    }
}

[Fact] public void FreshMap_IndustryDemandIsPositive_WithoutAnyPopulation()
{
    var w = Town(); Ticks(w, SimWorld.CityStepTicks);
    Assert.Equal(0, w.Population);
    Assert.True(w.IndustryDemand(IndustryKind.Manufacturing) > 0.5f);
}

[Fact] public void HigherIndustryTax_LowersThatKindOnly()
{
    var w = Town(); Ticks(w, SimWorld.CityStepTicks);
    var m = w.IndustryDemand(IndustryKind.Manufacturing); var e = w.IndustryDemand(IndustryKind.Electronics);
    w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 19); Ticks(w, SimWorld.CityStepTicks);
    Assert.Equal(m - 0.4f, w.IndustryDemand(IndustryKind.Manufacturing), 2);
    Assert.Equal(e, w.IndustryDemand(IndustryKind.Electronics), 2);
}

[Fact] public void NoIndustry_TownStaysAVillage()          // spec 17.7 item 1
{
    var w = Town(); var y = Grid.Size / 2;
    w.PaintZone(new(28, y - 3), new(55, y - 1), ZoneType.Residential);
    w.PaintZone(new(28, y + 3), new(50, y + 3), ZoneType.Commercial);
    Ticks(w, Day * 10);
    Assert.InRange(w.Population, 1, 800);
}

[Fact] public void Industry_PullsInResidents()
{
    var w = IndustryTown(IndustryKind.Manufacturing);
    Ticks(w, Day * 6);
    Assert.True(w.Jobs > 50);
    Assert.True(w.Population > 100);
}
```

- [ ] **Step 2: Run** — Expected: build fails, then after stubs the five tests fail on values.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test`. Existing tests that asserted the old self-growth (for example `HigherTax_LowersDemand` on `DemandI`, growth tests that zone only housing far from the gate) must be rewritten to the new rule, not deleted: keep what each one was protecting (tax lowers demand; a served zone grows when its demand is positive) and express it with the new inputs. Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 產業需求由景氣、租稅、通勤與貨運決定，住宅只跟著職缺走`

---

### Task 6: 企業出走

**Files:**
- Modify: `sim/Buildings.cs`（`ExitReason`）, `sim/SimWorld.City.cs`（`DailyStep` 的 `bad` 判斷）, `sim/Industry.cs`, `sim/SaveGame.cs`（`BuildingData.Industry` 若 Task 1 未存建築欄位則一併存）
- Test: `sim.tests/City/IndustryTests.cs`, `sim.tests/City/RobustnessTests.cs`

**Interfaces — Produces:**

```csharp
public enum ExitReason : byte { None, Attendance, Freight, Utilities, Tax }
public static class IndustrySpecs {
    public static int TaxTolerance(IndustryKind k);       // 14, 13, 12, 11
    public const float ExitAttendance = 0.5f, ExitFreightRatio = 4f;
    public const int ExitDays = 4;
}
// Building
public ExitReason Exit;     // why today counted as a bad day (None when it did not); the UI reads it
```

**Rule:** for an industrial building, a day is bad when, in this order: `!HasUtilities` → `Utilities`; `Budget.Tax(kind) > TaxTolerance(kind)` → `Tax`; `Occupants > 0 && Attendance < 0.5` → `Attendance`; `FreightRatio >= 4` → `Freight`. `BadDays >= 4` → `Abandon` (existing flow demolishes it 3 days later). Residential and commercial keep their current rule.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void TaxAboveTolerance_EnterprisesLeaveAfterFourDays()
{
    var w = IndustryTown(IndustryKind.Manufacturing);
    Ticks(w, Day * 5);
    var before = w.Buildings.Count(b => b is { Zone: ZoneType.Industrial, Abandoned: false });
    Assert.True(before > 0);
    w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 15);        // tolerance 14
    Ticks(w, Day * 3);
    Assert.Equal(before, w.Buildings.Count(b => b is { Zone: ZoneType.Industrial, Abandoned: false }));
    Ticks(w, Day * 2);
    Assert.Contains(w.Buildings, b => b is { Zone: ZoneType.Industrial, Abandoned: true, Exit: ExitReason.Tax });
}

[Fact] public void TaxAtTolerance_NobodyLeaves()
{
    var w = IndustryTown(IndustryKind.Manufacturing);
    w.Budget.SetIndustryTax(IndustryKind.Manufacturing, 14);
    Ticks(w, Day * 8);
    Assert.DoesNotContain(w.Buildings, b => b is { Exit: ExitReason.Tax });
}
```

In `RobustnessTests.cs` (Review Focus 5):

```csharp
[Fact] public void AllIndustryTaxesAtTwenty_CityShrinksWithoutBreaking()
{
    var w = DemoCity.Create(42, 20);
    foreach (var k in IndustrySpecs.All) w.Budget.SetIndustryTax(k, 20);
    for (var i = 0; i < Day * 20; i++) w.Step();
    Assert.True(w.Population >= 0);
    Assert.True(w.Unemployed >= 0);
    Assert.All(w.Buildings, b => Assert.True(b is null || b.Occupants >= 0));
}
```

- [ ] **Step 2: Run** — Expected: build fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 5: Commit** — `feat(sim): 稅太高、缺工、貨出不去或沒水電時企業歇業`

---

### Task 7: 示範城、bench 情境、平衡

**Files:**
- Modify: `sim/DemoCity.cs`, `tools/bench/Program.cs`, `docs/superpowers/specs/2026-12-15-opencity-design.md`（17.2 表、17.4 基準）
- Test: `sim.tests/City/RobustnessTests.cs`

**Interfaces — Produces:** `tools/bench` 參數 `--scenario=demo|village|boom`（預設 `demo`，維持現有位置參數 `days size`）。每天多印一行：

```
       industry: M d=0.62 mkt=0.91 jobs=1240 vac=8% commute=34 freight=1.8 | L ... | E ... | H ...   left=3
```

- `village`：`SimWorld.CreateNew`，一條接高速公路的街、水電、只劃住宅與商業。
- `boom`：`DemoCity.Create(42, 40)` 後把四類稅率設 6%，在路網旁加劃大片傳統製造與電子用地（各至少 300 格）並補足水電與學校，不蓋任何大眾運輸，跑 30 天。
- `DemoCity`：原本的工業區改用 `PaintIndustry`，東側為傳統製造、靠高速公路處為物流；起始資金加上這些整地費，讓開局現金與現在相同。

- [ ] **Step 1: Write the failing test**

```csharp
[Fact] public void DemoCity_HasTwoIndustryKinds_AndStaysSolvent()
{
    var w = DemoCity.Create(42, 20);
    Assert.Contains(IndustryKind.Manufacturing, w.Industry);
    Assert.Contains(IndustryKind.Logistics, w.Industry);
    for (var i = 0; i < Day * 5; i++) w.Step();
    Assert.False(w.Budget.Bankrupt);
    Assert.True(w.Budget.LastIncome > w.Budget.LastExpense);
}
```

- [ ] **Step 2: Run** — Expected: FAIL（示範城沒有物流）。
- [ ] **Step 3: Implement** the demo city and the bench scenarios.
- [ ] **Step 4: Run and record.**

```bash
dotnet run -c Release --project tools/bench -- 10 --scenario=village
dotnet run -c Release --project tools/bench -- 30 --scenario=boom
```

Acceptance (spec 17.7):
- `village` day 10: `pop` ≤ 800.
- `boom`: 傳統製造或電子的 `d` 轉為 ≤ 0，且第 20–30 天 `pop` 的最大值與最小值相差不超過一成；全程 `Bankrupt` 為否。
- 若 `boom` 沒有進入平台期（道路吃得下所有車），先加大園區面積；仍不行再降低 `CommuteScore` 的 75 分鐘上限或提高需求公式裡 `1.4` 的斜率。若崩潰（人口掉超過三成後不回升），降低 `ExitFreightRatio` 的嚴格度或把 `ExitDays` 加到 6。

- [ ] **Step 5: Write back** the final values to the table in spec 17.2 and replace the baseline sentence in 17.4 with the plateau numbers measured in `boom`（人口、每日收入、每日支出、平均通勤）。
- [ ] **Step 6: Run** `dotnet test` — Expected: all pass.
- [ ] **Step 7: Commit** — `feat(sim): 示範城改用產業用地，bench 加入小村與塞車平台期情境`

---

### Task 8: 遊戲：產業工具與外觀

**Files:**
- Modify: `game/Scripts/ToolController.cs`, `game/Scripts/Hud.cs`（`Tray("zoneI", …)`）, `game/Scripts/Palette.cs`, `game/Scripts/L10n.cs`, `game/Scripts/Icons.cs`, `game/Scripts/Domains.cs`（`Of(Tool)`）, `game/Scripts/Main.cs`（音效對應、`Playtest`、`UxTour`）, `game/Scripts/BuildingRenderer.cs`, `game/Scripts/ZonedLot.cs`, `game/Scripts/ZonedLotWork.cs`, `game/Scripts/Thumbs.cs`

**What to build:**
- `Tool` enum: replace `ZoneI` with `IndM, IndL, IndE, IndH`. Dragging sends `PaintIndustry(a, b, kind)`. The drag preview shows the quote from `QuoteIndustry` and turns red when it exceeds cash, the same way the road tool shows `QuoteRoad`.
- Tray: one "產業" button opening four cards, each with a model thumbnail, name, 整地費／格 and 維護／格／日. The low-density industry card is removed.
- Empty industry land is tinted by kind: `Palette.Industry(IndustryKind)` — 製造 `ZoneI` 的黃、物流橘、電子青、總部紫（四色在淺色領域圖上要分得出來）。
- Buildings: `ZonedLot` picks archetypes by kind. 製造用現有 `Workshops/Factories`；物流用低矮長倉庫加卸貨門；電子用無塵室廠房（白牆、屋頂空調、少窗）；總部用現有商業高樓原型加上頂部招牌色帶。Reuse existing mesh builders in `MeshKit`; add parts, not new art pipelines.
- L10n keys (zh / en), each with a `.d` tooltip line: `IndM` 傳統製造 / Manufacturing, `IndL` 物流倉儲 / Logistics, `IndE` 電子科技 / Electronics, `IndH` 企業總部 / Headquarters, `Industry` 產業 / Industry.

- [ ] **Step 1:** Implement the tool, tray, palette and strings. Build: `dotnet build game` — Expected: 0 errors.
- [ ] **Step 2:** Implement the four looks. Run `$GODOT --path game -- --models=/tmp/opencity-models` and open the industry images: the four kinds must be told apart at city-view distance, by day and by night.
- [ ] **Step 3:** Extend `Playtest` to drag one `IndM` rectangle and print `industryCells=` in the `PLAYTEST` line. Run `$GODOT --path game -- --playtest=/tmp/opencity-play` — Expected: the line shows `industryCells=` > 0 and money dropped by cells × 200.
- [ ] **Step 4: Commit** — `feat(game): 產業工具與四類園區外觀`

---

### Task 9: 遊戲：產業領域圖、面板、氣泡、狀態卡

**Files:**
- Modify: `game/Scripts/Domains.cs`, `game/Scripts/Hud.cs`, `game/Scripts/HudData.cs`, `game/Scripts/Bubbles.cs`, `game/Scripts/StatusCard.cs`, `game/Scripts/L10n.cs`, `game/Scripts/Icons.cs`, `game/Scripts/Main.cs`（`UxTour`）, `README.md`

**What to build:**
- `Domain.Industry`, entered by any `Ind*` tool and from the layers button. Four views:
  1. 類別：用地與建築依類別上色。
  2. 進駐率：每格 — 已蓋＝綠、條件不符＝紅（懸停提示寫 `IndustryBlockAt` 的原因）、空地＝灰。
  3. 通勤時間：產業建築依該棟員工昨日通勤上色（30 分以內綠 → 75 分紅）。
  4. 貨運：產業建築依 `FreightRatio` 上色（1.5 倍以內綠 → 4 倍紅）。
- Left panel, one row per kind (spec 17.6 sketch): kind swatch, market sparkline of the last 30 days (compute from `Market` for past days), jobs, vacancy %, tax slider 0–20 sending `SetIndustryTax`; a blocked kind shows the block icon instead. Last row: worst commute minutes and worst freight ratio with face icons.
- The budget panel's single industrial tax slider is removed (the four sliders replace it); residential and commercial stay.
- Bubbles: `Problem.Leaving` on an industrial building with `BadDays > 0` (icon by `Exit`), `Problem.IdleLand` on a block of ≥ 9 connected empty industry cells older than 5 days.
- Status card of an industrial building: kind name, occupants / capacity, attendance, yesterday's commute, freight ratio, and the exit reason when `Exit != None`.
- All new strings in `L10n.cs`, zh and en, each control with `Tip`.

- [ ] **Step 1:** Implement domain, views and panel. `dotnet build game` — Expected: 0 errors.
- [ ] **Step 2:** Implement bubbles and status card.
- [ ] **Step 3:** Add the industry domain's four views and one industrial status card to `UxTour`. Run `$GODOT --path game -- --ux=/tmp/opencity-ux` and look at every new image, in both languages: no clipped text, no overlapping controls, sliders reachable.
- [ ] **Step 4:** Update the `README.md` controls section for the industry tool and domain map (replace the industrial-zone sentence; do not add a changelog).
- [ ] **Step 5: Commit** — `feat(game): 產業領域圖、各類稅率與景氣面板、企業出走氣泡`

---

### Task 10: 整體驗證

- [ ] **Step 1:** `dotnet test` — Expected: all pass.
- [ ] **Step 2:** `$GODOT --path game -- --playtest=/tmp/opencity-play` — Expected: the `PLAYTEST` lines print with no error in the log.
- [ ] **Step 3:** `$GODOT --path game -- --fps` on the demo city with no other opencity running — record fps; it must not be more than 10% below the figure in project memory (34–42 fps on M1, high quality).
- [ ] **Step 4:** Load a save made before this plan (make one from commit `a0ee950` if none is at hand) — Expected: loads, industry shows as 傳統製造, the game runs a day without error.
- [ ] **Step 5:** `scripts/export.sh`, then run the exported mac app with `--ux=/tmp/opencity-ux-export` — Expected: same images as Task 9. If the script stops because the game is running from `build/`, report it and leave the running game alone.
- [ ] **Step 6:** Update project memory (`opencity-desktop-city-builder.md`): 現況、回復方式（`git checkout a0ee950`）、未驗證項。
