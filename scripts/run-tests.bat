@echo off
REM Test runner for SacramentalRecords solution
REM Usage: test.bat [all|app|legacy|infra] [debug|release] [coverage]
REM Examples:
REM   test.bat                    - Run all tests with coverage
REM   test.bat app                - Run App tests
REM   test.bat legacy release     - Run Legacy tests in Release mode
REM   test.bat all debug nocov    - Run all tests without coverage

setlocal enabledelayedexpansion

set "PROJECT=all"
set "CONFIG=Debug"
set "COVERAGE=true"

if not "%1"=="" (
    for %%A in (all app legacy infra) do (
        if /i "%1"=="%%A" set "PROJECT=%1"
    )
)

if not "%2"=="" (
    for %%C in (debug release) do (
        if /i "%2"=="%%C" set "CONFIG=!%%C:~0,1!%%C:~1!"
    )
)

if /i "%3"=="nocov" set "COVERAGE=false"

echo.
echo ════════════════════════════════════════════════════════════════
echo   SacramentalRecords Test Runner
echo ════════════════════════════════════════════════════════════════
echo.
echo Configuration: !CONFIG!
echo Coverage: !COVERAGE!
echo Project: !PROJECT!
echo.

for /f "tokens=2-4 delims=/ " %%a in ('date /t') do (set mydate=%%c%%a%%b)
for /f "tokens=1-2 delims=/:" %%a in ('time /t') do (set mytime=%%a%%b)
set TIMESTAMP=!mydate!-!mytime!

set "REPORT_DIR=%CD%\test-results"
set "COVERAGE_DIR=!REPORT_DIR!\coverage"

if not exist "!REPORT_DIR!" mkdir "!REPORT_DIR!"
if not exist "!COVERAGE_DIR!" mkdir "!COVERAGE_DIR!"

set "LOG_FILE=!REPORT_DIR!\test-run-!TIMESTAMP!.log"

echo Running tests (output saved to !LOG_FILE!)
echo.

set "TEST_ARGS=--configuration=!CONFIG! --verbosity=normal"

if /i "!COVERAGE!"=="true" (
    set "TEST_ARGS=!TEST_ARGS! /p:CollectCoverage=true /p:CoverletOutputFormat=opencover /p:CoverletOutput=!COVERAGE_DIR!\\"
)

if /i "!PROJECT!"=="app" (
    echo Testing: SacramentalRecords.App.Tests
    dotnet test "src\SacramentalRecords.App.Tests\SacramentalRecords.App.Tests.csproj" !TEST_ARGS! >> "!LOG_FILE!" 2>&1
) else if /i "!PROJECT!"=="legacy" (
    echo Testing: LegacySacramentImport.Tests
    dotnet test "src\LegacySacramentImport.Tests\LegacySacramentImport.Tests.csproj" !TEST_ARGS! >> "!LOG_FILE!" 2>&1
) else if /i "!PROJECT!"=="infra" (
    echo Testing: SacramentalRecords.Infrastructure.Tests
    dotnet test "src\SacramentalRecords.Infrastructure.Tests\SacramentalRecords.Infrastructure.Tests.csproj" !TEST_ARGS! >> "!LOG_FILE!" 2>&1
) else (
    echo Testing: All Projects
    dotnet test . !TEST_ARGS! >> "!LOG_FILE!" 2>&1
)

set EXIT_CODE=%ERRORLEVEL%

echo.
echo ════════════════════════════════════════════════════════════════

if %EXIT_CODE% equ 0 (
    echo ✓ All tests PASSED
) else (
    echo ✗ Tests FAILED ^(Exit Code: %EXIT_CODE%^)
)

echo.
echo Results saved to: !REPORT_DIR!
if /i "!COVERAGE!"=="true" (
    echo Coverage: !COVERAGE_DIR!
)
echo ════════════════════════════════════════════════════════════════
echo.

exit /b %EXIT_CODE%
