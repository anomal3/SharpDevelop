@echo off
rem ============================================================================
rem  SharpDevelop fork - build entry point.
rem  Finds the newest installed MSBuild automatically (VS Build Tools 2019/2022
rem  or "dotnet msbuild"), instead of the hard-coded MSBuild 12.0 of the
rem  original project. Targets .NET Framework 4.8.
rem ============================================================================
setlocal
set PROGFILES=%PROGRAMFILES%
if exist "%PROGRAMFILES(x86)%" set PROGFILES=%PROGRAMFILES(x86)%

if not exist "src\Libraries\AvalonEdit\ICSharpCode.AvalonEdit.sln" (
	git submodule update --init || exit /b 1
)

rem --- locate MSBuild.exe -----------------------------------------------------
set MSB=
set VSWHERE="%PROGFILES%\Microsoft Visual Studio\Installer\vswhere.exe"
if exist %VSWHERE% (
	for /f "usebackq delims=" %%i in (`%VSWHERE% -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSB=%%i
)
if not defined MSB (
	if exist "%PROGFILES%\MSBuild\Current\Bin\MSBuild.exe" set MSB=%PROGFILES%\MSBuild\Current\Bin\MSBuild.exe
)
if not defined MSB (
	for /d %%v in (15.0,14.0,12.0) do if exist "%PROGFILES%\MSBuild\%%v\Bin\MSBuild.exe" set MSB=%PROGFILES%\MSBuild\%%v\Bin\MSBuild.exe
)
if not defined MSB (
	echo MSBuild.exe not found - install Visual Studio Build Tools 2019 or newer.
	exit /b 1
)
echo Using MSBuild: %MSB%

rem The global property overrides the old v3.5/v4.0/v4.5/v4.5.1 targets that are still written
rem inside the submodule projects (AvalonEdit, NRefactory, WpfDesigner) and inside a few
rem legacy csproj files: those targeting packs are not installed on modern machines (MSB3644).
set TFPROPS=/p:TargetFrameworkVersion=v4.8 /p:TargetFrameworkProfile=

"%MSB%" /m /nologo SharpDevelop.sln /p:Configuration=Debug "/p:Platform=Any CPU" %TFPROPS% %*
if %errorlevel% neq 0 goto err

if /i "%~1"=="tests" (
	"%MSB%" /m /nologo SharpDevelop.Tests.sln /p:Configuration=Debug "/p:Platform=Any CPU" %TFPROPS%
	if %errorlevel% neq 0 goto err
)
exit /b 0

:err
echo Build FAILED (exit %errorlevel%)
exit /b 1
