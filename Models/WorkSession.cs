namespace WorkTrackLite.Models;

/// <summary>
/// Represents a single work session (one check-in / check-out pair).
/// </summary>
public class WorkSession
{
    public int Id { get; set; }

    /// <summary>UTC time the user checked in.</summary>
    public DateTime CheckInTime { get; set; }

    /// <summary>UTC time the user checked out. Null when the session is still active.</summary>
    public DateTime? CheckOutTime { get; set; }

    /// <summary>Why the session ended: Manual | Idle | Shutdown</summary>
    public string CheckOutReason { get; set; } = CheckOutReasons.Manual;

    /// <summary>Whether this record has been successfully uploaded to the server.</summary>
    public bool IsSynced { get; set; }

    /// <summary>How many times a sync has been attempted and failed.</summary>
    public int SyncRetryCount { get; set; }

    /// <summary>UTC timestamp of the last (failed) upload attempt.</summary>
    public DateTime? LastSyncAttempt { get; set; }

    // ── Computed helpers ────────────────────────────────────────────────────

    public bool IsActive => CheckOutTime is null;

    public TimeSpan? Duration =>
        CheckOutTime.HasValue ? CheckOutTime.Value - CheckInTime : null;

    public string DurationDisplay =>
        Duration.HasValue
            ? $"{(int)Duration.Value.TotalHours:D2}:{Duration.Value.Minutes:D2}:{Duration.Value.Seconds:D2}"
            : "–";
}

public static class CheckOutReasons
{
    public const string Manual   = "Manual";
    public const string Idle     = "Idle";
    public const string Shutdown = "Shutdown";
}
