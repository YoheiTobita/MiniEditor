@echo off
setlocal

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "OUTDIR=%TEMP%\CSharpTest"
set "SRCDIR=%~dp0MiniEditor"
set "EXE=%OUTDIR%\MiniEditor.exe"
set "ICON=%OUTDIR%\MiniEditor.ico"
set "ICONTOOL=%OUTDIR%\MakeIcon.exe"

if not exist "%CSC%" (
    echo [ERROR] csc.exe not found: "%CSC%"
    exit /b 1
)
if not exist "%SRCDIR%\*.cs" (
    echo [ERROR] source not found: "%SRCDIR%\*.cs"
    exit /b 1
)

if not exist "%OUTDIR%" mkdir "%OUTDIR%"

rem ---- icon ----
rem Uses icon.png next to this batch file if present,
rem otherwise icon3.png in the Pictures folder.
set "ICONOPT="
echo [ICON] building MakeIcon.exe
"%CSC%" /nologo /codepage:65001 /r:System.Drawing.dll /out:"%ICONTOOL%" "%~dp0tools\MakeIcon.cs"
if errorlevel 1 goto noicon

if exist "%~dp0icon.png" (
    "%ICONTOOL%" "%ICON%" "%~dp0icon.png"
) else (
    "%ICONTOOL%" "%ICON%"
)
if errorlevel 1 goto noicon
set "ICONOPT=/win32icon:"%ICON%""
goto build

:noicon
echo [WARN] icon was not created. Building without icon.

:build
echo [BUILD] "%SRCDIR%\*.cs"
echo      -^> "%EXE%"
"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ %ICONOPT% /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"%EXE%" "%SRCDIR%\*.cs"
if errorlevel 1 (
    echo [ERROR] Compile failed.
    exit /b 1
)

echo [RUN] "%EXE%" %*
start "" "%EXE%" %*
endlocal
