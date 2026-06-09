using WorkTrackLite.Data;
using WorkTrackLite.Models;

namespace WorkTrackLite.Services;

/// <summary>
/// Business logic layer for work session lifecycle management.
/// This service is the single source of truth for the current session state;
/// all state mutations go through here.
/// </summary>
public sealed class SessionService
{
    // ── Fields ───────────────────────────────────────────────────────────────

    private readonly DatabaseService _db;
    private WorkSession?             _activeSession;

    // ── Events ───────────────────────────────────────────────────────────────

    /// <summary>Fired on every session state change (check-in or check-out).</summary>
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;

    // ── Constructor ──────────────────────────────────────────────────────────

    public SessionService(DatabaseService db)
    {
        _db = db;
    }

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Loads the active session from the database (e.g. after app restart).
    /// Call once at startup after the database is initialised.
    /// </summary>
    public async Task RestoreStateAsync()
    {
        _activeSession = await _db.GetActiveSessionAsync();
    }

    /// <summary>True when the user is currently checked in.</summary>
    public bool IsCheckedIn => _activeSession is { IsActive: true };

    /// <summary>The current active session, or null if the user is not checked in.</summary>
    public WorkSession? ActiveSession => _activeSession;

    // ── Check In ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Starts a new work session. Throws <see cref="InvalidOperationException"/>
    /// if a session is already active.
    /// </summary>
    public async Task<WorkSession> CheckInAsync()
    {
        if (IsCheckedIn)
            throw new InvalidOperationException("Already checked in.");

        var session = new WorkSession
        {
            CheckInTime = DateTime.UtcNow,
            IsSynced    = false
        };

        session.Id = await _db.InsertSessionAsync(session);
        _activeSession = session;

        SessionChanged?.Invoke(this, new SessionChangedEventArgs(session, SessionChangeKind.CheckedIn));
        return session;
    }

    // ── Check Out ────────────────────────────────────────────────────────────

    /// <summary>
    /// Ends the current work session with the supplied reason.
    /// Returns the completed session, or null if nobody was checked in.
    /// </summary>
    public async Task<WorkSession?> CheckOutAsync(string reason = CheckOutReasons.Manual)
    {
        if (_activeSession is not { IsActive: true })
            return null;

        _activeSession.CheckOutTime   = DateTime.UtcNow;
        _activeSession.CheckOutReason = reason;

        await _db.UpdateSessionAsync(_activeSession);

        var completed = _activeSession;
        _activeSession = null;

        SessionChanged?.Invoke(this, new SessionChangedEventArgs(completed, SessionChangeKind.CheckedOut));
        return completed;
    }

    // ── History ──────────────────────────────────────────────────────────────

    /// <summary>Returns all sessions ordered newest-first.</summary>
    public Task<List<WorkSession>> GetHistoryAsync() =>
        _db.GetAllSessionsAsync();

    // ── Settings ─────────────────────────────────────────────────────────────

    public Task<AppSettings> LoadSettingsAsync() =>
        _db.LoadSettingsAsync();

    public Task SaveSettingsAsync(AppSettings settings) =>
        _db.SaveSettingsAsync(settings);
}

// ── Supporting types ─────────────────────────────────────────────────────────

public enum SessionChangeKind { CheckedIn, CheckedOut }

public sealed class SessionChangedEventArgs : EventArgs
{
    public WorkSession    Session { get; }
    public SessionChangeKind Kind  { get; }

    public SessionChangedEventArgs(WorkSession session, SessionChangeKind kind)
    {
        Session = session;
        Kind    = kind;
    }
}
