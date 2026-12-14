# opencity：公車路線 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** 玩家設站牌、畫路線、調車數、劃專用道；公車真的上路，乘客真的排隊上下車。

**Architecture:** 玩法放在 `sim/`。`BusNetwork` 保存站牌、路線、專用道與「下一段搭哪條線」的反向 Dijkstra 快取（每個目的站一棵樹，比照 `Pathfinder`）。公車以 `Traffic` 車輛逐站行駛，owner 為 `BusOwnerBase - busId`。停站時公車不在路網上，由 `BusNetwork` 提供停靠快照給畫面。`game/` 只讀快照繪製。

**Tech Stack:** Godot 4.8 .NET、C# net10.0、xUnit。

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` 第 11 節。

## Global Constraints

- 介面只用圖示與數字，不放說明文字。
- 數值：站牌 $300、專用道 $20/格、每車 $80/日、載客 40、票價 $2、步行半徑 5 格、等車上限 15 遊戲分鐘、每線 1–20 台、新線 3 台、最多 12 線。
- 舊存檔（沒有公車欄位）必須能讀。

## Review Focus

- 路線上的道路被拆或變成到不了：公車不能在同一個 tick 內無限重試，整條線標為中斷，乘客改開車。
- 減車或刪線時，車上的乘客不能遺失：在站牌下車後改開車或轉乘。
- 讀檔後，居民身上不能殘留公車行程。
- 專用道只在單方向至少 2 條車道時生效，一般車永遠還有車道可走。
- 公車的 owner 與垃圾車的 owner 範圍不能重疊。

---

### Task 1: 站牌、路線、公車上路與上下車（sim）
- 新增 `sim/Bus.cs`（`BusNetwork`、`BusLine`），以及 `sim/SimWorld.Bus.cs`（`PlaceBusStop`、`CreateBusLine`、`SetLineBuses`、`DeleteBusLine`、`TryBus`、公車到站處理、等車逾時）。
- 在 `Commands.cs` 加入命令；`StartTrip` 改成三種交通方式取最快；`OnArrive` 依 owner 範圍分流。
- 測試 `sim.tests/City/BusTests.cs`：
  - `NoBuses_NobodyRides`
  - `BusLine_CarriesRiders_AndEarnsFares`
  - `FullBus_LeavesRidersWaiting`
  - `RemovingRoad_UnderStop_DropsStopAndLine`
  - `FewerBuses_RetireWithoutLosingRiders`

### Task 2: 專用道與存檔（sim）
- 在 `RoadNetwork` 加入 `BusLane[]`，提供 `BusLaneActive(link)`；`Traffic.FreeSpace` 依車種挑車道（公車用最外側那條，一般車排除最外側）。
- 加入 `PaintBusLane` 命令；在 `SaveGame` 存讀站牌、路線、專用道。
- 測試：
  - `BusLane_KeepsCarsOut`
  - `BusLane_IgnoredOnTwoLaneRoad`
  - `Save_RoundTripsBusNetwork`
  - `OldSave_WithoutBusFields_Loads`

### Task 3: 畫面
- `ToolController` 新增 `BusStop`、`BusLine`、`BusLane` 三個工具。
- 新增 `BusRenderer.cs`：站牌候車亭、排隊小人、路線色帶、專用道紅色塗裝。
- `VehicleRenderer` 依線色畫公車，並畫停站中的公車。
- `Hud` 加入工具列按鈕、路線面板，頂列加公車乘客數。
- `DemoCity` 預設一條公車線。

### Task 4: 驗證
- 執行 `dotnet test`。
- bench 每日輸出公車乘客數。
- playtest 實際操作：設站牌、畫路線、調車數，並截圖。
- 執行 `--fps`，重新匯出雙平台並檢查匯出檔。
