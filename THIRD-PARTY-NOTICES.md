# Third-party notices

Unplug is licensed under the MIT License (see [LICENSE](LICENSE)). The release builds include the third-party
components listed below. Each is distributed under its own license.

| Component | Version | License |
| --- | --- | --- |
| .NET runtime, <https://github.com/dotnet/runtime> | 11 | MIT; its own notices are in [THIRD-PARTY-NOTICES.TXT](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) |
| Microsoft.WindowsAppSDK.WinUI, .Foundation, .InteractiveExperiences, .Base, <https://github.com/microsoft/windowsappsdk> | 2.7.2 | Microsoft Software License Terms for the Windows App SDK |
| Microsoft.Web.WebView2 (included by WinUI, not used by Unplug) | 1.0.3719.77 | BSD-style license, Copyright (C) Microsoft Corporation |
| Microsoft.Windows.SDK.NET.Ref (Microsoft.Windows.SDK.NET.dll, WinRT.Runtime.dll) | 10.0.26100.87 | Microsoft Windows SDK license terms, <https://aka.ms/WinSDKLicenseURL> |

The Microsoft software license terms ship as `license.txt` inside each of those NuGet packages.
Microsoft.Windows.SDK.BuildTools is used only to build the app and is not part of the release.

The Windows Installer package is built with the WiX Toolset 5.0.2 (<https://wixtoolset.org>, Microsoft Reciprocal
License, MS-RL). The setup dialogs and their images come from WixToolset.UI.wixext and are part of the `.msi` file.

## License texts

- MIT License: <https://licenses.nuget.org/MIT>
- Microsoft Reciprocal License: <https://licenses.nuget.org/MS-RL>
- Microsoft.Web.WebView2 license: <https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3719.77/License>
