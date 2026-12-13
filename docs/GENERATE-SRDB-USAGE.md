# Sacramental Records Database Generation Script Usage Guide

## Overview

The `generate-srdb.ps1` PowerShell script orchestrates a complete, single-pass import of sacramental records from all five data sources into a SQLite database, then compresses it into a distributable `.srdb` file. The script runs all imports in the proper sequence, accumulating data across each step.

## Quick Start

### One-Command Generation (Recommended)

```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127" -CommitChanges
```

This performs the actual import and writes all changes to the database, then creates a compressed `.srdb` file.

### Preview First (Dry-Run Mode - Recommended)

```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127"
```

This performs a dry-run (no database changes) and generates an audit report showing what would be imported.

## Workflow

1. **Preview First** (always recommended):
   ```powershell
   .\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127"
   ```
   Reviews what would be imported without making changes.

2. **Review Audit Report**:
   - Opens: `sample-data\20261127\import-audit.csv`
   - Check for warnings and errors in the preview

3. **Execute Import** (when ready):
   ```powershell
   .\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127" -CommitChanges
   ```

## Import Sequence

The script runs five import steps in this order:

| Step | Source File | Records | Purpose | Required |
|------|-------------|---------|---------|----------|
| 1 | legacy-sacraments.xlsm | 20,376 | Main registry data; creates registry people and their sacraments | YES |
| 2 | PDS-export.csv | 4,511 people | Enriches existing people with PDS member data | NO* |
| 3 | Weddings.csv | 6,958 | Additional marriage sacrament records | NO* |
| 4 | Flocknote Member.xlsx | 5,762 people | Links Flocknote IDs to registry people for future sync | NO* |
| 5 | Flocknote Sacrament.xlsx | 9,086 | Merges Flocknote sacrament details into matched registry people | NO* |

*Optional imports are skipped gracefully if the files are missing.

## Parameters

### `-SourceDirectory`
**Type:** String  
**Default:** Current directory  
**Example:** `"sample-data\20261127"`

The directory containing all import source files. The database, .srdb file, and audit report will be written to this same directory.

### `-DatabaseName`
**Type:** String  
**Default:** `MemberRecords.sqlite`  
**Example:** `"registry-import-20261127.sqlite"`

The name for the output SQLite database file. It will be created in the SourceDirectory and used to generate the final .srdb file.

### `-LookupFile`
**Type:** String  
**Default:** None (optional)  
**Example:** `"sample-data\20261127\Lookup.xlsx"`

Path to Lookup.xlsx for parish spelling canonicalization. Only used by legacy sacraments import if provided.

### `-CommitChanges`
**Type:** Switch (flag)  
**Default:** Dry-run mode (no flag)

When specified, commits all changes to the database. Without this flag, the script performs a dry-run showing what would be imported without making any database changes.

### `-KeepIntermediateFiles`
**Type:** Switch (flag)  
**Default:** Remove intermediate files

By default, after creating the final .srdb file, the intermediate .sqlite and .bak files are automatically removed. Use this flag to retain them for debugging or inspection.

## Examples

### Example 1: Dry-Run with Default Settings
```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127"
```

Output: Dry-run audit report without database changes.

### Example 2: Full Import with Lookup File
```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127" `
                            -LookupFile "sample-data\20261127\Lookup.xlsx" `
                            -CommitChanges
```

Output: Creates .srdb file with parish spellings canonicalized using Lookup.xlsx, removes intermediate files.

### Example 3: Keep Intermediate Files for Debugging
```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127" `
                            -CommitChanges `
                            -KeepIntermediateFiles
```

Output: Creates .srdb file and retains .sqlite and .bak files for inspection.

### Example 4: Custom Database Name
```powershell
.\scripts\generate-srdb.ps1 -SourceDirectory "D:\production-import\20261128" `
                           -DatabaseName "prod-registry.sqlite" `
                           -CommitChanges
```

Output: Creates D:\production-import\20261128\prod-registry.srdb with all imported data.

## Output Files

After running the script with `-CommitChanges`, the following files will be created in the SourceDirectory:

### Database (Final Distributable Format)
**File:** `MemberRecords.srdb` (or custom name with .srdb extension)  
**Size:** Typically 5-7 MB with full import (compressed)  
**Format:** ZIP archive containing the SQLite database  
**Contents:** Complete registry with all people, sacraments, and links

### Intermediate Files (removed by default)
**Files:** `MemberRecords.sqlite` and `MemberRecords.sqlite.bak`  
**When removed:** After successful .srdb creation (unless `-KeepIntermediateFiles` is specified)  
**When kept:** When debugging or inspecting with `-KeepIntermediateFiles` flag

### Audit Report
**File:** `import-audit.csv`  
**Size:** Typically 50,000+ lines with full import  
**Format:** CSV with columns:
- `Source` - Import source (legacy-sacraments, PDS-export, etc.)
- `Sheet` - Source sheet/section name
- `Row` - Row number in source file
- `Type` - Data type (baptism, confirmation, marriage, etc.)
- `Severity` - Level (info, warning, error)
- `Action` - What was done (create-person, insert-sacrament, skip, etc.)
- `PersonId` - Registry person ID if applicable
- `Field` - Specific field being reported on
- `Message` - Detailed message

## Expected Results

```
[1/5] Legacy Sacraments: 20,376 entries written ✓
[2/5] PDS Export: 9,386 entries added ✓
[3/5] Weddings: 6,953 entries written (some validation errors rolled back)
[4/5] Flocknote Member: 4,347 people linked ✓
[5/5] Flocknote Sacrament: 7,576 sacraments merged ✓

Result: Database with ~40,000 people, ~45,000 sacrament records
Final: MemberRecords.srdb (~6 MB compressed)
```

## Understanding Import Results

After each step, the script displays a summary showing:
- Rows read from source file
- People created/matched/linked
- Entries written/merged
- Warnings and errors
- Exit status

### Exit Codes
- `0` - Success
- `1` - Command/file error (import aborted)
- `2` - Validation errors (import attempted but rolled back due to errors)

The script shows detailed exit status after each step:
- **OK** (green) - Import completed successfully
- **WARNING** (yellow) - Validation errors found (dry-run mode shows what would happen)
- **ERROR** (red) - Import failed completely

## Important Notes

1. **Dry-Run First**: Always run with dry-run mode (no `-CommitChanges`) to preview changes before committing.

2. **Sequence Matters**: Imports must run in this order. The script enforces this automatically.

3. **Accumulation**: Each import step adds to the same database, accumulating data across all five sources.

4. **Legacy Sacraments Required**: The legacy-sacraments.xlsm file must be present and valid. The script will exit if this file is missing.

5. **Optional Files**: PDS, Weddings, Flocknote Member, and Flocknote Sacrament files are skipped gracefully if missing.

6. **Validation Errors**: If validation errors occur during an import step, the transaction is rolled back and that step is skipped (the script continues to the next step).

7. **Audit Trail**: All operations are logged to the audit CSV, including what was skipped and why.

8. **File Names**: The script uses files from the source directory with these exact names:
   - legacy-sacraments.xlsm (required)
   - PDS-export.csv (optional)
   - Weddings.csv (optional)
   - Flocknote Member.xlsx (optional)
   - Flocknote Sacrament.xlsx (optional)

9. **Distributable Format**: The final .srdb file is a compressed ZIP archive containing the SQLite database, making it easy to distribute and store.

## Troubleshooting

| Issue | Solution |
|-------|----------|
| Script won't run | Allow scripts: `Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser` |
| "Unknown argument" error | Rebuild solution: `dotnet build src\LegacySacramentImport\LegacySacramentImport.csproj -c Release` |
| File not found errors | Verify required files exist in SourceDirectory (legacy-sacraments.xlsm required) |
| Database is locked | Ensure no other process is accessing MemberRecords.sqlite. Close any database viewers. |
| Import seems slow | Normal - PDS and Flocknote imports take time due to data volume; allow 2-5 minutes total |
| Failed to create .srdb | Ensure write permissions in SourceDirectory; check available disk space |

## Support Files

The script requires the following executable to be present:
- `src\LegacySacramentImport\bin\Release\net8.0\LegacySacramentImport.exe`

This is built as part of the solution. If missing, rebuild the solution:
```powershell
dotnet build src\LegacySacramentImport\LegacySacramentImport.csproj -c Release
```

## Example Session

```
PS D:\dev\sacramental-records> .\scripts\generate-srdb.ps1 -SourceDirectory "sample-data\20261127" -CommitChanges
=============================================================================
Complete Sacramental Records Import Pipeline
=============================================================================

Source Directory:  D:\dev\sacramental-records\sample-data\20261127
Output Database:   D:\dev\sacramental-records\sample-data\20261127\MemberRecords.sqlite
Audit Report:      D:\dev\sacramental-records\sample-data\20261127\import-audit.csv
Mode:              COMMIT
Keep Intermediates: NO

Checking required source files...
  OK  legacy-sacraments.xlsm
  OK  PDS-export.csv
  OK  Weddings.csv
  OK  Flocknote Member.xlsx
  OK  Flocknote Sacrament.xlsx

Starting import sequence...

[1/5] Legacy Sacraments
...
OK: Legacy sacraments import completed

[2/5] PDS Member Export
...
OK: PDS export import completed

...

=============================================================================
Import Pipeline Complete
=============================================================================

Database location:  D:\dev\sacramental-records\sample-data\20261127\MemberRecords.sqlite
Audit report:       D:\dev\sacramental-records\sample-data\20261127\import-audit.csv

Database size:      16.78 MB
Audit report lines: 53244

=============================================================================
Finalizing .srdb File
=============================================================================

Compressing database to zip...
OK: Database compressed to MemberRecords.zip
OK: Renamed to MemberRecords.srdb
Cleaning up intermediate files...
  Removing MemberRecords.sqlite...
  Removing MemberRecords.sqlite.bak...
OK: Intermediate files removed

=============================================================================
.srdb File Successfully Created
=============================================================================

Final output location:  D:\dev\sacramental-records\sample-data\20261127\MemberRecords.srdb
.srdb file size:        6.42 MB
```

## Related Documentation

- **Implementation Details**: [FLOCKNOTE-SACRAMENT-IMPORT.md](FLOCKNOTE-SACRAMENT-IMPORT.md)

