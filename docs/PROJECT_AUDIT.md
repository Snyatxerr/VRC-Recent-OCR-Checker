# Public repository audit

Audit date: 2026-08-13

## Main implementation decision

The C# WinForms implementation under `src/VrcRecentOcrChecker/` is the
application source in this public repository. It contains screen capture,
image processing, Windows OCR
integration, structured OCR parsing, fallback parsing, name normalization,
one-to-one matching, settings, diagnostics, and a self-test entry point.

The original workspace also contained a large single-file PowerShell
implementation. It was an earlier implementation and is not included here.
The C# implementation still invokes `powershell.exe` at runtime for the
Windows OCR bridge, but the old PowerShell application itself is not required
as a source file.

## Files included

- `src/VrcRecentOcrChecker/*.cs`
- `src/VrcRecentOcrChecker/VrcRecentOcrChecker.csproj`
- Documentation and repository metadata in the repository root

## Files excluded from publication

- The old `Start-VrcRecentOcrChecker.ps1` application and its launcher
- `Start.bat`
- The sale-build and obfuscation scripts
- The license issuer and machine-local release obfuscator projects
- `bin/`, `obj/`, publish folders, runtime-expanded files, and PDB files
- Published EXE/DLL files and archive files
- `settings.json`, license files, and all `.tmp` data
- VRChat logs, OCR diagnostic logs, OCR captures, and screenshots
- The original nested Git metadata and its history
- The unrelated `vrc-qvpen-writer` project

The original workspace is left intact. This directory is a source-only copy;
the original local history is not carried into the public history.

## Privacy and secret review

The source tree was checked for the following classes of data:

- VRChat output logs and OCR diagnostic data
- real display names and VRChat user IDs
- Windows user names, absolute build paths, and machine-specific files
- API keys, tokens, cookies, credentials, and private keys
- license JSON files and device-bound license data
- screenshots and other image captures

The local workspace contained private-key material, settings containing
ignored-user data, generated logs, published binaries, and screenshots. None
of those files is copied into this repository. Synthetic sample names and
synthetic IDs used by the self-test are retained because they are test data,
not captured VRChat data.

The public repository also ignores local settings, logs, images, secrets,
build output, binaries, and archives.

## Dependency and redistribution review

The main project has no direct `PackageReference` or DLL reference. The clean
public clone resolved no package libraries and uses the installed .NET SDK and
Windows APIs. A generated restore-assets record for
`Microsoft.NET.ILLink.Tasks` was observed in the original workspace; it is
not committed or copied into the repository. See
[THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md) for sources and
redistribution notes.

No .NET runtime, Windows SDK file, Windows system DLL, OCR language pack,
NuGet cache, or published binary is included. The repository is source-only;
no GitHub Release binary is included.

## Project license decision

The repository uses the MIT license. The audit found no copied third-party
source in the selected C# implementation, and the project depends on
platform APIs rather than vendored libraries. The third-party runtime/API
notices are documented separately. If a future change copies source code or
ships a self-contained runtime, the dependency and notice review must be
updated before distributing it.

## Validation performed

- Release build of the selected C# project completed with zero warnings and
  zero errors.
- The C# self-test completed successfully, including Windows OCR availability,
  OCR text recognition, normalization, matching, and settings checks.
- The public working tree was searched for generated output, logs, secrets,
  absolute paths, and stale sale-build references.
