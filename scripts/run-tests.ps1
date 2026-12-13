#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Comprehensive test runner for SacramentalRecords solution
.DESCRIPTION
    Runs unit tests with coverage reporting, supports filtering by project
.PARAMETER Project
    Filter tests to a specific project (e.g., 'App', 'Legacy', 'Infrastructure', 'All')
.PARAMETER Coverage
    Generate code coverage report (default: true)
.PARAMETER Configuration
    Build configuration: Debug or Release (default: Debug)
.PARAMETER Verbosity
    Test output verbosity: quiet, minimal, normal, detailed, diagnostic (default: normal)
.EXAMPLE
    .\run-tests.ps1
    .\run-tests.ps1 -Project App
    .\run-tests.ps1 -Project Legacy -Verbosity detailed
    .\run-tests.ps1 -Configuration Release
#>

param(
    [ValidateSet('All', 'App', 'Legacy', 'Infrastructure')]
    [string]$Project = 'All',
    
    [bool]$Coverage = $true,
    
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    
    [ValidateSet('quiet', 'minimal', 'normal', 'detailed', 'diagnostic')]
    [string]$Verbosity = 'normal'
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
$testArgs = @('--configuration=' + $Configuration, "--verbosity=$Verbosity")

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
    
    foreach ($projectPath in $projectsTested) {
        $fullPath = Join-Path $solutionRoot $projectPath
        Write-Host "Testing: $projectPath" -ForegroundColor Yellow
        Write-Host ""
        
        & dotnet test $fullPath @testArgs 2>&1 | Tee-Object -FilePath $logFile -Append
        
        if ($LASTEXITCODE -ne 0) {
            $allTestsPassed = $false
        }
        $testCount++
    }
    
    $exitCode = if ($allTestsPassed) { 0 } else { 1 }
    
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
    if ($Coverage) {
        Write-Host "  - Coverage: $coverageDir"
    }
    Write-Host "════════════════════════════════════════════════════════════════" -ForegroundColor Cyan
    
    exit $exitCode
}
catch {
    Write-Host "✗ ERROR: $_" -ForegroundColor Red
    exit 1
}
