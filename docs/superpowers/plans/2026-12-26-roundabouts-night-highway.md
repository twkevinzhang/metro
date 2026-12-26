# 小圓環、大圓環、夜間亮度、高速公路旁禁建 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 玩家能把紅綠燈路口換成小圓環或大圓環、能調亮夜晚，而且高速公路本線旁不能再蓋建築。

**Architecture:** 圓環是 `RoadNetwork` 裡的一份清單，跟交流道並列。大圓環是 8 格單行道，接口沿用既有的 `Meeting.Merge`／`StreetMerge`（只能右轉進出），另加環內優先。小圓環仍是一格路口，但不用紅綠燈，車沿圓弧繞過中央島。亮度與禁建各自獨立，先做。

**Tech Stack:** C# / .NET 10、xUnit、Godot 4 Mono

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 37、38、39 節

## Global Constraints

- 名稱：「小圓環」「大圓環」；英文 `Small roundabout`、`Large roundabout`。既有交流道的英文改成 `Roundabout interchange`，中文「圓環型交流道」不變。
- 小圓環：1×1、只接 2 線道、環內 1 車道、$3,000、每天 $20。大圓環：3×3、接 2／4／6 線道、環內 2 車道、$8,000 另計拆除費、每天 $50。
- 逆時針（地圖上北邊往西、西邊往南、南邊往東、東邊往北）。環內優先，「紅綠燈」設定開或關都一樣。
- 圓環型**交流道**的行車方式不變。
- 高速公路本線兩側各一格禁建；匝道旁不限；已蓋好的建築照常運作與升級。
- 夜間亮度 0～100，預設 0 等於現在的樣子，正午不受影響。
- 不能蓋都要有原因文字，中英文都要。紅色只用在警示。
- 整城模擬與完整整合測試要先問使用者。提交前先用 make-git 技能，訊息用中文。
- 在自己的 worktree 做（分支 `feat/roundabouts`）。主資料夾裡未追蹤的檔案不是這次的，別動。
- 跑指令前先 `. scripts/env.sh`。

## Review Focus

- 小圓環的一條路被拆到只剩兩邊：要自動變回普通道路，車不能直直穿過中央島（Task 5）。
- 車正開在路口上時蓋圓環或拆圓環：車要接著開，不能消失或停住（Task 4）。
- 兩個小圓環緊鄰，中間沒有多的路：公車與車仍要過得去（Task 3）。
- 出口塞住：環內的車會等，但出口一通就要恢復，不能永遠卡住（Task 4）。
- 用拆除工具只框到大圓環的一角：要整座拆掉，不能留下半圈（Task 5）。

## File Structure

- Create `modules/OpenCity.Core/Roundabout.cs`：圓環的形狀，以及 `RoadNetwork` 裡蓋、拆、查詢、封邊。
- Create `sim/SimWorld.Roundabout.cs`：條件、報價、蓋、拆。
- Create `game/Scripts/RoadRenderer.Roundabouts.cs`：兩種圓環的畫法。
- Create tests：`modules.tests/OpenCity.Core.Tests/RoundaboutTests.cs`、`modules.tests/OpenCity.Traffic.Tests/RoundaboutTests.cs`、`sim.tests/City/RoundaboutTests.cs`、`sim.tests/City/HighwayVergeTests.cs`。
- Modify Core：`Roads.cs`、`Interchange.cs`、`Ramp.cs`、`Pathfinder.cs`。
- Modify Traffic：`SolidTraffic.cs`、`Traffic.Leap.cs`。
- Modify Sim：`Buildings.cs`、`Commands.cs`、`SaveGame.cs`、`SimWorld.cs`、`SimWorld.{Access,Actions,Bulldoze,Day,Growth,Obstacles}.cs`。
- Modify Game：`Settings.cs`、`DayNight.cs`、`Hud.cs`、`ToolController.cs`、`Domains.cs`、`Icons.cs`、`L10n.cs`、`RoadRenderer.cs`、`RoadRenderer.Sidewalks.cs`、`Main.cs`、`MainShots.cs`。

---

### Task 1: 高速公路本線旁禁建

**Files:** Create `sim.tests/City/HighwayVergeTests.cs`；modify `sim/SimWorld.Obstacles.cs`、`SimWorld.Actions.cs`、`SimWorld.Growth.cs`、`game/Scripts/L10n.cs`、`sim.tests/City/LandTests.cs`

**Interfaces — Produces:** `Obstacle.BesideHighway`；`public bool IsBesideHighway(Int2 c)`（四個鄰格有任何一格是 `Through`，即高速公路且不是單行匝道）

- [ ] **Step 1: 寫失敗的測試**（`X = SimWorld.HighwayX`）
  - `NothingIsPutRightBesideTheHighway`：對 `X-1` 與 `X+1`，`WhyNoLot(new(x, 20), BuildingKind.SmallPark) == Obstacle.BesideHighway`；對 `X-2`、`X+2` 不是這個原因。2×2 建築只有一欄壓到時也要擋。
  - `ZoningSkipsTheStrip`：`PaintZone(new(X+1, 20), new(X+4, 23), Residential)` 後，`X+1` 那欄全是 `None`，`X+2`～`X+4` 全是 `Residential`；`PaintIndustry` 同樣，而且 `QuoteIndustry` 不算那一欄。
  - `PastingSkipsTheStrip`、`MovingThereIsRefused`：貼上後那一欄是空的；搬移回傳失敗，建築留在原地。
  - `BesideARampItIsStillAllowed`：在入口蓋鑽石型交流道，找一格貼著匝道、不貼本線、占地外的地，`IsBesideHighway` 為 false，`CanZone` 為 true。
  - `ALotZonedBeforeTheRule_StaysEmpty`：用 `w._land.Paint` 直接在 `X+1` 塞分區，跑 `Grow()` 所屬的每日流程後仍無建築；既有建築不會消失。
- [ ] **Step 2: 跑測試確認失敗**：`dotnet test sim.tests --filter HighwayVerge`，預期編譯失敗（沒有 `BesideHighway`）。
- [ ] **Step 3: 實作**
  - 檢查放在 `WhyNoLot`，**不要**放在 `WhyNotOn`：坡道與交流道也用後者。回報順序在 `NoStreet` 之前。
  - `IndustryCanTake`（`CanZone` 也用它）與 `PaintZone` 擋掉；`PaintZone` 的 `ZoneType.None`（清除分區）仍可用。
  - `Grow()` 跳過 `IsBesideHighway` 的格子。升級不檢查。
  - `LandTests.cs:56` 原本斷言 `X-1` 能蓋小公園，與新規格相反：把該測試的兩個斷言移到 `X-2`。
  - 文字：`why.BesideHighway` =「不能緊貼高速公路」/ `Not right beside the highway`。分區與產業的卡片提示（`ZoneR.d`、`ZoneC.d`、`Industry.d` 等分類提示）加一行同樣的話；公共設施靠游標旁的原因。
- [ ] **Step 4: 確認通過**：`dotnet test sim.tests --filter "HighwayVerge|LandTests|MoveTests|PasteZones|DemoSave"`，預期全過；示範城市的建築數讀檔前後相同。
- [ ] **Step 5: 提交** `feat(sim): 高速公路本線兩側不能蓋建築`

### Task 2: 夜間亮度

**Files:** Modify `game/Scripts/Settings.cs`、`DayNight.cs`、`Hud.cs`（`BuildSettings`）、`L10n.cs`、`Main.cs`、`MainShots.cs`

**Interfaces — Produces:** `Settings.NightLight`（`float` 0～1，預設 0，存在 `video/night_light`）、`Settings.SetNightLight(float)`；截圖模式 `--bright=資料夾`

- [ ] **Step 1: 截圖模式**：仿 `EveningShots`，用捷運大城，在 12:00 與 02:00 各拍亮度 0 與 1，四種畫質都拍，檔名 `bright-<畫質>-<時>-<亮度>.png`；拍完還原玩家原本的畫質與亮度。
- [ ] **Step 2: 設定與滑桿**：放在音量下面，沿用音量那一列的寫法，圖示 `moon`，右邊數字 `0`～`100`，提示 `night.light` =「夜間亮度」/ `Night brightness`。
- [ ] **Step 3: 光線**：在 `DayNight.Apply` 用 `lit = Settings.NightLight * Night`，只動月光與環境光，不動 `TonemapExposure` 與光暈。起始值如下，看截圖再調：
  - `_moon.LightEnergy = Night * 0.1f + lit * 0.8f`
  - `_env.AmbientLightSkyContribution = 1 - 0.6f * lit`，`_env.AmbientLightColor = new Color(0.45f, 0.55f, 0.8f)`
  - `_env.AmbientLightEnergy` 在既有值上加 `0.5f * lit`
- [ ] **Step 4: 檢查**：`dotnet build game`，再以背景模式跑 `--bright=`，逐張看圖。通過條件：12:00 的兩張相同；02:00 亮度 1 時沒有路燈的道路、建築與空地看得出輪廓，窗燈與路燈沒有糊成白塊；四種畫質都成立；亮度 0 和改之前相同。最高畫質走全域光照，若無效要單獨調。
- [ ] **Step 5: 提交** `feat(render): 設定面板可以調亮夜晚`

### Task 3: 道路網裡的圓環，與小圓環的行車

**Files:** Create `modules/OpenCity.Core/Roundabout.cs`、兩個 `RoundaboutTests.cs`（Core、Traffic）；modify `Roads.cs`、`Interchange.cs`、`Ramp.cs`、`SolidTraffic.cs`

**Interfaces — Produces:**
```csharp
public enum RoundaboutSize : byte { Small, Large }
public readonly record struct Roundabout(Int2 Centre, RoundaboutSize Size)
{
    public const float IslandRadius = 4f, PathRadius = 7.75f, OuterRadius = 9.5f; // 小圓環，公尺
    public const byte RingLanes = 2;                                             // 大圓環
    public bool Covers(Int2 c);
    public IEnumerable<Int2> Cells { get; }                 // 1 格或 9 格
    public IEnumerable<(Int2 Cell, Dir4 Way)> Ring();       // 大圓環的 8 格與離開該格的方向；小圓環為空
}
// RoadNetwork
public IReadOnlyList<Roundabout> Roundabouts { get; }
public Roundabout? RoundaboutAt(Int2 c);
public bool IsSmallRoundabout(int cell);   // 查陣列，O(1)：每台車每步都會問
public bool IsRing(int cell);              // 大圓環的 8 格
public bool IsRingJoint(int cell);         // 其中四邊中間那 4 格
internal void AddRoundabout(Roundabout r);
internal void RemoveRoundabout(int centreCell);
```

- [ ] **Step 1: Core 測試**
  - `BothLeadEveryWay(size, arms: 3 或 4)`：每個端點到每個其他端點都有路，途中每一段 `LinkExists` 且 `MayTurn`；`HasLights` 全為 false。
  - `TheLargeOneIsDrivenAgainstTheClock`：由西往東經過南邊中間那格，不經過北邊中間那格與中心；由北往東（左轉）繞四分之三圈。
  - `ItsCornersTouchNothingOutside`：在四個角的外側鋪路，角落格的 `NeighborCount` 仍是 2。
  - `TakenAway_TheRoadsAreAsTheyWere(size)`：先記下 4 線×2 線（小的用 2 線×2 線、其中一條單行）每格的 `Lanes` 與 `OneWay`，蓋了再拆，全部相同；四個角與旁邊沒有多出道路。
- [ ] **Step 2: Traffic 測試**（用 `Streets`；`signals` 開與關、小圓環）
  - `EveryWayThroughIsOpen(signals)`：四個端點互相都送車，全部 `Arrived`。
  - `NobodyDrivesOverTheIsland`：公車、貨車、消防車與汽車各走右轉、直行、左轉；每步檢查車身長方形離中心最近處 ≥ `IslandRadius`、最遠角 ≤ 12 公尺（只看中心已在本格內的車）。
  - `WhoeverComesInWaitsForThoseInside`：一台車在環內、離西邊入口上游不到 5 公尺時，西邊的車 `Granted` 為 false；環內那台通過時速度不低於 4 m/s。
  - `TwoSideBySide_LetABusThrough`：兩個小圓環在相鄰兩格，公車與 20 台車往返都到。
  - `OneMayTurnBack`：目的地要求回頭時，繞一圈從原路出去。
- [ ] **Step 3: 確認失敗**：`dotnet test modules.tests/OpenCity.Core.Tests --filter Roundabout`、`dotnet test modules.tests/OpenCity.Traffic.Tests --filter Roundabout`，預期編譯失敗。
- [ ] **Step 4: 道路網**
  - 大圓環蓋下時 9 格先 `Set(…, 0)`（公車專用道才會清掉），再鋪 8 格 2 線單行；不設 `Highway`。北、南接口標 `StreetMerge`，東、西標 `Merge`，三向時沒接路的那邊也標，之後接上來才會通。
  - `Wire()` 裡 `WallRamps()` 之後，用 `Close` 封掉四個角朝外的邊；蓋、拆都要 `Wire()`。
  - `FindBound`：大圓環 8 格都算，並沿四條接路 `Follow` 到下一個路口。小圓環不算，因為准許回頭。
  - 拆除大圓環：8 格清掉；每個有接路的接口照外側那格的 `Lanes`／`OneWay` 補回；中心取接路中最寬的線道數，只有對面兩條接路同方向單行時才設單行。
  - `HasLights` 排除小圓環。`HalfAcross` 在小圓環回傳 `OuterRadius`；`PaintedStopLine` 在小圓環回傳 `OuterRadius + 1`。
- [ ] **Step 5: 小圓環的行車（`SolidTraffic`）**
  - `Direct()`：小圓環跟 `IsMerge` 一樣不輪流，但用下面的 `RingClear` 判斷，放行前仍要 `RoomFor`（出口有位子才進環，所以環內不會鎖死）。`Light` 在小圓環永遠 true。
  - `RouteFrom`、`Choose` 找替代路線時，小圓環不排除回頭；大圓環靠繞圈回頭，不用改。
  - `Grant()` 遇到小圓環改走圓弧：從停等位置的車身中心起彎，在入口後 45° 接上半徑 `PathRadius` 的弧，出口前 45° 離開；曲線控制點取進場直線與該點切線的交點。右轉掃 90°、直行 180°、左轉 270°、回頭 360°。`c.Enter` 照舊用 `HalfAcross + 0.5 + HalfL`。全程不超過 `CornerSpeed`，直行也是。
```csharp
// 角度照行車方向量，0..2π。at：車在環上的角度，還沒進環就用它的入口角度。
bool RingClear(Junction j, Car c)
{
    foreach (var o in j.Inside)
    {
        float ahead = Sweep(at: AngleOf(o), to: EntryAngle(c)), left = Sweep(AngleOf(o), ExitAngle(o));
        var metres = ahead * Roundabout.PathRadius;
        // 會經過我面前，而且快到了
        if (ahead <= left && metres < o.HalfL + OncomingMetres + Math.Max(o.Forward, 5) * OncomingSeconds) return false;
        // 剛從我面前過去，還沒讓開
        if (Sweep(EntryAngle(c), AngleOf(o)) * Roundabout.PathRadius < o.HalfL + c.HalfL + Gap) return false;
    }
    return true;
}
```
- [ ] **Step 6: 確認通過**：兩個模組測試專案各跑一次全部測試，預期 Roundabout 全過，原有測試不變。
- [ ] **Step 7: 提交** `feat(traffic): 小圓環不用紅綠燈，環內的車優先`

### Task 4: 大圓環的環內優先、尋路與快轉

**Files:** Modify `SolidTraffic.cs`、`Pathfinder.cs`、`Traffic.Leap.cs`、`modules.tests/OpenCity.Traffic.Tests/RoundaboutTests.cs`

**Interfaces — Consumes:** Task 3 的查詢。**Produces:** `Pathfinder.RoundaboutWaitSeconds = 2f`

- [ ] **Step 1: 測試**
  - 把 Task 3 的 `EveryWayThroughIsOpen` 擴成兩種大小、開車與快轉（`BeginLeap`）、大圓環接 2／4／6 線道。
  - `TheRingDoesNotStopForThoseWhoComeIn`：環內連續有車時，四個接口外的車等待；環內車的 `Still` 不超過 2 秒。
  - `FedFromAllSides_ItKeepsMoving(size)`：四邊每 10 個 tick 各送一台、目的地輪流，跑 3,000 tick；每 300 tick 都要有車到達，之後停止送車，全部到達。
  - `ABlockedExitClearsAgain(size)`：用一台停著的公車堵住東邊出口 60 秒再放行；之後全部到達。
  - `BuiltAndTakenAwayUnderTraffic(size)`：有車在路口上時蓋下、再拆掉；沒有人是 `NoRoute`，路仍在的車全部到達；站在被拆掉的角落格上的車才可以是 `RoadGone`。
  - `ALeapReckonsAboutAsLongAsDriving(size)`：同一批 200 台車，快轉與逐台開車的平均時間相差在 30% 以內。
- [ ] **Step 2: 確認失敗**：同上指令，預期 `TheRingDoesNotStop…` 失敗。
- [ ] **Step 3: 實作**
  - merge 分支遇到 `IsRingJoint`：先處理環上的車，再處理要進來的。要進來的車必須同時滿足：環上朝這個接口來、`Left < HalfL + OncomingMetres + max(Forward, 5) × OncomingSeconds` 的車都不擋；接下來那段環除了自己，還多留 `LengthOf(Bus) + Gap` 的空位。留空位是為了讓環內永遠有地方可以往前。環上的車只要一般的 `RoomFor`。
  - 圓環型交流道的接口 `IsRingJoint` 為 false，走原本的路徑。
  - `LinkCost`：從外面進小圓環或大圓環接口的那一段加 `RoundaboutWaitSeconds`；環上的段不加。
  - 快轉：`Enter` 對同樣的段加這個秒數。小圓環的 `Green` 一律用既有「兩條街分享」的算式，不看 `FixedSignals`；大圓環接口比照現有 merge。
- [ ] **Step 4: 確認通過**：`dotnet test modules.tests/OpenCity.Traffic.Tests`，預期全過，`InterchangeTests` 沒有變動。
- [ ] **Step 5: 提交** `feat(traffic): 大圓環環內優先，尋路與快轉算進等候`

### Task 5: 城市裡蓋、拆與存檔

**Files:** Create `sim/SimWorld.Roundabout.cs`、`sim.tests/City/RoundaboutTests.cs`；modify `Buildings.cs`、`Commands.cs`、`SaveGame.cs`、`SimWorld.cs`、`SimWorld.{Access,Actions,Bulldoze,Day,Obstacles}.cs`、`game/Scripts/L10n.cs`

**Interfaces — Produces:**
```csharp
Specs.RoundaboutCost(RoundaboutSize), Specs.RoundaboutUpkeep(RoundaboutSize)
Obstacle.Roundabout, Obstacle.TooWide
public Obstacle WhyNoRoundabout(Int2 centre, RoundaboutSize size);
public long QuoteRoundabout(Int2 centre, RoundaboutSize size);
public bool PlaceRoundabout(Int2 centre, RoundaboutSize size);
public List<Int2> RoundaboutSites(RoundaboutSize size);
public sealed record PlaceRoundabout(Int2 Centre, RoundaboutSize Size) : ISimCommand;
Doomed.Roundabouts // HashSet<Roundabout>
SaveGame: public List<int[]>? Roundabouts // 每筆 [中心格, 大小]
```

- [ ] **Step 1: 測試**
  - `ReplacesTheLights(size)`：錢少了報價，維護費多 20／50，`HasLights` 為 false；大圓環占地內的住宅拆掉，每棟多算 `Specs.BulldozeCost`。
  - `SaysWhyNot`（`Theory`，每列一個原因）：沒有紅綠燈的路口 `NoLights`；高速公路上的路口 `Highway`；高架底下 `Deck`；坡道旁 `Ramp`；交流道占地 `Interchange`；地圖邊與對外出口 `Edge`；小圓環接到 4 線道 `TooWide`。大圓環另有：公共建築 `Building`、河 `Water`、站牌 `BusStop`、第三條道路 `Road`。
  - `ASmallOneBecomesALargeOne`：在小圓環上直接蓋大的，成功；反過來回傳 `Roundabout`。
  - `NothingElseIsBuiltOverIt(size)`：高架、坡道、交流道、建築、分區、公車站都被拒，原因是 `Roundabout`；大圓環上拖曳鋪路、改單行也被拒。小圓環旁鋪 4 線道回傳 `TooWide`，2 線道可以。
  - `ACornerOfItTakesAllOfIt`：拆除框只碰到大圓環一角，整座拆掉，恢復紅綠燈路口，費用算一座。
  - `WithTwoArmsLeft_ASmallOneIsARoadAgain`：四向與三向都拆到剩兩邊，`Roundabouts` 為空，車仍通；大圓環剩兩邊時保留。
  - `NoLotOpensOntoTheRing`：貼著大圓環、沒有別的路的建築 `AccessFor == -1`。
  - `SurvivesASave(size)`；`AnOldSaveHasNone`：沒有這個欄位的存檔讀進來清單是空的。
- [ ] **Step 2: 確認失敗**：`dotnet test sim.tests --filter RoundaboutTests`，預期編譯失敗。
- [ ] **Step 3: 實作**
  - 占地判斷用 `Roads.RoundaboutAt`；加進 `WhyNotOn`、`WhyNoRoad`、`WhyNoDeck`、`WhyNoRamp`、`WhyNoInterchange`、`WhyNoBusStop`、`PaintZone`、`IndustryCanTake`。
  - `Doomed` 把占地內的格子歸到 `Roundabouts`，不進 `Streets`；`only` 是道路時才拆。
  - 拆路後、`AfterRoadsChanged` 前，移除接路少於三條的小圓環（跟 `DropLooseRamps` 同一處）。
  - `AccessFor` 與 `AdjacentRoad` 跳過 `IsRing`。
  - 讀檔時在交流道之後、`BusLanes` 之前加回；中心或大小不合理的略過。
  - 文字：`why.Roundabout` =「有圓環擋住，先拆圓環」/ `A roundabout is in the way; take it down first`；`why.TooWide` =「小圓環只能接雙線道」/ `A small roundabout only takes two-lane roads`。`why.NoLights` 改為工具各自的版本：圓環用 `why.NoLights.roundabout` =「圓環要蓋在有紅綠燈的路口」/ `Roundabouts take the place of a junction with lights`。
- [ ] **Step 4: 確認通過**：`dotnet test sim.tests --filter "RoundaboutTests|InterchangeTests|BulldozeTests|DeckTests|OneWayTests|SaveGameTests|UpkeepTests|ModuleBoundary"`，預期全過。
- [ ] **Step 5: 提交** `feat(sim): 路口可以換成小圓環或大圓環`

### Task 6: 工具列、預覽與畫面

**Files:** Create `game/Scripts/RoadRenderer.Roundabouts.cs`；modify `RoadRenderer.cs`、`RoadRenderer.Sidewalks.cs`、`ToolController.cs`、`Hud.cs`、`Domains.cs`、`Icons.cs`、`L10n.cs`、`Main.cs`、`MainShots.cs`

**Interfaces — Consumes:** Task 5 全部。**Produces:** `Tool.SmallRoundabout`、`Tool.LargeRoundabout`；`ToolController.Circle(Tool) → RoundaboutSize?`；截圖模式 `--roundabouts=資料夾`

- [ ] **Step 1: 工具**：兩張卡片放在「平面」那組（`Streets`）的單行道後面，顯示造價與維護費；`Domains.Of` 歸 `Domain.Roads`；`Streets.d` 補上圓環。圖示兩個：同一個圓圈，大的外面多一圈。
- [ ] **Step 2: 預覽**：仿交流道那一段。能蓋的路口亮淺藍；游標所在占地綠色能蓋、紅色不能蓋；大圓環游標在占地任何一格都算；不能蓋時游標旁顯示原因。拆除預覽把整座標出來。
- [ ] **Step 3: 卡片提示**（中英文）
  - 小圓環：「沒有紅綠燈，環內的車先走，不用拆房子／只能接雙線道／點有紅綠燈的路口」
  - 大圓環：「沒有紅綠燈，環內的車先走，雙線到六線道都能接／占 3×3 格，住宅、商店、工廠會拆掉／點有紅綠燈的路口」
- [ ] **Step 4: 畫法**：小圓環取代 `PaveJunction`：圓形路面半徑 `OuterRadius`、中央島半徑 `IslandRadius` 種草與一棵樹、入口虛線讓車線，斑馬線退到鄰格。大圓環：圓弧環形路面（行車線在角落本來就是四分之一圓）、中央一格草地與樹、外圍人行道。塞車圖上色照舊。圓環要納入 `Signature`，否則蓋好畫面不會更新。
- [ ] **Step 5: 截圖檢查**：`--roundabouts=` 拍小（三向、四向）、大（2×2、4×6 線）、白天與 22:00、塞車圖、卡片、不能蓋的原因，中英文各一。逐張看：車在路面上、中央島沒被壓、沒有破面、文字不超出畫面。
- [ ] **Step 6: 提交** `feat(hud): 道路工具列加入小圓環與大圓環`

### Task 7: 收尾

- [ ] **Step 1: 便宜的檢查**：`dotnet build opencity.slnx`；Core 與 Traffic 模組測試全部；`sim.tests` 只跑 Task 1 與 Task 5 列出的篩選。
- [ ] **Step 2: 對照規格**：第 37.6、38、39 節的驗收逐條核對；數字若調整過，改規格那一處，不另寫文件。
- [ ] **Step 3: 併回前**：`feat/happiness` 也改了 `Obstacles`、`Pathfinder`、`SolidTraffic`、`SaveGame`、`ToolController`、`L10n`。若它先併入 main，先把 main 併進來再重跑 Step 1，並讓抗議封路跳過兩種圓環。
- [ ] **Step 4: 詢問使用者**：要不要跑完整整合測試與整城模擬、要不要重匯正式版、要不要併回 main。不自己決定。
