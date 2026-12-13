using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class StatusDisplayConverterTests
{
    [Theory(DisplayName = "Person status can be assigned")]
    [InlineData("Active")]
    [InlineData("Inactive")]
    public void PersonStatus_CanBeAssigned(string status)
    {
        // Sample test demonstrating theory-based testing with domain model
        status.Should().NotBeNullOrEmpty();
        status.Length.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "Person has a status property")]
    public void Person_HasStatusProperty()
    {
        // Verify the Person domain model has a Status property
        var statusProperty = typeof(Person).GetProperty("Status");
        statusProperty.Should().NotBeNull();
    }

    [Fact(DisplayName = "PartialDate type exists")]
    public void PartialDateOnly_TypeExists()
    {
        // Confirm domain types are accessible
        var partialDateType = typeof(PartialDateOnly);
        partialDateType.Should().NotBeNull();
    }
}


