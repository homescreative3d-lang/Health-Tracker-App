namespace HealthTracker.Api.Infrastructure;

/// <summary>
/// The time an action happened. Normally that is now; for work a phone recorded while it was offline
/// it is the moment the person tapped, so a dose taken at 8:05 is stored as 8:05 even if the phone
/// reconnects at noon. Set by <see cref="SyncedRequests"/> for the length of one request.
/// </summary>
public static class Clock
{
    /// <summary>What the phone sent along with a synced change.</summary>
    /// <param name="At">When the person did it.</param>
    /// <param name="EntityId">Id the phone gave to something it created, so both sides use the same one.</param>
    /// <param name="Base">Dose status the person saw when recording ("open", "taken", "skipped", "rescheduled").</param>
    /// <param name="Slot">Dose as <c>medicineId|date|time</c>, for a dose row the server doesn't have yet.</param>
    public sealed record SyncedChange(DateTimeOffset At, Guid? EntityId, string? Base, string? Slot)
    {
        /// <summary>Set when someone else had already recorded something different.</summary>
        public bool Conflict { get; set; }
    }

    private static readonly AsyncLocal<SyncedChange?> Current = new();

    /// <summary>The synced change being handled, or null for an ordinary request.</summary>
    public static SyncedChange? Synced
    {
        get => Current.Value;
        set => Current.Value = value;
    }

    /// <summary>Now, or the moment a synced change was made.</summary>
    public static DateTimeOffset UtcNow => Current.Value?.At ?? DateTimeOffset.UtcNow;

    /// <summary>Id for a new row: the phone's, when it created the row offline.</summary>
    public static Guid NewId() => Current.Value?.EntityId ?? Guid.NewGuid();
}
