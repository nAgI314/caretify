# Caretify

テキストカレット(文字入力の位置)に、好きなGIFを重ねて表示する常駐アプリです。Windows版とmacOS版があります。

## ダウンロード

[GitHub Releases](https://github.com/nAgI314/caretify/releases) から最新版の `Caretify.exe`（または README 等を同梱した zip）をダウンロードできます。

## 使い方(Windows)

1. `Caretify.exe` を起動すると、タスクトレイに常駐します(隠れている場合は「^」の中)。
2. 文字を入力する場所をクリックすると、GIFが表示されます。
3. トレイのアイコンをダブルクリックすると設定画面が開きます。
4. `Ctrl + Alt + G` で表示のON/OFFを切り替えます(設定画面で変更できます)。
5. 終了は、トレイのアイコンを右クリックして「終了」です。

設定できる項目(数値はスライダーの横の欄に直接入力もできます): GIF、倍率(行の高さ比)、横と縦の位置(行の高さに対する%)、不透明度、再生速度、ショートカットキー。

動きの演出(設定画面でそれぞれON/OFFできます):
- 同じ行でカレットが左へ動くと、GIFが左右反転します(GIFは右向きの絵を想定しています)。
- カレットが現れるとき・消えるときに、別のGIFを1回だけ再生できます(「選ぶ...」で好きなGIFを指定します)。

初回起動時に「WindowsによってPCが保護されました」と出た場合は、「詳細情報」から「実行」を選びます(このアプリはコード署名をしていないためです)。入手元を信頼できる場合だけ実行してください。

## macOS版

[GitHub Releases](https://github.com/nAgI314/caretify/releases) の `Caretify-vX.Y.Z-mac.zip` をダウンロードして展開し、`Caretify.app` を「アプリケーション」フォルダへ移します。macOS 12 以降、Apple Silicon / Intel の両方で動きます。

このアプリはApple Developer IDで署名していないため、初回は次の手順が必要です。入手元を信頼できる場合だけ実行してください。

1. `Caretify.app` を開くと「開けません」と表示されるので閉じます。
2. 「システム設定 → プライバシーとセキュリティ」を開き、下の方の「このまま開く」を押します。
   (ターミナルで `xattr -dr com.apple.quarantine /Applications/Caretify.app` を実行しても同じです。)
3. 初回起動時に「アクセシビリティ」の許可を求められます。「システム設定 → プライバシーとセキュリティ → アクセシビリティ」で Caretify をオンにしてください。カレット位置を読むために必要です。
4. メニューバーにアイコンが出ます。クリックすると「表示する」「設定...」「終了」が選べます。ショートカットは `Control + Option + G` です。

注意:
- アプリを更新すると署名が変わるため、アクセシビリティの許可をもう一度求められることがあります。その場合は一度オフにして、オンにし直してください。
- ターミナル、一部のElectron系アプリ、独自に画面を描くアプリなど、Accessibilityに対応していない入力欄では表示されないことがあります。
- 設定とGIFは `~/Library/Application Support/Caretify` にあります。削除するときは `Caretify.app` とこのフォルダを消します。

## できないこと

- 元の点滅カレットは消えません。
- ゲーム、独自に画面を描くアプリ、管理者権限で動くアプリなどでは表示されないことがあります。
- スタートメニューなど一部のシステム画面より手前には表示できないことがあります。
- 自動起動の設定はありません。必要なら `shell:startup` フォルダにショートカットを置いてください。

## プライバシー

カレットの位置と、入力欄が読み取り専用かどうかを調べるだけです。キー入力の監視、入力内容の保存、通信はしません。

## 削除

アプリを終了して `Caretify.exe` を削除します。設定とGIFは `%APPDATA%\Caretify` にあります。

## 開発

.NET 9 SDK が必要です。

```powershell
dotnet test tests/Caretify.Tests
./publish.ps1                      # dist/ に配布物を作る
dotnet run --project tools/CaretProbe   # どの方式でカレット位置が取れるかを調べる
```

macOS版は `mac/` にあるSwift製の別実装です(macOS上で `bash mac/build.sh` を実行すると `mac/dist/` に作られます)。Windows版と設定ファイルは共有しません。

リリースは `v0.1.0` のようなタグを push すると GitHub Actions が行います（テスト → ビルド → Release 作成）。

```powershell
git tag v0.1.0
git push origin v0.1.0
```

注意: .NET 9 はサポートが終了しています。配布する exe にはランタイムが同梱されるため、今後の修正は適用されません。.NET 10 へ移る場合は、各 `.csproj` の `TargetFramework` を `net10.0-windows` に変更します。
