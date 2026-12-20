# MCleaner — Classic Pro Windows Cleaner

A fast, transparent, open-source CCleaner-style Windows system cleaner built on **WinUI 3 (.NET 10)** and the proven **FluentCleaner.Core** engine with **4,100+ open `Winapp2.ini` & `Winsys.ini` cleaning rules**.

## Highlights

- **Refined Classic CCleaner Layout**: Iconic vertical left navigation rail, live top hardware/OS specification bar (Windows version, CPU, RAM, and Administrator badge), inline global search (`Ctrl+F`), and docked **Analyze / Run Cleaner** command bar.
- **Full Transparency Before Cleaning**: Inspect every detected file, folder, and registry entry in the docked File Inspector before deleting anything, or right-click to add permanent exclusions.
- **All-in-One Utility Suite**: Includes **Cleaner**, **Tweaks**, **Apps Uninstaller**, **Browser Cookie Keeper**, **Custom Rules**, **Rule Lab**, and **Terminal**.
- **Zero Bloatware**: No ads, no telemetry, no upsell prompts, and no background nagware.
- **Automated Windows Builds**: Every push to `main` builds a portable `MCleaner-win-x64.zip` via GitHub Actions on `windows-latest`.

## Download & Run

1. Open the **Actions** tab in this repository and select the latest successful **Build MCleaner for Windows** workflow run.
2. Download the **MCleaner-win-x64** artifact ZIP.
3. Extract the ZIP and run `MCleaner.exe` (Windows 10 1809+ or Windows 11, 64-bit).

## Building Locally on Windows

```powershell
dotnet publish FluentCleaner/FluentCleaner.csproj -c Release -r win-x64 -p:Platform=x64 -p:PublishAot=false --self-contained true -o publish/MCleaner-win-x64
```

## License & Attribution

Released under the **MIT License**. Built upon the open-source [FluentCleaner](https://github.com/builtbybel/FluentCleaner) core engine and community [Winapp2.ini](https://github.com/moscadotto/winapp2) rules.
