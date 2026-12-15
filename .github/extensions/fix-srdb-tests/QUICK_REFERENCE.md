# Fix SRDB Tests Skill - Quick Reference

## What This Skill Does

The **Fix SRDB Tests** skill is a Copilot canvas extension that helps diagnose and fix failing unit tests in the sacramental-records project, particularly focusing on:

- PDS import tests
- Legacy Excel import tests  
- Flocknote import tests
- Database merge/integration tests

## How to Use It

### 1. Open the Skill
```
"Open canvas fix-srdb-tests"
```

### 2. Analyze a Failing Test
Provide:
- Path to test `.csproj` file (e.g., `src/SacramentalRecords.App.Tests/SacramentalRecords.App.Tests.csproj`)
- Name of the failing test method
- (Optional) Test output/error message

The skill will provide findings and recommendations.

### 3. Run a Fix
Provide:
- Path to the application `.csproj` file being fixed
- Summary of the fix you plan to implement

The skill will guide you through the fix workflow.

## Critical Rules

✅ **DO THIS:**
- Fix the LegacySacramentImport program source code
- Analyze sample test data in `sample-data/20261127/`
- Preserve all data during import/merge operations
- Run tests to verify fixes work

❌ **NEVER:**
- Modify the .srdb database files directly
- Change the unit tests
- Create new tests or modify test logic
- Cause data loss during import

## Example Workflow

```
1. Test fails: "EileenEastHasABaptismalNameListedInHerBaptismSacrament"

2. Open Fix SRDB Tests skill

3. Enter:
   - Project: src/SacramentalRecords.App.Tests/SacramentalRecords.App.Tests.csproj
   - Test: EileenEastHasABaptismalNameListedInHerBaptismSacrament
   - Click "Analyze Test Failure"

4. Skill recommends:
   - Review test method in MergeSampleDataTests.cs
   - Check sample data in sample-data/20261127/
   - Examine PdsImport.cs for field mapping

5. Find the issue: Baptismal name column not being mapped to sacrament record

6. Enter:
   - Project: src/LegacySacramentImport/LegacySacramentImport.csproj
   - Fix: "Add baptismal name field mapping in PdsImport.cs"
   - Click "Run Fix"

7. Implement the fix in PdsImport.cs

8. Run tests to verify: dotnet test

9. Done!
```

## Key File Locations

| Purpose | Location |
|---------|----------|
| Test Data | `sample-data/20261127/MemberRecords.srdb` |
| PDS Source Data | `sample-data/20261127/PDS-export.csv` |
| Excel Source Data | `sample-data/20261127/legacy-sacraments.xlsm` |
| PDS Import Code | `src/LegacySacramentImport/PdsImport.cs` |
| Test File | `src/SacramentalRecords.App.Tests/MergeSampleDataTests.cs` |
| Integration Tests | `src/LegacySacramentImport.Tests/*.cs` |

## Skill Architecture

Located in: `.github/extensions/fix-srdb-tests/`

Files:
- `extension.json` - Canvas declarations and metadata
- `extension.mjs` - Extension entry point
- `fix-srdb-tests-app.mjs` - Application server and logic
- `README.md` - Full documentation

The skill is a stateless HTTP-based canvas that provides an interactive UI and two actions:
- `analyze_test` - Analyze failing tests
- `run_fix` - Guide fix implementation

## Common Issues & Solutions

| Issue | Solution |
|-------|----------|
| Test expects field that isn't in import | Check `sample-data/20261127/` source file for the field, then add field extraction in import code |
| Sacrament data lost after import | Review merge logic, don't modify .srdb, trace import flow in PdsImport.cs |
| Person matching fails | Check person matching criteria in domain/merge logic |
| CSV parsing errors | Verify column names match expected format in PdsImport.cs |

## Running Tests

```powershell
# Run all tests
dotnet test

# Run specific test
dotnet test --filter "FullyQualifiedName~TestMethodName"

# Run test file
dotnet test src/SacramentalRecords.App.Tests/

# With details
dotnet test --verbosity detailed
```

## Next Steps

1. Run `extensions_reload` to pick up any changes
2. Use `open_canvas fix-srdb-tests` to open the skill
3. Start by analyzing the failing test
4. Review the recommendations
5. Implement the fix
6. Run tests to verify

Need help? Check the full README.md in the skill directory for more details.
