using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class MergeServiceTests
{
    [Fact]
    public void Person_TypeExists()
    {
        // Test that core domain types are accessible
        var personType = typeof(Person);
        personType.Should().NotBeNull();
    }

    [Fact]
    public void SacramentRecord_TypeExists()
    {
        // Demonstrates that domain model types are available for testing
        var sacramentType = typeof(SacramentRecord);
        sacramentType.Should().NotBeNull();
    }

    [Fact]
    public void Person_CanBeCreatedWithRequiredProperties()
    {
        // Verify Person record can be created
        var person = new Person(
            RecordId: Guid.NewGuid(),
            GivenName: "John",
            MiddleName: null,
            FamilyName: "Smith",
            BirthDate: null,
            ChurchDbId: null,
            BirthCity: null,
            BaptismDate: null,
            BaptismChurch: null,
            Status: "Active",
            PdsMemberId: null,
            FlocknoteId: null,
            UpdatedUtc: DateTimeOffset.UtcNow,
            MaidenName: null
        );

        person.Should().NotBeNull();
        person.GivenName.Should().Be("John");
        person.FamilyName.Should().Be("Smith");
    }
}


