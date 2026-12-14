namespace LegacySacramentImport.Tests;

/// <summary>
/// Unit tests for SacramentMergeLogic.
/// Validates that merging sacrament records preserves data: merged.PopulatedCount >= max(existing, incoming).
/// </summary>
public class SacramentMergeLogicTests
{
    private static Dictionary<string, string?> CreateRecord(params (string Field, string? Value)[] fields)
    {
        var dict = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (field, value) in fields)
            dict[field] = value;
        return dict;
    }

    // Helper to access the internal SacramentMergeLogic class via reflection
    private static Type GetSacramentMergeLogicType()
    {
        // Program class is in the global namespace, internal
        var programType = Type.GetType("Program, LegacySacramentImport");
        if (programType == null)
            throw new InvalidOperationException("Program type not found");
        
        var mergeLogicType = programType.GetNestedType("SacramentMergeLogic", System.Reflection.BindingFlags.NonPublic);
        if (mergeLogicType == null)
            throw new InvalidOperationException("SacramentMergeLogic type not found");
        return mergeLogicType;
    }

    private static List<string> DetermineFieldsToFill(
        Dictionary<string, string?> existing,
        Dictionary<string, string?> incoming)
    {
        var method = GetSacramentMergeLogicType().GetMethod("DetermineFieldsToFill", 
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        return (List<string>)method!.Invoke(null, [existing, incoming])!;
    }

    private static int CountPopulatedFields(Dictionary<string, string?> record)
    {
        var method = GetSacramentMergeLogicType().GetMethod("CountPopulatedFields",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        return (int)method!.Invoke(null, [record])!;
    }

    private static Dictionary<string, string?> MergeRecords(
        Dictionary<string, string?> existing,
        Dictionary<string, string?> incoming)
    {
        var method = GetSacramentMergeLogicType().GetMethod("MergeRecords",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        return (Dictionary<string, string?>)method!.Invoke(null, [existing, incoming])!;
    }

    [Fact(DisplayName = "No data loss: merged record has at least as many populated fields as the source with the most")]
    public void MergeRecords_NoDataLoss_WhenMergingPartialRecords()
    {
        // Arrange: existing has 3 fields, incoming has 2 different fields
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", "St. Mary's Church"),
            ("Minister", "Fr. Smith")
            // Name, Details, etc. are null
        );
        
        var incoming = CreateRecord(
            ("Name", "Holy Communion"),
            ("SponsorOne", "John Doe")
            // SacramentDate, Place, Minister will NOT overwrite
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: Data preservation axiom
        var existingCount = CountPopulatedFields(existing);     // 3
        var incomingCount = CountPopulatedFields(incoming);     // 2
        var mergedCount = CountPopulatedFields(merged);         // 5

        mergedCount.Should().BeGreaterThanOrEqualTo(Math.Max(existingCount, incomingCount));
        
        // Specifically: should have all 5 fields (3 from existing + 2 new from incoming)
        mergedCount.Should().Be(5);
    }

    [Fact(DisplayName = "No overwrite: existing populated fields are never replaced")]
    public void MergeRecords_NeverOverwritesExistingData()
    {
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", "St. Mary's Church")
        );
        
        var incoming = CreateRecord(
            ("SacramentDate", "2000-06-20"),  // Different date - should NOT overwrite
            ("Place", "St. Paul's Church"),    // Different place - should NOT overwrite
            ("Name", "Communion")              // New field - should be added
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: existing values preserved, incoming new field added
        merged["SacramentDate"].Should().Be("1999-05-15");
        merged["Place"].Should().Be("St. Mary's Church");
        merged["Name"].Should().Be("Communion");
        
        // Data preserved: 3 populated fields (2 from existing, 1 new from incoming)
        CountPopulatedFields(merged).Should().Be(3);
    }

    [Fact(DisplayName = "Blank fields are filled with incoming data")]
    public void MergeRecords_FillsBlankFieldsFromIncoming()
    {
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", null),    // Blank
            ("Minister", "")    // Empty string
        );
        
        var incoming = CreateRecord(
            ("Place", "St. Mary's"),
            ("Minister", "Fr. Smith"),
            ("Name", "Baptism")
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: blanks filled, existing data preserved
        merged["Place"].Should().Be("St. Mary's");
        merged["Minister"].Should().Be("Fr. Smith");
        merged["Name"].Should().Be("Baptism");
        merged["SacramentDate"].Should().Be("1999-05-15");
        
        // Data preserved: 4 populated fields
        CountPopulatedFields(merged).Should().Be(4);
    }

    [Fact(DisplayName = "Complete records merge without loss")]
    public void MergeRecords_CompleteRecordStaysCombined()
    {
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", "St. Mary's"),
            ("Name", null)
        );
        
        var incoming = CreateRecord(
            ("Name", "Baptism")
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: data preservation
        var existingCount = CountPopulatedFields(existing);     // 2
        var incomingCount = CountPopulatedFields(incoming);     // 1
        var mergedCount = CountPopulatedFields(merged);         // 3

        mergedCount.Should().BeGreaterThanOrEqualTo(Math.Max(existingCount, incomingCount));
        mergedCount.Should().Be(3);
    }

    [Fact(DisplayName = "DetermineFieldsToFill returns only fillable fields")]
    public void DetermineFieldsToFill_ReturnsOnlyNullExistingFields()
    {
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", null),
            ("Name", "")
        );
        
        var incoming = CreateRecord(
            ("SacramentDate", "2000-01-01"),  // Should NOT be in fills (existing is populated)
            ("Place", "St. Mary's"),           // Should be in fills (existing is null)
            ("Name", "Baptism"),               // Should be in fills (existing is empty string)
            ("Minister", "Fr. Smith")          // Should be in fills (new field)
        );

        // Act
        var fills = DetermineFieldsToFill(existing, incoming);

        // Assert: only fillable fields returned
        fills.Should().HaveCount(3);
        fills.Should().Contain("Place");
        fills.Should().Contain("Name");
        fills.Should().Contain("Minister");
        fills.Should().NotContain("SacramentDate");  // Should NOT fill where existing is populated
    }

    [Fact(DisplayName = "CountPopulatedFields counts only non-empty values")]
    public void CountPopulatedFields_IgnoresNullAndWhitespace()
    {
        var record = CreateRecord(
            ("SacramentDate", "1999-05-15"),  // Populated
            ("Place", "St. Mary's"),           // Populated
            ("Name", null),                    // Null - not counted
            ("Minister", ""),                  // Empty string - not counted
            ("Details", "   ")                 // Whitespace only - not counted
        );

        // Act
        var count = CountPopulatedFields(record);

        // Assert
        count.Should().Be(2);
    }

    [Fact(DisplayName = "Empty record merges correctly")]
    public void MergeRecords_EmptyRecordAddingData()
    {
        var existing = CreateRecord();  // No fields
        
        var incoming = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", "St. Mary's")
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: all incoming data should be in merged
        var mergedCount = CountPopulatedFields(merged);
        mergedCount.Should().Be(2);
        merged["SacramentDate"].Should().Be("1999-05-15");
        merged["Place"].Should().Be("St. Mary's");
    }

    [Fact(DisplayName = "Incoming all-null record preserves existing")]
    public void MergeRecords_IncomingAllNullPreservesExisting()
    {
        var existing = CreateRecord(
            ("SacramentDate", "1999-05-15"),
            ("Place", "St. Mary's"),
            ("Name", "Baptism")
        );
        
        var incoming = CreateRecord(
            ("SacramentDate", null),
            ("Place", null),
            ("Name", null),
            ("Minister", null)
        );

        // Act
        var merged = MergeRecords(existing, incoming);

        // Assert: nothing changed (incoming had no data)
        var mergedCount = CountPopulatedFields(merged);
        mergedCount.Should().Be(3);  // Only existing fields remain
        merged["SacramentDate"].Should().Be("1999-05-15");
        merged["Place"].Should().Be("St. Mary's");
        merged["Name"].Should().Be("Baptism");
    }
}
