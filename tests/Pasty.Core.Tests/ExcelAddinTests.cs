using Pasty.Core.Context;
using Pasty.Core.Settings;
using Pasty.Core.Tips;

namespace Pasty.Core.Tests;

public class ExcelAddinTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    private static Tip? Next(PastySettings settings, params string[] signals) =>
        new TipEngine(new TipBook(null)).Next(settings, new TipInputs(SystemSnapshot.Unknown,
            UsageStats.None with { OfficeSignals = signals }, Now, TipOs.Windows));

    [Fact]
    public void Every_allowed_signal_has_exactly_one_rule()
    {
        var ruleIds = ExcelSignals.Rules.Select(r => r.Id).ToList();
        Assert.Equal(ExcelSignals.All.Count, ruleIds.Count);
        foreach (var signal in ExcelSignals.All)
            Assert.Contains("tip-" + signal, ruleIds);
        Assert.All(ExcelSignals.Rules, r => Assert.Equal(TipGroup.Office, r.Group));
        Assert.Empty(ExcelSignals.All.Intersect(WordSignals.All));
    }

    [Fact]
    public void The_bridge_accepts_excel_labels()
    {
        var (status, signal, _) = OfficeBridgePolicy.Decide("POST", "/office/signal", "https://thestickybullgod.github.io", 30,
            () => """{"signal":"excel.vlookup"}""");
        Assert.Equal(204, status);
        Assert.Equal(ExcelSignals.Vlookup, signal);
    }

    [Fact]
    public void Excel_tips_come_with_the_excel_add_in_switched_on()
    {
        Assert.Null(Next(new PastySettings { TipsEnabled = true }, ExcelSignals.Vlookup));
        var tip = Next(new PastySettings { TipsEnabled = true, ExcelAddin = true }, ExcelSignals.NoTable);
        Assert.Equal("tip-excel.no-table", tip?.Id);
        Assert.StartsWith("It looks like you're working with a list.", tip!.Text);
        Assert.Contains("never leave Excel", tip.HowIKnew);
    }

    [Fact]
    public void Each_add_in_counts_only_while_it_is_switched_on()
    {
        var excelOnly = new PastySettings { TipsEnabled = true, ExcelAddin = true };
        Assert.True(OfficeSignals.IsSwitchedOn(ExcelSignals.Vlookup, excelOnly));
        Assert.False(OfficeSignals.IsSwitchedOn(WordSignals.Letter, excelOnly));
        Assert.False(OfficeSignals.IsSwitchedOn(ExcelSignals.Vlookup, new PastySettings { ExcelAddin = true }));   // tips off

        var tracker = new UsageTracker();
        tracker.Record(new ContextSignal(ContextKind.Office, WordSignals.Letter), Now);
        tracker.Record(new ContextSignal(ContextKind.Office, ExcelSignals.Vlookup), Now);
        tracker.Forget(apps: false, copies: false, keepOffice: l => OfficeSignals.IsSwitchedOn(l, excelOnly));
        Assert.Equal([ExcelSignals.Vlookup], tracker.Snapshot(Now).OfficeSignals!);
    }

    [Fact]
    public void The_add_in_sends_exactly_the_signals_pasty_accepts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pasty.slnx"))) dir = dir.Parent;
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "office-addin", "excel", "taskpane.js"));
        var labels = script[script.IndexOf("const LABELS", StringComparison.Ordinal)..];
        labels = labels[..labels.IndexOf("};", StringComparison.Ordinal)];
        var sent = System.Text.RegularExpressions.Regex.Matches(labels, "\"(excel\\.[a-z0-9-]+)\"").Select(m => m.Groups[1].Value);
        Assert.Equal(ExcelSignals.All.OrderBy(s => s), sent.OrderBy(s => s));
    }
}

public class OfficeTipPacingTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    [Fact]
    public void Office_tips_follow_another_tip_after_ten_minutes_not_the_long_gap()
    {
        var engine = new TipEngine(new TipBook(null));
        var settings = new PastySettings { TipsEnabled = true, WordAddin = true, TipsHabits = true };
        var startup = new TipInputs(SystemSnapshot.Unknown with { StartupAppCount = 12 }, UsageStats.None, Now, TipOs.Windows);
        var general = engine.Next(settings, startup)!;
        engine.Shown(general, Now);
        engine.Ignored();

        TipInputs Letter(DateTime at) => new(SystemSnapshot.Unknown, UsageStats.None with { OfficeSignals = [WordSignals.Letter] }, at, TipOs.Windows);
        Assert.Null(engine.Next(settings, Letter(Now.AddMinutes(5))));
        Assert.Equal("tip-word.letter", engine.Next(settings, Letter(Now + TipEngine.OfficeGap))?.Id);

        engine.Shown(engine.Next(settings, Letter(Now.AddMinutes(10)))!, Now.AddMinutes(10));
        Assert.Null(engine.Next(settings, Letter(Now.AddMinutes(30))));   // its own cooldown still applies
        var table = new TipInputs(SystemSnapshot.Unknown, UsageStats.None with { OfficeSignals = [WordSignals.Table] }, Now.AddMinutes(30), TipOs.Windows);
        Assert.Equal("tip-word.table", engine.Next(settings, table)?.Id);
        // ...but system tips still wait for the long gap.
        Assert.Null(engine.Next(settings, startup with { Now = Now.AddMinutes(30) }));
    }
}

public class OfficeBridgeInstanceTests
{
    [Fact]
    public void The_ping_answer_names_this_run_of_pasty()
    {
        using var json = System.Text.Json.JsonDocument.Parse(OfficeBridgePolicy.PingBody);
        Assert.True(json.RootElement.GetProperty("pasty").GetBoolean());
        Assert.Equal(OfficeBridgePolicy.Instance, json.RootElement.GetProperty("instance").GetString());
        Assert.Equal(12, OfficeBridgePolicy.Instance.Length);
    }
}

public class TipsPerDayTests
{
    [Fact]
    public void Zero_means_no_daily_limit_but_the_gap_still_applies()
    {
        var day = new DateTime(2026, 12, 15, 8, 0, 0);
        var engine = new TipEngine(new TipBook(null));
        var settings = new PastySettings { TipsEnabled = true, WordAddin = true, TipsPerDay = 0 };
        var signals = new[] { WordSignals.Letter, WordSignals.Table, WordSignals.TrackChanges, WordSignals.FakeHeadings, WordSignals.ManualPageBreaks };
        var shown = 0;
        for (var at = day; at < day.AddHours(2); at = at.AddMinutes(1))
            if (engine.Next(settings, new TipInputs(SystemSnapshot.Unknown, UsageStats.None with { OfficeSignals = signals }, at, TipOs.Windows)) is { } tip)
            {
                engine.Shown(tip, at);
                engine.Engaged();
                shown++;
            }
        Assert.Equal(5, shown);   // all five, more than the default 3, each 10 minutes apart
    }
}

public class TipGapTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 9, 0, 0);
    private static TipInputs Startup(DateTime at) => new(SystemSnapshot.Unknown with { StartupAppCount = 12, Uptime = TimeSpan.FromDays(20) }, UsageStats.None, at, TipOs.Windows);

    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    [InlineData(240)]
    public void The_chosen_time_between_tips_is_kept(int minutes)
    {
        var engine = new TipEngine(new TipBook(null));
        var settings = new PastySettings { TipsEnabled = true, TipGapMinutes = minutes };
        engine.Shown(engine.Next(settings, Startup(Now))!, Now);
        Assert.Null(engine.Next(settings, Startup(Now.AddMinutes(minutes - 1))));
        Assert.NotNull(engine.Next(settings, Startup(Now.AddMinutes(minutes))));
    }

    [Fact]
    public void Silly_values_are_clamped()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), TipEngine.ChosenGap(new PastySettings { TipGapMinutes = 0 }));
        Assert.Equal(TimeSpan.FromDays(1), TipEngine.ChosenGap(new PastySettings { TipGapMinutes = 99999 }));
    }
}

public class OfficeTipsWaitForTheirAppTests
{
    private static Tip? Next(string? currentApp, string signal) =>
        new TipEngine(new TipBook(null)).Next(new PastySettings { TipsEnabled = true, WordAddin = true, ExcelAddin = true },
            new TipInputs(SystemSnapshot.Unknown, new UsageStats(0, 0, 0, currentApp, TimeSpan.Zero, [signal]),
                new DateTime(2026, 12, 16, 9, 0, 0), TipOs.Windows));

    [Fact]
    public void An_excel_tip_waits_for_a_spreadsheet_and_a_word_tip_for_writing()
    {
        Assert.Null(Next("writing", ExcelSignals.NoFreeze));          // Excel closed, now in Word
        Assert.NotNull(Next("spreadsheet", ExcelSignals.NoFreeze));
        Assert.Null(Next("spreadsheet", WordSignals.Letter));
        Assert.NotNull(Next("writing", WordSignals.Letter));
        Assert.NotNull(Next(null, ExcelSignals.NoFreeze));            // app awareness off: unknown, don't hold back
    }
}
