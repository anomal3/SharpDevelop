@echo off
rem ============================================================================
rem  SharpDevelop fork - build entry point.
rem  Finds the newest installed MSBuild automatically (vswhere from VS 2019/2022/2026
rem  Build Tools, then a few well-known static locations), instead of the hard-coded
rem  MSBuild 12.0 of the original project. Targets .NET Framework 4.8.
rem
rem  Usage:  build.cmd            - build SharpDevelop.sln (Debug)
rem          build.cmd tests      - also build SharpDevelop.Tests.sln
rem ============================================================================
setlocal
chcp 65001 >nul

set PROGFILES=%PROGRAMFILES%
set PF86=%PROGRAMFILES(x86)%
if defined PF86 if exist "%PF86%" set PROGFILES=%PF86%

if exist "src\Libraries\AvalonEdit\ICSharpCode.AvalonEdit.sln" goto have_submodules
git submodule update --init
if errorlevel 1 goto gitfail
:have_submodules

rem --- locate MSBuild.exe -----------------------------------------------------
rem vswhere output is written to a temp file and read back with 'set /p':
rem a 'for /f' loop would break on the spaces/(x86) inside the paths.
set MSB=
set VSWHERE=%PF86%\Microsoft Visual Studio\Installer\vswhere.exe
if not exist "%VSWHERE%" set VSWHERE=%PROGFILES%\Microsoft Visual Studio\Installer\vswhere.exe
set FOUND_FILE=%TEMP%\sharpdevelop_msbuild_path.txt
if exist "%VSWHERE%" (
	"%VSWHERE%" -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe>"%FOUND_FILE%" 2>nul
	set /p MSB=<"%FOUND_FILE%"
)
if defined MSB if exist "%MSB%" goto msbuild_found
set MSB=

for %%d in ("%PF86%" "%PROGFILES%" "%LOCALAPPDATA%\Microsoft\VisualStudio\Preview") do if exist "%%~d\MSBuild\Current\Bin\MSBuild.exe" set MSB=%%~d\MSBuild\Current\Bin\MSBuild.exe
if defined MSB goto msbuild_found
for %%v in (15.0 14.0 12.0) do if exist "%PF86%\MSBuild\%%v\Bin\MSBuild.exe" set MSB=%PF86%\MSBuild\%%v\Bin\MSBuild.exe
if defined MSB goto msbuild_found

echo MSBuild.exe not found - install Visual Studio Build Tools 2019 or newer.
exit /b 1

:msbuild_found
echo Using MSBuild: %MSB%

rem The global property overrides the old v3.5/v4.0/v4.5/v4.5.1 targets that are still written
rem inside the submodule projects (AvalonEdit, NRefactory, WpfDesigner) and inside a few
rem legacy csproj files: those targeting packs are not installed on modern machines (MSB3644).
set TFPROPS=/p:TargetFrameworkVersion=v4.8 /p:TargetFrameworkProfile=

rem 'shift' does not affect %* in cmd, so the optional first argument ('tests')
rem is skipped explicitly and only %2..%4 are forwarded to MSBuild.
set WANT_TESTS=
set EXTRA=
if /i "%~1"=="tests" (set WANT_TESTS=1) else (set EXTRA=%~1)
if not "%~2"=="" set EXTRA=%EXTRA% %~2
if not "%~3"=="" set EXTRA=%EXTRA% %~3
if not "%~4"=="" set EXTRA=%EXTRA% %~4

"%MSB%" /m /nologo SharpDevelop.sln /p:Configuration=Debug /p:Platform="Any CPU" %TFPROPS% %EXTRA%
if errorlevel 1 goto err

if defined WANT_TESTS (
	"%MSB%" /m /nologo SharpDevelop.Tests.sln /p:Configuration=Debug /p:Platform="Any CPU" %TFPROPS%
	if errorlevel 1 goto err
)
del "%FOUND_FILE%" >nul 2>nul
exit /b 0

:gitfail
echo git submodule update --init failed.
exit /b 1

:err
echo Build FAILED (exit %errorlevel%)
exit /b 1
