# MCleaner

Made by MachXel Technologies · Windows x64 · WinUI 3

Use **Home → Scan PC** for a read-only preview. Review each rule and its warnings before confirming cleanup. The score estimates clutter, not security or hardware health. Large files are optional and use the Windows Recycle Bin. Rule cleanup can permanently delete files. Registry cleanup requires an export under `%LocalAppData%\MCleaner\Backups`; these files may contain sensitive information. Keep them private.

**Rules** controls the scan and scheduled selection. Configure exclusions and optional schedules in Settings. Tools includes startup management, file finders, disk usage and cleaning reports.

Build on Windows with .NET 10: `dotnet publish src/MCleaner/MCleaner.csproj -c Release -r win-x64 -p:Platform=x64 -p:PublishAot=false -o publish/MCleaner-win-x64`. Compile `installer/MCleaner.iss` with Inno Setup. The tag workflow produces MCleaner-Setup.exe, MCleaner-win-x64.zip and MCleaner-Source.zip. Unsigned downloads can trigger SmartScreen. Product metadata does not authenticate a publisher. Do not ignore operating system security warnings.

## License & Open-Source Attribution

MCleaner is released under the **MIT License** (see `LICENSE` and `THIRD-PARTY-NOTICES.md`).

The underlying cleaning engine (`src/MCleaner.Core`) is derived from the MIT-licensed **[FluentCleaner](https://github.com/builtbybel/FluentCleaner)** project (`Copyright (c) 2026 A Belim app creation`) and uses community **[Winapp2.ini](https://github.com/MoscaDotTo/Winapp2)** cleaning rules. MachXel Technologies does not claim sole authorship of the cleaning engine.

Winapp2.ini remains under CC BY-SA 4.0. See THIRD-PARTY-NOTICES.md.
