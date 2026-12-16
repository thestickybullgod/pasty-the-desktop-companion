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
