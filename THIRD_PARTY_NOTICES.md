# 第三者ソフトウェアに関する注意事項

このリポジトリはソースコードのみを公開しています。.NET runtime、Windows のシステム DLL、Windows SDK ファイル、NuGet パッケージ本体、ビルド済みアプリケーションは含めていません。

## Microsoft .NET / Windows Forms

本アプリは `net9.0-windows` を対象とし、.NET SDK、.NET Base Class Library、`System.Drawing`、Windows Forms を利用しています。これらはインストール済みの SDK / framework を参照しており、ソースコードや runtime binary をこのリポジトリ内に同梱していません。

- .NET runtime とライセンス: <https://github.com/dotnet/runtime>
- Windows Forms とライセンス: <https://github.com/dotnet/winforms>
- .NET のライセンス情報: <https://github.com/dotnet/core/blob/main/license-information.md>

.NET の各 upstream project のソースコードは MIT License として公開されています。一方、Windows 向け .NET runtime の再配布や self-contained publish を行う場合の条件は、ソースコードのみを公開する本リポジトリとは別の配布上の問題です。

バイナリを配布する場合は、実際に使用する SDK / runtime version に対する最新のライセンス情報と third-party notices を確認してください。

## Windows OCR / WinRT API

本アプリは実行時に生成する短い PowerShell bridge を通して、Windows Runtime の `Windows.Media.Ocr.OcrEngine` API を利用します。

Windows Runtime の実装や OCR 言語データはリポジトリに含めていません。

- `OcrEngine` API: <https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr.ocrengine>
- `Windows.Media.Ocr` namespace: <https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr>

これらは Windows に標準で提供される機能として利用しており、Windows コンポーネント自体を再配布しているわけではありません。

## ビルド時に確認された SDK パッケージ

公開版プロジェクトには直接の `PackageReference` はありません。

元の作業環境では、以前のビルドで生成された restore assets 内に次の SDK build-time package が記録されていました。

- `Microsoft.NET.ILLink.Tasks` 9.0.17 — NuGet 上では MIT License
  <https://www.nuget.org/packages/Microsoft.NET.ILLink.Tasks/9.0.17>

これは直接参照しているパッケージではなく、リポジトリにも同梱していません。実際に使用されるバージョンはインストール済み .NET SDK によって変わる可能性があります。

## 公開対象外のコンポーネント

元の作業環境には、販売用ビルドでのみ利用していた `ReleaseObfuscator` プロジェクトがあり、ローカルの NuGet cache から `Mono.Cecil` を参照していました。

この難読化ツール、関連 DLL、ライセンス発行ツール、販売用ビルドスクリプトは本公開リポジトリには含めていません。

- Mono.Cecil: <https://www.nuget.org/packages/Mono.Cecil>

その他の外部 NuGet package、第三者ソースライブラリ、第三者バイナリも本リポジトリには同梱していません。
