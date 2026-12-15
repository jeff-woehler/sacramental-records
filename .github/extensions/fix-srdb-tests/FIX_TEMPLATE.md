# Fix Template for SRDB Tests

Use this template when documenting and implementing fixes for failing SRDB tests.

## Test Information

**Test Name:** [Insert test method name]  
**Test File:** [Insert file path]  
**Test Project:** [Insert .csproj path]  
**Status:** [ ] Failing  [ ] Fixed  [ ] Verified

## Problem Analysis

### What the Test Expects
[Describe what the test is verifying]

### What's Actually Happening
[Describe the current behavior that causes the failure]

### Root Cause
[Identify where in the import/merge code the problem occurs]

## Sample Data Investigation

**Source File:** [Check sample-data/20261127/ directory]
- [ ] CSV file format (PDS, Weddings, etc.)
- [ ] Excel file format (Legacy, Flocknote)
- [ ] Database snapshot (MemberRecords.srdb)

**Relevant Fields:**
- Field 1: [Value in test data]
- Field 2: [Value in test data]
- Field 3: [Value in test data]

**Observations:**
[Notes about the test data]

## Solution Plan

### Changes Required
1. File: `src/LegacySacramentImport/[FileName].cs`
   - Change: [Describe specific code change]
   - Reason: [Why this change is needed]

2. File: `src/[OtherFile].cs` (if applicable)
   - Change: [Describe specific code change]
   - Reason: [Why this change is needed]

### Validation Rules
- [ ] No data loss during import
- [ ] Related tests still pass
- [ ] Edge cases handled
- [ ] Comment added if logic is non-obvious

## Implementation

### Code Changes
```csharp
// Before:
// [Original code that's not working]

// After:
// [Fixed code]
```

### Testing Steps
```powershell
# Run the specific failing test
dotnet test --filter "FullyQualifiedName~[TestName]"

# Run all tests in the same test class
dotnet test --filter "FullyQualifiedName~[TestClassName]"

# Run all import tests
dotnet test src/LegacySacramentImport.Tests/

# Run full suite
dotnet test
```

### Test Results
- [ ] Failing test now passes
- [ ] Related tests still pass
- [ ] No new test failures introduced
- [ ] Integration tests pass

## Verification Checklist

Before considering the fix complete:

- [ ] Read the failing test method carefully
- [ ] Analyzed sample test data
- [ ] Identified root cause in import code
- [ ] Made minimal, focused changes
- [ ] No .srdb database files were modified
- [ ] No test files were modified
- [ ] Added code comments if needed
- [ ] Ran the specific failing test - PASSES
- [ ] Ran related tests - ALL PASS
- [ ] Ran full test suite - ALL PASS
- [ ] Reviewed for data loss risks
- [ ] Reviewed for edge cases
- [ ] Ready to commit

## Commit Message Template

```
Fix: [Brief description of what was fixed]

- Modify [FileName].cs to [specific change]
- Preserve [what data is preserved]
- Closes [test name or related issue]

The [import type] import was not handling [specific scenario].
This fix ensures [expected behavior] by [brief explanation].

Sample data verified in sample-data/20261127/[file].
Test now passes: [TestName]
```

## Common Patterns

### Pattern: Missing Field Mapping
**Problem:** Test expects a field that's not being imported  
**Solution:** Add field extraction in the import parser

```csharp
// Find the column index
if (fields.TryGetValue("ColumnName", out int columnIndex))
{
    var value = values[columnIndex]?.Trim();
    // Map the value to domain object
}
```

### Pattern: Date Parsing Issue
**Problem:** Test expects dates to be handled in a specific way  
**Solution:** Review date parsing logic in import code

```csharp
// Preserve year-only dates if needed
DateTime? parsedDate = DateTime.TryParse(dateString, out var date) ? date : null;
// Or: Partial date handling for year-only records
```

### Pattern: Duplicate Person Handling
**Problem:** Test expects duplicates to merge correctly  
**Solution:** Review person matching and merge logic

```csharp
// Ensure person matching uses correct criteria
var existingPerson = FindMatchingPerson(firstName, lastName);
if (existingPerson != null)
{
    // Merge records appropriately
}
```

### Pattern: Sacrament Record Validation
**Problem:** Test expects specific sacrament data to be preserved  
**Solution:** Ensure merge logic doesn't lose sacrament details

```csharp
// Don't overwrite existing sacrament data unnecessarily
if (existingSacrament != null)
{
    MergeSacramentDetails(existingSacrament, newSacrament);
}
else
{
    AddNewSacrament(person, sacrament);
}
```

## References

- **Test Framework:** xUnit with FluentAssertions
- **Sample Data Location:** `sample-data/20261127/`
- **Import Code Location:** `src/LegacySacramentImport/`
- **Domain Logic:** `src/SacramentalRecords.Domain/`
- **Run Tests:** `.\scripts\run-tests.ps1` or `dotnet test`

## Related Documentation

- Read: `.github/extensions/fix-srdb-tests/README.md` for full skill documentation
- Read: `.github/extensions/fix-srdb-tests/QUICK_REFERENCE.md` for quick help
- Check: `sample-data/notes.txt` for import procedure notes
