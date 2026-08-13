# VRC Recent OCR Checker

VRC Recent OCR Checker is an unofficial Windows utility that helps review users shown in VRChat's Recent list. It compares the Recent list with users found in the local VRChat log and shows entries that may need further review.

The application does not control VRChat or make block, report, or identity decisions.

## Features

- Read users in the current VRChat instance from local VRChat logs
- Read the visible Recent list from a selected screen area
- Show recognized Recent entries, matched users, and entries that need review
- Save and reuse the selected OCR area
- Read additional Recent pages using the same saved area
- Hide matched entries while reviewing results
- Optionally use a custom VRChat log directory
- Run a local self-test without real VRChat logs

## Requirements

- Windows 10 or Windows 11
- .NET 9 SDK to build the project
- Windows PowerShell and Windows OCR support
- VRChat with local log files available

An OCR language pack/profile for the languages shown in the Recent list may be required for reliable recognition.

## Installation / Download

This repository contains source code only; it does not include a prebuilt executable or a bundled .NET runtime.

Build the application by following [Build from Source](#build-from-source). The executable and supporting files are created in the build output directory.

## Usage

1. Start VRChat and enter the instance you want to check.
2. Start the application.
3. Click `ログを再読み込み` and confirm that the current instance users are shown.
4. In VRChat, open Social > Recent.
5. Click `最近会ったユーザーをOCR`.
6. On the first run, or when the saved area is unavailable, drag over the Recent user list when prompted.
7. Review the OCR range confirmation and click `この範囲を使う` to save and use it. Click `選び直す` if the selection is incorrect.
8. Leave `前回のOCR範囲を使う` enabled to reuse the saved area on later runs.
9. To read another page, scroll the Recent list in VRChat and confirm the next-page prompt.
10. Review the current users, recognized Recent entries, and review candidates in the application.

The `OCR後のゆるい照合` and `一致済みを隠す` checkboxes change how results are displayed. `OCR結果をクリア` clears the current OCR results, while `OCR範囲を選び直す` lets you select a different area.

To use a non-default VRChat log directory, pass it when starting the application:

```powershell
dotnet .\src\VrcRecentOcrChecker\bin\Release\net9.0-windows\VrcRecentOcrChecker.dll `
  --vrchat-log-directory "C:\path\to\VRChat\logs"
```

## Build from Source

From a clean clone on Windows:

```powershell
git clone https://github.com/Snyatxerr/VRC-Recent-OCR-Checker.git
Set-Location .\VRC-Recent-OCR-Checker

dotnet restore .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj
dotnet build .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj -c Release --no-restore
```

Run the local self-test:

```powershell
dotnet .\src\VrcRecentOcrChecker\bin\Release\net9.0-windows\VrcRecentOcrChecker.dll --self-test
```

Start the application from the build output directory:

```powershell
dotnet .\src\VrcRecentOcrChecker\bin\Release\net9.0-windows\VrcRecentOcrChecker.dll
```

The self-test uses synthetic data and does not require real VRChat logs. Local settings and diagnostic files are created in ignored paths; do not commit or share them.

## Limitations

- Windows only
- OCR may misread names, so the displayed candidates require human review
- Recognition can be affected by the VRChat UI layout, display scaling, window position, and screen resolution
- Changes to the VRChat Recent screen or log format may require an update
- Results depend on Windows OCR language support and the availability of local VRChat logs

## Privacy

Processing is local. The application reads local VRChat logs, captures the selected screen area, and uses the Windows OCR API on the same PC. The project does not include a network client or telemetry feature.

Local settings and diagnostics may contain recognized names or other session data. They are written to ignored local paths and should be treated as private.

## Disclaimer

This project is an unofficial community tool and is not affiliated with or endorsed by VRChat Inc.

## License

The source code is released under the [MIT License](LICENSE). Platform and build dependency information is available in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
