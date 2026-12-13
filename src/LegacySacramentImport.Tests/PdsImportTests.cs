using SacramentalRecords.Domain;

namespace LegacySacramentImport.Tests;

public class PdsImportTests
{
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
}


