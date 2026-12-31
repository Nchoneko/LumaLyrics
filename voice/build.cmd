@echo off
setlocal
if /i "%VSCMD_ARG_TGT_ARCH%"=="x64" goto compile
set "finder=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%finder%" exit /b 1
for /f "usebackq delims=" %%a in (`"%finder%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "vs=%%a"
if not defined vs exit /b 2
call "%vs%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 3
:compile
cl /nologo /std:c++17 /EHsc /O2 /MT /utf-8 /I"%~1" /Fo"%~2\worker.obj" /Fe"%~2\LumaVoice.exe" voice\worker.cpp ole32.lib
exit /b %errorlevel%
