# 固定週期紅綠燈 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 設定「開啟紅綠燈」（預設勾選）：勾選時路口固定 40 秒兩相位、顯示燈號；不勾時藏燈、照感應式。

**Architecture:** `SolidTraffic.FixedSignals` 決定路口放行方式；`Traffic.FixedSignals` 轉給街道與跳躍推算。遊戲每幀在 sim 鎖內把 `Settings.Signals` 寫進世界，並依它顯示 `SignalRenderer`。

**Tech Stack:** C# / .NET、xUnit、Godot 4.8 .NET

**Spec:** `docs/superpowers/specs/2026-12-17-fixed-signals-design.md`

## Global Constraints
- 週期 40 秒：每軸綠 20 秒、紅 20 秒；起點依格子錯開 0–40 秒。
- 模擬預設 `FixedSignals = false`；遊戲設定預設 `true`。
- 不寫進存檔。

## Review Focus
- 全城固定燈號下不得卡死：既有 `Rush` 類測試開啟固定燈號仍要大多數車到達。
- 兩軸不得同時綠：沿用既有「both streets have green」斷言在固定模式下。
- 沒車的軸照樣紅：空路口一輛車在紅燈相位必須停到綠燈。
- 跳躍推算在紅燈時不放行。

---

### Task 1: 街道固定週期

**Files:** Modify `sim/SolidTraffic.cs`；Test `sim.tests/Traffic/SolidTrafficTests.cs`

**Interfaces — Produces:**
- `public bool FixedSignals { get; set; }`（SolidTraffic）
- `public const float SignalCycle = 40f;`
- `public bool FixedGreen(int cell, int dir)`：`((Now + Offset(cell)) % 40 < 20) == (dir & 1) == 0` 的軸線判斷，供 Light 與跳躍共用（靜態版 `public static bool GreenAt(int cell, int dir, double now)`）。

- [ ] 測試 `FixedSignalsHoldACarOnAnEmptyRed`：單一路口，一車在其軸紅燈時抵達，`GreenAt` 轉綠前不 `Crossing`、轉綠後 20 秒內通過。
- [ ] 測試 `FixedSignalsNeverGreenBothWays` 與 `FixedSignalsStillGetEveryoneThrough`（Rush 開固定燈號，到達率 ≥ 感應式的 70%）。
- [ ] 實作：`Direct()` 在 FixedSignals 時只考慮綠燈軸的 heads；`Approach` 從綠燈軸 heads 選；紅燈軸 `Granted && !Crossing` 的車收回放行；防卡死兩條規則不變。`Light()` 固定時回傳 `GreenAt`。
- [ ] 跑 `dotnet test --filter SolidTraffic`，全過後 commit。

### Task 2: 跳躍推算

**Files:** Modify `sim/Traffic.Leap.cs`、`sim/Traffic.cs`；Test `sim.tests/Traffic/TrafficTests.cs`

**Interfaces — Consumes:** `SolidTraffic.GreenAt`。**Produces:** `Traffic.FixedSignals`（轉給 `_streets`）。

- [ ] 測試 `LeapWaitsForGreenWithFixedSignals`：跳躍中路口出發時間落在該軸綠燈。
- [ ] 實作：路口 `turn` 推到下一次綠燈（`NextGreen(cell, dir, t)`），`_nextOut` 以 `Headway / LanesOpen` 遞增並再推到綠燈；固定時 `Enter` 不加 `RedLight`；自有車道公車也等綠燈。
- [ ] 跑 `dotnet test --filter Traffic`，commit。

### Task 3: 設定與顯示

**Files:** Modify `game/Scripts/Settings.cs`、`game/Scripts/Hud.cs`、`game/Scripts/L10n.cs`、`game/Scripts/Main.cs`、`tools/bench/Program.cs`

- [ ] `Settings.Signals`（`game/signals`，預設 true）、`SetSignals(bool)`。
- [ ] 設定面板在時空跳躍下加勾選框，L10n `signals.on`「開啟紅綠燈」/ "Traffic lights"、`signals.on.d`。
- [ ] Main 每幀同步：`w.Traffic.FixedSignals = Settings.Signals`；`_signals.Visible &= Settings.Signals`。
- [ ] bench `--signals` 開啟固定燈號。
- [ ] `dotnet build`，commit。

### Task 4: 驗證
- [ ] 全套 `dotnet test`。
- [ ] bench `20 --scenario=boom` 有無 `--signals` 比較人口、通勤、peakCars。
- [ ] 打包、開遊戲讀塞車存檔，截圖燈號與勾選框。
