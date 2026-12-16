using Pasty.Core.Context;
using Pasty.Core.Settings;
using Pasty.Core.Tips;

namespace Pasty.Core.Tests;

public class TipEngineTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    private static PastySettings On(int perDay = 3) => new() { TipsEnabled = true, TipsPerDay = perDay };

    private static TipInputs Inputs(SystemSnapshot? system = null, UsageStats? usage = null, DateTime? now = null, TipOs os = TipOs.Windows) =>
        new(system ?? SystemSnapshot.Unknown, usage ?? UsageStats.None, now ?? Now, os);

    private static readonly SystemSnapshot NeedsRestart = new() { Uptime = TimeSpan.FromDays(30) };

    /// <summary>Two always-true rules, so gap and limit behaviour can be tested without real conditions.</summary>
    private static TipEngine Engine(TipBook? book = null) => new(book ?? new TipBook(null),
    [
        new("a", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(1), _ => true, _ => "Tip A", _ => "because A"),
        new("b", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(1), _ => true, _ => "Tip B", _ => "because B"),
        new("c", TipGroup.SystemHealth, TipOs.Any, TimeSpan.FromDays(1), _ => true, _ => "Tip C", _ => "because C"),
    ]);

    [Fact]
    public void Tips_are_off_by_default()
    {
        var engine = new TipEngine(new TipBook(null));
        Assert.Null(engine.Next(new PastySettings(), Inputs(NeedsRestart)));
        Assert.Equal(TipGroup.None, TipEngine.EnabledGroups(new PastySettings()));
    }

    [Fact]
    public void A_matching_rule_produces_a_tip_with_its_explanation()
    {
        var tip = new TipEngine(new TipBook(null)).Next(On(), Inputs(NeedsRestart));
        Assert.NotNull(tip);
        Assert.Equal("restart", tip.Id);
        Assert.Contains("30 days", tip.Text);
        Assert.Contains("30 days", tip.HowIKnew);
    }

    [Fact]
    public void A_switched_off_group_is_never_used()
    {
        var settings = On();
        settings.TipsSystemHealth = false;
        Assert.Null(new TipEngine(new TipBook(null)).Next(settings, Inputs(NeedsRestart)));
    }

    [Fact]
    public void Rules_for_another_os_are_skipped()
    {
        var lowBattery = new SystemSnapshot { OnBattery = true, BatteryPercent = 15, EnergySaverOn = false };
        var engine = new TipEngine(new TipBook(null));
        Assert.Equal("energy-saver", engine.Next(On(), Inputs(lowBattery, os: TipOs.Windows))?.Id);
        Assert.Null(engine.Next(On(), Inputs(lowBattery, os: TipOs.Linux)));
    }

    [Fact]
    public void Unknown_values_never_trigger_a_tip()
    {
        // Every rule, against a snapshot where nothing is known and nothing has been observed.
        var engine = new TipEngine(new TipBook(null));
        foreach (var os in new[] { TipOs.Windows, TipOs.Linux })
            Assert.Null(engine.Next(On(), Inputs(os: os)));
    }

    [Fact]
    public void Tips_keep_a_minimum_gap_and_a_daily_limit()
    {
        var engine = Engine();
        var first = engine.Next(On(), Inputs())!;
        engine.Shown(first, Now);

        Assert.Null(engine.Next(On(), Inputs(now: Now.AddMinutes(30))));

        var second = engine.Next(On(), Inputs(now: Now + TipEngine.BaseGap))!;
        Assert.NotEqual(first.Id, second.Id);
        engine.Shown(second, Now + TipEngine.BaseGap);

        // Daily limit of 2 reached, however long we wait today.
        var limited = On(perDay: 2);
        Assert.Null(engine.Next(limited, Inputs(now: Now.Date.AddHours(23))));
        Assert.NotNull(engine.Next(limited, Inputs(now: Now.Date.AddDays(1).AddHours(9))));
    }

    [Fact]
    public void Waving_tips_away_makes_pasty_wait_longer()
    {
        var engine = Engine();
        Assert.Equal(TipEngine.BaseGap, engine.CurrentGap);
        for (var i = 0; i < TipEngine.PatienceBeforeBackoff; i++) engine.Ignored();
        Assert.Equal(TipEngine.BaseGap, engine.CurrentGap);
        engine.Ignored();
        Assert.Equal(TipEngine.BaseGap * 2, engine.CurrentGap);
        for (var i = 0; i < 20; i++) engine.Ignored();
        Assert.Equal(TipEngine.MaxGap, engine.CurrentGap);

        engine.Engaged();
        Assert.Equal(TipEngine.BaseGap, engine.CurrentGap);
    }

    [Fact]
    public void Not_now_snoozes_and_never_mutes()
    {
        var engine = Engine();
        engine.NotNow("a", Now);
        engine.Never("b");

        Assert.Equal("c", engine.Next(On(), Inputs())?.Id);
        Assert.Equal("a", engine.Next(On(), Inputs(now: Now + TipEngine.NotNowSnooze + TimeSpan.FromMinutes(1)))?.Id);

        engine.Never("a");
        engine.Never("c");
        Assert.Null(engine.Next(On(), Inputs(now: Now.AddDays(30))));
        Assert.Equal(3, engine.MutedCount);

        engine.UnmuteAll();
        Assert.NotNull(engine.Next(On(), Inputs(now: Now.AddDays(30))));
    }

    [Fact]
    public void Each_tip_waits_out_its_own_cooldown()
    {
        var engine = new TipEngine(new TipBook(null));
        var tip = engine.Next(On(), Inputs(NeedsRestart))!;
        engine.Shown(tip, Now);
        Assert.Null(engine.Next(On(), Inputs(NeedsRestart, now: Now.AddDays(1))));
        Assert.Equal("restart", engine.Next(On(), Inputs(NeedsRestart, now: Now.AddDays(4)))?.Id);
    }

    [Fact]
    public void Tip_history_survives_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pasty-tips-{Guid.NewGuid():N}.json");
        try
        {
            var engine = Engine(new TipBook(path));
            engine.Shown(engine.Next(On(), Inputs())!, Now);
            engine.Never("b");

            var reloaded = Engine(new TipBook(path));
            Assert.Null(reloaded.Next(On(), Inputs(now: Now.AddMinutes(10))));   // gap remembered
            Assert.Equal(1, reloaded.MutedCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_corrupt_tip_file_is_ignored()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pasty-tips-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "{ not json");
        try
        {
            Assert.NotNull(Engine(new TipBook(path)).Next(On(), Inputs()));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class TipCatalogTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    private static string? Fire(SystemSnapshot system, UsageStats? usage = null, TipOs os = TipOs.Windows) =>
        new TipEngine(new TipBook(null)).Next(new PastySettings { TipsEnabled = true }, new TipInputs(system, usage ?? UsageStats.None, Now, os))?.Id;

    [Fact]
    public void Ids_are_unique_and_every_tip_explains_itself()
    {
        Assert.Equal(TipCatalog.All.Count, TipCatalog.All.Select(r => r.Id).Distinct().Count());
        foreach (var rule in TipCatalog.All)
        {
            Assert.True(rule.Cooldown >= TimeSpan.FromHours(4), rule.Id);
            Assert.NotEqual(TipGroup.None, rule.Group);
        }
    }

    [Fact]
    public void Tip_buttons_only_open_settings_pages_or_folders()
    {
        foreach (var action in TipCatalog.All.Select(r => r.Action).OfType<TipAction>())
        {
            if (action.Windows is { } w) Assert.StartsWith("ms-settings:", w);
            if (action.Linux is { } l) Assert.True(Path.IsPathRooted(l), l);
        }
    }

    [Theory]
    [InlineData(0.05, 25.0, true, "low-disk")]          // critical, Storage Sense already on
    [InlineData(0.05, 25.0, null, "low-disk")]          // critical, unknown (Linux)
    [InlineData(0.12, 60.0, false, "storage-sense")]    // tight, Storage Sense off
    [InlineData(0.12, 60.0, true, null)]                // tight but Storage Sense handles it
    [InlineData(0.40, 200.0, false, null)]              // plenty of space
    public void Disk_tips(double free, double gb, bool? storageSense, string? expected) =>
        Assert.Equal(expected, Fire(new SystemSnapshot { FreeDiskFraction = free, FreeDiskGb = gb, StorageSenseOn = storageSense }));

    [Fact]
    public void A_pending_update_beats_a_long_uptime()
    {
        Assert.Equal("restart-pending", Fire(new SystemSnapshot { Uptime = TimeSpan.FromDays(20), RestartPending = true }));
        Assert.Equal("restart", Fire(new SystemSnapshot { Uptime = TimeSpan.FromDays(20), RestartPending = false }));
        Assert.Null(Fire(new SystemSnapshot { Uptime = TimeSpan.FromDays(3) }));
    }

    [Fact]
    public void Startup_apps()
    {
        Assert.Equal("startup-apps", Fire(new SystemSnapshot { StartupAppCount = 12 }));
        Assert.Null(Fire(new SystemSnapshot { StartupAppCount = 4 }));
    }

    [Theory]
    [InlineData(true, 8, null, "battery-critical")]
    [InlineData(true, 18, false, "energy-saver")]
    [InlineData(true, 18, true, null)]
    [InlineData(false, 8, false, null)]   // plugged in
    public void Battery_tips(bool onBattery, int percent, bool? saver, string? expected) =>
        Assert.Equal(expected, Fire(new SystemSnapshot { OnBattery = onBattery, BatteryPercent = percent, EnergySaverOn = saver }));

    [Fact]
    public void Clipboard_history_needs_lots_of_copies_and_the_setting_off()
    {
        var busy = UsageStats.None with { CopiesLastHour = 20 };
        Assert.Equal("clipboard-history", Fire(new SystemSnapshot { ClipboardHistoryOn = false }, busy));
        Assert.Null(Fire(new SystemSnapshot { ClipboardHistoryOn = true }, busy));
        Assert.Null(Fire(new SystemSnapshot { ClipboardHistoryOn = null }, busy));   // e.g. blocked by policy
        Assert.Null(Fire(new SystemSnapshot { ClipboardHistoryOn = false }, UsageStats.None with { CopiesLastHour = 3 }));
    }

    [Fact]
    public void App_switching_suggests_snap_or_virtual_desktops()
    {
        Assert.Equal("snap", Fire(SystemSnapshot.Unknown, UsageStats.None with { AppSwitchesLast10Minutes = 25, DistinctAppsLast10Minutes = 2 }));
        Assert.Equal("snap-linux", Fire(SystemSnapshot.Unknown, UsageStats.None with { AppSwitchesLast10Minutes = 25, DistinctAppsLast10Minutes = 2 }, TipOs.Linux));
        Assert.Equal("virtual-desktops", Fire(SystemSnapshot.Unknown, UsageStats.None with { AppSwitchesLast10Minutes = 25, DistinctAppsLast10Minutes = 6 }));
        Assert.Null(Fire(SystemSnapshot.Unknown, UsageStats.None with { AppSwitchesLast10Minutes = 5, DistinctAppsLast10Minutes = 2 }));
    }

    [Fact]
    public void A_long_stretch_of_deep_work_suggests_do_not_disturb()
    {
        var deep = UsageStats.None with { CurrentApp = AppClassifier.Code, TimeInCurrentApp = TimeSpan.FromMinutes(50) };
        Assert.Equal("focus", Fire(new SystemSnapshot { NotificationsHeld = false }, deep));
        Assert.Null(Fire(new SystemSnapshot { NotificationsHeld = true }, deep));
        Assert.Null(Fire(SystemSnapshot.Unknown, deep with { CurrentApp = AppClassifier.Browser }));
        Assert.Null(Fire(SystemSnapshot.Unknown, deep with { TimeInCurrentApp = TimeSpan.FromMinutes(10) }));
    }
}

public class UsageTrackerTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    [Fact]
    public void Counts_copies_and_switches_in_their_windows()
    {
        var tracker = new UsageTracker();
        tracker.Record(new ContextSignal(ContextKind.Clipboard, "text"), Now.AddMinutes(-90));   // too old
        for (var i = 0; i < 5; i++)
            tracker.Record(new ContextSignal(ContextKind.Clipboard, "url"), Now.AddMinutes(-i));
        tracker.Record(new ContextSignal(ContextKind.ActiveApp, "code"), Now.AddMinutes(-30));   // outside 10 min
        tracker.Record(new ContextSignal(ContextKind.ActiveApp, "browser"), Now.AddMinutes(-5));
        tracker.Record(new ContextSignal(ContextKind.ActiveApp, "code"), Now.AddMinutes(-2));

        var stats = tracker.Snapshot(Now);
        Assert.Equal(5, stats.CopiesLastHour);
        Assert.Equal(2, stats.AppSwitchesLast10Minutes);
        Assert.Equal(2, stats.DistinctAppsLast10Minutes);
        Assert.Equal("code", stats.CurrentApp);
        Assert.Equal(TimeSpan.FromMinutes(2), stats.TimeInCurrentApp);
    }

    [Fact]
    public void Time_in_an_app_restarts_after_being_away()
    {
        var tracker = new UsageTracker();
        tracker.Record(new ContextSignal(ContextKind.ActiveApp, "writing"), Now.AddHours(-2));
        tracker.Returned(Now.AddMinutes(-5));
        Assert.Equal(TimeSpan.FromMinutes(5), tracker.Snapshot(Now).TimeInCurrentApp);
    }

    [Fact]
    public void Forgetting_wipes_only_what_was_asked()
    {
        var tracker = new UsageTracker();
        tracker.Record(new ContextSignal(ContextKind.Clipboard, "text"), Now);
        tracker.Record(new ContextSignal(ContextKind.ActiveApp, "code"), Now);

        tracker.Forget(apps: true, copies: false);
        var stats = tracker.Snapshot(Now);
        Assert.Null(stats.CurrentApp);
        Assert.Equal(0, stats.AppSwitchesLast10Minutes);
        Assert.Equal(1, stats.CopiesLastHour);

        tracker.Forget(apps: false, copies: true);
        Assert.Equal(UsageStats.None, tracker.Snapshot(Now));
    }
}

public class PauseObservingTests
{
    private sealed class FakeSource : IContextSource
    {
        public bool Running;
        public string Id => "fake";
        public string Description => "fake";
        public event Action<ContextSignal>? Signal { add { } remove { } }
        public bool IsConsented(PastySettings settings) => settings.WatchActiveApp;
        public void Start() => Running = true;
        public void Stop() => Running = false;
        public void Dispose() => Stop();
    }

    [Fact]
    public void Pausing_stops_every_source_until_the_pause_ends()
    {
        var now = new DateTime(2026, 12, 15, 14, 0, 0);
        var hub = new ContextHub();
        var source = new FakeSource();
        hub.Register(source);
        var settings = new PastySettings { WatchActiveApp = true };

        hub.Apply(settings, now);
        Assert.True(source.Running);

        settings.ObservingPausedUntil = now.AddHours(1);
        hub.Apply(settings, now);
        Assert.False(source.Running);
        Assert.True(settings.IsObservingPaused(now.AddMinutes(59)));

        hub.Apply(settings, now.AddHours(1));
        Assert.True(source.Running);
        Assert.False(settings.IsObservingPaused(now.AddHours(1)));
    }
}
