using System.Net.Http.Json;
using System.Text.Json;
using WorkTrackLite.Data;
using WorkTrackLite.Models;

namespace WorkTrackLite.Services;

/// <summary>
/// Handles uploading unsynchronised <see cref="WorkSession"/> records to the remote API.
///
/// Design decisions:
/// - Uses a shared <see cref="HttpClient"/> (avoids socket exhaustion from repeated construction).
/// - Each batch run collects all eligible pending records and uploads them individually.
/// - Retry cap is configurable via <see cref="AppSettings.MaxSyncRetries"/>; once exceeded the
///   record is left in the DB but skipped so one bad record never blocks the whole queue.
/// - Progress is reported through <see cref="SyncProgressChanged"/> so the UI can stay live.
/// </summary>
public sealed class SyncService
{
    // ── Fields ───────────────────────────────────────────────────────────────

    private readonly DatabaseService _db;
    private readonly HttpClient      _http;
    private AppSettings              _settings;
    private bool                     _syncInProgress;

    // ── Events ───────────────────────────────────────────────────────────────

    public event EventHandler<SyncProgressEventArgs>? SyncProgressChanged;
    public event EventHandler<SyncCompletedEventArgs>? SyncCompleted;

    // ── Constructor ──────────────────────────────────────────────────────────

    public SyncService(DatabaseService db, AppSettings settings)
    {
        _db       = db;
        _settings = settings;
        _http     = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    // ── Public API ───────────────────────────────────────────────────────────

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _http.BaseAddress = TryParseBaseUrl(settings.ApiBaseUrl);
    }

    /// <summary>
    /// Uploads all eligible pending sessions. Safe to call from any thread;
    /// events are raised on the calling thread (caller is responsible for
    /// dispatching to the UI thread when needed).
    /// </summary>
    public async Task SyncAsync(CancellationToken ct = default)
    {
        if (_syncInProgress) return;
        _syncInProgress = true;

        int successCount = 0;
        int failCount    = 0;

        try
        {
            var pending = await _db.GetPendingSyncSessionsAsync(_settings.MaxSyncRetries);

            for (int i = 0; i < pending.Count; i++)
            {
                ct.ThrowIfCancellationRequested();

                var session = pending[i];
                RaiseProgress(i + 1, pending.Count, session);

                bool ok = await UploadSessionAsync(session, ct);
                if (ok) successCount++;
                else    failCount++;
            }
        }
        catch (OperationCanceledException) { /* user cancelled */ }
        finally
        {
            _syncInProgress = false;
            SyncCompleted?.Invoke(this, new SyncCompletedEventArgs(successCount, failCount));
        }
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    private async Task<bool> UploadSessionAsync(WorkSession session, CancellationToken ct)
    {
        try
        {
            var payload = new SessionPayload(session);

            // JSONPlaceholder accepts any POST and echoes it back with an Id – ideal as a mock.
            // Replace the URL with your real endpoint.
            using var response = await _http.PostAsJsonAsync(
                $"{_settings.ApiBaseUrl.TrimEnd('/')}/posts",
                payload,
                cancellationToken: ct);

            if (response.IsSuccessStatusCode)
            {
                session.IsSynced        = true;
                session.LastSyncAttempt = DateTime.UtcNow;
                await _db.UpdateSessionAsync(session);
                return true;
            }

            await RecordFailedAttemptAsync(session);
            return false;
        }
        catch (HttpRequestException)
        {
            // Network unavailable — increment retry counter and surface via sync result
            await RecordFailedAttemptAsync(session);
            return false;
        }
        catch (TaskCanceledException)
        {
            // Timed out or cancelled
            await RecordFailedAttemptAsync(session);
            return false;
        }
    }

    private async Task RecordFailedAttemptAsync(WorkSession session)
    {
        session.SyncRetryCount++;
        session.LastSyncAttempt = DateTime.UtcNow;
        await _db.UpdateSessionAsync(session);
    }

    private void RaiseProgress(int current, int total, WorkSession session) =>
        SyncProgressChanged?.Invoke(this, new SyncProgressEventArgs(current, total, session));

    private static Uri? TryParseBaseUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null;

    // ── Payload DTO ──────────────────────────────────────────────────────────

    private sealed record SessionPayload(
        int     Id,
        string  CheckInTime,
        string? CheckOutTime,
        string  CheckOutReason,
        double  DurationMinutes)
    {
        public SessionPayload(WorkSession s)
            : this(
                s.Id,
                s.CheckInTime.ToString("O"),
                s.CheckOutTime?.ToString("O"),
                s.CheckOutReason,
                s.Duration.HasValue ? Math.Round(s.Duration.Value.TotalMinutes, 2) : 0)
        { }
    }
}

// ── Event arg types ──────────────────────────────────────────────────────────

public sealed class SyncProgressEventArgs : EventArgs
{
    public int         Current { get; }
    public int         Total   { get; }
    public WorkSession Session { get; }

    public SyncProgressEventArgs(int current, int total, WorkSession session)
    {
        Current = current;
        Total   = total;
        Session = session;
    }
}

public sealed class SyncCompletedEventArgs : EventArgs
{
    public int Succeeded { get; }
    public int Failed    { get; }
    public int Total     => Succeeded + Failed;

    public SyncCompletedEventArgs(int succeeded, int failed)
    {
        Succeeded = succeeded;
        Failed    = failed;
    }
}
