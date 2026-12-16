namespace Pasty.Core.Tips;

/// <summary>The kinds of signal a tip can be based on. Each has its own switch in Settings.</summary>
[Flags]
public enum TipGroup
{
    None = 0,
    /// <summary>Disk space, Storage Sense, uptime, pending updates, startup apps.</summary>
    SystemHealth = 1,
    /// <summary>Battery level and energy saver.</summary>
    Power = 2,
    /// <summary>How you use your computer: app switching, long stretches in one app, how often you copy.
    /// Built only from the app-awareness and copy-reaction signals, plus two OS settings (clipboard history, Do Not Disturb).</summary>
    Habits = 4,
    /// <summary>Labels from the Pasty add-in in Word ("word.letter"), via the local Office bridge.</summary>
    Office = 8,
    All = SystemHealth | Power | Habits | Office,
}

/// <summary>
/// System state Pasty can read without watching the user: settings and counters the OS already keeps.
/// Every field is null when unknown (unsupported OS, not consented, or the read failed); a tip that
/// needs an unknown value simply doesn't fire.
/// </summary>
public sealed record SystemSnapshot
{
    public static readonly SystemSnapshot Unknown = new();

    // System health
    /// <summary>Free space on the system drive, 0–1.</summary>
    public double? FreeDiskFraction { get; init; }
    public double? FreeDiskGb { get; init; }
    public bool? StorageSenseOn { get; init; }
    /// <summary>Time since the last real restart. On Windows, a Fast Startup "shut down" doesn't reset it.</summary>
    public TimeSpan? Uptime { get; init; }
    /// <summary>An installed update is waiting for a restart.</summary>
    public bool? RestartPending { get; init; }
    /// <summary>Apps set to launch at sign-in (that Pasty can count; enabled ones only).</summary>
    public int? StartupAppCount { get; init; }

    // Power
    public bool? OnBattery { get; init; }
    public int? BatteryPercent { get; init; }
    public bool? EnergySaverOn { get; init; }

    // Habits (OS settings only; behaviour comes from UsageStats)
    public bool? ClipboardHistoryOn { get; init; }
    /// <summary>Notifications are already held back (Do Not Disturb, Focus, presentation mode).</summary>
    public bool? NotificationsHeld { get; init; }
}
