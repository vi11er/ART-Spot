@echo off
chcp 65001 >nul
cd /d "%~dp0.."

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] Compiler not found: %CSC%
  exit /b 1
)

set "DOTNET=dotnet"
where dotnet >nul 2>&1
if errorlevel 1 (
  if exist "C:\Program Files\dotnet\dotnet.exe" (
    set "DOTNET=C:\Program Files\dotnet\dotnet.exe"
  ) else (
    echo [ERROR] .NET 8 SDK not found. Install it via: winget install --id Microsoft.DotNet.SDK.8 --exact
    exit /b 1
  )
)

if not exist "bin" mkdir "bin"

del /q "bin\*.pdb" 2>nul

echo Publishing bin\DetectorQALab.exe (Native Avalonia GUI, .NET 8 win-x64)...
"%DOTNET%" publish "src\Gui\DetectorQALab.Gui.csproj" -c Release -r win-x64 --self-contained true -o "bin"
if errorlevel 1 (
  echo [FAILED] Publish failed for bin\DetectorQALab.exe.
  exit /b 1
)

if exist "bin\libvlc\win-x86" rmdir /s /q "bin\libvlc\win-x86"
if exist "src\Gui\bin" rmdir /s /q "src\Gui\bin"
if exist "src\Gui\obj" rmdir /s /q "src\Gui\obj"
del /q "bin\*.pdb" 2>nul

echo Building bin\DetectorQALab.Tui.exe (TUI + WEB Server, .NET 4.0)...
"%CSC%" /nologo /target:exe /define:CONSOLE_HOST /optimize+ /codepage:65001 /utf8output /win32icon:ui\app.ico /out:bin\DetectorQALab.Tui.exe ^
  /reference:System.dll ^
  /reference:System.Core.dll ^
  /reference:System.Web.Extensions.dll ^
  /reference:System.Drawing.dll ^
  /reference:System.Windows.Forms.dll ^
  /reference:System.IO.Compression.dll ^
  /reference:System.IO.Compression.FileSystem.dll ^
  src\Models.cs ^
  src\AppLogger.cs ^
  src\ConfigStore.cs ^
  src\MediaLibrary.cs ^
  src\RaysharpClient.cs ^
  src\CheckSuiteService.cs ^
  src\LocalServer.cs ^
  src\TuiShell.cs ^
  src\WebServerConsole.cs ^
  src\Program.cs

if errorlevel 1 (
  echo [FAILED] Build failed for bin\DetectorQALab.Tui.exe.
  exit /b 1
)

echo Creating Windows shortcuts...
del /q "ART Spot*.lnk" 2>nul
powershell -NoProfile -ExecutionPolicy Bypass -Command "$root=(Get-Location).Path; $ws=New-Object -ComObject WScript.Shell; $items=@(@{n='ART Spot.lnk';t='bin\DetectorQALab.exe';a='';i=(Join-Path $root 'ui\app.ico')+',0';d='ART Spot (GUI)'},@{n='ART Spot \u2014 TUI.lnk';t='bin\DetectorQALab.Tui.exe';a='--tui';i=$env:SystemRoot+'\System32\cmd.exe,0';d='ART Spot \u2014 TUI'},@{n='ART Spot \u2014 WEB.lnk';t='bin\DetectorQALab.exe';a='--web --lan';i=(Join-Path $root 'ui\app.ico')+',0';d='ART Spot \u2014 WEB-\u0441\u0435\u0440\u0432\u0435\u0440 (\u0432 \u0442\u0440\u0435\u0435)'}); foreach($x in $items){$s=$ws.CreateShortcut((Join-Path $root ([regex]::Unescape($x.n)))); $s.TargetPath=(Join-Path $root $x.t); $s.Arguments=$x.a; $s.WorkingDirectory=$root; $s.IconLocation=$x.i; $s.Description=[regex]::Unescape($x.d); $s.Save()}"
if errorlevel 1 (
  echo [WARN] Could not create .lnk shortcuts, executables are ready in bin\.
)

if /I "%~1"=="--no-hide" (
  attrib -h "bin" >nul 2>&1
  attrib -h "media" >nul 2>&1
  attrib -h "src" >nul 2>&1
  attrib -h "ui" >nul 2>&1
  attrib -h "tools" >nul 2>&1
  attrib -h ".gitignore" >nul 2>&1
) else (
  attrib +h "bin" >nul 2>&1
  attrib +h "media" >nul 2>&1
  attrib +h "src" >nul 2>&1
  attrib +h "ui" >nul 2>&1
  attrib +h "tools" >nul 2>&1
  attrib +h ".gitignore" >nul 2>&1
)

echo [OK] bin\DetectorQALab.exe (Avalonia) and bin\DetectorQALab.Tui.exe compiled successfully.
exit /b 0
