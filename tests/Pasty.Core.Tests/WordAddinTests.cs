using Pasty.Core.Context;
using Pasty.Core.Settings;
using Pasty.Core.Tips;

namespace Pasty.Core.Tests;

public class OfficeBridgePolicyTests
{
    private const string AddIn = "https://thestickybullgod.github.io";

    private static (int Status, string? Signal, List<(string, string)> Headers) Post(string? origin, string body, long? length = null) =>
        OfficeBridgePolicy.Decide("POST", "/office/signal", origin, length ?? body.Length, () => body);

    [Fact]
    public void Accepts_a_known_signal_from_the_add_in()
    {
        var (status, signal, headers) = Post(AddIn, """{"signal":"word.letter"}""");
        Assert.Equal(204, status);
        Assert.Equal(WordSignals.Letter, signal);
        Assert.Contains(("Access-Control-Allow-Origin", AddIn), headers);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example")]
    [InlineData("http://thestickybullgod.github.io")]   // not HTTPS
    [InlineData("null")]                                // sandboxed iframe / file://
    public void Refuses_every_other_origin(string? origin)
    {
        var (status, signal, headers) = Post(origin, """{"signal":"word.letter"}""");
        Assert.Equal(403, status);
        Assert.Null(signal);
        Assert.Empty(headers);
    }

    [Theory]
    [InlineData("""{"signal":"word.something-new"}""")]
    [InlineData("""{"signal":"Dear Grandma, here is my bank password"}""")]
    [InlineData("""{"signal":42}""")]
    [InlineData("""["word.letter"]""")]
    [InlineData("not json")]
    [InlineData("")]
    public void Refuses_anything_but_an_allowed_id(string body)
    {
        var (status, signal, _) = Post(AddIn, body);
        Assert.Equal(400, status);
        Assert.Null(signal);
    }

    [Fact]
    public void Refuses_large_bodies_without_reading_them()
    {
        var read = false;
        var (status, _, _) = OfficeBridgePolicy.Decide("POST", "/office/signal", AddIn, 50_000, () => { read = true; return ""; });
        Assert.Equal(413, status);
        Assert.False(read);
    }

    [Fact]
    public void Answers_the_private_network_preflight_only_for_the_add_in()
    {
        var (status, _, headers) = OfficeBridgePolicy.Decide("OPTIONS", "/office/signal", AddIn, 0, () => null);
        Assert.Equal(204, status);
        Assert.Contains(("Access-Control-Allow-Private-Network", "true"), headers);

        Assert.Equal(403, OfficeBridgePolicy.Decide("OPTIONS", "/office/signal", "https://evil.example", 0, () => null).Status);
    }

    [Fact]
    public void Ping_and_unknown_paths()
    {
        Assert.Equal(200, OfficeBridgePolicy.Decide("GET", "/office/ping", AddIn, 0, () => null).Status);
        Assert.Equal(404, OfficeBridgePolicy.Decide("GET", "/", AddIn, 0, () => null).Status);
        Assert.Equal(404, OfficeBridgePolicy.Decide("GET", "/office/signal", AddIn, 0, () => null).Status);
    }
}

public class WordSignalTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 0, 0);

    private static Tip? Next(PastySettings settings, params string[] signals) =>
        new TipEngine(new TipBook(null)).Next(settings, new TipInputs(SystemSnapshot.Unknown,
            UsageStats.None with { OfficeSignals = signals }, Now, TipOs.Windows));

    [Fact]
    public void Every_allowed_signal_has_exactly_one_rule()
    {
        var ruleIds = WordSignals.Rules.Select(r => r.Id).ToList();
        Assert.Equal(WordSignals.All.Count, ruleIds.Count);
        foreach (var signal in WordSignals.All)
            Assert.Contains("tip-" + signal, ruleIds);
        Assert.All(WordSignals.Rules, r => Assert.Equal(TipGroup.Office, r.Group));
    }

    [Fact]
    public void Word_tips_need_the_add_in_switched_on()
    {
        Assert.Null(Next(new PastySettings { TipsEnabled = true }, WordSignals.Letter));
        Assert.Null(Next(new PastySettings { WordAddin = true }, WordSignals.Letter));   // tips themselves off

        var tip = Next(new PastySettings { TipsEnabled = true, WordAddin = true }, WordSignals.Letter);
        Assert.Equal("tip-word.letter", tip?.Id);
        Assert.StartsWith("It looks like you're writing a letter.", tip!.Text);
        Assert.Contains("never leaves Word", tip.HowIKnew);
    }

    [Fact]
    public void The_bigger_milestone_wins()
    {
        var tip = Next(new PastySettings { TipsEnabled = true, WordAddin = true }, WordSignals.Words1000, WordSignals.Words5000);
        Assert.Equal("tip-" + WordSignals.Words5000, tip?.Id);
    }

    [Fact]
    public void Word_signals_stay_fresh_for_a_while_then_expire()
    {
        var tracker = new UsageTracker();
        tracker.Record(new ContextSignal(ContextKind.Office, WordSignals.Table), Now);
        Assert.Contains(WordSignals.Table, tracker.Snapshot(Now.AddMinutes(5)).OfficeSignals!);
        Assert.Null(tracker.Snapshot(Now + UsageTracker.OfficeFreshness + TimeSpan.FromMinutes(1)).OfficeSignals);

        tracker.Record(new ContextSignal(ContextKind.Office, WordSignals.Table), Now);
        tracker.Forget(apps: false, copies: false, office: true);
        Assert.Null(tracker.Snapshot(Now).OfficeSignals);
    }

    [Fact]
    public void Pasty_has_no_remarks_for_office_signals()
    {
        var engine = new Personality.PersonalityEngine(new PastySettings { Chattiness = Chattiness.Relentless }, new Random(1));
        Assert.Null(engine.React(new ContextSignal(ContextKind.Office, "text")));   // "text" is a clipboard category
    }
}

public class WordAddinSyncTests
{
    /// <summary>The add-in (JavaScript) and Pasty (C#) must agree on the signal list, or tips silently vanish.</summary>
    [Fact]
    public void The_add_in_sends_exactly_the_signals_pasty_accepts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pasty.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);

        var script = File.ReadAllText(Path.Combine(dir.FullName, "office-addin", "taskpane.js"));
        var labels = script[script.IndexOf("const LABELS", StringComparison.Ordinal)..];
        labels = labels[..labels.IndexOf("};", StringComparison.Ordinal)];
        var sent = System.Text.RegularExpressions.Regex.Matches(labels, "\"(word\\.[a-z0-9-]+)\"").Select(m => m.Groups[1].Value).ToHashSet();

        Assert.Equal(WordSignals.All.OrderBy(s => s), sent.OrderBy(s => s));
    }

    [Fact]
    public void The_add_in_tries_the_ports_pasty_listens_on()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pasty.slnx"))) dir = dir.Parent;
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "office-addin", "bridge.js"));
        var line = System.Text.RegularExpressions.Regex.Match(script, @"const PORTS = \[([^\]]*)\]").Groups[1].Value;
        Assert.Equal(OfficeBridgePolicy.Ports, line.Split(',').Select(p => int.Parse(p.Trim())).ToList());
        Assert.All(OfficeBridgePolicy.Ports, p => Assert.InRange(p, 1024, 32767));   // below every OS's outgoing-port range
    }

    [Fact]
    public void The_manifest_points_at_the_origin_pasty_trusts()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pasty.slnx"))) dir = dir.Parent;
        foreach (var manifest in new[] { "manifest.xml", "excel/manifest.xml" }.Select(m => File.ReadAllText(Path.Combine(dir!.FullName, "office-addin", m))))
        foreach (var url in System.Text.RegularExpressions.Regex.Matches(manifest, "DefaultValue=\"(https://[^\"]+)\"").Select(m => new Uri(m.Groups[1].Value)))
            if (url.Host.EndsWith("github.io")) Assert.Contains(url.GetLeftPart(UriPartial.Authority), OfficeBridgePolicy.AllowedOrigins);
    }
}
