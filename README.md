# VRC Recent OCR Checker

A Windows desktop utility for reviewing users shown in VRChat's **Recent** list.

The application compares names read from the Recent screen with users found in the local VRChat log and highlights entries that could not be matched confidently.

## What it does

- Reads the users currently present in an instance from local VRChat logs
- Captures a selected Recent-list area and preprocesses it using the expected card layout and text colors
- Uses Windows OCR to recognize display names
- Normalizes and compares OCR results with log users, including conservative fuzzy matching
- Shows unmatched entries for manual review

All processing is local. The application does not call the VRChat API, automate VRChat input, or make moderation decisions.

## Requirements

- Windows 10 / 11
- .NET 9 SDK
- Windows PowerShell and Windows OCR support
- Local VRChat log files

## Usage

1. Start VRChat and enter the instance you want to check.
2. Start VRC Recent OCR Checker and reload the VRChat log to obtain the current instance users.
3. Open **Social > Recent** in VRChat.
4. Start OCR from the application. On the first run, select the area containing the Recent user cards.
5. Confirm the selected area; it can be reused for later scans.
6. Review the recognized names and entries that could not be matched confidently.
7. To scan more Recent entries, scroll the Recent list and run OCR again using the saved area.

## Build

```powershell
dotnet restore .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj
dotnet build .\src\VrcRecentOcrChecker\VrcRecentOcrChecker.csproj -c Release --no-restore
```

Run the built-in self-test:

```powershell
dotnet .\src\VrcRecentOcrChecker\bin\Release\net9.0-windows\VrcRecentOcrChecker.dll --self-test
```

## Notes

OCR accuracy depends on the UI layout, display settings, and available Windows OCR languages. Matching is intentionally conservative because the tool is intended as a review aid rather than an automatic decision system.

This is an unofficial community tool and is not affiliated with or endorsed by VRChat Inc.

## License

MIT License. See [`LICENSE`](LICENSE) and [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).
