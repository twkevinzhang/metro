# Android 實機量測與觸控操作 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 量出 Pixel 10a 的 fps、確認 web 存檔留得住，再讓 Android App 能只用手指從空地圖蓋到大城市。

**Architecture:** 手勢判讀與預覽規則放進新的純 C# 模組 `OpenCity.Touch`，可單獨測試。遊戲端由 `TouchInput` 收手指事件，再分給鏡頭、`ToolController` 與介面。滑鼠路徑維持原樣，由 `TouchMode.On` 切換。

**Tech Stack:** C# / .NET 10、Godot 4.8 .NET、xUnit、adb

**Spec:** `docs/superpowers/specs/2026-12-26-android-web-design.md`

**範圍：** 規格第 8 節的第 1、2 階段。第 3 階段（速度）要看第 1 階段的數字，第 4 階段（web）要看存檔結果，兩者到時各寫一份計畫。

## Global Constraints

- `TouchMode.On` 為 false 時，macOS／Windows 的操作、版面、畫面不得改變。
- 橫向；可點的東西至少 48 dp；點與拖的分界 8 dp；邊緣自動捲動區 48 dp。
- 畫面不放任何教學文字。
- 模組不得參照 Godot。引擎留在 4.8、net10.0。
- 套件 `dev.opencity.game.dev`、只出 arm64、用 `~/.android/debug.keystore`，憑證 SHA-256 必須是 `5d8d88556c9b3b5f56847637aea4a4395161e46cb1a05a6047795b8a5b3bbdd1`，不符就停。
- 手機只覆蓋安裝，不卸載、不清資料。不使用模擬器。
- 不改使用者的 Godot 設定與 `~/.dotnet`。
- 不在這個工作目錄跑 `scripts/export.sh`：它會先刪掉整個 `build/`，試驗檔與 APK 都在裡面。
- 提交前讀 `/make-git`；只提交到 `feat/web-android`，不推送。
- 測試只跑各任務列出的；整城測試要先問使用者。

## Review Focus

1. 手指在地圖上按下、在工具列上放開：拖曳要正常結束，不能卡在「手指還按著」。→ Task 5
2. 拖曳到一半來電或跳出系統畫面，收不到放開事件：回來後第一次觸碰要正常。→ Task 2、7
3. 預覽停著時城市變了（位置被蓋掉、錢花光）：按 ✓ 不能花錯錢，預覽留著並說原因。→ Task 5
4. 自動存檔寫到一半 App 被關掉：上一份自動存檔必須還讀得到。→ Task 7
5. 在存檔清單上滑動捲動：不能誤載入手指底下那份存檔。→ Task 6

## File Structure

| 檔案 | 責任 |
|---|---|
| `modules/OpenCity.Touch/Gestures.cs` | 手指事件 → 點、拖、鏡頭手勢 |
| `modules/OpenCity.Touch/Draft.cs` | 預覽停在哪、✓ 與 ✕ 該做什麼 |
| `modules.tests/OpenCity.Touch.Tests/` | 上面兩者的測試 |
| `game/Scripts/TouchMode.cs` | 是否觸控、dp 換算、介面放大倍率 |
| `game/Scripts/TouchInput.cs` | 收 Godot 手指事件並分派 |
| `game/Scripts/ToolController.Touch.cs` | 預覽與確認接到現有工具 |
| `game/Scripts/Hud.Touch.cs` | ✓ ✕ ⟳ ◎、長按說明、一次一個面板、返回鍵 |
| `game/Scripts/MainTouch.cs` | `--touchtest` 自動試玩 |
| `scripts/export-android.sh` | 匯出 APK 並核對簽章 |

---

### Task 1: 實機量測與 web 存檔驗證

需要使用者把 Pixel 10a 接上 USB。web 的部分不需要手機，可以先做。

**Files:** 不改專案。使用 `build/opencity-dev.apk` 與 `build/spike/web/`。

- [ ] **Step 1：web 存檔。** 在試驗副本加一段只供測試的程式：進大示範城市後呼叫 `Main.SaveCity()`，再印出 `Saves.List().Count` 與最新一筆的人口。重新整理頁面後再印一次。
  預期：重新整理後筆數不變，`LoadCity()` 成功，人口相同。
- [ ] **Step 2：直接寫檔若留不住，** 改用 `JavaScriptBridge` 把同一份檔案存進 IndexedDB 再試一次。兩種都不行就停下來回報使用者。
- [ ] **Step 3：裝機前核對。** `adb devices` 看得到一台手機。`apksigner verify --print-certs build/opencity-dev.apk` 的指紋與 Global Constraints 相同。`adb shell pm path dev.opencity.game.dev` 若已有安裝，取出那份 APK 核對同一把金鑰，不同就停。
- [ ] **Step 4：安裝並執行。** `adb install -r build/opencity-dev.apk`，再以 `adb shell monkey -p dev.opencity.game.dev 1` 啟動。
  預期：畫面出現大示範城市，九組 fps 顯示在螢幕並寫進 `adb logcat -s godot`。
- [ ] **Step 5：量規格第 5 節的門檻。** 測試版的三種鏡頭都不是規格要的，所以重匯一份：鏡頭距離 450、俯角 35 度、08:00、1 倍速，低／中／高各量 30 秒，之後用「低」連續跑 10 分鐘，每分鐘印一次 fps。先另寫一份存檔停在 08:00，避免每次等時鐘。
- [ ] **Step 6：回報數字並等使用者決定是否往下。** 若 App 打不開，或「低」不到 15 fps，先回來改規格。

### Task 2: 手勢判讀

**Files:**
- Create: `modules/OpenCity.Touch/OpenCity.Touch.csproj`（參照 `OpenCity.Core`）、`modules/OpenCity.Touch/Gestures.cs`
- Create: `modules.tests/OpenCity.Touch.Tests/OpenCity.Touch.Tests.csproj`、`GesturesTests.cs`
- Modify: `opencity.slnx`

**Interfaces — Produces**（namespace `OpenCity.Touch`）：
```csharp
public readonly record struct Point(float X, float Y);
public enum GestureKind { Tap, DragStart, DragMove, DragEnd, DragCancel, View }
/// View：At = 兩指中點，From = 上一次的中點，Zoom = 指距比例（>1 為張開），Turn = 弧度
public readonly record struct Gesture(GestureKind Kind, Point At, Point From, float Zoom = 1, float Turn = 0);
public sealed class GestureReader(float slop)
{
    public void Down(int finger, Point at, List<Gesture> into);
    public void Move(int finger, Point at, List<Gesture> into);
    public void Up(int finger, Point at, List<Gesture> into);
    public void Reset(List<Gesture> into);   // 拖曳中會發出 DragCancel
    public Point? Dragging { get; }          // 單指拖曳中的目前位置
}
```

- [ ] **Step 1：寫測試**（slop = 10）
  - `AStillFingerIsATap`：按下 (100,100)、移到 (106,100)、放開 → 只有一個 `Tap`，At 為按下的 (100,100)。
  - `PastTheSlopItIsADrag`：移到 (120,100) → `DragStart` At (100,100) 接 `DragMove` At (120,100)；放開 → `DragEnd` At 放開處，沒有 `Tap`。
  - `ASecondFingerCancelsTheDrag`：拖曳中按下第二指 → `DragCancel`；之後兩指移動只發 `View`。
  - `ASecondFingerBeforeTheSlopLeavesNoTap`：未成拖曳就放第二指，全部放開 → 沒有 `Tap`、沒有 `DragCancel`。
  - `PinchTwistAndSlide`：指距 100 → 200 時 `Zoom` 為 2（誤差 0.001）；順時針轉 90 度時 `Turn` 為 π/2；兩指同移 (30,0) 時 At − From 為 (30,0)。
  - `TheFingerLeftBehindDoesNothing`：抬起一指後，剩下那指移動與放開都不發任何手勢；全部放開後下一次點擊正常。
  - `AThirdFingerIsIgnored`、`UnknownFingersAreIgnored`：沒按下過的手指 Move／Up 不發任何手勢。
  - `ResetForgetsLostFingers`：拖曳中 `Reset` → `DragCancel`；接著同編號手指再按下、放開 → `Tap`。
- [ ] **Step 2：** `dotnet test modules.tests/OpenCity.Touch.Tests` → 因型別不存在而失敗。
- [ ] **Step 3：實作** `GestureReader`。`View` 用前兩指的向量前後相比，角度差收在 ±π。
- [ ] **Step 4：** 同一指令 → 全過。
- [ ] **Step 5：提交** `feat(touch): 手勢判讀`

### Task 3: 預覽與確認規則

**Files:** Create `modules/OpenCity.Touch/Draft.cs`、`modules.tests/OpenCity.Touch.Tests/DraftTests.cs`

**Interfaces**
- Consumes: `Int2`（`OpenCity.Core`，namespace `OpenCity.Sim`）
- Produces：
```csharp
/// Look 看東西、Span 拉範圍、Spot 點位置、Stops 依序點站、Lift 拿起分區、Venue 選場地
public enum Way { Look, Span, Spot, Stops, Lift, Venue }
public enum Act { None, Look, Commit, AddStop, FinishLine, DropStop, LiftZones, DropZones, PickVenue, PutDown }
public sealed class Draft
{
    public Way Way { get; }
    public Int2? Start { get; }     // Span、Lift 的起點；其他為 null
    public Int2? End { get; }       // 預覽所在；沒有預覽時為 null
    public bool PansOnDrag { get; } // Look、Stops、Venue 為 true：單指拖是移動地圖
    public void Take(Way way);      // 換工具，清掉預覽
    public void Clear();
    public Act Tap(Int2? cell);
    public void DragStart(Int2? cell);
    public void DragMove(Int2? cell);
    public Act DragEnd();
    public void DragCancel();       // 回到這次拖曳之前的預覽
    public Act Confirm(int stops);  // 只決定動作；預覽由呼叫端在成功後 Clear
    public Act Cancel(int stops, bool holdingZones);
}
```

- [ ] **Step 1：寫測試**
  - `ASpanStaysAfterTheFingerLifts`：Span，拖 (1,1) → (5,1)、放開 → 回傳 `None`，Start (1,1)、End (5,1)；`Confirm(0)` = `Commit`。
  - `ATapOnASpanToolIsOneCell`：Start 與 End 都是該格。
  - `ANewDragReplacesTheDraft`；`ACancelledDragBringsTheOldDraftBack`。
  - `ADragStartedOffTheMapWaitsForTheFirstCell`：DragStart(null)、DragMove((3,3)) → Start (3,3)；拖出地圖（null）時 End 保留最後一格。
  - `ASpotFollowsTheFinger`：Spot 拖曳時 End 跟著走，Start 一直是 null。
  - `StopsGoInAtOnce`：Stops 點一下 → `AddStop`；`Confirm(1)` = `None`，`Confirm(2)` = `FinishLine`；`Cancel(2, false)` = `DropStop`，`Cancel(0, false)` = `PutDown`。
  - `ZonesAreLiftedWithoutConfirming`：Lift，拖曳放開 → `LiftZones`；呼叫端接著 `Take(Way.Spot)`。
  - `CancelGoesOneStepBack`：Spot 有預覽且拿著分區：第一次清掉預覽並回傳 `None`，第二次 `DropZones`；沒拿分區時第二次 `PutDown`。
  - `LookAndVenueNeedNoConfirm`：點一下分別回傳 `Look`、`PickVenue`；`Confirm(0)` = `None`。
- [ ] **Step 2：** `dotnet test modules.tests/OpenCity.Touch.Tests` → 失敗。
- [ ] **Step 3：實作** `Draft`。
- [ ] **Step 4：** 同一指令 → 全過。
- [ ] **Step 5：提交** `feat(touch): 預覽與確認的規則`

### Task 4: 觸控模式與放大的介面

**Files:**
- Create: `game/Scripts/TouchMode.cs`
- Modify: `game/OpenCity.Game.csproj`（加上 `OpenCity.Touch` 參照）
- Modify: `game/project.godot`（`window/handheld/orientation=4`）、`game/Scripts/Main.cs:_Ready`、`game/Scripts/Hud.cs`（`NewButton`、`NewTextButton`、`Door`、`BuildToolbar`、`Layout`）、`HudPay.cs`、`HudJump.cs`、`StatusCard.cs`、`EventPanel.cs`、`IndustryPanel.cs`

**Interfaces — Produces：**
```csharp
public static class TouchMode
{
    public static bool On { get; }           // Android、手機瀏覽器（web_android），或參數 --touch
    public const float Finger = 60;          // 48 dp
    public const float Slop = 10;            // 8 dp
    public const float Edge = 60;            // 48 dp
    public static void Apply(Window window); // 設 ContentScaleFactor，讓 1 個介面單位 = 0.8 dp
    public static Vector2 AtLeast(float w, float h); // On 時兩邊至少 Finger，否則原值
}
```
`Apply`：`ContentScaleFactor = 900 / (畫面短邊的 dp / 0.8)`；dp 由 `DisplayServer.ScreenGetDpi() / 160` 換算；桌面用 `--touch` 時短邊固定當作 411 dp，倍率約 1.75。

- [ ] **Step 1：** `Main._Ready` 開頭呼叫 `Apply`。未開觸控時不得碰 `ContentScaleFactor`。
- [ ] **Step 2：** 按鈕、可點的數字、滑桿高度、`ZoneTable` 的列、面板內其他自建按鈕，尺寸一律經過 `TouchMode.AtLeast`。
- [ ] **Step 3：** 觸控時，工具列與選項盤放進水平 `ScrollContainer`，寬度上限為安全區寬度；裡面的按鈕用 `MouseFilter.Pass`，`ScrollDeadzone = Slop`。選中的按鈕捲到看得見。
- [ ] **Step 4：** `Layout()` 的邊距改由 `DisplayServer.GetDisplaySafeArea()` 換算，至少 16。桌面維持固定 16。
- [ ] **Step 5：** 面板高度超過上方資訊列與工具列之間的空間時，內容包進垂直 `ScrollContainer`。
- [ ] **Step 6：驗證版面。** `$GODOT --path game --resolution 1212x540 -- --touch --ux=<scratchpad>/ux`，看每張截圖。
  預期：文字沒有重疊，所有按鈕在畫面內或捲得到，沒有小於 60 單位的可點物件。
- [ ] **Step 7：驗證桌面沒變。** 改動前後各跑一次 `$GODOT --path game -- --ux=<dir>`，逐張比對介面截圖。
- [ ] **Step 8：提交** `feat(touch): 觸控模式與放大的介面`

### Task 5: 手指接到鏡頭與工具

**Files:**
- Create: `game/Scripts/TouchInput.cs`、`game/Scripts/ToolController.Touch.cs`、`game/Scripts/Hud.Touch.cs`、`game/Scripts/MainTouch.cs`
- Modify: `game/Scripts/CameraRig.cs`、`game/Scripts/ToolController.cs`（`_UnhandledInput`、`_Process`、`Take`）、`game/Scripts/Hud.cs`（`_cost` 的位置）、`game/Scripts/Main.cs`

**Interfaces**
- Consumes: `GestureReader`、`Draft`、`TouchMode`
- Produces：
```csharp
// CameraRig
public void Slide(Vector2 from, Vector2 to); // 手指底下的地面跟著手指
public void ZoomBy(float factor);            // 上下限 40–3200，與滾輪相同
public void TurnBy(float radians);
public void TiltBy(float pixels);            // 係數 0.004，上下限與右鍵拖相同
public void Level();                         // 回到 Yaw −35°、Pitch 48°，走最短的轉向
// ToolController（partial）
public Draft Draft { get; }
public static Way WayOf(Tool t);
public void Do(Act act);
public void ConfirmDraft(); public void CancelDraft();
public bool CanTurn { get; } public void Turn();
public bool Confirmable { get; }             // 有東西可按 ✓
public bool Fits { get; }                    // PreviewWhy 為 None 且錢夠
// Hud（partial）
public bool Covers(Vector2 at);              // 任何看得見的面板或按鈕蓋住這一點
```

- [ ] **Step 1：鏡頭方法。** `Slide` 用兩點的 `GroundHit` 相減；任一點打不到地面，或位移超過 `Distance` 時，改用現有的 `Pan`。滑鼠路徑改呼叫同樣的方法，係數不變。
- [ ] **Step 2：`TouchInput`** 用 `_Input` 收 `InputEventScreenTouch`／`ScreenDrag`，不吃掉事件。手指按下時若 `Hud.Covers(at)` 或 `Main.Asking`，那根手指整段都不交給 `GestureReader`；移動與放開一律轉交，所以在工具列上放開也會正常結束。
- [ ] **Step 3：分派。** `View` → `Slide`、`ZoomBy`、`TurnBy`。`Drag*` 在 `Draft.PansOnDrag` 時移動鏡頭，否則交給 `Draft`。Span、Lift 拖曳中手指距螢幕邊 60 單位內時，每幀以現有 WASD 的速度往那邊捲，並用同一個手指位置重算終點。
- [ ] **Step 4：工具接線。** `WayOf`：
  - Look：`Inspect`
  - Span：四種道路、分區、四種工業地、`BusLane`、`Bulldoze`
  - Spot：`Placed(t)` 有值的、`BusStop`、`Ramp`、四種交流道、`Move`、已拿起分區的 `CopyZones`
  - Stops：`MetroLine`、`BusLine`
  - Lift：還沒拿起分區的 `CopyZones`
  - Venue：`Event`

  觸控時 `_Process` 設 `Hover = Draft.End`、`_dragStart = Draft.Start`，不讀滑鼠；`_UnhandledInput` 的滑鼠分支直接返回，`CameraRig` 也是。`Commit()` 照舊使用。Stops 的 `Hover` 用最後一站，讓現有報價顯示整條線的價格。Look 點過的格子留作 `Hover`，直到移動地圖或換工具，讓地圖上「為什麼沒人來」的說明看得到。
- [ ] **Step 5：確認。** `ConfirmDraft` 永遠照現有路徑送出；`Fits` 為 true 才清掉預覽，否則留著。`Main.Asking` 變成 true 時清掉預覽，但捷運線已點的站照現況保留到付款。`DropStop` 拿掉最後一站，歸零時 `Extending = -1`。
- [ ] **Step 6：右側按鈕。** 由上而下 ⟳、✕、✓，各 72 單位見方，貼右側安全區，在工具列上方。⟳ 依 `CanTurn` 顯示。✓ 只在 `Confirmable` 時顯示，`Fits` 為 false 時變淡但仍可按，按了由遊戲說原因。✕ 在有預覽、有站、拿著分區、拿著工具或開著領域圖時顯示。◎ 在右上，點一下 `Level()`，按住上下拖 `TiltBy`。現有坡道盤裡的轉向卡在觸控時隱藏。
- [ ] **Step 7：價格與原因** 在觸控時跟著預覽終點在螢幕上的位置，並限制在安全區內；不檢查滑鼠停在哪個元件上。
- [ ] **Step 8：`--touchtest=DIR`。** 用 `Input.ParseInputEvent` 送出 `InputEventScreenTouch`／`ScreenDrag`，印 `TOUCHTEST <名稱> ok|FAIL`，結束印 `TOUCHTEST done`：
  - `road-waits`：拖完道路，道路數不變；按 ✓ 後增加。
  - `cancel`：拖完按 ✕，道路數與錢都不變，工具還在手上；再按 ✕ 工具放下。
  - `release-on-toolbar`：在工具列上放開，預覽留著；下一次點擊正常。
  - `two-fingers`：拖到一半放第二指，預覽消失、鏡頭移動、什麼都沒蓋。
  - `pinch`、`twist`、`tilt`、`level`：四個鏡頭值往正確方向變，`level` 回到原值。
  - `edge`：拖到右緣停 1 秒，鏡頭移動，預覽終點變遠。
  - `stale`：預覽停著時在同一位置放一座建築，按 ✓ → 錢不變、預覽還在。
  - `poor`：錢設為 0，按 ✓ → 沒有蓋、預覽還在。
  - `each-tool`：每種工具照規格 4.5 的表走一次，確認蓋出或拆掉。
  - `metro`：點兩站、✕ 拿掉一站、再點回、✓ → 出現付款詢問，答是後多一條線。
  - `copy`：拖曳拿起、⟳ 轉向、點位置、✓ 貼上。
- [ ] **Step 9：跑兩個自動試玩。**
  `$GODOT --headless --path game -- --touch --touchtest=<scratchpad>/touch` → 沒有 `FAIL`，且出現 `TOUCHTEST done`。
  `$GODOT --headless --path game -- --playtest=<scratchpad>/play`，改動前後各一次 → `PLAYTEST` 各行相同。
- [ ] **Step 10：提交** `feat(touch): 用手指蓋城市`

### Task 6: 長按說明、點按與一次一個面板

**Files:** Modify `game/Scripts/Hud.Touch.cs`、`Hud.cs`（`Door`、`OnToolChanged`）、`Hud.Saves.cs`（`SaveRow`）、`ZoneTable.cs`、`MainTouch.cs`

**Interfaces — Produces：** `internal static void OnTap(Control c, Action act)`：桌面在左鍵按下時動作，與現在相同；觸控在放開時動作，手指移動超過 `Slop` 或說明已顯示就不動作。

- [ ] **Step 1：** `Door`、`SaveRow` 改用 `OnTap`。`ZoneTable` 的列在觸控時點一下設 `maps.Focus`，再點同一列取消；桌面維持滑鼠停留。
- [ ] **Step 2：長按 0.5 秒**顯示說明：從手指底下的元件往上找第一個有 `TooltipText` 的，用現有說明的外觀畫在手指上方。放開收起。按住的是按鈕時，要讓這次放開不觸發它，切換狀態也不能變。
- [ ] **Step 3：一次一個面板。** 觸控時只顯示順序最前面的：詢問／付款 → 破產／開始／存檔清單 → 設定 → 時空跳躍 → 活動 → 建築卡／路線卡 → 選項盤 → 領域圖面板。其他的只是先藏起來，前面的關掉就回來。
- [ ] **Step 4：** 觸控時，從選項盤選好卡片後選項盤收起，工具留在手上；再按工具列同一顆按鈕重新打開。否則選項盤會蓋住四成畫面。
- [ ] **Step 5：** `--touchtest` 加上：
  - `hold`：長按「暫停」0.7 秒 → 說明出現，放開後速度沒變。
  - `scroll-saves`：在存檔清單上滑 100 單位 → 沒有載入。
  - `tap-save`：點一下 → 載入。
  - `one-panel`：開設定時建築卡藏起來，關掉後回來。
  - `tray-folds`：選卡片後選項盤收起，工具還在手上。
- [ ] **Step 6：** 跑 Task 5 Step 9 的兩個指令 → 結果同樣要求。
- [ ] **Step 7：提交** `feat(touch): 長按看說明、一次一個面板`

### Task 7: 返回鍵、切到背景與自動存檔

**Files:**
- Modify: `sim/SaveSlots.cs`、`sim.tests/City/SaveSlotsTests.cs`、`game/Scripts/Main.cs`（`_Notification`、`Enter`、`LoadCity`）、`Hud.Touch.cs`、`Hud.Saves.cs`、`L10n.cs`、`MainTouch.cs`

**Interfaces — Produces：**
```csharp
// SaveSlots
public const string AutoId = "auto";
public Slot AddAuto(SimWorld w, DateTime now); // 覆蓋上一份，沒有縮圖
// Slot
public bool Auto => Id == AutoId;
// Hud
public bool Back(); // 退一層；沒有東西可退時回傳 false
```

- [ ] **Step 1：寫測試**（`SaveSlotsTests`）
  - `OnlyTheLatestAutosaveIsKept`：`AddAuto` 兩次 → 清單只有一份 `Auto`，日期與錢是第二次的；玩家自己的存檔都還在。
  - `AnAutosaveCutShortLeavesTheLastOne`：先 `AddAuto`，再放一個寫到一半的暫存檔 → `Load(AutoId)` 讀到第一份。
  - `TheAutosaveTakesItsPlaceByTime`：自動存檔比較新時排在清單第一個。
- [ ] **Step 2：** `dotnet test sim.tests --filter SaveSlots` → 新測試失敗。
- [ ] **Step 3：實作** `AddAuto`：先完整寫到同資料夾的暫存檔，再用 `File.Move(…, overwrite: true)` 換上；清單不列出暫存檔。
- [ ] **Step 4：** 同一指令 → 全過。
- [ ] **Step 5：切到背景。** Android 收到 `NotificationApplicationPaused` 時：速度設為暫停、`GestureReader.Reset`、已進入城市才 `AddAuto`。開始畫面與空白世界不存。存檔失敗只記錄，不得讓 App 停掉。回來時維持暫停。
- [ ] **Step 6：** 存檔清單中自動存檔那列標「自動存檔」（英文 `Autosave`）。
- [ ] **Step 7：返回鍵。** `GetTree().QuitOnGoBack = false`；`NotificationWMGoBackRequest` → `Hud.Back()`：詢問答否 → 關面板 → `CancelDraft`。沒有東西可退就不做事。
- [ ] **Step 8：** `--touchtest` 加上：
  - `back`：依序開設定、拿道路工具、拉出預覽；四次返回依序關設定、清預覽、放下工具、離開領域圖，第五次什麼都沒變。
  - `background`：送出暫停通知 → 速度為暫停、多一份自動存檔；接著點一下正常。
- [ ] **Step 9：** 跑 Task 5 Step 9 的兩個指令 → 結果同樣要求。
- [ ] **Step 10：提交** `feat(touch): 返回鍵與切到背景時自動存檔`

### Task 8: 正式的 Android 匯出與實機驗收

**Files:** Create `scripts/export-android.sh`；Modify `game/export_presets.cfg`、`README.md`

- [ ] **Step 1：安裝** `build-tools;36.1.0`（Android 官方 SDK 管理工具）。其他已安裝的版本不動。
- [ ] **Step 2：Android 匯出設定**，照試驗版：arm64、`dev.opencity.game.dev`、名稱 `opencity dev`、全螢幕，不帶 `--phone`。
- [ ] **Step 3：`scripts/export-android.sh`**：用 `build/godot-home` 當暫存 HOME，寫入 SDK、JDK、金鑰路徑，所以不碰使用者的 Godot 設定；匯出到 `build/opencity-dev.apk`；核對簽章指紋，不符就以非零結束並刪掉剛匯出的檔案。它不刪 `build/` 其他內容。
- [ ] **Step 4：** 執行腳本 → 結束碼 0，並印出相符的指紋。
- [ ] **Step 5：安裝到手機**，核對方式同 Task 1 Step 3，用 `adb install -r`。
- [ ] **Step 6：在手機上檢查只有實機才知道的事：** 工具列能滑且滑動不誤觸按鈕、瀏海沒有遮到東西、中文正常、切到背景再強制關掉後能從「自動存檔」讀回、系統返回手勢可用、存檔耗時不會讓系統判定沒回應。
- [ ] **Step 7：README** 的操作表加觸控一欄，開發指令加 `scripts/export-android.sh` 與 `--touchtest`。
- [ ] **Step 8：提交** `feat(android): 匯出 Android 版`
- [ ] **Step 9：請使用者玩一次**，從空地圖蓋起。通過後再寫第 3 階段的計畫。

---

## 完成前要跑的（便宜的）

```bash
dotnet test modules.tests/OpenCity.Touch.Tests
dotnet test sim.tests --filter SaveSlots
```
加上 Task 5 Step 9 的兩個自動試玩。相對完整的測試（全部 `dotnet test`、手機連玩 10 分鐘）先問使用者。
