# Installe, lance, puis désinstalle réellement, sur une machine de test uniquement.
$ErrorActionPreference = 'Stop'
$setup = Get-ChildItem "$PSScriptRoot/../dist/*-Setup.exe" | Select-Object -First 1
$exe = "$env:LOCALAPPDATA\Programs\TUF Monitor\TUF-Monitor.exe"
$p = Start-Process $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
if ($p.ExitCode -ne 0 -or -not (Test-Path $exe)) { throw "Installation échouée ($($p.ExitCode))" }
$app = Start-Process $exe -PassThru
Start-Sleep 8
if ($app.HasExited) { throw "L'application installée ne démarre pas" }
$app.CloseMainWindow() | Out-Null
if (-not $app.WaitForExit(10000)) { $app.Kill(); throw "L'application installée ne se ferme pas" }
$un = Start-Process "$env:LOCALAPPDATA\Programs\TUF Monitor\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
Start-Sleep 3
if (Test-Path $exe) { throw "Désinstallation incomplète" }

# Archive portable : les données doivent rester à côté du programme.
$portable = Join-Path $env:RUNNER_TEMP 'portable'
Expand-Archive (Get-ChildItem "$PSScriptRoot/../dist/*-Portable.zip") $portable -Force
$app = Start-Process "$portable/TUF-Monitor/TUF-Monitor.exe" -PassThru
Start-Sleep 8
$app.CloseMainWindow() | Out-Null
if (-not $app.WaitForExit(10000)) { $app.Kill() }
if (-not (Test-Path "$portable/TUF-Monitor/data/logs/tuf-monitor.log")) { throw "Le mode portable n'écrit pas dans data" }
"MESURE  installation, lancement, désinstallation et mode portable vérifiés"
