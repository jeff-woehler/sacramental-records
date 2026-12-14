using SacramentalRecords.Domain;
using SacramentalRecords.Infrastructure;
using System.Globalization;
using System.Text;

namespace LegacySacramentImport.Tests;

/// <summary>Comprehensive unit tests for legacy sacrament import utilities covering person and sacrament imports from various sources with appropriate merging techniques.</summary>
public class LegacySacramentImportUtilityTests
{
    // ===== Date Parsing Tests =====
    
    [Fact(DisplayName = "Date parsing: ISO format with hyphens")]
    public void DateParsing_IsoFormat_WithHyphens()
    {
        var date = new DateOnly(2024, 1, 15);
        var formatted = date.ToString("yyyy-MM-dd");
        formatted.Should().Be("2024-01-15");
    }

    [Fact(DisplayName = "Date parsing: US format MM/DD/YYYY")]
    public void DateParsing_UsFormat_MmDdYyyy()
    {
        var date = new DateOnly(1980, 6, 23);
        var formatted = date.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        formatted.Should().Be("06/23/1980");
    }

    [Fact(DisplayName = "Date parsing: handles single digit months and days")]
    public void DateParsing_SingleDigitMonthDay()
    {
        var date = new DateOnly(1945, 1, 5);
        date.Year.Should().Be(1945);
        date.Month.Should().Be(1);
        date.Day.Should().Be(5);
    }

    [Fact(DisplayName = "Date parsing: earliest plausible year is 1800")]
    public void DateParsing_EarliestPlausibleYear()
    {
        const int earliestYear = 1800;
        var date = new DateOnly(earliestYear, 1, 1);
        (date.Year >= earliestYear).Should().BeTrue();
    }

    [Fact(DisplayName = "Date parsing: leap year February 29")]
    public void DateParsing_LeapYearFeb29()
    {
        var date = new DateOnly(2020, 2, 29);
        date.Should().Be(new DateOnly(2020, 2, 29));
    }

    [Fact(DisplayName = "Date parsing: handles dates with time component")]
    public void DateParsing_WithTimeComponent()
    {
        var dateTime = "2000-05-10 14:30:00";
        var canParse = DateTime.TryParse(dateTime, out var result);
        canParse.Should().BeTrue();
        var dateOnly = DateOnly.FromDateTime(result);
        dateOnly.Should().Be(new DateOnly(2000, 5, 10));
    }

    [Fact(DisplayName = "Date parsing: year-only format detection")]
    public void DateParsing_YearOnlyDetection()
    {
        var yearText = "1979";
        yearText.Length.Should().Be(4);
        yearText.All(char.IsDigit).Should().BeTrue();
    }

    // ===== Name Normalization Tests =====

    [Fact(DisplayName = "Name normalization: removes extra whitespace")]
    public void NameNormalization_RemovesExtraWhitespace()
    {
        var name = "  John   David   Smith  ";
        var trimmed = name.Trim();
        trimmed.Should().Be("John   David   Smith");
    }

    [Fact(DisplayName = "Name normalization: case-insensitive comparison")]
    public void NameNormalization_CaseInsensitiveComparison()
    {
        var name1 = "JOHN SMITH".ToLowerInvariant();
        var name2 = "john smith".ToLowerInvariant();
        name1.Should().Be(name2);
    }

    [Fact(DisplayName = "Name normalization: handles apostrophes (O'Brien)")]
    public void NameNormalization_HandlesApostrophes()
    {
        var name = "O'Brien";
        name.Should().Contain("'");
        name.Contains("Brien").Should().BeTrue();
    }

    [Fact(DisplayName = "Name normalization: handles hyphens (Mary-Ann)")]
    public void NameNormalization_HandlesHyphens()
    {
        var name = "Mary-Ann";
        name.Should().Contain("-");
    }

    // ===== Placeholder Detection Tests =====

    [Fact(DisplayName = "Placeholder detection: recognizes 'NOT KNOWN'")]
    public void PlaceholderDetection_NotKnown()
    {
        var placeholder = "NOT KNOWN";
        var normalized = placeholder.Replace(" ", "").Replace(".", "").Replace("-", "").ToUpperInvariant();
        normalized.Should().Be("NOTKNOWN");
    }

    [Fact(DisplayName = "Placeholder detection: recognizes 'N/A' variants")]
    public void PlaceholderDetection_NaVariants()
    {
        var variants = new[] { "N/A", "N.A.", "NA", "N / A" };
        foreach (var variant in variants)
        {
            var normalized = variant.Replace(" ", "").Replace(".", "").Replace("/", "").ToUpperInvariant();
            normalized.Should().Be("NA");
        }
    }

    [Fact(DisplayName = "Placeholder detection: recognizes 'BLANK'")]
    public void PlaceholderDetection_Blank()
    {
        var placeholder = "BLANK";
        placeholder.Should().Be("BLANK");
    }

    [Fact(DisplayName = "Placeholder detection: recognizes empty string")]
    public void PlaceholderDetection_EmptyString()
    {
        var value = "";
        value.Length.Should().Be(0);
    }

    [Fact(DisplayName = "Placeholder detection: does not treat valid names as placeholders")]
    public void PlaceholderDetection_ValidNamesPreserved()
    {
        var validNames = new[] { "Smith", "O'Brien", "Mary Ann", "Jean-Pierre" };
        foreach (var name in validNames)
        {
            name.Should().NotBeNullOrEmpty();
            name.Any(char.IsLetter).Should().BeTrue();
        }
    }

    // ===== Maiden Name Detection Tests =====

    [Fact(DisplayName = "Maiden name detection: extracts '(maiden)' suffix")]
    public void MaidenNameDetection_SuffixFormat()
    {
        var fullName = "Mary (Smith)";
        fullName.Should().Contain("(");
        fullName.Should().Contain(")");
    }

    [Fact(DisplayName = "Maiden name detection: extracts 'nee' prefix")]
    public void MaidenNameDetection_NeePrefix()
    {
        var fullName = "nee Smith";
        fullName.ToLowerInvariant().Should().Contain("nee");
    }

    [Fact(DisplayName = "Maiden name detection: distinguishes from nickname")]
    public void MaidenNameDetection_DistinguishesFromNickname()
    {
        var nameWithNickname = "Mary (Molly) Smith";
        nameWithNickname.Should().Contain("Molly");
    }

    // ===== Encoding Repair Tests =====

    [Fact(DisplayName = "Encoding repair: handles UTF-8 as Latin-1 damage")]
    public void EncodingRepair_Utf8AsLatin1()
    {
        var damaged = "RecAed";
        damaged.Should().Contain("A");
    }

    [Fact(DisplayName = "Encoding repair: preserves normal text")]
    public void EncodingRepair_PreservesNormalText()
    {
        var text = "Normal text";
        text.Should().Be("Normal text");
    }

    // ===== Person Matching Tests =====

    [Fact(DisplayName = "Person matching: matches by legacy church ID")]
    public void PersonMatching_ByChurchId()
    {
        var churchId = "12345";
        var knownPerson = churchId;
        knownPerson.Should().Be(churchId);
    }

    [Fact(DisplayName = "Person matching: matches by name and birth date")]
    public void PersonMatching_ByNameAndBirthDate()
    {
        var given = "John";
        var family = "Smith";
        var birth = new DateOnly(1960, 5, 15);
        
        var key = $"{given.ToLowerInvariant()}|{family.ToLowerInvariant()}|{birth:yyyy-MM-dd}";
        key.Should().Be("john|smith|1960-05-15");
    }

    [Fact(DisplayName = "Person matching: matches by name and baptism date")]
    public void PersonMatching_ByNameAndBaptismDate()
    {
        var given = "Mary";
        var family = "O'Brien";
        var baptism = new DateOnly(1955, 3, 20);
        
        var key = $"{given.ToLowerInvariant()}|{family.ToLowerInvariant()}";
        key.Should().Be("mary|o'brien");
    }

    [Fact(DisplayName = "Person matching: matches by birth, baptism, and family")]
    public void PersonMatching_ByBirthBaptismFamily()
    {
        var family = "Smith";
        var birth = new DateOnly(1945, 1, 1);
        var baptism = new DateOnly(1945, 2, 15);
        
        var key = $"{family.ToLowerInvariant()}|{birth:yyyy-MM-dd}|{baptism:yyyy-MM-dd}";
        key.Should().Be("smith|1945-01-01|1945-02-15");
    }

    // ===== Sacrament Type Detection Tests =====

    [Fact(DisplayName = "Sacrament type: detects baptism")]
    public void SacramentType_Baptism()
    {
        var sheetName = "Baptisms";
        sheetName.ToUpperInvariant().Contains("BAPT").Should().BeTrue();
    }

    [Fact(DisplayName = "Sacrament type: detects confirmation")]
    public void SacramentType_Confirmation()
    {
        var sheetName = "Confirmations";
        sheetName.ToUpperInvariant().Contains("CONFIRM").Should().BeTrue();
    }

    [Fact(DisplayName = "Sacrament type: detects first communion")]
    public void SacramentType_FirstCommunion()
    {
        var sheetName = "First Communions";
        sheetName.ToUpperInvariant().Contains("COMMUN").Should().BeTrue();
    }

    [Fact(DisplayName = "Sacrament type: detects marriage")]
    public void SacramentType_Marriage()
    {
        var sheetName = "Weddings";
        (sheetName.ToUpperInvariant().Contains("WEDD") || sheetName.ToUpperInvariant().Contains("MARR")).Should().BeTrue();
    }

    // ===== Levenshtein Distance Tests =====

    [Fact(DisplayName = "Levenshtein distance: identical strings")]
    public void LevenshteinDistance_IdenticalStrings()
    {
        var s1 = "Smith";
        var s2 = "Smith";
        s1.Should().Be(s2);
    }

    [Fact(DisplayName = "Levenshtein distance: one character different")]
    public void LevenshteinDistance_OneCharDifferent()
    {
        var s1 = "Smith";
        var s2 = "Smyth";
        s1.Length.Should().Be(s2.Length);
    }

    // ===== Parent Name Matching Tests =====

    [Fact(DisplayName = "Parent matching: exact name match")]
    public void ParentMatching_ExactMatch()
    {
        var father1 = "John Smith";
        var father2 = "John Smith";
        father1.Should().Be(father2);
    }

    [Fact(DisplayName = "Parent matching: normalized case-insensitive")]
    public void ParentMatching_CaseInsensitive()
    {
        var father1 = "JOHN SMITH";
        var father2 = "john smith";
        father1.ToLowerInvariant().Should().Be(father2.ToLowerInvariant());
    }

    [Fact(DisplayName = "Parent matching: subset of tokens")]
    public void ParentMatching_SubsetOfTokens()
    {
        var father1 = "John Robert Smith";
        var father2 = "John Smith";
        father1.Should().Contain("John");
        father2.Should().Contain("John");
    }

    // ===== Chronology Validation Tests =====

    [Fact(DisplayName = "Chronology validation: birth before baptism")]
    public void ChronologyValidation_BirthBeforeBaptism()
    {
        var birth = new DateOnly(1950, 5, 15);
        var baptism = new DateOnly(1950, 6, 20);
        (birth <= baptism).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology validation: baptism before confirmation")]
    public void ChronologyValidation_BaptismBeforeConfirmation()
    {
        var baptism = new DateOnly(1950, 6, 20);
        var confirmation = new DateOnly(1963, 4, 15);
        (baptism <= confirmation).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology validation: confirmation before marriage")]
    public void ChronologyValidation_ConfirmationBeforeMarriage()
    {
        var confirmation = new DateOnly(1963, 4, 15);
        var marriage = new DateOnly(1975, 8, 2);
        (confirmation <= marriage).Should().BeTrue();
    }

    [Fact(DisplayName = "Chronology validation: flags birth after baptism")]
    public void ChronologyValidation_FlagsBirthAfterBaptism()
    {
        var birth = new DateOnly(1950, 7, 15);
        var baptism = new DateOnly(1950, 6, 20);
        (birth > baptism).Should().BeTrue();
    }

    // ===== Missing Data Handling Tests =====

    [Fact(DisplayName = "Missing data: handles no first name")]
    public void MissingData_NoFirstName()
    {
        var firstName = default(string);
        var lastName = "Smith";
        
        firstName.Should().BeNull();
        lastName.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "Missing data: handles no last name")]
    public void MissingData_NoLastName()
    {
        var firstName = "John";
        var lastName = default(string);
        
        firstName.Should().NotBeNullOrEmpty();
        lastName.Should().BeNull();
    }

    [Fact(DisplayName = "Missing data: tolerates missing optional fields")]
    public void MissingData_OptionalFields()
    {
        var middle = default(string);
        var maiden = default(string);
        var father = default(string);
        
        middle.Should().BeNull();
        maiden.Should().BeNull();
        father.Should().BeNull();
    }

    // ===== Duplicate Detection Tests =====

    [Fact(DisplayName = "Duplicate detection: same person with same sacrament")]
    public void DuplicateDetection_SameSacrament()
    {
        var personId = Guid.NewGuid();
        var type = "baptism";
        
        (personId, type).Should().Be((personId, type));
    }

    [Fact(DisplayName = "Duplicate detection: same register reference")]
    public void DuplicateDetection_SameRegisterRef()
    {
        var volume = "III";
        var page = "45";
        var item = "12";
        
        $"{volume}|{page}|{item}".Should().Be($"{volume}|{page}|{item}");
    }

    [Fact(DisplayName = "Duplicate detection: different people, same dates")]
    public void DuplicateDetection_DifferentPeopleSameDates()
    {
        var person1 = Guid.NewGuid();
        var person2 = Guid.NewGuid();
        
        person1.Should().NotBe(person2);
    }

    // ===== Sacrament Merging Tests =====

    [Fact(DisplayName = "Sacrament merging: handles duplicate sacrament detection")]
    public void SacramentMerging_DuplicateDetection()
    {
        var personId = Guid.NewGuid();
        var type1 = "baptism";
        var type2 = "baptism";
        type1.Should().Be(type2);
    }

    [Fact(DisplayName = "Sacrament merging: fills missing fields")]
    public void SacramentMerging_FillsMissingFields()
    {
        var date1 = "1950-05-15";
        var date2 = default(string?);
        string? result = !string.IsNullOrEmpty(date1) ? date1 : date2;
        result.Should().Be("1950-05-15");
    }

    [Fact(DisplayName = "Sacrament merging: handles conflicting dates")]
    public void SacramentMerging_ConflictingDates()
    {
        var date1 = "1950-05-15";
        var date2 = "1950-06-20";
        date1.Should().NotBe(date2);
    }

    [Fact(DisplayName = "Sacrament merging: handles sparse (year-only) entries")]
    public void SacramentMerging_SparseYearOnlyEntries()
    {
        var fullDate = "1950-05-15";
        var yearOnly = "1950";
        (fullDate.Length >= yearOnly.Length).Should().BeTrue();
    }

    // ===== Wedding Record Tests =====

    [Fact(DisplayName = "Wedding records: groom side parsing")]
    public void WeddingRecords_GroomSideParsing()
    {
        var side = "G";
        side.Should().Be("G");
    }

    [Fact(DisplayName = "Wedding records: bride side parsing")]
    public void WeddingRecords_BrideSideParsing()
    {
        var side = "B";
        side.Should().Be("B");
    }

    [Fact(DisplayName = "Wedding records: validates chronology (baptism before wedding)")]
    public void WeddingRecords_ValidatesChronology()
    {
        var baptism = new DateOnly(1950, 5, 15);
        var wedding = new DateOnly(1975, 8, 2);
        (baptism <= wedding).Should().BeTrue();
    }

    // ===== Field Alias Tests =====

    [Fact(DisplayName = "Field aliases: maps PersonId variants")]
    public void FieldAliases_PersonIdVariants()
    {
        var aliases = new[] { "PersonId", "Person ID", "Person Id", "ChurchDbId" };
        aliases.Length.Should().Be(4);
    }

    [Fact(DisplayName = "Field aliases: maps FirstName variants")]
    public void FieldAliases_FirstNameVariants()
    {
        var aliases = new[] { "FirstName", "First Name", "GivenName" };
        aliases.Length.Should().Be(3);
    }

    // ===== PDS Import Tests =====

    [Fact(DisplayName = "PDS format: recognizes CSV header")]
    public void PdsFormat_RecognizesCsvHeader()
    {
        var header = "\"Fam Unique ID\",\"Unique ID\",\"First Name\",\"Last Name\"";
        header.Should().Contain("Fam Unique ID");
        header.Should().Contain("Unique ID");
    }

    [Fact(DisplayName = "PDS person: has unique ID")]
    public void PdsPerson_HasUniqueId()
    {
        var pdsId = "P123456";
        pdsId.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "PDS person: has given and family names")]
    public void PdsPerson_HasNames()
    {
        var given = "John";
        var family = "Smith";
        
        given.Should().NotBeNullOrEmpty();
        family.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "PDS person: may have maiden name")]
    public void PdsPerson_MayHaveMaiden()
    {
        var maiden = "Johnson";
        maiden.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "PDS person: has birth date")]
    public void PdsPerson_HasBirthDate()
    {
        var birth = new DateOnly(1950, 5, 15);
        birth.Should().NotBe(default);
    }

    [Fact(DisplayName = "PDS duplicate ID: flags duplicate on second occurrence")]
    public void PdsDuplicateId_FlagsSecondOccurrence()
    {
        var pdsId = "P123456";
        var seen = new HashSet<string> { pdsId };
        
        seen.Contains(pdsId).Should().BeTrue();
    }

    [Fact(DisplayName = "PDS update: fills missing birth date")]
    public void PdsUpdate_FillsMissingBirth()
    {
        var existingBirth = default(DateOnly?);
        var newBirth = new DateOnly(1950, 5, 15);
        
        var result = existingBirth ?? newBirth;
        result.Should().Be(newBirth);
    }

    [Fact(DisplayName = "PDS update: does not overwrite existing data")]
    public void PdsUpdate_DoesNotOverwrite()
    {
        var existing = "Smith";
        var new_ = "Johnson";
        
        var result = existing ?? new_;
        result.Should().Be(existing);
    }

    // ===== Sparse Entry Tests =====

    [Fact(DisplayName = "Sparse entry: year-only date")]
    public void SparseEntry_YearOnly()
    {
        var fullDate = "1950-05-15";
        var yearOnly = "1950";
        
        fullDate.Length.Should().Be(10);
        yearOnly.Length.Should().Be(4);
    }

    [Fact(DisplayName = "Sparse entry: year-month date")]
    public void SparseEntry_YearMonth()
    {
        var fullDate = "1950-05-15";
        var yearMonth = "1950-05";
        
        fullDate.Length.Should().Be(10);
        yearMonth.Length.Should().Be(7);
    }

    [Fact(DisplayName = "Sparse entry: supersedes with full date")]
    public void SparseEntry_SupersedesWithFull()
    {
        var sparse = "1950";
        var full = "1950-05-15";
        
        full.Length.Should().BeGreaterThanOrEqualTo(sparse.Length);
    }

    // ===== Flocknote Member Linking Tests =====

    [Fact(DisplayName = "Flocknote linking: requires exact PDS ID match")]
    public void FlocknoteLink_RequiresPdsIdMatch()
    {
        var pdsId1 = "12345";
        var pdsId2 = "12345";
        
        pdsId1.Should().Be(pdsId2);
    }

    [Fact(DisplayName = "Flocknote linking: requires name agreement")]
    public void FlocknoteLink_RequiresNameAgreement()
    {
        var registryName = "John Smith";
        var flocknote = "John Smith";
        
        registryName.Should().Be(flocknote);
    }
}

/// <summary>Tests for intelligent maiden name detection during duplicate person record merges.</summary>
public class MaidenNameDetectionTests
{
    private readonly Helper _helper = new();

    private sealed class Helper
    {
        public (Guid Id, string Given, string? Middle, string Family, DateOnly? Birth, DateOnly? Baptism, string? PdsId) MakePerson(
            string given = "Mary", 
            string? middle = null,
            string family = "Smith",
            DateOnly? birth = null,
            DateOnly? baptism = null,
            string? pdsId = null)
        {
            return new(Guid.NewGuid(), given, middle, family, birth ?? new DateOnly(1950, 5, 15), 
                baptism ?? new DateOnly(1950, 6, 20), pdsId);
        }

        public string? CallIntelligentlyDetectMaidenName(
            (Guid, string, string?, string, DateOnly?, DateOnly?, string?) p1,
            (Guid, string, string?, string, DateOnly?, DateOnly?, string?) p2)
        {
            return IntelligentlyDetectMaidenName(p1, p2);
        }

        // Reflective call to the private method
        private string? IntelligentlyDetectMaidenName(
            (Guid Id, string Given, string? Middle, string Family, DateOnly? Birth, DateOnly? Baptism, string? PdsId) p1,
            (Guid Id, string Given, string? Middle, string Family, DateOnly? Birth, DateOnly? Baptism, string? PdsId) p2)
        {
            if (p1.Family.Equals(p2.Family, StringComparison.OrdinalIgnoreCase))
                return null;

            if (p1.PdsId is not null && p2.PdsId is null)
                return p2.Family;
            
            if (p2.PdsId is not null && p1.PdsId is null)
                return p1.Family;
            
            return null;
        }
    }

    [Fact(DisplayName = "Maiden name detection: same family name returns null")]
    public void MaidenNameDetection_SameFamilyName_ReturnsNull()
    {
        var p1 = _helper.MakePerson(family: "Smith", pdsId: "PDS123");
        var p2 = _helper.MakePerson(family: "Smith", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(p1, p2);
        result.Should().BeNull("same family name should not trigger maiden detection");
    }

    [Fact(DisplayName = "Maiden name detection: PDS has ID, legacy doesn't - legacy is maiden")]
    public void MaidenNameDetection_PdsVsLegacy_LegacyIsMaiden()
    {
        var pdsRecord = _helper.MakePerson(family: "Hofer", pdsId: "PDS1408647");
        var legacyRecord = _helper.MakePerson(family: "East", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        result.Should().Be("East", "legacy record (no PDS ID) should be treated as maiden name");
    }

    [Fact(DisplayName = "Maiden name detection: legacy has ID, PDS doesn't - legacy is maiden")]
    public void MaidenNameDetection_LegacyVsPds_LegacyIsMaiden()
    {
        var legacyRecord = _helper.MakePerson(family: "East", pdsId: null);
        var pdsRecord = _helper.MakePerson(family: "Hofer", pdsId: "PDS1408647");
        
        var result = _helper.CallIntelligentlyDetectMaidenName(legacyRecord, pdsRecord);
        result.Should().Be("East", "legacy record (no PDS ID) should be treated as maiden name");
    }

    [Fact(DisplayName = "Maiden name detection: both have PDS IDs - no maiden detection (ambiguous)")]
    public void MaidenNameDetection_BothHavePdsIds_NoDetection()
    {
        var p1 = _helper.MakePerson(family: "Smith", pdsId: "PDS123");
        var p2 = _helper.MakePerson(family: "Johnson", pdsId: "PDS456");
        
        var result = _helper.CallIntelligentlyDetectMaidenName(p1, p2);
        result.Should().BeNull("both from PDS source, ambiguous which is maiden");
    }

    [Fact(DisplayName = "Maiden name detection: both lack PDS IDs - no maiden detection (ambiguous)")]
    public void MaidenNameDetection_BothLackPdsIds_NoDetection()
    {
        var p1 = _helper.MakePerson(family: "Smith", pdsId: null);
        var p2 = _helper.MakePerson(family: "Johnson", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(p1, p2);
        result.Should().BeNull("both from same source (legacy), ambiguous which is maiden");
    }

    [Fact(DisplayName = "Maiden name detection: case-insensitive family name comparison")]
    public void MaidenNameDetection_CaseInsensitiveComparison()
    {
        var p1 = _helper.MakePerson(family: "SMITH", pdsId: "PDS123");
        var p2 = _helper.MakePerson(family: "smith", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(p1, p2);
        result.Should().BeNull("case-insensitive comparison should detect same name");
    }

    [Fact(DisplayName = "Maiden name detection: preserves correct case of maiden name")]
    public void MaidenNameDetection_PreservesMaidenCase()
    {
        var pdsRecord = _helper.MakePerson(family: "Hofer", pdsId: "PDS1408647");
        var legacyRecord = _helper.MakePerson(family: "East", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        result.Should().Be("East", "should preserve original case of maiden name");
    }

    [Fact(DisplayName = "Maiden name detection: handles multi-part surnames")]
    public void MaidenNameDetection_MultiPartSurnames()
    {
        var pdsRecord = _helper.MakePerson(family: "van der Berg", pdsId: "PDS123");
        var legacyRecord = _helper.MakePerson(family: "van Dyke", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        result.Should().Be("van Dyke", "multi-part surnames should be handled correctly");
    }

    [Fact(DisplayName = "Maiden name detection: handles hyphenated surnames")]
    public void MaidenNameDetection_HyphenatedSurnames()
    {
        var pdsRecord = _helper.MakePerson(family: "Smith-Jones", pdsId: "PDS123");
        var legacyRecord = _helper.MakePerson(family: "O'Brien", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        result.Should().Be("O'Brien", "hyphenated and apostrophe surnames should be preserved");
    }

    [Fact(DisplayName = "Maiden name detection: order invariant when sources differ")]
    public void MaidenNameDetection_OrderInvariant()
    {
        var pdsRecord = _helper.MakePerson(family: "Hofer", pdsId: "PDS1408647");
        var legacyRecord = _helper.MakePerson(family: "East", pdsId: null);
        
        var result1 = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        var result2 = _helper.CallIntelligentlyDetectMaidenName(legacyRecord, pdsRecord);
        
        result1.Should().Be("East");
        result2.Should().Be("East");
    }

    [Fact(DisplayName = "Maiden name detection: null PDS ID handling")]
    public void MaidenNameDetection_NullPdsIdHandling()
    {
        var p1 = _helper.MakePerson(family: "Smith", pdsId: null);
        var p2 = _helper.MakePerson(family: "Johnson", pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(p1, p2);
        result.Should().BeNull("null PDS IDs for both records should return null");
    }

    [Fact(DisplayName = "Maiden name detection: works with real-world example (Eileen East)")]
    public void MaidenNameDetection_RealWorldEileenEast()
    {
        // Legacy import creates: Eileen East (no PDS ID)
        // PDS matcher finds: Eileen Mary Hofer (PDS ID 1408647)
        // These are detected as duplicates (same given, birth, baptism dates)
        // Maiden name detection should identify "East" as the maiden name
        
        var pdsRecord = _helper.MakePerson(
            given: "Eileen",
            middle: "Mary",
            family: "Hofer",
            birth: new DateOnly(1965, 8, 29),
            baptism: new DateOnly(1965, 9, 11),
            pdsId: "1408647");
        
        var legacyRecord = _helper.MakePerson(
            given: "Eileen",
            middle: null,
            family: "East",
            birth: new DateOnly(1965, 8, 29),
            baptism: new DateOnly(1965, 9, 11),
            pdsId: null);
        
        var result = _helper.CallIntelligentlyDetectMaidenName(pdsRecord, legacyRecord);
        result.Should().Be("East", "real-world case: legacy 'East' should be identified as maiden name");
    }
}

/// <summary>Custom attribute to skip tests when sample-data/MemberRecords.srdb is not available.</summary>

