using WorkTrackLite.Data;
using WorkTrackLite.Forms;
using WorkTrackLite.Models;
using WorkTrackLite.Services;

namespace WorkTrackLite;

/// <summary>
/// Application entry point.
///
/// Responsibilities:
///   1. Enforce a single-instance constraint (Mutex).
///   2. Initialise the database.
///   3. Wire up services and hand control to the main form.
/// </summary>
static class Program
{
    private const string MutexName = "Global\\WorkTrackLite_SingleInstance";

    [STAThread]
    static async Task Main()
    {
        // ── Single-instance guard ────────────────────────────────────────────
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "WorkTrack Lite is already running.\nCheck the system tray.",
                "WorkTrack Lite",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        // ── WinForms bootstrap ───────────────────────────────────────────────
        ApplicationConfiguration.Initialize();

        // Unhandled exceptions – show a friendly message instead of crashing silently
        Application.ThreadException            += (_, e) => ShowUnhandledError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ShowUnhandledError(e.ExceptionObject as Exception);

        // ── Service construction (manual DI) ─────────────────────────────────
        var db = new DatabaseService();
        await db.InitializeAsync();

        var settings = await db.LoadSettingsAsync();

        var sessionService = new SessionService(db);
        var idleService    = new IdleDetectionService(settings);
        var syncService    = new SyncService(db, settings);

        var mainForm = new MainForm(sessionService, idleService, syncService, settings);

        // ── Run ──────────────────────────────────────────────────────────────
        Application.Run(mainForm);

        // ── Cleanup ──────────────────────────────────────────────────────────
        idleService.Dispose();
        db.Dispose();
    }

    private static void ShowUnhandledError(Exception? ex)
    {
        if (ex is null) return;
        MessageBox.Show(
            $"An unexpected error occurred:\n\n{ex.Message}\n\n{ex.StackTrace}",
            "WorkTrack Lite – Error",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
