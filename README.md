# MCleaner: open-source cleaner for Windows x64

MCleaner is a WinUI 3 desktop app for reviewing and cleaning application, browser, system and registry data on Windows, using Winapp2.ini rules. Made with Love · Windows x64 · WinUI 3. The cleaning engine is derived from [FluentCleaner](https://github.com/builtbybel/FluentCleaner).

**[Download the latest stable release](https://github.com/mubasharghazi/MCleaner/releases/latest)** · [Report an issue](https://github.com/mubasharghazi/MCleaner/issues) · [Build from source](#build-from-source)

> **Stable release or development snapshot?** For normal use, download the published stable release from the link above. The source tree you are reading may be a development snapshot with changes that are not in that release. `version.txt` alone does not show that a local build matches the published files. This README describes the source tree it comes with.

## Features

**New in v1.1.1:** Basic and Advanced Cleaning and expanded system tools. Use a Windows test machine or VM first. No optional executables or cloud accounts are bundled.

| Where | Feature | Behavior and setup |
|---|---|---|
| Home | Basic Cleaning | Preview .tmp files older than 7 days, optional Temp logs older than 14 days and optional crash reports older than 30 days. Only .tmp files start selected. No browser or registry rules. Review before removing. |
| Home | Advanced Cleaning | Scan selected rules and large files. Manually select results. Registry rules require an export, and permanent deletions bypass the Recycle Bin. |
| Tools | Performance Optimizer | Refresh installed power plans, select a plan, confirm, or restore the previous plan in the same session. Review startup programs. No promised speed or battery gains. |
| Tools | Cloud Drive Cleaner | Optional [rclone](https://github.com/rclone/rclone) for Google Drive. See below for scope and setup. |
| Tools → Updates | Driver Updater | Scan via Windows Update Agent. Open Optional updates and manually select drivers. Not every driver is offered by Windows. |
| Tools | Automatic History Cleaner | Preview or explicitly schedule permanent local history deletion for closed Chrome, Edge and Brave profiles. Use Disable before uninstalling or moving the portable app. |
| Tools → Updates | Software Updater | Review [Microsoft WinGet](https://github.com/microsoft/winget-cli) upgrades and confirm one exact package ID at a time. Requires App Installer. Shortened IDs are skipped. |
| Tools | File Recovery | Review and restore one Recycle Bin item. For deeper recovery, launch a separately installed [QPhotoRec](https://github.com/cgsecurity/testdisk). Never save recovered files to the same drive. Recovery is not guaranteed. |
| Tools | System Information Tool | Local OS, CPU, graphics, firmware, RAM, motherboard, storage and battery queries via Windows PowerShell CIM. Unsupported or restricted hardware may not report all details. |

### Optional tool setup and privacy

- **Drive:** install [rclone for Windows](https://rclone.org/downloads/) under `C:\Program Files\rclone`. Run `rclone config` yourself and create a Google Drive remote using [the official Drive instructions](https://rclone.org/drive/). Do not paste passwords or tokens into MCleaner. In Tools enter the executable path and the remote name, then choose a small folder first. Scanning contacts Google via rclone and lists up to 100 largest files within five levels (20,000 entries or 8 MiB output limit per command). Docs and shortcuts are skipped. Avoid changing remote configuration during a scan. Ambiguous paths are refused; the final operation is path-based and not atomic. Confirmed files go to cloud trash, which may still count toward quota. No trash emptying is performed.
- **History:** the separate daily task runs `/HISTORYONLY` for the signed-in user. Checkboxes alone do not change a saved schedule. Choose Schedule daily and confirm, or Disable to stop. Applies to stable Default and Profile N stores only; skips running browsers and active SQLite sidecars. The History database includes searches and download lists, not the downloaded files. Sync can restore records. Other cleanup rules are separate; review them before enabling general schedules.
- **Recovery:** download TestDisk/PhotoRec directly from [CGSecurity](https://www.cgsecurity.org/wiki/TestDisk_Download). Pick the trusted `qphotorec_win.exe` in Tools. MCleaner does not authenticate the selected executable. Use a separate drive for recovery output. The Recycle Bin list depends on readable metadata and shows at most 500 matches.
- **Updates:** Windows Update and WinGet contact their respective services. Follow any first-run license prompts in WinGet before scanning. Third-party app licenses and pricing still apply. Power plans change Windows settings beyond the current session.

### Existing features

- **Rules:** choose what manual scans and scheduled cleaning use.
- **Tools:** startup management, large and duplicate file finders, disk usage and cleaning reports.
- **Settings:** exclusions and optional scheduled cleaning.

## Download

The release workflow builds these x64 files:

| File | Use |
| --- | --- |
| `MCleaner-Setup.exe` | Windows installer |
| `MCleaner-win-x64.zip` | Portable build: extract everything, then run `MCleaner.exe` |
| `MCleaner-Source.zip` | Source code |
| `SHA256SUMS.txt` | SHA-256 checksums for the three files above |

The project targets Windows 10 version 1809 (build 17763) as its minimum.

### Verify checksums

Download `SHA256SUMS.txt` from the same release as your file. In PowerShell, from the download folder, run the following (replace the file name if needed):

```powershell
Get-FileHash .\MCleaner-Setup.exe -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

The hash must match the line for that file (letter case does not matter). If it differs, do not run the file. A matching checksum shows that the download matches the listed file; it does not authenticate the publisher or show that the software is safe.

Unsigned downloads can trigger Microsoft Defender SmartScreen. Product metadata does not authenticate a publisher. Do not ignore operating system security warnings.

## Safeguards

- Scanning does not delete anything. Cleaning from **Home** asks for confirmation.
- Before rule-based registry cleanup, affected keys are exported to `%LocalAppData%\MCleaner\Backups`. If an export fails, that rule is skipped.
- Large files and duplicates removed through MCleaner's finders go to the Windows Recycle Bin. Files that changed since the scan, protected or excluded files, and files with system, read-only or reparse-point attributes are refused, as are files outside local fixed drives.
- Exclusions let you keep chosen files, folders, registry paths or rules out of cleanup.
- In this source tree (the stable release may differ), rule cleanup also skips files whose size or last-write time changed after the scan. This check does not cover every cleanup type, and a change made just before deletion can be missed.

## Limitations and risks

- **Rule cleanup can permanently delete files.** Review each rule and its warnings, and back up anything important. There is no general undo.
- **Scheduled cleaning runs without a review or confirmation step.** Check your rule selection and exclusions before enabling it.
- Registry exports cover rule-based registry cleanup only and are not a system backup. They may contain sensitive information, so keep them private.
- Files that are in use or cannot be deleted may be skipped.
- The Home score estimates clutter. It does not measure security or hardware health, and MCleaner is not antivirus software.
- Releases and the build steps below cover x64.
- Optional AI features need your own API key and send requests to the provider you select (Groq, OpenAI or Anthropic).

## Build from source

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and access to NuGet to restore packages. Extract `MCleaner-Source.zip` (or GitHub's source archive), open PowerShell in the folder that contains `MCleaner.slnx`, and run:

```powershell
dotnet publish src/MCleaner/MCleaner.csproj -c Release -r win-x64 -p:Platform=x64 -p:PublishAot=false --self-contained true -o publish/MCleaner-win-x64
```

Run `publish\MCleaner-win-x64\MCleaner.exe`.

Optional engine checks:

```powershell
dotnet run --project tests/EngineChecks -c Release
```

If your copy includes `Verify-Source.ps1`, you can instead run it with PowerShell 7 to run the engine checks, publish and check the output files. It does not run the installer.

To build the installer, publish first, then compile `installer/MCleaner.iss` with [Inno Setup 6](https://jrsoftware.org/isinfo.php). The output is `dist\MCleaner-Setup.exe`.

A local build is not the published release, and its checksums are not expected to match `SHA256SUMS.txt`.

## License and open-source attribution

MCleaner is released under the **MIT License** (see [`LICENSE`](LICENSE) and [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)).

The underlying cleaning engine (`src/MCleaner.Core`) is derived from the MIT-licensed **[FluentCleaner](https://github.com/builtbybel/FluentCleaner)** project (`Copyright (c) 2026 A Belim app creation`) and uses community **[Winapp2.ini](https://github.com/MoscaDotTo/Winapp2)** cleaning rules. The MCleaner project does not claim sole authorship of the cleaning engine.

`Winapp2.ini` remains under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). See [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

## Local verification

On Windows x64 with PowerShell 7 and .NET 10, run `pwsh -File ./Verify-Source.ps1` from a freshly extracted folder. The script builds the app and checks temporary fixtures and packaged resources, not UI behavior or installation. Use a new version and tag for any future release; do not reuse v1.1.1.

MCleaner rechecks ordinary files by size and UTC modification time before deletion. This is not an atomic identity check: identical metadata or a last-moment change can escape detection. Review rules and back up important data. Scheduled logs omit candidate paths. The updated workflow stages releases as drafts until archive checks and checksum verification pass.

Development roles adapted from [Agency Agents](https://github.com/msitarzewski/agency-agents/tree/20fd2f1b9838dca07b0946d2665d101e43c1a465): Desktop App Engineer, UI Designer, Accessibility Auditor, DevOps Automator and SEO Specialist. These roles are not runtime dependencies.
