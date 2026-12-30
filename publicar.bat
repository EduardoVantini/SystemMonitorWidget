@echo off
setlocal
set "DEST=%USERPROFILE%\Apps\SystemMonitorWidget"

rem O widget roda como administrador: sem elevacao nao da para encerra-lo.
net session >nul 2>&1
if errorlevel 1 (
    echo Solicitando permissao de administrador...
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)

cd /d "%~dp0"

echo [1/3] Encerrando o widget...
taskkill /IM SystemMonitorWidget.exe /F >nul 2>&1
timeout /t 2 /nobreak >nul

echo [2/3] Publicando em %DEST%...
dotnet publish SystemMonitorWidget.csproj -c Release -r win-x64 --self-contained false -o "%DEST%" -nologo
if errorlevel 1 (
    echo.
    echo ERRO na publicacao. O widget nao foi reiniciado.
    pause
    exit /b 1
)

echo [3/3] Iniciando pela tarefa agendada...
schtasks /Run /TN SystemMonitorWidget >nul
if errorlevel 1 (
    echo Tarefa agendada nao encontrada. Iniciando direto...
    start "" "%DEST%\SystemMonitorWidget.exe"
)

echo.
echo Pronto.
timeout /t 3 >nul
