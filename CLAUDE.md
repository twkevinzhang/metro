# opencity

捷運規劃 Web 遊戲（自己的版本，台北 POC）。專案目標、範圍與資料源見 [README.md](README.md)。

## 規則

- 參考 metromaster.huangyouci.com 的玩法與架構，不複製其程式碼、資料檔或視覺資產。
- 所有資料自行由公開來源預處理；資料源清單以 README 為準，新增或更換來源時同步更新 README。
- 頁面必須標註 © OpenStreetMap contributors（ODbL）。
- 純靜態部署到 Cloudflare Pages，不加後端。部署前先引入 `/make-deploy`。
- 重運算（乘客指派、模擬）放在 Web Worker，不阻塞主執行緒。
- 預處理後的資料單檔需小於 25MB（Pages 限制），過大要分檔或壓縮。
- 前端畫面不放說明文字，讓版面說話。
- 暫時計畫與筆記不放進 Repository。
