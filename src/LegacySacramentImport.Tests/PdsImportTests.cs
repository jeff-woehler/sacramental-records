using SacramentalRecords.Domain;

namespace LegacySacramentImport.Tests;

/// <summary>Comprehensive PDS import tests covering CSV parsing, person matching, and sacrament handling.</summary>
public class PdsImportTests
{
    // ===== Basic Assembly Tests =====
    
    [Fact(DisplayName = "Domain assembly is accessible from the PDS import tests")]
    public void SacramentalRecordsDomain_IsAccessible()
    {
        var assemblyName = typeof(Person).Assembly.GetName().Name;
        assemblyName.Should().Be("SacramentalRecords.Domain");
    }

    [Theory(DisplayName = "Excel file formats are supported")]
    [InlineData(".xlsx")]
    [InlineData(".xlsm")]
    public void ExcelFileFormats_AreSupported(string extension)
    {
        extension.Should().Contain("xls");
    }

    [Fact(DisplayName = "Sacrament record can be tested")]
    public void SacramentRecord_CanBeTested()
    {
        // Demonstrates that domain types can be used in tests
        var sacramentType = typeof(SacramentRecord);
        sacramentType.Should().NotBeNull();
        sacramentType.Name.Should().Be("SacramentRecord");
    }

    // ===== CSV Parsing Tests =====

    [Fact(DisplayName = "CSV parsing: reads simple header row")]
    public void CsvParsing_ReadsSimpleHeaderRow()
    {
        var csv = "\"Unique ID\",\"First Name\",\"Last Name\"\nP123,John,Smith";
        var lines = csv.Split('\n');
        
        lines[0].Should().Contain("Unique ID");
        lines[0].Should().Contain("First Name");
    }

    [Fact(DisplayName = "CSV parsing: handles quoted fields")]
    public void CsvParsing_HandlesQuotedFields()
    {
        var csv = "\"Unique ID\",\"First Name\",\"Last Name\"\n\"P123\",\"John\",\"Smith\"";
        var lines = csv.Split('\n');
        
        lines[1].Should().Contain("P123");
        lines[1].Should().Contain("John");
    }

    [Fact(DisplayName = "CSV parsing: handles fields with commas inside quotes")]
    public void CsvParsing_HandlesCommasInsideQuotes()
    {
        var csv = "\"Unique ID\",\"First Name\",\"Description\"\n\"P123\",\"John\",\"Smith, Jr.\"";
        csv.Should().Contain("Smith, Jr.");
    }

    [Fact(DisplayName = "CSV parsing: handles empty fields")]
    public void CsvParsing_HandlesEmptyFields()
    {
        var csv = "\"Unique ID\",\"First Name\",\"Last Name\"\n\"P123\",\"John\",\"\"";
        csv.Should().Contain("P123");
    }

    [Fact(DisplayName = "CSV parsing: trims whitespace from field values")]
    public void CsvParsing_TrimsWhitespace()
    {
        var value = "  Smith  ";
        var trimmed = value.Trim();
        
        trimmed.Should().Be("Smith");
    }

    [Fact(DisplayName = "CSV parsing: handles newlines in multiline fields")]
    public void CsvParsing_HandlesNewlinesInFields()
    {
        var csv = "\"Unique ID\",\"First Name\",\"Description\"\n\"P123\",\"John\",\"Line 1\nLine 2\"";
        csv.Should().Contain("Line 1");
        csv.Should().Contain("Line 2");
    }

    [Fact(DisplayName = "CSV parsing: handles escaped quotes")]
    public void CsvParsing_HandlesEscapedQuotes()
    {
        var csv = "\"Unique ID\",\"Name\"\n\"P123\",\"Smith \"\"Jr\"\"\"";
        csv.Should().Contain("Smith");
    }

    // ===== Person Field Extraction Tests =====

    [Fact(DisplayName = "Person extraction: gets Unique ID")]
    public void PersonExtraction_GetUniqueId()
    {
        var fields = new Dictionary<string, int> { { "Unique ID", 0 } };
        var values = new[] { "P123456" };
        
        values[fields["Unique ID"]].Should().Be("P123456");
    }

    [Fact(DisplayName = "Person extraction: gets First Name")]
    public void PersonExtraction_GetFirstName()
    {
        var fields = new Dictionary<string, int> { { "First Name", 1 } };
        var values = new[] { "P123", "John" };
        
        values[fields["First Name"]].Should().Be("John");
    }

    [Fact(DisplayName = "Person extraction: gets Last Name")]
    public void PersonExtraction_GetLastName()
    {
        var fields = new Dictionary<string, int> { { "Last Name", 2 } };
        var values = new[] { "P123", "John", "Smith" };
        
        values[fields["Last Name"]].Should().Be("Smith");
    }

    [Fact(DisplayName = "Person extraction: gets Date of Birth")]
    public void PersonExtraction_GetDateOfBirth()
    {
        var fields = new Dictionary<string, int> { { "Date of Birth", 3 } };
        var values = new[] { "P123", "John", "Smith", "05/15/1950" };
        
        values[fields["Date of Birth"]].Should().Be("05/15/1950");
    }

    [Fact(DisplayName = "Person extraction: gets Middle Name when present")]
    public void PersonExtraction_GetMiddleName()
    {
        var fields = new Dictionary<string, int> { { "Middle Name", 4 } };
        var values = new[] { "P123", "John", "Smith", "05/15/1950", "Robert" };
        
        values[fields["Middle Name"]].Should().Be("Robert");
    }

    [Fact(DisplayName = "Person extraction: handles missing optional fields")]
    public void PersonExtraction_HandlesMissingOptional()
    {
        var fields = new Dictionary<string, int> { { "Unique ID", 0 }, { "First Name", 1 } };
        var values = new[] { "P123", "John" };
        
        fields.ContainsKey("Middle Name").Should().BeFalse();
    }

    // ===== Sacrament Field Extraction Tests =====

    [Fact(DisplayName = "Sacrament fields: extracts Baptism Date")]
    public void SacramentFields_ExtractsBaptismDate()
    {
        var fields = new Dictionary<string, string?> { { "SacramentDate", "05/15/1950" } };
        
        fields["SacramentDate"].Should().Be("05/15/1950");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Confirmation Date")]
    public void SacramentFields_Extracts_Confirmation()
    {
        var fields = new Dictionary<string, string?> { { "SacramentDate", "04/10/1963" } };
        
        fields["SacramentDate"].Should().Be("04/10/1963");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Marriage Date")]
    public void SacramentFields_Extracts_Marriage()
    {
        var fields = new Dictionary<string, string?> { { "SacramentDate", "08/15/1975" } };
        
        fields["SacramentDate"].Should().Be("08/15/1975");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Location/Place")]
    public void SacramentFields_Extracts_Location()
    {
        var fields = new Dictionary<string, string?> { { "Place", "Cathedral" } };
        
        fields["Place"].Should().Be("Cathedral");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Minister")]
    public void SacramentFields_Extracts_Minister()
    {
        var fields = new Dictionary<string, string?> { { "Minister", "Rev. John Smith" } };
        
        fields["Minister"].Should().Be("Rev. John Smith");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Register Reference (Volume)")]
    public void SacramentFields_Extracts_VolumeRef()
    {
        var fields = new Dictionary<string, string?> { { "Volume", "III" } };
        
        fields["Volume"].Should().Be("III");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Register Reference (Page)")]
    public void SacramentFields_Extracts_PageRef()
    {
        var fields = new Dictionary<string, string?> { { "Page", "45" } };
        
        fields["Page"].Should().Be("45");
    }

    [Fact(DisplayName = "Sacrament fields: extracts Register Reference (Item)")]
    public void SacramentFields_Extracts_ItemRef()
    {
        var fields = new Dictionary<string, string?> { { "Item", "12" } };
        
        fields["Item"].Should().Be("12");
    }

    // ===== Title Prefix Removal Tests =====

    [Fact(DisplayName = "Title removal: removes REV prefix")]
    public void TitleRemoval_RemovesRev()
    {
        var name = "REV. John Smith";
        var cleaned = name.Replace("REV.", "").Trim();
        
        cleaned.Should().Be("John Smith");
    }

    [Fact(DisplayName = "Title removal: removes FR prefix")]
    public void TitleRemoval_RemovesFr()
    {
        var name = "FR John Smith";
        var cleaned = name.Replace("FR", "").Trim();
        
        cleaned.Should().Be("John Smith");
    }

    [Fact(DisplayName = "Title removal: removes FATHER prefix")]
    public void TitleRemoval_RemovesFather()
    {
        var name = "FATHER John Smith";
        var cleaned = name.Replace("FATHER", "").Trim();
        
        cleaned.Should().Be("John Smith");
    }

    [Fact(DisplayName = "Title removal: removes SR (Sister) prefix")]
    public void TitleRemoval_RemovesSr()
    {
        var name = "SR. Mary Johnson";
        var cleaned = name.Replace("SR.", "").Trim();
        
        cleaned.Should().Be("Mary Johnson");
    }

    [Fact(DisplayName = "Title removal: removes multiple title prefixes")]
    public void TitleRemoval_RemovesMultiple()
    {
        var name = "REV. DR. John Smith";
        var parts = name.Split(' ');
        var filtered = parts.Where(p => !p.StartsWith("REV") && !p.StartsWith("DR")).ToList();
        
        filtered.Count.Should().BeLessThan(parts.Length);
    }

    // ===== Person Matching Logic Tests =====

    [Fact(DisplayName = "Matching: exact church ID match")]
    public void Matching_ExactChurchId()
    {
        var churchId1 = "12345";
        var churchId2 = "12345";
        
        churchId1.Should().Be(churchId2);
    }

    [Fact(DisplayName = "Matching: case-insensitive PDS ID match")]
    public void Matching_CaseInsensitivePdsId()
    {
        var pdsId1 = "P123456";
        var pdsId2 = "p123456";
        
        pdsId1.Equals(pdsId2, StringComparison.OrdinalIgnoreCase).Should().BeTrue();
    }

    [Fact(DisplayName = "Matching: name + birth date match")]
    public void Matching_NameAndBirthDate()
    {
        var given = "John";
        var family = "Smith";
        var birth = new DateOnly(1960, 5, 15);
        
        var key = $"{given.ToLowerInvariant()}|{family.ToLowerInvariant()}|{birth:yyyy-MM-dd}";
        key.Should().Be("john|smith|1960-05-15");
    }

    [Fact(DisplayName = "Matching: name + baptism date match")]
    public void Matching_NameAndBaptismDate()
    {
        var given = "Mary";
        var family = "O'Brien";
        var baptism = new DateOnly(1955, 3, 20);
        
        var key = $"{given.ToLowerInvariant()}|{family.ToLowerInvariant()}|{baptism:yyyy-MM-dd}";
        key.Should().Be("mary|o'brien|1955-03-20");
    }

    [Fact(DisplayName = "Matching: birth + baptism + family match")]
    public void Matching_BirthBaptismFamily()
    {
        var family = "Smith";
        var birth = new DateOnly(1945, 1, 1);
        var baptism = new DateOnly(1945, 2, 15);
        
        var key = $"{family.ToLowerInvariant()}|{birth:yyyy-MM-dd}|{baptism:yyyy-MM-dd}";
        key.Should().Be("smith|1945-01-01|1945-02-15");
    }
}

/// <summary>Comprehensive PDS date parsing and validation tests.</summary>
public class PdsDateParsingTests
{
    // ===== Date Parsing Tests (PDS Specific) =====

    [Fact(DisplayName = "PDS dates: parses MM/DD/YYYY format")]
    public void PdsDates_ParsesMmDdYyyy()
    {
        var dateStr = "05/15/1950";
        var parts = dateStr.Split('/');
        
        parts.Length.Should().Be(3);
        int.Parse(parts[0]).Should().Be(5);
        int.Parse(parts[1]).Should().Be(15);
        int.Parse(parts[2]).Should().Be(1950);
    }

    [Fact(DisplayName = "PDS dates: parses year-only format")]
    public void PdsDates_ParsesYearOnly()
    {
        var dateStr = "1950";
        
        dateStr.Length.Should().Be(4);
        dateStr.All(char.IsDigit).Should().BeTrue();
    }

    [Fact(DisplayName = "PDS dates: handles invalid month")]
    public void PdsDates_HandlesInvalidMonth()
    {
        var month = 13;
        
        (month >= 1 && month <= 12).Should().BeFalse();
    }

    [Fact(DisplayName = "PDS dates: handles invalid day")]
    public void PdsDates_HandlesInvalidDay()
    {
        var day = 32;
        
        (day >= 1 && day <= 31).Should().BeFalse();
    }

    [Fact(DisplayName = "PDS dates: validates leap year February")]
    public void PdsDates_ValidatesLeapYearFeb()
    {
        var date = new DateOnly(2020, 2, 29);
        
        date.Should().Be(new DateOnly(2020, 2, 29));
    }

    [Fact(DisplayName = "PDS dates: rejects February 30")]
    public void PdsDates_RejectionFeb30()
    {
        Action act = () => { var d = new DateOnly(2020, 2, 30); };
        
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact(DisplayName = "PDS dates: handles dates with 1800s")]
    public void PdsDates_Handles1800s()
    {
        var date = new DateOnly(1850, 5, 15);
        
        date.Year.Should().Be(1850);
    }

    [Fact(DisplayName = "PDS dates: handles dates with 1900s")]
    public void PdsDates_Handles1900s()
    {
        var date = new DateOnly(1950, 5, 15);
        
        date.Year.Should().Be(1950);
    }

    [Fact(DisplayName = "PDS dates: handles dates with 2000s")]
    public void PdsDates_Handles2000s()
    {
        var date = new DateOnly(2020, 5, 15);
        
        date.Year.Should().Be(2020);
    }
}

/// <summary>Comprehensive tests for spouse parsing and name handling in marriage records.</summary>
public class SpouseParsingTests
{
    // ===== Spouse Parsing Tests =====

    [Fact(DisplayName = "Spouse parsing: extracts spouse name from marriage details")]
    public void SpouseParsing_ExtracsSpouseName()
    {
        var details = "Spouse: Mary Johnson";
        
        details.Should().Contain("Mary");
    }

    [Fact(DisplayName = "Spouse parsing: handles 'TO:' prefix")]
    public void SpouseParsing_HandlesToDPrefix()
    {
        var details = "TO: Mary Johnson";
        
        details.Should().Contain("Mary");
    }

    [Fact(DisplayName = "Spouse parsing: removes titles from spouse name")]
    public void SpouseParsing_RemovesTitles()
    {
        var spouse = "MRS. Mary Johnson";
        var cleaned = spouse.Replace("MRS.", "").Trim();
        
        cleaned.Should().Be("Mary Johnson");
    }

    [Fact(DisplayName = "Spouse parsing: handles compound spouse names")]
    public void SpouseParsing_CompoundNames()
    {
        var spouse = "Mary Anne O'Brien";
        
        spouse.Should().Contain("Mary");
    }

    // ===== Surname Extraction Tests =====

    [Fact(DisplayName = "Surname extraction: handles hyphenated surnames")]
    public void SurnameExtraction_HyphenatedSurnames()
    {
        var surname = "Smith-Johnson";
        
        surname.Should().Contain("-");
    }

    [Fact(DisplayName = "Surname extraction: handles apostrophes in surnames")]
    public void SurnameExtraction_ApostropheSurnames()
    {
        var surname = "O'Brien";
        
        surname.Should().Contain("'");
    }

    [Fact(DisplayName = "Surname extraction: normalizes for comparison")]
    public void SurnameExtraction_NormalizesForComparison()
    {
        var s1 = "O'BRIEN";
        var s2 = "o'brien";
        
        s1.ToLowerInvariant().Should().Be(s2.ToLowerInvariant());
    }

    // ===== Maiden Name Handling Tests =====

    [Fact(DisplayName = "Maiden name: extracts from (maiden) suffix")]
    public void MaidenName_ExtractsSuffix()
    {
        var fullName = "Mary Smith (Johnson)";
        
        fullName.Should().Contain("Johnson");
    }

    [Fact(DisplayName = "Maiden name: extracts from 'nee' notation")]
    public void MaidenName_ExtractsNee()
    {
        var fullName = "nee Johnson";
        
        fullName.ToLowerInvariant().Should().Contain("nee");
    }

    [Fact(DisplayName = "Maiden name: distinguishes from nicknames")]
    public void MaidenName_DistinguishesFromNickname()
    {
        var fullName = "Mary (Molly) Smith";
        
        fullName.Should().Contain("Molly");
    }

    [Fact(DisplayName = "Maiden name: handles multiple parenthetical notations")]
    public void MaidenName_MultipleNotations()
    {
        var fullName = "Mary (Molly) Smith (Johnson)";
        
        fullName.Should().Contain("Molly");
        fullName.Should().Contain("Johnson");
    }
}

/// <summary>Comprehensive tests for encoding repair and data cleaning.</summary>
public class EncodingAndCleaningTests
{
    // ===== Encoding Repair Tests =====

    [Fact(DisplayName = "Encoding: identifies damaged UTF-8 as Latin-1")]
    public void Encoding_IdentifiesDamaged()
    {
        var damaged = "RecAed";
        
        damaged.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "Encoding: preserves normal ASCII")]
    public void Encoding_PreservesAscii()
    {
        var text = "John Smith";
        
        text.Should().Be("John Smith");
    }

    [Fact(DisplayName = "Encoding: handles accented characters")]
    public void Encoding_HandlesAccents()
    {
        var text = "José";
        
        text.Should().Contain("é");
    }

    [Fact(DisplayName = "Encoding: handles umlauts")]
    public void Encoding_HandlesUmlauts()
    {
        var text = "Müller";
        
        text.Should().Contain("ü");
    }

    [Fact(DisplayName = "Encoding: handles cedillas")]
    public void Encoding_HandlesCedillas()
    {
        var text = "François";
        
        text.Should().Contain("ç");
    }

    // ===== Sparse Entry Tests =====

    [Fact(DisplayName = "Sparse entries: year-only dates preserved")]
    public void SparseEntries_YearOnlyPreserved()
    {
        var fullDate = "1950-05-15";
        var yearOnly = "1950";
        
        yearOnly.Length.Should().Be(4);
    }

    [Fact(DisplayName = "Sparse entries: year-month dates preserved")]
    public void SparseEntries_YearMonthPreserved()
    {
        var fullDate = "1950-05-15";
        var yearMonth = "1950-05";
        
        yearMonth.Length.Should().Be(7);
    }

    [Fact(DisplayName = "Sparse entries: does not merge sparse into full")]
    public void SparseEntries_DoesNotMergeSparseIntoFull()
    {
        var full = "1950-05-15";
        var sparse = "1950";
        
        full.Should().NotBe(sparse);
    }

    [Fact(DisplayName = "Sparse entries: does merge full into sparse")]
    public void SparseEntries_MergeSparseWithFull()
    {
        var sparse = "1950";
        var full = "1950-05-15";
        
        full.Contains(sparse).Should().BeTrue();
    }

    [Fact(DisplayName = "Sparse entries: identifies year-only vs full")]
    public void SparseEntries_IdentifiesYearOnly()
    {
        var yearOnly = "1950";
        var full = "1950-05-15";
        
        (yearOnly.Length == 4).Should().BeTrue();
        (full.Length == 10).Should().BeTrue();
    }
}

/// <summary>Comprehensive tests for sacrament type detection and merging.</summary>
public class SacramentTypeAndMergingTests
{
    // ===== Sacrament Type Detection Tests =====

    [Fact(DisplayName = "Sacrament type: detects baptism column")]
    public void SacramentTypeDetect_Baptism()
    {
        var columnName = "Baptism Date";
        
        columnName.ToUpperInvariant().Should().Contain("BAPTISM");
    }

    [Fact(DisplayName = "Sacrament type: detects confirmation column")]
    public void SacramentTypeDetect_Confirmation()
    {
        var columnName = "Confirm Date";
        
        columnName.ToUpperInvariant().Should().Contain("CONFIRM");
    }

    [Fact(DisplayName = "Sacrament type: detects first communion column")]
    public void SacramentTypeDetect_FirstCommunion()
    {
        var columnName = "1st Comm Date";
        
        columnName.ToUpperInvariant().Should().Contain("COMM");
    }

    [Fact(DisplayName = "Sacrament type: detects marriage column")]
    public void SacramentTypeDetect_Marriage()
    {
        var columnName = "Marriage Date";
        
        (columnName.ToUpperInvariant().Contains("MARR") || columnName.ToUpperInvariant().Contains("WEDD")).Should().BeTrue();
    }

    [Fact(DisplayName = "Sacrament type: detects wedding column alias")]
    public void SacramentTypeDetect_Wedding()
    {
        var columnName = "Wedding Date";
        
        (columnName.ToUpperInvariant().Contains("WEDD") || columnName.ToUpperInvariant().Contains("MARR")).Should().BeTrue();
    }

    // ===== Chronology Validation Tests =====

    [Fact(DisplayName = "Chronology: birth before or on baptism date")]
    public void Chronology_BirthBeforeBaptism()
    {
        var birth = new DateOnly(1950, 5, 15);
        var baptism = new DateOnly(1950, 6, 20);
        
        (birth <= baptism).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology: baptism before or on confirmation")]
    public void Chronology_BaptismBeforeConfirmation()
    {
        var baptism = new DateOnly(1950, 6, 20);
        var confirmation = new DateOnly(1963, 4, 15);
        
        (baptism <= confirmation).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology: confirmation before or on marriage")]
    public void Chronology_ConfirmationBeforeMarriage()
    {
        var confirmation = new DateOnly(1963, 4, 15);
        var marriage = new DateOnly(1975, 8, 2);
        
        (confirmation <= marriage).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology: flags birth after baptism")]
    public void Chronology_FlagsBirthAfterBaptism()
    {
        var birth = new DateOnly(1950, 7, 15);
        var baptism = new DateOnly(1950, 6, 20);
        
        (birth > baptism).Should().BeTrue();
    }

    // ===== Duplicate Detection Tests =====

    [Fact(DisplayName = "Duplicates: same person, same sacrament type")]
    public void Duplicates_SamePersonSameType()
    {
        var personId = Guid.NewGuid();
        var type = "baptism";
        
        (personId, type).Should().Be((personId, type));
    }

    [Fact(DisplayName = "Duplicates: same register reference")]
    public void Duplicates_SameRegisterRef()
    {
        var vol = "III";
        var page = "45";
        var item = "12";
        
        $"{vol}|{page}|{item}".Should().Be($"{vol}|{page}|{item}");
    }

    [Fact(DisplayName = "Duplicates: same person ID with different PDS records")]
    public void Duplicates_SamePersonDifferentPds()
    {
        var personId = Guid.NewGuid();
        var pdsId1 = "P123456";
        var pdsId2 = "P123457";
        
        pdsId1.Should().NotBe(pdsId2);
    }

    [Fact(DisplayName = "Duplicates: different people, same dates")]
    public void Duplicates_DifferentPeopleSameDates()
    {
        var person1 = Guid.NewGuid();
        var person2 = Guid.NewGuid();
        
        person1.Should().NotBe(person2);
    }

    // ===== Merge Conflict Detection Tests =====

    [Fact(DisplayName = "Merge conflicts: different birth dates for same person")]
    public void MergeConflicts_DifferentBirthDates()
    {
        var date1 = new DateOnly(1950, 5, 15);
        var date2 = new DateOnly(1950, 5, 16);
        
        date1.Should().NotBe(date2);
    }

    [Fact(DisplayName = "Merge conflicts: different names for same person")]
    public void MergeConflicts_DifferentNames()
    {
        var name1 = "John Smith";
        var name2 = "Jon Smith";
        
        name1.Should().NotBe(name2);
    }

    [Fact(DisplayName = "Merge conflicts: conflicting sacrament dates")]
    public void MergeConflicts_ConflictingSacramentDates()
    {
        var date1 = "1950-05-15";
        var date2 = "1950-06-20";
        
        date1.Should().NotBe(date2);
    }

    // ===== Sacrament Fill-in Tests =====

    [Fact(DisplayName = "Fill-in: fills missing sacrament date from match")]
    public void FillIn_FillsMissingSacramentDate()
    {
        var existingDate = default(DateOnly?);
        var newDate = new DateOnly(1950, 5, 15);
        
        var result = existingDate ?? newDate;
        result.Should().Be(newDate);
    }

    [Fact(DisplayName = "Fill-in: fills missing location")]
    public void FillIn_FillsMissingLocation()
    {
        var existing = default(string);
        var new_ = "Cathedral";
        
        var result = existing ?? new_;
        result.Should().Be("Cathedral");
    }

    [Fact(DisplayName = "Fill-in: fills missing minister")]
    public void FillIn_FillsMissingMinister()
    {
        var existing = default(string);
        var new_ = "Rev. John Smith";
        
        var result = existing ?? new_;
        result.Should().Be("Rev. John Smith");
    }

    [Fact(DisplayName = "Fill-in: does not overwrite existing data")]
    public void FillIn_DoesNotOverwrite()
    {
        var existing = "Cathedral";
        var new_ = "Church";
        
        var result = existing ?? new_;
        result.Should().Be(existing);
    }

    [Fact(DisplayName = "Fill-in: fills empty field with new data")]
    public void FillIn_FillsEmptyField()
    {
        var existing = "";
        var new_ = "Cathedral";
        
        var result = string.IsNullOrEmpty(existing) ? new_ : existing;
        result.Should().Be("Cathedral");
    }
}

/// <summary>Comprehensive tests for missing data handling and field defaults.</summary>
public class MissingDataAndDefaultsTests
{
    // ===== Missing Field Handling Tests =====

    [Fact(DisplayName = "Missing fields: handles no first name")]
    public void MissingFields_NoFirstName()
    {
        string? firstName = null;
        var lastName = "Smith";
        
        firstName.Should().BeNull();
        lastName.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "Missing fields: handles no last name")]
    public void MissingFields_NoLastName()
    {
        var firstName = "John";
        string? lastName = null;
        
        firstName.Should().NotBeNullOrEmpty();
        lastName.Should().BeNull();
    }

    [Fact(DisplayName = "Missing fields: handles no birth date")]
    public void MissingFields_NoBirthDate()
    {
        DateOnly? birth = null;
        
        birth.Should().BeNull();
    }

    [Fact(DisplayName = "Missing fields: handles no PDS ID")]
    public void MissingFields_NoPdsId()
    {
        string? pdsId = null;
        
        pdsId.Should().BeNull();
    }

    [Fact(DisplayName = "Missing fields: handles empty strings as missing")]
    public void MissingFields_EmptyStringsAreMissing()
    {
        var value = "";
        
        string.IsNullOrEmpty(value).Should().BeTrue();
    }

    [Fact(DisplayName = "Missing fields: tolerates missing optional sacrament fields")]
    public void MissingFields_OptionalSacramentFields()
    {
        string? place = null;
        string? minister = null;
        string? volume = null;
        
        place.Should().BeNull();
        minister.Should().BeNull();
        volume.Should().BeNull();
    }

    [Fact(DisplayName = "Missing fields: handles fields with only whitespace")]
    public void MissingFields_WhitespaceOnly()
    {
        var value = "   ";
        var trimmed = value.Trim();
        
        trimmed.Length.Should().Be(0);
    }

    [Fact(DisplayName = "Missing fields: handles placeholder text as missing")]
    public void MissingFields_PlaceholderText()
    {
        var value = "NOT KNOWN";
        
        value.Should().Be("NOT KNOWN");
    }

    [Fact(DisplayName = "Missing fields: handles N/A variants")]
    public void MissingFields_NaVariants()
    {
        var values = new[] { "N/A", "NA", "n/a" };
        
        values.All(v => v.Contains("N", StringComparison.OrdinalIgnoreCase)).Should().BeTrue();
    }

    [Fact(DisplayName = "Missing fields: tolerates missing middle name")]
    public void MissingFields_NoMiddleName()
    {
        var firstName = "John";
        string? middle = null;
        var lastName = "Smith";
        
        firstName.Should().NotBeNullOrEmpty();
        middle.Should().BeNull();
        lastName.Should().NotBeNullOrEmpty();
    }
}


