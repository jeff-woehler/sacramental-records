using SacramentalRecords.Domain;
using SacramentalRecords.Infrastructure;

namespace SacramentalRecords.App.Tests;

/// <summary>Skips when the (git-ignored) sample-data/MemberRecords.srdb package is not present.</summary>
public sealed class SampleDataFactAttribute : FactAttribute
{
    public SampleDataFactAttribute()
    {
        if (SampleDataFixture.PackagePath is null) Skip = "sample-data/MemberRecords.srdb not found.";
    }
}

public sealed class SampleDataFixture : IAsyncLifetime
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

public class MergeSampleDataTests(SampleDataFixture data) : IClassFixture<SampleDataFixture>
{
    [SampleDataFact(DisplayName = "Sample data: Eileen East merge shows person 2's baptism and leaves no duplicates")]
    public void EileenEast_MergeShowsPerson2BaptismAndLeavesNoDuplicates()
    {
        var eileens = data.People.Where(p => p.GivenName == "Eileen" && p.FamilyName == "East").ToList();
        eileens.Should().HaveCount(2);

        // Merge in both selection orders: the result must be the same apart from which record id survives.
        foreach (var (p1, p2) in new[] { (eileens[0], eileens[1]), (eileens[1], eileens[0]) })
        {
            var plan = MergeService.CreatePlan(p1, p2, data.Sacraments(p1), data.Sacraments(p2));
            var outcome = MergeService.Resolve(plan);
            var merged = ApplyOutcome(plan, outcome, data.Sacraments(p1), data.Sacraments(p2));

            var baptism = plan.SacramentGroups.Single(g => g.SacramentType == "baptism");
            baptism.Candidates.Select(c => c.PersonIndex).Should().Contain([0, 1], "both people's baptism data must be reviewable");

            outcome.Person.Status.Should().Be(MergeService.ActiveMemberStatus);
            merged.Where(s => s.PersonRecordId != p1.RecordId).Should().BeEmpty();
            merged.GroupBy(s => s.SacramentType).ToDictionary(g => g.Key, g => g.Count()).Should().BeEquivalentTo(
                new Dictionary<string, int> { ["baptism"] = 1, ["first_communion"] = 1, ["confirmation"] = 1, ["marriage"] = 2 });
        }
    }

    /// <summary>
    /// Merges at least 10% of all same-name person pairs in the sample package (every 10th pair, deterministic order)
    /// and checks that no sacrament is lost, nothing is invented, and no duplicates remain.
    /// </summary>
    [SampleDataFact(DisplayName = "Sample data: merging a 10% sample of same-name pairs loses nothing and leaves no duplicates")]
    public void SameNamePairs_TenPercentSample_MergeWithoutLossOrDuplicates()
    {
        var pairs = data.People
            .GroupBy(p => (Given: p.GivenName.Trim().ToLowerInvariant(), Family: p.FamilyName.Trim().ToLowerInvariant()))
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key.Family).ThenBy(g => g.Key.Given)
            .SelectMany(g =>
            {
                var members = g.OrderBy(p => p.RecordId).ToList();
                return from i in Enumerable.Range(0, members.Count)
                       from j in Enumerable.Range(i + 1, members.Count - i - 1)
                       select (members[i], members[j]);
            })
            .ToList();
        var sample = pairs.Where((_, index) => index % 10 == 0).ToList();

        pairs.Should().NotBeEmpty();
        sample.Count.Should().BeGreaterThanOrEqualTo((int)Math.Ceiling(pairs.Count * 0.10));

        var mergedWithSacraments = 0;
        foreach (var (p1, p2) in sample)
        {
            var s1 = data.Sacraments(p1);
            var s2 = data.Sacraments(p2);
            var plan = MergeService.CreatePlan(p1, p2, s1, s2);

            var outcome = MergeService.Resolve(plan);
            var merged = ApplyOutcome(plan, outcome, s1, s2);
            AssertAccountedFor(p1, s1, s2, outcome, merged);
            AssertNoDuplicates(p1, p2, merged);
            if (MergeService.IsActiveMember(p1.Status) || MergeService.IsActiveMember(p2.Status))
                outcome.Person.Status.Should().Be(MergeService.ActiveMemberStatus, $"{p1.RecordId} + {p2.RecordId}");

            // Picking the last candidate for every field must also be a valid merge.
            var lastChoices = plan.SacramentGroups
                .Select((g, i) => (i, (IReadOnlyDictionary<string, int>)g.Conflicts.ToDictionary(c => c.FieldName, c => c.Values.Count - 1)))
                .ToDictionary(x => x.i, x => x.Item2);
            var personLast = plan.PersonConflicts.ToDictionary(c => c.FieldName, _ => 1);
            var alternate = MergeService.Resolve(plan, personLast, lastChoices);
            AssertAccountedFor(p1, s1, s2, alternate, ApplyOutcome(plan, alternate, s1, s2));

            if (s1.Count + s2.Count > 0) mergedWithSacraments++;
        }

        mergedWithSacraments.Should().BeGreaterThan(0);
    }

    private static List<SacramentRecord> ApplyOutcome(MergePlan plan, MergeOutcome outcome, IReadOnlyList<SacramentRecord> s1, IReadOnlyList<SacramentRecord> s2)
    {
        var deleted = outcome.SacramentIdsToDelete.ToHashSet();
        var result = s1.Concat(s2).Where(s => !deleted.Contains(s.RecordId)).ToDictionary(s => s.RecordId);
        foreach (var saved in outcome.SacramentsToSave) result[saved.RecordId] = saved;
        return result.Values.ToList();
    }

    private static void AssertAccountedFor(Person p1, IReadOnlyList<SacramentRecord> s1, IReadOnlyList<SacramentRecord> s2, MergeOutcome outcome, List<SacramentRecord> merged)
    {
        var originalIds = s1.Concat(s2).Select(s => s.RecordId).ToHashSet();
        outcome.SacramentsToSave.Where(s => !originalIds.Contains(s.RecordId)).Should().BeEmpty("merging must not invent records");
        outcome.SacramentIdsToDelete.Where(id => !originalIds.Contains(id)).Should().BeEmpty();
        outcome.SacramentIdsToDelete.Should().OnlyHaveUniqueItems();
        merged.Where(s => s.PersonRecordId != p1.RecordId).Should().BeEmpty("records left on person 2 would be lost when person 2 is deleted");
        (merged.Count + outcome.SacramentIdsToDelete.Count).Should().Be(originalIds.Count);
        outcome.Person.RecordId.Should().Be(p1.RecordId);
    }

    private static void AssertNoDuplicates(Person p1, Person p2, List<SacramentRecord> merged)
    {
        foreach (var byType in merged.GroupBy(s => MergeService.SacramentTypeKey(s.SacramentType)))
        {
            var records = byType.ToList();
            if (records.Count < 2) continue;
            records.Where(s => s.SacramentDate == null).Should().BeEmpty($"undated {byType.Key} must merge with its type ({p1.RecordId} + {p2.RecordId})");
            records.Select(s => s.SacramentDate).Should().OnlyHaveUniqueItems($"{byType.Key} duplicated ({p1.RecordId} + {p2.RecordId})");
        }
    }
}
