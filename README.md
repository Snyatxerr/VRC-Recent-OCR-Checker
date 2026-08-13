# VRC Recent OCR Checker

VRChat の **Recent（最近会ったユーザー）** を確認するための Windows デスクトップツールです。

Recent 画面から OCR で読み取った名前と、ローカルの VRChat ログから取得した現在のインスタンス内ユーザーを比較し、一致を確認できなかったユーザーを候補として表示します。

## 主な機能

- VRChat のローカルログから現在のインスタンス内ユーザーを取得
- Recent 画面の指定範囲をキャプチャ
- カード位置や文字色を利用して OCR 前に画像を補正
- Windows OCR で表示名を認識
- 表記揺れや OCR 誤認識を考慮して名前を照合
- 一致しなかったユーザーを確認用候補として表示

処理はすべてローカルで行います。VRChat API の呼び出し、VRChat の自動操作、ブロック等の自動実行は行いません。

## 必要環境

- Windows 10 / 11
- .NET 9 SDK
- Windows PowerShell
- Windows OCR
- VRChat のローカルログ

## 使い方

1. VRChat を起動し、確認したいインスタンスに入ります。
2. VRC Recent OCR Checker を起動し、ログを再読み込みして現在のインスタンス内ユーザーを取得します。
3. VRChat で **Social > Recent** を開きます。
4. アプリから OCR を開始します。初回は Recent のユーザーカードが表示されている範囲を選択します。
5. 選択範囲を確認します。この範囲は次回以降も再利用できます。
6. OCR で認識された名前と、一致を確認できなかった候補を確認します。
7. さらに Recent を読み取りたい場合は、VRChat 側でリストをスクロールして同じ範囲を再度 OCR します。

## ビルド

```powershell
dotnet restore .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj
dotnet build .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj -c Release --no-restore
```

内蔵セルフテスト:

```powershell
dotnet .\src\VrcRecentOcrChecker\bin\Release\net9.0-windows\VrcRecentOcrChecker.dll --self-test
```

## 注意事項

OCR 精度は VRChat の UI レイアウト、表示倍率、解像度、Windows OCR の言語環境などに影響されます。そのため名前の照合は意図的に慎重に行い、結果は自動判定ではなく確認用候補として扱います。

本ツールは非公式のコミュニティツールであり、VRChat Inc. とは関係ありません。

## ライセンス

MIT License。詳細は [`LICENSE`](LICENSE) と [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) を参照してください。
