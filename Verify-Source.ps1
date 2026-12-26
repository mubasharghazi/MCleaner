# Run with PowerShell 7 on Windows and the .NET 10 SDK.
# Local validation only: does not tag, publish, install, or clean the PC.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not $IsWindows -or $PSVersionTable.PSVersion.Major -lt 7) { throw 'Use pwsh 7+ on Windows x64.' }
function Run-Checked([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE" }
}
Run-Checked 'dotnet' @('run','--project','tests/EngineChecks','-c','Release')
Run-Checked 'dotnet' @('publish','src/MCleaner/MCleaner.csproj','-c','Release','-r','win-x64','-p:Platform=x64','-p:PublishAot=false','--self-contained','true','-o','publish/MCleaner-win-x64')
$exe = Get-Item 'publish/MCleaner-win-x64/MCleaner.exe'
if ($exe.VersionInfo.FileVersion -ne "$(Get-Content version.txt).0") { throw 'Version mismatch' }
foreach ($file in 'THIRD-PARTY-NOTICES.md','LICENSE','Winapp2.ini','Views/AboutPage.xbf','MainWindow.xbf') {
    if (!(Test-Path (Join-Path $exe.DirectoryName $file))) { throw "Missing $file" }
}
Write-Host 'Engine tests and payload checks passed. No installer was run.'
