@echo off
cd /d "%~dp0"
echo Spoustim OrdoHuberti Control na http://localhost:60338 (heslo viz Properties\launchSettings.json)
start "" /min powershell -NoProfile -Command "for($i=0;$i -lt 60;$i++){try{Invoke-WebRequest http://localhost:60338/login -UseBasicParsing -TimeoutSec 2 | Out-Null; Start-Process 'http://localhost:60338/katalog'; break}catch{Start-Sleep 1}}"
dotnet run --launch-profile OrdoHuberti.Control
pause
