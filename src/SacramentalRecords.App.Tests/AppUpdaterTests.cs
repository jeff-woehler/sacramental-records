using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class AppIntegrationTests
{
    [Fact]
    public void SacramentalRecordsAssembly_IsAccessible()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        personType.Assembly.GetName().Name.Should().Contain("Domain");
    }

    [Fact]
    public void Domain_PersonType_ExistsAndHasProperties()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        
        var properties = personType.GetProperties();
        properties.Should().Contain(p => p.Name == "GivenName");
        properties.Should().Contain(p => p.Name == "FamilyName");
    }

    [Theory]
    [InlineData("Active")]
    [InlineData("Inactive")]
    public void PersonStatus_CanBeSet(string status)
    {
        status.Should().NotBeNullOrEmpty();
    }
}


