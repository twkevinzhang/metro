# 把 `sim/` 拆成可獨立測試的模組

狀態：草案，等使用者核准。核准前不動程式。

## 為什麼

調一個交通參數，要等整座城市跑完才看得到結果。`SimWorld` 是一個拆成 25 個 partial 檔、約 5,700 行的類別，各功能直接讀寫彼此的私有資料；344 個測試方法約只有 26 個不用建城市。

使用者的決定：

- 大改。每個模組要能獨立測試，不依賴其他模組。
- 交通第一個拆。機制互相影響（塞車造成工廠缺工）不是不拆的理由。
- 採做法 B：每個模組一個專案，由 `SimWorld` 按固定順序傳遞結果。
- 多組對話同時進行，使用者只跟主對話說話。
- 切成 12 個模組；水電與垃圾從公共設施獨立出來，其餘在模組內分塊。

## 目標與非目標

目標：

1. 每個模組的測試專案只引用該模組與 `Core`，用假輸入就能跑。
2. 模組引用另一個模組會編譯失敗。
3. 搬完後，同一座城市、同一個種子的結果與搬之前逐位元相同。

非目標：

- 不改玩法、數值、存檔格式。
- 不改 `game/` 的畫面與行為。
- 不做遊戲內調參面板，也不做外部參數檔。拆完後另案處理。
- 不順手修搬移中發現的問題，列在文末另案處理。

算失敗的情況：測試專案雖然獨立，卻要先組出半座城市才能測；或為了拆開而讓數值悄悄改變。

## 考慮過的做法

| 做法 | 取捨 | 結果 |
|---|---|---|
| A 同專案內拆類別 | 改動最少，但沒有強制力 | 未採用 |
| B 獨立專案，協調者按順序傳遞 | 編譯器強制、順序看得清楚；專案變多 | **使用者選定** |
| C 獨立專案，事件廣播 | 最鬆散，但塞車這類連鎖問題難追 | 未採用 |

## 模組

```
                         sim/  OpenCity.Sim
              SimWorld：順序、傳遞、玩家操作、存檔、門面
   ┌──────────┬──────────┬───┴──────┬──────────┬──────────┐
Traffic    Transit    Residents  Travel     Land       Finance
Homes      Shops      Industry   Civic      Utilities  Garbage
   └──────────┴──────────┴───┬──────┴──────────┴──────────┘
                     Core：格子、時間、道路圖、共用型別
```

| 專案 | 負責 | 不負責 |
|---|---|---|
| `Core` | 格子、時鐘、道路圖與連通區、找路、建築身分、行程型別、範圍計算 | 任何會隨時間改變城市的規則 |
| `Traffic` | 行車、號誌、路況、快轉估算、出入口排隊、過境車流 | 誰出門、選什麼交通工具、共乘、造路收費 |
| `Transit` | 公車、地鐵、轉乘、候車、搭乘報價、票價統計、車站地價加成 | 選交通工具、扣款、招募外地人 |
| `Residents` | 居民名冊、住處與工作人數、找工作、作息、出勤累計、離職、購物意願與行程 | 路徑、商場庫存、稅 |
| `Travel` | 收報價選交通工具、共乘湊車、街區到商場的時間表 | 路徑怎麼算、班車怎麼開 |
| `Land` | 分區圖、地價合成、等級、壞日子計數、廢棄時機 | 設施加成的數值、錢 |
| `Homes` | 住宅需求、容量、通勤換算成地價目標 | 誰入住、誰找到工作 |
| `Shops` | 商場與街角小店：吸引力與抽選商場、客滿被拒人數、庫存、訂貨與選貨源、縮編 | 居民何時出門、車怎麼開 |
| `Industry` | 四種工業的需求、進駐條件、離開原因、貨車派遣、閒置地 | 路徑、員工名單 |
| `Finance` | 稅率、稅額、貸款、債券、日結 | 決定蓋什麼 |
| `Civic` | 學校公園、治安、消防醫療、公園訪客 | 地價合成、拆建築、扣錢 |
| `Utilities` | 水、電、污水：沿路供應、先到先得、剩餘量與預留 | 誰能蓋房、沒水電的後果 |
| `Garbage` | 垃圾累積、垃圾車收運與回場、堆積判定 | 堆積對地價與健康的影響、車怎麼開 |

### 模組內的分塊

模組內部再分成互不引用的類別，各自有測試。編譯器守不住這一層，靠測試與審查。

| 模組 | 分塊 | 不獨立成專案的原因 |
|---|---|---|
| `Traffic` | 行車、號誌、出入口、快轉估算 | 共用同一批車與路況。固定號誌的時間表是純計算，單獨測時不用放車 |
| `Civic` | 涵蓋與教育、治安、消防醫療、訪客 | 共用荒廢度與涵蓋範圍，治安與訪客共用亂數 |
| `Transit` | 公車、地鐵、轉乘 | 轉乘要同時看兩邊路網 |
| `Industry` | 需求、進駐與撤離、貨車派遣 | 貨車是否順暢決定撤離 |
| `Shops` | 商場、街角小店 | 小店規則很少 |

四種工業不各拆一個：規則相同，只差參數。

### 檔案位置

- 模組：`modules/OpenCity.<名稱>/`；測試：`modules.tests/OpenCity.<名稱>.Tests/`。
- 不放在 `sim/` 底下，否則 `sim/OpenCity.Sim.csproj` 會把模組原始碼一起編進去。
- `sim/` 留下協調者，`sim.tests/` 留下串接測試。
- 命名空間一律維持 `OpenCity.Sim`，`game/` 與 `tools/bench` 不用改引用。

## 模組之間的規則

1. **只引用 `Core`。** 只有 `sim/` 能引用多個模組。
2. **輸入是純資料。** 只有一個模組要用的輸入型別，定義在那個模組裡；兩個以上要用的才放 `Core`。
3. **允許唯讀的即時查詢，只有兩種。** 介面定義在 `Core`，由協調者實作，測試給假表。
   - `ITravelTimes`：行車秒數，量太大，不傳整張表。
   - `IBuildings`：某棟現在的身分、等級、在場人數、是否廢棄、有無水電、門口路格。這些值在同一個迴圈裡就會變（邊雇人邊加人數），傳快照會算出不同結果。
4. **每個模組只有一個輸出口。** 會立刻引發後續動作的結果（車子抵達、派車、乘客放棄候車），透過建立模組時傳入的單一接收函式交給協調者。它只有一個接收者，不是廣播；測試時接到一個清單即可。
5. **亂數由外面傳入。** 共用同一個 `Random` 的模組由協調者傳同一個實例，抽取順序不變。
6. **狀態歸一個模組所有。** 別的模組要看，由協調者傳過去；要改，由協調者呼叫擁有者的方法。
7. **編號會重複使用。** 拆除建築時，協調者通知每個模組。現在會清的照清，現在沒清的（例如工廠在外的貨車數 `_lorryOut`）照舊保留，否則結果會變。

第 4 點不用「整個 tick 跑完再交結果」，因為每個 tick 內有 3 個物理小步，第 1 小步抵達的車，下一趟可能在同一 tick 就上路；延後交付會改變車流。四組盤點都確認了這一點。盤點曾建議改用逐筆取出的迭代器，這裡改採單一接收函式：現在的 `Traffic.OnArrive` 就是這個形狀，時點不變，也沒有「忘記取完」的風險。

## 共用型別（`Core`）

```csharp
enum TripPurpose : byte { Passing, Party, Bus, Visitor, Fire, Ambulance, Patrol, Freight, Delivery, Garbage }

/// 取代用負數範圍猜車主。Number 回傳與現在相同的整數，出入口平手分配會用到它。
readonly record struct TripOwner(TripPurpose Purpose, int Id) { public int Number { get; } }

readonly record struct TripRequest(TripOwner Owner, byte Kind, int From, int To,
                                   bool FromOutside = false, int DepotCell = -1);

enum TripOutcome : byte { Arrived, NoRoute, RoadGone, TurnedBack, GaveUp, GateClosed }
readonly record struct TripResult(TripOwner Owner, TripOutcome Outcome, float Seconds);

interface ITravelTimes { float Seconds(int from, int to); int NextLink(int from, int to); float LinkCost(int link); }

/// 一天的出勤。出勤率公式只寫在這裡。
readonly record struct WorkDay(int Due, int Arrived, float CommuteSum, int CommuteCount)
{
    public float Attendance => Due > 0 ? Math.Min(1f, Arrived / (float)Due) : 1f;
}

/// 建築身分。改路會換 AccessCell，搬遷會換 Cell，所以一律現查，不留副本。
readonly record struct Lot(int Id, int Seed, Int2 Cell, int Size, BuildingKind Kind, ZoneType Zone,
                           IndustryKind Industry, bool Low, int AccessCell);

interface IBuildings { IReadOnlyList<int> Ids { get; } Lot Lot(int id); int Level(int id); int Occupants(int id);
                       bool Abandoned(int id); bool HasUtilities(int id); }

/// 站牌或車站的編號組合。Travel 只比秒數，選中後原封交回協調者。
readonly record struct RidePlan(...);
```

以上是草案；欄位在基礎階段定案，之後要改須經主對話同意。

## 塞車如何變成缺工

```
Residents ──出門意願──▶ 協調者 ──詢價──▶ Traffic / Transit
                          │ 報價
                          ▼
                       Travel ──選開車、湊滿一車──▶ 協調者 ──TripRequest──▶ Traffic
                                                                              │
Residents ◀──每位乘客的結果── 協調者 ◀── Travel 拆開共乘 ◀──TripResult────────┘
    │ 超過 90 分或失敗＝沒到；連續 3 次＝離職
    ▼ 午夜
WorkDay{應到 10, 實到 4} ──▶ 協調者 ──▶ Industry：出勤 40% → 這天算壞日子
                                        Land：滿 4 個壞日子 → 每天 10% 機率遷出
```

每一段都能單獨測：

- `Traffic`：給道路與一份 `TripRequest`，看誰幾秒到。
- `Residents`：給 6 筆失敗結果，看 `WorkDay` 是不是 `{10, 4}`。
- `Industry`：給 `{10, 4}`，看離開原因是不是缺工。
- 串接測試只確認資料有接上，不重測規則。

## 購物與補貨的分界

**購物**

1. `Residents` 決定誰、何時想出門，問協調者要去哪家。
2. `Shops` 抽選商場：用 `Travel` 的街區時間表與自己的吸引力、客滿狀態，抽籤用傳入的共用亂數。沒選到就記一次客滿被拒（現在的 `_turnedToday`，歸 `Shops`）。
3. `Residents` 記住結果並出門；到店後 `Shops` 回答買到、賣完或已關門。

`Residents` 只看到「商場編號或沒有」。第二批時選店仍留在 `sim/`，第三批搬進 `Shops`，`Residents` 不用再改。

**補貨**

1. `Shops` 判斷哪家要補貨。
2. 協調者準備貨源：出入口的秒數（含排隊），以及 `Industry` 提供、今天還有額度的物流園區。
3. `Shops` 選最快的貨源並登記票號。`_deliveries` 與各出入口的延誤倍率 `_gateRatio` 都歸 `Shops`。
4. 協調者通知 `Industry` 園區出了一趟，再派車。
5. 車到後，協調者把結果交給 `Shops`；貨源是園區時，再轉給 `Industry` 計分。

`Industry` 只派自己工廠的貨車，不派商場的補貨車。

## `Building` 怎麼拆

每個模組定義一個自己的狀態類別（例如 `LandState`、`UtilityState`），每棟建築一份。`Building` 留在 `sim/`，持有這些狀態物件，舊欄位改成轉發屬性。模組拿到的是同一份物件，以編號查詢。

單獨 `new Building { ... }` 時會自帶一組狀態，所以 `game/` 畫選單圖示的程式與現有測試不用改。

| 欄位 | 擁有者 |
|---|---|
| `Id` `Cell` `Size` `Kind` `Zone` `Industry` `Seed` `AccessCell` `Low` | `Core` 的 `Lot` |
| `Level` `LandValue` `OwnValue` `BadDays` `AbandonedDays` `Abandoned` `Exit` `Attendance` `CommuteYesterday` | `Land` |
| `Occupants` `ArrivalsToday` `DueToday` `CommuteSumToday` `CommuteCountToday` | `Residents` |
| `Powered` `Watered` `Sewered` | `Utilities` |
| `Garbage` `LastCollectedDay` `TrashPile` `CollectedToday` | `Garbage` |
| 教育、訪客、犯罪、火險、健康 | `Civic` |
| 貨運與出貨欄位 | `Industry` |
| 客人、庫存、補貨、寬限與弱日 | `Shops` |
| `TaxPaid` | `Finance` |
| `BoardedToday` `BoardedYesterday` | `Transit` |

參數跟著擁有者走，`Specs`、`IndustrySpecs`、`CommerceSpecs` 保留同名轉接給 `game/`。埋在公式裡、沒有名字的約 50 個數字，搬到新家時一併命名，值不變。稅率基準 9 與每 1% 影響 0.04 收成 `Finance` 的一個函式，其他模組收算好的稅壓；`Industry` 另外收原始稅率，因為它要比對各業的容忍上限。

`Tuning` 的四個旋鈕分回各模組：每車人數歸 `Travel`，物流台數與頻率歸 `Industry`，號誌週期歸 `Traffic`；`SimWorld.Tuning` 保留轉接，`bench sweep` 照常可用。

## 協調者留下什麼

- **每 tick 的順序**，與現在相同：時鐘 → 交通 → 地鐵 → 公車 → 出入口 → 巡邏 → 每分鐘 → 路況刷新 → 城市步 → 換日。
- **兩個不能拆的迴圈**：逐格蓋房（`Grow`）與逐棟日結（`DailyStep`）。規則搬進模組，迴圈留下，因為亂數依格子與編號交錯抽取、水電先到先得、前一棟廢棄會影響後一棟的人數。各區各跑一輪會改變整座城市。
- **`RecomputeCivic` 分三步**：`Civic` 算涵蓋與加成 → `Land` 重算地價 → `Civic` 用新地價算犯罪、火險、健康。水電、污水與垃圾堆積的狀態由協調者傳給 `Civic`。
- **垃圾日結有先後**：扣分先讀舊的堆積狀態，之後才更新。
- **玩家操作**：先向模組詢價，`Finance` 扣款成功後再執行。
- **存檔**：各模組提供擷取與還原，`SaveGame` 組成同一份 JSON，舊檔相容規則保留。

逐位元相同還要求：兩筆地價扣分要依序相減，不可先加總；補貨要一筆一筆派，因為前一台車會改變下一筆的排隊時間；登記要在派車之前，因為起訖同格時會立刻抵達。

## 怎麼證明沒搬壞

1. **基準**：搬之前，對固定幾份存檔記錄每小時的城市狀態與車輛位置雜湊。
2. **比對**：每次合併後重跑同一組，雜湊必須完全相同；不同就不合併。
3. **模組測試**：各模組的假輸入測試，隨時可跑，不需要整座城市。
4. **完整測試**：每一批合併完跑一次，約 12 分鐘。

一天的短比對走不到遷出、廢棄、拆除，所以基準存檔要先調好：有些建築已累積 4 個壞日子，有些已廢棄 2 天。基準還要包含一次時空跳躍、一次存檔後讀檔。存檔由 bench 的城市產生，不使用使用者自己的存檔。

比對證明的是「這幾座城市相同」，不是所有情況都相同；沒走到的規則靠模組測試補。

**跑模擬的範圍**：核准本設計即同意以下項目，超出要再問。

| 項目 | 次數 | 每次 | 合計 |
|---|---|---|---|
| 比對（含第一次建基準） | 約 12 | 2 分鐘內 | 約 24 分鐘 |
| 完整測試 | 約 5 | 約 12 分鐘 | 約 60 分鐘 |

次數以每次都一次通過計算，修正後重跑會增加。比對的 2 分鐘是上限（既有量測：`boom-half` 1 天約 18 秒），超過就減少城市數，不延長時間。只有主對話能跑這兩項，一次一個；各組只能編譯與跑自己的模組測試。

### 現有測試

- 規則測試由各組改寫成模組測試，用假輸入。
- 原本的整城測試在搬移期間全部保留，當作安全網。
- 收尾時列出已被模組測試取代的整城測試，使用者同意後才刪，完整測試才會變快。

## 分批

```
準備 ─▶ 基礎（一組）─▶ 第一批（4 組）─▶ 第二批（3 組）─▶ 第三批（2 組）─▶ 收尾
```

| 階段 | 內容 | 同時幾組 |
|---|---|---|
| 準備 | 定案兩份未 commit 的改動；建立基準 | 主對話 |
| 基礎 | 建 `Core`；`Building` 改成持有狀態物件；`SimWorld.City.cs` 依未來的擁有者切檔；換成 `TripRequest` 與 `TripResult` | 1 |
| 第一批 | `Traffic`；`Transit`；`Civic` 與 `Garbage`；`Finance` 與 `Utilities` | 4 |
| 第二批 | `Residents` 與 `Travel`、`Industry`、`Land` 與 `Homes` | 3 |
| 第三批 | `Shops`（要等購物行程從居民切開）；參數命名與串接測試整理 | 2 |
| 收尾 | 移除不再需要的轉接、更新 README 的專案結構 | 主對話 |

- 每組在自己的 worktree 與分支工作，只改自己的模組與切給它的檔案。
- `SimWorld.cs`、`Buildings.cs`、`SaveGame.cs`、`SimWorld.Actions.cs` 是共用檔：各組只能改自己欄位的那幾行，由主對話逐一合併，先併 `Traffic`。
- 核准本設計即同意：各組在自己的分支 commit，主對話把通過比對的分支合併到整合分支 `split-modules`。合併回 `main` 與推送要另外問。
- 任何一批合併完，遊戲都要能玩；要退回時，退回該批的合併即可。

### 準備階段要定案的兩份改動

兩份都 commit 到新分支 `split-modules`，不動 `main`；核准本設計即同意。

1. 主工作區未 commit 的調參改動（`Tuning`、`bench sweep`）。
2. 分支 `claude/leap-jam-cars` 的時空跳躍修正，目前還沒 commit。它與第 1 份都改了 `Traffic.Leap.cs`，已有可直接套用的修補檔。它會改變跳躍後的數值，所以必須在建立基準之前合併。

## 交給實作者決定

- 模組內部的類別與檔案切法。
- 接收函式的確切簽章，只要一個模組一個、時點不變。
- 基準用哪幾座城市，只要涵蓋公車、地鐵、商場、物流、固定號誌與上述情況，且總時間在上限內。
- `RidePlan` 的欄位。

## 盤點時發現、不在本次處理

- **讀檔後會重複入帳**：`PaidToday` 有存檔，`Restore` 沒有還原，讀檔當晚會把當天已入帳的錢再算一次。程式碼已確認，未實測。
- 快轉時關閉出入口，駛向它的估算車輛不會改道。
- 居民編號在當天重用時，應到人數可能多算 1，未實測。
- 找路的行車時間取決於「哪個 tick 第一次被問」，所以別的模組查詢會間接影響車流。搬移時照舊。
