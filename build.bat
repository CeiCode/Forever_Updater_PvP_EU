@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe
if not exist dist mkdir dist
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /out:dist\Forever_Buster_Updater.exe /r:"%FX%\System.Windows.Forms.dll" /r:"%FX%\System.Drawing.dll" /r:"%FX%\System.Web.Extensions.dll" /r:"%FX%\System.IO.Compression.FileSystem.dll" ForeverBusterUpdater.cs
if errorlevel 1 exit /b 1
if exist "%ISCC%" (
    "%ISCC%" Forever_Buster_Updater.iss
    if errorlevel 1 exit /b 1
    copy /y dist\Forever_Buster_Updater_Setup.exe Forever_Buster_Updater_Setup.exe >nul
)
echo Build complete.
