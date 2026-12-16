using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.Data.Sqlite;

internal static partial class Program
{
    private sealed record FlocknoteSacrament(
        int Row, string? FlocknoteId, string Name, string SacramentType, 
        Dictionary<string, string?> Fields)
    {
        public string Display => $"{Name} ({FlocknoteId})";
        public DateOnly? Date => Fields.TryGetValue("SacramentDate", out var raw) && raw is not null && TryParseDate(raw, out var d) ? d : null;
    }

    private sealed record ExchangePerson(Guid Id, string Given, string? Middle, string Family, string? PdsId, string? FlocknoteId)
    {
        public string Describe => $"{Given} {Middle} {Family} (RecordId {Id})".Replace("  ", " ");
    }

    private static bool IsFlocknoteExchangeFile(string path)
    {
        if (!Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)) return false;
        
        try
        {
            using var book = new XLWorkbook(path);
            var header = book.Worksheets.FirstOrDefault()?.FirstRowUsed();
            if (header is null) return false;
            var names = header.CellsUsed().Select(c => c.GetString().Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            
            // Must have flocknoteID and at least one sacrament date column
            if (!names.Contains("flocknoteID") && !names.Contains("Flocknote ID")) return false;
            
            // Check for sacrament columns (Baptism, First Communion, Confirmation, Marriage)
            var hasSacrament = names.Any(n => 
                n.Contains("Baptism Date", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("First Communion Date", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Confirmation Date", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Marriage Date", StringComparison.OrdinalIgnoreCase));
            
            return hasSacrament;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Imports sacrament data from a Flocknote Sacrament export. Matches by Flocknote ID, then PDS ID.</summary>
    private static int RunFlocknoteExchange(Options options)
    {
        var sacraments = ReadFlocknoteExchangeFile(options.Input);

        using var connection = new SqliteConnection($"Data Source={Path.GetFullPath(options.Database)}");
        connection.Open();
        Initialize(connection);
        using var transaction = connection.BeginTransaction();

        // Load existing people
        var byFlocknoteId = new Dictionary<string, ExchangePerson>(StringComparer.OrdinalIgnoreCase);
        var byPdsId = new Dictionary<string, List<ExchangePerson>>(StringComparer.OrdinalIgnoreCase);
        var allPeople = new List<ExchangePerson>();
        
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT RecordId,GivenName,MiddleName,FamilyName,PdsMemberId,FlocknoteId FROM People";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!Guid.TryParse(reader.GetString(0), out var id)) continue;
                string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i).Trim();
                var person = new ExchangePerson(id, Text(1) ?? "", Text(2), Text(3) ?? "", Text(4), Text(5));
                allPeople.Add(person);
                if (!string.IsNullOrEmpty(person.PdsId)) 
                {
                    if (!byPdsId.ContainsKey(person.PdsId))
                        byPdsId[person.PdsId] = new List<ExchangePerson>();
                    byPdsId[person.PdsId].Add(person);
                }
                if (!string.IsNullOrEmpty(person.FlocknoteId)) byFlocknoteId[person.FlocknoteId] = person;
            }
        }

        // Process each Flocknote sacrament
        int mergedCount = 0;
        int skippedCount = 0;
        int emptySkippedCount = 0;

        foreach (var sac in sacraments)
        {
            // Match person
            ExchangePerson? person = null;
            string? matchReason = null;

            if (sac.FlocknoteId is not null && byFlocknoteId.TryGetValue(sac.FlocknoteId, out var byFid))
            {
                person = byFid;
                matchReason = "matched-by-flocknote-id";
            }
            else if (sac.FlocknoteId is null)
            {
                FlocknoteExchangeNote(sac.Row, "warning", "skipped-no-flocknote-id", "", "Flocknote ID", 
                    "Row has no Flocknote ID; cannot link");
                skippedCount++;
                continue;
            }
            else
            {
                FlocknoteExchangeNote(sac.Row, "warning", "skipped-unmatched", sac.FlocknoteId, "Flocknote ID",
                    $"{sac.Display}: no registry person is linked to this Flocknote ID");
                skippedCount++;
                continue;
            }

            // Safety check: skip empty sacrament records
            if (IsSacramentRecordEmpty(sac))
            {
                FlocknoteExchangeNote(sac.Row, "info", "skipped-empty-safety-check", sac.FlocknoteId ?? "", sac.SacramentType,
                    $"{sac.Display}: safety check detected all fields are empty or contain only placeholder text; record skipped");
                emptySkippedCount++;
                continue;
            }

            // Try to merge with existing sacrament or insert new one
            try
            {
                var outcome = OverlaySacrament(connection, transaction, person, sac);
                if (outcome == "inserted")
                {
                    FlocknoteExchangeNote(sac.Row, "info", matchReason, sac.FlocknoteId, sac.SacramentType,
                        $"{sac.Display} -> {person.Describe}");
                }
                else if (outcome == "merged")
                {
                    FlocknoteExchangeNote(sac.Row, "info", "merged-blanks", sac.FlocknoteId, sac.SacramentType,
                        $"{sac.Display}: existing record enhanced with Flocknote data");
                }
                else if (outcome == "skipped-duplicate")
                {
                    FlocknoteExchangeNote(sac.Row, "info", "skipped-duplicate", sac.FlocknoteId ?? "", sac.SacramentType,
                        $"{sac.Display}: duplicate {sac.SacramentType} record with same date and place already exists; unchanged");
                    skippedCount++;
                }
                mergedCount++;
            }
            catch (Exception ex)
            {
                _errors++;
                FlocknoteExchangeNote(sac.Row, "error", "merge-failed", sac.FlocknoteId ?? "", sac.SacramentType,
                    $"{sac.Display}: {ex.Message}");
            }
        }

        if (options.Commit && _errors == 0)
        {
            // Global deduplication: remove any duplicate sacraments that were created
            Console.WriteLine($"[Flocknote] Calling DeduplicateAllSacraments before commit...");
            DeduplicateAllSacraments(connection, transaction);
            
            WriteAuditEvent(connection, transaction, sacraments.Count, 0, mergedCount, 
                $"Flocknote Exchange: {sacraments.Count} rows, {mergedCount} sacraments merged");
            transaction.Commit();
        }
        else if (!options.Commit || _errors > 0)
        {
            transaction.Rollback();
        }

        Console.WriteLine($"""
            Flocknote Sacrament Exchange
            Rows processed: {sacraments.Count}
            Sacraments merged: {mergedCount}
            Skipped (no match/unmatched): {skippedCount}
            Skipped (empty records): {emptySkippedCount}
            Warnings: {_warnings}
            Errors: {_errors}
            {(_errors == 0 ? (options.Commit ? "Import committed." : "Dry-run only; use --commit to write changes.") : "Import rolled back because errors were found.")}
            """);

        WriteReport(options.Report, "Flocknote Exchange");
        return _errors == 0 ? 0 : 2;
    }

    private static List<FlocknoteSacrament> ReadFlocknoteExchangeFile(string path)
    {
        var sacraments = new List<FlocknoteSacrament>();
        
        using var book = new XLWorkbook(path);
        var sheet = book.Worksheets.FirstOrDefault();
        if (sheet is null) return sacraments;

        var headerRow = sheet.FirstRowUsed();
        if (headerRow is null) return sacraments;

        // Build column index (case-insensitive)
        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in headerRow.CellsUsed())
        {
            var text = cell.GetString().Trim();
            if (text.Length > 0)
                headers[text] = cell.Address.ColumnNumber;
        }

        // Find flocknote ID column
        string? flocknoteIdHeader = headers.Keys.FirstOrDefault(k => 
            k.Equals("flocknoteID", StringComparison.OrdinalIgnoreCase) ||
            k.Equals("Flocknote ID", StringComparison.OrdinalIgnoreCase));
        
        if (flocknoteIdHeader is null)
        {
            FlocknoteExchangeNote(-1, "error", "missing-flocknote-id-column", "", "", 
                "No 'Flocknote ID' or 'flocknoteID' column found");
            return sacraments;
        }

        // Read data rows and extract sacraments
        int rowNum = 2;
        foreach (var row in sheet.RowsUsed().Skip(1))
        {
            var flocknoteId = GetCellText(row, headers, flocknoteIdHeader)?.Trim();
            var firstName = GetCellText(row, headers, "First Name")?.Trim() ?? "";
            var lastName = GetCellText(row, headers, "Last Name")?.Trim() ?? "";
            var name = $"{firstName} {lastName}".Trim();
            
            if (string.IsNullOrEmpty(flocknoteId))
            {
                rowNum++;
                continue;
            }

            // Normalize Flocknote ID: add "F-" prefix if missing
            // This handles format differences in Flocknote exports (some include prefix, some don't)
            if (!flocknoteId.StartsWith("F-", StringComparison.OrdinalIgnoreCase))
                flocknoteId = $"F-{flocknoteId}";

            // Extract baptism sacrament if date exists
            if (GetCellText(row, headers, "Baptism Date") is { Length: > 0 } baptismDate)
            {
                var godparents = GetCellText(row, headers, "Godparents");
                var (s1, s2, p1, p2) = ParseGodparents(godparents);
                var sac = new FlocknoteSacrament(rowNum, flocknoteId, name, Baptism, new Dictionary<string, string?>
                {
                    { "SacramentDate", baptismDate },
                    { "Place", GetCellText(row, headers, "Baptism Location") },
                    { "Minister", GetCellText(row, headers, "Baptism Celebrant") },
                    { "SponsorOne", s1 },
                    { "SponsorTwo", s2 },
                    { "ProxyOne", p1 },
                    { "ProxyTwo", p2 },
                    { "Volume", GetCellText(row, headers, "Baptism Record Book") },
                    { "Page", GetCellText(row, headers, "Baptism Record Book Page") },
                    { "Item", GetCellText(row, headers, "Baptism Record Book Entry") },
                    { "Details", GetCellText(row, headers, "Baptism Notes") }
                });
                if (!IsSacramentRecordEmpty(sac))
                {
                    sacraments.Add(sac);
                }
                else
                {
                    FlocknoteExchangeNote(rowNum, "info", "skipped-empty-baptism", flocknoteId, Baptism,
                        $"{sac.Display}: all fields are empty or contain only placeholder text; record skipped");
                }
            }

            // Extract first communion if date exists
            if (GetCellText(row, headers, "First Communion Date") is { Length: > 0 } commDate)
            {
                var sac = new FlocknoteSacrament(rowNum, flocknoteId, name, FirstCommunion, new Dictionary<string, string?>
                {
                    { "SacramentDate", commDate },
                    { "Place", GetCellText(row, headers, "First Communion Location") },
                    { "Minister", GetCellText(row, headers, "First Communion Celebrant") },
                    { "Volume", GetCellText(row, headers, "First Communion Record Book") },
                    { "Page", GetCellText(row, headers, "First Communion Record Book Page") },
                    { "Item", GetCellText(row, headers, "First Communion Record Book Entry") },
                    { "Details", GetCellText(row, headers, "First Communion Notes") }
                });
                if (!IsSacramentRecordEmpty(sac))
                {
                    sacraments.Add(sac);
                }
                else
                {
                    FlocknoteExchangeNote(rowNum, "info", "skipped-empty-first-communion", flocknoteId, FirstCommunion,
                        $"{sac.Display}: all fields are empty or contain only placeholder text; record skipped");
                }
            }

            // Extract confirmation if date exists
            if (GetCellText(row, headers, "Confirmation Date") is { Length: > 0 } confDate)
            {
                var sponsor = GetCellText(row, headers, "Confirmation Sponsor");
                var (s1, s2, p1, p2) = ParseGodparents(sponsor);
                var sac = new FlocknoteSacrament(rowNum, flocknoteId, name, Confirmation, new Dictionary<string, string?>
                {
                    { "SacramentDate", confDate },
                    { "Name", GetCellText(row, headers, "Confirmation Name") },
                    { "Place", GetCellText(row, headers, "Confirmation Location") },
                    { "Minister", GetCellText(row, headers, "Confirmation Celebrant") },
                    { "SponsorOne", s1 },
                    { "SponsorTwo", s2 },
                    { "ProxyOne", p1 },
                    { "ProxyTwo", p2 },
                    { "Volume", GetCellText(row, headers, "Confirmation Record Book") },
                    { "Page", GetCellText(row, headers, "Confirmation Record Book Page") },
                    { "Item", GetCellText(row, headers, "Confirmation Record Book Entry") },
                    { "Details", GetCellText(row, headers, "Confirmation Notes") }
                });
                if (!IsSacramentRecordEmpty(sac))
                {
                    sacraments.Add(sac);
                }
                else
                {
                    FlocknoteExchangeNote(rowNum, "info", "skipped-empty-confirmation", flocknoteId, Confirmation,
                        $"{sac.Display}: all fields are empty or contain only placeholder text; record skipped");
                }
            }

            // Extract marriage if date exists
            if (GetCellText(row, headers, "Marriage Date") is { Length: > 0 } marDate)
            {
                var witnesses = GetCellText(row, headers, "Marriage Witnesses");
                var (s1, s2, p1, p2) = ParseGodparents(witnesses);
                var sac = new FlocknoteSacrament(rowNum, flocknoteId, name, Marriage, new Dictionary<string, string?>
                {
                    { "SacramentDate", marDate },
                    { "Name", GetCellText(row, headers, "Marriage Spouse") },
                    { "Place", GetCellText(row, headers, "Marriage Location") },
                    { "Minister", GetCellText(row, headers, "Marriage Celebrant") },
                    { "SponsorOne", s1 },
                    { "SponsorTwo", s2 },
                    { "ProxyOne", p1 },
                    { "ProxyTwo", p2 },
                    { "Volume", GetCellText(row, headers, "Marriage Record Book") },
                    { "Page", GetCellText(row, headers, "Marriage Record Book Page") },
                    { "Item", GetCellText(row, headers, "Marriage Record Book Entry") },
                    { "Details", GetCellText(row, headers, "Marriage Notes") }
                });
                if (!IsSacramentRecordEmpty(sac))
                {
                    sacraments.Add(sac);
                }
                else
                {
                    FlocknoteExchangeNote(rowNum, "info", "skipped-empty-marriage", flocknoteId, Marriage,
                        $"{sac.Display}: all fields are empty or contain only placeholder text; record skipped");
                }
            }

            // Extract holy orders if date exists (for completeness)
            if (GetCellText(row, headers, "Holy Orders Date") is { Length: > 0 } holyDate)
            {
                var sac = new FlocknoteSacrament(rowNum, flocknoteId, name, "holy_orders", new Dictionary<string, string?>
                {
                    { "SacramentDate", holyDate },
                    { "Place", GetCellText(row, headers, "Holy Orders Location") },
                    { "Minister", GetCellText(row, headers, "Holy Orders Celebrant") },
                    { "Volume", GetCellText(row, headers, "Holy Orders Record Book") },
                    { "Page", GetCellText(row, headers, "Holy Orders Record Book Page") },
                    { "Item", GetCellText(row, headers, "Holy Orders Record Book Entry") },
                    { "Details", GetCellText(row, headers, "Holy Orders Notes") }
                });
                if (!IsSacramentRecordEmpty(sac))
                {
                    sacraments.Add(sac);
                }
                else
                {
                    FlocknoteExchangeNote(rowNum, "info", "skipped-empty-holy-orders", flocknoteId, "holy_orders",
                        $"{sac.Display}: all fields are empty or contain only placeholder text; record skipped");
                }
            }

            rowNum++;
        }

        return sacraments;
    }

    private static string? GetCellText(IXLRow row, Dictionary<string, int> headers, string headerName)
    {
        if (!headers.TryGetValue(headerName, out var col)) return null;
        var text = row.Cell(col).GetString().Trim();
        return text.Length > 0 ? text : null;
    }

    private static void FlocknoteExchangeNote(int row, string severity, string action, string? personId, string field, string message)
    {
        if (severity == "error") _errors++;
        else if (severity == "warning") _warnings++;
        
        Report.Add(Csv("Flocknote Exchange", row < 0 ? string.Empty : row.ToString(CultureInfo.InvariantCulture), 
            "", severity, action, personId ?? string.Empty, field, message));
    }

    /// <summary>
    /// Parses pipe-delimited godparents/sponsors/witnesses into Sponsor1, Sponsor2, Proxy1, Proxy2.
    /// Format analysis: typically 1-2 values are sponsors, 3+ include proxies or witnesses.
    /// - 1 value: single sponsor
    /// - 2 values: Sponsor1|Sponsor2 (godmother/godfather or primary/secondary sponsor)
    /// - 3 values: Sponsor1|Sponsor2|Proxy1 (two sponsors and a proxy or witness)
    /// - 4 values: Sponsor1|Sponsor2|Proxy1|Proxy2 OR Sponsor1|Sponsor2 (repeated)
    /// All-uppercase names are converted to Proper Case for storage.
    /// </summary>
    private static (string? Sponsor1, string? Sponsor2, string? Proxy1, string? Proxy2) ParseGodparents(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (null, null, null, null);

        var parts = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizeNameForStorage)
            .ToList();

        if (parts.Count == 0)
            return (null, null, null, null);

        // For 4 parts: check if positions 3 and 4 are duplicates of 1 and 2
        // If so, treat as 2 sponsors; otherwise all 4 are distinct
        if (parts.Count == 4 && 
            NormalizeNameForComparison(parts[0]) == NormalizeNameForComparison(parts[2]) && 
            NormalizeNameForComparison(parts[1]) == NormalizeNameForComparison(parts[3]))
        {
            // Duplicates: return first 2 as sponsors only
            return (parts[0], parts[1], null, null);
        }

        return parts.Count switch
        {
            1 => (parts[0], null, null, null),
            2 => (parts[0], parts[1], null, null),
            3 => (parts[0], parts[1], parts[2], null),
            4 => (parts[0], parts[1], parts[2], parts[3]),
            _ => (parts[0], parts.Count > 1 ? parts[1] : null, parts.Count > 2 ? parts[2] : null, parts.Count > 3 ? parts[3] : null)
        };
    }

    /// <summary>Normalizes a name for case-insensitive comparison by removing non-alphanumeric characters and uppercasing.</summary>
    private static string NormalizeNameForComparison(string? name) =>
        System.Text.RegularExpressions.Regex.Replace(name ?? "", @"[^\w]", "").ToUpperInvariant();

    /// <summary>
    /// Checks if a string is empty, null, or contains only placeholder text like "NOT NOTED".
    /// </summary>
    private static bool IsEmptyOrPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        var trimmed = value.Trim();
        if (trimmed.Length == 0)
            return true;

        // Check for common placeholder values
        var placeholders = new[] { "NOT NOTED", "not noted", "NOTHING NOTED", "nothing noted", "N/A", "n/a", "TBD", "tbd", "Unknown", "unknown" };
        return placeholders.Any(p => trimmed.Equals(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Determines if a sacrament record has meaningful content.
    /// A record is considered empty if ALL of the following are empty/null/placeholder:
    /// - SacramentDate, Place, Minister, Volume, Page, Item, Details
    /// - Sacrament-specific fields (Name for Marriage/Confirmation, Sponsors/Proxies)
    /// 
    /// A record is preserved if it has at least ONE meaningful field.
    /// </summary>
    private static bool IsSacramentRecordEmpty(FlocknoteSacrament sac)
    {
        // Check core fields
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("SacramentDate"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Place"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Minister"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Volume"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Page"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Item"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Details"))) return false;

        // Check sacrament-specific fields
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("Name"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("SponsorOne"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("SponsorTwo"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("ProxyOne"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("ProxyTwo"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("FatherName"))) return false;
        if (!IsEmptyOrPlaceholder(sac.Fields.GetValueOrDefault("MotherName"))) return false;

        // All fields are empty or placeholder
        return true;
    }

    /// <summary>Normalizes name for storage: converts all-uppercase names to Proper Case, leaves mixed-case names unchanged.</summary>
    private static string? NormalizeNameForStorage(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var trimmed = name.Trim();
        if (trimmed.Length == 0)
            return null;

        // Check if the name is all uppercase (excluding non-letters)
        var lettersOnly = System.Text.RegularExpressions.Regex.Replace(trimmed, @"[^A-Za-z]", "");
        if (lettersOnly.Length > 0 && lettersOnly == lettersOnly.ToUpperInvariant())
        {
            // All uppercase: convert to Proper Case
            return ToCamelCase(trimmed);
        }

        // Mixed case or not purely alphabetic: return as-is
        return trimmed;
    }

    /// <summary>Attempts to merge Flocknote sacrament data into an existing record or create a new record.</summary>
    private static string OverlaySacrament(SqliteConnection connection, SqliteTransaction transaction, ExchangePerson person, FlocknoteSacrament sac)
    {
        var sacPlace = Canonical(sac.Fields.GetValueOrDefault("Place"));
        
        // Parse and format the date to standard format (yyyy-MM-dd) for consistency
        var sacDateRaw = sac.Fields.GetValueOrDefault("SacramentDate");
        string? sacDate = null;
        if (!string.IsNullOrEmpty(sacDateRaw) && TryParseDate(sacDateRaw, out var parsedDate))
        {
            sacDate = parsedDate.ToString("yyyy-MM-dd");
        }

        // Try to find existing sacrament of the same type and date
        using var findCmd = connection.CreateCommand();
        findCmd.Transaction = transaction;
        findCmd.CommandText = @"
            SELECT RecordId FROM Sacraments
            WHERE PersonRecordId = @person
            AND SacramentType = @type
            AND SacramentDate = @date
            LIMIT 1";
        
        findCmd.Parameters.AddWithValue("@person", person.Id.ToString());
        findCmd.Parameters.AddWithValue("@type", sac.SacramentType);
        findCmd.Parameters.AddWithValue("@date", sacDate ?? "");

        var existingId = findCmd.ExecuteScalar() as string;

        // If a duplicate exists with the same date and type, try to merge
        if (existingId is not null)
        {
            return MergeIntoExistingSacrament(connection, transaction, existingId, sac);
        }

        // No duplicate found, insert new record
        var sac_id = Guid.NewGuid().ToString();
        using var insertCmd = connection.CreateCommand();
        insertCmd.Transaction = transaction;
        insertCmd.CommandText = """
            INSERT INTO Sacraments(RecordId,PersonRecordId,SacramentType,SacramentDate,Name,Place,Minister,
                FatherName,MotherName,SponsorOne,SponsorTwo,ProxyOne,ProxyTwo,Volume,Page,Item,Details,SacramentDatePrecision,UpdatedUtc)
            VALUES($id,$person,$type,$date,$name,$place,$minister,$father,$mother,$s1,$s2,$p1,$p2,$vol,$page,$item,$details,$precision,$when)
            """;
        
        Bind(insertCmd, "$id", sac_id);
        Bind(insertCmd, "$person", person.Id.ToString());
        Bind(insertCmd, "$type", sac.SacramentType);
        Bind(insertCmd, "$date", sacDate);  // Use parsed/formatted date
        Bind(insertCmd, "$name", sac.Fields.GetValueOrDefault("Name"));
        Bind(insertCmd, "$place", sacPlace);
        Bind(insertCmd, "$minister", sac.Fields.GetValueOrDefault("Minister"));
        Bind(insertCmd, "$father", sac.Fields.GetValueOrDefault("FatherName"));
        Bind(insertCmd, "$mother", sac.Fields.GetValueOrDefault("MotherName"));
        Bind(insertCmd, "$s1", sac.Fields.GetValueOrDefault("SponsorOne"));
        Bind(insertCmd, "$s2", sac.Fields.GetValueOrDefault("SponsorTwo"));
        Bind(insertCmd, "$p1", sac.Fields.GetValueOrDefault("ProxyOne"));
        Bind(insertCmd, "$p2", sac.Fields.GetValueOrDefault("ProxyTwo"));
        Bind(insertCmd, "$vol", sac.Fields.GetValueOrDefault("Volume"));
        Bind(insertCmd, "$page", sac.Fields.GetValueOrDefault("Page"));
        Bind(insertCmd, "$item", sac.Fields.GetValueOrDefault("Item"));
        Bind(insertCmd, "$details", sac.Fields.GetValueOrDefault("Details"));
        Bind(insertCmd, "$precision", "day");  // Flocknote assumed to have full precision
        Bind(insertCmd, "$when", DateTimeOffset.UtcNow.ToString("O"));
        
        insertCmd.ExecuteNonQuery();
        return "inserted";
    }

    /// <summary>Merges Flocknote data into an existing sacrament record by filling blank fields.</summary>
    private static string MergeIntoExistingSacrament(SqliteConnection connection, SqliteTransaction transaction, string existingId, FlocknoteSacrament sac)
    {
        // Fetch the existing record
        using var selectCmd = connection.CreateCommand();
        selectCmd.Transaction = transaction;
        selectCmd.CommandText = @"
            SELECT SacramentDate, Name, Place, Minister, FatherName, MotherName, SponsorOne, SponsorTwo, ProxyOne, ProxyTwo, Volume, Page, Item, Details
            FROM Sacraments WHERE RecordId = @id";
        selectCmd.Parameters.AddWithValue("@id", existingId);

        var reader = selectCmd.ExecuteReader();
        if (!reader.Read()) return "skipped-duplicate";

        var existing = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["SacramentDate"] = reader.IsDBNull(0) ? null : reader.GetString(0),
            ["Name"] = reader.IsDBNull(1) ? null : reader.GetString(1),
            ["Place"] = reader.IsDBNull(2) ? null : reader.GetString(2),
            ["Minister"] = reader.IsDBNull(3) ? null : reader.GetString(3),
            ["FatherName"] = reader.IsDBNull(4) ? null : reader.GetString(4),
            ["MotherName"] = reader.IsDBNull(5) ? null : reader.GetString(5),
            ["SponsorOne"] = reader.IsDBNull(6) ? null : reader.GetString(6),
            ["SponsorTwo"] = reader.IsDBNull(7) ? null : reader.GetString(7),
            ["ProxyOne"] = reader.IsDBNull(8) ? null : reader.GetString(8),
            ["ProxyTwo"] = reader.IsDBNull(9) ? null : reader.GetString(9),
            ["Volume"] = reader.IsDBNull(10) ? null : reader.GetString(10),
            ["Page"] = reader.IsDBNull(11) ? null : reader.GetString(11),
            ["Item"] = reader.IsDBNull(12) ? null : reader.GetString(12),
            ["Details"] = reader.IsDBNull(13) ? null : reader.GetString(13)
        };
        reader.Close();

        // Determine which fields can be filled from Flocknote
        var fills = SacramentMergeLogic.DetermineFieldsToFill(existing, sac.Fields);

        if (fills.Count == 0) return "skipped-duplicate";

        // Update the sacrament with filled fields
        var updateClauses = new List<string>(fills.Select(f => $"{f}=${f}"));
        updateClauses.Add("UpdatedUtc=$updated");
        
        using var updateCmd = connection.CreateCommand();
        updateCmd.Transaction = transaction;
        updateCmd.CommandText = $"UPDATE Sacraments SET {string.Join(",", updateClauses)} WHERE RecordId=$id";

        foreach (var field in fills)
        {
            Bind(updateCmd, "$" + field, sac.Fields.GetValueOrDefault(field));
        }
        Bind(updateCmd, "$updated", DateTimeOffset.UtcNow.ToString("O"));
        Bind(updateCmd, "$id", existingId);
        updateCmd.ExecuteNonQuery();

        return "merged";
    }

    /// <summary>Converts a string to Proper Case (Title Case), preserving non-letter characters.</summary>
    private static string ToCamelCase(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        var result = new System.Text.StringBuilder();
        bool capitalizeNext = true;

        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                result.Append(capitalizeNext ? char.ToUpper(c) : char.ToLower(c));
                capitalizeNext = false;
            }
            else
            {
                result.Append(c);
                // Capitalize after spaces, hyphens, apostrophes, etc.
                if (c == ' ' || c == '-' || c == '\'' || c == '.')
                    capitalizeNext = true;
            }
        }

        return result.ToString();
    }
}
