# Fix SRDB Tests Skill

A Copilot canvas extension for diagnosing and fixing failing SRDB (Sacramental Records Database) unit tests in the sacramental-records project.

## Overview

This skill provides an interactive interface to:

1. **Analyze failing tests** - Understand what test is failing and what the expected behavior is
2. **Plan fixes** - Review test data sources and understand the import logic
3. **Execute fixes** - Modify LegacySacramentImport code to make tests pass
4. **Validate results** - Ensure fixes work without causing data loss

## Usage

### Opening the Skill

```copilot
Open canvas fix-srdb-tests
```

Or use the canvas directly in Copilot by name: **Fix SRDB Tests**

### Analyzing a Test Failure

1. Enter the path to the test project's `.csproj` file:
   - `src/SacramentalRecords.App.Tests/SacramentalRecords.App.Tests.csproj`
   - `src/LegacySacramentImport.Tests/LegacySacramentImport.Tests.csproj`

2. Enter the name of the failing test method

3. Optionally paste the test output or error message

4. Click **Analyze Test Failure**

The skill will suggest findings and recommendations based on the test name and project structure.

### Running a Fix

1. Enter the `.csproj` path for the application being fixed (usually `LegacySacramentImport.csproj`)

2. Describe the fix you plan to implement

3. Click **Run Fix**

The skill will guide you through the fix workflow and remind you of important guidelines.

## Important Guidelines

### ✅ DO:
- Modify the **LegacySacramentImport** program source code
- Analyze test data in `sample-data/20261127/` directory
- Preserve data during import/merge operations
- Run tests to verify fixes work
- Validate that related test cases still pass

### ❌ DON'T:
- Modify `.srdb` database files directly
- Change the unit tests (they are correct as written)
- Create new tests or modify test logic
- Skip data validation during imports

## Key Resources

### Test Files
- `src/LegacySacramentImport.Tests/PdsImportTests.cs` - PDS CSV import tests
- `src/LegacySacramentImport.Tests/LegacySacramentImportTests.cs` - Legacy Excel import tests
- `src/LegacySacramentImport.Tests/FlocknoteExchangeTests.cs` - Flocknote import tests
- `src/SacramentalRecords.App.Tests/MergeSampleDataTests.cs` - Integration tests with sample database

### Source Data
- `sample-data/20261127/MemberRecords.srdb` - Test database snapshot
- `sample-data/20261127/PDS-export.csv` - PDS test data
- `sample-data/20261127/legacy-sacraments.xlsm` - Legacy Excel test data
- `sample-data/20261127/Weddings.csv` - Wedding records test data

### Import Code
- `src/LegacySacramentImport/PdsImport.cs` - PDS CSV parser and import logic
- `src/LegacySacramentImport/FlocknoteExchange.cs` - Flocknote import logic
- `src/LegacySacramentImport/Program.cs` - Command-line interface and orchestration
- `src/LegacySacramentImport/MaidenNames.cs` - Maiden name handling

### Domain Model
- `src/SacramentalRecords.Domain/Person.cs` - Person entity
- `src/SacramentalRecords.Domain/SacramentRecord.cs` - Sacrament data
- `src/SacramentalRecords.Domain/MergeService.cs` - Import merge logic

## Common Test Failures

### Baptismal Name Issues
**Symptom:** Test expects baptismal name in sacrament record
**Location:** `PdsImport.cs` - Person and sacrament field mapping
**Check:** Sample data in `PDS-export.csv` for baptismal name column

### Year-Only Date Issues
**Symptom:** Test expects sacraments with incomplete dates to be preserved
**Location:** `PdsImport.cs` - Date parsing and sacrament creation
**Previous Fix:** `MergeSparseEntries()` was disabled (see PdsImport.cs:177)

### Duplicate Record Handling
**Symptom:** Test expects proper merging of duplicate persons
**Location:** `MergeService.cs` - Person matching and merge logic
**Check:** Person matching criteria in domain logic

### Field Mapping Issues
**Symptom:** Test expects specific CSV column to be imported
**Location:** `PdsImport.cs` - Column name constants and field extraction
**Debug:** Check CSV headers match expected column names

## Running Tests

```powershell
# Run all tests
dotnet test

# Run specific test file
dotnet test --filter "FullyQualifiedName~PdsImportTests"

# Run with detailed output
dotnet test --verbosity detailed

# Using the project script
.\scripts\run-tests.ps1
```

## Fixing a Test

### General Workflow

1. **Understand the test**
   - Read the test method name and body
   - Review the sample data being used
   - Identify what assertion is failing

2. **Trace the import logic**
   - Start at `Program.cs` to understand orchestration
   - Follow the import flow for the relevant data source
   - Identify where the test expectation is not being met

3. **Implement the fix**
   - Modify the import logic to handle the test case
   - Ensure no data loss occurs
   - Consider edge cases and related functionality

4. **Test the fix**
   - Run the specific failing test
   - Run all related tests for the same import type
   - Run the full integration test suite
   - Check that sample data imports correctly

5. **Verify no regressions**
   - Run all tests in the solution
   - Review the import audit report
   - Validate data integrity in the sample database

## Example: Fixing a Baptismal Name Issue

The skill would guide you to:

1. **Analyze the test** that expects baptismal names to be preserved
2. **Check** `sample-data/20261127/PDS-export.csv` for the baptismal name column
3. **Review** `PdsImport.cs` to find where baptismal names are mapped
4. **Identify** if the column is being read but not assigned to the sacrament record
5. **Fix** the field mapping in `PdsImport.cs`
6. **Test** to verify the fix works without affecting other records

## Troubleshooting

### Canvas won't open
- Ensure you're in the sacramental-records workspace
- Run `extensions_reload` to refresh the extension
- Check that `.github/extensions/fix-srdb-tests/` exists with all files

### Action returns errors
- Verify the `.csproj` path is correct (use forward slashes `/`)
- Ensure the test name exactly matches the test method
- Check that test files exist in the specified project

### Help with specific tests
- Use `analyze_test` action to get findings and recommendations
- Review the test method source code directly in VS Code
- Check the sample data files to understand the test data

## Extension Architecture

### Files
- `extension.json` - Canvas metadata and action declarations
- `extension.mjs` - Extension entry point
- `fix-srdb-tests-app.mjs` - Application logic and HTTP server

### Canvas Actions
- `analyze_test` - Analyze a failing test and provide findings
- `run_fix` - Initiate a fix workflow with guidance

### Storage
- State is stored per-instance in memory during the session
- No persistent state between sessions (stateless design)
- Private data stored in `extension-data/fix-srdb-tests/` if needed in future

## Development

To modify or extend this skill:

1. Edit the files in `.github/extensions/fix-srdb-tests/`
2. Run `extensions_reload` to pick up changes
3. Test with `open_canvas` and `invoke_canvas_action`
4. When ready, commit changes to the repository

The skill uses the Copilot SDK and standard web technologies (Node.js HTTP server, HTML, CSS, JavaScript).
