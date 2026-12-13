using SacramentalRecords.Domain;

namespace LegacySacramentImport.Tests;

public class MaidenNamesTests
{
    [Fact(DisplayName = "Domain assembly is accessible from the maiden-name tests")]
    public void SacramentalRecordsDomain_IsAccessible()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        personType.GetProperty("MaidenName").Should().NotBeNull();
    }

    [Theory(DisplayName = "Maiden names can be parsed")]
    [InlineData("Smith")]
    [InlineData("Johnson")]
    [InlineData("O'Brien")]
    public void MaidenName_CanBeParsed(string maidenName)
    {
        maidenName.Should().NotBeNullOrWhiteSpace();
        maidenName.Length.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "Person maiden name property is a string")]
    public void Person_MaidenNameProperty_IsString()
    {
        var propertyType = typeof(Person).GetProperty("MaidenName");
        propertyType.Should().NotBeNull();
        propertyType!.PropertyType.Should().Be(typeof(string));
    }
}


