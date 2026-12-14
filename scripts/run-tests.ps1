#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Comprehensive test runner for SacramentalRecords solution
.DESCRIPTION
    Runs unit tests with coverage reporting, supports filtering by project
.PARAMETER Project
    Filter tests to a specific project (e.g., 'App', 'Legacy', 'LegacyIntegration', 'Infrastructure', 'All')
.PARAMETER Coverage
    Generate code coverage report (default: true)
.PARAMETER Configuration
    Build configuration: Debug or Release (default: Debug)
.PARAMETER Verbosity
    Test output verbosity: quiet, minimal, normal, detailed, diagnostic (default: normal)
.PARAMETER NoOpen
    Don't open the generated Markdown report in VS Code
.EXAMPLE
    .\run-tests.ps1
    .\run-tests.ps1 -Project App
    .\run-tests.ps1 -Project Legacy -Verbosity detailed
    .\run-tests.ps1 -Project LegacyIntegration
    .\run-tests.ps1 -Configuration Release
#>

param(
    [ValidateSet('All', 'App', 'Legacy', 'LegacyIntegration', 'Infrastructure')]
    [string]$Project = 'All',
    
    [bool]$Coverage = $true,
    
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    
    [ValidateSet('quiet', 'minimal', 'normal', 'detailed', 'diagnostic')]
    [string]$Verbosity = 'normal',

    [switch]$NoOpen
)

$ErrorActionPreference = 'Stop'
# Get the solution root (parent of scripts directory)
$solutionRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$reportDir = Join-Path $solutionRoot 'test-results'
$coverageDir = Join-Path $reportDir 'coverage'

# Ensure report directories exist
New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
New-Item -ItemType Directory -Force -Path $coverageDir | Out-Null

Write-Host "════════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host "  SacramentalRecords Test Runner" -ForegroundColor Cyan
Write-Host "════════════════════════════════════════════════════════════════" -ForegroundColor Cyan
Write-Host ""
Write-Host "Configuration: $Configuration"
Write-Host "Coverage: $Coverage"
Write-Host "Verbosity: $Verbosity"
Write-Host "Report Directory: $reportDir"
Write-Host ""

# Build test arguments
$testArgs = @("--configuration=$Configuration", "--verbosity=$Verbosity")

if ($Coverage) {
    $testArgs += @(
        '/p:CollectCoverage=true',
        "/p:CoverletOutputFormat=opencover",
        "/p:CoverletOutput=$coverageDir/"
    )
}

# Always add logging
$testArgs += @(
    '--logger:trx',
    "--results-directory=$reportDir"
)

# Determine which projects to test
$projectsTested = @()

switch ($Project) {
    'All' {
        Write-Host "Running all tests..." -ForegroundColor Green
        $projectsTested = @(
            'src\SacramentalRecords.App.Tests\SacramentalRecords.App.Tests.csproj',
            'src\LegacySacramentImport.Tests\LegacySacramentImport.Tests.csproj',
            'src\LegacySacramentImport.IntegrationTests\LegacySacramentImport.IntegrationTests.csproj',
            'src\SacramentalRecords.Infrastructure.Tests\SacramentalRecords.Infrastructure.Tests.csproj'
        )
    }
    'App' {
        Write-Host "Running SacramentalRecords.App tests..." -ForegroundColor Green
        $projectsTested = @('src\SacramentalRecords.App.Tests\SacramentalRecords.App.Tests.csproj')
    }
    'Legacy' {
        Write-Host "Running LegacySacramentImport tests..." -ForegroundColor Green
        $projectsTested = @('src\LegacySacramentImport.Tests\LegacySacramentImport.Tests.csproj')
    }
    'LegacyIntegration' {
        Write-Host "Running LegacySacramentImport.IntegrationTests..." -ForegroundColor Green
        $projectsTested = @('src\LegacySacramentImport.IntegrationTests\LegacySacramentImport.IntegrationTests.csproj')
    }
    'Infrastructure' {
        Write-Host "Running Infrastructure tests..." -ForegroundColor Green
        $projectsTested = @('src\SacramentalRecords.Infrastructure.Tests\SacramentalRecords.Infrastructure.Tests.csproj')
    }
}

Write-Host ""

# Run tests
$logFile = Join-Path $reportDir "test-run-$timestamp.log"

try {
    # Test each project
    $allTestsPassed = $true
    $testCount = 0
    
    $trxByProject = [ordered]@{}

    foreach ($projectPath in $projectsTested) {
        $fullPath = Join-Path $solutionRoot $projectPath
        Write-Host "Testing: $projectPath" -ForegroundColor Yellow
        Write-Host ""
        
        $trxBefore = @(Get-ChildItem $reportDir -Filter *.trx | ForEach-Object FullName)
        & dotnet test $fullPath @testArgs 2>&1 | Tee-Object -FilePath $logFile -Append
        
        if ($LASTEXITCODE -ne 0) {
            $allTestsPassed = $false
        }
        $trxByProject[[IO.Path]::GetFileNameWithoutExtension($projectPath)] =
            @(Get-ChildItem $reportDir -Filter *.trx | Where-Object { $trxBefore -notcontains $_.FullName })
        $testCount++
    }
    
    $exitCode = if ($allTestsPassed) { 0 } else { 1 }

    # Markdown summary: one row per test with its outcome
    $reportFile = Join-Path $reportDir "test-report-$timestamp.md"
    $icons = @{ Passed = '✅ Passed'; Failed = '❌ Failed'; NotExecuted = '⏭️ Skipped' }
    $md = [System.Collections.Generic.List[string]]::new()
    $md.Add("# Test Report - $timestamp")
    $md.Add('')
    $totals = @{ Passed = 0; Failed = 0; Other = 0 }
    $sections = [System.Collections.Generic.List[string]]::new()

    foreach ($name in $trxByProject.Keys) {
        $rows = foreach ($trx in $trxByProject[$name]) {
            $xml = [xml](Get-Content -LiteralPath $trx.FullName -Raw)
            $defs = @{}
            foreach ($u in $xml.TestRun.TestDefinitions.UnitTest) { $defs[$u.id] = $u.TestMethod }
            foreach ($r in $xml.TestRun.Results.UnitTestResult) {
                $method = $defs[$r.testId]
                $class = if ($method) { $method.className } else { '' }
                $display = $r.testName
                # Tests without a DisplayName are reported as Class.Method(args): prettify the method name
                if ($method -and $display.StartsWith("$class.$($method.name)")) {
                    $pretty = ($method.name -replace '_', ' ' -replace '([a-z0-9])([A-Z])', '$1 $2').ToLower()
                    $display = $pretty.Substring(0, 1).ToUpper() + $pretty.Substring(1) + $display.Substring("$class.$($method.name)".Length)
                }
                [pscustomobject]@{
                    Class    = ($class -split '\.')[-1]
                    Name     = $display
                    Outcome  = $r.outcome
                    Duration = [timespan]::Parse($r.duration).TotalMilliseconds
                    Error    = $r.Output.ErrorInfo.Message
                }
            }
        }
        $rows = @($rows | Sort-Object Class, Name)
        $sections.Add("## $name")
        foreach ($group in ($rows | Group-Object Class)) {
            $sections.Add('')
            $sections.Add("### $($group.Name)")
            $sections.Add('')
            $sections.Add('| Test | Result | Duration |')
            $sections.Add('|------|--------|---------:|')
            foreach ($row in $group.Group) {
                $label = if ($icons.ContainsKey($row.Outcome)) { $icons[$row.Outcome] } else { $row.Outcome }
                $testName = $row.Name -replace '\|', '\|'
                $sections.Add(('| {0} | {1} | {2:N1} ms |' -f $testName, $label, $row.Duration))
                switch ($row.Outcome) { 'Passed' { $totals.Passed++ } 'Failed' { $totals.Failed++ } default { $totals.Other++ } }
            }
        }
        $failures = @($rows | Where-Object Outcome -eq 'Failed')
        if ($failures.Count -gt 0) {
            $sections.Add('')
            $sections.Add('### Failures')
            foreach ($f in $failures) {
                $sections.Add('')
                $sections.Add("**$($f.Class): $($f.Name)**")
                $sections.Add('```')
                $sections.Add("$($f.Error)")
                $sections.Add('```')
            }
        }
        $sections.Add('')
    }

    $md.Add("**$($totals.Passed) passed, $($totals.Failed) failed, $($totals.Other) other**")
    $md.Add('')
    $md.AddRange($sections)
    Set-Content -LiteralPath $reportFile -Value $md -Encoding UTF8
    
    Write-Host ""
    Write-Host "════════════════════════════════════════════════════════════════" -ForegroundColor Cyan
    
    if ($exitCode -eq 0) {
        Write-Host "✓ All tests PASSED" -ForegroundColor Green
    }
    else {
        Write-Host "✗ Tests FAILED (Exit Code: $exitCode)" -ForegroundColor Red
    }
    
    Write-Host ""
    Write-Host "Results saved to: $reportDir" -ForegroundColor Yellow
    Write-Host "  - Log: $logFile"
    Write-Host "  - Report: $reportFile"
    if ($Coverage) {
        Write-Host "  - Coverage: $coverageDir"
    }
    Write-Host "════════════════════════════════════════════════════════════════" -ForegroundColor Cyan

    if (-not $NoOpen -and (Get-Command code -ErrorAction SilentlyContinue)) {
        & code --reuse-window $reportFile
    }
    
    exit $exitCode
}
catch {
    Write-Host "✗ ERROR: $_" -ForegroundColor Red
    exit 1
}
