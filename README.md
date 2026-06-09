# WorkTrack Lite

A lightweight Windows desktop application for tracking work sessions, built with C# WinForms on .NET 6.

---

## Features

- **Check In / Check Out** – one-click session tracking with elapsed-time display
- **System Tray Integration** – minimises to tray; full tray-menu control
- **Automatic Idle Checkout** – uses `GetLastInputInfo` (Win32) to detect inactivity; configurable timeout
- **Return Notification** – Windows balloon notification prompts the user to re-check-in on return
- **Session History** – sortable grid showing all past sessions with duration, checkout reason, and sync status
- **Local Persistence** – SQLite database stored in `%LOCALAPPDATA%\WorkTrackLite\worktrack.db`
- **Offline Support** – all operations work offline; sync attempts queue automatically
- **Cloud Sync** – "Sync Data" button uploads unsynced sessions to a REST API (mock: JSONPlaceholder)
- **Retry Logic** – failed uploads are retried on the next sync; configurable retry cap
- **Settings Dialog** – configure idle timeout, poll interval, API URL, max retries, and notification preferences
- **Single-Instance Guard** – a named Mutex prevents multiple instances from running simultaneously
- **Graceful Shutdown** – active session is automatically checked out when the application exits

---

## Project Structure

```
WorkTrackLite/
├── Program.cs                  # Entry point, bootstrap, single-instance guard
├── WorkTrackLite.csproj
│
├── Models/
│   ├── WorkSession.cs          # Session entity + computed properties
│   └── AppSettings.cs          # User-configurable settings POCO
│
├── Helpers/
│   └── Win32Interop.cs         # P/Invoke: GetLastInputInfo for idle detection
│
├── Data/
│   └── DatabaseService.cs      # SQLite CRUD, schema init, settings persistence
│
├── Services/
│   ├── IdleDetectionService.cs # Background poll loop; raises idle/return events
│   ├── SessionService.cs       # Session lifecycle (check-in, check-out, history)
│   └── SyncService.cs          # HTTP sync with per-record retry tracking
│
└── Forms/
    ├── MainForm.cs              # Primary UI + system tray
    └── SettingsForm.cs          # Modal settings dialog
```

---

## Architecture

The application follows a layered architecture with clear separation of concerns:

**Data layer** (`DatabaseService`) – all SQL lives here; the rest of the application never constructs a query. WAL journal mode is enabled for better crash resilience and concurrent reads.

**Service layer** – three focused services, each with a single responsibility:
- `IdleDetectionService` wraps the Win32 `GetLastInputInfo` API in an async polling loop and exposes domain events (`UserBecameIdle`, `UserReturnedFromIdle`). Events are marshalled back to the UI `SynchronizationContext` so subscribers need no `Invoke` calls.
- `SessionService` owns session state and is the sole path through which sessions are created or ended. It raises a `SessionChanged` event consumed by the form.
- `SyncService` manages the upload queue: it reads pending records from the DB, posts them to the API, and updates the retry counter on failure. It is fully cancellable.

**Presentation layer** (`MainForm`, `SettingsForm`) – forms subscribe to service events and call service methods. They perform no data access directly.

**Dependency wiring** is done manually in `Program.cs` (constructor injection without a DI framework), keeping the startup path transparent and the binary lean.

---

## Getting Started

### Prerequisites

- .NET 6 SDK or later
- Windows 10 / 11

### Build & Run

```bash
dotnet restore
dotnet run
```

Or open `WorkTrackLite.csproj` in Visual Studio 2022 and press F5.

### Publish (self-contained)

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

---

## Configuration

All settings are persisted in the SQLite database and editable via **⚙ Settings** in the UI.

| Setting | Default | Description |
|---|---|---|
| Idle Timeout | 5 minutes | Inactivity duration that triggers auto-checkout |
| Poll Interval | 30 seconds | How often idle time is sampled |
| Max Sync Retries | 5 | Records exceeding this are skipped during sync |
| API Base URL | `https://jsonplaceholder.typicode.com` | Mock endpoint; replace with real API |
| Idle Notification | true | Show balloon tip on idle checkout |
| Prompt on Return | true | Show balloon tip to re-check-in after idle |

---

## Mock API

The sync service posts to `{ApiBaseUrl}/posts`. JSONPlaceholder accepts any POST and returns a 201 response, making it ideal for offline testing. Replace the URL and adjust `SyncService.UploadSessionAsync` payload/endpoint to match your production API.

---

## Performance

See [PerformanceReport.md](PerformanceReport.md) for profiling results and improvement recommendations.
