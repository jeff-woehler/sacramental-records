using SacramentalRecords.Domain;

namespace SacramentalRecords.App.Tests;

public class MergeServiceTests
{
    [Fact(DisplayName = "Person type exists")]
    public void Person_TypeExists()
    {
        // Test that core domain types are accessible
        var personType = typeof(Person);
        personType.Should().NotBeNull();
    }

    [Fact(DisplayName = "Sacrament record type exists")]
    public void SacramentRecord_TypeExists()
    {
        // Demonstrates that domain model types are available for testing
        var sacramentType = typeof(SacramentRecord);
        sacramentType.Should().NotBeNull();
    }

    [Fact(DisplayName = "Person can be created with required properties")]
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

    private static Person NewPerson(string status = "historical", DateOnly? baptismDate = null, string? baptismChurch = null) =>
        new(Guid.NewGuid(), "Eileen", null, "East", null, null, null, baptismDate, baptismChurch, status, null, null, DateTimeOffset.UtcNow);

    private static SacramentRecord NewSacrament(Person owner, string type, DateOnly? date, string? place = null, string? minister = null) =>
        new(Guid.NewGuid(), owner.RecordId, type, date, null, place, minister, null, null, null, null, false,
            null, null, null, null, null, null, null, DateTimeOffset.UtcNow);

    [Theory(DisplayName = "Merged status defaults to active member, otherwise keeps the left value")]
    [InlineData("historical", "active_member", 1)]
    [InlineData("active_member", "historical", 0)]
    [InlineData("historical", "deceased", 0)]
    public void Status_DefaultsToActiveMember_OtherwiseLeft(string left, string right, int expectedIndex)
    {
        var plan = MergeService.CreatePlan(NewPerson(left), NewPerson(right), [], []);

        var status = plan.PersonConflicts.Single(c => c.FieldName == nameof(Person.Status));
        status.DefaultIndex.Should().Be(expectedIndex);
        MergeService.Resolve(plan).Person.Status.Should().Be(expectedIndex == 0 ? left : right);
    }

    [Fact(DisplayName = "Sacraments only on person 2 are moved even without conflicts")]
    public void Person2OnlySacraments_AreMovedEvenWithoutConflicts()
    {
        var p1 = NewPerson();
        var p2 = p1 with { RecordId = Guid.NewGuid() };
        var marriage = NewSacrament(p2, "marriage", new DateOnly(1989, 6, 17));

        var plan = MergeService.CreatePlan(p1, p2, [], [marriage]);
        var outcome = MergeService.Resolve(plan);

        plan.RequiresReview.Should().BeFalse();
        outcome.SacramentsToSave.Should().ContainSingle()
            .Which.Should().Be(marriage with { PersonRecordId = p1.RecordId });
        outcome.SacramentIdsToDelete.Should().BeEmpty();
        outcome.DeletedPersonId.Should().Be(p2.RecordId);
    }

    [Fact(DisplayName = "Same type and date keeps person 1's record and deletes the duplicate")]
    public void SameTypeAndDate_KeepsPerson1RecordAndDeletesDuplicate()
    {
        var p1 = NewPerson();
        var p2 = NewPerson();
        var date = new DateOnly(1965, 8, 29);
        var b1 = NewSacrament(p1, "baptism", date, "St. Joseph");
        var b2 = NewSacrament(p2, "baptism", date, "St. Joseph");

        var outcome = MergeService.Resolve(MergeService.CreatePlan(p1, p2, [b1], [b2]));

        outcome.SacramentsToSave.Should().BeEmpty();
        outcome.SacramentIdsToDelete.Should().Equal(b2.RecordId);
    }

    [Fact(DisplayName = "Missing date dedups on type only and defaults to the known date")]
    public void MissingDate_DedupsOnTypeOnly_AndDefaultsToKnownDate()
    {
        var p1 = NewPerson();
        var p2 = NewPerson();
        var undated = NewSacrament(p1, "baptism", null);
        var dated = NewSacrament(p2, "baptism", new DateOnly(2021, 6, 21));

        var plan = MergeService.CreatePlan(p1, p2, [undated], [dated]);
        var outcome = MergeService.Resolve(plan);

        plan.SacramentGroups.Should().ContainSingle().Which.Candidates.Should().HaveCount(2);
        outcome.SacramentsToSave.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { undated.RecordId, SacramentDate = (DateOnly?)new DateOnly(2021, 6, 21) });
        outcome.SacramentIdsToDelete.Should().Equal(dated.RecordId);
    }

    [Fact(DisplayName = "Different dates with the same type are kept separately")]
    public void DifferentDates_SameType_AreKeptSeparately()
    {
        var p1 = NewPerson();
        var p2 = NewPerson();
        var m1 = NewSacrament(p1, "marriage", new DateOnly(2025, 8, 9));
        var m2 = NewSacrament(p2, "marriage", new DateOnly(1989, 6, 17));

        var plan = MergeService.CreatePlan(p1, p2, [m1], [m2]);
        var outcome = MergeService.Resolve(plan);

        plan.SacramentGroups.Should().HaveCount(2);
        outcome.SacramentIdsToDelete.Should().BeEmpty();
        outcome.SacramentsToSave.Should().ContainSingle().Which.RecordId.Should().Be(m2.RecordId);
    }

    [Fact(DisplayName = "Field-level choices are applied to the surviving record")]
    public void FieldLevelChoice_AppliesChosenValuesToSurvivingRecord()
    {
        var p1 = NewPerson();
        var p2 = NewPerson();
        var date = new DateOnly(1965, 8, 29);
        var b1 = NewSacrament(p1, "baptism", date, "St. Joseph, Jasper, IN", "Rev. Scheller");
        var b2 = NewSacrament(p2, "baptism", date, "Saint Joseph Catholic Church - Jasper", null);

        var plan = MergeService.CreatePlan(p1, p2, [b1], [b2]);
        var group = plan.SacramentGroups.Single();
        group.Conflicts.Select(c => c.FieldName).Should().BeEquivalentTo(nameof(SacramentRecord.Place), nameof(SacramentRecord.Minister));
        group.Conflicts.Single(c => c.FieldName == nameof(SacramentRecord.Minister)).DefaultIndex.Should().Be(0);

        var choices = new Dictionary<int, IReadOnlyDictionary<string, int>>
        {
            [0] = new Dictionary<string, int> { [nameof(SacramentRecord.Place)] = 1 }
        };
        var saved = MergeService.Resolve(plan, sacramentChoices: choices).SacramentsToSave.Single();

        saved.RecordId.Should().Be(b1.RecordId);
        saved.Place.Should().Be(b2.Place);
        saved.Minister.Should().Be(b1.Minister);
    }

    [Fact(DisplayName = "Person-level baptism is offered as a candidate but never creates a record")]
    public void PersonFieldBaptism_IsOfferedAsCandidate_ButNeverCreatesARecord()
    {
        var date = new DateOnly(1965, 8, 29);
        var p1 = NewPerson();
        var p2 = NewPerson(baptismDate: date, baptismChurch: "St. Joseph, Jasper");
        var b1 = NewSacrament(p1, "baptism", date);

        var plan = MergeService.CreatePlan(p1, p2, [b1], []);
        var group = plan.SacramentGroups.Single();
        group.CandidateLabels.Should().Equal("Person 1", "Person 2 (person fields)");

        var outcome = MergeService.Resolve(plan);
        outcome.SacramentsToSave.Should().ContainSingle().Which.Should().BeEquivalentTo(new { b1.RecordId, Place = "St. Joseph, Jasper" });
        outcome.SacramentIdsToDelete.Should().BeEmpty();

        var onlyPersonFields = MergeService.CreatePlan(NewPerson(), p2, [], []);
        onlyPersonFields.SacramentGroups.Should().BeEmpty();
    }

    [Fact(DisplayName = "Existing duplicates within person 1 are consolidated")]
    public void ExistingDuplicatesWithinPerson1_AreConsolidated()
    {
        var p1 = NewPerson();
        var p2 = NewPerson();
        var date = new DateOnly(1979, 4, 29);
        var c1 = NewSacrament(p1, "confirmation", date, "St. Joseph");
        var c2 = NewSacrament(p1, "confirmation", date, "St. Joseph");

        var plan = MergeService.CreatePlan(p1, p2, [c1, c2], []);

        plan.SacramentGroups.Single().CandidateLabels.Should().Equal("Person 1 (#1)", "Person 1 (#2)");
        MergeService.Resolve(plan).SacramentIdsToDelete.Should().Equal(c2.RecordId);
    }
}


