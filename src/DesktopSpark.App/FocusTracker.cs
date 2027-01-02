using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace DesktopSpark.App;

/// <summary>
/// Tracks the focused application — "desktop" (no window / Progman / WorkerW) or the
/// lowercase foreground exe name (e.g. "chrome.exe") — so overlays can pick a per-app
/// border thickness. Foreground changes arrive via a system EVENT_SYSTEM_FOREGROUND
/// win-event hook on the UI thread, backed by a 500 ms polling timer as a safety net.
/// Focus landing on this process itself (e.g. the settings window) keeps the previous
/// key, so live previewing stays stable while the settings GUI is open.
/// </summary>
public sealed class FocusTracker : IDisposable
{
    /// <summary>Synthetic focus key for the desktop (no foreground app window).</summary>
    public const string DesktopKey = "desktop";

    private const int EVENT_SYSTEM_FOREGROUND = 3;
    private const uint WINEVENT_OUTOFCONTEXT = 0;
    private const string ProgmanClass = "Progman";
    private const string WorkerWClass = "WorkerW";
    private const string ApplicationFrameClass = "ApplicationFrameWindow";
    private const string CoreWindowClass = "Windows.UI.Core.CoreWindow";
    private const string ApplicationFrameHostExe = "applicationframehost.exe";

    /// <summary>This process's exe name (lowercase-insensitive compare target).</summary>
    private static readonly string SelfExe = Process.GetCurrentProcess().ProcessName + ".exe";

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpProc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
        uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild,
        uint dwEventThread, uint dwmsEventTime);

    private delegate bool EnumChildProc(IntPtr hWnd, IntPtr lParam);

    // Delegate fields: the native side only keeps a function pointer, so the delegate
    // instances must be held here to keep them alive against GC.
    private readonly WinEventDelegate _winEventProc;
    private readonly EnumChildProc _enumChildProc;
    private readonly IntPtr _winEventHook;
    private readonly DispatcherTimer _timer;

    /// <summary>Pid of the UWP CoreWindow child found during enumeration.</summary>
    private uint _coreWindowPid;

    /// <summary>"desktop", the lowercase foreground exe name, or null (this process / undetermined).</summary>
    public string? CurrentKey { get; private set; }

    /// <summary>Raised on the UI thread whenever <see cref="CurrentKey"/> changes.</summary>
    public event Action<string?>? Changed;

    public FocusTracker()
    {
        _winEventProc = OnWinEvent;
        _enumChildProc = FindCoreWindow;
        _winEventHook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEventProc,
            0, 0, WINEVENT_OUTOFCONTEXT);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Reevaluate();
        _timer.Start();

        // Initial evaluation: seed the key WITHOUT raising Changed — the App layer
        // applies the initial key itself right after construction.
        string? initial = Evaluate();
        if (initial is not null)
        {
            CurrentKey = initial;
        }
    }

    /// <summary>Re-evaluates the focus key (e.g. after a settings Apply).</summary>
    public void Reevaluate()
    {
        string? key = Evaluate();
        if (key is null || key == CurrentKey)
        {
            return;
        }

        CurrentKey = key;
        Changed?.Invoke(key);
    }

    /// <summary>
    /// Resolves the focus key. Null means "keep the previous key": the foreground
    /// window belongs to this process or the owning process could not be determined.
    /// </summary>
    private string? Evaluate()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return DesktopKey;
        }

        string className = GetClassName(hwnd);
        if (className == ProgmanClass || className == WorkerWClass)
        {
            return DesktopKey;
        }

        if (className == ApplicationFrameClass)
        {
            return EvaluateUwpKey(hwnd);
        }

        return EvaluateExeKey(hwnd);
    }

    /// <summary>
    /// UWP best effort: the real app runs inside the ApplicationFrameWindow shell;
    /// find its Windows.UI.Core.CoreWindow child and resolve that pid's exe,
    /// falling back to applicationframehost.exe when undeterminable.
    /// </summary>
    private string? EvaluateUwpKey(IntPtr shellHwnd)
    {
        _coreWindowPid = 0;
        EnumChildWindows(shellHwnd, _enumChildProc, IntPtr.Zero);
        if (_coreWindowPid != 0)
        {
            string? exe = GetExeName(_coreWindowPid);
            if (exe is not null)
            {
                return exe;
            }
        }

        return ApplicationFrameHostExe;
    }

    private string? EvaluateExeKey(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        string? exe = GetExeName(pid);
        if (exe is null)
        {
            return null; // undetermined: keep the previous key
        }

        return exe.Equals(SelfExe, StringComparison.OrdinalIgnoreCase) ? CurrentKey : exe;
    }

    private bool FindCoreWindow(IntPtr child, IntPtr lParam)
    {
        if (GetClassName(child) == CoreWindowClass)
        {
            GetWindowThreadProcessId(child, out _coreWindowPid);
            return false; // stop enumerating
        }

        return true;
    }

    /// <summary>
    /// Resolves the pid's exe name live (no pid cache: pids get reused after a process
    /// exits, and a stale cache would make the new owner render the previous app's
    /// profile — the "cross-talk" between per-app plans).
    /// </summary>
    private string? GetExeName(uint pid)
    {
        if (pid == 0)
        {
            return null;
        }

        try
        {
            return (Process.GetProcessById((int)pid).ProcessName + ".exe").ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null; // exited between enumeration and lookup
        }
    }

    private static string GetClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassNameW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        // Evaluation reads GetForegroundWindow itself, so re-evaluate unconditionally.
        Reevaluate();
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_winEventHook != IntPtr.Zero)
        {
            UnhookWinEvent(_winEventHook);
        }
    }
}