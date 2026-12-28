# 幸福度與抗議封路 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 每棟住宅有幸福度；全市太低時，居民封住稅收最高的一段路，幸福度回升才散。

**Architecture:** 幸福度是 Homes 模組的純函式，午夜結算。封路是 `RoadNetwork.Closed` 標記：一般車與公車的尋路把「從外面進入封閉格」算成無限遠，救護車與消防車另用一個不看標記的尋路器。`SimWorld.Protest.cs` 決定何時開始、封哪裡、何時散。

**Tech Stack:** C# / .NET 10、xUnit、Godot 4 Mono

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 33 節

## Global Constraints

- 占比：通勤 50%（15 分以下滿分、45 分零分、沒人通勤算滿分）、健康 25%、休閒 15%、水電 10%（缺一樣就 0）。
- 低於 40% 開始，回到 50% 以上散；人口滿 2,000 才會開始；都在 06:00 生效。
- 不擲骰子。同時只有一場。高速公路、高架、坡道、交流道、橋不封。
- 救護車與消防車放行；警車、公車、其他車不放行。
- 介面文字中英文都要，只能放標籤與數字，不放說明句子。
- 整城模擬要先問使用者。提交前先用 make-git 技能。
- 跑指令前先 `. scripts/env.sh`；互不相依的測試專案同時跑。

## Review Focus

- 全城只有一條路：仍要選得出一段，不能當掉，也不能整天反覆換（Task 3）。
- 抗議途中玩家拆路或在中間加路口：封閉標記不能留在舊格子上（Task 4）。
- 車正開在被封的路段上：要能開走，不能永遠停住（Task 2）。
- 抗議途中快轉、再切回逐台開車：封路仍在（Task 2）。
- 沒有住宅的城市：幸福度顯示「—」，不是 0%，也不抗議（Task 1、4）。

## File Structure

- Create `modules/OpenCity.Homes/Happiness.cs`：占比、門檻、計算。
- Create `modules/OpenCity.Core/Stretches.cs`：把平面道路切成兩個路口之間的路段。
- Create `sim/SimWorld.Protest.cs`：選路段、開始、散去、稅、對外查詢。
- Modify `modules/OpenCity.Core/{Roads,Pathfinder}.cs`、`modules/OpenCity.Traffic/Traffic*.cs`、`modules/OpenCity.Transit/BusService.cs`：封路。
- Modify `sim/{Buildings,SaveGame,SimWorld,SimWorld.Day,SimWorld.City,SimWorld.Civic}.cs`：狀態、結算、存檔。
- Create `game/Scripts/{HudHappiness,ProtestRenderer}.cs`；modify `Hud`、`HudData`、`StatusCard`、`Domains`、`Bubbles`、`L10n`、`Icons`。

---

### Task 1: 幸福度的計算與每日結算

**Files:** Create `modules/OpenCity.Homes/Happiness.cs`、`modules.tests/OpenCity.Homes.Tests/HappinessTests.cs`、`sim/SimWorld.Protest.cs`、`sim.tests/City/HappinessTests.cs`；modify `sim/Buildings.cs`、`sim/SimWorld.Day.cs`

**Interfaces — Produces:**
```csharp
public readonly record struct Wellbeing(float Commute, float Health, float Leisure, bool Utilities);
public sealed class HappinessState { public float Value = -1; public Wellbeing? Before; } // -1：還沒算過
public static class Happiness {
    public const float StartsBelow = 0.4f, EndsAt = 0.5f;
    public static float Of(in Wellbeing home);
    public static Wellbeing Better(in Wellbeing before, in Wellbeing now); // 通勤取小、健康與休閒取大；水電取 now
}
// SimWorld
public float? CityHappiness { get; }   // null：沒有算過的住宅
public float? CityHappinessBefore { get; } // 前一天
public Wellbeing CityWellbeing { get; } // 依住戶加權，給面板；Utilities 不用，另有 UtilitiesShare
public float UtilitiesShare { get; }
// Building.Happiness => HappinessState
```

- [ ] **Step 1: 寫失敗的單元測試**
```csharp
[Theory]
[InlineData(15, 1f, 1f, true, 1f)]
[InlineData(0, 1f, 1f, true, 1f)]        // 沒人通勤
[InlineData(30, 1f, 1f, true, 0.75f)]
[InlineData(45, 0.6f, 0.5f, true, 0.325f)]
[InlineData(60, 0f, 0f, false, 0f)]
public void Weighs(float commute, float health, float leisure, bool utilities, float expected) =>
    Assert.Equal(expected, Happiness.Of(new(commute, health, leisure, utilities)), 3);

[Fact]
public void Better_KeepsWhatWasGood_AndCountsWhatImproved() =>
    Assert.Equal(new Wellbeing(20, 0.9f, 0.8f, false), Happiness.Better(new(20, 0.6f, 0.8f, true), new(40, 0.9f, 0.3f, false)));
```
- [ ] **Step 2:** `dotnet test modules.tests/OpenCity.Homes.Tests`，預期編譯失敗（沒有 `Happiness`）。
- [ ] **Step 3:** 實作 `Happiness.cs`，再跑，預期 PASS。
- [ ] **Step 4: 寫失敗的城市測試** `sim.tests/City/HappinessTests.cs`：`EmptyCity_HasNoHappiness`（跑過一個午夜，`Assert.Null(w.CityHappiness)`）；`Midnight_WeighsHomesByResidents`（兩棟住宅，住戶與狀態不同，全市值等於手算的加權平均，誤差 0.001）。
- [ ] **Step 5:** 在 `DailyStep` 的住宅分支，`CloseOutings` 之後算每棟的值；空屋與廢棄不算。迴圈結束後更新全市值。跑 `dotnet test sim.tests --filter FullyQualifiedName~HappinessTests`，預期 PASS。
- [ ] **Step 6:** Commit `feat(homes): 每棟住宅每天結算幸福度`。

### Task 2: 可以封閉的道路

**Files:** Modify `modules/OpenCity.Core/Roads.cs`、`Pathfinder.cs`、`modules/OpenCity.Traffic/Traffic.cs`、`Traffic.Leap.cs`、`modules/OpenCity.Transit/BusService.cs`、`sim/SimWorld.Civic.cs`；test `modules.tests/OpenCity.Traffic.Tests/ClosedRoadTests.cs`、`sim.tests/City/BusTests.cs`

**Interfaces — Produces:**
```csharp
// RoadNetwork
public bool[] Closed { get; }                       // 依節點
public bool ShutsOut(int link);                     // 起點沒封、終點封了
// Pathfinder
public Pathfinder(RoadNetwork roads, Func<int, float> linkSpeed, bool passesClosed = false);
// Traffic
public Pathfinder EmergencyPaths { get; }           // FireEngine、Ambulance
public void SetClosed(IReadOnlyCollection<int> cells); // 取代目前的封閉格；空集合＝全開
// BusService
public void RoadsClosed(double now);                // 重算路線，封閉格上的站不停
```

- [ ] **Step 1: 寫失敗的測試**（一條直路加一條較長的繞路，中段封閉）：`Cars_GoRound`、`Cars_CannotReachALotOnIt`（回報 `NoRoute`）、`CarAlreadyOnIt_DrivesOut`、`Ambulance_And_FireEngine_DriveThrough`、`Reopened_CarsTakeTheShortWayAgain`；用 `[Theory]` 讓前兩項在逐台開車與快轉各跑一次；`LeapAndBack_StaysClosed`。
- [ ] **Step 2:** `dotnet test modules.tests/OpenCity.Traffic.Tests --filter FullyQualifiedName~ClosedRoadTests`，預期編譯失敗。
- [ ] **Step 3:** 實作。`Price()` 在 `!passesClosed && ShutsOut(link)` 時把成本設為 `float.PositiveInfinity`，封閉格彼此之間與開出去的方向照常，所以車開得走。`PathsFor` 對兩種救難車回傳 `EmergencyPaths`；它的 `Epoch` 與 `OneCostPerEpoch` 跟著 `Paths` 一起動。`SetClosed` 換標記、三個尋路器的 `Epoch++`、`EndLeap()`、`_streets.Rebuild()`；格子相同時不做事。
- [ ] **Step 4:** `SimWorld.Civic.cs` 建立 `CivicServices` 時，`Emergency` 改用 `Traffic.EmergencyPaths` 算到場時間，警車照用 `Paths`。
- [ ] **Step 5:** 公車測試 `ClosedStop_IsSkipped_AndComesBack`：三站中間那站封閉，車仍跑完另外兩站；重開後中間站再有人上車。實作 `RoadsClosed`；站牌保留，不可刪。
- [ ] **Step 6:** 同時跑 `modules.tests/OpenCity.Traffic.Tests`、`modules.tests/OpenCity.Core.Tests`、`sim.tests --filter FullyQualifiedName~BusTests`，預期全過。
- [ ] **Step 7:** Commit `feat(traffic): 路段可以封閉，救護車與消防車照樣通行`。

### Task 3: 選出要封的路段

**Files:** Create `modules/OpenCity.Core/Stretches.cs`、`modules.tests/OpenCity.Core.Tests/StretchTests.cs`；modify `sim/SimWorld.Protest.cs`；test `sim.tests/City/ProtestTests.cs`

**Interfaces — Produces:**
```csharp
public static class Stretches { public static List<int[]> Of(RoadNetwork roads); } // 平面道路，不含路口格與高速公路
// SimWorld
internal int[]? RichestStretch();   // 排除橋、坡道、交流道；null：沒有稅收大於 0 的路段
```

- [ ] **Step 1: 寫失敗的測試** `Stretches`：十字路口切成四段且不含中心格；高架不算；沒有路口的一條路是一段。`RichestStretch`：`PicksMostTax`（稅算在 `AccessCell` 所在的路段，用 `TaxPaid`）、`TieGoesToLowestCell`、`SkipsBridgeAndHighway`、`SkipsOneThatCutsOffOthers`、`OnlyOneStreet_StillPicksIt`、`NoTax_PicksNone`。
- [ ] **Step 2:** 跑兩個測試類別，預期編譯失敗。
- [ ] **Step 3:** 實作。依稅由高到低逐段檢查，第一個不切斷別人的就採用。切斷＝段外建築的 `AccessCell` 原本到得了任一對外出入口、也回得來，封了就不行；用封閉規則做正反兩次廣度搜尋。全都切斷時選切斷棟數最少的，同數選稅高的。
- [ ] **Step 4:** 再跑，預期 PASS。Commit `feat(sim): 找出稅收最高又不切斷城市的路段`。

### Task 4: 抗議的開始、後果與散去

**Files:** Modify `sim/SimWorld.Protest.cs`、`SimWorld.Day.cs`、`SimWorld.City.cs`、`modules/OpenCity.Finance/Budget.cs`；test `sim.tests/City/ProtestTests.cs`

**Interfaces — Consumes:** Task 1 到 3。**Produces:**
```csharp
public sealed record Protest(int[] Cells, int SinceDay);
public Protest? ProtestNow { get; }
public bool InProtest(Building b);          // AccessCell 在封閉路段
public long ProtestLossYesterday { get; }
```

- [ ] **Step 1: 寫失敗的測試**（內部方法直接設定幸福度，不必養城）：
  - `Below40_StartsAtSix_NotBefore`：05:59 是 null，06:00 有。
  - `Between40And50_NeitherStartsNorEnds`；`At50_EndsAtSix`。
  - `Village_NeverProtests`（1,999 人）。
  - `Frontage_PaysNothing_AndLossIsBooked`：沿路 `TaxPaid == 0`，損失等於原本該繳的，其他建築不變。
  - `Frontage_HasNoBadDays`：沒水電過 5 個午夜仍未廢棄。
  - `WorseCommuteWhileProtesting_DoesNotLowerHappiness`、`BetterHealthWhileProtesting_RaisesIt`。
  - `HomeBuiltMeanwhile_StartsFromCityAverage`。
  - `StretchBulldozed_MovesNextMorning`、`JunctionBuiltInIt_LeavesNoCellClosed`。
- [ ] **Step 2:** `dotnet test sim.tests --filter FullyQualifiedName~ProtestTests`，預期失敗。
- [ ] **Step 3:** 實作。午夜只算幸福度並決定隔天要不要開始或散；開始的那個午夜把每棟的 `Before` 記成當時的值，散去時清掉。`OnMinute(360)` 才選路段與呼叫 `Traffic.SetClosed`、`BusService.RoadsClosed`。抗議中每天 06:00 檢查路段是否還是完整的一段，不是就重選。沿路的 `BadDays` 維持不動。道路變更後，把已不是路或變成路口的格子從封閉格移除。
- [ ] **Step 4:** 再跑，預期 PASS。Commit `feat(sim): 幸福度太低時封路抗議，沿路不繳稅`。

### Task 5: 存檔

**Files:** Modify `sim/SaveGame.cs`、`sim/SimWorld.cs`；test `sim.tests/City/SaveGameTests.cs`

- [ ] **Step 1: 寫失敗的測試** `Protest_SurvivesSaving`（路段、起始日、每棟的值與 `Before`、損失、待辦的開始或散去都相同，封閉格仍封閉）與 `OldSave_HasNoHappinessUntilMidnight`（沒有這些欄位的存檔，讀進來 `CityHappiness` 是 null、沒有抗議）。
- [ ] **Step 2:** 跑 `--filter FullyQualifiedName~SaveGameTests`，預期失敗。
- [ ] **Step 3:** 新欄位都可為 null；在 `Restore` 的 `AfterRoadsChanged()` 之後才重新封路。
- [ ] **Step 4:** 再跑，預期 PASS。Commit `feat(save): 存下幸福度與進行中的抗議`。

### Task 6: 畫面

**Files:** Create `game/Scripts/HudHappiness.cs`、`ProtestRenderer.cs`；modify `Hud.cs`、`HudData.cs`、`StatusCard.cs`、`HudPay.cs` 或收支面板所在檔、`Domains.cs`、`Bubbles.cs`、`Icons.cs`、`L10n.cs`、`Main.cs`、`MainShots.cs`

- [ ] **Step 1:** 狀態列在人口旁加笑臉圖示、百分比與升降箭頭；null 顯示「—」。點它開面板：通勤、健康、休閒、水電四條長條，抗議中多一條標出 50% 的進度。做法照 `HudDemand.cs`。
- [ ] **Step 2:** 住宅卡片加幸福度一列；沿路建築的稅收列顯示 0 與「抗議封路」。收支面板在竊盜損失旁加「抗議損失」，0 時不顯示。
- [ ] **Step 3:** `Domains.Views[Domain.Homes]` 加 `new("homes.happiness", Ramp: 1)`，以每棟的值上色。
- [ ] **Step 4:** `ProtestRenderer`：路段兩端放拒馬，路面站舉牌的人（MultiMesh，每格最多 8 人），散去時清掉。`Bubbles.Problem.Protest` 一場一顆、最遠也看得到，點它移動鏡頭。
- [ ] **Step 5:** `dotnet build game/OpenCity.Game.csproj`，預期 0 錯誤。在 `MainShots.cs` 加抗議場景，用 headless 或離屏方式截狀態列、面板、封路、住宅圖四張，中英文各一次，逐張看過。不可搶使用者的滑鼠。
- [ ] **Step 6:** Commit `feat(hud): 顯示幸福度與抗議封路`。

### Task 7: 收尾驗證

- [ ] **Step 1:** 同時跑動到的模組測試（Homes、Core、Traffic、Transit、Finance）與 `sim.tests` 的 Happiness、Protest、SaveGame、Bus、Emergency、Leap、ModuleBoundary，預期全過。
- [ ] **Step 2:** 請使用者決定是否跑整城模擬：三座示範城市與 Aaron 不抗議；故意塞車的城市會抗議、不鎖死（規格 33.7 第 8 項）。沒跑就在回報寫明。
