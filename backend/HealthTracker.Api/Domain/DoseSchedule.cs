using System.Text.Json;
using HealthTracker.Api.Infrastructure;
using HealthTracker.Api.Models;

namespace HealthTracker.Api.Domain;

/// <summary>
/// Single source of truth for medicine scheduling rules.
/// </summary>
/// <remarks>
/// <c>DoseService</c> and <c>NotificationScheduler</c> previously each had their own copy of
/// these rules; a change to one could silently desynchronize reminders from the schedule.
/// Behavior is identical to the previous implementations.
/// </remarks>
public static class DoseSchedule
{
    /// <summary>Default time zone used when a user's zone is missing or invalid.</summary>
    public const string DefaultTimeZoneId = "Asia/Kolkata";

    /// <summary>Minutes after the scheduled time during which a dose may be taken, skipped or undone.</summary>
    public const int ActionWindowMinutes = 60;

    /// <summary>
    /// Minutes before the scheduled time from which a dose may already be taken or skipped
    /// (configurable with <c>Doses:EarlyActionMinutes</c>; the actual time is stored with the dose).
    /// </summary>
    public static int EarlyActionMinutes { get; set; } = 30;

    /// <summary>
    /// Decides whether a medicine has doses on a date, honoring start date, pause range,
    /// one-off medicines, finite durations and the frequency pattern.
    /// </summary>
    /// <param name="medicine">The medicine.</param>
    /// <param name="date">The calendar date in the owner's time zone.</param>
    /// <returns><c>true</c> when doses are scheduled on <paramref name="date"/>.</returns>
    public static bool Occurs(Medicine medicine, DateOnly date)
    {
        if (date < medicine.StartDate || IsPaused(medicine, date))
            return false;
        // A stopped medicine (or a legacy rescheduled copy) has no doses from EndedOn onwards.
        if (medicine.EndedOn.HasValue && date >= medicine.EndedOn.Value)
            return false;
        // The schedule version in force that day decides times and frequency.
        var version = ScheduleVersions.On(medicine, date);
        if (version is null)
            return false;
        // Course length and one-off doses count from the medicine's start; the frequency
        // pattern counts from the start of the schedule version.
        var daysSinceStart = date.DayNumber - medicine.StartDate.DayNumber;
        if (!medicine.IsRecurring && daysSinceStart != 0)
            return false;
        if (medicine.DurationType != "ongoing" && daysSinceStart >= DurationInDays(medicine))
            return false;
        var anchor = version.ValidFrom < medicine.StartDate ? medicine.StartDate : version.ValidFrom;
        var sinceAnchor = date.DayNumber - anchor.DayNumber;
        return version.FrequencyPattern switch
        {
            "daily" => true,
            "everyOtherDay" => sinceAnchor % 2 == 0,
            "specificDays" => version.SpecificDays.Contains(date.DayOfWeek.ToString()[..3], StringComparer.OrdinalIgnoreCase),
            "recurringCycle" when version.CycleUnit == "weeks" => sinceAnchor % (Math.Max(1, version.CycleEvery) * 7) == 0,
            "recurringCycle" when version.CycleUnit == "months" => date.Day == anchor.Day,
            "recurringCycle" => sinceAnchor % Math.Max(1, version.CycleEvery) == 0,
            _ => false
        };
    }

    /// <summary>
    /// Returns whether the medicine is paused on a date (inclusive range; open-ended when no end date).
    /// </summary>
    /// <param name="medicine">The medicine.</param>
    /// <param name="date">The date to test.</param>
    public static bool IsPaused(Medicine medicine, DateOnly date) =>
        medicine.PauseStartDate.HasValue
        && date >= medicine.PauseStartDate.Value
        && (!medicine.PauseEndDate.HasValue || date <= medicine.PauseEndDate.Value);

    /// <summary>
    /// Converts a finite duration to days (weeks = 7, months = 30).
    /// </summary>
    /// <param name="medicine">The medicine.</param>
    public static int DurationInDays(Medicine medicine) => medicine.DurationUnit switch
    {
        "weeks" => medicine.DurationValue * 7,
        "months" => medicine.DurationValue * 30,
        _ => medicine.DurationValue
    };

    /// <summary>
    /// Returns the dose times configured for a medicine (de-duplicated).
    /// </summary>
    /// <param name="medicine">The medicine.</param>
    public static IReadOnlyList<string> Times(Medicine medicine) =>
        (JsonSerializer.Deserialize<List<string>>(medicine.TimesJson) ?? []).Distinct().ToList();

    /// <summary>
    /// Dose times scheduled on a specific date, from the schedule version in force that day; on the
    /// first day of a version that started part-way through the day, times that had already passed
    /// are left out.
    /// </summary>
    /// <param name="medicine">The medicine.</param>
    /// <param name="date">The calendar date in the owner's time zone.</param>
    public static IReadOnlyList<string> TimesOn(Medicine medicine, DateOnly date)
    {
        var version = ScheduleVersions.On(medicine, date);
        if (version is null)
            return [];
        var times = version.Times.Distinct().ToList();
        if (date != version.ValidFrom || string.IsNullOrEmpty(version.FirstDoseTime))
            return times;
        return times.Where(t => string.CompareOrdinal(t, version.FirstDoseTime) > 0).ToList();
    }

    /// <summary>The owner's current local time as <c>HH:mm</c>.</summary>
    /// <param name="zone">Owner's time zone.</param>
    public static string LocalTimeNow(TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(Clock.UtcNow, zone).ToString("HH:mm");

    /// <summary>
    /// Converts a dose's local date and time to an absolute instant in the given time zone.
    /// </summary>
    /// <param name="date">Local date.</param>
    /// <param name="time">Local time in <c>HH:mm</c>.</param>
    /// <param name="zone">The owner's time zone.</param>
    public static DateTimeOffset ScheduledAt(DateOnly date, string time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.Parse(time), DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>
    /// Finds a time zone by id, falling back to <see cref="DefaultTimeZoneId"/> for missing or unknown ids.
    /// </summary>
    /// <param name="timeZoneId">IANA/Windows time zone id.</param>
    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timeZoneId) ? DefaultTimeZoneId : timeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
        }
    }

    /// <summary>
    /// Returns "today" in a time zone.
    /// </summary>
    /// <param name="zone">The time zone.</param>
    public static DateOnly LocalToday(TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Clock.UtcNow, zone).DateTime);

    /// <summary>
    /// Maps a dose time to the history filter buckets: Morning (&lt;11:30), Noon (&lt;17:00), Evening (&lt;21:00), Night.
    /// </summary>
    /// <param name="time">Time in <c>HH:mm</c>; unparseable values map to Night.</param>
    public static string DayPart(string time)
    {
        if (!TimeSpan.TryParse(time, out var t))
            return "Night";
        var minutes = t.Hours * 60 + t.Minutes;
        return minutes < 690 ? "Morning" : minutes < 1020 ? "Noon" : minutes < 1260 ? "Evening" : "Night";
    }

}
