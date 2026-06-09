using Microsoft.Data.Sqlite;
using WorkTrackLite.Models;

namespace WorkTrackLite.Data;

/// <summary>
/// Owns the SQLite connection and provides all CRUD operations.
/// A single shared connection is used throughout the application lifetime;
/// WAL journal mode is enabled for better concurrent-read performance.
/// </summary>
public sealed class DatabaseService : IDisposable
{
    // ── Fields ───────────────────────────────────────────────────────────────

    private readonly string _connectionString;
    private SqliteConnection? _connection;
    private readonly SemaphoreSlim _lock = new(1, 1);   // serialise writes

    // ── Constructor ──────────────────────────────────────────────────────────

    public DatabaseService(string? dbPath = null)
    {
        var path = dbPath
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WorkTrackLite",
                "worktrack.db");

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode       = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    // ── Schema ───────────────────────────────────────────────────────────────

    /// <summary>Opens the connection and applies the schema (idempotent).</summary>
    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection(_connectionString);
        await _connection.OpenAsync();

        // Enable WAL for better read concurrency and crash resilience
        await ExecuteNonQueryAsync("PRAGMA journal_mode=WAL;");
        await ExecuteNonQueryAsync("PRAGMA synchronous=NORMAL;");
        await ExecuteNonQueryAsync("PRAGMA foreign_keys=ON;");

        await ExecuteNonQueryAsync("CREATE TABLE IF NOT EXISTS WorkSessions (Id                INTEGER PRIMARY KEY AUTOINCREMENT,CheckInTime       TEXT    NOT NULL,CheckOutTime      TEXT,CheckOutReason    TEXT    NOT NULL DEFAULT 'Manual',IsSynced          INTEGER NOT NULL DEFAULT 0,SyncRetryCount    INTEGER NOT NULL DEFAULT 0,LastSyncAttempt   TEXT);");
        await ExecuteNonQueryAsync("CREATE TABLE IF NOT EXISTS AppSettings (Key   TEXT PRIMARY KEY,Value TEXT NOT NULL);");

        // Indexes for common query patterns
        await ExecuteNonQueryAsync("CREATE INDEX IF NOT EXISTS idx_sessions_checkin ON WorkSessions (CheckInTime DESC);CREATE INDEX IF NOT EXISTS idx_sessions_unsynced ON WorkSessions (IsSynced, SyncRetryCount)WHERE IsSynced = 0;");

    }

    // ── WorkSession CRUD ─────────────────────────────────────────────────────

    public async Task<int> InsertSessionAsync(WorkSession session)
    {
        const string sql = "INSERT INTO WorkSessions (CheckInTime, CheckOutTime, CheckOutReason, IsSynced, SyncRetryCount, LastSyncAttempt) VALUES (@cin, @cout, @reason, @synced, @retries, @last);SELECT last_insert_rowid();";

        await _lock.WaitAsync();
        try
        {
            await using var cmd = _connection!.CreateCommand();
            cmd.CommandText = sql;
            BindSessionParams(cmd, session);
            var result = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(result);
        }
        finally { _lock.Release(); }
    }

    public async Task UpdateSessionAsync(WorkSession session)
    {
        const string sql = " UPDATE WorkSessions SET CheckInTime       = @cin, CheckOutTime      = @cout, CheckOutReason    = @reason, IsSynced          = @synced, SyncRetryCount    = @retries, LastSyncAttempt   = @last WHERE Id = @id; ";
        await _lock.WaitAsync();
        try
        {
            await using var cmd = _connection!.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("@id", session.Id);
            BindSessionParams(cmd, session);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _lock.Release(); }
    }

    /// <summary>Returns all sessions ordered newest-first.</summary>
    public async Task<List<WorkSession>> GetAllSessionsAsync()
    {
        const string sql = "SELECT Id, CheckInTime, CheckOutTime, CheckOutReason, IsSynced, SyncRetryCount, LastSyncAttempt FROM   WorkSessions ORDER  BY CheckInTime DESC;";

        await using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync();

        var list = new List<WorkSession>();
        while (await reader.ReadAsync())
            list.Add(MapSession(reader));
        return list;
    }

    /// <summary>Returns sessions that have not been successfully synced and are under the retry cap.</summary>
    public async Task<List<WorkSession>> GetPendingSyncSessionsAsync(int maxRetries)
    {
        const string sql = "SELECT Id, CheckInTime, CheckOutTime, CheckOutReason,IsSynced, SyncRetryCount, LastSyncAttempt FROM   WorkSessions WHERE  IsSynced = 0 AND  SyncRetryCount < @maxRetries AND  CheckOutTime IS NOT NULLORDER  BY CheckInTime ASC; ";

        await using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@maxRetries", maxRetries);
        await using var reader = await cmd.ExecuteReaderAsync();

        var list = new List<WorkSession>();
        while (await reader.ReadAsync())
            list.Add(MapSession(reader));
        return list;
    }

    /// <summary>Returns the currently active session (checked-in but not out), or null.</summary>
    public async Task<WorkSession?> GetActiveSessionAsync()
    {
        const string sql = "SELECT Id, CheckInTime, CheckOutTime, CheckOutReason,IsSynced, SyncRetryCount, LastSyncAttempt FROM   WorkSessions WHERE  CheckOutTime IS NULL LIMIT  1;";

        await using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? MapSession(reader) : null;
    }

    // ── AppSettings ──────────────────────────────────────────────────────────

    public async Task<string?> GetSettingAsync(string key)
    {
        await using var cmd = _connection!.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = @key;";
        cmd.Parameters.AddWithValue("@key", key);
        var result = await cmd.ExecuteScalarAsync();
        return result as string;
    }

    public async Task SetSettingAsync(string key, string value)
    {
        await _lock.WaitAsync();
        try
        {
            await using var cmd = _connection!.CreateCommand();
            cmd.CommandText = "INSERT INTO AppSettings (Key, Value) VALUES (@key, @value) ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value; ";
            cmd.Parameters.AddWithValue("@key", key);
            cmd.Parameters.AddWithValue("@value", value);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { _lock.Release(); }
    }

    public async Task<AppSettings> LoadSettingsAsync()
    {
        var settings = new AppSettings();

        if (await GetSettingAsync("IdleTimeoutMinutes") is { } idleStr
            && int.TryParse(idleStr, out int idleMin))
            settings.IdleTimeoutMinutes = idleMin;

        if (await GetSettingAsync("IdlePollIntervalSeconds") is { } pollStr
            && int.TryParse(pollStr, out int pollSec))
            settings.IdlePollIntervalSeconds = pollSec;

        if (await GetSettingAsync("ApiBaseUrl") is { } url)
            settings.ApiBaseUrl = url;

        if (await GetSettingAsync("MaxSyncRetries") is { } retriesStr
            && int.TryParse(retriesStr, out int retries))
            settings.MaxSyncRetries = retries;

        if (await GetSettingAsync("ShowIdleNotification") is { } notifStr
            && bool.TryParse(notifStr, out bool notif))
            settings.ShowIdleNotification = notif;

        if (await GetSettingAsync("PromptOnReturn") is { } promptStr
            && bool.TryParse(promptStr, out bool prompt))
            settings.PromptOnReturn = prompt;

        return settings;
    }

    public async Task SaveSettingsAsync(AppSettings s)
    {
        await SetSettingAsync("IdleTimeoutMinutes",      s.IdleTimeoutMinutes.ToString());
        await SetSettingAsync("IdlePollIntervalSeconds", s.IdlePollIntervalSeconds.ToString());
        await SetSettingAsync("ApiBaseUrl",              s.ApiBaseUrl);
        await SetSettingAsync("MaxSyncRetries",          s.MaxSyncRetries.ToString());
        await SetSettingAsync("ShowIdleNotification",    s.ShowIdleNotification.ToString());
        await SetSettingAsync("PromptOnReturn",          s.PromptOnReturn.ToString());
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static void BindSessionParams(SqliteCommand cmd, WorkSession s)
    {
        cmd.Parameters.AddWithValue("@cin",     s.CheckInTime.ToString("O"));
        cmd.Parameters.AddWithValue("@cout",    s.CheckOutTime.HasValue ? (object)s.CheckOutTime.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("@reason",  s.CheckOutReason);
        cmd.Parameters.AddWithValue("@synced",  s.IsSynced ? 1 : 0);
        cmd.Parameters.AddWithValue("@retries", s.SyncRetryCount);
        cmd.Parameters.AddWithValue("@last",    s.LastSyncAttempt.HasValue ? (object)s.LastSyncAttempt.Value.ToString("O") : DBNull.Value);
    }

    private static WorkSession MapSession(SqliteDataReader r) => new()
    {
        Id              = r.GetInt32(0),
        CheckInTime     = DateTime.Parse(r.GetString(1)).ToUniversalTime(),
        CheckOutTime    = r.IsDBNull(2) ? null : DateTime.Parse(r.GetString(2)).ToUniversalTime(),
        CheckOutReason  = r.GetString(3),
        IsSynced        = r.GetInt32(4) == 1,
        SyncRetryCount  = r.GetInt32(5),
        LastSyncAttempt = r.IsDBNull(6) ? null : DateTime.Parse(r.GetString(6)).ToUniversalTime()
    };

    private async Task ExecuteNonQueryAsync(string sql)
    {
        await using var cmd = _connection!.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    // ── IDisposable ──────────────────────────────────────────────────────────

    public void Dispose()
    {
        _connection?.Dispose();
        _lock.Dispose();
    }
}
