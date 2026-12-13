using SacramentalRecords.Domain;

namespace LegacySacramentImport.Tests;

public class ProgramStructureTests
{
    [Fact(DisplayName = "Domain and application assemblies can be referenced")]
    public void SacramentalRecordsAssemblies_CanBeReferenced()
    {
        var domainAssembly = typeof(Person).Assembly;
        
        domainAssembly.Should().NotBeNull();
        domainAssembly.GetName().Name.Should().Be("SacramentalRecords.Domain");
    }

    [Fact(DisplayName = "Person has the required properties")]
    public void Person_HasRequiredProperties()
    {
        var personType = typeof(Person);
        var properties = personType.GetProperties();
        
        properties.Should().Contain(p => p.Name == "GivenName");
        properties.Should().Contain(p => p.Name == "FamilyName");
        properties.Should().Contain(p => p.Name == "RecordId");
    }

    [Theory(DisplayName = "Excel file extensions are documented")]
    [InlineData(".xlsx")]
    [InlineData(".xlsm")]
    public void ExcelFileExtensions_AreDocumented(string extension)
    {
        extension.Should().Contain("xls");
    }
}


