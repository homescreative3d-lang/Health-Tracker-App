using System.Text.Json;
using System.Text.Json.Serialization;
using HealthTracker.Api.Models;

namespace HealthTracker.Api.Domain;

/// <summary>
/// One version of a medicine's schedule: the times and frequency that apply from
/// <see cref="ValidFrom"/> up to (not including) <see cref="ValidTo"/>.
/// </summary>
/// <remarks>
/// The current version lives in the medicine's own columns (open-ended, from
/// <see cref="Medicine.ScheduleValidFrom"/> or <see cref="Medicine.StartDate"/>); earlier versions
/// are kept in <see cref="Medicine.ScheduleHistoryJson"/>. A reschedule closes the current version
/// and starts a new one on the same medicine, so stock, pauses and history are never split.
/// </remarks>
public sealed record ScheduleVersion
{
    /// <summary>First date this version applies.</summary>
    public DateOnly ValidFrom { get; init; }
    /// <summary>First date it no longer applies; null for the current version.</summary>
    public DateOnly? ValidTo { get; init; }
    /// <summary>Dose times (<c>HH:mm</c>).</summary>
    public List<string> Times { get; init; } = [];
    /// <summary>Frequency pattern (see <see cref="Medicine.FrequencyPattern"/>).</summary>
    public string FrequencyPattern { get; init; } = "daily";
    /// <summary>Weekday codes for <c>specificDays</c>.</summary>
    public List<string> SpecificDays { get; init; } = [];
    /// <summary>Cycle length for <c>recurringCycle</c>.</summary>
    public int CycleEvery { get; init; } = 1;
    /// <summary>Cycle unit for <c>recurringCycle</c>.</summary>
    public string CycleUnit { get; init; } = "days";
    /// <summary>On <see cref="ValidFrom"/>, only times later than this were scheduled.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FirstDoseTime { get; init; }
    /// <summary>Why this version was replaced (the reschedule reason).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EndReason { get; init; }
    /// <summary>When this version was replaced.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? EndedAt { get; init; }
}

/// <summary>Reads and writes a medicine's schedule versions.</summary>
public static class ScheduleVersions
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Earlier (closed) versions, oldest first.</summary>
    /// <param name="m">The medicine.</param>
    public static List<ScheduleVersion> Past(Medicine m)
    {
        if (string.IsNullOrWhiteSpace(m.ScheduleHistoryJson) || m.ScheduleHistoryJson == "[]")
            return [];
        try
        {
            return (JsonSerializer.Deserialize<List<ScheduleVersion>>(m.ScheduleHistoryJson, Json) ?? [])
                .OrderBy(v => v.ValidFrom).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Stores the closed versions.</summary>
    /// <param name="m">The medicine.</param>
    /// <param name="past">Closed versions.</param>
    public static void SetPast(Medicine m, IEnumerable<ScheduleVersion> past) =>
        m.ScheduleHistoryJson = JsonSerializer.Serialize(past.OrderBy(v => v.ValidFrom).ToList(), Json);

    /// <summary>The current, open-ended version (from the medicine's own columns).</summary>
    /// <param name="m">The medicine.</param>
    public static ScheduleVersion Current(Medicine m) => new()
    {
        ValidFrom = m.ScheduleValidFrom ?? m.StartDate,
        Times = DoseSchedule.Times(m).ToList(),
        FrequencyPattern = m.FrequencyPattern,
        SpecificDays = JsonSerializer.Deserialize<List<string>>(m.SpecificDaysJson) ?? [],
        CycleEvery = m.CycleEvery,
        CycleUnit = m.CycleUnit,
        FirstDoseTime = m.FirstDoseTime
    };

    /// <summary>Every version, oldest first, the current one last.</summary>
    /// <param name="m">The medicine.</param>
    public static List<ScheduleVersion> All(Medicine m) => [.. Past(m), Current(m)];

    /// <summary>
    /// The version that applies on a date, or null when no version covers it (before the first one
    /// or in a gap). Dates before the medicine's start fall to the first version.
    /// </summary>
    /// <param name="m">The medicine.</param>
    /// <param name="date">Local date.</param>
    public static ScheduleVersion? On(Medicine m, DateOnly date)
    {
        var current = Current(m);
        if (date >= current.ValidFrom)
            return current;
        var past = Past(m);
        if (past.Count == 0)
            return current; // before the start date: Occurs rejects it anyway
        return past.FirstOrDefault(v => date >= v.ValidFrom && (!v.ValidTo.HasValue || date < v.ValidTo.Value))
            ?? (date < past[0].ValidFrom ? past[0] : null);
    }
}
