using WorkTrackLite.Models;
using WorkTrackLite.Services;

namespace WorkTrackLite.Forms;

/// <summary>
/// Primary application window. On startup it hides to the system tray.
/// Exposes check-in / check-out, session history, and manual sync controls.
/// </summary>
public sealed class MainForm : Form
{
    // ── Services ─────────────────────────────────────────────────────────────

    private readonly SessionService      _sessionService;
    private readonly IdleDetectionService _idleService;
    private readonly SyncService         _syncService;

    // ── UI controls ──────────────────────────────────────────────────────────

    private NotifyIcon  _trayIcon     = null!;
    private ContextMenuStrip _trayMenu = null!;
    private Label       _lblStatus    = null!;
    private Label       _lblTimer     = null!;
    private Button      _btnCheckInOut = null!;
    private Button      _btnSync      = null!;
    private Button      _btnSettings  = null!;
    private DataGridView _grid        = null!;
    private ProgressBar _progressBar  = null!;
    private Label       _lblSyncStatus = null!;
    private System.Windows.Forms.Timer _clockTimer = null!;

    // ── State ────────────────────────────────────────────────────────────────

    private AppSettings _settings;
    private CancellationTokenSource? _syncCts;

    // ── Constructor ──────────────────────────────────────────────────────────

    public MainForm(SessionService sessionService,
                    IdleDetectionService idleService,
                    SyncService syncService,
                    AppSettings settings)
    {
        _sessionService = sessionService;
        _idleService    = idleService;
        _syncService    = syncService;
        _settings       = settings;

        BuildUi();
        WireEvents();
    }

    // ── Initialisation ───────────────────────────────────────────────────────

    protected override async void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // Start hidden – live in the tray
        Hide();
        WindowState = FormWindowState.Minimized;
        ShowInTaskbar = false;

        await _sessionService.RestoreStateAsync();
        _idleService.Start();

        RefreshUi();
        await RefreshGridAsync();
    }

    // ── UI builder ───────────────────────────────────────────────────────────

    private void BuildUi()
    {
        Text            = "WorkTrack Lite";
        Size            = new Size(640, 540);
        MinimumSize     = new Size(520, 480);
        StartPosition   = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        BackColor       = Color.FromArgb(245, 247, 250);
        Font            = new Font("Segoe UI", 9.5f);

        // ── Status panel (top) ─────────────────────────────────────────────

        var panelTop = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 110,
            BackColor = Color.FromArgb(30, 136, 229),
            Padding   = new Padding(16, 12, 16, 8)
        };

        _lblStatus = new Label
        {
            Text      = "Checked Out",
            ForeColor = Color.White,
            Font      = new Font("Segoe UI", 18f, FontStyle.Bold),
            AutoSize  = true,
            Location  = new Point(16, 12)
        };

        _lblTimer = new Label
        {
            Text      = "00:00:00",
            ForeColor = Color.FromArgb(200, 230, 255),
            Font      = new Font("Segoe UI", 13f),
            AutoSize  = true,
            Location  = new Point(16, 52)
        };

        panelTop.Controls.AddRange(new Control[] { _lblStatus, _lblTimer });

        // ── Button bar ─────────────────────────────────────────────────────

        var panelButtons = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 54,
            BackColor = Color.White,
            Padding   = new Padding(12, 8, 12, 8)
        };

        _btnCheckInOut = MakeButton("CHECK IN", Color.FromArgb(46, 125, 50));
        _btnCheckInOut.Location = new Point(12, 9);
        _btnCheckInOut.Width    = 120;

        _btnSync = MakeButton("Sync Data", Color.FromArgb(21, 101, 192));
        _btnSync.Location = new Point(144, 9);
        _btnSync.Width    = 100;

        _btnSettings = MakeButton("⚙ Settings", Color.FromArgb(80, 80, 80));
        _btnSettings.Location = new Point(256, 9);
        _btnSettings.Width    = 100;

        panelButtons.Controls.AddRange(new Control[] { _btnCheckInOut, _btnSync, _btnSettings });

        // ── Sync status bar ────────────────────────────────────────────────

        var panelSync = new Panel
        {
            Dock      = DockStyle.Top,
            Height    = 28,
            BackColor = Color.FromArgb(232, 240, 254),
            Padding   = new Padding(12, 0, 12, 0),
            Visible   = false
        };
        panelSync.Name = "panelSync";

        _progressBar = new ProgressBar
        {
            Style    = ProgressBarStyle.Marquee,
            Height   = 14,
            Width    = 140,
            Location = new Point(12, 7)
        };

        _lblSyncStatus = new Label
        {
            Text      = "Syncing…",
            AutoSize  = true,
            Location  = new Point(162, 7),
            ForeColor = Color.FromArgb(21, 101, 192)
        };

        panelSync.Controls.AddRange(new Control[] { _progressBar, _lblSyncStatus });

        // ── Session history grid ───────────────────────────────────────────

        _grid = new DataGridView
        {
            Dock                  = DockStyle.Fill,
            ReadOnly              = true,
            AllowUserToAddRows    = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible     = false,
            SelectionMode         = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode   = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor       = Color.White,
            BorderStyle           = BorderStyle.None,
            CellBorderStyle       = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor             = Color.FromArgb(220, 220, 220),
            DefaultCellStyle      = { BackColor = Color.White, SelectionBackColor = Color.FromArgb(187, 222, 251) },
            AlternatingRowsDefaultCellStyle = { BackColor = Color.FromArgb(248, 250, 252) },
            ColumnHeadersDefaultCellStyle   = { BackColor = Color.FromArgb(30, 136, 229), ForeColor = Color.White, Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            EnableHeadersVisualStyles = false
        };

        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCheckIn",  HeaderText = "Check In",   FillWeight = 22 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colCheckOut", HeaderText = "Check Out",  FillWeight = 22 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colDuration", HeaderText = "Duration",   FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colReason",   HeaderText = "Reason",     FillWeight = 14 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colSynced",   HeaderText = "Synced",     FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "colRetries",  HeaderText = "Retries",    FillWeight = 10 });

        var gridLabel = new Label
        {
            Text      = "Session History",
            Dock      = DockStyle.Top,
            Height    = 28,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding   = new Padding(12, 0, 0, 0),
            BackColor = Color.FromArgb(237, 242, 250),
            Font      = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(50, 50, 80)
        };

        // ── Tray icon ──────────────────────────────────────────────────────

        _trayMenu = new ContextMenuStrip();
        _trayMenu.Items.Add("Open WorkTrack Lite",  null, (_, _) => ShowWindow());
        _trayMenu.Items.Add("-");
        _trayMenu.Items.Add("Check In",  null, async (_, _) => await HandleCheckInAsync());
        _trayMenu.Items.Add("Check Out", null, async (_, _) => await HandleCheckOutAsync(CheckOutReasons.Manual));
        _trayMenu.Items.Add("-");
        _trayMenu.Items.Add("Exit", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Text            = "WorkTrack Lite",
            Icon            = CreateTrayIcon(checked_in: false),
            ContextMenuStrip = _trayMenu,
            Visible         = true
        };

        // ── Clock timer ────────────────────────────────────────────────────

        _clockTimer = new System.Windows.Forms.Timer { Interval = 1000 };

        // ── Layout ─────────────────────────────────────────────────────────
        // Controls are added bottom-up because DockStyle.Top stacks in reverse

        Controls.Add(_grid);
        Controls.Add(gridLabel);
        Controls.Add(panelSync);
        Controls.Add(panelButtons);
        Controls.Add(panelTop);
    }

    // ── Event wiring ─────────────────────────────────────────────────────────

    private void WireEvents()
    {
        _btnCheckInOut.Click  += async (_, _) => await ToggleCheckInOutAsync();
        _btnSync.Click        += async (_, _) => await RunSyncAsync();
        _btnSettings.Click    += (_, _) => OpenSettings();

        _trayIcon.DoubleClick += (_, _) => ShowWindow();

        _sessionService.SessionChanged += (_, e) =>
        {
            RefreshUi();
            _ = RefreshGridAsync();
        };

        _idleService.UserBecameIdle     += OnUserBecameIdle;
        _idleService.UserReturnedFromIdle += OnUserReturnedFromIdle;

        _syncService.SyncProgressChanged += OnSyncProgress;
        _syncService.SyncCompleted       += OnSyncCompleted;

        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();

        FormClosing += OnFormClosing;
    }

    // ── Check-in / out ───────────────────────────────────────────────────────

    private async Task ToggleCheckInOutAsync()
    {
        if (_sessionService.IsCheckedIn)
            await HandleCheckOutAsync(CheckOutReasons.Manual);
        else
            await HandleCheckInAsync();
    }

    private async Task HandleCheckInAsync()
    {
        try
        {
            await _sessionService.CheckInAsync();
        }
        catch (InvalidOperationException) { /* already checked in */ }
    }

    private async Task HandleCheckOutAsync(string reason)
    {
        await _sessionService.CheckOutAsync(reason);
    }

    // ── Idle events ──────────────────────────────────────────────────────────

    private async void OnUserBecameIdle(object? sender, EventArgs e)
    {
        if (!_sessionService.IsCheckedIn) return;

        await HandleCheckOutAsync(CheckOutReasons.Idle);

        if (_settings.ShowIdleNotification)
        {
            _trayIcon.ShowBalloonTip(
                5000,
                "WorkTrack Lite – Idle Checkout",
                $"You were idle for {_settings.IdleTimeoutMinutes} minute(s). Session ended automatically.",
                ToolTipIcon.Info);
        }
    }

    private void OnUserReturnedFromIdle(object? sender, EventArgs e)
    {
        if (!_settings.PromptOnReturn || _sessionService.IsCheckedIn) return;

        // Show balloon prompt; double-clicking it will open the window
        _trayIcon.ShowBalloonTip(
            8000,
            "WorkTrack Lite – Welcome Back",
            "You're back! Click here to check in again.",
            ToolTipIcon.Info);

        _trayIcon.BalloonTipClicked += async (_, _) =>
        {
            ShowWindow();
            await HandleCheckInAsync();
        };
    }

    // ── Sync ─────────────────────────────────────────────────────────────────

    private async Task RunSyncAsync()
    {
        if (_btnSync.Tag is "running") return;

        _btnSync.Tag     = "running";
        _btnSync.Enabled = false;
        ShowSyncPanel(true);

        _syncCts = new CancellationTokenSource();
        try
        {
            await _syncService.SyncAsync(_syncCts.Token);
        }
        finally
        {
            _syncCts.Dispose();
            _syncCts = null;
        }
    }

    private void OnSyncProgress(object? sender, SyncProgressEventArgs e)
    {
        if (InvokeRequired) { Invoke(() => OnSyncProgress(sender, e)); return; }
        _lblSyncStatus.Text = $"Uploading {e.Current} / {e.Total}…";
    }

    private void OnSyncCompleted(object? sender, SyncCompletedEventArgs e)
    {
        if (InvokeRequired) { Invoke(() => OnSyncCompleted(sender, e)); return; }

        ShowSyncPanel(false);
        _btnSync.Tag     = null;
        _btnSync.Enabled = true;
        _ = RefreshGridAsync();

        string msg = e.Total == 0
            ? "Nothing to sync — all sessions are up to date."
            : $"Sync complete: {e.Succeeded} uploaded, {e.Failed} failed.";

        MessageBox.Show(msg, "Sync Result",
            MessageBoxButtons.OK,
            e.Failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
    }

    private void ShowSyncPanel(bool visible)
    {
        var panel = Controls["panelSync"];
        if (panel != null) panel.Visible = visible;
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    private void OpenSettings()
    {
        using var dlg = new SettingsForm(_settings);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _settings = dlg.Settings;
            _ = _sessionService.SaveSettingsAsync(_settings);
            _idleService.UpdateSettings(_settings);
            _syncService.UpdateSettings(_settings);
        }
    }

    // ── UI refresh helpers ───────────────────────────────────────────────────

    private void RefreshUi()
    {
        if (InvokeRequired) { Invoke(RefreshUi); return; }

        bool checkedIn = _sessionService.IsCheckedIn;

        _lblStatus.Text      = checkedIn ? "Checked In" : "Checked Out";
        _btnCheckInOut.Text  = checkedIn ? "CHECK OUT"  : "CHECK IN";
        _btnCheckInOut.BackColor = checkedIn
            ? Color.FromArgb(183, 28, 28)
            : Color.FromArgb(46, 125, 50);

        // Update tray icon and tooltip
        _trayIcon.Icon = CreateTrayIcon(checkedIn);
        _trayIcon.Text = checkedIn
            ? "WorkTrack Lite – Checked In"
            : "WorkTrack Lite – Checked Out";

        // Enable/disable tray menu items
        if (_trayMenu.Items.Count >= 6)
        {
            _trayMenu.Items[2].Enabled = !checkedIn;
            _trayMenu.Items[3].Enabled =  checkedIn;
        }
    }

    private async Task RefreshGridAsync()
    {
        var sessions = await _sessionService.GetHistoryAsync();

        if (InvokeRequired)
        {
            Invoke(() => PopulateGrid(sessions));
        }
        else
        {
            PopulateGrid(sessions);
        }
    }

    private void PopulateGrid(List<WorkSession> sessions)
    {
        _grid.Rows.Clear();
        foreach (var s in sessions)
        {
            string checkOut = s.CheckOutTime.HasValue
                ? s.CheckOutTime.Value.ToLocalTime().ToString("dd MMM yyyy HH:mm:ss")
                : "Active";

            _grid.Rows.Add(
                s.CheckInTime.ToLocalTime().ToString("dd MMM yyyy HH:mm:ss"),
                checkOut,
                s.DurationDisplay,
                s.CheckOutReason,
                s.IsSynced ? "✓" : $"Pending",
                s.SyncRetryCount);
        }
    }

    private void UpdateClock()
    {
        if (_sessionService.ActiveSession is { } session)
        {
            var elapsed = DateTime.UtcNow - session.CheckInTime;
            _lblTimer.Text = $"{(int)elapsed.TotalHours:D2}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
        }
        else
        {
            _lblTimer.Text = "00:00:00";
        }
    }

    // ── Window management ────────────────────────────────────────────────────

    private void ShowWindow()
    {
        Show();
        WindowState   = FormWindowState.Normal;
        ShowInTaskbar = true;
        Activate();
        BringToFront();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized)
        {
            Hide();
            ShowInTaskbar = false;
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            ShowInTaskbar = false;
            return;
        }

        // App is truly exiting – check out any active session
        if (_sessionService.IsCheckedIn)
            _sessionService.CheckOutAsync(CheckOutReasons.Shutdown).GetAwaiter().GetResult();

        _idleService.Stop();
        _trayIcon.Visible = false;
    }

    private static void ExitApplication()
    {
        Application.Exit();
    }

    // ── Tray icon ─────────────────────────────────────────────────────────────

    /// <summary>Generates a simple coloured 16×16 icon at runtime, avoiding embedded resources.</summary>
    private static Icon CreateTrayIcon(bool checked_in)
    {
        using var bmp = new Bitmap(16, 16);
        using var g   = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);

        var bg = checked_in
            ? Color.FromArgb(46, 125, 50)
            : Color.FromArgb(158, 158, 158);

        using var brush = new SolidBrush(bg);
        g.FillEllipse(brush, 1, 1, 14, 14);

        using var pen = new Pen(Color.White, 1.5f);
        if (checked_in)
        {
            // Checkmark
            g.DrawLines(pen, new PointF[] { new(4, 8), new(7, 11), new(12, 5) });
        }
        else
        {
            // Clock hands
            g.DrawEllipse(pen, 3, 3, 10, 10);
            g.DrawLine(pen, 8, 8, 8, 5);
            g.DrawLine(pen, 8, 8, 11, 8);
        }

        return Icon.FromHandle(bmp.GetHicon());
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static Button MakeButton(string text, Color backColor)
    {
        return new Button
        {
            Text      = text,
            Height    = 36,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font      = new Font("Segoe UI", 9f, FontStyle.Bold),
            Cursor    = Cursors.Hand,
            FlatAppearance = { BorderSize = 0 }
        };
    }
}
