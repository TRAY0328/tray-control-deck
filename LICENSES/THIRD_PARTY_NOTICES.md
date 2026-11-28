# TRAY Control Deck — Third-Party Notices

TRAY Control Deck 1.2.0 includes or uses the open-source components below. Each component keeps its own licence.

- **TRAY Control Deck itself**: MIT License, Copyright (c) 2026 TRAY ([LICENSE](../LICENSE)).
- The components below are used under the copyright notices and conditions their licences require.

## Windows (included in the installer)

| Component | Version | Licence | Purpose |
|---|---|---|---|
| .NET Runtime / ASP.NET Core / Windows Desktop (WPF, WinForms) | 10.0.15 | MIT | Runtime (self-contained), Kestrel HTTPS/WSS server, UI |
| Microsoft.Web.WebView2 SDK (WebView2Loader 포함) | 1.0.4191.47 | BSD-3-Clause 형식 (아래 전문) | Hosts the HTML Studio. The WebView2 runtime itself is the one shipped with Windows 11 / most Windows 10 installs and is not redistributed here |
| Microsoft.Data.Sqlite / SQLitePCLRaw / SQLite | 10.0.15 / 3.0.x / 3.x | MIT / Apache-2.0 / Public Domain | Local database |
| NAudio.Core / NAudio.Wasapi | 2.2.1 | MIT | Core Audio volume/sessions, WASAPI loopback visualiser |
| LibreHardwareMonitorLib (+ HidSharp, DiskInfoToolkit, RAMSPDToolkit) | 0.9.6 | MPL-2.0 (HidSharp: Apache-2.0) | CPU/board/fan/storage sensors (source: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) |
| System.Management / PerformanceCounter / ProtectedData | 10.0.15 | MIT | WMI, performance counters, DPAPI |
| QRCoder | 1.6.0 | MIT | Pairing QR code generation |
| Intel PresentMon | 2.4.1 | MIT (Copyright (C) 2017-2024 Intel Corporation) | 게임 프레임 측정 (선택 구성요소, tools\PresentMon.exe) |

MPL-2.0 component (LibreHardwareMonitorLib) is used unmodified as a binary; its source is available from the repository above.
NVIDIA NVML (nvml.dll) is not bundled — the file shipped with the installed NVIDIA driver is called at runtime.

## Android APK (TRAY_Control_Deck.apk)

| Component | Licence |
|---|---|
| Kotlin stdlib, kotlinx.coroutines, kotlinx.serialization | Apache-2.0 |
| AndroidX (Core, Activity, Lifecycle, Compose UI/Foundation, CameraX, WebKit/WebView) | Apache-2.0 |
| OkHttp / Okio | Apache-2.0 |
| ZXing core | Apache-2.0 |

## MIT License (shared text for PresentMon, NAudio, QRCoder, .NET and other MIT components)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

Apache-2.0 text: https://www.apache.org/licenses/LICENSE-2.0 · MPL-2.0 text: https://www.mozilla.org/MPL/2.0/


## Microsoft WebView2 SDK License

```
Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors 
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```
