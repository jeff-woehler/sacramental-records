using SacramentalRecords.Domain;
using Xunit;

namespace SacramentalRecords.Infrastructure.Tests;

public class LocalWorkbookStoreSearchTests
{
    private static readonly Type LocalWorkbookStoreType = typeof(LocalWorkbookStore);
    private static readonly System.Reflection.MethodInfo MatchesNameSearchMethod = 
        LocalWorkbookStoreType.GetMethod("MatchesNameSearch", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
        ?? throw new InvalidOperationException("MatchesNameSearch method not found");

    private static bool MatchesNameSearch(Person person, string search)
    {
        return (bool)MatchesNameSearchMethod.Invoke(null, new object[] { person, search })!;
    }

    private static Person CreatePerson(string given, string? middle, string family, string? maiden = null, string? pds = null, string? flocknote = null)
    {
        return new Person(
            RecordId: Guid.NewGuid(),
            GivenName: given,
            MiddleName: middle,
            FamilyName: family,
            BirthDate: null,
            ChurchDbId: null,
            BirthCity: null,
            BaptismDate: null,
            BaptismChurch: null,
            Status: "Active",
            PdsMemberId: pds,
            FlocknoteId: flocknote,
            UpdatedUtc: DateTimeOffset.UtcNow,
            MaidenName: maiden
        );
    }

    [Theory(DisplayName = "Name search matches valid name combinations")]
    [InlineData("John", "John", "", "Smith")]
    [InlineData("Smith", "", "", "Smith")]
    [InlineData("John Smith", "John", "", "Smith")]
    [InlineData("John James Smith", "John", "James", "Smith")]
    [InlineData("James Smith", "John", "James", "Smith")]
    [InlineData("Eileen East", "Eileen", "Marie", "East")] // First Last with a middle name on record
    [InlineData("john", "John", "", "Smith")] // Case-insensitive
    [InlineData("SMITH", "", "", "Smith")] // Case-insensitive
    public void MatchesNameSearch_WithValidCombinations_ReturnsTrue(string search, string given, string middle, string family)
    {
        var person = CreatePerson(given, middle.Length > 0 ? middle : null, family);
        Assert.True(MatchesNameSearch(person, search));
    }

    [Theory(DisplayName = "Name search rejects non-matching terms")]
    [InlineData("Jane", "John", "", "Smith")]
    [InlineData("Jones", "", "", "Smith")]
    [InlineData("Jane Smith", "John", "", "Smith")]
    [InlineData("Robert Williams", "John", "James", "Smith")]
    public void MatchesNameSearch_WithNonMatchingSearch_ReturnsFalse(string search, string given, string middle, string family)
    {
        var person = CreatePerson(given, middle.Length > 0 ? middle : null, family);
        Assert.False(MatchesNameSearch(person, search));
    }

    [Fact(DisplayName = "Empty name search matches everyone")]
    public void MatchesNameSearch_WithEmptySearch_ReturnsTrue()
    {
        var person = CreatePerson("John", "James", "Smith");
        Assert.True(MatchesNameSearch(person, ""));
        Assert.True(MatchesNameSearch(person, "   "));
    }

    [Fact(DisplayName = "Name search still matches when name parts are whitespace only")]
    public void MatchesNameSearch_WithWhitespaceOnlyNames_StillMatches()
    {
        var person = CreatePerson("John", null, "Smith");
        Assert.True(MatchesNameSearch(person, "John"));
        Assert.True(MatchesNameSearch(person, "Smith"));
    }
}

