using System.Runtime.InteropServices;

namespace WorkTrackLite.Helpers;

/// <summary>
/// Thin P/Invoke wrapper around the Win32 APIs used for idle-time detection.
/// All methods are pure reads with no side effects.
/// </summary>
public static class Win32Interop
{
    // ── Structures ──────────────────────────────────────────────────────────

    /// <summary>
    /// Mirrors the native LASTINPUTINFO structure.
    /// cbSize must be set to sizeof(LASTINPUTINFO) before calling GetLastInputInfo.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;

        /// <summary>
        /// The tick count (from Environment.TickCount / GetTickCount) of the last input event.
        /// </summary>
        public uint dwTime;
    }

    // ── P/Invoke declarations ────────────────────────────────────────────────

    [DllImport("user32.dll", SetLastError = false)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    // ── Public API ───────────────────────────────────────────────────────────

    /// <summary>
    /// Returns the amount of time that has elapsed since the last keyboard or mouse event.
    /// Falls back to TimeSpan.Zero if the Win32 call fails (e.g. in a headless environment).
    /// </summary>
    public static TimeSpan GetIdleTime()
    {
        var info = new LASTINPUTINFO
        {
            cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()
        };

        if (!GetLastInputInfo(ref info))
            return TimeSpan.Zero;

        // Environment.TickCount wraps at ~24.9 days; handle the rollover with an unchecked cast.
        uint currentTick  = (uint)Environment.TickCount;
        uint idleMilliseconds = unchecked(currentTick - info.dwTime);

        return TimeSpan.FromMilliseconds(idleMilliseconds);
    }

    /// <summary>
    /// Convenience overload: returns true when the system has been idle for at least
    /// <paramref name="threshold"/>.
    /// </summary>
    public static bool IsIdleLongerThan(TimeSpan threshold) =>
        GetIdleTime() >= threshold;
}
