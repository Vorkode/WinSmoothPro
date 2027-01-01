# Third-party licenses

This file records the third-party packages used by WinSmoothPro. The application uses the .NET Community Toolkit's MVVM library. The test project uses xUnit.net v3, which is not part of the app.

| Package | Version | Used by | License | Source |
| --- | --- | --- | --- | --- |
| `CommunityToolkit.Mvvm` | `8.4.2` | `WinSmoothPro.csproj` | MIT | [NuGet package page](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2) |
| `xunit.v3` | `4.0.4` | `tests/WinSmoothPro.Tests.csproj` | Apache-2.0 | [NuGet package page](https://www.nuget.org/packages/xunit.v3/4.0.4) |

The xUnit.net package page identifies the package as Apache 2.0. Apache-2.0 is compatible with GPL-3.0-only for this project. The MIT license is also compatible with GPL-3.0-only. The CI license check requires every listed license to be in the approved compatibility list.

This report must be regenerated when a `PackageReference` changes. Do not add a package without adding its license and source to this table.

## .NET runtime

The Portable and Store editions carry the Microsoft .NET 10 runtime and WPF, so that nothing else has to be installed. The Lite edition uses the runtime already installed on the PC. Most of these files are under the [MIT license](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT), Copyright (c) .NET Foundation and Contributors. [Some Windows files](https://github.com/dotnet/core/blob/main/license-information-windows.md) have their own terms:

| Files | License |
| --- | --- |
| `coreclr.dll`, `Microsoft.DiaSymReader.Native.amd64.dll`, `PresentationNative_cor3.dll`, `vcruntime140_cor3.dll`, `wpfgfx_cor3.dll`, and the runtime inside the single-file Portable EXE | [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm) |
| `D3DCompiler_47_cor3.dll` | [Windows SDK License](https://learn.microsoft.com/legal/windows-sdk/license) |

## CommunityToolkit.Mvvm

Copyright © .NET Foundation and Contributors. All rights reserved.

MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED *AS IS*, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NON-INFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
