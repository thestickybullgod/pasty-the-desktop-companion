using Pasty.Core.Context;

namespace Pasty.Core.Tips;

/// <summary>Which operating system a tip applies to.</summary>
public enum TipOs
{
    Any,
    Windows,
    Linux,
}

/// <summary>A button on a tip that opens the relevant setting. Targets are URIs or paths, opened by the OS shell.</summary>
public sealed record TipAction(string Label, string? Windows = null, string? Linux = null)
{
    public string? TargetFor(TipOs os) => os switch
    {
        TipOs.Windows => Windows,
        TipOs.Linux => Linux,
        _ => null,
    };
}

/// <summary>What a rule can look at: system state, usage counters and the time. Nothing else exists to look at.</summary>
public sealed record TipInputs(SystemSnapshot System, UsageStats Usage, DateTime Now, TipOs Os);

/// <summary>
/// One suggestion: when it applies, what Pasty says, and how Pasty knew. Rules are data, like
/// <see cref="Personality.Lines"/>, so adding a tip never touches the engine.
/// </summary>
public sealed record TipRule(
    string Id,
    TipGroup Group,
    TipOs Os,
    TimeSpan Cooldown,
    Func<TipInputs, bool> When,
    Func<TipInputs, string> Text,
    Func<TipInputs, string> HowIKnew,
    TipAction? Action = null,
    PastyReaction Reaction = PastyReaction.Happy);

/// <summary>A tip ready to show.</summary>
public sealed record Tip(TipRule Rule, string Text, string HowIKnew, string? ActionLabel, string? ActionTarget)
{
    public string Id => Rule.Id;
}

public static class TipCatalog
{
    // Thresholds, kept together so they're easy to tune.
    public const int ManyCopiesPerHour = 15;
    public const int ManySwitches = 20;
    public const double DiskTightFraction = 0.15;
    public const double DiskCriticalFraction = 0.08;
    public const int LongUptimeDays = 14;
    public const int ManyStartupApps = 8;
    public static readonly TimeSpan LongFocusStretch = TimeSpan.FromMinutes(45);
    public const int LowBattery = 20;
    public const int CriticalBattery = 10;

    /// <summary>Kinds of app where a long stretch usually means deep work.</summary>
    private static readonly Dictionary<string, string> DeepWork = new()
    {
        [AppClassifier.Code] = "your code editor",
        [AppClassifier.Writing] = "your document",
        [AppClassifier.Spreadsheet] = "that spreadsheet",
        [AppClassifier.Slides] = "your slides",
    };

    public static readonly IReadOnlyList<TipRule> All =
    [
        // ------------------------------------------------------------ power (most urgent first)
        new("battery-critical", TipGroup.Power, TipOs.Any, TimeSpan.FromHours(4),
            i => i.System.OnBattery == true && i.System.BatteryPercent <= CriticalBattery,
            i => $"Battery's at {i.System.BatteryPercent}%. Time to find a charger, before we both fade to black.",
            i => $"Your computer reports it's unplugged with {i.System.BatteryPercent}% left.",
            Reaction: PastyReaction.Surprised),

        new("energy-saver", TipGroup.Power, TipOs.Windows, TimeSpan.FromHours(12),
            i => i.System.OnBattery == true && i.System.BatteryPercent is > CriticalBattery and <= LowBattery
                 && i.System.EnergySaverOn == false,
            i => $"Battery's at {i.System.BatteryPercent}% and energy saver is off. Turning it on stretches what's left.",
            i => $"Windows reports you're unplugged at {i.System.BatteryPercent}% with energy saver off.",
            new TipAction("Energy saver settings", Windows: "ms-settings:batterysaver")),

        // ------------------------------------------------------------ system health
        new("restart-pending", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(2),
            i => i.System.RestartPending == true,
            _ => "An update is waiting for a restart to finish installing. Pick a moment that suits you; I'll hold the door.",
            i => i.Os == TipOs.Linux
                ? "Your system left a note (/var/run/reboot-required) saying a restart is needed."
                : "Windows Update has flagged that a restart is needed.",
            new TipAction("Open Windows Update", Windows: "ms-settings:windowsupdate")),

        new("restart", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(3),
            i => i.System.Uptime is { } up && up.TotalDays >= LongUptimeDays && i.System.RestartPending != true,
            i => $"Your computer has been running for {(int)i.System.Uptime!.Value.TotalDays} days straight. A restart clears out the cobwebs."
                 + (i.Os == TipOs.Windows ? " Fun fact: Shut down doesn't count, thanks to Fast Startup. Only Restart does." : ""),
            i => $"The system reports its last restart was {(int)i.System.Uptime!.Value.TotalDays} days ago."),

        new("storage-sense", TipGroup.SystemHealth, TipOs.Windows, TimeSpan.FromDays(7),
            i => i.System.FreeDiskFraction < DiskTightFraction && i.System.StorageSenseOn == false,
            i => $"Your system drive is {FullPercent(i)}% full. Storage Sense can clear temp files and empty the Recycle Bin on its own. Want to switch it on?",
            i => $"Your system drive has {i.System.FreeDiskGb:0.#} GB free, and Storage Sense is off.",
            new TipAction("Storage settings", Windows: "ms-settings:storagesense")),

        new("low-disk", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(3),
            i => i.System.FreeDiskFraction < DiskCriticalFraction && i.System.StorageSenseOn != false,
            i => $"Your system drive is nearly full: {i.System.FreeDiskGb:0.#} GB left. Updates fail and things get sluggish when it's this tight. The Downloads folder is the usual suspect.",
            i => $"Your system drive reports {i.System.FreeDiskGb:0.#} GB free ({100 - FullPercent(i)}%).",
            new TipAction("Take a look", Windows: "ms-settings:storagesense", Linux: DownloadsFolder()),
            PastyReaction.Surprised),

        new("startup-apps", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(14),
            i => i.System.StartupAppCount >= ManyStartupApps,
            i => $"{i.System.StartupAppCount} apps start every time you sign in. Each one slows startup a little. Want to trim the list? (I'll understand if I make the cut.)",
            i => i.Os == TipOs.Linux
                ? $"I counted {i.System.StartupAppCount} entries in your autostart folder."
                : $"I counted {i.System.StartupAppCount} enabled entries in your startup lists.",
            new TipAction("Startup apps", Windows: "ms-settings:startupapps", Linux: AutostartFolder())),

        // ------------------------------------------------------------ habits
        new("clipboard-history", TipGroup.Habits, TipOs.Windows, TimeSpan.FromDays(7),
            i => i.Usage.CopiesLastHour >= ManyCopiesPerHour && i.System.ClipboardHistoryOn == false,
            _ => "You've been copying a lot! Turn on clipboard history and Win+V brings back your last 25 copies. I'd know. I am, spiritually, a clipboard.",
            i => $"You copied {i.Usage.CopiesLastHour} times in the last hour (I count copies; I never read them), and clipboard history is off.",
            new TipAction("Clipboard settings", Windows: "ms-settings:clipboard"),
            PastyReaction.Smug),

        new("virtual-desktops", TipGroup.Habits, TipOs.Windows, TimeSpan.FromDays(7),
            i => i.Usage.AppSwitchesLast10Minutes >= ManySwitches && i.Usage.DistinctAppsLast10Minutes >= 5,
            _ => "Lots of apps in play! Win+Ctrl+D makes a fresh virtual desktop, and Win+Ctrl+Left/Right moves between them. One for work, one for... also work.",
            i => $"You switched apps {i.Usage.AppSwitchesLast10Minutes} times in 10 minutes, across {i.Usage.DistinctAppsLast10Minutes} kinds of app. I only know the kind, never the window."),

        new("snap", TipGroup.Habits, TipOs.Windows, TimeSpan.FromDays(7),
            i => i.Usage.AppSwitchesLast10Minutes >= ManySwitches && i.Usage.DistinctAppsLast10Minutes <= 3,
            _ => "You're bouncing between the same couple of apps. Snap them side by side: Win+Left on one, Win+Right on the other. Win+Z shows more layouts.",
            i => $"You switched apps {i.Usage.AppSwitchesLast10Minutes} times in 10 minutes, among {i.Usage.DistinctAppsLast10Minutes} kinds of app. I only know the kind, never the window.",
            new TipAction("Multitasking settings", Windows: "ms-settings:multitasking")),

        new("snap-linux", TipGroup.Habits, TipOs.Linux, TimeSpan.FromDays(7),
            i => i.Usage.AppSwitchesLast10Minutes >= ManySwitches && i.Usage.DistinctAppsLast10Minutes <= 3,
            _ => "You're bouncing between the same couple of apps. On most desktops Super+Left and Super+Right snap a window to each half of the screen.",
            i => $"You switched apps {i.Usage.AppSwitchesLast10Minutes} times in 10 minutes, among {i.Usage.DistinctAppsLast10Minutes} kinds of app. I only know the kind, never the window."),

        new("focus", TipGroup.Habits, TipOs.Any, TimeSpan.FromDays(1),
            i => i.Usage.CurrentApp is { } app && DeepWork.ContainsKey(app)
                 && i.Usage.TimeInCurrentApp >= LongFocusStretch && i.System.NotificationsHeld != true,
            i => $"You've been deep in {DeepWork[i.Usage.CurrentApp!]} for {(int)i.Usage.TimeInCurrentApp.TotalMinutes} minutes. Do Not Disturb would hold notifications so you can keep going. Want it?",
            i => $"The same kind of app has been in front for {(int)i.Usage.TimeInCurrentApp.TotalMinutes} minutes"
                 + (i.System.NotificationsHeld == false ? ", and notifications are on." : "."),
            new TipAction("Notification settings", Windows: "ms-settings:notifications")),

        // ------------------------------------------------------------ Word (via the add-in)
        .. WordSignals.Rules,
        .. ExcelSignals.Rules,
    ];

    private static int FullPercent(TipInputs i) => (int)Math.Round((1 - i.System.FreeDiskFraction!.Value) * 100);

    private static string DownloadsFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private static string AutostartFolder()
    {
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrEmpty(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(config, "autostart");
    }
}
