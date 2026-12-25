@echo off
setlocal
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1" %*
if errorlevel 1 (
    echo.
    echo [HATA] Kurulum basarisiz oldu. Yukaridaki mesaji kontrol edin.
    pause
    exit /b 1
)
echo.
echo Kurulum tamamlandi.
pause
