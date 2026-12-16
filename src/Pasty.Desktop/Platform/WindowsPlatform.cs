using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Pasty.Core.Platform;
using Pasty.Core.Tips;

namespace Pasty.Desktop.Platform;

[SupportedOSPlatform("windows")]
internal sealed class WindowsPlatform : IPlatformServices
{
    public string Name => "Windows";

    public IReadOnlyList<string> Limitations => [];

    public bool SupportsActiveAppAwareness => true;

    /// <summary>Settings → Accessibility → Visual effects → Animation effects.</summary>
    public bool PrefersReducedMotion
    {
        get
        {
            const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
            var enabled = true;
            return SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref enabled, 0) && !enabled;
        }
    }

    /// <summary>
    /// Store (MSIX) installs can't use the Run key: Windows virtualizes registry writes for packaged
    /// apps, so the entry would silently do nothing. They declare a startup task in the package instead.
    /// </summary>
    public IStartupRegistration Startup { get; } =
#if WINDOWS10_0_17763_0_OR_GREATER
        IsPackaged && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763) ? new PackagedStartupTask() :
#endif
        new RunKeyStartup();

    /// <summary>True when running from an MSIX package (e.g. installed from the Microsoft Store).</summary>
    public static bool IsPackaged
    {
        get
        {
            const int AppModelErrorNoPackage = 15700;
            var length = 0;
            return GetCurrentPackageFullName(ref length, null) != AppModelErrorNoPackage;
        }
    }

    /// <summary>True when Windows started Pasty through its packaged startup task (i.e. at sign-in).</summary>
    public static bool LaunchedByStartupTask()
    {
#if WINDOWS10_0_17763_0_OR_GREATER
        if (!IsPackaged || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return false;
        try
        {
            return Windows.ApplicationModel.AppInstance.GetActivatedEventArgs()?.Kind
                == Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return false;
        }
#else
        return false;
#endif
    }

    public ISecretStore Secrets { get; } = new DpapiSecretStore();

    public TimeSpan? GetIdleTime()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return null;
        // Both are 32-bit tick counts; unsigned subtraction handles wrap-around.
        return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.dwTime));
    }

    public bool IsSomethingFullScreen()
    {
        if (SHQueryUserNotificationState(out var state) != 0) return false;
        // QUNS_BUSY, QUNS_RUNNING_D3D_FULL_SCREEN, QUNS_PRESENTATION_MODE
        return state is 2 or 3 or 4;
    }

    public (int X, int Y)? GetCursorPosition() => GetCursorPos(out var p) ? (p.X, p.Y) : null;

    public string? GetForegroundProcessName()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    public long? GetClipboardChangeStamp() => GetClipboardSequenceNumber();

    public SystemSnapshot GetSystemState(TipGroup groups)
    {
        var snapshot = SystemSnapshot.Unknown;
        if (groups.HasFlag(TipGroup.SystemHealth))
        {
            var (fraction, gb) = SystemDriveSpace();
            snapshot = snapshot with
            {
                FreeDiskFraction = fraction,
                FreeDiskGb = gb,
                StorageSenseOn = ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy", "01") is { } policy
                    ? policy == 1 : null,
                // Ticks since boot. Fast Startup "shut down" is a hibernate, so it doesn't reset this; Restart does.
                Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64),
                RestartPending = KeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired")
                    || KeyExists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"),
                StartupAppCount = CountStartupApps(),
            };
        }

        if (groups.HasFlag(TipGroup.Power) && GetSystemPowerStatus(out var power))
        {
            var hasBattery = power.BatteryFlag != 128 && power.BatteryFlag != 255 && power.BatteryLifePercent <= 100;
            snapshot = snapshot with
            {
                OnBattery = hasBattery ? power.ACLineStatus == 0 : false,
                BatteryPercent = hasBattery ? power.BatteryLifePercent : null,
                EnergySaverOn = hasBattery ? power.SystemStatusFlag == 1 : null,
            };
        }

        if (groups.HasFlag(TipGroup.Habits))
        {
            // If an administrator disabled clipboard history, suggesting it would only frustrate.
            var blocked = ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowClipboardHistory") == 0;
            snapshot = snapshot with
            {
                ClipboardHistoryOn = blocked ? null : ReadDword(Registry.CurrentUser, @"Software\Microsoft\Clipboard", "EnableClipboardHistory") == 1,
                // 5 = QUNS_ACCEPTS_NOTIFICATIONS; anything else (busy, presentation, quiet time) means they're held.
                NotificationsHeld = SHQueryUserNotificationState(out var state) == 0 ? state != 5 : null,
            };
        }
        return snapshot;
    }

    private static (double? Fraction, double? Gb) SystemDriveSpace()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            if (!drive.IsReady || drive.TotalSize <= 0) return (null, null);
            return ((double)drive.AvailableFreeSpace / drive.TotalSize, drive.AvailableFreeSpace / 1e9);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, null);
        }
    }

    /// <summary>
    /// Counts entries in the Run keys and Startup folders, minus the ones switched off in Task Manager or
    /// Settings (Explorer's StartupApproved lists; an odd first byte means disabled). Packaged apps'
    /// startup tasks aren't counted, so this is a lower bound.
    /// </summary>
    private static int? CountStartupApps()
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        try
        {
            var count = 0;
            count += CountEnabled(Registry.CurrentUser, ValueNames(Registry.CurrentUser, Run), Approved + "Run");
            count += CountEnabled(Registry.LocalMachine, ValueNames(Registry.LocalMachine, Run), Approved + "Run");
            count += CountEnabled(Registry.LocalMachine, ValueNames(Registry.LocalMachine, Run32), Approved + "Run32");
            count += CountEnabled(Registry.CurrentUser, FolderEntries(Environment.SpecialFolder.Startup), Approved + "StartupFolder");
            count += CountEnabled(Registry.LocalMachine, FolderEntries(Environment.SpecialFolder.CommonStartup), Approved + "StartupFolder");
            return count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }

        static IEnumerable<string> ValueNames(RegistryKey hive, string path)
        {
            using var key = hive.OpenSubKey(path);
            return key?.GetValueNames().Where(n => n.Length > 0).ToArray() ?? [];
        }

        static IEnumerable<string> FolderEntries(Environment.SpecialFolder folder)
        {
            var path = Environment.GetFolderPath(folder);
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return [];
            return Directory.EnumerateFiles(path)
                .Select(Path.GetFileName)
                .Where(n => n is not null && !n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))!;
        }

        static int CountEnabled(RegistryKey hive, IEnumerable<string> names, string approvedPath)
        {
            using var approved = hive.OpenSubKey(approvedPath);
            return names.Count(name => approved?.GetValue(name) is not byte[] { Length: > 0 } flags || flags[0] % 2 == 0);
        }
    }

    private static int? ReadDword(RegistryKey hive, string path, string name)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key?.GetValue(name) is int value ? value : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static bool KeyExists(RegistryKey hive, string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>Keep Pasty out of Alt+Tab and Task View; it's a companion, not a window you switch to.</summary>
    public static void HideFromAltTab(IntPtr hwnd)
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
        var style = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, (IntPtr)((style | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW));
    }

    private sealed class RunKeyStartup : IStartupRegistration
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public bool IsEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Pasty") is string;
        }

        public void Set(bool enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } exe)
                key.SetValue("Pasty", $"\"{exe}\" {Program.StartupArgument}");
            else
                key.DeleteValue("Pasty", throwOnMissingValue: false);
        }
    }

#if WINDOWS10_0_17763_0_OR_GREATER
    /// <summary>
    /// The startup task declared in the package manifest (TaskId "PastyStartup"). Users can also
    /// switch it in Windows Settings → Apps → Startup; when they've disabled it there, Windows won't
    /// let Pasty re-enable it, and the toggle in Pasty's settings will simply stay off.
    /// </summary>
    [SupportedOSPlatform("windows10.0.17763.0")]
    private sealed class PackagedStartupTask : IStartupRegistration
    {
        private const string TaskId = "PastyStartup";

        public bool IsEnabled() => State() is Windows.ApplicationModel.StartupTaskState.Enabled
            or Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;

        public void Set(bool enabled) => Run(async () =>
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(TaskId);
            if (enabled) await task.RequestEnableAsync();
            else task.Disable();
            return 0;
        });

        private static Windows.ApplicationModel.StartupTaskState State() =>
            Run(async () => (await Windows.ApplicationModel.StartupTask.GetAsync(TaskId)).State);

        // WinRT async calls run off the UI thread so blocking on them can't deadlock it.
        private static T Run<T>(Func<Task<T>> work) => Task.Run(work).GetAwaiter().GetResult();
    }
#endif

    private sealed class DpapiSecretStore : ISecretStore
    {
        private static readonly byte[] Entropy = "Pasty has entered the chat."u8.ToArray();

        public string Description => "Encrypted with Windows DPAPI; only your Windows account can read it.";

        // Each DPAPI blob is self-contained, so the slot needs no special handling.
        public string Protect(string secret, string slot) =>
            "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser));

        public string? Unprotect(string? protectedSecret)
        {
            if (protectedSecret is null || !protectedSecret.StartsWith("dpapi:")) return null;
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedSecret[6..]), Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return null;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentPackageFullName(ref int length, char[]? name);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
