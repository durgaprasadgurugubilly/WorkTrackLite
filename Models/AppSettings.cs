namespace WorkTrackLite.Models;

/// <summary>
/// User-configurable settings persisted in SQLite.
/// </summary>
public class AppSettings
{
    /// <summary>Minutes of inactivity before the session is automatically checked out.</summary>
    public int IdleTimeoutMinutes { get; set; } = 5;

    /// <summary>How many seconds between idle-detection polls.</summary>
    public int IdlePollIntervalSeconds { get; set; } = 30;

    /// <summary>Base URL for the sync API endpoint.</summary>
    public string ApiBaseUrl { get; set; } = "https://jsonplaceholder.typicode.com";

    /// <summary>Maximum number of automatic retry attempts before a record is marked as permanently failed.</summary>
    public int MaxSyncRetries { get; set; } = 5;

    /// <summary>Whether to show a toast notification when an idle check-out happens.</summary>
    public bool ShowIdleNotification { get; set; } = true;

    /// <summary>Whether to prompt the user to check in again after returning from idle.</summary>
    public bool PromptOnReturn { get; set; } = true;
}
