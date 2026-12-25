@echo off
chcp 65001 >nul
cd /d "%~dp0.."

call "tools\build.bat"
if errorlevel 1 (
  echo [FAILED] Application build failed.
  exit /b 1
)

set "ISCC="
if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" goto find_in_path
goto found_iscc

:find_in_path
for /f "delims=" %%I in ('where iscc 2^>nul') do set "ISCC=%%I"
if not "%ISCC%"=="" goto found_iscc
echo [ERROR] Inno Setup 6 (ISCC.exe) not found.
echo Install it via: winget install --id JRSoftware.InnoSetup --exact
exit /b 1

:found_iscc
if not exist "dist" mkdir "dist"
echo Building installer via "%ISCC%"...
"%ISCC%" "tools\setup.iss"
if errorlevel 1 (
  echo [FAILED] Installer build failed.
  exit /b 1
)

echo [OK] Setup created at dist\ART_Spot_Setup.exe
exit /b 0
