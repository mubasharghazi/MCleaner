# Third-Party Open-Source Notices

MCleaner is built by **MachXel Technologies** and incorporates open-source software components listed below. MachXel Technologies does not claim sole authorship of the underlying cleaning engine.

---

## 1. FluentCleaner (Cleaning Engine & Base Architecture)

- **Project:** FluentCleaner
- **Repository:** https://github.com/builtbybel/FluentCleaner
- **License:** MIT License
- **Usage:** The core cleaning engine (`src/MCleaner.Core`) and foundational Windows cleaning / plugin services are derived from FluentCleaner.

```text
MIT License

Copyright (c) 2026 A Belim app creation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

---

## 2. Winapp2.ini Community Cleaning Rules

- **Project:** Winapp2.ini
- **Repository:** https://github.com/MoscaDotTo/Winapp2
- **License:** [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/) — Winapp2 project contributors
- **Usage:** Bundled custom Winapp2.ini from FluentCleaner, redistributed under the same license. See the database header for attribution.

---

## 3. CommunityToolkit.Mvvm

- **Project:** .NET Community Toolkit (MVVM)
- **Repository:** https://github.com/CommunityToolkit/dotnet
- **License:** MIT License (Copyright (c) .NET Foundation and Contributors)

---

## 4. Microsoft Windows App SDK (WinUI 3)

- **Project:** Windows App SDK
- **Repository:** https://github.com/microsoft/WindowsAppSDK
- **License:** MIT License / Microsoft Software License Terms (Copyright (c) Microsoft Corporation)

## Optional external integrations (not distributed in this source bundle)

- Microsoft WinGet CLI — MIT, https://github.com/microsoft/winget-cli
- rclone — MIT, https://github.com/rclone/rclone
- TestDisk / PhotoRec including QPhotoRec — GPL-2.0, https://github.com/cgsecurity/testdisk

These are separate programs. No third-party executables from these projects are embedded. Windows Update, Task Scheduler, CIM and the Recycle Bin are operating-system facilities governed by the user's Windows terms.
