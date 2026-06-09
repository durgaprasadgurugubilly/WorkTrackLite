using WorkTrackLite.Helpers;
using WorkTrackLite.Models;

namespace WorkTrackLite.Services;

/// <summary>
/// Runs a background loop that polls Win32 idle time.
/// Raises <see cref="UserBecameIdle"/> when the idle threshold is exceeded,
/// and <see cref="UserReturnedFromIdle"/> when activity resumes.
/// All events are marshalled to the UI thread via the supplied <see cref="SynchronizationContext"/>.
/// </summary>
public sealed class IdleDetectionService : IDisposable
{
    // ── State ────────────────────────────────────────────────────────────────

    private AppSettings _settings;
    private CancellationTokenSource? _cts;
    private Task?                    _loopTask;
    private bool                     _userIsIdle;
    private readonly SynchronizationContext _uiContext;

    // ── Events ───────────────────────────────────────────────────────────────

    /// <summary>Fired (on UI thread) when the user's idle duration exceeds the configured threshold.</summary>
    public event EventHandler? UserBecameIdle;

    /// <summary>Fired (on UI thread) when the user returns after a detected idle period.</summary>
    public event EventHandler? UserReturnedFromIdle;

    // ── Constructor ──────────────────────────────────────────────────────────

    public IdleDetectionService(AppSettings settings)
    {
        _settings  = settings;
        _uiContext = SynchronizationContext.Current
                     ?? new SynchronizationContext();
    }

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>Starts (or restarts) the background polling loop.</summary>
    public void Start()
    {
        Stop(); // cancel any existing loop first
        _cts      = new CancellationTokenSource();
        _loopTask = Task.Run(() => PollLoopAsync(_cts.Token));
    }

    /// <summary>Stops the background polling loop and awaits its clean exit.</summary>
    public void Stop()
    {
        if (_cts is null) return;
        _cts.Cancel();
        try { _loopTask?.GetAwaiter().GetResult(); } catch { /* cancelled */ }
        _cts.Dispose();
        _cts      = null;
        _loopTask = null;
        _userIsIdle = false;
    }

    /// <summary>Updates settings without restarting the loop.</summary>
    public void UpdateSettings(AppSettings settings) => _settings = settings;

    // ── Private loop ─────────────────────────────────────────────────────────

    private async Task PollLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var idleThreshold = TimeSpan.FromMinutes(_settings.IdleTimeoutMinutes);
                var pollInterval  = TimeSpan.FromSeconds(_settings.IdlePollIntervalSeconds);
                bool isCurrentlyIdle = Win32Interop.IsIdleLongerThan(idleThreshold);

                if (isCurrentlyIdle && !_userIsIdle)
                {
                    // Transition: active → idle
                    _userIsIdle = true;
                    RaiseOnUiThread(UserBecameIdle);
                }
                else if (!isCurrentlyIdle && _userIsIdle)
                {
                    // Transition: idle → active
                    _userIsIdle = false;
                    RaiseOnUiThread(UserReturnedFromIdle);
                }

                await Task.Delay(pollInterval, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                // Log and keep running — don't let a transient error kill the loop
                System.Diagnostics.Debug.WriteLine($"[IdleDetection] Error: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            }
        }
    }

    private void RaiseOnUiThread(EventHandler? handler)
    {
        if (handler is null) return;
        _uiContext.Post(_ => handler.Invoke(this, EventArgs.Empty), null);
    }

    // ── IDisposable ──────────────────────────────────────────────────────────

    public void Dispose() => Stop();
}
