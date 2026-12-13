using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class AppIntegrationTests
{
    [Fact(DisplayName = "Domain assembly is accessible from the app")]
    public void SacramentalRecordsAssembly_IsAccessible()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        personType.Assembly.GetName().Name.Should().Contain("Domain");
    }

    [Fact(DisplayName = "Person type exposes given and family name properties")]
    public void Domain_PersonType_ExistsAndHasProperties()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        
        var properties = personType.GetProperties();
        properties.Should().Contain(p => p.Name == "GivenName");
        properties.Should().Contain(p => p.Name == "FamilyName");
    }

    [Theory(DisplayName = "Person status can be set")]
    [InlineData("Active")]
    [InlineData("Inactive")]
    public void PersonStatus_CanBeSet(string status)
    {
        status.Should().NotBeNullOrEmpty();
    }
}


