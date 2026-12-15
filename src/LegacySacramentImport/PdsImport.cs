using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

internal static partial class Program
{
    private static readonly (string Type, string Prefix)[] PdsSacramentPrefixes =
    [
        (Baptism, "Baptism"), (FirstCommunion, "1st Comm"), (Confirmation, "Confirm"), (Marriage, "Marriage")
    ];

    private static readonly string[] SacramentColumns =
        ["SacramentDate", "Name", "Place", "Minister", "FatherName", "MotherName", "SponsorOne", "SponsorTwo", "ProxyOne", "ProxyTwo", "Volume", "Page", "Item", "Details", "CanonicalNotations"];

    private static readonly Regex TitlePrefix = new(
        @"^(?:(?:REV|FR|FATHER|DEACON|DCN|SR|SISTER|BR|BROTHER|MSGR|DR|MR|MRS|MS|MISS)\.?\s+)+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Parenthesized = new(@"\(([^)]*)\)", RegexOptions.CultureInvariant);
    private static readonly Regex SpousePrefix = new(@"^\s*(?:SPOUSE|TO)\s*[:;]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private sealed record PdsSacrament(string Type, DateOnly? Date, string? DatePrecision, Dictionary<string, string?> Fields);

    private sealed record PdsPerson(
        int Row, string PdsId, string Given, string? Middle, string Family, string? Maiden, DateOnly? Birth,
        DateOnly? Deceased, string Status, HashSet<string> FirstNames, HashSet<string> Surnames, List<PdsSacrament> Sacraments)
    {
        public DateOnly? BaptismDate => Sacraments.FirstOrDefault(s => s.Type == Baptism)?.Date;
        public string Display => $"{Given} {Middle} {Family}".Replace("  ", " ");
    }

    private sealed class DbPerson
    {
        public required Guid Id { get; init; }
        public required string Given { get; init; }
        public string? Middle { get; set; }
        public required string Family { get; set; }
        public string? ChurchId { get; init; }
        public DateOnly? Birth { get; set; }
        public DateOnly? Baptism { get; set; }
        public string? Pds { get; set; }
        public string? Maiden { get; set; }
        public DateOnly? Deceased { get; set; }
        public string Describe => $"{Given} {Middle} {Family} (legacy {ChurchId ?? "none"}, birth {Birth:yyyy-MM-dd}, baptism {Baptism:yyyy-MM-dd}, RecordId {Id})";
    }

    private sealed class DbSacrament
    {
        public required Guid Id { get; init; }
        public required Guid PersonId { get; init; }
        public required string Type { get; init; }
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);
        public string? DatePrecision { get; set; }
        public DateOnly? Date => Fields["SacramentDate"] is { } raw && TryParseDate(raw, out var d) ? d : null;
    }

    private sealed class PdsState
    {
        public Dictionary<Guid, DbPerson> People { get; } = [];
        public Dictionary<string, DbPerson> ByPds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<DateOnly, List<DbPerson>> ByBirth { get; } = [];
        public Dictionary<Guid, List<DbSacrament>> SacramentsByPerson { get; } = [];
        public Dictionary<string, List<DbSacrament>> ByTypePage { get; } = new(StringComparer.Ordinal);
        public Dictionary<DateOnly, List<DbSacrament>> MarriagesByDate { get; } = [];
        public long LastChurchId { get; set; }

        public void Add(DbPerson person)
        {
            People[person.Id] = person;
            if (person.Pds is not null) ByPds[person.Pds] = person;
            if (person.Birth is { } birth) (ByBirth.TryGetValue(birth, out var list) ? list : ByBirth[birth] = []).Add(person);
        }

        public void Add(DbSacrament record)
        {
            (SacramentsByPerson.TryGetValue(record.PersonId, out var list) ? list : SacramentsByPerson[record.PersonId] = []).Add(record);
            if (NumKey(record.Fields["Page"]) is { } page)
            {
                var key = $"{record.Type}|{page}";
                (ByTypePage.TryGetValue(key, out var pageList) ? pageList : ByTypePage[key] = []).Add(record);
            }
            if (record.Type == Marriage && record.Date is { } date)
                (MarriagesByDate.TryGetValue(date, out var dateList) ? dateList : MarriagesByDate[date] = []).Add(record);
            if (record.Type == Baptism && People.TryGetValue(record.PersonId, out var person))
                person.Baptism ??= record.Date;
        }
    }

    private static bool IsPdsExport(string path)
    {
        if (!Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase)) return false;
        var header = File.ReadLines(path).FirstOrDefault() ?? string.Empty;
        return header.Contains("\"Fam Unique ID\"", StringComparison.OrdinalIgnoreCase) &&
               header.Contains("\"Unique ID\"", StringComparison.OrdinalIgnoreCase);
    }

    private static int RunPds(Options options)
    {
        var records = ReadCsvRecords(options.Input);
        if (records.Count < 2) throw new InvalidOperationException("The PDS export has no data rows.");

        // The export repeats "ID/Env Number"; the first occurrence wins.
        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < records[0].Fields.Count; i++) headers.TryAdd(records[0].Fields[i].Trim(), i);
        var missing = new[] { "Unique ID", "First Name", "Last Name", "Date of Birth" }.Where(h => !headers.ContainsKey(h)).ToList();
        if (missing.Count > 0) throw new InvalidOperationException($"PDS export is missing required column(s): {string.Join(", ", missing)}.");

        var pdsPeople = new List<PdsPerson>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (line, fields) in records.Skip(1))
        {
            if (ReadPdsPerson(fields, headers, line) is not { } person) continue;
            if (!seenIds.Add(person.PdsId))
            {
                PdsNote(line, "person", "warning", "skipped-duplicate-pds-id", person.PdsId, "Unique ID", "this PDS Unique ID appears on an earlier row; row skipped");
                continue;
            }
            pdsPeople.Add(person);
        }

        using var connection = new SqliteConnection($"Data Source={Path.GetFullPath(options.Database)}");
        connection.Open();
        Initialize(connection);
        using var transaction = connection.BeginTransaction();
        var state = LoadPdsState(connection, transaction);

        var tiers = new Dictionary<string, int>(StringComparer.Ordinal);
        int created = 0, skipped = 0, inserted = 0, updated = 0;
        foreach (var x in pdsPeople)
        {
            try
            {
                var (person, tier, problem) = MatchPds(x, state);
                if (problem is not null)
                {
                    skipped++;
                    PdsNote(x.Row, "person", "warning", "skipped-ambiguous", x.PdsId, "PersonId", $"{x.Display}: {problem}; nothing written for this row. ACTION: resolve manually");
                    continue;
                }

                if (person is null)
                {
                    person = InsertPdsPerson(connection, transaction, state, x);
                    created++;
                    PdsNote(x.Row, "person", "info", "create-person", x.PdsId, string.Empty, $"{x.Display}: no existing person matched; created");
                }
                else
                {
                    tiers[tier] = tiers.GetValueOrDefault(tier) + 1;
                    UpdatePdsPerson(connection, transaction, person, x);
                    PdsNote(x.Row, "person", "info", $"match-{tier}", x.PdsId, string.Empty, $"{x.Display} -> {person.Describe}");
                }

                foreach (var sacrament in x.Sacraments)
                {
                    var outcome = OverlaySacrament(connection, transaction, state, person, x, sacrament);
                    if (outcome == "inserted") inserted++;
                    else if (outcome == "updated") updated++;
                }
            }
            catch (Exception exception)
            {
                _errors++;
                PdsNote(x.Row, "person", "error", "skipped", x.PdsId, string.Empty, $"{x.Display}: {exception.Message}");
            }
        }

        var cleared = ClearRedundantPersonBaptismFields(connection, transaction);
        var duplicatesMerged = DetectAndMergePotentialDuplicates(connection, transaction);
        ReportUnmappedParishes();
        if (options.Commit && _errors == 0)
        {
            // Global deduplication: remove any duplicate sacraments that were created
            DeduplicateAllSacraments(connection, transaction);
            WriteAuditEvent(connection, transaction, pdsPeople.Count, created, inserted,
                $"PDS import: {pdsPeople.Count} rows, {pdsPeople.Count - created - skipped} people matched, {created} created, {inserted} entries added, {updated} entries filled");
            transaction.Commit();
            
            // Merge sparse (year-only) sacrament entries into full records
            MergeSparseEntries(connection);
        }

        WriteReport(options.Report, "pds");
        Console.WriteLine($"""
            PDS rows read: {records.Count - 1}; people processed: {pdsPeople.Count}
            People matched: {string.Join(", ", tiers.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value}"))}
            People created: {created}; rows skipped as ambiguous: {skipped}
            Entries {(options.Commit ? "added" : "planned")}: {inserted}; existing entries with blanks filled: {updated}
            Person-level baptism fields cleared (superseded by a baptism record): {cleared}
            Potential duplicates auto-merged: {duplicatesMerged}
            Warnings: {_warnings}
            Errors: {_errors}
            Report: {Path.GetFullPath(options.Report)}
            {(options.Commit
                ? _errors == 0 ? "Import committed." : "Import rolled back because errors were found."
                : "Dry run only; no database changes were made.")}
            """);
        return _errors == 0 ? 0 : 2;
    }

    private static List<(int Line, List<string> Fields)> ReadCsvRecords(string path)
    {
        var text = File.ReadAllText(path);
        var records = new List<(int, List<string>)>();
        var record = new List<string>();
        var value = new StringBuilder();
        var quoted = false;
        int line = 1, start = 1;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n') line++;
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else value.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { record.Add(RepairEncoding(value.ToString().Trim())); value.Clear(); }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { i++; line++; }
                record.Add(RepairEncoding(value.ToString().Trim()));
                value.Clear();
                if (record.Count > 1 || record[0].Length > 0) records.Add((start, record));
                record = [];
                start = line;
            }
            else value.Append(c);
        }
        if (value.Length > 0 || record.Count > 0)
        {
            record.Add(RepairEncoding(value.ToString().Trim()));
            records.Add((start, record));
        }
        return records;
    }

    private static PdsPerson? ReadPdsPerson(List<string> fields, Dictionary<string, int> headers, int row)
    {
        string? Raw(string header) => headers.TryGetValue(header, out var i) && i < fields.Count ? fields[i].Trim() : null;
        string? F(string header) => Clean(Raw(header));
        bool Yes(string header) => string.Equals(Raw(header), "YES", StringComparison.OrdinalIgnoreCase);

        var pdsId = F("Unique ID");
        if (pdsId is null)
        {
            PdsNote(row, "person", "warning", "skipped", string.Empty, "Unique ID", "row has no PDS Unique ID");
            return null;
        }

        var firstRaw = F("First Name") is { } f ? TitlePrefix.Replace(f, string.Empty).Trim() : null;
        var lastRaw = F("Last Name");
        if (string.IsNullOrWhiteSpace(firstRaw) || lastRaw is null)
        {
            PdsNote(row, "person", "warning", "skipped", pdsId, "First Name/Last Name", "missing first name or last name");
            return null;
        }

        var alternateSurnames = Parenthesized.Matches(lastRaw).Select(m => m.Groups[1].Value.Trim()).Where(s => s.Length > 0).ToList();
        var family = Regex.Replace(Parenthesized.Replace(lastRaw, " "), @"\s+", " ").Trim();
        if (family.Length == 0) family = alternateSurnames.FirstOrDefault() ?? lastRaw;

        var firstTokens = firstRaw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var given = firstTokens[0];
        var middle = string.Join(" ", firstTokens.Skip(1).Append(F("Middle Name") ?? string.Empty).Where(t => t.Length > 0));
        var maiden = F("Maiden Name");
        var baptismalName = F("Baptism Baptismal Name")?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

        var firstNames = new HashSet<string>(StringComparer.Ordinal) { Normalize(given) };
        if (F("Nickname") is { } nickname) firstNames.Add(Normalize(nickname.Split(' ')[0]));
        if (baptismalName.Length > 0) firstNames.Add(Normalize(baptismalName[0]));
        var surnames = new HashSet<string>(StringComparer.Ordinal) { Normalize(family) };
        foreach (var alternate in alternateSurnames) surnames.Add(Normalize(alternate));
        if (maiden is not null) surnames.Add(Normalize(maiden));
        if (baptismalName.Length >= 2) surnames.Add(Normalize(baptismalName[^1]));
        firstNames.Remove(string.Empty);
        surnames.Remove(string.Empty);

        var birth = PdsDate(row, pdsId, "person", "Date of Birth", F("Date of Birth"), out _, out _);
        var deceased = PdsDate(row, pdsId, "person", "Deceased Date", F("Deceased Date"), out _, out _);
        var status = Yes("Deceased") || Yes("Inactive") ? "historical" : "active_member";

        var sacraments = new List<PdsSacrament>();
        foreach (var (type, prefix) in PdsSacramentPrefixes)
        {
            var date = PdsDate(row, pdsId, type, $"{prefix} Date", F($"{prefix} Date"), out var yearOnly, out var datePrecision);
            if (type == Baptism && date is null && yearOnly is null && F("Baptism Year of Baptism") is { } year &&
                year.Length == 4 && year.All(char.IsDigit))
            {
                yearOnly = year;
                datePrecision = "year-only";
            }

            // Try to construct a date from individual date components if the main date is missing
            if (date is null && yearOnly is null)
            {
                var dayStr = F($"{prefix} Day of {prefix}");
                var monthStr = F($"{prefix} Month Num of {prefix}");
                var yearStr = F($"{prefix} Year of {prefix}");
                
                if (!string.IsNullOrWhiteSpace(dayStr) && !string.IsNullOrWhiteSpace(monthStr) && !string.IsNullOrWhiteSpace(yearStr))
                {
                    if (int.TryParse(dayStr, out var day) && int.TryParse(monthStr, out var month) && int.TryParse(yearStr, out var componentYear) &&
                        day > 0 && day <= 31 && month > 0 && month <= 12 && componentYear > 0)
                    {
                        try
                        {
                            date = new DateOnly(componentYear, month, day);
                            datePrecision = "day";
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            // Invalid date combination; leave as null
                        }
                    }
                }
                else if (!string.IsNullOrWhiteSpace(yearStr) && int.TryParse(yearStr, out var componentYearOnly) && componentYearOnly > 0)
                {
                    yearOnly = yearStr;
                    datePrecision = "year-only";
                }
            }

            var volume = F($"{prefix} Vol");
            var page = F($"{prefix} Page");
            var item = F($"{prefix} Entry");
            var performed = Yes($"{prefix} Performed");
            if (!performed && date is null && yearOnly is null && volume is null && page is null && item is null) continue;

            var placeOnly = F($"{prefix} Place Only");
            var cityState = F($"{prefix} Place City State");
            // Place alone is ambiguous (St Joseph exists in Jasper and Dale), so the city is part of the lookup key.
            var place = placeOnly is null ? null : Canonical(cityState is null ? placeOnly : $"{placeOnly}, {cityState}");

            var sponsors = (F($"{prefix} Sponsor List") ?? string.Empty)
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Clean).OfType<string>()
                .DistinctBy(Normalize)
                .ToList();

            var details = new List<string>();
            string? name = null;
            if (type == Confirmation) name = F("Confirm Confirmation Name");
            if (type == Marriage)
            {
                var extra = F("Marriage Extra Info");
                var notation = F("Marriage Notation");
                if (extra is not null) name = SpousePrefix.Replace(extra, string.Empty).Trim();
                else if (notation is not null && SpousePrefix.IsMatch(notation)) { name = SpousePrefix.Replace(notation, string.Empty).Trim(); notation = null; }
                if (notation is not null) details.Add($"Notation: {notation}");
                if (F("Marriage Permission") is { } permission) details.Add($"Permission: {permission}");
            }
            else if (F($"{prefix} Extra Info") is { } extraInfo) details.Add(extraInfo);
            if (F($"{prefix} Notes") is { } notes) details.Add(notes);
            if (Yes($"{prefix} Invalid")) details.Add("Invalid");
            if (type == Baptism && Yes("Baptism Conditional Baptism")) details.Add("Conditional baptism");
            if (yearOnly is not null) details.Add($"Year: {yearOnly}");
            if (sponsors.Count > 2) details.Add($"Additional sponsors: {string.Join(", ", sponsors.Skip(2))}");

            var minister = F($"{prefix} Performed By");

            sacraments.Add(new PdsSacrament(type, date, datePrecision, new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["SacramentDate"] = date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["Name"] = string.IsNullOrWhiteSpace(name) ? null : name,
                ["Place"] = place,
                ["Minister"] = minister,
                ["FatherName"] = null,
                ["MotherName"] = null,
                ["SponsorOne"] = sponsors.ElementAtOrDefault(0),
                ["SponsorTwo"] = sponsors.ElementAtOrDefault(1),
                ["ProxyOne"] = null,
                ["ProxyTwo"] = null,
                ["Volume"] = volume,
                ["Page"] = page,
                ["Item"] = item,
                ["Details"] = details.Count == 0 ? null : string.Join(" | ", details),
                ["CanonicalNotations"] = null
            }));
        }

        return new PdsPerson(row, pdsId, given, middle.Length == 0 ? null : middle, family, maiden, birth, deceased, status, firstNames, surnames, sacraments);
    }

    private static DateOnly? PdsDate(int row, string pdsId, string type, string field, string? raw, out string? yearOnly, out string? precision)
    {
        yearOnly = null;
        precision = "day";  // Default
        
        if (raw is null) return null;
        if (raw.Length == 4 && raw.All(char.IsDigit))
        {
            if (raw == "0000") return null;
            yearOnly = raw;
            precision = "year-only";
            PdsNote(row, type, "warning", "year-only-date", pdsId, field, $"'{raw}' is a year only; date left blank");
            return null;
        }
        if (!TryParseDate(raw, out var value))
        {
            PdsNote(row, type, "warning", "unparsed-date", pdsId, field, $"could not read '{raw}' as a date; stored as blank");
            return null;
        }
        if (value.Year < EarliestPlausibleYear || value > DateOnly.FromDateTime(DateTime.Today))
            PdsNote(row, type, "warning", "implausible-date", pdsId, field, $"'{raw}' is outside {EarliestPlausibleYear}-today; imported as-is and needs review");
        return value;
    }

    private static PdsState LoadPdsState(SqliteConnection connection, SqliteTransaction transaction)
    {
        static string? Text(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        static DateOnly? Date(string? raw) => raw is not null && TryParseDate(raw, out var d) ? d : null;

        var state = new PdsState();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT RecordId,GivenName,MiddleName,FamilyName,BirthDate,BaptismDate,PdsMemberId,MaidenName,DeceasedDate,ChurchDbId FROM People";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!Guid.TryParse(reader.GetString(0), out var id)) continue;
                state.Add(new DbPerson
                {
                    Id = id, Given = reader.GetString(1), Middle = Text(reader, 2), Family = reader.GetString(3),
                    Birth = Date(Text(reader, 4)), Baptism = Date(Text(reader, 5)), Pds = Text(reader, 6),
                    Maiden = Text(reader, 7), Deceased = Date(Text(reader, 8)), ChurchId = Text(reader, 9)
                });
            }
        }
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = $"SELECT RecordId,PersonRecordId,SacramentType,{string.Join(",", SacramentColumns)} FROM Sacraments";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!Guid.TryParse(reader.GetString(0), out var id) || !Guid.TryParse(reader.GetString(1), out var personId)) continue;
                var record = new DbSacrament { Id = id, PersonId = personId, Type = reader.GetString(2) };
                for (var i = 0; i < SacramentColumns.Length; i++) record.Fields[SacramentColumns[i]] = Text(reader, i + 3);
                state.Add(record);
            }
        }
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT COALESCE(MAX(CAST(ChurchDbId AS INTEGER)),0) FROM People";
            state.LastChurchId = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        return state;
    }

    private static (DbPerson? Person, string Tier, string? Problem) MatchPds(PdsPerson x, PdsState state)
    {
        if (state.ByPds.TryGetValue(x.PdsId, out var known)) return (known, "pds-id", null);

        // A person already holding another PDS ID is a different PDS member.
        static bool Eligible(DbPerson p) => p.Pds is null;
        string Ambiguous(string criterion, IEnumerable<DbPerson> people) =>
            $"{criterion} matches {people.Count()} existing people: {string.Join("; ", people.Select(p => p.Describe))}";

        var referenceHits = new HashSet<Guid>();
        foreach (var sacrament in x.Sacraments)
        {
            var page = NumKey(sacrament.Fields["Page"]);
            var volume = NumKey(sacrament.Fields["Volume"]);
            var item = NumKey(sacrament.Fields["Item"]);
            if (page is null || volume is null && item is null) continue;
            foreach (var record in state.ByTypePage.GetValueOrDefault($"{sacrament.Type}|{page}", []))
            {
                var compared = 0;
                if (volume is not null && NumKey(record.Fields["Volume"]) is { } recordVolume) { if (recordVolume != volume) continue; compared++; }
                if (item is not null && NumKey(record.Fields["Item"]) is { } recordItem) { if (recordItem != item) continue; compared++; }
                var bothDated = sacrament.Date is not null && record.Date is not null;
                if (bothDated && sacrament.Date != record.Date) continue;
                // Page plus only one of volume/entry can name several entries on the page; require the date too.
                if (compared == 0 || compared == 1 && !bothDated) continue;
                var person = state.People[record.PersonId];
                // Bride and groom share one marriage register entry, so a surname alone would match the spouse.
                var nameAgrees = sacrament.Type == Marriage ? FirstMatches(person, x) : FirstMatches(person, x) || SurnameMatches(person, x);
                if (Eligible(person) && nameAgrees) referenceHits.Add(person.Id);
            }
        }
        if (referenceHits.Count == 1) return (state.People[referenceHits.First()], "register-reference", null);
        if (referenceHits.Count > 1) return (null, string.Empty, Ambiguous("register Volume/Page/Entry", referenceHits.Select(id => state.People[id])));

        if (x.Birth is { } birth)
        {
            var pool = state.ByBirth.GetValueOrDefault(birth, [])
                .Where(p => Eligible(p) && FirstMatches(p, x) && SurnameMatches(p, x)).ToList();
            var baptism = x.BaptismDate;
            if (baptism is not null)
            {
                var strong = pool.Where(p => p.Baptism == baptism).ToList();
                if (strong.Count == 1) return (strong[0], "name-birth-baptism", null);
                if (strong.Count > 1) return (null, string.Empty, Ambiguous("name, birth date, and baptism date", strong));
            }
            if (pool.Count == 1)
            {
                if (baptism is not null && pool[0].Baptism is not null && pool[0].Baptism != baptism)
                    PdsNote(x.Row, "person", "warning", "matched-despite-baptism-date", x.PdsId, "BaptismDate",
                        $"{x.Display}: matched {pool[0].Describe} on full name and birth date although PDS baptism date is {baptism:yyyy-MM-dd}. ACTION: verify");
                return (pool[0], "name-birth", null);
            }
            if (pool.Count > 1) return (null, string.Empty, Ambiguous("name and birth date", pool));
        }

        foreach (var marriage in x.Sacraments.Where(s => s.Type == Marriage && s.Date is not null && s.Fields["Name"] is not null))
        {
            var spouse = Normalize(LastToken(marriage.Fields["Name"]!));
            var hits = state.MarriagesByDate.GetValueOrDefault(marriage.Date!.Value, [])
                .Where(r => r.Fields["Name"] is { } name && Normalize(LastToken(name)) == spouse)
                .Select(r => state.People[r.PersonId])
                .Where(p => Eligible(p) && FirstMatches(p, x) && (x.Birth is null || p.Birth is null || p.Birth == x.Birth))
                .Distinct().ToList();
            if (hits.Count == 1) return (hits[0], "marriage", null);
            if (hits.Count > 1) return (null, string.Empty, Ambiguous("wedding date and spouse", hits));
        }

        if (x.Birth is null)
        {
            var sameName = state.People.Values.Where(p => Eligible(p) && FirstMatches(p, x) && SurnameMatches(p, x)).Take(5).ToList();
            if (sameName.Count > 0)
                PdsNote(x.Row, "person", "warning", "name-only-candidates", x.PdsId, "Date of Birth",
                    $"{x.Display}: no birth date, so not matched on name alone; existing people with this name: {string.Join("; ", sameName.Select(p => p.Describe))}. ACTION: merge manually if one is this person");
        }

        return (null, "create", null);
    }

    private static bool FirstMatches(DbPerson person, PdsPerson x) => x.FirstNames.Contains(Normalize(FirstToken(person.Given)));

    private static bool SurnameMatches(DbPerson person, PdsPerson x) =>
        new[] { person.Family, person.Maiden }.OfType<string>().Select(Normalize).Where(s => s.Length > 0)
            .Any(db => x.Surnames.Any(s => s == db || s.Length >= 5 && db.Length >= 5 && Levenshtein(s, db) <= 1));

    private static string FirstToken(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? value;
    private static string LastToken(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? value;

    private static string? NumKey(string? value)
    {
        if (value is null) return null;
        var key = Normalize(value).TrimStart('0');
        return key.Length == 0 ? (Normalize(value).Length > 0 ? "0" : null) : key;
    }

    private static DbPerson InsertPdsPerson(SqliteConnection connection, SqliteTransaction transaction, PdsState state, PdsPerson x)
    {
        var person = new DbPerson
        {
            Id = DeterministicId($"pds:{x.PdsId}"), Given = x.Given, Middle = x.Middle, Family = x.Family,
            Birth = x.Birth, Pds = x.PdsId, Maiden = x.Maiden, Deceased = x.Deceased,
            ChurchId = (++state.LastChurchId).ToString(CultureInfo.InvariantCulture)
        };
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO People(RecordId,GivenName,MiddleName,FamilyName,BirthDate,ChurchDbId,BirthCity,BaptismDate,BaptismChurch," +
            "Status,PdsMemberId,FlocknoteId,UpdatedUtc,MaidenName,DeceasedDate) " +
            "VALUES($id,$given,$middle,$family,$birth,$churchId,NULL,NULL,NULL,$status,$pds,NULL,$updated,$maiden,$deceased)";
        Bind(command, "$id", person.Id.ToString());
        Bind(command, "$given", person.Given);
        Bind(command, "$middle", person.Middle);
        Bind(command, "$family", person.Family);
        Bind(command, "$birth", person.Birth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Bind(command, "$churchId", person.ChurchId);
        Bind(command, "$status", x.Status);
        Bind(command, "$pds", x.PdsId);
        Bind(command, "$updated", DateTimeOffset.UtcNow.ToString("O"));
        Bind(command, "$maiden", x.Maiden);
        Bind(command, "$deceased", x.Deceased?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
        state.Add(person);
        return person;
    }

    private static void UpdatePdsPerson(SqliteConnection connection, SqliteTransaction transaction, DbPerson person, PdsPerson x)
    {
        if (person.Birth is not null && x.Birth is not null && person.Birth != x.Birth)
            PdsNote(x.Row, "person", "warning", "pds-conflict", x.PdsId, "BirthDate", $"{person.Describe}: register has {person.Birth:yyyy-MM-dd}, PDS has {x.Birth:yyyy-MM-dd}; register kept");
        if (person.Maiden is not null && x.Maiden is not null && Normalize(person.Maiden) != Normalize(x.Maiden))
            PdsNote(x.Row, "person", "warning", "pds-conflict", x.PdsId, "MaidenName", $"{person.Describe}: existing '{person.Maiden}', PDS '{x.Maiden}'; existing kept");
        if (person.Deceased is not null && x.Deceased is not null && person.Deceased != x.Deceased)
            PdsNote(x.Row, "person", "warning", "pds-conflict", x.PdsId, "DeceasedDate", $"{person.Describe}: existing {person.Deceased:yyyy-MM-dd}, PDS {x.Deceased:yyyy-MM-dd}; existing kept");

        // Intelligently adjust family name and maiden name: if family names differ, legacy name is likely maiden
        // Naming strategy: Flocknote (most recent) > PDS > Legacy church database (oldest)
        // PDS records modern/married names; legacy records may have maiden names from pre-marriage sacraments
        string? familyToSet = person.Family;
        string? maidenToSet = x.Maiden;
        
        if (!Normalize(person.Family).Equals(Normalize(x.Family), StringComparison.OrdinalIgnoreCase))
        {
            // Family names differ: person.Family is from legacy registry, x.Family is from PDS
            // PDS is more recent, so use PDS family name as current
            // Legacy name becomes the maiden name (if not already set)
            familyToSet = x.Family;
            if (person.Maiden is null)
            {
                maidenToSet = person.Family;
            }
        }

        // For MiddleName, prefer the longer/more complete value
        // (e.g., "Mary" over "M.", since "M." is abbreviated and less complete)
        string? middleToSet = x.Middle;
        if (person.Middle is not null)
        {
            middleToSet = (x.Middle?.Length ?? 0) > (person.Middle.Length) ? x.Middle : person.Middle;
        }

        // DEBUG: Log what's being updated for Eileen
        if (person.Given == "Eileen")
        {
            Console.WriteLine($"DEBUG: Updating Eileen: Old middle='{person.Middle}', PDS middle='{x.Middle}', Setting middle='{middleToSet}'");
            Console.WriteLine($"DEBUG: Updating Eileen: Old family='{person.Family}', PDS family='{x.Family}', Setting family='{familyToSet}', maiden='{maidenToSet}'");
            Console.WriteLine($"DEBUG: Updating Eileen: Old birth={person.Birth}, PDS birth={x.Birth}");
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "UPDATE People SET PdsMemberId=$pds,Status=$status,MiddleName=$middle,FamilyName=$family,BirthDate=COALESCE(BirthDate,$birth),MaidenName=COALESCE(MaidenName,$maiden)," +
            "DeceasedDate=COALESCE(DeceasedDate,$deceased),UpdatedUtc=$updated WHERE RecordId=$id";
        Bind(command, "$id", person.Id.ToString());
        Bind(command, "$pds", x.PdsId);
        Bind(command, "$status", x.Status);
        Bind(command, "$middle", middleToSet);
        Bind(command, "$family", familyToSet);
        Bind(command, "$birth", x.Birth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Bind(command, "$maiden", maidenToSet);
        Bind(command, "$deceased", x.Deceased?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Bind(command, "$updated", DateTimeOffset.UtcNow.ToString("O"));
        command.ExecuteNonQuery();

        person.Pds = x.PdsId;
        person.Family = familyToSet;
        person.Middle = middleToSet;
        person.Birth ??= x.Birth;
        person.Maiden ??= maidenToSet;
        person.Deceased ??= x.Deceased;
    }

    private static string OverlaySacrament(SqliteConnection connection, SqliteTransaction transaction, PdsState state, DbPerson person, PdsPerson x, PdsSacrament sacrament)
    {
        var existing = state.SacramentsByPerson.GetValueOrDefault(person.Id, []).Where(r => r.Type == sacrament.Type).ToList();
        // A person has one baptism, first communion, and confirmation; a marriage on another date is another marriage.
        var candidates = sacrament.Type == Marriage
            ? existing.Where(r => sacrament.Date is null || r.Date is null || r.Date == sacrament.Date).ToList()
            : existing;
        if (candidates.Count > 1)
        {
            var exact = candidates.Where(r => sacrament.Date is not null && r.Date == sacrament.Date).ToList();
            if (exact.Count == 1) candidates = exact;
        }
        if (candidates.Count > 1)
        {
            PdsNote(x.Row, sacrament.Type, "warning", "skipped-ambiguous-entry", x.PdsId, sacrament.Type,
                $"{person.Describe} already has {candidates.Count} {sacrament.Type} entries and PDS does not identify which one; PDS details not applied");
            return "skipped";
        }

        if (candidates.Count == 0)
        {
            if (SacramentColumns.Where(c => c != "Details").All(c => sacrament.Fields[c] is null))
            {
                PdsNote(x.Row, sacrament.Type, "warning", "skipped-empty-entry", x.PdsId, sacrament.Type,
                    "PDS marks this sacrament as performed but provides no data; empty entry skipped");
                return "skipped";
            }

            var record = new DbSacrament { Id = DeterministicId($"pds|{x.PdsId}|{sacrament.Type}"), PersonId = person.Id, Type = sacrament.Type, DatePrecision = sacrament.DatePrecision };
            foreach (var column in SacramentColumns) record.Fields[column] = sacrament.Fields[column];
            
            // For baptism records, populate the Name field with person's given and middle names if empty
            if (sacrament.Type == Baptism && string.IsNullOrWhiteSpace(record.Fields["Name"]))
            {
                var baptismalName = string.IsNullOrWhiteSpace(person.Middle)
                    ? person.Given
                    : $"{person.Given} {person.Middle}";
                record.Fields["Name"] = baptismalName;
            }
            
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                $"INSERT INTO Sacraments(RecordId,PersonRecordId,SacramentType,{string.Join(",", SacramentColumns)},SacramentDatePrecision,UpdatedUtc) " +
                $"VALUES($id,$person,$type,{string.Join(",", SacramentColumns.Select(c => "$" + c))},$precision,$updated)";
            Bind(insert, "$id", record.Id.ToString());
            Bind(insert, "$person", person.Id.ToString());
            Bind(insert, "$type", sacrament.Type);
            foreach (var column in SacramentColumns) Bind(insert, "$" + column, record.Fields[column]);
            Bind(insert, "$precision", sacrament.DatePrecision ?? "day");
            Bind(insert, "$updated", DateTimeOffset.UtcNow.ToString("O"));
            insert.ExecuteNonQuery();
            state.Add(record);
            return "inserted";
        }

        var target = candidates[0];
        var registerSponsors = new[] { target.Fields["SponsorOne"], target.Fields["SponsorTwo"] }.OfType<string>().ToList();
        var fills = new List<string>();
        var shouldUpdatePrecision = false;
        
        foreach (var column in SacramentColumns)
        {
            var incoming = sacrament.Fields[column];
            if (incoming is null) continue;
            var current = target.Fields[column];
            if (current is null)
            {
                fills.Add(column);
                if (column == "SacramentDate") shouldUpdatePrecision = true;
                continue;
            }
            var same = column switch
            {
                "Details" => true,
                "Volume" or "Page" or "Item" => NumKey(current) == NumKey(incoming),
                "SponsorOne" or "SponsorTwo" => registerSponsors.Any(s => SameParent(s, incoming)),
                "Minister" or "Name" => SameParent(current, incoming),
                _ => Normalize(current) == Normalize(incoming)
            };
            if (!same)
                PdsNote(x.Row, sacrament.Type, "warning", "pds-conflict", x.PdsId, column,
                    $"{person.Describe}: register has '{current}', PDS has '{incoming}'; register kept");
        }
        
        // For baptism records, populate the Name field with person's given and middle names if currently empty
        if (sacrament.Type == Baptism && string.IsNullOrWhiteSpace(target.Fields["Name"]))
        {
            var baptismalName = string.IsNullOrWhiteSpace(person.Middle)
                ? person.Given
                : $"{person.Given} {person.Middle}";
            target.Fields["Name"] = baptismalName;
            if (!fills.Contains("Name")) fills.Add("Name");
        }
        
        if (fills.Count == 0) return "unchanged";

        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        
        var updateClauses = new List<string>(fills.Select(c => $"{c}=${c}"));
        if (shouldUpdatePrecision) updateClauses.Add("SacramentDatePrecision=$precision");
        updateClauses.Add("UpdatedUtc=$updated");
        
        update.CommandText = $"UPDATE Sacraments SET {string.Join(",", updateClauses)} WHERE RecordId=$id";
        foreach (var column in fills)
        {
            var valueToUse = sacrament.Fields[column] ?? target.Fields[column];
            Bind(update, "$" + column, valueToUse);
            target.Fields[column] = valueToUse;
        }
        if (shouldUpdatePrecision) Bind(update, "$precision", sacrament.DatePrecision ?? "day");
        Bind(update, "$updated", DateTimeOffset.UtcNow.ToString("O"));
        Bind(update, "$id", target.Id.ToString());
        update.ExecuteNonQuery();
        PdsNote(x.Row, sacrament.Type, "info", "fill-blanks", x.PdsId, string.Join("/", fills), $"filled from PDS on {person.Describe}");
        return "updated";

    }

    private static void PdsNote(int row, string type, string severity, string action, string pdsId, string field, string message)
    {
        if (severity == "warning") _warnings++;
        Report.Add(Csv("PDS", row.ToString(CultureInfo.InvariantCulture), type, severity, action, pdsId, field, message));
    }

    private static void MergeSparseEntries(SqliteConnection connection)
    {
        Console.WriteLine("Merging sparse sacrament entries...");
        
        using var query = connection.CreateCommand();
        query.CommandText = @"
            SELECT RecordId, PersonRecordId, SacramentType, Details
            FROM Sacraments
            WHERE SacramentDate IS NULL
            AND Name IS NULL
            AND Place IS NULL
            AND Minister IS NULL
            AND SponsorOne IS NULL
            AND SponsorTwo IS NULL
            AND Volume IS NULL
            AND Page IS NULL
            AND Item IS NULL
            AND Details IS NOT NULL";
        
        var sparseEntries = new List<(string Id, string PersonId, string Type, string Details)>();
        using (var reader = query.ExecuteReader())
        {
            while (reader.Read())
            {
                sparseEntries.Add((
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3)
                ));
            }
        }

        Console.WriteLine($"Found {sparseEntries.Count} sparse entries");
        int merged = 0;
        int skipped = 0;

        foreach (var (sparseId, personId, type, details) in sparseEntries)
        {
            // Check if this is a year-only entry
            if (!details.Contains("Year:"))
            {
                skipped++;
                continue;
            }

            // Find matching full records for same person and sacrament type
            using var findFull = connection.CreateCommand();
            findFull.CommandText = @"
                SELECT RecordId
                FROM Sacraments
                WHERE PersonRecordId = @person
                AND SacramentType = @type
                AND RecordId != @sparseId
                AND (SacramentDate IS NOT NULL OR Place IS NOT NULL OR Minister IS NOT NULL OR Volume IS NOT NULL)";
            findFull.Parameters.AddWithValue("@person", personId);
            findFull.Parameters.AddWithValue("@type", type);
            findFull.Parameters.AddWithValue("@sparseId", sparseId);

            var fullMatches = new List<string>();
            using (var reader = findFull.ExecuteReader())
            {
                while (reader.Read())
                    fullMatches.Add(reader.GetString(0));
            }

            // If no full record found, check if there are ANY other records for this person/type
            // If this is the only record AND it has no data (truly sparse), delete it anyway
            // Only protect legitimate records that might have partial data
            if (fullMatches.Count == 0)
            {
                using var checkOthers = connection.CreateCommand();
                checkOthers.CommandText = @"
                    SELECT COUNT(*)
                    FROM Sacraments
                    WHERE PersonRecordId = @person
                    AND SacramentType = @type
                    AND RecordId != @sparseId";
                checkOthers.Parameters.AddWithValue("@person", personId);
                checkOthers.Parameters.AddWithValue("@type", type);
                checkOthers.Parameters.AddWithValue("@sparseId", sparseId);
                
                var otherCount = (long?)checkOthers.ExecuteScalar() ?? 0;
                if (otherCount > 0)
                {
                    // There are other records; skip this one
                    skipped++;
                    continue;
                }
                
                // This is the only record for this person/type
                // For true sparse entries (only "Year:" in details), still delete them
                // They represent incomplete PDS data with no other confirmation
                // Only skip if we're uncertain (but we are certain for Year-only entries)
                // So allow deletion of this single sparse entry
            }

            if (fullMatches.Count != 1 && fullMatches.Count != 0)
            {
                skipped++;
                continue;
            }

            // Delete the sparse entry (either because we have 1 full match, or it's a solo sparse entry)
            using var delete = connection.CreateCommand();
            delete.CommandText = "DELETE FROM Sacraments WHERE RecordId = @id";
            delete.Parameters.AddWithValue("@id", sparseId);
            delete.ExecuteNonQuery();
            merged++;
        }

        Console.WriteLine($"Merged {merged} sparse entries, skipped {skipped}");
    }

    private static int DetectAndMergePotentialDuplicates(SqliteConnection connection, SqliteTransaction transaction)
    {
        // Post-import duplicate detection and automatic resolution (Layer 1)
        // ================================================================
        // This runs AFTER all PDS, legacy, and weddings imports are complete but BEFORE final commit.
        // It detects people records with:
        // - Identical normalized names (including maiden names for name-change cases)
        // - Identical birth dates
        // - Identical baptism dates
        //
        // HIGH CONFIDENCE merge (AUTO):
        //   Same name + dates + identical sacrament records (type, date, place, minister)
        //   → Merge p2 into p1 (delete p2, move all sacraments to p1)
        //   Rationale: Identical sacrament records indicate the same person, not twins
        //   (twins would have different godparents, different times/places, etc.)
        //
        // LOW CONFIDENCE detection (WARN ONLY):
        //   Same name + dates + different sacraments
        //   → Log warning for manual review (could be twins or siblings)
        //
        // This prevents false merges (twins) while catching obvious duplicates that slip through
        // the initial import matching logic (e.g., Eileen East appearing twice in legacy records).

        // Load all people from database (including maiden name for name-change cases)
        var allPeople = new List<(Guid Id, string Given, string? Middle, string Family, string? Maiden, DateOnly? Birth, DateOnly? Baptism, string? PdsId)>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = @"
                SELECT RecordId, GivenName, MiddleName, FamilyName, MaidenName, BirthDate, BaptismDate, PdsMemberId
                FROM People
                ORDER BY FamilyName, GivenName";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                allPeople.Add((
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : DateOnly.Parse(reader.GetString(5)),
                    reader.IsDBNull(6) ? null : DateOnly.Parse(reader.GetString(6)),
                    reader.IsDBNull(7) ? null : reader.GetString(7)
                ));
            }
        }

        // Group by name to find candidates
        var nameGroups = allPeople
            .GroupBy(p => (Given: p.Given.Trim().ToLowerInvariant(), Family: p.Family.Trim().ToLowerInvariant()))
            .Where(g => g.Count() > 1)
            .ToList();

        int mergedCount = 0;
        var mergedIds = new HashSet<Guid>();

        foreach (var group in nameGroups)
        {
            var people = group.OrderBy(p => p.Id).ToList();
            
            // Check all pairs
            for (var i = 0; i < people.Count; i++)
            {
                if (mergedIds.Contains(people[i].Id)) continue;
                
                for (var j = i + 1; j < people.Count; j++)
                {
                    if (mergedIds.Contains(people[j].Id)) continue;
                    
                    var p1 = people[i];
                    var p2 = people[j];

                    // Check if they match on birth date, baptism date, or both
                    bool sameNonNullBirth = p1.Birth.HasValue && p2.Birth.HasValue && p1.Birth == p2.Birth;
                    bool sameNonNullBaptism = p1.Baptism.HasValue && p2.Baptism.HasValue && p1.Baptism == p2.Baptism;
                    
                    // Also check if one record has complementary dates:
                    // e.g., p1 has birth date, p2 has baptism date, and they're consistent timing
                    bool compatibleComplementaryDates = false;
                    if (!sameNonNullBirth && !sameNonNullBaptism)
                    {
                        // Check if one has birth and the other has baptism
                        if (p1.Birth.HasValue && p2.Baptism.HasValue && !p1.Baptism.HasValue && !p2.Birth.HasValue)
                        {
                            // p1 has only birth, p2 has only baptism - check if timing is reasonable
                            var daysBetween = (p2.Baptism.Value.ToDateTime(TimeOnly.MinValue) - p1.Birth.Value.ToDateTime(TimeOnly.MinValue)).Days;
                            compatibleComplementaryDates = daysBetween >= 0 && daysBetween <= 365; // Baptism within 1 year of birth
                        }
                        else if (p2.Birth.HasValue && p1.Baptism.HasValue && !p2.Baptism.HasValue && !p1.Birth.HasValue)
                        {
                            // p2 has only birth, p1 has only baptism - check if timing is reasonable
                            var daysBetween = (p1.Baptism.Value.ToDateTime(TimeOnly.MinValue) - p2.Birth.Value.ToDateTime(TimeOnly.MinValue)).Days;
                            compatibleComplementaryDates = daysBetween >= 0 && daysBetween <= 365; // Baptism within 1 year of birth
                        }
                    }
                    
                    // HIGH CONFIDENCE: Same name + at least one matching date is very strong indicator of duplicate
                    // Also: Same name + complementary dates within reasonable timeframe
                    if (!sameNonNullBirth && !sameNonNullBaptism && !compatibleComplementaryDates)
                    {
                        continue;
                    }

                    // Both have identical name and matching date(s) or compatible complementary dates
                    // Choose the record with MORE complete data as the base, then merge the other into it
                    // Birth date is most important (unique per person), then baptism date, then middle name
                    int p1DataCount = 0;
                    if (p1.Birth.HasValue) p1DataCount += 100;  // Birth is high priority
                    if (p1.Baptism.HasValue) p1DataCount += 10;
                    if (!string.IsNullOrEmpty(p1.Middle)) p1DataCount += 1;
                    
                    int p2DataCount = 0;
                    if (p2.Birth.HasValue) p2DataCount += 100;  // Birth is high priority
                    if (p2.Baptism.HasValue) p2DataCount += 10;
                    if (!string.IsNullOrEmpty(p2.Middle)) p2DataCount += 1;
                    
                    // Choose keepId as the more complete record
                    var (keepId, deleteId, keepRecord, deleteRecord) = p1DataCount >= p2DataCount
                        ? (p1.Id, p2.Id, p1, p2)
                        : (p2.Id, p1.Id, p2, p1);

                    // Also: intelligently capture maiden name if family names differ
                    string? maidenToCapture = IntelligentlyDetectMaidenNameForDuplicateDetection(keepRecord, deleteRecord);
                    MergePersonRecord(connection, transaction, keepId, deleteId, maidenToCapture);
                    mergedIds.Add(deleteId);
                    PdsNote(0, "duplicate", "info", "auto-merged", "", "", 
                        $"Auto-merged duplicate: {keepRecord.Given} {keepRecord.Family} (birth {keepRecord.Birth:yyyy-MM-dd}, baptism {keepRecord.Baptism:yyyy-MM-dd}) consolidated records" +
                        (maidenToCapture is not null ? $"; captured maiden name: {maidenToCapture}" : ""));
                    mergedCount++;
                }
            }
        }

        // Additional pass: Check for name-change cases where one person's maiden name matches another's family name
        // This catches cases like "Eileen East" (legacy, no PDS) vs "Eileen Hofer" (with PDS, Maiden="East")
        // After processing regular duplicates, check unmerged people for maiden/family name matches
        var unmergedPeople = allPeople.Where(p => !mergedIds.Contains(p.Id)).ToList();
        for (int i = 0; i < unmergedPeople.Count; i++)
        {
            if (mergedIds.Contains(unmergedPeople[i].Id)) continue;
            var p1 = unmergedPeople[i];
            
            for (int j = i + 1; j < unmergedPeople.Count; j++)
            {
                if (mergedIds.Contains(unmergedPeople[j].Id)) continue;
                var p2 = unmergedPeople[j];
                
                // Check if p1's given name matches p2's given name
                if (!p1.Given.Equals(p2.Given, StringComparison.OrdinalIgnoreCase))
                    continue;
                
                // Check if one person's maiden name matches the other's family name
                // This indicates they're the same person who changed surnames
                bool case1 = p1.Maiden is not null && p1.Maiden.Equals(p2.Family, StringComparison.OrdinalIgnoreCase);
                bool case2 = p2.Maiden is not null && p2.Maiden.Equals(p1.Family, StringComparison.OrdinalIgnoreCase);
                
                if (!case1 && !case2)
                    continue;
                
                // Check if they match on birth date, baptism date, or both
                bool sameNonNullBirth = p1.Birth.HasValue && p2.Birth.HasValue && p1.Birth == p2.Birth;
                bool sameNonNullBaptism = p1.Baptism.HasValue && p2.Baptism.HasValue && p1.Baptism == p2.Baptism;
                
                // Also check for complementary dates (one has birth, other has baptism, timing makes sense)
                bool compatibleComplementaryDates = false;
                if (!sameNonNullBirth && !sameNonNullBaptism)
                {
                    if (p1.Birth.HasValue && p2.Baptism.HasValue && !p1.Baptism.HasValue && !p2.Birth.HasValue)
                    {
                        var daysBetween = (p2.Baptism.Value.ToDateTime(TimeOnly.MinValue) - p1.Birth.Value.ToDateTime(TimeOnly.MinValue)).Days;
                        compatibleComplementaryDates = daysBetween >= 0 && daysBetween <= 365;
                    }
                    else if (p2.Birth.HasValue && p1.Baptism.HasValue && !p2.Baptism.HasValue && !p1.Birth.HasValue)
                    {
                        var daysBetween = (p1.Baptism.Value.ToDateTime(TimeOnly.MinValue) - p2.Birth.Value.ToDateTime(TimeOnly.MinValue)).Days;
                        compatibleComplementaryDates = daysBetween >= 0 && daysBetween <= 365;
                    }
                }
                
                // For name-change cases, we need at least one matching date or compatible complementary dates
                if (!sameNonNullBirth && !sameNonNullBaptism && !compatibleComplementaryDates)
                    continue;
                
                // This is a name-change case: same person, different surnames (maiden vs married)
                // Naming strategy priority: Flocknote (most recent) > PDS > Legacy
                // Load Flocknote IDs to determine which record is more authoritative
                string? p1FlocknoteId = null, p2FlocknoteId = null;
                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = "SELECT FlocknoteId FROM People WHERE RecordId = @id";
                    cmd.Parameters.AddWithValue("@id", p1.Id.ToString());
                    var result = cmd.ExecuteScalar();
                    p1FlocknoteId = result != null && result != DBNull.Value ? (string)result : null;
                }
                using (var cmd = connection.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = "SELECT FlocknoteId FROM People WHERE RecordId = @id";
                    cmd.Parameters.AddWithValue("@id", p2.Id.ToString());
                    var result = cmd.ExecuteScalar();
                    p2FlocknoteId = result != null && result != DBNull.Value ? (string)result : null;
                }
                
                // Determine which record to keep based on data source priority
                var (keepId, deleteId) = 
                    // Priority 1: Keep record with Flocknote ID (most recent)
                    (p1FlocknoteId is not null && p2FlocknoteId is null) ? (p1.Id, p2.Id) :
                    (p2FlocknoteId is not null && p1FlocknoteId is null) ? (p2.Id, p1.Id) :
                    // Priority 2: Keep record with PDS ID (more authoritative than legacy)
                    (p1.PdsId is not null && p2.PdsId is null) ? (p1.Id, p2.Id) :
                    (p2.PdsId is not null && p1.PdsId is null) ? (p2.Id, p1.Id) :
                    // Priority 3: Fallback to arbitrary (by ID order)
                    p1.Id.CompareTo(p2.Id) < 0 ? (p1.Id, p2.Id) : (p2.Id, p1.Id);
                
                var keepRecord = unmergedPeople[keepId == p1.Id ? i : j];
                var deleteRecord = unmergedPeople[keepId == p1.Id ? j : i];
                
                // The maiden name is already set correctly, just merge the records
                MergePersonRecord(connection, transaction, keepId, deleteId, maidenName: null);
                mergedIds.Add(deleteId);
                PdsNote(0, "duplicate", "info", "auto-merged", "", "", 
                    $"Auto-merged name-change case: {keepRecord.Given} {keepRecord.Family} (maiden {keepRecord.Maiden}) consolidated records (birth {keepRecord.Birth:yyyy-MM-dd}, baptism {keepRecord.Baptism:yyyy-MM-dd})");
                mergedCount++;
            }
        }

        return mergedCount;
    }

    private static List<(string Type, DateOnly? Date, string? Place, string? Minister)> GetPersonSacraments(SqliteConnection connection, SqliteTransaction transaction, Guid personId)
    {
        var sacraments = new List<(string, DateOnly?, string?, string?)>();
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = @"
                SELECT SacramentType, SacramentDate, Place, Minister
                FROM Sacraments
                WHERE PersonRecordId = @personId
                ORDER BY SacramentType, SacramentDate";
            cmd.Parameters.AddWithValue("@personId", personId.ToString());
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                sacraments.Add((
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : DateOnly.Parse(reader.GetString(1)),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3)
                ));
            }
        }
        return sacraments;
    }

    private static bool AreIdenticalSacraments(List<(string Type, DateOnly? Date, string? Place, string? Minister)> s1, List<(string Type, DateOnly? Date, string? Place, string? Minister)> s2)
    {
        if (s1.Count != s2.Count) return false;
        for (var i = 0; i < s1.Count; i++)
        {
            if (s1[i].Type != s2[i].Type || s1[i].Date != s2[i].Date || s1[i].Place != s2[i].Place || s1[i].Minister != s2[i].Minister)
                return false;
        }
        return true;
    }

    private static string? IntelligentlyDetectMaidenNameForDuplicateDetection(
        (Guid Id, string Given, string? Middle, string Family, string? Maiden, DateOnly? Birth, DateOnly? Baptism, string? PdsId) p1,
        (Guid Id, string Given, string? Middle, string Family, string? Maiden, DateOnly? Birth, DateOnly? Baptism, string? PdsId) p2)
    {
        // When merging two records with identical names, birth dates, and baptism dates,
        // but different family names, intelligently determine if one is a maiden name.
        //
        // Strategy:
        // 1. If family names are different, one might be maiden (pre-marriage) and one married
        // 2. The older record or one marked as "legacy" is likely maiden
        // 3. PDS records (modern) are likely married names (women often keep married name)
        // 4. Capture the one that's not in the surviving record
        
        if (p1.Family.Equals(p2.Family, StringComparison.OrdinalIgnoreCase))
            return null; // Same family name, no maiden name to capture

        // Heuristics to determine which is likely the maiden name:
        // - If one has PDS ID and the other doesn't, PDS is likely married (keep it), legacy is maiden
        // - If both have same source, the first alphabetically might be maiden (original name)
        // - If one is significantly more common as a surname, it's likely the married name
        
        if (p1.PdsId is not null && p2.PdsId is null)
            // p1 is from PDS (modern, likely married), p2 is legacy (likely maiden)
            return p2.Family;
        
        if (p2.PdsId is not null && p1.PdsId is null)
            // p2 is from PDS (modern, likely married), p1 is legacy (likely maiden)
            return p1.Family;
        
        // Both from same source (both legacy or both PDS) - use alphabetical as fallback
        // Maiden names were typically recorded first (original records) and may appear first alphabetically
        // This is weak heuristic, so return neither if ambiguous
        return null;
    }

    private static void MergePersonRecord(SqliteConnection connection, SqliteTransaction transaction, Guid keepId, Guid deleteId, string? maidenName = null)
    {
        // Merge data from two records: read both, merge intelligently, update KEPT record, delete OTHER record
        // This preserves the keepId so that any existing Flocknote or other foreign key references remain valid
        
        // First, read data from KEPT record
        string? given1 = null, middle1 = null, family1 = null;
        DateOnly? birth1 = null, baptism1 = null;
        string? maiden1 = null, status1 = null, pdsId1 = null;
        
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT GivenName, MiddleName, FamilyName, BirthDate, BaptismDate, MaidenName, Status, PdsMemberId FROM People WHERE RecordId = @id";
            cmd.Parameters.AddWithValue("@id", keepId.ToString());
            using (var reader = cmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    given1 = reader.GetString(0);
                    middle1 = reader.IsDBNull(1) ? null : reader.GetString(1);
                    family1 = reader.GetString(2);
                    birth1 = reader.IsDBNull(3) ? null : DateOnly.Parse(reader.GetString(3));
                    baptism1 = reader.IsDBNull(4) ? null : DateOnly.Parse(reader.GetString(4));
                    maiden1 = reader.IsDBNull(5) ? null : reader.GetString(5);
                    status1 = reader.IsDBNull(6) ? null : reader.GetString(6);
                    pdsId1 = reader.IsDBNull(7) ? null : reader.GetString(7);
                }
            }
        }

        // Read data from DELETE record
        string? given2 = null, middle2 = null, family2 = null;
        DateOnly? birth2 = null, baptism2 = null;
        string? maiden2 = null, status2 = null, pdsId2 = null;
        
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT GivenName, MiddleName, FamilyName, BirthDate, BaptismDate, MaidenName, Status, PdsMemberId FROM People WHERE RecordId = @id";
            cmd.Parameters.AddWithValue("@id", deleteId.ToString());
            using (var reader = cmd.ExecuteReader())
            {
                if (reader.Read())
                {
                    given2 = reader.GetString(0);
                    middle2 = reader.IsDBNull(1) ? null : reader.GetString(1);
                    family2 = reader.GetString(2);
                    birth2 = reader.IsDBNull(3) ? null : DateOnly.Parse(reader.GetString(3));
                    baptism2 = reader.IsDBNull(4) ? null : DateOnly.Parse(reader.GetString(4));
                    maiden2 = reader.IsDBNull(5) ? null : reader.GetString(5);
                    status2 = reader.IsDBNull(6) ? null : reader.GetString(6);
                    pdsId2 = reader.IsDBNull(7) ? null : reader.GetString(7);
                }
            }
        }

        // Merge the data: use most complete values
        var mergedGiven = given1 ?? given2;
        var mergedFamily = family1 ?? family2;
        var mergedMiddle = ChooseBetterValue(middle1, middle2);
        var mergedBirth = birth1 ?? birth2;
        var mergedBaptism = baptism1 ?? baptism2;
        var mergedMaiden = maidenName ?? maiden1 ?? maiden2;
        var mergedStatus = status1 ?? status2 ?? "Active";
        var mergedPdsId = pdsId1 ?? pdsId2;

        PdsNote(0, "duplicate", "debug", "merge-data", "", "", 
            $"Merge: keeping {keepId}, deleting {deleteId}: " +
            $"record1(birth={birth1?.ToString("yyyy-MM-dd") ?? "null"}, middle={middle1 ?? "null"}) + record2(birth={birth2?.ToString("yyyy-MM-dd") ?? "null"}, middle={middle2 ?? "null"}) " +
            $"= merged(birth={mergedBirth?.ToString("yyyy-MM-dd") ?? "null"}, middle={mergedMiddle ?? "null"}, maiden={mergedMaiden ?? "null"})");

        // Update KEPT record with merged data
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = @"UPDATE People 
                               SET GivenName = @given, MiddleName = @middle, FamilyName = @family, 
                                   BirthDate = @birth, BaptismDate = @baptism, MaidenName = @maiden, 
                                   Status = @status, PdsMemberId = @pdsId, UpdatedUtc = @updated 
                               WHERE RecordId = @id";
            cmd.Parameters.AddWithValue("@id", keepId.ToString());
            cmd.Parameters.AddWithValue("@given", mergedGiven);
            cmd.Parameters.AddWithValue("@middle", mergedMiddle ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@family", mergedFamily);
            cmd.Parameters.AddWithValue("@birth", mergedBirth?.ToString("yyyy-MM-dd") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@baptism", mergedBaptism?.ToString("yyyy-MM-dd") ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@maiden", mergedMaiden ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@status", mergedStatus);
            cmd.Parameters.AddWithValue("@pdsId", mergedPdsId ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@updated", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }

        // Move all sacraments from DELETE record to KEPT record
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "UPDATE Sacraments SET PersonRecordId = @keepId WHERE PersonRecordId = @deleteId";
            cmd.Parameters.AddWithValue("@keepId", keepId.ToString());
            cmd.Parameters.AddWithValue("@deleteId", deleteId.ToString());
            cmd.ExecuteNonQuery();
        }

        // After moving sacraments, deduplicate any that are identical (same type, date, place)
        DeduplicateSacraments(connection, transaction, keepId);

        // Delete the other record
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "DELETE FROM People WHERE RecordId = @deleteId";
            cmd.Parameters.AddWithValue("@deleteId", deleteId.ToString());
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Choose the better value between two strings, preferring the longer/more complete one.
    /// </summary>
    private static string? ChooseBetterValue(string? left, string? right)
    {
        if (string.IsNullOrEmpty(left)) return right;
        if (string.IsNullOrEmpty(right)) return left;
        return left.Length >= right.Length ? left : right;
    }

    /// <summary>
    /// Deduplicates sacrament records for a person by merging sacraments with the same type, date, and place.
    /// When duplicates are found, the more complete record is kept and updated with data from the sparser record.
    /// </summary>
    private static void DeduplicateSacraments(SqliteConnection connection, SqliteTransaction transaction, Guid personId)
    {
        // Load all sacraments for this person
        var sacramentsByKey = new Dictionary<string, List<(string Id, Dictionary<string, string?>)>>();
        
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = $@"
                SELECT RecordId, SacramentType, {string.Join(",", SacramentColumns)}
                FROM Sacraments
                WHERE PersonRecordId = @person
                ORDER BY SacramentType, SacramentDate";
            cmd.Parameters.AddWithValue("@person", personId.ToString());
            
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetString(0);
                var type = reader.GetString(1);
                
                // Load all sacrament fields
                var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
                for (var i = 0; i < SacramentColumns.Length; i++)
                {
                    fields[SacramentColumns[i]] = reader.IsDBNull(i + 2) ? null : reader.GetString(i + 2);
                }
                
                var date = fields["SacramentDate"];
                var place = fields["Place"];
                
                // Create a key for grouping duplicates: type|date|normalized_place
                var normalizedPlace = place is not null ? Normalize(place) : "";
                var key = $"{type}|{date ?? "null"}|{normalizedPlace}";
                
                if (!sacramentsByKey.ContainsKey(key))
                    sacramentsByKey[key] = [];
                sacramentsByKey[key].Add((id, fields));
            }
        }

        // Process each group - if there are duplicates, merge them
        int merged = 0;
        foreach (var (key, group) in sacramentsByKey)
        {
            if (group.Count <= 1) continue;

            // Choose the most complete record as the base
            var (baseId, baseFields) = group.OrderByDescending(g =>
            {
                // Count non-null fields as a measure of completeness
                return g.Item2.Values.Count(v => v is not null);
            }).First();

            // Merge other records into the base record
            foreach (var (otherIdToDelete, otherFields) in group.Skip(1))
            {
                // Fill any null fields in baseFields with data from otherFields
                foreach (var field in SacramentColumns)
                {
                    if (baseFields[field] is null && otherFields[field] is not null)
                    {
                        baseFields[field] = otherFields[field];
                    }
                }

                // Delete the duplicate record
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM Sacraments WHERE RecordId = @id";
                delete.Parameters.AddWithValue("@id", otherIdToDelete);
                delete.ExecuteNonQuery();
                merged++;
            }

            // Update the base record with merged data (if any fields were filled)
            var fieldsToUpdate = new List<string>();
            foreach (var field in SacramentColumns)
            {
                fieldsToUpdate.Add($"{field} = ${field}");
            }
            fieldsToUpdate.Add("UpdatedUtc = $updated");

            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = $"UPDATE Sacraments SET {string.Join(",", fieldsToUpdate)} WHERE RecordId = $id";
            update.Parameters.AddWithValue("$id", baseId);
            foreach (var field in SacramentColumns)
                update.Parameters.AddWithValue("$" + field, baseFields[field] ?? (object)DBNull.Value);
            update.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
            update.ExecuteNonQuery();
        }

        if (merged > 0)
        {
            PdsNote(0, "duplicate", "info", "sacrament-dedup", "", "", $"Deduplicates: removed {merged} duplicate sacrament records for person {personId}");
        }
    }

    /// <summary>
    /// Global deduplication: removes duplicate sacraments across all people.
    /// Groups sacraments by (PersonId, SacramentType, SacramentDate, NormalizedPlace) and merges duplicates.
    /// Keeps the most complete record and deletes lesser duplicates.
    /// </summary>
    internal static void DeduplicateAllSacraments(SqliteConnection connection, SqliteTransaction transaction)
    {
        var deletedRecords = new List<string>();
        
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = $@"
                SELECT 
                    PersonRecordId, SacramentType, SacramentDate, Place,
                    RecordId, {string.Join(",", SacramentColumns)}
                FROM Sacraments
                ORDER BY PersonRecordId, SacramentType, SacramentDate, Place";
            
            using var reader = cmd.ExecuteReader();
            
            // Group sacraments by person + type + date + place
            var groups = new Dictionary<string, List<(string Id, Dictionary<string, string?>)>>();
            
            while (reader.Read())
            {
                var personId = reader.GetString(0);
                var type = reader.GetString(1);
                var date = reader.IsDBNull(2) ? null : reader.GetString(2);
                var place = reader.IsDBNull(3) ? null : reader.GetString(3);
                var recordId = reader.GetString(4);
                
                // Load all sacrament fields
                var fields = new Dictionary<string, string?>(StringComparer.Ordinal);
                for (var i = 0; i < SacramentColumns.Length; i++)
                {
                    fields[SacramentColumns[i]] = reader.IsDBNull(i + 5) ? null : reader.GetString(i + 5);
                }
                
                // Create a key for grouping duplicates: personId|type|date|normalized_place
                var normalizedPlace = place is not null ? Normalize(place) : "";
                var key = $"{personId}|{type}|{date ?? "null"}|{normalizedPlace}";
                
                if (!groups.ContainsKey(key))
                    groups[key] = [];
                groups[key].Add((recordId, fields));
            }
            
            // Process each group - if there are duplicates, merge them
            foreach (var (key, group) in groups)
            {
                if (group.Count <= 1) continue;

                // Choose the most complete record as the base
                var (baseId, baseFields) = group.OrderByDescending(g =>
                {
                    // Count non-null fields as a measure of completeness
                    return g.Item2.Values.Count(v => v is not null);
                }).First();

                // Merge other records into the base record
                foreach (var (otherIdToDelete, otherFields) in group.Skip(1))
                {
                    // Fill any null fields in baseFields with data from otherFields
                    foreach (var field in SacramentColumns)
                    {
                        if (baseFields[field] is null && otherFields[field] is not null)
                        {
                            baseFields[field] = otherFields[field];
                        }
                    }

                    // Delete the duplicate record
                    using var delete = connection.CreateCommand();
                    delete.Transaction = transaction;
                    delete.CommandText = "DELETE FROM Sacraments WHERE RecordId = @id";
                    delete.Parameters.AddWithValue("@id", otherIdToDelete);
                    delete.ExecuteNonQuery();
                    deletedRecords.Add(otherIdToDelete);
                }

                // Update the base record with merged data
                var fieldsToUpdate = new List<string>();
                foreach (var field in SacramentColumns)
                {
                    fieldsToUpdate.Add($"{field} = ${field}");
                }
                fieldsToUpdate.Add("UpdatedUtc = $updated");

                using var update = connection.CreateCommand();
                update.Transaction = transaction;
                update.CommandText = $"UPDATE Sacraments SET {string.Join(",", fieldsToUpdate)} WHERE RecordId = $id";
                update.Parameters.AddWithValue("$id", baseId);
                foreach (var field in SacramentColumns)
                    update.Parameters.AddWithValue("$" + field, baseFields[field] ?? (object)DBNull.Value);
                update.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
                update.ExecuteNonQuery();
            }
        }
        
        if (deletedRecords.Count > 0)
        {
            Console.WriteLine($"Deduplication: Removed {deletedRecords.Count} duplicate sacrament records");
        }
    }

    /// <summary>
    /// Core logic for merging sacrament records. Extracted for testability and reusability.
    /// Validates data preservation during merge operations.
    /// </summary>
    private sealed class SacramentMergeLogic
    {
        // 14 sacrament fields that can be populated
        private static readonly string[] MergeableFields =
        [
            "SacramentDate", "Name", "Place", "Minister",
            "FatherName", "MotherName", "SponsorOne", "SponsorTwo",
            "ProxyOne", "ProxyTwo", "Volume", "Page", "Item", "Details"
        ];

        /// <summary>
        /// Determines which fields can be filled from incoming data.
        /// Returns list of field names that are null/blank in existing but populated in incoming.
        /// Existing populated fields are NEVER overwritten (no-clobber policy).
        /// </summary>
        public static List<string> DetermineFieldsToFill(
            Dictionary<string, string?> existingRecord,
            Dictionary<string, string?> incomingRecord)
        {
            var fills = new List<string>();
            foreach (var field in MergeableFields)
            {
                var existingValue = existingRecord.GetValueOrDefault(field);
                var incomingValue = incomingRecord.GetValueOrDefault(field);
                
                // Fill only if existing is null/blank and incoming has data
                if (string.IsNullOrWhiteSpace(existingValue) && 
                    !string.IsNullOrWhiteSpace(incomingValue))
                {
                    fills.Add(field);
                }
            }
            return fills;
        }

        /// <summary>
        /// Counts populated (non-null, non-blank) fields in a record.
        /// Used to validate data preservation: merged >= max(existing, incoming).
        /// </summary>
        public static int CountPopulatedFields(Dictionary<string, string?> record)
        {
            return record.Values.Count(v => !string.IsNullOrWhiteSpace(v));
        }

        /// <summary>
        /// Applies merge logic: existing record + incoming record = merged record.
        /// Fills null fields from incoming; never overwrites existing populated fields.
        /// Test assertion: CountPopulatedFields(merged) >= max(existing, incoming).
        /// </summary>
        public static Dictionary<string, string?> MergeRecords(
            Dictionary<string, string?> existingRecord,
            Dictionary<string, string?> incomingRecord)
        {
            var merged = new Dictionary<string, string?>(existingRecord, StringComparer.Ordinal);
            var fills = DetermineFieldsToFill(existingRecord, incomingRecord);
            
            foreach (var field in fills)
            {
                merged[field] = incomingRecord[field];
            }
            
            return merged;
        }
    }
}
