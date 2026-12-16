#!/usr/bin/env pwsh

# Remove existing database if it exists
$dbPath = "D:\dev\sacramental-records\sample-data\20261215\test.sqlite"
if (Test-Path $dbPath) {
    Remove-Item $dbPath -Force
}

# Create a minimal test - run just the sacrament import on an already-prepped database
$sourceDir = "D:\dev\sacramental-records\sample-data\20261215"
$importerPath = "D:\dev\sacramental-records\src\LegacySacramentImport\bin\Debug\net8.0\LegacySacramentImport.dll"

# Copy the existing database to test with
$existingDb = "D:\dev\sacramental-records\sample-data\20261215\MemberRecords.sqlite"
if (Test-Path $existingDb) {
    Copy-Item $existingDb -Destination $dbPath -Force
    Write-Host "Copied existing database to $dbPath"
}

# Run just the sacrament import
$sacPath = Join-Path $sourceDir "Flocknote Sacrament.xlsx"
$reportPath = Join-Path $sourceDir "test-report.csv"

Write-Host "Running Flocknote Sacrament import with debug output..."
Write-Host "Command: dotnet $importerPath --input '$sacPath' --database '$dbPath' --report '$reportPath' --commit"
Write-Host ""

$output = & dotnet $importerPath --input "$sacPath" --database "$dbPath" --report "$reportPath" --commit 2>&1
$output | Out-Host

Write-Host ""
Write-Host "Exit code: $LASTEXITCODE"
