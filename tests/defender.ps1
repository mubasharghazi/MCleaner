# Run only on the isolated Windows runner. Never alter protection settings or exclusions.
$ErrorActionPreference = 'Stop'
$health = Get-MpComputerStatus
if (!$health.AMServiceEnabled -or !$health.AntivirusEnabled -or !$health.AntivirusSignatureVersion) {
    throw 'Microsoft Defender is not active on this runner. No scan was performed.'
}
if ($health.AntivirusSignatureAge -gt 7) {
    Update-MpSignature
    $health = Get-MpComputerStatus
    if ($health.AntivirusSignatureAge -gt 7) { throw 'Defender signatures are stale.' }
}
Write-Host "Defender engine $($health.AMEngineVersion), definitions $($health.AntivirusSignatureVersion)"
$mp = Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$mp) { $mp = Get-Item "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" }
foreach ($name in 'publish/MCleaner-win-x64','dist') {
    $folder = (Resolve-Path $name).Path
    $details = & $mp.FullName -Scan -ScanType 3 -File $folder -DisableRemediation 2>&1
    $code = $LASTEXITCODE
    if ($code -ne 0 -or ($details -join "`n") -notmatch 'found no threats|no threats found') {
        throw "Defender did not confirm a clean scan of $name (exit $code)."
    }
    Write-Host "PASS: Microsoft Defender reported no threats in $name"
}
