# opencity

繁體中文 | [English](README.en.md)

![捷運大城的黃昏](game/assets/start/transit.jpg)

opencity 是一款城市建造遊戲，可以在 macOS 和 Windows 10 上玩。你鋪路、劃分區，居民自己搬進來，找工作、上學、買東西，每天早上一起出門把路塞滿。

城裡的居民和車子都是一個一個模擬的。點一間公寓，看得到住戶去哪裡上班、怎麼去、要花多久。路口塞住的時候，排在那裡的每台車都真的要去某個地方。

## 塞車

這個遊戲大部分的時間都在跟塞車打交道。員工塞在路上到不了公司，那天的稅就收不到；貨車送不到貨，店家和工廠也會出問題。

你能用的工具有這些：

- 拓寬道路、改單行道、蓋圓環和四種交流道
- 在市區道路上方蓋高架
- 指定一條幹道，讓沿路綠燈時間變長，橫向的車要等久一點
- 開公車和捷運路線，畫公車專用道，尖峰時段加開公車
- 在外圍車站旁邊蓋停車場，讓人停好車再轉乘進城

修好一個路口，車常常會塞到下一個去。高架尤其明顯，上面開得很快，下來的地方就開始排隊。

![高速公路交流道](game/assets/start/roads.jpg)

## 錢從哪裡來

平常靠稅收、車票、停車費，還有運貨出城的收入。一般貸款是沒有的，只有蓋捷運可以發公債，分 30 天還。捷運動工前會先告訴你一天要多少人搭才能打平，算錯了，把路線拆掉也還是要還錢。

急著用錢可以辦演唱會。最大的一場要先付 $250,000，找 15,000 個人來，八成是外地人，進場一個收一個的錢。晚上十點散場，這些人會一起離開。第一次辦之前，建議先看看你的高速公路出口。

城市的錢連續五天是負的，就破產了。

## 市民會抗議

幸福度看通勤、健康、休閒和就業。掉到 60% 以下，隔天早上六點就有人上街，封住全城繳稅最多的那段路，沿路的房子在抗議結束前都不繳稅。要等幸福度回到 70% 才會散。三分之一以上的人停水或停電，也會引發抗議。

每個領域有一位小助手，會照城市目前的數字跟你說哪裡有問題。城市管得很糟的時候，他們講話不太客氣。

## 晚上

天黑後路燈、車燈和窗戶會亮，辦公樓從六點半開始一層一層熄燈，到半夜只剩路燈和警消醫療還亮著。鏡頭拉近可以聽到救護車和消防車的警笛。房子失火會從窗戶冒出火來，沒人去救會燒到隔壁。

## 示範城市

不想從空地開始的話，可以接手這三座：

![示範小城](game/assets/start/small.jpg)

- **示範小城**：進城的路只有一條，你接手後很快就會塞住。
- **示範大城：公路**：有市區高架、幹道綠燈、客運和接駁公車，沒有捷運。
- **示範大城：捷運**：靠捷運運人，公車和客運負責接駁。

這三座城的路線差很多，可以看看你比較喜歡哪一種。公路城市適合養工廠，也容易從外地補員工，但是要花很多錢和土地在高架與停車場上。捷運城市不太佔路面，搭車來的人也會讓車站附近長出高樓，前期要先撐過那筆工程費。

## 開始玩

網頁版：<https://city.twkevinzhang.com>

macOS（Apple 晶片）、Windows 10 與 Android 版在 [Releases](https://github.com/twkevinzhang/opencity/releases) 下載。macOS 第一次開啟會被擋下，到「系統設定 → 隱私權與安全性」按「強制打開」。

要自己建置的話，先準備 .NET SDK 與 Godot 4.8 .NET 版（含匯出範本），.NET SDK 用 asdf 安裝（`asdf install dotnet 10.0.405`）或放在 `~/.dotnet`，Godot 放在 `~/Applications/Godot_mono.app`，可在 `scripts/env.sh` 修改。然後在 macOS 上執行：

```bash
scripts/export.sh
```

- macOS：打開 `build/opencity.app`
- Windows 10：解壓縮 `build/opencity-windows.zip`，執行 `opencity.exe`

遊戲支援繁體中文與英文。畫面不順時，到設定調低畫質。

| 操作 | 做什麼 |
|---|---|
| 左鍵點擊／拖曳 | 使用手上的工具；沒拿工具時，點建築看它的狀況 |
| 右鍵拖曳、Q、E | 旋轉視角 |
| 中鍵拖曳、WASD、方向鍵 | 移動 |
| 滾輪、雙指縮放 | 拉近拉遠 |
| R | 旋轉坡道、交流道或複製的分區 |
| 右鍵、Esc | 取消，放下工具 |
| Cmd／Ctrl + Z | 返回上一步 |
| 空白鍵、1、2、3 | 暫停、調整速度 |
| F5、F9 | 存檔、讀取最新的存檔 |

## 開發

模擬核心是純 C#，不依賴 Godot，可以單獨測試。

```bash
. scripts/env.sh
$GODOT --path game                                # 開遊戲
dotnet test modules.tests/OpenCity.Traffic.Tests  # 測一個模組
dotnet test                                       # 全部測試，含整座城市
dotnet run -c Release --project tools/bench -- 5 40  # 不開畫面的平衡與效能檢查
scripts/export-web.sh                             # 匯出網頁版到 build/web，第一次會自動下載工具（約 2 GB，需要 Homebrew）
python3 scripts/serve-web.py                      # 在 http://localhost:8792 開網頁版
scripts/export-android.sh                         # 匯出 Android 版 build/opencity-dev.apk
```

推上 `v1.2.3` 這樣的 tag，GitHub 就會建置四個平台、發佈 Release，並更新網頁版與 itch.io（`.github/workflows/release.yml`）。

- `modules/`：各領域的規則，每個模組只依賴 `OpenCity.Core`
- `sim/`：把模組串成一座城市，並處理玩家指令與存檔
- `game/`：Godot 畫面、操作與介面
- `modules.tests/`、`sim.tests/`：模組與整座城市的測試

每條規則為什麼長成現在這樣，寫在[設計文件](docs/superpowers/specs/2026-12-15-opencity-design.md)裡。
