$ErrorActionPreference = 'Stop'
$target = Join-Path $env:RUNNER_TEMP ('MCleaner Test ' + [guid]::NewGuid())
$flags = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-'
$setup = Start-Process -FilePath (Resolve-Path 'dist/MCleaner-Setup.exe').Path -ArgumentList "$flags /CURRENTUSER /DIR=`"$target`"" -Wait -PassThru
if ($setup.ExitCode -ne 0) { throw "Setup failed: $($setup.ExitCode)" }
$unins = Get-Item "$target/unins000.exe"
$published = (Resolve-Path 'publish/MCleaner-win-x64').Path
$files = @(Get-ChildItem -LiteralPath $published -File -Recurse)
foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($published, $file.FullName)
    $installed = Join-Path $target $relative
    if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) { throw "Install mismatch: $relative" }
}
Write-Host "PASS: silent install exit 0; $($files.Count) installed payload files verified"
$uninstall = Start-Process -FilePath $unins.FullName -ArgumentList $flags -PassThru -Wait
if ($uninstall.ExitCode -ne 0) { throw "Uninstall failed: $($uninstall.ExitCode)" }
for ($i=0; $i -lt 15 -and (Test-Path $target); $i++) { Start-Sleep 1 }
if (Test-Path $target) { throw 'Installation directory remains' }
Write-Host 'PASS: silent uninstall exit 0; installation directory removed'
