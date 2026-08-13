# 公開リポジトリ監査メモ

監査日: 2026-08-13

## 公開している実装

この公開リポジトリでは、`src/VrcRecentOcrChecker/` 以下の C# / WinForms 実装をアプリ本体として公開しています。

主な処理は以下です。

- 画面キャプチャ
- OCR 前の画像処理
- Windows OCR の呼び出し
- OCR 結果の解析
- 名前の正規化・照合
- 設定保存
- 診断ログ
- セルフテスト

元の作業環境には初期版の PowerShell 実装もありましたが、現在の公開版には含めていません。C# 実装では Windows OCR を呼び出すために実行時に `powershell.exe` を利用します。

## 公開対象

- `src/VrcRecentOcrChecker/*.cs`
- `src/VrcRecentOcrChecker/VrcRecentOcrChecker.csproj`
- README、ライセンス、その他の公開用ドキュメント

## 公開対象外

以下は公開リポジトリには含めていません。

- 旧 PowerShell 版アプリとランチャー
- 販売用ビルド・難読化関連スクリプト
- ライセンス発行関連ツール
- `bin/`、`obj/`、publish 出力、PDB 等の生成物
- 公開済み EXE / DLL / archive
- ローカル設定や一時ファイル
- VRChat ログ、OCR 診断ログ、キャプチャ画像、スクリーンショット
- 元の Git 履歴
- 本ツールと無関係な別プロジェクト

## プライバシー・機密情報の確認

公開前に、以下のような情報が含まれていないことを確認しています。

- 実際の VRChat ログや OCR 診断データ
- 実在ユーザーの表示名や User ID
- Windows ユーザー名や端末固有パス
- API キー、トークン、Cookie、認証情報、秘密鍵
- ライセンス情報や端末固有データ
- スクリーンショット等の画像

セルフテストに含まれる名前や ID は合成したテストデータです。

## 依存関係

メインプロジェクトには直接の `PackageReference` や外部 DLL 参照はなく、インストール済みの .NET SDK と Windows API を利用します。

.NET runtime、Windows SDK ファイル、Windows DLL、OCR 言語データ、NuGet cache、ビルド済みアプリはリポジトリに含めていません。

依存関係と再配布に関する詳細は [`THIRD_PARTY_NOTICES.md`](../THIRD_PARTY_NOTICES.md) を参照してください。

## ライセンス

本プロジェクトのソースコードは MIT License で公開しています。

現在の公開対象 C# コードには、第三者ソースコードをコピーして含めている箇所は確認されていません。将来、外部ソースコードの取り込みや self-contained runtime の同梱を行う場合は、配布前に依存関係とライセンスを再確認する必要があります。

## 確認内容

- Release ビルド: warning 0 / error 0
- C# セルフテスト成功
- Windows OCR の利用可否、OCR、名前正規化、照合、設定処理を確認
- 公開ツリー内に生成物、ログ、秘密情報、端末固有パスが残っていないことを確認
