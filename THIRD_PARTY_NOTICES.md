# Third-party notices

This repository is intentionally source-only. It does not include a .NET
runtime, Windows system DLLs, Windows SDK files, NuGet package contents, or
published application binaries.

## Microsoft .NET and Windows Forms

The application targets `net9.0-windows` and uses the .NET SDK, the .NET
Base Class Library, `System.Drawing`, and Windows Forms. These are referenced
through the installed SDK/framework; their source or runtime binaries are not
vendored in this repository.

- .NET runtime repository and license: <https://github.com/dotnet/runtime>
- Windows Forms repository and license: <https://github.com/dotnet/winforms>
- .NET license information, including the distinction between source,
  package distributions, and Windows product distributions:
  <https://github.com/dotnet/core/blob/main/license-information.md>

The upstream .NET projects identify their source under the MIT license. The
terms applicable to a separately redistributed Windows .NET runtime or a
self-contained publish are a distribution concern and are deliberately not
included in this source-only repository. Users who create a binary release
should review the current .NET asset licensing and third-party notices for
the exact SDK/runtime version they publish.

## Windows OCR / WinRT APIs

The application calls the Windows Runtime `Windows.Media.Ocr.OcrEngine` API
through a short PowerShell bridge generated at runtime. It does not copy the
Windows Runtime implementation or OCR language data into the repository.

- `OcrEngine` API reference: <https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr.ocrengine>
- `Windows.Media.Ocr` namespace reference: <https://learn.microsoft.com/en-us/uwp/api/windows.media.ocr>

The API is part of Windows and is used as an installed operating-system
facility. Windows licensing and redistribution terms are outside the scope
of this repository; no Windows component is redistributed here.

## Build-time SDK package observed in the original workspace

The clean public clone has no resolved package libraries in its restore assets
and the project has no direct `PackageReference`. The original workspace did
contain a generated restore-assets record for the following SDK build-time
package from an earlier build:

- `Microsoft.NET.ILLink.Tasks` 9.0.17 — MIT license as listed by NuGet:
  <https://www.nuget.org/packages/Microsoft.NET.ILLink.Tasks/9.0.17>

It was not a direct `PackageReference`, is not committed to this repository,
and is not required as a vendored dependency. The exact transitive SDK package
version may change with the installed .NET SDK.

## Components intentionally excluded

The original workspace contained a release-only `ReleaseObfuscator` project
which referenced `Mono.Cecil` from a machine-local NuGet cache. The obfuscator,
its cached DLL, the license issuer, and the sale-build script are not part of
this public repository. `Mono.Cecil` is commonly distributed under the MIT
license, but excluding the unrelated release tool avoids a machine-specific
reference and avoids implying that the public repository distributes a
binary-rewriting tool.

- Mono.Cecil package information: <https://www.nuget.org/packages/Mono.Cecil>

No other external NuGet package, vendored source library, or third-party
binary is included in this repository.
