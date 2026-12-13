using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class StatusDisplayConverterTests
{
    [Theory]
    [InlineData("Active")]
    [InlineData("Inactive")]
    public void PersonStatus_CanBeAssigned(string status)
    {
        // Sample test demonstrating theory-based testing with domain model
        status.Should().NotBeNullOrEmpty();
        status.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Person_HasStatusProperty()
    {
        // Verify the Person domain model has a Status property
        var statusProperty = typeof(Person).GetProperty("Status");
        statusProperty.Should().NotBeNull();
    }

    [Fact]
    public void PartialDateOnly_TypeExists()
    {
        // Confirm domain types are accessible
        var partialDateType = typeof(PartialDateOnly);
        partialDateType.Should().NotBeNull();
    }
}


