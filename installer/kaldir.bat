@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1" %*
if errorlevel 1 (
    echo.
    echo [HATA] Kaldirma islemi basarisiz oldu. Yukaridaki mesaji kontrol edin.
    pause
    exit /b 1
)
echo.
echo Kaldirma tamamlandi.
pause
