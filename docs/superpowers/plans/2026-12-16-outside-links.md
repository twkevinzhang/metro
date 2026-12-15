# 對外交通、搬移建築與分區領域圖 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (native, chosen by the owner) to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Roads and metro lines that reach the map edge bring outsiders in to work, placed buildings can be moved, and zoning is readable and browsable at a glance.

**Architecture:** Rules live in `sim/` (pure C#, tested); `game/Scripts/` only draws and sends commands. Outsiders stay ordinary `Residents` with `Home = Outside`; what changes is where they enter: a list of road gates, or a metro portal building at the edge. The domain map gains a second one-byte texture for stripes.

**Tech Stack:** Godot 4.8 .NET, C# (net10.0), xUnit, `tools/bench`.

**Spec:** `docs/superpowers/specs/2026-12-15-opencity-design.md` §18

## Global Constraints

- Permanent screen: icons and numbers only. Words only in cards, tooltips, panels, dialogs; every string in `L10n.cs` in zh and en. Say 捷運, not 地鐵.
- Old saves load unchanged (`SaveGame.FormatVersion` stays 1; new fields optional).
- One game minute = 50 ticks, city step = 300 ticks, hour = 3,000, day = 72,000.
- Frame rate no more than 5% below the previous version.
- Do not export over, or stop, the game the owner is running.

## Review Focus

- A gate road bulldozed while cars queue outside it: nobody is stranded, no exception (Task 6).
- A job reachable only by metro, no road gate: outsiders come and go; when the line is deleted mid-trip the trip ends (Task 8).
- Moving a building onto part of its own lot (Task 4).
- Repainting density under a level 3 building, then save and load (Task 3).
- Opening a tray, then load/new city/bankruptcy: no tray or tool left over (Task 1).

---

### Task 1: Browse first, choose later (§18.8)

**Files:** Modify `game/Scripts/ToolController.cs`, `Hud.cs` (`BuildToolbar`, `OnToolChanged`, `PressTool`), `Main.cs` (ToolChanged wiring, Playtest)

**Interfaces — Produces:** `ToolController.Browsing : Domain`, `ToolController.Browse(Domain d)` (Tool = Inspect, map of `d` open), `ToolController.PutDown()` (tool in hand → browsing; browsing → closed). `SetTool(Inspect)` closes everything.

- [ ] Playtest check `PLAYTEST-BROWSE`: click the school button → tray visible, `Tool == Inspect`, `Domains.Current == Education`, no card pressed; click a building → card opens; click a card → its tool; right click → Inspect, tray still visible; right click → tray hidden, `Domain.None`; click a category twice → closed. Run: expect the first line to fail.
- [ ] Implement; right click and Escape call `PutDown()`.
- [ ] Playtest prints all true. Commit `feat(ui): 工具列先瀏覽領域圖再選建築`.

### Task 2: Use map, level map and a readable pale city (§18.7, level view of §18.9)

**Files:** Modify `Domains.cs`, `Shaders.cs` (`Clay`), `DayNight.cs`, `Palette.cs`, `Hud.cs` (`FillDomain`/`RefreshDomain`), `L10n.cs`, `game/project.godot` (global `domain_lines`); Create `game/Scripts/ZoneTable.cs`

**Interfaces — Produces:** views `zones.use` (index 0, replaces `zones.normal`) and `zones.level`; `Palette.Use(ZoneType, bool low, IndustryKind)`, `Palette.Level(int)`; `Domains.UseCells[8]`, `Domains.LevelCounts[5,3]`, `Domains.Focus` (row lit by the pointer, -1 none).

- [ ] Paint: every zoned cell gets its use colour, low density striped; `industry.kind` shows the same with homes and shops at 0.3 strength. Level map: pale yellow / teal / deep blue, stripes for low density, empty zones faint.
- [ ] Panel tables per spec; hovering a row sets `Focus`.
- [ ] Lower the sun while the city is pale until roads, outlines and colours can be told apart.
- [ ] Verify with screenshots, zh and en, all four quality levels, near and far. Commit `feat(ui): 分區用途與建築等級領域圖`.

### Task 3: Three levels for low density (§18.9)

**Files:** Modify `sim/Buildings.cs`, `SimWorld.City.cs`, `SimWorld.Actions.cs`, `SimWorld.cs`, `SaveGame.cs`, `game/Scripts/ZonedLot*.cs`, `BuildingRenderer.cs`, `HudData.cs`, `StatusCard.cs`, `L10n.cs`; Test `sim.tests/City/DensityTests.cs`

**Interfaces — Produces:** `Building.Low`, `Specs.Capacity(ZoneType z, int level, bool low = false)`, `SimWorld.UpgradeNeeds(Building) : UpgradeNeed` (flags `Full, Demand, LandValue, Power, Water, Sewage, Trash`; `None` at level 3).

- [ ] Tests: capacities 8/14/24 and 4/8/14 (low), 8/40/160 and 4/20/80 (high); a low-density town reaches level 3; repainting density leaves level 2+ capacity alone and changes level 1; save round trip keeps `Low`; an old save's level 3 on low land loads as high density; industry on cells flagged low still upgrades; `UpgradeNeeds` names exactly the missing condition and agrees with `Grow`.
- [ ] Implement; low density pays 1.4× at all levels; models: 1 bungalow / corner shop, 2 two-storey house / two-storey shop, 3 villa or terrace / small mall, none above three floors.
- [ ] Status card row "needs for the next level", red icons, hidden at level 3. Commit `feat(city): 低密度建築也有三個等級`.

### Task 4: Moving buildings (§18.6)

**Files:** Create `sim/SimWorld.Move.cs`, `sim.tests/City/MoveTests.cs`; Modify `Commands.cs`, `ToolController.cs`, `StatusCard.cs`, `Hud.cs`, `Main.cs`, `L10n.cs`, `Icons.cs`

**Interfaces — Produces:** `SimWorld.CanMove(int id, Int2 to)`, `QuoteMove(int id, Int2 to) : long`, `MoveBuilding(int id, Int2 to, bool bond = false) : bool`, command `MoveBuilding(int Id, Int2 To, bool Bond = false)`; `Tool.Move`, `ToolController.StartMove(int id)`.

- [ ] Tests: costs 20% (station: 50,000 + 1,200 × full new tunnels); id, statistics and lines kept; may overlap its own lot; refused on road, water, other placed buildings, for zoned buildings and portals; refused and unchanged without money; old lot empty; riders of a moved station arrive by car.
- [ ] Implement; UI per spec; station asks with the pay dialog. Commit `feat(city): 可搬移已放置的建築`.

### Task 5: Start near the west edge (§18.5)

**Files:** Modify `SimWorld.Terrain.cs` (`StreetEndX = 13`), `DemoCity.cs` (`x0 = 14`), `Main.cs` (cameras, tours), `tools/bench/Scenarios.cs`, tests that start roads at column 27.

- [ ] Test: a new city's street ends at column 13; the demo town starts at column 14, has water access over the bridge and all its plants.
- [ ] Tests and bench start their roads from `SimWorld.StreetEndX`, so their towns stay where they were. Existing suite green. Commit `feat(city): 起始位置移到西側邊緣`.

### Task 6: Road gates (§18.2)

**Files:** Create `sim/SimWorld.Gates.cs`, `sim.tests/City/GateTests.cs`; Modify `SimWorld.Terrain.cs`, `SimWorld.City.cs`, `SimWorld.Industry.cs`, `SimWorld.Actions.cs`, `RoadRenderer.cs`, `VehicleRenderer.cs`

**Interfaces — Produces:** `SimWorld.Gates : IReadOnlyList<int>`, `IsGate(int)`, `GateFor(int cell, int who, bool inbound) : int` (-1 none), `QueuedOutside : int`, `GateCarsPerLaneMinute = 2`.

- [ ] Tests: an east edge road becomes a gate and outsiders use it; one-way and edge-hugging roads do not; the quicker gate wins and near ties alternate; 2 cars per inbound lane per minute enter, the wait is in the commute; the highway has no limit; bulldozing the gate sends the queue elsewhere or ends the trip; gates are found again after loading.
- [ ] Draw each gate's road 60 cells out into the fog and cars driving in and out on it. Commit `feat(city): 道路接到地圖邊緣即通往外地`.

### Task 7: Outsiders' share and figures (§18.4)

**Files:** Modify `SimWorld.City.cs`, `Domains.cs`, `L10n.cs`; Test `GateTests.cs`

**Interfaces — Produces:** `SimWorld.OutsiderLimit : int` = max(200, 50% of jobs; 70% with a running outside line).

- [ ] Tests: outsiders never hired past the limit; same jobs filled by outsiders leave `DemandR` no lower than unfilled ones. Panel row "外地通勤者". Commit `feat(city): 外地通勤者設上限並列入分區面板`.

### Task 8: Metro to the outside (§18.3)

**Files:** Create `sim/SimWorld.Portal.cs`, `sim.tests/Transit/PortalTests.cs`; Modify `Buildings.cs` (`MetroPortal = 17`), `Metro.cs`, `SimWorld.Metro.cs`, `SimWorld.Transit.cs`, `SimWorld.City.cs`, `SaveGame.cs`, `ToolController.cs`, `Models.cs`, `CivicRenderer.cs`, `MetroRenderer.cs`, `L10n.cs`

**Interfaces — Produces:** `CanPlacePortal(Int2)`, `IsPortal(int buildingId)`, `OutsideLines : int`, `MetroNetwork.PortalCost = 50_000`, `OffMapCells = 20`; `CreateMetroLine`/`QuoteMetroLine*` accept an edge cell as first or last stop.

- [ ] Tests: quote = portal + tunnels + trains; refused mid-line, on loops, without a city station; outsiders ride in by morning and out by evening and pay; portal gives no land value and nobody walks to it; jobs without a road gate are filled; 40 extra hires per step only near the line; deleting the line mid-trip ends trips without error; save round trip.
- [ ] UI: the metro line tool highlights and accepts edge cells; model; trains leave the map. Commit `feat(metro): 捷運可通往外地`.

### Task 9: Balance and delivery (§18.10)

**Files:** Modify `tools/bench/Scenarios.cs`, `Program.cs`, `README.md`, constants as needed.

- [ ] Bench scenarios `outside-good`, `outside-idle`, `outside-bad`, `gate-road`; meet §18.10, with `metro-good`, `metro-bad` and `village` still on target. Record tuned numbers in the spec.
- [ ] Full suite, UI tour, playtest, exported build, fps against the previous version, one fresh whole-branch review, one fix pass.
