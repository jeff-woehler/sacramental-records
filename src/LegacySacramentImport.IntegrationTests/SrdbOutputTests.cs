using SacramentalRecords.Domain;
using SacramentalRecords.Infrastructure;

namespace LegacySacramentImport.IntegrationTests;

/// <summary>Skips when the (git-ignored) sample-data/MemberRecords.srdb package is not present.</summary>
public sealed class SrdbSampleDataFactAttribute : FactAttribute
{
    public SrdbSampleDataFactAttribute()
    {
        if (SrdbSampleDataFixture.PackagePath is null) Skip = "sample-data/MemberRecords.srdb not found.";
    }
}

public sealed class SrdbSampleDataFixture : IAsyncLifetime
{
    public static readonly string? PackagePath = FindPackage();

    public IReadOnlyList<Person> People { get; private set; } = [];
    public ILookup<Guid, SacramentRecord> SacramentsByPerson { get; private set; } = Array.Empty<SacramentRecord>().ToLookup(s => s.PersonRecordId);

    public async Task InitializeAsync()
    {
        if (PackagePath is null) return;
        await using var store = new SqlitePackageStore(PackagePath, readOnly: true);
        People = await store.SearchPeopleAsync(string.Empty, CancellationToken.None);
        SacramentsByPerson = (await store.GetAllSacramentsAsync(CancellationToken.None)).ToLookup(s => s.PersonRecordId);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public IReadOnlyList<SacramentRecord> Sacraments(Person person) => SacramentsByPerson[person.RecordId].ToList();

    private static string? FindPackage()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "sample-data", "MemberRecords.srdb");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}

/// <summary>Integration tests that validate the final .srdb file output after all import stages complete via generate-srdb.ps1</summary>
public class SrdbOutputTests(SrdbSampleDataFixture data) : IClassFixture<SrdbSampleDataFixture>
{
    [SrdbSampleDataFact(DisplayName = "SRDB output: Eileen East was auto-merged during import and exists as single record")]
    public void EileenEast_AutoMergedDuringImport()
    {
        // The import process detected duplicate Eileen records with matching name and baptism date
        // and merged them during import-time duplicate detection, leaving only one record.
        var eileens = data.People.Where(p => p.GivenName == "Eileen" && (p.FamilyName == "East" || p.FamilyName == "Hofer")).ToList();
        eileens.Should().HaveCount(1, "import-time duplicate detection should auto-merge identical Eileen records into one");

        var eileen = eileens.Single();
        
        // The merged record should have all sacraments from both original records
        var sacraments = data.Sacraments(eileen).GroupBy(s => s.SacramentType).ToDictionary(g => g.Key, g => g.Count());
        sacraments.Should().ContainKey("baptism", "merged Eileen should have baptism sacrament");
        sacraments.Should().ContainKey("first_communion", "merged Eileen should have first communion");
        sacraments.Should().ContainKey("confirmation", "merged Eileen should have confirmation");
        sacraments.Should().ContainKey("marriage", "merged Eileen should have marriage sacrament(s)");
    }

    [SrdbSampleDataFact(DisplayName = "SRDB output: Eileen family name is either East or Hofer after merge")]
    public void EileenEast_FamilyNameIsEastOrHofer()
    {
        var eileen = data.People.SingleOrDefault(p => p.GivenName == "Eileen" && (p.FamilyName == "East" || p.FamilyName == "Hofer"));
        
        eileen.Should().NotBeNull("Eileen should exist in the imported data");
        eileen!.FamilyName.Should().BeOneOf("East", "Hofer", 
            "merged Eileen record should have either the legacy name (East) or PDS name (Hofer)");
    }

    [SrdbSampleDataFact(DisplayName = "Eileen East has a maiden name populated")]
    public void EileenEast_HasMaidenName()
    {
        var eileen = data.People.SingleOrDefault(p => p.GivenName == "Eileen" && (p.FamilyName == "East" || p.FamilyName == "Hofer"));
        eileen.Should().NotBeNull();
        eileen!.MaidenName.Should().NotBeNullOrWhiteSpace();
    }

    [SrdbSampleDataFact(DisplayName = "Eileen East has a birth date, baptism date, location")]
    public void EileenEast_HasBirthDateBaptismDateAndLocation()
    {
        var eileen = data.People.SingleOrDefault(p => p.GivenName == "Eileen" && (p.FamilyName == "East" || p.FamilyName == "Hofer"));
        eileen.Should().NotBeNull();
        
        eileen!.BirthDate.Should().NotBeNull();
        eileen.BaptismDate.Should().NotBeNull();
        
        var sacraments = data.Sacraments(eileen);
        var sacramentWithLocation = sacraments.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s.Place));
        sacramentWithLocation.Should().NotBeNull();
    }

    [SrdbSampleDataFact(DisplayName = "Eileen East has a middle name 'Mary'")]
    public void EileenEast_HasMiddleNameMary()
    {
        var eileen = data.People.SingleOrDefault(p => p.GivenName == "Eileen" && (p.FamilyName == "East" || p.FamilyName == "Hofer"));
        eileen.Should().NotBeNull();
        eileen!.MiddleName.Should().Be("Mary");
    }
}
