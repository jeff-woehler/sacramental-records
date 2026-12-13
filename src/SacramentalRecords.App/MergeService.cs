using SacramentalRecords.Domain;

namespace SacramentalRecords.App;

/// <summary>A field whose value differs between the merge candidates; <see cref="Values"/> holds one value per candidate column.</summary>
public sealed record FieldConflict(string FieldName, string Label, IReadOnlyList<object?> Values, int DefaultIndex);

/// <summary>
/// One sacrament record taking part in a merge. <see cref="FromPersonRecord"/> marks a baptism synthesized from the
/// person's BaptismDate/BaptismChurch fields when that person has no baptism entry of their own.
/// </summary>
public sealed record SacramentCandidate(SacramentRecord Record, int PersonIndex, bool FromPersonRecord);

/// <summary>Records from both people that describe the same sacrament and will be combined into one entry.</summary>
public sealed record SacramentMergeGroup(
    string SacramentType,
    IReadOnlyList<SacramentCandidate> Candidates,
    IReadOnlyList<string> CandidateLabels,
    IReadOnlyList<FieldConflict> Conflicts)
{
    public SacramentCandidate Survivor => Candidates.First(c => !c.FromPersonRecord);
    public int RealRecordCount => Candidates.Count(c => !c.FromPersonRecord);
}

public sealed record MergePlan(
    Person Person1,
    Person Person2,
    IReadOnlyList<FieldConflict> PersonConflicts,
    IReadOnlyList<SacramentMergeGroup> SacramentGroups)
{
    public bool RequiresReview => PersonConflicts.Count > 0 || SacramentGroups.Any(g => g.Conflicts.Count > 0);
}

/// <summary>Everything needed to persist a merge: person1 is kept (updated) and person2 is deleted.</summary>
public sealed record MergeOutcome(
    Person Person,
    Guid DeletedPersonId,
    IReadOnlyList<SacramentRecord> SacramentsToSave,
    IReadOnlyList<Guid> SacramentIdsToDelete);

public static class MergeService
{
    public const string ActiveMemberStatus = "active_member";

    private sealed record FieldAccessor<T>(string Name, string Label, Func<T, object?> Get, Func<T, object?, T> Set);

    private static readonly FieldAccessor<Person>[] PersonFields =
    [
        new(nameof(Person.GivenName), "Given name", p => p.GivenName, (p, v) => v is string s && !string.IsNullOrWhiteSpace(s) ? p with { GivenName = s } : p),
        new(nameof(Person.MiddleName), "Middle name", p => p.MiddleName, (p, v) => p with { MiddleName = (string?)v }),
        new(nameof(Person.FamilyName), "Family name", p => p.FamilyName, (p, v) => v is string s && !string.IsNullOrWhiteSpace(s) ? p with { FamilyName = s } : p),
        new(nameof(Person.MaidenName), "Maiden name", p => p.MaidenName, (p, v) => p with { MaidenName = (string?)v }),
        new(nameof(Person.BirthDate), "Birth date", p => p.BirthDate, (p, v) => p with { BirthDate = (DateOnly?)v }),
        new(nameof(Person.BirthCity), "Birth city", p => p.BirthCity, (p, v) => p with { BirthCity = (string?)v }),
        new(nameof(Person.BaptismDate), "Baptism date", p => p.BaptismDate, (p, v) => p with { BaptismDate = (DateOnly?)v }),
        new(nameof(Person.BaptismChurch), "Baptism church", p => p.BaptismChurch, (p, v) => p with { BaptismChurch = (string?)v }),
        new(nameof(Person.DeceasedDate), "Deceased date", p => p.DeceasedDate, (p, v) => p with { DeceasedDate = (DateOnly?)v }),
        new(nameof(Person.Status), "Record type", p => p.Status, (p, v) => v is string s && !string.IsNullOrWhiteSpace(s) ? p with { Status = s } : p),
        new(nameof(Person.ChurchDbId), "Church DB ID", p => p.ChurchDbId, (p, v) => p with { ChurchDbId = (string?)v }),
        new(nameof(Person.PdsMemberId), "PDS member ID", p => p.PdsMemberId, (p, v) => p with { PdsMemberId = (string?)v }),
        new(nameof(Person.FlocknoteId), "Flocknote ID", p => p.FlocknoteId, (p, v) => p with { FlocknoteId = (string?)v }),
    ];

    private static readonly FieldAccessor<SacramentRecord>[] SacramentFields =
    [
        new(nameof(SacramentRecord.SacramentDate), "Date", r => r.SacramentDate, (r, v) => r with { SacramentDate = (DateOnly?)v }),
        new(nameof(SacramentRecord.Name), "Name", r => r.Name, (r, v) => r with { Name = (string?)v }),
        new(nameof(SacramentRecord.Place), "Place", r => r.Place, (r, v) => r with { Place = (string?)v }),
        new(nameof(SacramentRecord.Minister), "Minister", r => r.Minister, (r, v) => r with { Minister = (string?)v }),
        new(nameof(SacramentRecord.FatherName), "Father", r => r.FatherName, (r, v) => r with { FatherName = (string?)v }),
        new(nameof(SacramentRecord.MotherName), "Mother", r => r.MotherName, (r, v) => r with { MotherName = (string?)v }),
        new(nameof(SacramentRecord.SponsorOne), "Sponsor 1", r => r.SponsorOne, (r, v) => r with { SponsorOne = (string?)v }),
        new(nameof(SacramentRecord.SponsorTwo), "Sponsor 2", r => r.SponsorTwo, (r, v) => r with { SponsorTwo = (string?)v }),
        new(nameof(SacramentRecord.SponsorTwoIsChristianWitness), "Sponsor 2 is witness", r => r.SponsorTwoIsChristianWitness, (r, v) => r with { SponsorTwoIsChristianWitness = v is true }),
        new(nameof(SacramentRecord.ProxyOne), "Proxy 1", r => r.ProxyOne, (r, v) => r with { ProxyOne = (string?)v }),
        new(nameof(SacramentRecord.ProxyTwo), "Proxy 2", r => r.ProxyTwo, (r, v) => r with { ProxyTwo = (string?)v }),
        new(nameof(SacramentRecord.Volume), "Volume", r => r.Volume, (r, v) => r with { Volume = (string?)v }),
        new(nameof(SacramentRecord.Page), "Page", r => r.Page, (r, v) => r with { Page = (string?)v }),
        new(nameof(SacramentRecord.Item), "Item", r => r.Item, (r, v) => r with { Item = (string?)v }),
        new(nameof(SacramentRecord.Details), "Details", r => r.Details, (r, v) => r with { Details = (string?)v }),
        new(nameof(SacramentRecord.CanonicalNotations), "Canonical notations", r => r.CanonicalNotations, (r, v) => r with { CanonicalNotations = (string?)v }),
    ];

    public static MergePlan CreatePlan(
        Person person1,
        Person person2,
        IReadOnlyList<SacramentRecord> person1Sacraments,
        IReadOnlyList<SacramentRecord> person2Sacraments)
    {
        var personConflicts = new List<FieldConflict>();
        foreach (var field in PersonFields)
        {
            var values = new[] { field.Get(person1), field.Get(person2) };
            if (ValuesEqual(values[0], values[1])) continue;
            var defaultIndex = field.Name == nameof(Person.Status)
                ? DefaultStatusIndex(values)
                : FirstNonEmptyIndex(values);
            personConflicts.Add(new FieldConflict(field.Name, field.Label, values, defaultIndex));
        }

        var groups = BuildSacramentGroups(person1, person2, person1Sacraments, person2Sacraments);
        return new MergePlan(person1, person2, personConflicts, groups);
    }

    /// <summary>
    /// Applies the user's choices (field name → candidate index) to the plan. Missing choices fall back to each conflict's default.
    /// <paramref name="sacramentChoices"/> is keyed by the group's index in <see cref="MergePlan.SacramentGroups"/>.
    /// </summary>
    public static MergeOutcome Resolve(
        MergePlan plan,
        IReadOnlyDictionary<string, int>? personChoices = null,
        IReadOnlyDictionary<int, IReadOnlyDictionary<string, int>>? sacramentChoices = null)
    {
        var person = plan.Person1;
        foreach (var conflict in plan.PersonConflicts)
        {
            var index = Choice(personChoices, conflict);
            person = PersonFields.First(f => f.Name == conflict.FieldName).Set(person, conflict.Values[index]);
        }

        var toSave = new List<SacramentRecord>();
        var toDelete = new List<Guid>();
        for (var g = 0; g < plan.SacramentGroups.Count; g++)
        {
            var group = plan.SacramentGroups[g];
            var original = group.Survivor.Record;
            var merged = original with { PersonRecordId = plan.Person1.RecordId };
            var choices = sacramentChoices?.GetValueOrDefault(g);
            foreach (var conflict in group.Conflicts)
            {
                var index = Choice(choices, conflict);
                merged = SacramentFields.First(f => f.Name == conflict.FieldName).Set(merged, conflict.Values[index]);
            }

            if (merged != original) toSave.Add(merged);
            toDelete.AddRange(group.Candidates
                .Where(c => !c.FromPersonRecord && c.Record.RecordId != original.RecordId)
                .Select(c => c.Record.RecordId));
        }

        return new MergeOutcome(person, plan.Person2.RecordId, toSave, toDelete);
    }

    public static string SacramentTypeKey(string? sacramentType) =>
        EntryTypeCatalog.Canonicalize(sacramentType) ?? sacramentType?.Trim().ToLowerInvariant() ?? string.Empty;

    public static bool IsActiveMember(string? status) =>
        string.Equals(status?.Trim().Replace(' ', '_'), ActiveMemberStatus, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<SacramentMergeGroup> BuildSacramentGroups(
        Person person1,
        Person person2,
        IReadOnlyList<SacramentRecord> person1Sacraments,
        IReadOnlyList<SacramentRecord> person2Sacraments)
    {
        var candidates = new List<SacramentCandidate>();
        candidates.AddRange(person1Sacraments.OrderBy(r => r.SacramentDate).Select(r => new SacramentCandidate(r, 0, false)));
        candidates.AddRange(person2Sacraments.OrderBy(r => r.SacramentDate).Select(r => new SacramentCandidate(r, 1, false)));
        AddPersonRecordBaptism(candidates, person1, person1Sacraments, 0);
        AddPersonRecordBaptism(candidates, person2, person2Sacraments, 1);

        var buckets = new List<List<SacramentCandidate>>();
        foreach (var candidate in candidates.Where(c => c.Record.SacramentDate is not null))
        {
            var bucket = buckets.FirstOrDefault(b =>
                SacramentTypeKey(b[0].Record.SacramentType) == SacramentTypeKey(candidate.Record.SacramentType) &&
                b.Any(c => c.Record.SacramentDate == candidate.Record.SacramentDate));
            if (bucket is null) buckets.Add([candidate]); else bucket.Add(candidate);
        }

        // An undated record matches on type alone, so it joins the earliest group of the same type.
        foreach (var candidate in candidates.Where(c => c.Record.SacramentDate is null))
        {
            var bucket = buckets.FirstOrDefault(b =>
                SacramentTypeKey(b[0].Record.SacramentType) == SacramentTypeKey(candidate.Record.SacramentType));
            if (bucket is null) buckets.Add([candidate]); else bucket.Add(candidate);
        }

        // A baptism taken only from person fields has no entry to keep; the person-field conflict covers it.
        buckets.RemoveAll(b => b.All(c => c.FromPersonRecord));

        return buckets
            .Select(b => b.OrderBy(c => c.FromPersonRecord).ThenBy(c => c.PersonIndex).ToList())
            .OrderBy(b => EntryTypeCatalog.SortOrder(b[0].Record.SacramentType))
            .ThenBy(b => SacramentTypeKey(b[0].Record.SacramentType))
            .ThenBy(b => b.Select(c => c.Record.SacramentDate).FirstOrDefault(d => d is not null) ?? DateOnly.MaxValue)
            .Select(CreateGroup)
            .ToList();
    }

    private static void AddPersonRecordBaptism(List<SacramentCandidate> candidates, Person person, IReadOnlyList<SacramentRecord> sacraments, int personIndex)
    {
        if (person.BaptismDate is null && string.IsNullOrWhiteSpace(person.BaptismChurch)) return;
        if (sacraments.Any(s => SacramentTypeKey(s.SacramentType) == "baptism")) return;

        var record = new SacramentRecord(Guid.Empty, person.RecordId, "baptism", person.BaptismDate, null, person.BaptismChurch,
            null, null, null, null, null, false, null, null, null, null, null, null, null, person.UpdatedUtc);
        candidates.Add(new SacramentCandidate(record, personIndex, true));
    }

    private static SacramentMergeGroup CreateGroup(List<SacramentCandidate> candidates)
    {
        var conflicts = new List<FieldConflict>();
        if (candidates.Count > 1)
        {
            foreach (var field in SacramentFields)
            {
                var values = candidates.Select(c => field.Get(c.Record)).ToList();
                if (values.Skip(1).All(v => ValuesEqual(values[0], v))) continue;
                conflicts.Add(new FieldConflict(field.Name, field.Label, values, FirstNonEmptyIndex(values)));
            }
        }

        return new SacramentMergeGroup(SacramentTypeKey(candidates[0].Record.SacramentType), candidates, CandidateLabels(candidates), conflicts);
    }

    private static IReadOnlyList<string> CandidateLabels(IReadOnlyList<SacramentCandidate> candidates)
    {
        var labels = new List<string>();
        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var label = $"Person {candidate.PersonIndex + 1}";
            if (candidate.FromPersonRecord)
            {
                label += " (person fields)";
            }
            else if (candidates.Count(c => !c.FromPersonRecord && c.PersonIndex == candidate.PersonIndex) > 1)
            {
                var ordinal = candidates.Take(i + 1).Count(c => !c.FromPersonRecord && c.PersonIndex == candidate.PersonIndex);
                label += $" (#{ordinal})";
            }
            labels.Add(label);
        }
        return labels;
    }

    private static int Choice(IReadOnlyDictionary<string, int>? choices, FieldConflict conflict) =>
        choices is not null && choices.TryGetValue(conflict.FieldName, out var index) && index >= 0 && index < conflict.Values.Count
            ? index
            : conflict.DefaultIndex;

    private static int DefaultStatusIndex(IReadOnlyList<object?> values)
    {
        for (var i = 0; i < values.Count; i++)
            if (IsActiveMember(values[i] as string)) return i;
        return FirstNonEmptyIndex(values);
    }

    private static int FirstNonEmptyIndex(IReadOnlyList<object?> values)
    {
        for (var i = 0; i < values.Count; i++)
            if (!IsEmpty(values[i])) return i;
        return 0;
    }

    internal static bool IsEmpty(object? value) => value is null || value is string s && string.IsNullOrWhiteSpace(s);

    private static bool ValuesEqual(object? left, object? right)
    {
        if (IsEmpty(left) && IsEmpty(right)) return true;
        if (left is string l && right is string r) return string.Equals(l.Trim(), r.Trim(), StringComparison.Ordinal);
        return Equals(left, right);
    }
}
