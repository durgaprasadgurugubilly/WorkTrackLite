using WorkTrackLite.Models;

namespace WorkTrackLite.Forms;

/// <summary>
/// Modal settings dialog. Returns the modified <see cref="AppSettings"/>
/// through the <see cref="Settings"/> property if the user clicks Save.
/// </summary>
public sealed class SettingsForm : Form
{
    // ── Result ────────────────────────────────────────────────────────────────

    public AppSettings Settings { get; private set; }

    // ── Controls ─────────────────────────────────────────────────────────────

    private NumericUpDown _nudIdleTimeout  = null!;
    private NumericUpDown _nudPollInterval = null!;
    private NumericUpDown _nudMaxRetries   = null!;
    private TextBox       _txtApiUrl       = null!;
    private CheckBox      _chkIdleNotif    = null!;
    private CheckBox      _chkPromptReturn = null!;
    private Button        _btnSave         = null!;
    private Button        _btnCancel       = null!;

    // ── Constructor ──────────────────────────────────────────────────────────

    public SettingsForm(AppSettings current)
    {
        Settings = current;   // holds original until saved
        BuildUi();
        LoadFromSettings(current);
    }

    // ── UI ───────────────────────────────────────────────────────────────────

    private void BuildUi()
    {
        Text            = "Settings";
        Size            = new Size(400, 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox     = false;
        MinimizeBox     = false;
        StartPosition   = FormStartPosition.CenterParent;
        BackColor       = Color.FromArgb(245, 247, 250);
        Font            = new Font("Segoe UI", 9.5f);

        var layout = new TableLayoutPanel
        {
            Dock        = DockStyle.Fill,
            ColumnCount = 2,
            RowCount    = 8,
            Padding     = new Padding(16, 12, 16, 8)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        int row = 0;

        AddRow(layout, row++, "Idle Timeout (minutes):",
            _nudIdleTimeout = new NumericUpDown { Minimum = 1, Maximum = 120, Value = 5, Width = 80 });

        AddRow(layout, row++, "Idle Poll Interval (seconds):",
            _nudPollInterval = new NumericUpDown { Minimum = 5, Maximum = 300, Value = 30, Width = 80 });

        AddRow(layout, row++, "Max Sync Retries:",
            _nudMaxRetries = new NumericUpDown { Minimum = 1, Maximum = 20, Value = 5, Width = 80 });

        AddRow(layout, row++, "API Base URL:",
            _txtApiUrl = new TextBox { Width = 200, Text = "https://jsonplaceholder.typicode.com" });

        AddRow(layout, row++, "Show notification on idle checkout:",
            _chkIdleNotif = new CheckBox { Checked = true });

        AddRow(layout, row++, "Prompt to check in on return:",
            _chkPromptReturn = new CheckBox { Checked = true });

        // Spacer
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row++;

        // Buttons row
        var btnPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock          = DockStyle.Bottom,
            Height        = 46,
            Padding       = new Padding(8, 4, 8, 4),
            BackColor     = Color.White
        };

        _btnCancel = new Button
        {
            Text      = "Cancel",
            Width     = 80,
            Height    = 34,
            BackColor = Color.FromArgb(220, 220, 220),
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 }
        };

        _btnSave = new Button
        {
            Text      = "Save",
            Width     = 80,
            Height    = 34,
            BackColor = Color.FromArgb(30, 136, 229),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            FlatAppearance = { BorderSize = 0 }
        };

        btnPanel.Controls.Add(_btnCancel);
        btnPanel.Controls.Add(_btnSave);

        Controls.Add(layout);
        Controls.Add(btnPanel);

        _btnSave.Click   += OnSave;
        _btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = _btnSave;
        CancelButton = _btnCancel;
    }

    private static void AddRow(TableLayoutPanel table, int row, string labelText, Control control)
    {
        table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var lbl = new Label
        {
            Text      = labelText,
            TextAlign = ContentAlignment.MiddleLeft,
            Dock      = DockStyle.Fill
        };
        table.Controls.Add(lbl, 0, row);
        table.Controls.Add(control, 1, row);
    }

    // ── Data binding ─────────────────────────────────────────────────────────

    private void LoadFromSettings(AppSettings s)
    {
        _nudIdleTimeout.Value   = s.IdleTimeoutMinutes;
        _nudPollInterval.Value  = s.IdlePollIntervalSeconds;
        _nudMaxRetries.Value    = s.MaxSyncRetries;
        _txtApiUrl.Text         = s.ApiBaseUrl;
        _chkIdleNotif.Checked   = s.ShowIdleNotification;
        _chkPromptReturn.Checked = s.PromptOnReturn;
    }

    private void OnSave(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_txtApiUrl.Text))
        {
            MessageBox.Show("API Base URL cannot be empty.", "Validation",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Settings = new AppSettings
        {
            IdleTimeoutMinutes      = (int)_nudIdleTimeout.Value,
            IdlePollIntervalSeconds = (int)_nudPollInterval.Value,
            MaxSyncRetries          = (int)_nudMaxRetries.Value,
            ApiBaseUrl              = _txtApiUrl.Text.Trim(),
            ShowIdleNotification    = _chkIdleNotif.Checked,
            PromptOnReturn          = _chkPromptReturn.Checked
        };

        DialogResult = DialogResult.OK;
        Close();
    }
}
