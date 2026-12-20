# MCleaner — Classic Pro Windows Cleaner

**Made by MachXel Technologies**

MCleaner is a fast, transparent Windows system cleaner built on **WinUI 3 (.NET 10)** with a refined classic CCleaner-style interface and **4,100+ open `Winapp2.ini` & `Winsys.ini` cleaning rules**.

## Highlights

- **Refined Classic CCleaner Layout**: Left vertical navigation rail, live top hardware/OS bar (Windows version, CPU, RAM, Administrator badge), inline quick search (`Ctrl+F`), docked **Analyze / Run Cleaner** command bar, and global footer.
- **Full Transparency**: Preview every detected file, folder, and registry entry in the File Inspector before deleting anything, or right-click to add permanent exclusions.
- **Built-in Utilities**: Cleaner, Tweaks, Apps Uninstaller, Browser Cookie Keeper, Custom Rules, Rule Lab, Terminal, Settings, and dedicated About & Open-Source Licenses page.
- **Self-Contained Windows Package**: Bundles both the .NET 10 runtime and Windows App SDK runtime so `MCleaner.exe` runs out of the box on Windows 10 (1809+) and Windows 11 (64-bit).

## Download & Install

1. Open the **Actions** tab and select the latest successful **Build & Verify MCleaner for Windows** workflow run.
2. Download either:
   - **MCleaner-Setup-x64** (`MCleaner-Setup-1.0.0-x64.exe` — Windows installer)
   - **MCleaner-win-x64-portable** (`MCleaner-win-x64.zip` — extract and run `MCleaner.exe`)

### Note on Windows Defender SmartScreen

Because builds from GitHub Actions are not yet signed with a paid Authenticode code-signing certificate, Windows Defender SmartScreen may display *"Windows protected your PC / Unknown publisher"* on first launch. Click **More info → Run anyway** to run your own build. For public distribution without SmartScreen prompts, sign the release binary and installer with an EV / Azure Trusted Signing / SignPath.io certificate.

## Repository Structure

- `src/MCleaner/` — WinUI 3 desktop application (`MCleaner.csproj`)
- `src/MCleaner.Core/` — Core cleaning, rule-parsing, and Windows system cleaning engine (`MCleaner.Core.csproj`)
- `installer/MCleaner.iss` — Inno Setup Windows installer script
- `THIRD-PARTY-NOTICES.md` — Open-source attributions and verbatim MIT license text

## License & Open-Source Attribution

MCleaner is released under the **MIT License** (see `LICENSE` and `THIRD-PARTY-NOTICES.md`).

The underlying cleaning engine (`src/MCleaner.Core`) is derived from the MIT-licensed **[FluentCleaner](https://github.com/builtbybel/FluentCleaner)** project (`Copyright (c) 2026 A Belim app creation`) and uses community **[Winapp2.ini](https://github.com/MoscaDotTo/Winapp2)** cleaning rules. MachXel Technologies does not claim sole authorship of the cleaning engine.
